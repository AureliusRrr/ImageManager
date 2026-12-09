# Run on a clean Windows user account. Installs only the specified FrameShelf MSI packages.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Release)
$ErrorActionPreference='Stop'
$older=(Resolve-Path -LiteralPath $Baseline).Path
$newer=(Resolve-Path -LiteralPath $Release).Path
$wi=New-Object -ComObject WindowsInstaller.Installer
$upgradeCode='{EEA46355-95A2-4B3A-930C-03AD49EF4A44}'
function MsiProperty($path,$property) {
    $database=$wi.OpenDatabase([string]$path,0)
    $view=$database.OpenView("SELECT Value FROM Property WHERE Property='$property'")
    $null=$view.Execute()
    $record=$view.Fetch()
    try { $record.StringData(1) } finally {
        $null=$view.Close()
        foreach ($o in @($record,$view,$database)) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($o) }
    }
}
$oldCode=MsiProperty $older ProductCode
$newCode=MsiProperty $newer ProductCode
if((MsiProperty $older UpgradeCode) -ne $upgradeCode -or (MsiProperty $newer UpgradeCode) -ne $upgradeCode -or $oldCode -eq $newCode){throw 'Expected two distinct FrameShelf versions.'}
$defaultDir=Join-Path $env:LOCALAPPDATA 'Programs\FrameShelf'
$program=Join-Path $defaultDir 'FrameShelf.exe'
$link=Join-Path ([Environment]::GetFolderPath('Programs')) 'FrameShelf.lnk'
$key='HKCU:\Software\FrameShelf\Install'
$data=Join-Path $env:LOCALAPPDATA 'FrameShelf'
$existingData=Test-Path -LiteralPath $data
$testDir=[IO.Directory]::CreateDirectory((Join-Path (Split-Path $PSScriptRoot) ('out\installer-tests\'+[guid]::NewGuid().ToString('N')))).FullName
$ownedRegistry=@($key,'HKCU:\Software\Classes\FrameShelf.Image','HKCU:\Software\Classes\Applications\FrameShelf.exe','HKCU:\Software\FrameShelf\Capabilities')
if (@($wi.RelatedProducts($upgradeCode)).Count -gt 0 -or (Test-Path $program) -or (Test-Path $link) -or ($ownedRegistry | Where-Object { Test-Path $_ })) {
    throw 'A FrameShelf installation or registration is present. Use a clean account for this test.'
}
function RunInstaller($action,$target,$name,$expected=0,$extra="") {
    $log=Join-Path $testDir ($name+'.log')
    $p=Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "$action ""$target"" /qn /norestart /l*v ""$log"" $extra" -PassThru -Wait -WindowStyle Hidden
    if($p.ExitCode -ne $expected){throw "$name exited $($p.ExitCode); see $log"}
}
function Check($ok,$name){if(!$ok){throw "Failed: $name"}; Write-Output "OK $name"}
function CheckInstall($msi,$directory=$defaultDir) {
    $program = Join-Path $directory 'FrameShelf.exe'
    Check ((Get-ItemProperty -LiteralPath $key).InstallPath.TrimEnd('\') -eq $directory.TrimEnd('\')) 'installed location recorded'
    Check (Test-Path -LiteralPath (Join-Path $directory 'docs\QuickStart.txt')) 'quick start goes into docs'
    Check (Test-Path -LiteralPath (Join-Path $directory 'samples\Sample.jpg')) 'sample image goes into samples'
    if ($msi -eq $newer) {
        Check (Test-Path -LiteralPath (Join-Path $directory 'FrameShelfWebp.dll')) 'WebP decoder is beside the app'
        Check (Test-Path -LiteralPath (Join-Path $directory 'docs\WebP-Notices.txt')) 'WebP notices are installed'
    }
    Check (([Diagnostics.FileVersionInfo]::GetVersionInfo($program)).FileVersion -eq ((MsiProperty $msi ProductVersion)+'.0')) 'installed program version'
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
    Check ($shortcut.TargetPath -eq $program -and (Test-Path $link)) 'Start menu shortcut target'
    Check ((Get-ItemProperty -LiteralPath $key).PackagePath -eq $msi) 'release source points to the installed package'
    $command=(Get-Item 'HKCU:\Software\Classes\FrameShelf.Image\shell\open\command').GetValue('')
    Check ($command -eq ('"'+$program+'" "%1"')) 'quoted Explorer launch command'
    foreach ($ext in 'jpg','jpeg','png','webp'){
        $offers=(Get-Item "HKCU:\Software\Classes\.$ext\OpenWithProgids").GetValueNames()
        Check ($offers -contains 'FrameShelf.Image') "Open With .$ext"
    }
}
# Launch the installed executable from the chosen path, not the build tree.
function CheckInstalledWebp($directory) {
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
    $photo = Join-Path $testDir 'alpha.webp'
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
# Exercise the real installer dialog on the interactive Windows CI desktop.
function InstallThroughWizard($msi,$directory) {
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
    $log=Join-Path $testDir 'wizard.log'
    $p=Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "/i ""$msi"" /qf /norestart /l*v ""$log""" -PassThru
    $types=[System.Windows.Automation.AutomationElement]
    $scope=[System.Windows.Automation.TreeScope]
    $root=$types::RootElement
    $windowName=[System.Windows.Automation.PropertyCondition]::new($types::NameProperty,'FrameShelf Setup')
    function WaitElement($parent,$condition,$treeScope,$description) {
        $until=[DateTime]::UtcNow.AddSeconds(30)
        do {
            $result=$parent.FindFirst($treeScope,$condition)
            if ($result) { return $result }
            Start-Sleep -Milliseconds 200
        } while([DateTime]::UtcNow -lt $until)
        throw "Cannot find $description. See $log."
    }
    try {
        $dialog=WaitElement $root $windowName $scope::Children 'setup dialog'
        # Windows Installer native controls are not reliably exposed to UI Automation.
        # Use window messages to target the edit and button within this exact setup dialog.
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class InstallerControls {
    delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int limit);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr arg, StringBuilder text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr arg1, IntPtr arg2);
    public static string Caption(IntPtr hwnd) {
        var text = new StringBuilder(1024);
        SendMessage(hwnd, 0x000D, new IntPtr(text.Capacity), text);
        return text.ToString();
    }
    public static string Describe(IntPtr dialog) {
        var list = new List<string>();
        EnumChildWindows(dialog, (h,d) => { var n=new StringBuilder(128); GetClassName(h,n,n.Capacity); list.Add(n + ":" + Caption(h)); return true; }, IntPtr.Zero);
        return string.Join("; ",list);
    }
    public static IntPtr Find(IntPtr dialog, string type, string caption) {
        IntPtr found = IntPtr.Zero;
        EnumChildWindows(dialog, (hwnd, data) => {
            var name = new StringBuilder(128);
            GetClassName(hwnd, name, name.Capacity);
            if (name.ToString().IndexOf(type, StringComparison.OrdinalIgnoreCase) < 0 ||
                (!string.IsNullOrEmpty(caption) && Caption(hwnd).Replace("&","") != caption)) return true;
            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }
    public static void Text(IntPtr hwnd, string text) {
        SendMessage(hwnd, 0x000C, IntPtr.Zero, new StringBuilder(text));
    }
    public static bool Click(IntPtr hwnd) { return PostMessage(hwnd, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
}
'@
        $until=[DateTime]::UtcNow.AddSeconds(8)
        do {
            foreach ($window in $root.FindAll($scope::Children,$windowName)) {
                $handle=[IntPtr]$window.Current.NativeWindowHandle
                if ($handle -eq [IntPtr]::Zero) { continue }
                $edit=[InstallerControls]::Find($handle,'Edit','')
                if ($edit -ne [IntPtr]::Zero) { break }
            }
            if (!$edit -or $edit -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 200 }
        } while ((!$edit -or $edit -eq [IntPtr]::Zero) -and [DateTime]::UtcNow -lt $until)
        if (!$edit -or $edit -eq [IntPtr]::Zero) {
            foreach ($window in $root.FindAll($scope::Children,$windowName)) {
                Write-Output ("Setup controls: " + [InstallerControls]::Describe([IntPtr]$window.Current.NativeWindowHandle))
            }
            throw "Cannot locate the setup path field in the native dialog. See $log."
        }
        [InstallerControls]::Text($edit,$directory)
        if ([InstallerControls]::Caption($edit) -ne $directory) { throw "Setup path field rejected the typed path. See $log." }
        $install=[InstallerControls]::Find($handle,'Button','Install')
        if ($install -eq [IntPtr]::Zero -or ![InstallerControls]::Click($install)) { throw "Cannot press the Install button. See $log." }
        $until=[DateTime]::UtcNow.AddSeconds(35)
        $closed=$false
        do {
            $finished=$root.FindFirst($scope::Children,$windowName)
            if ($finished) {
                $h=[IntPtr]$finished.Current.NativeWindowHandle
                $button=[InstallerControls]::Find($h,'Button','Close')
                if ($button -ne [IntPtr]::Zero) { $closed=[InstallerControls]::Click($button) }
            }
            if (!$closed) { Start-Sleep -Milliseconds 200 }
        } while(!$closed -and [DateTime]::UtcNow -lt $until)
        if (!$closed -or !$p.WaitForExit(30000) -or $p.ExitCode -ne 0) { throw "Wizard did not complete. See $log." }
    } finally { if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() } }
}

$marker=Join-Path $data ('installer-test-'+[guid]::NewGuid().ToString('N')+'.txt')
try {
    RunInstaller '/i' $older 'baseline'
    CheckInstall $older
    [void][IO.Directory]::CreateDirectory($data)
    [IO.File]::WriteAllText($marker,'preserve')
    RunInstaller '/i' $newer 'upgrade'
    CheckInstall $newer
    Check ($wi.ProductState($oldCode) -ne 5 -and $wi.ProductState($newCode) -eq 5) 'one installed version after upgrade'
    Check ([IO.File]::ReadAllText($marker) -eq 'preserve') 'upgrade retains user data'
    RunInstaller '/i' $older 'downgrade' 1603
    Check ($wi.ProductState($newCode) -eq 5) 'downgrade blocked'
    RunInstaller '/x' $newCode 'uninstall'
    Check (!(Test-Path $program) -and !(Test-Path $link)) 'uninstall removes application and shortcut'
    foreach ($ext in 'jpg','jpeg','png','webp'){
        $k=Get-Item "HKCU:\Software\Classes\.$ext\OpenWithProgids" -ErrorAction SilentlyContinue
        Check (!$k -or $k.GetValueNames() -notcontains 'FrameShelf.Image') "uninstall removes .$ext registration"
    }
    Check ([IO.File]::ReadAllText($marker) -eq 'preserve') 'uninstall retains user data'
    $alternate=Join-Path $(if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { $env:TEMP }) ('FrameShelf Custom '+[guid]::NewGuid().ToString('N'))
    RunInstaller '/i' $older 'custom-command' 0 ('INSTALLDIR="'+$alternate+'"')
    CheckInstall $older $alternate
    Check (!(Test-Path -LiteralPath $program)) 'custom install does not use the default folder'
    RunInstaller '/i' $newer 'custom-upgrade'
    CheckInstall $newer $alternate
    Check ([IO.File]::ReadAllText($marker) -eq 'preserve') 'custom folder upgrade retains user data'
    RunInstaller '/x' $newCode 'custom-uninstall'
    Check (!(Test-Path -LiteralPath (Join-Path $alternate 'FrameShelf.exe')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'docs\QuickStart.txt')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'samples\Sample.jpg')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'FrameShelfWebp.dll')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'docs\WebP-Notices.txt'))) 'uninstall removes all packaged files from the chosen folder'
    InstallThroughWizard $newer $alternate
    CheckInstall $newer $alternate
    CheckInstalledWebp $alternate
    RunInstaller '/x' $newCode 'wizard-uninstall'
} finally {
    foreach ($code in @($oldCode,$newCode)) { if($wi.ProductState($code) -eq 5){RunInstaller '/x' $code 'cleanup'} }
    if([IO.File]::Exists($marker)){[IO.File]::Delete($marker)}
    if(!$existingData -and [IO.Directory]::Exists($data) -and [IO.Directory]::GetFileSystemEntries($data).Length -eq 0){[IO.Directory]::Delete($data,$false)}
}
