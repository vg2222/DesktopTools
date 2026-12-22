# DesktopTools website

This is a static website for DesktopTools with no runtime dependencies, build step or third-party scripts. It uses the app's existing Fluent icon assets and real app screenshots.

To preview it locally, serve this directory with any static HTTP server. For example, from `website/` run `python -m http.server 8000` and open `http://localhost:8000`.

The site does not publish automatically. After review and approval, set the repository's GitHub **Settings → Pages → Build and deployment → Source** to **GitHub Actions**, then manually run `.github/workflows/pages.yml` from the Actions tab. GitHub will show the published URL after the workflow succeeds.

Both download buttons open the latest GitHub release, where visitors can choose the installer or portable ZIP. To update website text, edit the relevant HTML page and all five language dictionaries in `site.js`, keeping the same keys in English order. Translate screenshot alt text and accessible labels as well as visible copy. The English HTML is the no-JavaScript fallback.

The home page pairs the download links with a screenshot of the app, followed by these sections:

- `#features`: four chapters (screenshots, recording, presenting and text). A sticky video follows the active chapter on desktop. Narrow screens show each video under its description. The page never intercepts the wheel.
- `#privacy`: local processing, free features, open source and account-free use, plus the limits of capture exclusion.
- A list of six additional tools.
- `#faq`: seven native `details` disclosures.
- `#download`: a final download button and links to checksums and source contributions.

The header links to Features, Privacy, FAQ and the separate Support page. The responsive layout uses self-hosted Inter with system fallbacks, graphite surfaces, white controls and silver highlights. Run `python scripts/prepare-web-fonts.py` with fonttools and brotli installed to rebuild the Latin and Cyrillic WOFF2 fonts from the app assets. Scrolling is native. Smooth anchor navigation and transitions respect reduced motion; content stays visible without JavaScript or IntersectionObserver.

Search and sharing metadata use `https://www.desktoptools.cc/` as the canonical URL. `index.html` contains Open Graph tags for Discord, Telegram, Reddit and other link previews, plus a large X card and truthful `SoftwareApplication` structured data. The social image is `images/social-preview.png` (1200 × 630), built from the gallery home render by `python scripts/make-social-preview.py`; keep its dimensions and metadata in sync. `sitemap.xml` lists both canonical pages. If the site moves again, update every absolute URL in `index.html`, `sitemap.xml` and `tests/website-seo.test.cjs` before publishing.

After publishing, verify the URL-prefix property in Google Search Console and submit `https://www.desktoptools.cc/sitemap.xml`. Google may take time to crawl and index the page, and neither metadata nor a submitted sitemap guarantees a search result. The five language choices currently render client-side from one HTML page; they are not separate localized pages for search indexing. Link-preview services may cache older images and metadata for a while.

## New Year artwork

From December 1 through January 14 local time, the home and support pages use the app's winter backdrop. Snow falls while the scene is visible and pauses when the tab or scene is hidden. Reduced motion disables snowfall. Forced colors, disabled JavaScript, and dates outside the season keep the standard presentation. To refresh the WebP after changing the illustration, run `ffmpeg -i src/DesktopTools/Assets/Winter/backdrop.png -c:v libwebp -quality 86 -compression_level 6 website/images/winter.webp` from the repository root.

## Screenshots and demo videos

`images/screens/home.webp` is the wide hero image. It comes from `home-wide.png`, a 2× render of the 1440 × 810 Home window from the `--github-gallery` integration harness (`docs/screenshots/gallery/`); these are real application windows with clean demo content, not mockups or personal desktop captures. From the repository root on Windows, regenerate the gallery with:

```powershell
dotnet run --project tests/DesktopTools.IntegrationTests/DesktopTools.IntegrationTests.csproj -c Release -p:NuGetAudit=false -- --github-gallery
```

`scripts/capture-screenshots.ps1` runs that harness and packages the gallery index. The generated gallery directory is ignored by Git. Run `python scripts/prepare-readme-media.py` followed by `python scripts/make-social-preview.py` to refresh the README and link preview. To regenerate the website's localized screenshots, run the following in a fresh PowerShell session from the repository root. Keep the HTML dimensions in sync.

```powershell
$env:GALLERY_WEBSITE_ONLY = '1'
foreach ($locale in 'en','ru','de','fr','es') {
    $env:GALLERY_LANGUAGE = $locale
    $env:GALLERY_OUT = Join-Path $PWD "artifacts/website-locales/$locale"
    dotnet run --project tests/DesktopTools.IntegrationTests -c Release --no-build -- --github-gallery
    if ($LASTEXITCODE) { throw "Gallery failed: $locale" }
}
python scripts/prepare-website-media.py
```

The feature chapters use short screen recordings in `videos/`, recorded against local demo pages with made-up data:

| Chapter | Video |
| --- | --- |
| Screenshots | `01-screenshot.mp4`, then `03-check-screenshot.mp4` |
| Text | `02-extract-text.mp4` |
| Recording | `04-recording.mp4` |
| Presenting | `05-present.mp4` |

Each clip has a `.webp` poster made from its first frame. Encode new clips without audio as H.264 with `-crf 26 -pix_fmt yuv420p -movflags +faststart`, keep them under about 3 MB, and review every frame for personal content (file dialogs, folder names, notifications, account names) before committing. Videos are muted, play only while visible, and step through `data-sources` in order; with reduced motion they stay paused and show controls. Update the alt text keys `shotEditor`, `shotRecorder`, `shotTeleprompter` and `shotText` in every dictionary if a clip changes.

## Website checks

From the repository root, run every website check in PowerShell:

```powershell
Get-ChildItem tests/website*.test.cjs | ForEach-Object {
    node $_.FullName
    if ($LASTEXITCODE -ne 0) { throw "Failed: $($_.Name)" }
}
```

`website.test.cjs` checks sections, screenshots, inline demos, FAQ markup, all five translation dictionaries on both pages, local HTML/CSS assets, reduced motion, text contrast, the app icon and manual-only publishing. `website-interactions.test.cjs` checks language switching, translated alt text and labels, language-preserving links, header scrolling and reveal behavior. `website-navigation.test.cjs` checks navigation targets and both download links. `website-support.test.cjs` checks community links and native scrolling. `website-seo.test.cjs` checks search and sharing metadata, the sitemap and preview-image dimensions.
