[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)

$ErrorActionPreference = 'Stop'
$version = '1.6.0'
$sha256 = 'e4ab7009bf0629fd11982d4c2aa83964cf244cffba7347ecd39019a9e38c4564'
$name = "libwebp-$version"
$root = Split-Path (Split-Path $PSScriptRoot)
$cache = Join-Path $root "out\native\$name"
[void][IO.Directory]::CreateDirectory($cache)
$archive = Join-Path $cache "$name.tar.gz"
if (!(Test-Path -LiteralPath $archive)) {
    $download = "$archive.download"
    try {
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Uri "https://storage.googleapis.com/downloads.webmproject.org/releases/webp/$name.tar.gz" -OutFile $download
        if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $sha256) { throw 'libwebp archive checksum mismatch.' }
        Move-Item -LiteralPath $download -Destination $archive
    } finally { Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue }
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $sha256) { throw 'libwebp archive checksum mismatch.' }
$source = Join-Path $cache $name
if (!(Test-Path -LiteralPath $source)) {
    $stage = Join-Path $cache ([Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($stage)
    try {
        & tar.exe -xzf $archive -C $stage
        if ($LASTEXITCODE) { throw "Extracting libwebp failed ($LASTEXITCODE)." }
        Move-Item -LiteralPath (Join-Path $stage $name) -Destination $source
    } finally { Remove-Item -LiteralPath $stage -Recurse -Force }
}
$cmake = (Get-Command cmake.exe -CommandType Application -TotalCount 1 -ErrorAction Stop).Source
$build = Join-Path $cache 'build-x64'
# -A x64 needs a Visual Studio generator even when CMake defaults to Ninja.
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$generator = @()
if (Test-Path -LiteralPath $vswhere) {
    # vswhere's productLineVersion can be a major number rather than a year.
    # Use the exact name advertised by CMake, preferring the newest compatible toolset.
    $versions = & $vswhere -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationVersion
    if ($versions) {
        $supported = (& $cmake -E capabilities | ConvertFrom-Json).generators
        if ($LASTEXITCODE) { throw 'Could not query the available CMake generators.' }
        $majors = $versions | ForEach-Object { ([version]$_).Major } | Sort-Object -Descending -Unique
        foreach ($major in $majors) {
            $match = $supported | Where-Object { $_.platformSupport -and $_.name -like "Visual Studio $major *" } | Select-Object -First 1
            if (!$match) { continue }
            $generator = @('-G', $match.name)
            $build = Join-Path $cache "build-x64-vs$major"
            break
        }
        if (!$generator.Count) { throw "CMake has no x64 generator for the installed Visual Studio versions ($majors). Update CMake." }
    }
}
& $cmake -S $PSScriptRoot -B $build @generator -A x64 "-DWEBP_SOURCE=$source" | Out-Host
if ($LASTEXITCODE) { throw "Configuring WebP decoder failed ($LASTEXITCODE)." }
& $cmake --build $build --config Release --target FrameShelfWebp --parallel | Out-Host
if ($LASTEXITCODE) { throw "Building WebP decoder failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath (Join-Path $build 'bin\FrameShelfWebp.dll') -Destination $Destination -Force
$copying = [IO.File]::ReadAllText((Join-Path $source 'COPYING'))
$patents = [IO.File]::ReadAllText((Join-Path $source 'PATENTS'))
[IO.File]::WriteAllText((Join-Path $Destination 'WebP-Notices.txt'), "$name`r`n`r`n$copying`r`n`r`n$patents")
