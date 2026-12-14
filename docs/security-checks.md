# Verify a download

Download `SHA256SUMS.txt` and either the setup EXE or portable ZIP from the **same [GitHub release](https://github.com/vg2222/DesktopTools/releases/latest)**. Save them together and open PowerShell in that folder. Enter the downloaded filename when prompted.

## SHA-256 checksums

```powershell
$file = Get-Item -LiteralPath (Read-Host 'Downloaded filename')
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash
$lines = Get-Content -LiteralPath '.\SHA256SUMS.txt'
$entry = @($lines | Where-Object { $_ -match ('^[0-9a-f]{64}  ' + [regex]::Escape($file.Name) + '$') })
if ($entry.Count -ne 1 -or $entry[0].Substring(0, 64) -ne $hash) {
    throw 'Missing, duplicate or mismatched checksum. Do not run this download.'
}
"SHA-256 matches $($file.Name)"
```

If the check fails, confirm that you chose the matching release and the original filename. Download both files again from that release.

A match establishes agreement with the published manifest. Both files come from GitHub, so this check cannot establish publisher identity independently. Current builds are unsigned, and Windows SmartScreen may show a prompt.
