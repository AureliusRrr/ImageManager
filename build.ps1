[CmdletBinding()]
param([string]$Compiler, [switch]$SmokeTest, [version]$ReleaseVersion = '1.2.0', [string]$OutputDirectory, [switch]$SystemWebpOnly)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!$Compiler) {
    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $install = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
        if ($install) {
            $candidate = Join-Path $install 'MSBuild\Current\Bin\Roslyn\csc.exe'
            if (Test-Path -LiteralPath $candidate) { $Compiler = $candidate }
        }
    }
}
if (!$Compiler) { throw 'Install Visual Studio Build Tools with MSBuild, or pass the path to Roslyn csc.exe with -Compiler.' }

if ($ReleaseVersion.Build -lt 0 -or $ReleaseVersion.Build -gt 65534 -or $ReleaseVersion.Major -gt 255 -or $ReleaseVersion.Minor -gt 255 -or $ReleaseVersion.Revision -ne -1) {
    throw 'Use a three-part MSI version within 255.255.65534.'
}
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $root 'out' }
[void][System.IO.Directory]::CreateDirectory($out)
$references = @(
    'System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Xaml.dll', 'System.Windows.Forms.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll'
) | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$target = Join-Path $out 'FrameShelf.exe'
$startup = @('/target:winexe', '/main:FrameShelf.Program')
if ($SmokeTest) {
    $testOut = Join-Path $out 'smoke'
    [void][System.IO.Directory]::CreateDirectory($testOut)
    $target = Join-Path $testOut 'FrameShelf.exe'
    $startup = @('/target:exe', '/main:FrameShelf.Smoke')
    $sources += Join-Path $root 'tests\Smoke.cs'
    $sources += Join-Path $root 'tests\DesktopTextCapture.cs'
    $references += '/reference:' + (Join-Path $framework 'System.Drawing.dll')
    $references += @('UIAutomationProvider.dll', 'UIAutomationTypes.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
}
$versionFile = Join-Path (Split-Path $target) 'Version.g.cs'
# CI builds can share a release version; stamp the exact checked-out commit separately.
$information = $ReleaseVersion.ToString()
if ($env:GITHUB_SHA -match '^[0-9a-fA-F]{40}$') { $information += '+g' + $env:GITHUB_SHA.ToLowerInvariant() }
[IO.File]::WriteAllLines($versionFile, [string[]]@(
    ('[assembly:System.Reflection.AssemblyVersion("{0}.0")]' -f $ReleaseVersion)
    ('[assembly:System.Reflection.AssemblyInformationalVersion("{0}")]' -f $information)
    '[assembly:System.Reflection.AssemblyProduct("FrameShelf")]'
    '[assembly:System.Reflection.AssemblyDescription("FrameShelf Image Library")]'
))
& $Compiler /nologo /noconfig @startup /platform:x64 /codepage:65001 /optimize+ "/out:$target" @references "/win32manifest:$root\src\FrameShelf.manifest" "/win32icon:$root\src\branding\FrameShelf-studio.ico" "/resource:$root\src\branding\FrameShelf-studio.ico,FrameShelf.ico" "/resource:$root\src\Theme.xaml,Theme.xaml" "/resource:$root\src\Shell.xaml,Shell.xaml" $versionFile @sources
if ($LASTEXITCODE) { throw "Compilation failed ($LASTEXITCODE)." }
if (!$SystemWebpOnly) {
    & (Join-Path $root 'native\webp\build.ps1') -Destination (Split-Path $target)
} else {
    foreach ($name in 'FrameShelfWebp.dll','WebP-Notices.txt') {
        Remove-Item -LiteralPath (Join-Path (Split-Path $target) $name) -Force -ErrorAction SilentlyContinue
    }
}
Write-Output $target
