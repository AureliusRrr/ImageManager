[CmdletBinding()]
param(
    [Parameter(Mandatory)][long]$ArtifactId,
    [Parameter(Mandatory)][string]$ArchiveSha256,
    [Parameter(Mandatory)][string]$SourceCommit,
    [Parameter(Mandatory)][string]$Destination,
    [version]$ExpectedVersion = "1.1.16"
)
$ErrorActionPreference = 'Stop'
if (!$env:GH_TOKEN -or !$env:GITHUB_REPOSITORY) { throw 'This check requires a repository Actions token.' }
$uri = "https://api.github.com/repos/$env:GITHUB_REPOSITORY/actions/artifacts/$ArtifactId"
$headers = @{ Authorization = "Bearer $env:GH_TOKEN"; Accept = 'application/vnd.github+json' }
$metadata = Invoke-WebRequest -Uri $uri -Headers $headers -TimeoutSec 45 -SkipHttpErrorCheck
$zip = "$Destination.zip"
if ($metadata.StatusCode -eq 200 -and !(($metadata.Content | ConvertFrom-Json).expired)) {
    Invoke-WebRequest -Uri "$uri/zip" -Headers $headers -TimeoutSec 60 -OutFile $zip
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $ArchiveSha256) {
        throw "Historical installer archive $ArtifactId checksum mismatch."
    }
    Expand-Archive -LiteralPath $zip -DestinationPath $Destination
    Write-Output "Using verified original installer artifact $ArtifactId from $SourceCommit."
} elseif ($metadata.StatusCode -in 404,410 -or ($metadata.StatusCode -eq 200 -and ($metadata.Content | ConvertFrom-Json).expired)) {
    # Historical artifacts expire; keep the migration regression runnable afterwards.
    $source = "$Destination-source"
    git archive -o $zip $SourceCommit
    if ($LASTEXITCODE) { throw "Cannot archive $SourceCommit." }
    Expand-Archive -LiteralPath $zip -DestinationPath $source
    & (Join-Path $source 'packaging\build-inno.ps1') -ReleaseVersion $ExpectedVersion -ReleaseDirectory $Destination
    Write-Output "Original artifact $ArtifactId unavailable; rebuilt source $SourceCommit for this check."
} else {
    throw "Could not inspect historical installer artifact $ArtifactId (HTTP $($metadata.StatusCode))."
}
if (!(Test-Path -LiteralPath (Join-Path $Destination "FrameShelf-${ExpectedVersion}-x64-Setup.exe"))) {
    throw "Expected $ExpectedVersion Setup.exe was not found in the migration fixture."
}
