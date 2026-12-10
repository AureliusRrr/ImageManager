[CmdletBinding()]
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Upgrade, [Parameter(Mandatory)][string]$LegacyMsi)
$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path -LiteralPath $Setup).Path
$Upgrade = (Resolve-Path -LiteralPath $Upgrade).Path
$LegacyMsi = (Resolve-Path -LiteralPath $LegacyMsi).Path
$key = 'HKCU:\Software\FrameShelf\Inno'
$legacyKey = 'HKCU:\Software\FrameShelf\Install'
$default = Join-Path $env:LOCALAPPDATA 'Programs\FrameShelf'
$gallery = Join-Path $env:LOCALAPPDATA 'FrameShelf'
$existingGallery = Test-Path -LiteralPath $gallery
$logDir = [IO.Directory]::CreateDirectory((Join-Path (Split-Path $PSScriptRoot) ('out\installer-tests\' + [guid]::NewGuid().ToString('N')))).FullName
$alternate = Join-Path $env:RUNNER_TEMP ('FrameShelf Custom '+[guid]::NewGuid().ToString('N'))
$marker = Join-Path $gallery ('install-test-'+[guid]::NewGuid().ToString('N')+'.txt')
if ((Test-Path $key) -or (Test-Path $legacyKey) -or (Test-Path $default)) { throw 'Use a fresh Windows account.' }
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
    } finally {
        if (!$p.HasExited) {
            if (!$p.CloseMainWindow() -or !$p.WaitForExit(5000)) { $p.Kill(); $p.WaitForExit() }
        }
    }
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

public static class InnoControls {
    delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr param, StringBuilder text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr p1, IntPtr p2);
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
        $next=WaitControl { [InnoControls]::Find($window,'Button','Next >',$false) } 'Welcome Next'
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
    CheckInstall $default '1.1.9'
    Uninstall $default 'uninstall-default'
    CustomWizard
    CheckInstall $alternate '1.1.9'
    CheckInstalledWebp $alternate
    SilentSetup $Upgrade 'upgrade'
    CheckInstall $alternate '1.1.10'
    SilentSetup $Setup 'downgrade-blocked' $false
    CheckInstall $alternate '1.1.10'
    Uninstall $alternate 'uninstall-custom'
    Check (!(Test-Path $key) -and !(Test-Path (Join-Path $alternate 'FrameShelf.exe'))) 'uninstall removes application files and its setup record'
    foreach ($ext in 'jpg','jpeg','png','webp') {
        $k=Get-Item "HKCU:\Software\Classes\.$ext\OpenWithProgids" -ErrorAction SilentlyContinue
        Check (!$k -or $k.GetValueNames() -notcontains 'FrameShelf.Image') "uninstall clears Open With .$ext"
    }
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
