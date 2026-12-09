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
function RunInstaller($action,$target,$name,$expected=0) {
    $log=Join-Path $testDir ($name+'.log')
    $p=Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "$action ""$target"" /qn /norestart /l*v ""$log""" -PassThru -Wait -WindowStyle Hidden
    if($p.ExitCode -ne $expected){throw "$name exited $($p.ExitCode); see $log"}
}
function Check($ok,$name){if(!$ok){throw "Failed: $name"}; Write-Output "OK $name"}
function CheckInstall($msi,$directory=$defaultDir) {
    $program = Join-Path $directory 'FrameShelf.exe'
    Check ((Get-ItemProperty -LiteralPath $key).InstallPath.TrimEnd('\') -eq $directory.TrimEnd('\')) 'installed location recorded'
    Check (Test-Path -LiteralPath (Join-Path $directory 'docs\QuickStart.txt')) 'quick start goes into docs'
    Check (Test-Path -LiteralPath (Join-Path $directory 'samples\Sample.jpg')) 'sample image goes into samples'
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
        # MSI PathEdit is a special native control and may not expose UIA's Edit pattern.
        # The authored dialog focuses it first; type a new absolute path as a user would.
        Add-Type -AssemblyName System.Windows.Forms
        $dialog.SetFocus()
        [System.Windows.Forms.SendKeys]::SendWait('{HOME}+{END}')
        Set-Clipboard -Value $directory
        [System.Windows.Forms.SendKeys]::SendWait('^v')
        [System.Windows.Forms.SendKeys]::SendWait('{TAB}')
        $install=[System.Windows.Automation.PropertyCondition]::new($types::NameProperty,'Install')
        (WaitElement $dialog $install $scope::Descendants 'Install button').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $success=[System.Windows.Automation.PropertyCondition]::new($types::NameProperty,'FrameShelf setup is complete.')
        $close=[System.Windows.Automation.PropertyCondition]::new($types::NameProperty,'Close')
        $until=[DateTime]::UtcNow.AddSeconds(35)
        $closed=$false
        do {
            $finished=$root.FindFirst($scope::Children,$windowName)
            if ($finished -and $finished.FindFirst($scope::Descendants,$success)) {
                $button=$finished.FindFirst($scope::Children,$close)
                if ($button) {
                    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                    $closed=$true
                }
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
    InstallThroughWizard $older $alternate
    CheckInstall $older $alternate
    Check (!(Test-Path -LiteralPath $program)) 'custom install does not use the default folder'
    RunInstaller '/i' $newer 'custom-upgrade'
    CheckInstall $newer $alternate
    Check ([IO.File]::ReadAllText($marker) -eq 'preserve') 'custom folder upgrade retains user data'
    RunInstaller '/x' $newCode 'custom-uninstall'
    Check (!(Test-Path -LiteralPath (Join-Path $alternate 'FrameShelf.exe')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'docs\QuickStart.txt')) -and
        !(Test-Path -LiteralPath (Join-Path $alternate 'samples\Sample.jpg'))) 'uninstall removes all packaged files from the chosen folder'
} finally {
    foreach ($code in @($oldCode,$newCode)) { if($wi.ProductState($code) -eq 5){RunInstaller '/x' $code 'cleanup'} }
    if([IO.File]::Exists($marker)){[IO.File]::Delete($marker)}
    if(!$existingData -and [IO.Directory]::Exists($data) -and [IO.Directory]::GetFileSystemEntries($data).Length -eq 0){[IO.Directory]::Delete($data,$false)}
}
