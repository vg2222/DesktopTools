# Announcements and security updates

Use the bell to preview recent items. Open **Notifications** to read the full list, choose **Check for notifications** or turn **Check for notifications automatically** on or off. With automatic checks enabled, DesktopTools checks this repository's public `news/announcements.json` once an hour while running. The check is separate from automatic release checks. Background failures are silent; the bundled or last successfully fetched items remain available in the running app. No screenshots, notes or recordings are sent with a news check.

Ordinary announcements appear once as a DesktopTools notification and stay on the Notifications page. Opening the page clears their unread indicator. Keep each item short and provide translations for the [12 interface languages](localization.md). The feed is limited to 20 entries and 64 KiB. Links can point only inside `https://github.com/vg2222/DesktopTools`; DesktopTools formats announcement text locally. Links and buttons open only after a click. Images stay inert.

## Announce DesktopTools 2.1.1

The [translated announcement](https://github.com/vg2222/DesktopTools/blob/main/news/release-2.1.1.json) stays outside the live feed until publication. The [release News workflow](https://github.com/vg2222/DesktopTools/blob/main/.github/workflows/release-news.yml) runs after stable publication or through **Build release** for the v2.1.1 tag. It verifies the latest release, installer, ZIP, checksums and release metadata, then uses GitHub’s publication time. If an asset was missing, rerun **Prepare DesktopTools 2.1.1 News** after uploading it.

The workflow prepares the `news/desktoptools-2-1-1` branch. Open the comparison link in the job summary to create the pull request. If the optional repository secret `NEWS_PR_TOKEN` is configured with repository contents and pull request write permissions, the workflow creates a draft PR instead. Check the translations, mark it ready and merge after required checks. Only the merge updates the feed for existing installations. Repeated runs leave an already published notice alone.

Run `node --test tests/release-news.test.cjs` to test the release gate without changing the public feed.

## Publish an announcement

Create a branch, edit `news/announcements.json`, and open a pull request into the protected `main` branch. Add an item to the `items` array with a unique lowercase ID, the actual UTC publication time, `kind: "news"`, a short title and message, and an optional repository link. Include English in both fields. The app uses it when another translation is missing. Titles are limited to 100 characters and messages to 500. The following example shows a subset of languages.

```json
{
  "id": "new-guide-2026-10-01",
  "kind": "news",
  "publishedUtc": "2026-10-01T12:00:00Z",
  "title": { "en": "New guide", "ru": "Новое руководство", "de": "Neue Anleitung", "fr": "Nouveau guide", "es": "Nueva guía" },
  "message": { "en": "Read the new DesktopTools guide.", "ru": "Прочитайте новое руководство DesktopTools.", "de": "Lesen Sie die neue DesktopTools-Anleitung.", "fr": "Découvrez le nouveau guide DesktopTools.", "es": "Lee la nueva guía de DesktopTools." },
  "url": "https://github.com/vg2222/DesktopTools"
}
```

Replace the example text, link, ID, and time. An optional `expiresUtc` hides an ordinary announcement after that time. Once the pull request is reviewed and merged, installed versions with announcement support fetch the new feed at startup and then about hourly when automatic checks are enabled; users can also select **Check for notifications**. Publishing ordinary news does not require another app release. Review the JSON and its wording before merging because clients will read it directly from `main`.

## Format news and add buttons

The bell menu, Notifications page and floating banner share a Markdown renderer. Titles and messages support **bold**, *italic*, ~~strikethrough~~, inline code, emoji, named links, and plain repository URLs. Use separate lines for headings, bullets and quotes. Keep the first lines short for the bell preview. Image references never load content. An unsupported inline link remains text.

Add up to three optional buttons. Each needs a single-line label of up to 36 characters with an English fallback, and an HTTPS URL inside this repository. The optional top-level URL still works for older clients. On the full page a custom button for that same address replaces the generic details button.

```json
{
  "id": "capture-tips-example",
  "kind": "news",
  "publishedUtc": "2026-10-01T12:00:00Z",
  "title": { "en": "Capture tips" },
  "message": { "en": "**Take a screenshot** with `Ctrl+Alt+S`.\n- Choose a delay\n- Select a region\n[Read the release notes](https://github.com/vg2222/DesktopTools/releases)" },
  "buttons": [
    {
      "label": { "en": "View issues", "ru": "Задачи" },
      "url": "https://github.com/vg2222/DesktopTools/issues"
    }
  ]
}
```

## Mark a security update as urgent

Use a `security` item with `minimumSafeVersion` and a link to the DesktopTools release or published repository security advisory. Example:

```json
{
  "id": "security-example-1-2-7",
  "kind": "security",
  "publishedUtc": "2026-10-01T12:00:00Z",
  "minimumSafeVersion": "1.2.7",
  "title": { "en": "Security update available" },
  "message": { "en": "Update to 1.2.7 to address the reported issue." },
  "url": "https://github.com/vg2222/DesktopTools/releases/tag/v1.2.7"
}
```

First prepare, test and publish the fixed stable release, including its installer and SHA-256 manifest. Then publish the security item. An affected app keeps an in-app warning visible. If the existing GitHub release check confirms a stable release at or above `minimumSafeVersion`, the notification becomes an urgent update offer; otherwise it offers details and a manual check. **The feed never downloads, installs, closes, or restarts DesktopTools.** Selecting Update still uses the normal confirmation and checksum-verified installer flow. Choosing **Remind me later** snoozes the urgent notification for about an hour in the current session; the in-app warning remains until a safe version is installed or the item is withdrawn.

Use [GitHub's repository security advisories](https://docs.github.com/en/code-security/concepts/vulnerability-reporting-and-management/repository-security-advisories) for coordinated disclosure. This in-app alert supplements the advisory and release notes; older DesktopTools versions without this feature will not receive it. The feed and release metadata share the repository's GitHub trust boundary, so the emergency marker is a presentation signal, not an independent signature or authority to force an installation.
