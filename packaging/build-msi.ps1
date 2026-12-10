[CmdletBinding()]
param([version]$ReleaseVersion = '1.1.8', [string]$ReleaseDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$ReleaseDirectory) { $ReleaseDirectory = Join-Path $root 'out\release' }
$release = [IO.Directory]::CreateDirectory($ReleaseDirectory).FullName
$work = [IO.Directory]::CreateDirectory((Join-Path $root ('out\package-work\' + [guid]::NewGuid().ToString('N')))).FullName
& (Join-Path $root 'build.ps1') -ReleaseVersion $ReleaseVersion -OutputDirectory $work
$exe = Join-Path $work 'FrameShelf.exe'
$packageName = "FrameShelf-$ReleaseVersion-x64.msi"
$msi = Join-Path $work $packageName
$cab = Join-Path $work 'payload.cab'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'content\QuickStart.txt') -Destination $work
Copy-Item -LiteralPath (Join-Path $root 'prototype\art\study-1.jpg') -Destination (Join-Path $work 'Sample.jpg')
$files = @(
    @{ Key = 'FrameShelf.exe'; Name = 'FrameShelf.exe'; Component = 'Application'; Version = "$ReleaseVersion.0" },
    @{ Key = 'QuickStart'; Name = 'QuickStart.txt'; Component = 'QuickStart'; Version = '' },
    @{ Key = 'Sample'; Name = 'Sample.jpg'; Component = 'Sample'; Version = '' },
    @{ Key = 'WebpDecoder'; Name = 'FrameShelfWebp.dll'; Component = 'WebpDecoder'; Version = '' },
    @{ Key = 'WebpNotices'; Name = 'WebP-Notices.txt'; Component = 'WebpNotices'; Version = '' }
)
$ddf = @('.OPTION EXPLICIT','.Set CabinetNameTemplate=payload.cab','.Set DiskDirectoryTemplate=.','.Set Cabinet=ON','.Set Compress=ON')
$ddf += $files | ForEach-Object { '"' + $_.Name + '" "' + $_.Key + '"' }
[IO.File]::WriteAllLines((Join-Path $work 'payload.ddf'), [string[]]$ddf, [Text.Encoding]::ASCII)
Push-Location -LiteralPath $work
try {
    & "$env:SystemRoot\System32\makecab.exe" /F payload.ddf
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $cab)) { throw "makecab failed ($LASTEXITCODE)." }
} finally { Pop-Location }

# Standard Windows Installer tables, authored as tab-separated IDT files.
function Table($name,$columns,$types,$keys,[string[]]$rows) {
    $lines = @($columns,$types,("$name|" + $keys)) + $rows
    $content = ($lines | ForEach-Object { $_.Replace('|',[char]9) }) -join [Environment]::NewLine
    [IO.File]::WriteAllText((Join-Path $work "$name.idt"),$content + [Environment]::NewLine,[Text.Encoding]::ASCII)
    try { $db.Import($work,"$name.idt") } catch { throw "Import of $name failed: $_" }
}

$installer = New-Object -ComObject WindowsInstaller.Installer
$db = $installer.OpenDatabase([string]$msi,3)
$sha = [Security.Cryptography.SHA256]::Create()
try { $bytes = $sha.ComputeHash([Text.Encoding]::ASCII.GetBytes("FrameShelf-x64-MSI-$ReleaseVersion")) } finally { $sha.Dispose() }
$product = [Guid]::new([byte[]]$bytes[0..15]).ToString('B').ToUpperInvariant()
$upgrade = '{EEA46355-95A2-4B3A-930C-03AD49EF4A44}'
$component = '{9ED7EBA9-C3CC-43CE-9BEC-DACA52F4E437}'

