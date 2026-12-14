# Package-manager files

`packaging/` contains versioned winget manifests and separate Scoop and Chocolatey definitions. The latest checked-in manifests target 1.3.0. Public catalogs may list a different version. Keep these files until the stable 2.0.0 assets and checksums are public. Local previews and workflow artifacts cannot supply the final download URLs or checksums. They install the **portable ZIP**: the graphical installer has no silent mode, which winget and Chocolatey require. The app is unsigned, so Windows SmartScreen may ask for confirmation on first start.

After verifying the installer and portable ZIP against the **published** release, regenerate the manifests from its `SHA256SUMS.txt`. Enter the published version without a leading `v`.

```powershell
$version = Read-Host 'Published version (major.minor.patch)'
python scripts/update-packaging.py $version
if ($LASTEXITCODE -ne 0) { throw 'Package generation failed' }
winget validate --manifest "packaging/winget/manifests/v/vg2222/DesktopTools/$version"
```

Review the generated version, URLs and portable ZIP checksum before submission. The earlier manifests were checked with `winget validate`. **Not tested:** an actual `winget install`, `scoop install` or `choco install` run, and acceptance by the winget, Scoop or Chocolatey moderation teams.

## Publishing (needs the owner's accounts)

- **winget:** fork `microsoft/winget-pkgs`, copy `packaging/winget/manifests/v/vg2222/DesktopTools/<version>` to the same path, open a pull request. `wingetcreate update vg2222.DesktopTools --version <version> --urls <zip url> --submit` does this for later releases.
- **Scoop:** create a bucket repository (for example `vg2222/scoop-desktoptools`), add `packaging/scoop/desktoptools.json` as `bucket/desktoptools.json`, then `scoop bucket add desktoptools https://github.com/vg2222/scoop-desktoptools` and `scoop install desktoptools`. `autoupdate` keeps it current with Scoop's checkver tooling.
- **Chocolatey:** `choco pack packaging/chocolatey/desktoptools.nuspec`, then `choco push` with an API key from a chocolatey.org account. New packages are reviewed by moderators.

Nothing here is submitted automatically.

## ARM64

`./scripts/publish.ps1 -Runtime win-arm64` creates `artifacts/DesktopTools-win-arm64.zip` from the same sources with the ARM64 .NET runtime, ARM64 ONNX Runtime and SkiaSharp natives and the ARM64 build of ScreenRecorderLib. The executable and every native DLL were checked to carry the ARM64 machine type, but the build has **not been run on ARM hardware**. The graphical installer and the update check still use the x64 build, which Windows 11 ARM runs through emulation; the winget, Scoop and Chocolatey files above also point to the x64 ZIP. Release 1.2.8 also provides `DesktopTools-1.2.8-win-arm64-portable.zip` and `SHA256SUMS-ARM64.txt` for manual installation. The package-manager manifests remain on the x64 build; adding ARM64 entries needs separate package-manager acceptance testing.
