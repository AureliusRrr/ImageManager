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
$program=Join-Path $env:LOCALAPPDATA 'Programs\FrameShelf\FrameShelf.exe'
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
function CheckInstall($msi) {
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
} finally {
    foreach ($code in @($oldCode,$newCode)) { if($wi.ProductState($code) -eq 5){RunInstaller '/x' $code 'cleanup'} }
    if([IO.File]::Exists($marker)){[IO.File]::Delete($marker)}
    if(!$existingData -and [IO.Directory]::Exists($data) -and [IO.Directory]::GetFileSystemEntries($data).Length -eq 0){[IO.Directory]::Delete($data,$false)}
}
