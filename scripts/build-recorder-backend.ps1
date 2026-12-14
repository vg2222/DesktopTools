[CmdletBinding()]
param(
    [string]$NativeRepositoryPath = (Join-Path $PSScriptRoot '../artifacts/ScreenRecorderLib'),
    [string]$MSBuildPath,
    [string]$PlatformToolset,
    [string]$TargetFrameworkRootPath,
    [string]$ImportLibraryDirectory
)
$ErrorActionPreference = 'Stop'
$revision = '646383234187efd3854e6b1069612b80c3ab9981'
# Applied in this order; they touch different files.
$patches = 'ScreenRecorderLib-7.0.1-bounded-frames.patch', 'ScreenRecorderLib-7.0.1-still-screen-timing.patch' |
    ForEach-Object { [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../patches/$_")) }
$NativeRepositoryPath = [IO.Path]::GetFullPath($NativeRepositoryPath)
if (-not (Test-Path -LiteralPath $NativeRepositoryPath)) {
    & git clone --depth 1 --branch v7.0.1 https://github.com/sskodje/ScreenRecorderLib.git $NativeRepositoryPath
    if ($LASTEXITCODE -ne 0) { throw 'Could not fetch the pinned recorder source.' }
}
$actual = & git -C $NativeRepositoryPath rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $actual -ne $revision) { throw "Expected ScreenRecorderLib v7.0.1 ($revision), found $actual. No source was reset." }
foreach ($patch in $patches) {
    & git -C $NativeRepositoryPath apply --check $patch 2>$null
    if ($LASTEXITCODE -eq 0) {
        & git -C $NativeRepositoryPath apply $patch
        if ($LASTEXITCODE -ne 0) { throw "Applying $(Split-Path $patch -Leaf) failed." }
    } else {
        & git -C $NativeRepositoryPath apply --reverse --check $patch 2>$null
        if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $patch -Leaf) conflicts with this checkout; no files were reset." }
    }
}
if (-not $MSBuildPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $MSBuildPath = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.ATL -find 'MSBuild/Current/Bin/MSBuild.exe' | Select-Object -First 1
    }
}
if (-not $MSBuildPath -or -not (Test-Path -LiteralPath $MSBuildPath)) { throw 'Install Visual C++/CLI, ATL and .NET Framework 4.8 targeting tools, or supply -MSBuildPath.' }
if (!$PlatformToolset) {
    $msbuildRoot = Split-Path (Split-Path (Split-Path $MSBuildPath -Parent) -Parent) -Parent
    $PlatformToolset = if (Test-Path (Join-Path $msbuildRoot 'Microsoft/VC/v180/Platforms/x64/PlatformToolsets/v145')) { 'v145' } else { 'v143' }
}
$arguments = @('ScreenRecorderLib/ScreenRecorderLib.vcxproj', '/m', '/p:Configuration=Release', '/p:Platform=x64', "/p:PlatformToolset=$PlatformToolset", '/v:minimal')
if ($TargetFrameworkRootPath) { $arguments += "/p:TargetFrameworkRootPath=$TargetFrameworkRootPath" }
$originalCL = $env:CL; $originalTrailingCL = $env:_CL_; $originalLink = $env:LINK
Push-Location $NativeRepositoryPath
try {
    # The upstream coroutine header predates C++20; use its existing compatibility mode.
    # Trim the checkout prefix from __FILE__ and keep only a bare PDB name so the DLL carries no local paths.
    $sourcePrefix = $NativeRepositoryPath.TrimEnd('\') + '\'
    $env:CL = "$originalCL /D_SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS /MP4 /d1trimfile:$sourcePrefix"
    $env:_CL_ = "$originalTrailingCL /Z7"
    $env:LINK = "$originalLink /PDBALTPATH:ScreenRecorderLib.pdb"
    if ($ImportLibraryDirectory) { $env:LINK += " /LIBPATH:`"$ImportLibraryDirectory`"" }
    & $MSBuildPath @arguments
    if ($LASTEXITCODE -ne 0) { throw "Native recorder build failed ($LASTEXITCODE)." }
    $binary = Join-Path $NativeRepositoryPath 'ScreenRecorderLib/bin/x64/Release/ScreenRecorderLib.dll'
    $hash = & (Join-Path $PSScriptRoot 'verify-recorder-backend.ps1') -Path $binary
    Write-Output "Recorder SHA-256: $hash"
    Write-Output "Recorder backend: $binary"
    Write-Output 'Use dotnet build with -p:RecorderBackendPath=<absolute DLL path> to test this backend. Installed files are not replaced by this script.'
} finally {
    Pop-Location
    $env:CL = $originalCL; $env:_CL_ = $originalTrailingCL; $env:LINK = $originalLink
}
