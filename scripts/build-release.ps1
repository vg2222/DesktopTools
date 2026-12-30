[CmdletBinding()]
param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repo 'src/DesktopTools/DesktopTools.csproj'
[xml]$projectXml = Get-Content -LiteralPath $project -Raw
$version = [string]$projectXml.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+([.-][A-Za-z0-9.-]+)?$') { throw "Invalid project version: $version" }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = "App releases/${version}-preview" }

$releaseRoot = if ([IO.Path]::IsPathRooted($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) } else { [IO.Path]::GetFullPath((Join-Path $repo $OutputDirectory)) }
$repoRoot = [IO.Path]::GetFullPath($repo).TrimEnd('\') + '\'
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $repo 'artifacts')).TrimEnd('\') + '\'
if (-not $releaseRoot.StartsWith($repoRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Release output must stay inside the repository.' }
if ([IO.Path]::GetFileName($releaseRoot) -notmatch ('^' + [regex]::Escape($version) + '-preview(?:-[a-z0-9-]+)?$') -or
    [IO.Path]::GetFileName([IO.Path]::GetDirectoryName($releaseRoot)) -ne 'App releases') {
    throw "Release output must be App releases/${version}-preview."
}
if (Test-Path -LiteralPath $releaseRoot) { throw "Preview folder already exists: $releaseRoot. Preserve or move it before rebuilding." }

$recorder = $env:RecorderBackendPath
if (!$recorder) {
    & (Join-Path $PSScriptRoot 'build-recorder-backend.ps1')
    $recorder = Join-Path $repo 'artifacts/ScreenRecorderLib/ScreenRecorderLib/bin/x64/Release/ScreenRecorderLib.dll'
}
$recorder = (Get-Item -LiteralPath $recorder).FullName
$verifyRecorder = Join-Path $PSScriptRoot 'verify-recorder-backend.ps1'
$recorderHash = & $verifyRecorder -Path $recorder
Write-Host "Release recorder SHA-256: $recorderHash"

$archiveName = "DesktopTools-$version-win-x64-portable.zip"
$stageArchiveName = 'portable-' + [Guid]::NewGuid().ToString('N') + '.zip'
$artifactArchive = Join-Path $repo ('artifacts/' + $stageArchiveName)
$before = @(Get-ChildItem -LiteralPath (Join-Path $repo 'artifacts') -Directory -Filter 'publish-*' | ForEach-Object FullName)
$previousRecorder = $env:RecorderBackendPath
try {
    $env:RecorderBackendPath = $recorder
    & (Join-Path $PSScriptRoot 'publish.ps1') -ArchiveName $stageArchiveName
    if ($LASTEXITCODE -ne 0) { throw "Portable publish failed with exit code $LASTEXITCODE." }
} finally { $env:RecorderBackendPath = $previousRecorder }
$portableSource = Get-ChildItem -LiteralPath (Join-Path $repo 'artifacts') -Directory -Filter 'publish-*' |
    Where-Object { $_.FullName -notin $before } | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $portableSource) { throw 'Could not identify the new portable staging directory.' }
$portableSource = Join-Path $portableSource.FullName 'DesktopTools-win-x64'
if (-not (Test-Path -LiteralPath (Join-Path $portableSource 'DesktopTools.exe'))) { throw 'Published executable is missing.' }
$null = & $verifyRecorder -Path (Join-Path $portableSource 'ScreenRecorderLib.dll') -ExpectedHash $recorderHash
# The installer embeds this exact archive. Check the payload before invoking its build.
$null = & $verifyRecorder -Archive $artifactArchive -ExpectedHash $recorderHash

& (Join-Path $portableSource 'DesktopTools.exe') --smoke
if ($LASTEXITCODE -ne 0) { throw "Published smoke check failed with exit code $LASTEXITCODE." }
$smokeOutput = Join-Path $portableSource 'artifacts'
if (Test-Path -LiteralPath $smokeOutput) {
    $resolvedSmokeOutput = [IO.Path]::GetFullPath($smokeOutput)
    if (-not $resolvedSmokeOutput.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Smoke output escaped the artifacts directory.' }
    Remove-Item -LiteralPath $resolvedSmokeOutput -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $releaseRoot | Out-Null

$portableFolder = Join-Path $releaseRoot 'DesktopTools-portable'
Copy-Item -LiteralPath $portableSource -Destination $portableFolder -Recurse
$portableArchive = Join-Path $releaseRoot $archiveName
Copy-Item -LiteralPath $artifactArchive -Destination $portableArchive

$installerStage = Join-Path $repo ('artifacts/installer-' + [Guid]::NewGuid().ToString('N'))
$uninstallOutput = Join-Path $installerStage 'uninstall'
$setupOutput = Join-Path $installerStage 'setup'
New-Item -ItemType Directory -Force -Path $installerStage | Out-Null
try {
    $installerProject = Join-Path $repo 'installer/DesktopTools.Installer.csproj'
    & dotnet publish $installerProject -c Release -r win-x64 --self-contained true -p:NuGetAudit=false -p:InstallerMode=Uninstall -p:InstallerVersion=$version -o $uninstallOutput
    if ($LASTEXITCODE -ne 0) { throw "GUI uninstaller publish failed with exit code $LASTEXITCODE." }
    $uninstaller = Join-Path $uninstallOutput 'DesktopTools.Installer.exe'
    if (-not (Test-Path -LiteralPath $uninstaller)) { throw 'GUI uninstaller executable is missing.' }
    & dotnet publish $installerProject -c Release -r win-x64 --self-contained true -p:NuGetAudit=false -p:InstallerMode=Setup -p:InstallerVersion=$version "-p:PayloadZip=$portableArchive" "-p:UninstallerExe=$uninstaller" -o $setupOutput
    if ($LASTEXITCODE -ne 0) { throw "GUI setup publish failed with exit code $LASTEXITCODE." }
    $builtSetup = Join-Path $setupOutput 'DesktopTools.Installer.exe'
    if (-not (Test-Path -LiteralPath $builtSetup)) { throw 'GUI setup executable is missing.' }
    # Check both resources and exercise the real setup transaction in an isolated folder.
    $payloadHash = (Get-FileHash -LiteralPath $portableArchive -Algorithm SHA256).Hash
    $uninstallHash = (Get-FileHash -LiteralPath $uninstaller -Algorithm SHA256).Hash
    $check = Start-Process -FilePath $builtSetup -ArgumentList @('--verify-package', $payloadHash, $uninstallHash) -Wait -PassThru -WindowStyle Hidden
    if ($check.ExitCode -ne 0) { throw "Setup package verification failed with exit code $($check.ExitCode)." }
    $setup = Join-Path $releaseRoot "DesktopTools-$version-win-x64-setup.exe"
    Copy-Item -LiteralPath $builtSetup -Destination $setup
}
finally {
    $resolvedInstallerStage = [IO.Path]::GetFullPath($installerStage)
    if (-not $resolvedInstallerStage.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Installer staging escaped the artifacts directory.' }
    if (Test-Path -LiteralPath $resolvedInstallerStage) { Remove-Item -LiteralPath $resolvedInstallerStage -Recurse -Force }
}

$releaseNotes = Join-Path $repo "docs/releases/$version.md"
Copy-Item -LiteralPath $releaseNotes -Destination (Join-Path $releaseRoot 'RELEASE-NOTES.md')
$readme = @"
DesktopTools $version

Recommended: DesktopTools-$version-win-x64-setup.exe
Portable:    $archiveName or the DesktopTools-portable folder

The installer is per-user, lets you choose a writable installation folder, creates Start Menu and Desktop shortcuts, and registers an uninstaller. Existing installations offer update, repair and uninstall. Uninstall keeps notes and settings by default, with an explicit option to delete DesktopTools-managed data. External original media is preserved. The default location requires no administrator rights.

Updates: Settings > Updates checks stable GitHub releases at startup and hourly by default, with configurable intervals or an off switch. Background updating confirms restart and unsaved-work loss before downloading a checksum-verified installer. Portable builds update in place without installing. Keep them in a dedicated writable folder. If files have been added or changed, extract the new ZIP to a fresh folder.

This release is unsigned. Windows SmartScreen may show a warning. Verify SHA256SUMS.txt before running downloaded files.

Requirements: Windows 11 x64. Screen recording, offline translation and image background removal require Microsoft Visual C++ x64 Redistributable. Recording and video editing use Windows Media Foundation. Setup checks the Visual C++ runtime and offers Microsoft's official download page when missing. Choose x64 and run Microsoft's installer, then return and select Check again. Other tools remain usable without it. The runtime is licensed separately and is not bundled or silently installed by DesktopTools.

Before publishing: open DesktopTools > Diagnostics to review native components, Windows OCR languages and shortcut conflicts. Search from Settings opens each tool's own settings page.
Project: https://github.com/vg2222/DesktopTools
"@
Set-Content -LiteralPath (Join-Path $releaseRoot 'README.txt') -Value $readme -Encoding utf8

$assets = @(
    Get-Item -LiteralPath (Join-Path $releaseRoot "DesktopTools-$version-win-x64-setup.exe")
    Get-Item -LiteralPath $portableArchive)
$checksums = foreach ($asset in $assets) { '{0}  {1}' -f (Get-FileHash -LiteralPath $asset.FullName -Algorithm SHA256).Hash, $asset.Name }
Set-Content -LiteralPath (Join-Path $releaseRoot 'SHA256SUMS.txt') -Value $checksums -Encoding ascii
$commit = $null
$resolvedCommit = & git -C $repo rev-parse --verify HEAD 2>$null
if ($LASTEXITCODE -eq 0) { $commit = $resolvedCommit.Trim() }
$sourceModified = @(& git -C $repo status --porcelain --untracked-files=normal).Count -gt 0
if ($sourceModified) { $commit = $null }
$metadata = [ordered]@{
    product = 'DesktopTools'; version = $version; platform = 'Windows 11 x64'; generatedUtc = [DateTime]::UtcNow.ToString('o')
    installer = $assets[0].Name; portableArchive = $assets[1].Name; portableFolder = 'DesktopTools-portable'
    signed = $false; commit = $commit; sourceModified = $sourceModified; recorderSha256 = $recorderHash
}
$metadata | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $releaseRoot 'release.json') -Encoding utf8
# Keep only the reviewable bundle; the publish output and intermediate ZIP are reproducible.
$resolvedPublishStage = [IO.Path]::GetFullPath((Split-Path $portableSource -Parent))
if (-not $resolvedPublishStage.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($resolvedPublishStage) -notlike 'publish-*') { throw 'Publish staging escaped the artifacts directory.' }
if ((Get-FileHash -LiteralPath $artifactArchive -Algorithm SHA256).Hash -ne
    (Get-FileHash -LiteralPath $portableArchive -Algorithm SHA256).Hash) { throw 'Portable archive copy differs from staging.' }
Remove-Item -LiteralPath $resolvedPublishStage -Recurse -Force
Remove-Item -LiteralPath ([IO.Path]::GetFullPath($artifactArchive)) -Force
Write-Host "Release folder: $releaseRoot"
Get-ChildItem -LiteralPath $releaseRoot | Select-Object Name, Length
