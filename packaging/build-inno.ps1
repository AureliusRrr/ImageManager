[CmdletBinding()]
param([version]$ReleaseVersion = '1.1.11', [string]$ReleaseDirectory, [string]$ISCC = $env:INNO_ISCC)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$ReleaseDirectory) { $ReleaseDirectory = Join-Path $root 'out\release' }
$release = [IO.Directory]::CreateDirectory($ReleaseDirectory).FullName
if (!$ISCC) {
    $candidate = Get-Command ISCC.exe -CommandType Application -TotalCount 1 -ErrorAction SilentlyContinue
    if ($candidate) { $ISCC = $candidate.Source }
    else { $ISCC = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
}
if (!(Test-Path -LiteralPath $ISCC -PathType Leaf)) { throw 'Install Inno Setup 6.7.4 or supply -ISCC.' }

$cache = [IO.Directory]::CreateDirectory((Join-Path $root 'out\inno-support')).FullName
$messages = Join-Path $cache 'ChineseSimplified.isl'
$languageHash = '7d544b9bb1d142cfa11f2e5d3cc8abe2e55f8e066c5124e3772675aa236e1278'
if (!(Test-Path -LiteralPath $messages)) {
    $temp = "$messages.download"
    try {
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 45 -Uri 'https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_4/Files/Languages/Unofficial/ChineseSimplified.isl' -OutFile $temp
        if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $languageHash) { throw 'Inno language checksum mismatch.' }
        Move-Item -LiteralPath $temp -Destination $messages
    } finally { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
}
if ((Get-FileHash -LiteralPath $messages -Algorithm SHA256).Hash -ne $languageHash) { throw 'Inno language checksum mismatch.' }
$work = [IO.Directory]::CreateDirectory((Join-Path $root ('out\inno-work\' + [guid]::NewGuid().ToString('N')))).FullName
& (Join-Path $root 'build.ps1') -ReleaseVersion $ReleaseVersion -OutputDirectory $work | Out-Host
& $ISCC "/DReleaseVersion=$ReleaseVersion" "/DReleaseDirectory=$release" "/DPayloadDirectory=$work" "/DChineseMessages=$messages" (Join-Path $PSScriptRoot 'FrameShelf.iss') | Out-Host
if ($LASTEXITCODE) { throw "Inno Setup compilation failed ($LASTEXITCODE)." }
$setup = Join-Path $release "FrameShelf-$ReleaseVersion-x64-Setup.exe"
if (!(Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'The Inno Setup executable is missing.' }
[IO.File]::WriteAllText((Join-Path $release 'frameshelf-version.txt'), $ReleaseVersion.ToString())
Write-Output $setup
