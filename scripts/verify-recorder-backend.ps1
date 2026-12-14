[CmdletBinding(DefaultParameterSetName='File')]
param(
    [Parameter(Mandatory, ParameterSetName='File')][string]$Path,
    [Parameter(Mandatory, ParameterSetName='Archive')][string]$Archive,
    [ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedHash
)
$ErrorActionPreference = 'Stop'
if ($PSCmdlet.ParameterSetName -eq 'Archive') {
    $zip = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $Archive).FullName)
    try {
        $entries = @($zip.Entries | Where-Object { $_.FullName.Replace('\','/') -eq 'DesktopTools-win-x64/ScreenRecorderLib.dll' })
        if ($entries.Count -ne 1) { throw 'Expected exactly one x64 recorder DLL in the portable ZIP.' }
        $stream = $entries[0].Open()
        $buffer = [IO.MemoryStream]::new()
        try { $stream.CopyTo($buffer); $bytes = $buffer.ToArray() }
        finally { $stream.Dispose(); $buffer.Dispose() }
    } finally { $zip.Dispose() }
} else {
    $bytes = [IO.File]::ReadAllBytes((Get-Item -LiteralPath $Path).FullName)
}
$hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
if ($ExpectedHash -and $hash -ne $ExpectedHash) { throw "Recorder SHA-256 mismatch. Expected $ExpectedHash, found $hash." }

# The pinned 7.0.1 patches add the pool diagnostic and remove the old stale-frame flush.
# Check the binary as well as the hash so a stock DLL cannot serve as its own baseline.
$strings = [Text.Encoding]::Unicode.GetString($bytes)
if (!$strings.Contains('Encoder surface pool dropped %llu video frames') -or
    $strings.Contains('Flushed ID3D11DeviceContext')) {
    throw 'Recorder lacks the bounded-frame or still-screen patch. Run scripts/build-recorder-backend.ps1.'
}
$ascii = [Text.Encoding]::ASCII.GetString($bytes)
foreach ($prefix in @([IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent)), $env:USERPROFILE)) {
    if ($prefix -and ($ascii.Contains($prefix, [StringComparison]::OrdinalIgnoreCase) -or
        $strings.Contains($prefix, [StringComparison]::OrdinalIgnoreCase))) { throw 'Recorder contains a local build path.' }
}
Write-Output $hash
