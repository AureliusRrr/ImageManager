[CmdletBinding()]
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$PreviousInno, [Parameter(Mandatory)][string]$DeliveredInno, [Parameter(Mandatory)][string]$LegacyMsi, [Parameter(Mandatory)][string]$FirstInno, [Parameter(Mandatory)][string]$BaselineInno, [Parameter(Mandatory)][string]$PreviousReleaseInno, [Parameter(Mandatory)][string]$LatestDeliveredInno, [string]$ExpectedVersion = '1.3.7', [string]$SidebarInno, [switch]$PngOnly)
$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path -LiteralPath $Setup).Path
$PreviousInno = (Resolve-Path -LiteralPath $PreviousInno).Path
$DeliveredInno = (Resolve-Path -LiteralPath $DeliveredInno).Path
$LegacyMsi = (Resolve-Path -LiteralPath $LegacyMsi).Path
$FirstInno = (Resolve-Path -LiteralPath $FirstInno).Path
$BaselineInno = (Resolve-Path -LiteralPath $BaselineInno).Path
$PreviousReleaseInno = (Resolve-Path -LiteralPath $PreviousReleaseInno).Path
$LatestDeliveredInno = (Resolve-Path -LiteralPath $LatestDeliveredInno).Path
$key = 'HKCU:\Software\FrameShelf\Inno'
$legacyKey = 'HKCU:\Software\FrameShelf\Install'
$default = Join-Path $env:LOCALAPPDATA 'Programs\FrameShelf'
$gallery = Join-Path $env:LOCALAPPDATA 'FrameShelf'
$existingGallery = Test-Path -LiteralPath $gallery
$logDir = [IO.Directory]::CreateDirectory((Join-Path (Split-Path $PSScriptRoot) ('out\installer-tests\' + [guid]::NewGuid().ToString('N')))).FullName
$alternate = Join-Path $env:RUNNER_TEMP ('FrameShelf Custom '+[guid]::NewGuid().ToString('N'))
$marker = Join-Path $gallery ('install-test-'+[guid]::NewGuid().ToString('N')+'.txt')
if ($existingGallery -or (Test-Path $key) -or (Test-Path $legacyKey) -or (Test-Path $default)) { throw 'Use a fresh Windows account.' }
function Check($ok,[string]$description) { if (!$ok) { throw "Failed: $description" }; Write-Output "OK $description" }
function Run($file,$arguments,[bool]$success=$true) {
    $p=Start-Process -FilePath $file -ArgumentList $arguments -Wait -PassThru
    if (($p.ExitCode -eq 0) -ne $success) { throw "$file exited $($p.ExitCode). See $logDir" }
}
function SilentSetup($file,$label,[bool]$success=$true) {
    Run $file ('/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LANG=en /LOG="' + (Join-Path $logDir "$label.log") + '"') $success
}
function Uninstall([string]$directory,[string]$label) {
    $file=Get-ChildItem -LiteralPath $directory -Filter 'unins*.exe' | Select-Object -First 1
    if (!$file) { throw "Missing Inno Setup uninstaller in $directory" }
    SilentSetup $file.FullName $label
}
function CheckInstall($directory,$version) {
    Check ((Get-ItemProperty -LiteralPath $key).InstallPath -eq $directory) 'chosen install directory registered'
    $app = Join-Path $directory 'FrameShelf.exe'
    Check (([Diagnostics.FileVersionInfo]::GetVersionInfo($app)).FileVersion -eq "$version.0") 'installed program has expected version'
    foreach ($path in 'FrameShelfWebp.dll','docs\WebP-Notices.txt','docs\QuickStart.txt','samples\Sample.jpg') {
        Check (Test-Path -LiteralPath (Join-Path $directory $path)) "installed $path"
    }
    $link=Join-Path ([Environment]::GetFolderPath('Programs')) 'FrameShelf.lnk'
    Check (Test-Path -LiteralPath $link) 'Start menu shortcut created'
    foreach ($ext in 'jpg','jpeg','png','webp') {
        Check ((Get-Item "HKCU:\Software\Classes\.$ext\OpenWithProgids").GetValueNames() -contains 'FrameShelf.Image') "Open With .$ext"
    }
}
function CheckLockedUpgrade($directory, $version) {
    $uninstaller = (Get-ChildItem -LiteralPath $directory -Filter 'unins*.exe' -File | Select-Object -First 1).FullName
    $journal = [IO.Path]::ChangeExtension($uninstaller, '.dat')
    $application = Join-Path $directory 'FrameShelf.exe'
    $before = (Get-FileHash -LiteralPath $application,$uninstaller,$journal).Hash
    foreach ($file in $uninstaller,$journal) {
        $log = Join-Path $logDir ("busy-" + [IO.Path]::GetFileName($file) + ".log")
        # A running uninstaller may still permit delete sharing. Deny only writes.
        $lock = [IO.File]::Open($file, [IO.FileMode]::Open, [IO.FileAccess]::Read,
            [IO.FileShare]::Read -bor [IO.FileShare]::Delete)
        try {
            $argsSetup = '/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LANG=en /LOG="' + $log + '"'
            $p = Start-Process -FilePath $Setup -ArgumentList $argsSetup -PassThru -Wait -WindowStyle Hidden
            Check ($p.ExitCode -eq 7) 'a locked uninstaller stops Setup in PrepareToInstall'
        } finally { $lock.Dispose() }
        $trace = [IO.File]::ReadAllText($log)
        Check ($trace.Contains('FrameShelf uninstall file preflight failed (32): ' + $file)) 'setup names the locked resource'
        Check (!$trace.Contains('Rolling back changes')) 'a busy upgrade never enters rollback'
        $after = (Get-FileHash -LiteralPath $application,$uninstaller,$journal).Hash
        Check (($before -join ',') -eq ($after -join ',')) 'blocked setup leaves the application, uninstaller and journal untouched'
        CheckInstall $directory $version
    }
}

function CheckInstalledWebp($directory) {
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
    $photo = Join-Path $logDir 'alpha.webp'
    [IO.File]::WriteAllBytes($photo,[Convert]::FromBase64String('UklGRiYAAABXRUJQVlA4TBkAAAAvX8BfEAdQ5FIUqmkBIUHC//cmI/qf9r8/AA=='))
    $p = Start-Process -FilePath (Join-Path $directory 'FrameShelf.exe') -ArgumentList ('"' + $photo + '"') -PassThru
    try {
        $label = '1 / 1  ' + [char]0x00B7 + '  96 ' + [char]0x00D7 + ' 384'
        $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty,$label)
        $until = [DateTime]::UtcNow.AddSeconds(25)
        $shown = $false
        do {
            $p.Refresh()
            if ($p.HasExited) { break }
            if ($p.MainWindowHandle -ne [IntPtr]::Zero) {
                $viewer = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
                $shown = $null -ne $viewer.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
            }
            if (!$shown) { Start-Sleep -Milliseconds 200 }
        } while (!$shown -and [DateTime]::UtcNow -lt $until)
        Check $shown 'installed viewer opens a transparent WebP with its original dimensions'
        Check ([InnoControls]::BrandedWindow($p.MainWindowHandle)) 'installed viewer uses the FrameShelf title bar icon'
        Check ([InnoControls]::PerMonitorWindow($p.MainWindowHandle)) 'installed window uses native Per-Monitor V2 scaling'
    } finally {
        if (!$p.HasExited) {
            if (!$p.CloseMainWindow() -or !$p.WaitForExit(5000)) { $p.Kill(); $p.WaitForExit() }
        }
    }
}

# Scope searches to the installed app's window, never to other desktop applications.
function NamedElement($root, [string]$name) {
    $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty,$name)
    $root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function WaitAutomation($process, [scriptblock]$find, [string]$description) {
    $deadline = [DateTime]::UtcNow.AddSeconds(25)
    do {
        $process.Refresh()
        if ($process.HasExited) { throw "FrameShelf exited while waiting for $description" }
        if ($process.MainWindowHandle -ne [IntPtr]::Zero) {
            try {
                $root = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
                $result = & $find $root
                if ($result) { return $result }
            } catch [Windows.Automation.ElementNotAvailableException] { }
        }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Missing $description in the installed FrameShelf window"
}
function InvokeButton($element) {
    $pattern = $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
}
function CheckFavorite($directory, $photo, [switch]$SetFavorite) {
    $p = Start-Process -FilePath (Join-Path $directory 'FrameShelf.exe') -ArgumentList ('"' + $photo + '"') -PassThru
    try {
        if ($SetFavorite) {
            $heart = WaitAutomation $p {
                param($root)
                $button = NamedElement $root '收藏 (F)'
                if ($button -and $button.Current.IsEnabled) { $button }
            } 'unselected Favorite button'
            InvokeButton $heart
        }
        $null = WaitAutomation $p {
            param($root)
            $button = NamedElement $root '取消收藏 (F)'
            if ($button -and $button.Current.IsEnabled) { $button }
        } 'selected Favorite button'
        if (!$SetFavorite) {
            $back = WaitAutomation $p { param($root) NamedElement $root '返回图库' } 'return to gallery button'
            InvokeButton $back
            $favorites = WaitAutomation $p { param($root) NamedElement $root '我的收藏' } 'My Favorites button'
            InvokeButton $favorites
            $null = WaitAutomation $p {
                param($root)
                $grid = NamedElement $root '图片图库'
                if ($grid) { NamedElement $grid ([IO.Path]::GetFileName($photo)) }
            } 'the original PNG in My Favorites'
            Write-Output 'OK upgrade keeps the favorite heart and My Favorites membership'
        }
        if (!$p.CloseMainWindow() -or !$p.WaitForExit(10000) -or $p.ExitCode -ne 0) {
            throw 'The installed app did not close normally after checking the favorite.'
        }
    } finally {
        if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }
    }
}
function CheckFavoriteUpgrade($baseline, $baselineVersion, $label) {
    Write-Output "FAVORITE_UPGRADE $label $baselineVersion -> $ExpectedVersion"
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
    $photo = Join-Path $logDir ("upgrade-favorite-$label.png")
    $bitmap = [Drawing.Bitmap]::new(37,19)
    try {
        $bitmap.SetPixel(4,4,[Drawing.Color]::CornflowerBlue)
        $bitmap.Save($photo,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    $hash = (Get-FileHash -LiteralPath $photo -Algorithm SHA256).Hash

    # Seed every historical build on a fresh library so its schema really migrates.
    $savedGallery = $gallery + '-ci-save-' + [guid]::NewGuid().ToString('N')
    [IO.Directory]::Move($gallery, $savedGallery)
    try {
        try {
            Run $baseline ('/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LANG=en /DIR="' + $alternate + '"')
            CheckInstall $alternate $baselineVersion
            CheckFavorite $alternate $photo -SetFavorite
            Check (Test-Path -LiteralPath (Join-Path $gallery 'library.sqlite')) 'old installed app wrote a real gallery database'
            SilentSetup $Setup ("upgrade-favorite-$label")
            CheckInstall $alternate $ExpectedVersion
            CheckFavorite $alternate $photo
            Check ((Get-FileHash -LiteralPath $photo -Algorithm SHA256).Hash -eq $hash) 'upgrade preserves the original PNG byte-for-byte'
        } finally {
            if (Test-Path $key) { Uninstall $alternate ("uninstall-upgrade-favorite-$label") }
        }
    } finally {
        if (Test-Path -LiteralPath $gallery) {
            # Only the test-generated gallery is at this path; the earlier fixture is set aside.
            Remove-Item -LiteralPath $gallery -Recurse -Force
        }
        [IO.Directory]::Move($savedGallery, $gallery)
    }
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

public static class InnoControls {
    [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);
    public static bool PerMonitorWindow(IntPtr hwnd) {
        return hwnd != IntPtr.Zero && AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(hwnd), new IntPtr(-4));
    }
    delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr param, StringBuilder text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr p1, IntPtr p2);
    [DllImport("user32.dll", EntryPoint="SendMessageW")] static extern IntPtr GetIcon(IntPtr hwnd, uint msg, IntPtr kind, IntPtr ignored);
    [DllImport("user32.dll")] static extern IntPtr GetClassLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc, int x, int y, int w, int h, uint rop);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    static bool BrandedIcon(IntPtr icon) {
        if (icon == IntPtr.Zero) return false;
        var screen=GetDC(IntPtr.Zero);
        var dc=CreateCompatibleDC(screen);
        var bitmap=CreateCompatibleBitmap(screen,16,16);
        var previous=SelectObject(dc,bitmap);
        try {
            PatBlt(dc,0,0,16,16,0x00000042); // BLACKNESS on transparent pixels
            if (!DrawIconEx(dc,0,0,icon,16,16,0,IntPtr.Zero,3)) return false;
            // Sample the sky, mountain and graphite frame independently. Windows
            // may downsample the higher-DPI version to a 16-pixel title bar.
            int sky=0, mountain=0, frame=0;
            for (int y=0;y<16;y++) for (int x=0;x<16;x++) {
                uint px=GetPixel(dc,x,y);
                int r=(int)(px&255), g=(int)((px>>8)&255), b=(int)((px>>16)&255);
                if (x>=4 && x<12 && y>=5 && y<=7 && b>165 && b-r>55 && g>90) sky++;
                if (x>=4 && x<11 && y>=9 && y<=11 && b>130 && b-r>75 && b-g>70) mountain++;
                if ((x<=1 || x>=14 || y<=1 || y>=14) && r<90 && g<90 && b<105) frame++;
            }
            return sky>=8 && mountain>=8 && frame>=68;
        } finally {
            SelectObject(dc,previous); DeleteObject(bitmap); DeleteDC(dc); ReleaseDC(IntPtr.Zero,screen);
        }
    }
    public static bool BrandedWindow(IntPtr hwnd) {
        // Prefer the small icon used by the title bar, then its class or large fallback.
        var icon=GetIcon(hwnd,0x007F,IntPtr.Zero,IntPtr.Zero); // WM_GETICON, ICON_SMALL
        if (icon==IntPtr.Zero) icon=GetClassLongPtrW(hwnd,-34); // GCLP_HICONSM
        if (icon==IntPtr.Zero) icon=GetIcon(hwnd,0x007F,new IntPtr(1),IntPtr.Zero); // ICON_BIG
        if (icon==IntPtr.Zero) icon=GetClassLongPtrW(hwnd,-14); // GCLP_HICON
        return BrandedIcon(icon);
    }
    public static bool BrandedExecutable(string path) {
        IntPtr icon;
        if (ExtractIconEx(path,0,IntPtr.Zero,out icon,1)!=1 || icon==IntPtr.Zero) return false;
        try { return BrandedIcon(icon); } finally { DestroyIcon(icon); }
    }
    public static string Text(IntPtr h) {
        var sb=new StringBuilder(1024); SendMessage(h,0x000D,new IntPtr(sb.Capacity),sb); return sb.ToString();
    }
    public static void SetText(IntPtr h, string value) { SendMessage(h,0x000C,IntPtr.Zero,new StringBuilder(value)); }
    public static void Click(IntPtr h) { if(!PostMessage(h,0x00F5,IntPtr.Zero,IntPtr.Zero)) throw new Exception("Could not click the wizard button."); }
    public static IntPtr Window() {
        IntPtr result=IntPtr.Zero;
        EnumWindows((h,x)=>{
            var title=new StringBuilder(256); GetWindowText(h,title,title.Capacity);
            if(!IsWindowVisible(h)||title.ToString()!="Setup - FrameShelf") return true;
            result=h; return false;
        },IntPtr.Zero);
        return result;
    }
    public static IntPtr Find(IntPtr window, string type, string text, bool endsWith) {
        IntPtr result=IntPtr.Zero;
        EnumChildWindows(window,(h,x)=>{
            if(!IsWindowVisible(h)) return true;
            var name=new StringBuilder(128); GetClassName(h,name,name.Capacity);
            if(name.ToString().IndexOf(type,StringComparison.OrdinalIgnoreCase)<0) return true;
            string label=Text(h).Replace("&","");
            if(endsWith ? !label.EndsWith(text,StringComparison.OrdinalIgnoreCase) : label!=text) return true;
            result=h; return false;
        },IntPtr.Zero);
        return result;
    }
    public static string Describe(IntPtr window) {
        var list=new List<string>();
        EnumChildWindows(window,(h,x)=>{
            var name=new StringBuilder(128); GetClassName(h,name,name.Capacity);
            if(IsWindowVisible(h)) list.Add(name+":"+Text(h));
            return true;
        },IntPtr.Zero);
        return string.Join("; ",list);
    }
}
'@
function WaitControl([scriptblock]$Get, [string]$Name) {
    $end=[DateTime]::UtcNow.AddSeconds(25)
    do {
        $handle=& $Get
        if ($handle -ne [IntPtr]::Zero) { return $handle }
        Start-Sleep -Milliseconds 150
    } while ([DateTime]::UtcNow -lt $end)
    $h=[InnoControls]::Window()
    throw "Cannot find $Name in the interactive wizard. Visible controls: $([InnoControls]::Describe($h))"
}
function CustomWizard {
    $p=Start-Process -FilePath $Setup -ArgumentList ('/SP- /LANG=en /NORESTART /LOG="' + (Join-Path $logDir 'wizard.log') + '"') -PassThru
    try {
        $window=WaitControl { [InnoControls]::Window() } 'FrameShelf window'
        $next=WaitControl { [InnoControls]::Find($window,'Button','Next',$false) } 'Welcome Next'
        Check ([InnoControls]::Find($window,'Edit','\Programs\FrameShelf',$true) -eq [IntPtr]::Zero) 'wizard first shows a separate welcome page'
        [InnoControls]::Click($next)
        $edit=WaitControl { [InnoControls]::Find($window,'Edit','\Programs\FrameShelf',$true) } 'destination field'
        [InnoControls]::SetText($edit,$alternate)
        Check ([InnoControls]::Text($edit) -eq $alternate) 'wizard accepts a custom absolute path'
        [InnoControls]::Click($next)
        $install=WaitControl { [InnoControls]::Find($window,'Button','Install',$false) } 'Install'
        [InnoControls]::Click($install)
        $finish=WaitControl { [InnoControls]::Find($window,'Button','Finish',$false) } 'Finish'
        [InnoControls]::Click($finish)
        if (!$p.WaitForExit(30000) -or $p.ExitCode -ne 0) { throw "Interactive installation did not finish. See $logDir" }
    } finally { if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() } }
}

[void][IO.Directory]::CreateDirectory($gallery)
[IO.File]::WriteAllText($marker,'keep gallery data')
try {
    Run 'msiexec.exe' ('/i "'+$LegacyMsi+'" /qn /norestart')
    SilentSetup $Setup 'legacy-blocked' $false
    Check ((Test-Path $legacyKey) -and (Test-Path (Join-Path $default 'FrameShelf.exe')) -and !(Test-Path $key)) 'legacy MSI is not removed or overwritten'
    Run 'msiexec.exe' ('/x "'+$LegacyMsi+'" /qn /norestart')
    Check ([IO.File]::ReadAllText($marker) -eq 'keep gallery data') 'removing legacy MSI preserves the library area'

    SilentSetup $Setup 'defaults'
    CheckInstall $default $ExpectedVersion
    Uninstall $default 'uninstall-default'
    Check ([InnoControls]::BrandedExecutable($Setup)) 'setup executable contains the FrameShelf icon'
    CustomWizard
    CheckInstall $alternate $ExpectedVersion
    Check ([InnoControls]::BrandedExecutable((Join-Path $alternate 'FrameShelf.exe'))) 'installed executable contains the FrameShelf icon'
    if (!$PngOnly) { CheckInstalledWebp $alternate }
    SilentSetup $PreviousInno 'downgrade-blocked' $false
    CheckInstall $alternate $ExpectedVersion
    Uninstall $alternate 'uninstall-before-upgrade'
    Run $PreviousInno ('/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LANG=en /DIR="' + $alternate + '"')
    CheckInstall $alternate '1.1.16'
    CheckLockedUpgrade $alternate '1.1.16'
    SilentSetup $Setup 'upgrade-from-1.1.16'
    CheckInstall $alternate $ExpectedVersion
    Uninstall $alternate 'uninstall-custom'
    Check (!(Test-Path $key) -and !(Test-Path (Join-Path $alternate 'FrameShelf.exe'))) 'uninstall removes application files and its setup record'
    foreach ($ext in 'jpg','jpeg','png','webp') {
        $k=Get-Item "HKCU:\Software\Classes\.$ext\OpenWithProgids" -ErrorAction SilentlyContinue
        Check (!$k -or $k.GetValueNames() -notcontains 'FrameShelf.Image') "uninstall clears Open With .$ext"
    }
    CheckFavoriteUpgrade $PreviousInno '1.1.16' 'installed-83e7070a'
    CheckFavoriteUpgrade $DeliveredInno '1.1.16' 'delivered-b5534b7'
    CheckFavoriteUpgrade $FirstInno '1.1.9' 'first-inno'
    CheckFavoriteUpgrade $BaselineInno '1.3.4' 'baseline-88b68ce'
    CheckFavoriteUpgrade $PreviousReleaseInno '1.3.5' 'delivered-9096643'
    CheckFavoriteUpgrade $LatestDeliveredInno '1.3.6' 'delivered-1f66f69'
    if ($SidebarInno) { CheckFavoriteUpgrade $SidebarInno '1.3.7' 'sidebar-fb1119d' }
    Check ([IO.File]::ReadAllText($marker) -eq 'keep gallery data') 'upgrade and uninstall do not remove the library'
} finally {
    if (Test-Path $key) {
        try { Uninstall (Get-ItemProperty -LiteralPath $key).InstallPath 'cleanup' } catch { Write-Warning $_ }
    }
    if (Test-Path $legacyKey) {
        try { Run 'msiexec.exe' ('/x "'+$LegacyMsi+'" /qn /norestart') } catch { Write-Warning $_ }
    }
    Remove-Item -LiteralPath $marker -Force -ErrorAction SilentlyContinue
    if (!$existingGallery -and (Test-Path $gallery) -and [IO.Directory]::GetFileSystemEntries($gallery).Length -eq 0) { [IO.Directory]::Delete($gallery) }
}