Table Property 'Property|Value' 's72|l0' 'Property' @(
    'ProductName|FrameShelf','Manufacturer|FrameShelf','ProductLanguage|1033',"ProductCode|$product",
    "ProductVersion|$ReleaseVersion","UpgradeCode|$upgrade",'INSTALLLEVEL|1','SecureCustomProperties|OLDPRODUCTS;NEWERPRODUCTS;INSTALLDIR'
)
Table Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' 'Directory' @(
    'TARGETDIR||SourceDir','LocalAppDataFolder|TARGETDIR|.','ProgramsDir|LocalAppDataFolder|Programs',
    'INSTALLDIR|ProgramsDir|FrameShelf','ProgramMenuFolder|TARGETDIR|.',
    'DOCSDIR|INSTALLDIR|docs','SAMPLESDIR|INSTALLDIR|samples'
)
Table Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' 'Component' @(
    "Application|$component|INSTALLDIR|260||InstallVersion",
    'QuickStart|{3641C065-8A74-42B2-8751-667E8D272EEF}|DOCSDIR|260||DocsInstalled',
    'Sample|{42FF8670-1A2B-4612-99D6-FC82EACD2019}|SAMPLESDIR|260||SampleInstalled',
    'WebpDecoder|{F563026F-7D18-4F92-B274-48BE28D707C9}|INSTALLDIR|256||WebpDecoder',
    'WebpNotices|{9CD450C2-A5AC-4EBD-82E2-21066E25D969}|DOCSDIR|256||WebpNotices'
)
Table Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' 'Feature' @('Main||FrameShelf||1|1|INSTALLDIR|0')
Table FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' @('Main|Application','Main|QuickStart','Main|Sample','Main|WebpDecoder','Main|WebpNotices')
$fileRows = for ($i = 0; $i -lt $files.Count; $i++) {
    $file = $files[$i]
    $size = (Get-Item -LiteralPath (Join-Path $work $file.Name)).Length
    "$($file.Key)|$($file.Component)|$($file.Name)|$size|$($file.Version)||512|$($i + 1)"
}
Table File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i2' 'File' $fileRows
Table Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' 'DiskId' @("1|$($files.Count)||#payload.cab||")
Table Shortcut 'Shortcut|Directory_|Name|Component_|Target|Arguments|Description|Hotkey|Icon_|IconIndex|ShowCmd|WkDir' 's72|s72|l128|s72|s72|S255|L255|I2|S72|I2|I2|S72' 'Shortcut' @(
    'StartMenu|ProgramMenuFolder|FrameShelf|Application|[#FrameShelf.exe]||FrameShelf Image Library||||1|INSTALLDIR'
)
$classes = 'Software\Classes'
$install = 'Software\FrameShelf\Install'
$app = "$classes\Applications\FrameShelf.exe"
$prog = "$classes\FrameShelf.Image"
$cap = 'Software\FrameShelf\Capabilities'
$cmd = '"[#FrameShelf.exe]" "%1"'
$reg = @(
    "InstallVersion|1|$install|Version|[ProductVersion]|Application",
    "PackagePath|1|$install|PackagePath|[OriginalDatabase]|Application",
    "InstallPath|1|$install|InstallPath|[INSTALLDIR]|Application",
    "DocsInstalled|1|$install|DocsInstalled|1|QuickStart",
    "SampleInstalled|1|$install|SampleInstalled|1|Sample",
    "Friendly|1|$app|FriendlyAppName|FrameShelf|Application",
    "Open|1|$app\shell\open\command||$cmd|Application",
    "TypeName|1|$prog||FrameShelf Image|Application",
    "TypeIcon|1|$prog\DefaultIcon||[#FrameShelf.exe],0|Application",
    "TypeOpen|1|$prog\shell\open\command||$cmd|Application",
    "CapName|1|$cap|ApplicationName|FrameShelf|Application",
    "CapDescription|1|$cap|ApplicationDescription|FrameShelf local image library|Application",
    "Registered|1|Software\RegisteredApplications|FrameShelf|$cap|Application"
)
foreach ($ext in 'png','jpg','jpeg','webp') {
    $reg += "Supported_$ext|1|$app\SupportedTypes|.$ext||Application"
    $reg += "OpenWith_$ext|1|$classes\.$ext\OpenWithProgids|FrameShelf.Image||Application"
    $reg += "Assoc_$ext|1|$cap\FileAssociations|.$ext|FrameShelf.Image|Application"
}
Table Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' 'Registry' $reg
# Remember the chosen folder for major upgrades and maintenance, without overriding an explicit INSTALLDIR.
# AppSearch queries Signature even for raw registry values, which must not have a signature row.
Table Signature 'Signature|FileName|MinVersion|MaxVersion|MinSize|MaxSize|MinDate|MaxDate|Languages' 's72|s255|S20|S20|I4|I4|I4|I4|S255' 'Signature' @()
Table RegLocator 'Signature_|Root|Key|Name|Type' 's72|i2|s255|S255|I2' 'Signature_' @("PriorInstall|1|$install|InstallPath|18")
Table AppSearch 'Property|Signature_' 's72|s72' 'Property|Signature_' @('PRIORINSTALLDIR|PriorInstall')
Table CustomAction 'Action|Type|Source|Target' 's72|i2|S72|L255' 'Action' @('RememberInstallDir|51|INSTALLDIR|[PRIORINSTALLDIR]')
Table Upgrade 'UpgradeCode|VersionMin|VersionMax|Language|Attributes|Remove|ActionProperty' 's38|S20|S20|S255|i4|S255|s72' 'UpgradeCode|VersionMin|VersionMax|Language|Attributes' @(
    "$upgrade||$ReleaseVersion||0||OLDPRODUCTS",
    "$upgrade|$ReleaseVersion|||2||NEWERPRODUCTS"
)
Table LaunchCondition 'Condition|Description' 's255|l255' 'Condition' @(
    'Installed OR NOT NEWERPRODUCTS|A newer version of FrameShelf is already installed.',
    'Installed OR VersionNT64|FrameShelf requires 64-bit Windows.'
)
$seqColumns = 'Action|Condition|Sequence'
$seqTypes = 's72|S255|I2'
$cost = @('CostInitialize||800','FileCost||900','CostFinalize||1000')
Table InstallExecuteSequence $seqColumns $seqTypes Action (@('FindRelatedProducts||25','AppSearch||50','RememberInstallDir|PRIORINSTALLDIR AND NOT INSTALLDIR|75','LaunchConditions||100','ValidateProductID||700') + $cost + @(
    'InstallValidate||1400','InstallInitialize||1500','RemoveExistingProducts|OLDPRODUCTS|1501','ProcessComponents||1600',
    'UnpublishFeatures||1800','RemoveRegistryValues||2600','RemoveShortcuts||3200','RemoveFiles||3500',
    'InstallFiles||4000','CreateShortcuts||4500','WriteRegistryValues||5000','RegisterUser||6000','RegisterProduct||6100',
    'PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600'
))
Table AdminExecuteSequence $seqColumns $seqTypes Action ($cost + @('InstallValidate||1400','InstallInitialize||1500','InstallAdminPackage||3900','InstallFiles||4000','InstallFinalize||6600'))

