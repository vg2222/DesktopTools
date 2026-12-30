# Release preparation

## Source and documentation

- Keep build output, local release bundles, private notes, credentials and test captures out of Git. Ignore rules do not remove already tracked files; inspect the staged inventory before committing.
- Keep the five READMEs aligned. For a media refresh, render synthetic fixtures with `--github-gallery` into an ignored `GALLERY_OUT` folder. Run `scripts/prepare-readme-media.py` with the same folder to rebuild Home, editor and recorder images. The animated hero also needs `assets/readme/markdown.png`, `assets/readme/markdown-source.png` and `scripts/readme-slide.png`. Inspect all inputs for private content before running `scripts/make-readme-hero.py` with Pillow and ffmpeg.
- Confirm the project version, `v<version>` tag and `docs/releases/<version>.md` agree. Record compatibility boundaries rather than presenting unperformed hardware checks as passed.
- Check that private vulnerability reporting is enabled in GitHub settings. Review branch protection and Actions permissions before accepting contributions.
- To verify icon sources offline, run `./scripts/import-fluent-icons.ps1 -Source src/DesktopTools/Assets/Icons` with PowerShell 7 from a clean checkout. It rebuilds the WPF paths and attribution from the tracked SVGs and the three paths defined in the importer. `./scripts/generate-icon.ps1` rebuilds the app and website icons from `AppIcon.svg`. Check the resulting diff before packaging.
- Confirm that every relative Markdown link resolves in both the checkout and the package. `scripts/publish.ps1` copies an explicit documentation and media list and runs `scripts/verify-publish.ps1` on the staged folder. Keep source-only references as paths in code formatting unless the target is shipped.

## Final bundle

1. Run `./scripts/build-release.ps1` from PowerShell 7 with Git, Visual C++/CLI, ATL and the .NET Framework 4.8 targeting tools installed. It builds pinned ScreenRecorderLib 7.0.1 with the bounded-frame and still-screen patches. To reuse a tested build, set `RecorderBackendPath` to its absolute DLL path. The script checks the patch markers and compares the staged and archived DLL hashes with the selected build. The installer embeds that ZIP. Run `./scripts/verify-release.ps1` to check the bundle against `release.json` and the checksums. The default output is `App releases/<version>-preview`. Use a fresh `-OutputDirectory` and pass that path to verification with `-Directory` to keep prior builds.
2. Run `./scripts/verify-release.ps1` to check versioned filenames, metadata and SHA-256 hashes. This is an integrity check, not a claim that the app has passed hardware acceptance.
3. Verify installation, repair, update and uninstall in a disposable account or VM, including preservation of external media and the keep/delete data choices.
4. Review every entry in `src/DesktopTools/Assets/Models/catalog.json` that is new or changed since the last release: a person opens the publisher's page at the pinned revision and checks the licence, the revision, each file's URL, size and SHA-256, and that the bundled licence text in `Assets/Models/Licenses/` matches the publisher's. Entries for models marked Unclear or Rejected in `docs/ai-models.md` must not be in the catalog. Keep the "Optional models" table in `THIRD-PARTY-NOTICES.md` in line with the catalog.
5. Compare the final downloadable files with `SHA256SUMS.txt`, and keep the release notes aligned with the published assets. See [security checks](security-checks.md).

## GitHub publication

For version 2.1.1, complete the [release News pull request](news-and-security-updates.md#announce-desktoptools-211) after publication so existing installations receive the announcement.

The **Windows build and checks** workflow runs for pushes to `main`, pull requests and manual dispatches. It caches NuGet packages and checksum-pinned translation weights; model checksums are verified on every run, including cache hits. A newer run for the same branch or pull request cancels an older check run. Visible desktop, hardware and remote viewer acceptance checks remain manual.

Start **Build release** manually with **Publish** off to test a commit and download the bundle from Actions. The Windows runner builds the patched recorder once, checks that the application uses it, runs the test suites, then verifies the packaged recorder hash and source commit. Review the installer and portable ZIP before approving publication.

For publication, run **Build release** on the matching `v<version>` tag with **Publish** enabled. This builds a fresh bundle and publishes it as the latest stable release using `docs/releases/<version>.md`. After publication the workflow downloads all four assets, compares each with the file it built and verifies the checksums and recorder again. A failure at this stage leaves the release public and stops the News job. Inspect the live assets before retrying News. Pushing a tag alone does not publish. Website publication is separate.

The release includes the installer, portable ZIP, `SHA256SUMS.txt` and `release.json`. The updater needs the first three; see [update protocol](updates.md). Check that the latest-release badge and download links resolve to the intended stable version. No pending scan may be presented as a successful result.

After publication, download and verify both assets. Check README media/language links, release notes and update discovery. Full live update validation requires a second, higher published version.