Table Dialog 'Dialog|HCentering|VCentering|Width|Height|Attributes|Title|Control_First|Control_Default|Control_Cancel' 's72|i2|i2|i2|i2|i4|l128|s50|S50|S50' Dialog @(
    'Welcome|50|50|340|216|3|FrameShelf Setup|Folder|Install|Cancel',
    'Finished|50|50|300|100|3|FrameShelf Setup|Close|Close|Close'
)
Table Control 'Dialog_|Control|Type|X|Y|Width|Height|Attributes|Property|Text|Control_Next|Help' 's72|s50|s20|i2|i2|i2|i2|i4|S50|L0|S50|L50' 'Dialog_|Control' @(
    'Welcome|Intro|Text|14|13|312|31|3||Install FrameShelf [ProductVersion] for your account. Choose a folder on a writable local drive. Your photo library stays where it is.||',
    'Welcome|DriveLabel|Text|14|50|55|13|3||Drive / folder:||',
    'Welcome|Drive|DirectoryCombo|73|47|253|65|131075|INSTALLDIR||Folders|',
    'Welcome|Folders|DirectoryList|14|69|312|79|7|INSTALLDIR||Folder|',
    'Welcome|FolderLabel|Text|14|158|52|13|3||Install path:||',
    'Welcome|Folder|PathEdit|73|154|253|17|7|INSTALLDIR||Install|',
    'Welcome|Install|PushButton|181|184|66|18|3||Install|Cancel|',
    'Welcome|Cancel|PushButton|260|184|66|18|3||Cancel|Drive|',
    'Finished|Message|Text|14|15|274|42|3||FrameShelf setup is complete.||',
    'Finished|Close|PushButton|220|65|65|18|3||Close|Close|'
)
Table ControlEvent 'Dialog_|Control_|Event|Argument|Condition|Ordering' 's72|s50|s50|l255|S255|I2' 'Dialog_|Control_|Event|Argument|Condition' @(
    'Welcome|Install|SetTargetPath|INSTALLDIR|1|1','Welcome|Install|EndDialog|Return|1|2','Welcome|Cancel|EndDialog|Exit|1|1','Finished|Close|EndDialog|Return|1|1'
)
Table InstallUISequence $seqColumns $seqTypes Action (@('FindRelatedProducts||25','AppSearch||50','RememberInstallDir|PRIORINSTALLDIR AND NOT INSTALLDIR|75','LaunchConditions||100') + $cost + @('Welcome|NOT Installed|1200','ExecuteAction||1300','Finished||-1'))
$view = $db.OpenView('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
$record = $installer.CreateRecord(2)
$record.StringData(1) = 'payload.cab'
$record.SetStream(2,[string]$cab)
$view.Execute($record)
$view.Close()
$summary = $db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(20))
foreach ($item in @(@(2,'Installation Database'),@(3,'FrameShelf'),@(4,'FrameShelf'),@(7,'x64;1033'),@(9,([guid]::NewGuid().ToString('B').ToUpperInvariant())),@(14,500),@(15,10))) {
    $summary.Property($item[0]) = $item[1]
}
$summary.Persist()
$db.Commit()
foreach ($com in @($summary,$view,$record,$db,$installer)) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($com) }
Copy-Item -LiteralPath $msi -Destination (Join-Path $release $packageName) -Force
# Publish the discovery index last, so it cannot refer to an unfinished package.
$index = Join-Path $release 'frameshelf-version.txt'
$tmp = $index + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
[IO.File]::WriteAllText($tmp,$ReleaseVersion.ToString(),[Text.Encoding]::ASCII)
if ([IO.File]::Exists($index)) { [IO.File]::Replace($tmp,$index,($tmp + '.previous')); [IO.File]::Delete($tmp + '.previous') } else { [IO.File]::Move($tmp,$index) }
Write-Output (Join-Path $release $packageName)
