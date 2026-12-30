# Manual Windows acceptance checklist

Record Windows build, DesktopTools build, monitor resolutions/scales and the observed result for each run. Automated tests are supporting evidence, not a replacement for these checks. Use ordinary non-sensitive test content.

## 2.0 preview checks

Run these checks with disposable files and a test Windows account. Record **Pass**, **Fail** or **Not tested** for each case. Include the build, language, display scale and whether the app was installed or portable.

| Area | Steps and expected result |
| --- | --- |
| Setup and notices | Trigger a startup warning with a conflicting shortcut. Finish setup and check that the warning appears afterward. Retry with existing settings and confirm duplicate startup messages are grouped. |
| Confirmations | Try a file-open warning, closing a modified document and disabling a tool with unsaved changes. Check long translated labels at minimum size, keyboard focus, Escape and the close button. Cancel must preserve the work. |
| Brief feedback | With the main window active, trigger a short informational message. Check its centered position. Repeat with the app inactive, then trigger a warning. Verify a separate notice remains readable and does not steal focus. |
| Capture adjustments | Drag in all four directions. Hold Shift to constrain a square, Space to reposition, and use arrow keys to nudge the active corner one physical pixel while dragging. Check Space plus arrows at display edges. With Smart Region on and off, approach the toolbar through the strip above it and across a small suggestion underneath it. Hover over each mode and open the timer. Verify the toolbar stays put. Use the arrow at the right to move it to the bottom, choose a delay from the row above, then move it back up. Check that the selected mode and delay survive, the preset row opens below again, and a fresh selection starts at the top. |
| Corner styles | Confirm Windows is the default. Check Windows, Soft round, Squircle and Pill previews during setup and under Settings → Appearance. Restart with each selection, maximize and restore, and move between displays. Check header, cards, focus rings, thumbnails and the first-run window. |
| Rich announcements | Check the bell, full page and top banner with the sample from the news guide. Verify links and custom buttons open only their intended destination, with no extra body click. Check long translated labels, plain older announcements and replacement banners. |
| Notification interactions | Repeat a text message, verify its count and hover pause, then drag horizontally to dismiss. Right-click a saved screenshot to copy its path. Verify the logo has no countdown ring and the screenshot notification has no Repeat region action. |
| Settings and editors | Search for Capture delay and reset just that row. Check the Recent tools toggle under Appearance in both layouts. Modify and save a text file and image or video copy, checking the unsaved marker. |
| Capture timer | Set a 10-second default. Open region capture and choose Off, then drag a region and check that capture is immediate. Reopen and verify 10s returns. Choose 3s or 5s and change the screen during the countdown. Check that the result shows the new content. Try Esc with the preset row open and again during countdown. Check both themes and mixed-DPI displays. |
| Search and capture | Search for a tool and a recent capture using Ctrl+K. Check arrows, Enter and Escape. On a fresh install verify clipboard and PNG output, then switch to clipboard only. Text, translation and QR area selections should produce no PNG. |
| Capture actions | Try Edit, copy image, copy saved path and Share. Cancel the file picker for an unsaved capture. Inspect the preview, paste the copied file into a disposable folder and compare it with the original. |
| Documents | Open UTF-8 and BOM-marked UTF-16 samples with CRLF and LF. Confirm Markdown opens in preview and Ctrl+E switches views. Check line numbers, Alt+Z wrapping, zoom reset, Ctrl+F, F3, Shift+F3, case matching and Ctrl+H. Undo Replace all in one step and redo it. |
| File integrity | Edit a document externally before saving. Confirm the editor refuses to overwrite the changed file and Save as can preserve the buffer. Try mixed line endings, files over 1 MiB and downloaded samples. A changed download should prompt again. |
| Markdown preview | Press Ctrl+Shift+E to open split view. Try an alert, a fenced code block, a table with escaped pipes, a quoted checklist and a color emoji. Toggle a task and undo it. Scroll each pane, reverse direction, zoom and tab between controls. Check that the editor and preview have no dotted outline and buttons retain keyboard cues. |
| Motion | In Settings → Appearance → Effects, try all five styles and preview controls, pages, dialogs and both notification types. Check that in-app feedback is centered near the top with no close icon. Dismiss and replace it rapidly. Repeat with animations disabled and high contrast enabled. |
| Top bar | Finish first-run setup with Top bar selected. Resize Home slowly across the height where the vertical scrollbar appears. Repeat after changing the navigation layout in embedded setup. The capture gallery and rail should stay still at each size. |
| Markdown association | Keep the current Windows default during setup. In a disposable account, choose DesktopTools for .md files and double-click a local sample with the app both closed and running. Verify opening a preview makes no linked-image request. |
| OCR and QR | Select individual lines in a mixed Latin and Cyrillic fixture. Check angled text for duplicate lines. Scan several QR codes and compare the selected crop with its decoded value before following any link. |

## Drawing and input

- Open Diagnostics with one click from the sidebar. Verify the Visual C++, Media Foundation, OCR-language and shortcut cards; run checks again, then retry a deliberately blocked shortcut and open its feature settings. A missing file should produce a clear fix link, while a file-presence result must not claim that recording or a sharing viewer was tested.
- In Settings, search by a tool name, translated name and shortcut gesture. Open a result and confirm it goes to that tool's dedicated settings page. Enter should open the first result; Escape should clear the search.

1. Open another process with a clickable button and editable text. Press Ctrl+Alt+D and draw over the button. Expect ink and no underlying click.
2. Press Draw again. Click, scroll and type in that other process; ink remains visible. Press Draw to resume. Repeat with the palette previously focused; no stuck keyboard or mouse capture is acceptable.
3. Exercise pen/highlighter, arrow, line, rectangle, ellipse, text and whole-object eraser. Undo/redo across creation, erase and Clear all; after undo, a new action must discard redo. Verify a single pen dot.
4. Escape during a shape/text edit cancels it first. Escape again hides drawing. Repeat from palette focus and after Alt+Tab. Text entry must not invoke ordinary drawing-tool shortcuts.
5. Hide and restore annotations. They stay attached to their original monitor. Explicitly start a new monitor session and confirm old drawings do not silently move onto unrelated content.
6. Assign an occupied shortcut, including a transaction with another available replacement. Expect an error and all old shortcuts still functioning. Test swaps, disable/re-enable each feature, and Quit.
7. On a fresh settings file, reserve one default global shortcut in another process before starting DesktopTools. The Shortcuts page and first-run setup must identify the conflict; all other enabled shortcuts still work. Release the reservation and select Retry shortcuts; the blocked shortcut should then work without restarting DesktopTools.

## Capture and displays

1. Draw across a recognizable grid, capture a rectangle and compare the saved PNG to the selected pixel bounds. Expect exactly one ink copy, no palette, dim layer, selection border, tooltip or notification. Repeat with annotations disabled.
2. Escape during selection: no output, previous drawing state restored. Repeat from Hidden, Draw and Interact, including freeze mode. Cancel a save dialog and simulate clipboard contention; session remains usable and failure is explained.
3. Repeat at 100%, 150% and 200%, including a secondary monitor left/above primary with negative desktop coordinates. Check pointer-to-ink alignment, crop edges, text and strokes. Record actual scaling separately from synthetic coordinate tests.
4. Disconnect/change resolution of the active monitor while drawing and selecting. Expect safe dismissal and no invisible input blocker. Next activation must use current geometry.
5. Open tooltips/popovers while requesting capture exclusion. Test both enabled and disabled exclusion and manual hide-palette fallback.
6. Enable Smart Region Capture and hover over a window or dialog with screen freeze on; the suggested border must follow the saved frame even if the live window moves. Turn freeze off and hover over a panel, image and browser video to check inner-region suggestions. One click must capture the highlighted pixels and leave no selector overlay in the output. Drag a custom rectangle when a suggestion is wrong; turn Smart Region Capture off and confirm the original drag selection. Repeat at mixed DPI and negative monitor origins, and cancel with Escape. When selecting from an older drawing-session freeze, confirm the selector uses manual drag rather than stale window positions.
7. Memory over repeated screenshots: turn animations off in Settings, note DesktopTools' memory in Task Manager (Details tab, Memory (private working set)), then take 50 region screenshots by hand, about one every two seconds, letting some notices expire, replacing others with the next capture, and taking a few full-screen captures back to back by shortcut so a notice can close before it appears. Note memory right after the last capture and again after 5 idle minutes. Repeat with animations on. Expect growth to level off near the capture history (8 screenshots or 64 MB), not to rise with every screenshot; record the monitor resolution and scale.

## Presentation and redaction

1. Laser movement leaves a fading trail without permanent annotations; spotlight follows the pointer. Toggle each effect and disable it while active. Confirm underlying interaction matches the intended mode and no effect window survives Quit.
2. Freeze a changing clock/video, draw over the still and capture. Verify the frozen background is used once, while the underlying application continues running. Leave freeze and confirm the live desktop returns.
3. Pin a capture, resize it and change opacity. Close it and confirm no stale topmost window remains.
4. Pin another application's window, then switch among unrelated applications without using the pin shortcut. Their topmost states must not change. Unpin the original window and verify only it changes. Try Pin window on an application window that was already always-on-top before DesktopTools started; DesktopTools must leave it unchanged and explain why.
5. Add solid redaction covers at image edges in a scaled editor. Undo a cover, export a copy and inspect PNG pixels: covered areas must be fully opaque black and the original unchanged. Do not distribute the original sensitive image by mistake.

## Auto Redact Screenshot

Test inline values on a long mixed-font page: four emails, eight IPv4 addresses, five prefixed keys and five passwords. Split three keys at `sk-`/`sk-test-` across physical rows. Check all 22 values and 25 separate pieces, including a very small password between its label and a full stop. Verify covers stop at ordinary spacing and do not attach to a later `Version20261003` row. Recheck English/Russian selections. Ordinary prose and IP-adjacent numeric noise must not become passwords or phones; a real phone immediately before or after an IP must retain its complete cover. Close/cancel during narrow gap OCR, and exceed its 64-crop budget to verify crop guidance and no output. Very small or damaged glyphs remain a manual-review case.

Test a long mixed-size prose journal containing 12 emails, 11 IPv4 addresses, six prefixed API keys and 11 password values. Include passwords in comma-separated prose without colons, a password split over two lines, separated punctuation boxes and IPv4 addresses followed by a sentence period. Check full bounds of all 40 values (41 physical pieces for the wrapped password); adjacent values may merge, so finding count alone is insufficient. Repeat English/Russian selections with installed app-language OCR. The generated fixture uses 8px key/password text and readable 10px numeric text; 5–6px numeric glyphs at an 8px Consolas font remain unreliable even after extra sampling. Always inspect missed tiny numbers and use manual covers. Also check an ordinary URL with `?print=1`, password advice ending in `!`/`?`, and label/value words placed on different native OCR lines: they must not create credential suggestions unless a known key is actually present in the URL. Oversized tiny-row budgets must show crop guidance instead of an empty successful scan; cancel/close during analysis must preserve output state.

Also test a single-column list with unlabelled `DarkSpectre_404`, `PixelHunter_X7` and `QuantumVoid99` at different font sizes (18/14/11), followed by emails, phones, an IP, a key, User ID and a labelled password at sizes down to 9. Check 12 complete value bounds with English/Russian OCR. Include overlapping and separately indexed OCR suffixes; no suffix should remain visible. Confirm distorted OCR table labels do not become extra nickname suggestions. An isolated product/version heading and ordinary prose must not form a handle list. Unlabelled detection is limited to structured underscore or mixed-case numeric lists; plain names and isolated unlabelled identifiers may need manual covers.

Test a dark two-column table with labels and values separated horizontally and no colons: three numbered nicknames, three emails, two phones, an IP, a key, **User ID** and **Пароль**. Confirm all 12 complete values are covered with English/Russian OCR and the matching app-language recognizer installed. Include values split across native OCR lines, an unrelated third column and ordinary password advice; suffixes must remain covered, while the unrelated column and advice remain visible. Table association requires a second aligned labelled row; isolated labels without separators may still need manual covers.

Use invented emails, addresses and keys in test images. Record the installed Windows OCR language and distinguish detector misses from incorrect region placement.

Include a dark monospace strip with `192.0.2.145`, an invented `sk-test-` key containing slashed zeros, **API-ключ:** with an invented value, and labelled **Password:** / **Пароль:** values. Use the matching installed OCR language for localized labels. Confirm complete value bounds and that ordinary password advice is not flagged. In both themes, inspect the thin outlines of **Add cover manually**, **Detection options** and **Drawing options**, including keyboard focus.

Test the full mixed-language sample with 25 invented values at small and larger font sizes: three emails, two phones, four IPs (including IPv6), two paths, five keys/tokens, three passwords, two logins, two account identifiers and two serials. Check that every cover reaches the complete suffix and full telephone prefix. With app-language OCR installed, repeat both English and app-language selections. Also test tightly spaced local phone groups and complementary readings where one recognizer reads a label and another reads its value. Inspect approximate suggestions: OCR recovery can flag email-shaped `*` expressions or include extra words on a labelled field's row; use Ignore/manual adjustments when appropriate.

1. With automatic checking off, capture normally, then open the screenshot editor and use **Check screenshot**. Repeat in Image tools and while adding/editing a guide step. Suggestions must only highlight numbered areas; **Hide all found** must work without selecting any row, creating editable covers in one Undo/Redo step. Select individual areas to hide them or keep them visible; dismissal changes no pixels. Scan a list of seven invented emails with smaller lower rows, including a dark background. Verify all seven and correct border positions. Repeat with Russian OCR and installed English OCR to check supplementary data detection.
2. Enable **Check screenshots before copying or saving** in Capture settings. Keep a known previous capture and clipboard item, then capture again. While review is pending, verify the old clipboard, last capture and history remain unchanged. Close the review without output and confirm they remain unchanged. Repeat captures from Hidden, Draw and Interact states; the editor must remain usable without a drawing input surface intercepting clicks.
3. Accept or dismiss all suggestions and test Copy and Save separately. Paste the copied image into a local image viewer; inspect the saved PNG. Only the reviewed pixels should appear, without highlight borders or handles. Save must not copy. Cancel the Save dialog and test an unwritable destination: the review should stay open, and history/clipboard should be preserved. Explicitly ignore a failed check and confirm this enables output without silently adding covers.
4. Select Solid, Pixelate and Blur; compare Edited preview and exported pixels. Solid must be opaque black, including over transparent pixels and other annotations. Blur and pixelation must not modify pixels outside the selected area. Inspect the original image/file afterward; it must remain unchanged. Draw an additional cover, move it and resize each corner/edge handle. Escape during a gesture cancels it; Undo restores its previous bounds.
5. Crop before scanning, then compare suggestions against the cropped text and exported image. Edit or crop during/after a scan: outdated findings must disappear and output must require another scan or explicit skip. Close the editor during analysis; no late result should reopen a window or publish a capture.
6. Repeat at 100%, 150% and 200% scaling, on a secondary monitor left/above the primary with negative origins and across mixed-DPI displays. Check border alignment and cropped output pixels. These physical checks are separate from generated coordinate tests.
7. Scan a screenshot wider than an OCR tile with invented text crossing the tile boundary. Verify full-image placement and no duplicated finding. For an image exceeding the analysis limit, expect crop guidance and no successful empty result. With no Windows OCR language installed, expect installation guidance; use manual covers or explicitly skip. Change to an unavailable saved language and verify the actual fallback language is displayed.
8. Check Capture preferences survive restart, category exclusions work, and other OCR/translation preferences remain unchanged. Inspect the minimum editor size in EN/RU/DE/FR/ES, both themes and toolbar layouts A/B with a long findings list. Review controls must remain reachable through the properties scrollbar, and Copy/Save and the manual detection button must stay visible. Review translated wording with native speakers.

## Lifecycle and appearance

- With fresh settings, launch under each supported Windows display language and confirm both the app and installer start in that language. On an unsupported Windows language, confirm English. Change language on the first setup step and in Settings → Behavior; the app should relaunch automatically and retain the choice on later launches. Change language while the installer and uninstaller are visibly open: the window must stay open, the language menu must show all 12 offline flag icons, and an uninstall data choice already selected must remain selected. Confirm the new app uses the installer language; updating an existing install must preserve its saved language.
- In Settings → Updates, select 15 and 30 minutes, restart, and confirm the selection persists. Check the update status, version panel, and actions at narrow window sizes in both themes. In Screen Recorder, verify source and preview actions below the preview and start, pause, and stop in the bottom bar.

1. Close settings; tray remains. Launch again; existing settings opens. Quit; tray, effects, shortcuts and all owned windows disappear. Restart and confirm preferences.
2. Enable startup at login and sign out/in. Disable it and repeat. Check only DesktopTools' current-user Run entry changes. Test from the portable executable in its final folder.
3. Back up settings, replace JSON with malformed content and start. Expect concise recovery status, retained damaged file and defaults. Restore the backup afterward. Check future-version data is preserved.
4. Exercise light/dark/system, transparency on/off, Windows transparency disabled and high contrast. Check readable opaque fallback, rounded windows, resizing, dragging and visible keyboard focus. Inspect at reduced motion settings.
5. For a portable upgrade, confirm the update and verify the restarted app uses the same folder without adding an uninstaller, shortcuts or registration. Add a personal file to a disposable copy and verify that the update stops before closing the app and the file is unchanged.

   Extract the portable zip into a fresh directory on a Windows x64 machine without a separately installed .NET runtime. Launch, draw, capture, quit and relaunch. Preserve bundled notices.

## Main workspaces

- Start with disposable settings. Check that first-run setup fills a movable, resizable window without maximizing. Complete it by keyboard. Check the action contracts, the spinner gives way to a check, and a wave spreads from the button. With motion off, completion should be immediate. Check that the sidebar editor and setup no longer offer Help or Profiles. Existing sidebar entries and dividers should retain their order after an upgrade.
- For a repeatable preview, run `dotnet run --project tests/DesktopTools.IntegrationTests -c Release -- --preview-setup-finish`. Click the final action twice in quick succession (only one effect should run), then again after it settles. Resize and close during playback. This uses isolated settings and does not complete real onboarding.
- Use Navigation to hide and show sidebar entries. Drag a page and a pinned tool to a different position; try Alt+Up/Down with keyboard focus. Restart and check both orders persist. Open a guide, switch to Home, and use Recent tools to resume the same draft.
- Edit the left sidebar. Verify Home and recent tools stay visible and pinned buttons keep their icons and labels. Add two dividers, drag one above a tool, and move the other with Alt+Up/Down. Remove the original dividers and finish editing. Restart and verify the same grouping. Remove all dividers, switch to the top bar and back, and confirm no sidebar dividers return.
- Drag a session screenshot onto a pinned or recent image editor or guide. Also drop files from Explorer and a copied bitmap from a supporting app. Try a video on the video editor, unsupported formats, and cancel replacing an unsaved edit. Check the original files remain unchanged.
- Open the bell with unread news. Dismiss the preview without marking everything read, then open View all and check the automatic-check switch and manual refresh action.
- On Home, confirm Capture region and Record screen sit alongside Recent captures. Select each capture and check Edit, Copy and Save PNG. Switch between sidebar and top navigation and restart to check the choice persists.
- Open Image Editor, Video Editor, QR Generator, Text Tools, Notes, File Shelf, Audio Controls and Step-by-step Guide through All tools. Return to Home while each tool is in use, then reopen it and confirm its workspace still holds the current state. Float the File Shelf, drag a disposable file out and dock it again. The shelf must retain its entries.
- Run OCR with text, a blank area and a canceled selection. Confirm the sweep follows successful text recognition and that reduced motion leaves the result immediately usable. Exercise the wide and narrow QR layouts in translated languages and scroll to Save PNG.
- In QR Generator, switch between Square, Soft corners, Rounded corners and Extra round. Confirm the three large corner markers change together, touching cells stay joined and the quiet margin stays clear. Compare preview, copy and export. Scan a link and dense multilingual text using both the built-in reader and a phone. Check that Reset restores square corners.

## External sharing

Share the full monitor in Discord to a second participant/device. The remote observer must confirm whether ink appears, palette/popovers appear, or black rectangles/artifacts occur. Repeat with exclusion disabled and manual hiding. Also characterize application-window sharing separately. Enter observations in `compatibility.md`; SetWindowDisplayAffinity success alone is not a pass.

## Notes, recorder confidence, and editor preview

- Play known microphone and system audio, enable each source separately, and confirm its meter responds. Record a five-second test from the audio setup area, play it, and verify picture and audible tracks. Confirm the bottom Start/Pause/Stop controls stay on one row. Put another app in front of the recorder setup window; it should stay in front until DesktopTools is activated again. Repeat the audio test with one source muted. Close the recorder and confirm the temporary test clip is removed when no player holds it open.
- Record to a nearly full destination and confirm the free-space warning appears before capture starts. On a normal recording, compare the displayed file FPS with the file's metadata; do not treat it as a count of distinct captured frames.
- In screenshot and image tools, make an edit, toggle Original/Edited, then export. Confirm the exported copy contains the edits and the original file remains unchanged. In video tools, wait for automatic preview, toggle Original/Edited, and confirm the edited preview returns without another render. Check crop guidance and controls at the smallest supported window size in every language.

## Monitor selection, notifications and prerequisites
- Cursor monitor mode: activate Draw/Laser/Spotlight/Freeze on A, hide or interact, move pointer to B and activate again. Verify B is used. Drawing starts fresh on B; capture cancellation retains A's document.
- Capture B with A's ink or frozen session: exported pixels must show B without A's ink. Check at mixed DPI and negative monitor origins.
- Inspect notifications on bright/dark desktop wallpapers: one rounded silhouette, no gray rectangular edge. Hover pauses expiry; dismissal leaves latest screenshot available.
- Pin wide, tall and tiny screenshots; drag, proportional resize, hover controls, compact/right-click menus, keyboard access and close. Check across mixed-DPI monitors.
- Keyboard navigation in rounded shortcut fields, dropdowns, sliders and editor buttons; Windows reduced-motion/high-contrast modes. No zoom or slide animation on buttons/pages.
- In each dashboard category, open every feature's settings icon. Each destination should identify only that feature, show only its shortcut controls, and return to its category. Check recorder, pin screenshot, OCR and translation separately.
- On a machine without Microsoft Visual C++ x64, verify the recorder warns before selecting a source and Record shows a notification without opening Save. Translation and background removal warn and do not start native processing; screen OCR and other image edits still work.

## Presentation controls and startup
- Move laser and spotlight across every physical display and seams at mixed DPI. Test All and Selected settings; verify consistent laser alpha and smooth spotlight motion.
- Select a capture across a negative-origin seam; verify crop pixels and ink alignment. Cancel delayed capture with Escape and disable Capture during countdown. Repeat region; disconnect a monitor and confirm a fresh selection is required.
- Enable click indicators and shortcut display, try ordinary typing and AltGr: no typed text should appear. Disable both and verify no rings/labels remain. Timer pause/reset/close, dragging and Escape.
- Draw then open color/options/monitor dialog; ensure every control stays above ink. Check the annotation text preview and exported text at the same scale. Test numbered markers, filled shapes, Shift snapping and undo.
- Startup at login defaults on only for new settings. Existing explicit off survives update; toggling off removes this app's startup value.

## Pointer tools, selection and color
- Activate laser: its most visible state is at most 50% opacity and fades smoothly. Check the spacing around the stop control.
- Spotlight must darken bright content without tinting it white/gray. Change app/system theme while active.
- Freeze, Escape, change underlying app content, freeze again: new content appears.
- V select: drag object or corner handles, Ctrl+D duplicate, Delete selected, undo/redo, Escape during a transform cancels it without changing the document.
- Use arbitrary colors from hue/saturation/brightness controls and hex; keyboard arrows adjust spectrum. Editor eyedropper samples flattened visible pixels; redaction covers are respected by OCR/export.
- Countdown pause/reset, blackout Escape, ruler rotate/length/drag; closing each tool releases its window. Ruler markings use logical pixels.

## Feature settings and shortcut recorder
- Home feature label/chevron opens its settings; toggling an aid does not navigate. Closing an aid refreshes its Home switch.
- Record a chord, review it, Record again, Save; try an occupied chord and confirm the old binding remains after Cancel. OS-reserved combinations can still be handled by Windows while recording.
- Change click, shortcut, countdown and ruler preferences. Restart and confirm the choices persist without starting the tools.
- Rapid shortcut replacement during dismissal should stay visible for the new duration; reduced motion and animation preference disable movement.
- Stopwatch bottom padding matches top/side surface padding.

### Desktop utilities manual checks

- Drag files/folders from Explorer into shelf, drag an entry to another folder/app, confirm copy semantics and original unchanged. Hide/reopen shelf retains entries; restart clears it.
- Create note, edit title/text, resize/move, close/reopen and restart app; verify text retained. Delete only through manager confirmation. Disable/re-enable notes and verify persistence.
- Open Notes in the main window, then open a note as a floating window. Use **Always on top** for the floating window and confirm saved text remains available in Notes. A note previously attached to a closed window must now open independently.
- Play audio in two apps; adjust one volume/mute and confirm the other unchanged. Change default playback device and refresh. Close mixer and verify no refresh timer remains. No audio changes were performed during automated checks.

### Screenshot guides and recording markers

- In **Step-by-step guide**, check that **Folder** opens the configured save location, falling back to the Windows Screenshots folder when the setting is empty or the location is missing. With no images and a recent capture, check that **Recent** opens. Browse to another folder and return with **Use default**. Confirm that browsing leaves the capture save location unchanged.
- Use the **+** on two thumbnails, switch tabs, pick another image, deselect one, and refresh. Check the selection numbers and **Add selected** order. Lock a selected file and retry after unlocking it. Click a thumbnail directly to edit one image. At minimum window size, scroll both panes and a long caption, jump to the first and last steps, and restore a removed step with its caption.

- Open **Step-by-step guide** from Capture tools. Select a recent capture or folder image and confirm the annotation editor opens before the step is added. Try **Add original**, then edit another image with crop, text and an opaque cover and use **Add edited image**; cancel a third image and confirm no step is added. Add multiple files, edit one from its step card, and confirm other steps are unchanged. Confirm folder thumbnails use two columns; drag the divider to resize the picker. Write captions, reorder steps with drag and the arrow controls, remove a step, and export PNG with one through six steps per row. Inspect centered numbers, original image detail, rounded images, and light, dark, and custom export backgrounds. Confirm source screenshots are byte-for-byte unchanged, and canceling Save creates no output.
- Record a short clip and add a marker with the HUD control and Ctrl+Alt+M. Pause, then confirm a marker cannot be added while paused. Stop, click a marker to open the video editor at that time. Close and reopen the editor with the same file; markers must still appear. Replace the video at the same path and confirm old markers are not shown.

## Offline translation and OCR language packs

- Choose a supported Windows language and confirm it appears near the top of the source/target lists in Text tools and feature setup. Swap languages and reopen the window; preserve the saved pair. Unsupported Windows languages should not promise an unavailable model.
- Choose a pair requiring downloads. Review its size, cancel a download, retry, and confirm no partially downloaded model is used. After download, disconnect the network and translate directly and through English. No input text should be transmitted; model requests are to pinned Hugging Face assets only.
- Change the Windows OCR language components in a disposable account, refresh Text tools, and verify the list follows available recognizers. A saved generic code should select the corresponding regional recognizer. Remove that component and confirm fallback to an available recognizer. If none are installed, show the installation guidance.
- Normal app updates preserve downloaded models; an explicitly confirmed full-data reset removes app-managed translation packs. Review non-English output with someone who reads that language. Native-speaker quality across all catalog languages is not established by automated fixtures.

## Protecting drafts, exports and backups

Use a disposable Windows profile or the isolated test harness. Keep real notes and settings out of these fixtures.

- Hold a valid settings file open exclusively at startup. Release it and try to change a setting. Confirm that the original file survives and the next launch restores the saved preferences.
- Type in a floating note and immediately export settings. Inspect the archived note. Repeat with the note file locked against replacement. The previous ZIP and the draft must survive, and quitting or changing languages must wait for a successful save.
- Import the oldest of three automatic backups. Verify the selected archive, a new recovery backup and unrelated files remain. Repeat with a locked legacy file and confirm the entire original data set is restored before retrying.
- Replace a disposable PNG while its destination is locked. The previous image should open unchanged. Retry after releasing it and check the new image and absence of temporary files.
- Use the integration harness with `--notes-only`, `--save-notification-only`, `--tray-exit-only` and `--updates-only` to exercise these workflows with generated data and simulated release responses.

## GitHub update acceptance

Use a disposable Windows account or VM with two stable published versions and their checksum manifests. These steps exercise real installation and cannot be established by protocol fixtures alone.

- On the Windows 10 2004 and Windows 11 21H2 x64 test images, run the same setup EXE from a fresh account. Check that the second step reaches unpacking and completion, then verify the shortcuts and uninstall entry. Repeat with DesktopTools open, confirm setup requests that you quit, then quit from the tray and retry without restarting setup.
- Release packaging runs `--verify-package` with the ZIP and uninstaller SHA-256 values. It checks the embedded resources and stages the application in a temporary directory without changing the registered installation. An incorrect checksum must return exit code 2 before staging.

- Open Notifications offline and confirm the bundled announcement is readable. Use a test feed with a new ordinary item and confirm a single notification, Home cue and unread indicator. Open Notifications, then restart. Read and notified states should persist. Disable automatic news checks and confirm manual refresh still works.
- In a disposable test feed, publish a `security` item whose safe version is newer than the installed version. Before a matching stable release exists, confirm the app shows an in-app warning and a persistent notification with no automatic installer. After publishing a matching stable release, confirm the urgent Update action still asks before downloading/restarting and uses the verified installer. Dismiss the notice, confirm the in-app warning remains, then check for a reminder after about an hour. Withdraw the feed item and confirm the urgent state clears.

- Install the earlier version, create a note and change a setting. Confirm startup/manual checks find the newer release; change the background interval and verify disabling it leaves manual checks available.
- Leave the update notification without any input, then return. Open release notes and confirm the notification remains, reports the browser action and uses the extended duration. When its message expands or contracts, confirm the notification resizes smoothly and nearby notices do not overlap. During download, confirm the rounded progress bar uses the app accent in both light and dark themes and advances smoothly. Dismiss the notice and confirm the sidebar and Updates page still offer the update.
- Choose Update in the notification. Cancel the initial warning once, then accept. Confirm download and installation progress, app restart and preservation of notes and settings. Cancel a document prompt and verify the draft stays editable.
- With a simulated feed, check the same version while confirmation is open. The prompt must stay open. Withdraw the release and confirm the prompt disappears. Publish it again and verify the offer returns.
- Launch the existing app from its installed Start menu shortcut, which uses the installation folder as its working directory. Update it with a newer setup and confirm the folder swap succeeds after that app exits; setup must not hold the old folder open through its inherited working directory.
- Interrupt the download and verify the running app survives with an error notification. In a disposable installation, cause replacement to fail and verify rollback, minimized error relaunch, sound and taskbar attention.
- Open matching, newer and older setup versions. Verify maintenance choices, primary Update for newer setup, and continued local maintenance when offline. With an older setup, confirm the three standard actions remain visible and Advanced options reveals Install older version; cancel its warning, then retry in a disposable installation and verify notes/settings remain while app files switch to the older version.
- Uninstall with the default keep-data option, reinstall, then verify notes/settings return. Repeat with confirmed managed-data deletion; files exported outside app directories and unrelated shortcuts must survive.

### Full-monitor privacy review and editor opening size

- Capture an entire 2560x1440 or 3840x2160 monitor with a narrow text column, navigation/sidebar text and mixed font sizes. Compare suggestions with a crop containing the exact same source pixels. Include wrapped passwords/keys and a trailing value entirely missed in the primary OCR reading. A moderate desktop must complete without the former supplemental-row "too much text" error; extreme input still returns bounded-analysis guidance.
- Move the text column to the middle/right of the screen. Check complete physical bounds for every expected value, including both pieces of wrapped values. Check EN and RU selection; dotted password-like values should be suggested while normal emails, version strings and URLs retain their appropriate handling.
- Open the screenshot editor on each monitor. Initial outer width and height should each be 75% of that monitor's working area, centered without covering the taskbar. Resize manually and confirm later layout updates do not reset the size. Verify a small work area, negative monitor origin and different per-monitor DPI values. The screenshot's output pixel size must not change with the window size.
- A screenshot of a reduced editor preview is not equivalent to the original full-monitor bitmap. Check both separately and use manual covers for text too small or damaged to read.

### Wrapped secrets beside a browser sidebar

Capture the whole browser with navigation rows whose vertical positions fall between a key prefix and its continuation in the body column. Include `sk-` and `sk-test-` at a row end, a prefix recognized as its own native line, and an invented mixed-case password such as `Example#Access!` followed by four digits on the next row. Confirm both pieces are covered under English and Russian OCR. An intervening ordinary body-column row must stop the association. Check that a URL ending with the same password-like fragment followed by a year is not classified as a password. Suggestions can still include OCR false positives; inspect before applying all covers.
## Legacy automation checks

Desktop Automation is absent from the 2.0 tool list. The next three groups apply only to an older build or a dedicated component harness. For 2.0, use a disposable backup to verify that import and export preserve legacy workflow and profile files without activating them.

### Workflow editing and playback

- Open the action library, search by action or help text, and insert after the selected row. Add inside Repeat and both If branches; move, duplicate and remove entire blocks from either boundary. Undo an edit. Try the nesting and 500-action limits without losing the existing workflow.
- Choose a target window from the list; shorten its title, record a shortcut, type multiline text, browse for an executable, and select a physical point on each monitor. Check negative origins and mixed DPI. After opening an app, insert Focus window before input actions.
- Test selected action independently; run the full workflow and stop with Esc. Change foreground or cover the click point during playback: stop instead of sending to another app. Move or close the target and confirm a clear action-number error.
- Record a short click/keyboard sequence including switching applications. Cancel during countdown, stop via Esc, close during recording, and review/save recorded steps. Reopen and replay. Never type private data into a test recording.
- Enable and save shortcut, interval, window-appearance, daily and startup triggers. Check while busy, around midnight, with a missing target and after restart. Daily runs missed while closed are not replayed. Disabling automatic triggers leaves manual Run available.
- Exercise wait-for-window/color success, timeout and cancellation; clipboard set/paste; minimize, maximize then minimize/restore. A stalled or elevated target may reject input; verify an error and released modifiers.
- Import/export a workflow containing user text and nested blocks; import must remain disarmed. Open a schema-1 store, save and reopen without losing original workflows. Keep real user settings and translations unchanged.
- Review en/ru/de/fr/es in light, dark and custom backgrounds, including 1040-pixel-wide window, run settings and action library. Check keyboard focus and scrolling on small screens.

### Automation layout and interaction

- On each action row, reveal the move/copy/delete icons with hover, selection or keyboard focus. Operate nested blocks from their start and end rows, then undo; parameters remain in the inspector.
- Open Add action, search and clear the search, try a query with no results, and resize/scroll the list. Check that the background fills the window without a gray strip at the bottom.
- Open Run settings, cancel edited fields and reopen; cancelled changes must be discarded. Enter an invalid daily time, correct it and save. Use the window/shortcut pickers. At the minimum size, scroll the fields while Cancel and Save stay visible; Escape cancels and Enter saves.
- Trigger an action error and a successful save. Confirm a readable colored message banner with a dismiss button. Run or record a workflow; check that localized HUD text and Stop fit without clipping and that showing the HUD does not take foreground focus.
- Compare the background with the pre-polish palette: dark #060606, light #F3F5FA and the exact selected custom color. Tool windows and the Automation inspector must use solid fills without the rejected gradient. Toggle transparency, change theme and reopen windows; colors and no-gap layout must remain consistent. Check Windows opaque/high-contrast fallback separately.
### Automation field alignment and save prompt

- Open Add action with an empty search, then type and clear a query. Open Run settings and type/clear the Daily at field. The caret, hint and text must share the same font, horizontal inset and vertical alignment. Repeat in en/ru/de/fr/es; small windows must keep the hint within the field.
- Switch workflows and selected actions, move or insert actions, search the library, open dialogs, and show/dismiss a message. Confirm short transitions settle at the correct position. Reverse a row move during its animation and show a new error during dismissal; rows must settle and the newer message must remain visible. Disable app animations and Windows client-area animations separately; controls must remain immediately usable without these transitions.
- Edit a workflow and close the builder. The DesktopTools prompt must offer Save, Don't save and Cancel with the app colors and icons. Cancel, Escape and the header close button must preserve the unsaved draft; Don't save must close without changing the store; Save must persist it. Close again after canceling to confirm there is only one prompt.
- Leave an invalid action value, choose Save from the close prompt and verify the inline error keeps both windows open. Cancel, correct the action, close again and save. In a disposable fixture, make storage temporarily unwritable and retry after restoring it; an error must never discard the draft. Check keyboard focus, Enter, screen-reader labels, wrapped translations and footer buttons on a small display.

## Recorder throughput, GIF/WebP export, library, styling, data export and languages (1.2.8)

- Recording: record a display for one minute at 144 FPS with hardware acceleration on and again off. The first file should play smoothly at the screen's rate with no missing or garbled frames (decode it with `scripts/analyze-recording-probe.py` for an objective check); the second is limited to 30 FPS by design. Record a single window: about 48 FPS is expected. Stop, pause and resume while a game or video plays. **Not tested** by the automated runs: hour-long recordings, other GPUs, mixed-DPI displays, remote-viewer output.
- GIF and animated WebP: open a short clip in the video editor, choose Save as → GIF animation and Animated WebP, change frame rate and width and watch the size estimate. Export, open the result in a browser and an image viewer and check duration, loop and colors. Existing files must not be overwritten and the source video must not change. Very long or large clips should show the size warning instead of exhausting memory.
- Screenshot style: in the editor open the Style tab, turn the presentation background on, change background, padding, corners, shadow and window bar and check that Copy and Save include them while the original image is unchanged.
- Settings archive: use Export… on the Settings page, change something, then Import… the archive and confirm settings, shortcuts and notes return after the restart and that a backup of the replaced data exists. A damaged or foreign zip must be rejected without changing data.
- Diagnostics: Copy report and paste it somewhere private; the user name, computer name, paths, e-mail and IP addresses must be replaced.
- Languages: switch to each of Ukrainian, Chinese, Portuguese, Japanese, Polish, Turkish and Italian, restart, and check the main pages, the screenshot editor, the recorder and the installer language menu for clipped or wrapped text. These translations have not had a native-speaker review.
- ARM64: `./scripts/publish.ps1 -Runtime win-arm64` produces an ARM64 portable folder. It was built and its binaries checked for the ARM64 machine type but **not run on ARM hardware**; start it on a Windows 11 ARM device and repeat the recorder, OCR, translation and background-removal checks.

## Editor polish, library entry and OCR (1.2.8)

- Screenshot editor: in both themes the Draw, Style and Hide data tabs show an icon above a readable label. Turn on the presentation background in Style: the canvas itself shows the gradient, rounded corners, shadow and window bar while you draw. Draw a long pen stroke on a 4K screenshot; it must follow the pointer without lag. Press Check screenshot: a rainbow rim runs around the picture and a light bar sweeps over it until the check is done (a still rim with animations off). The view-original button switches between a picture icon and a pen icon.
- OCR: scan or extract text from a dark-theme window with small text, from a page that mixes two alphabets, and from a plain light page; compare with the previous release. Check Check screenshot on a dark-theme screenshot that contains an e-mail address and a key.

## Text view and Image tools editing (1.2.8)

On the MSI monitor (and once on a monitor with a different scale, e.g. 150 %), in both themes:

1. **Scan screen text** (hotkey and dashboard card): select a region of a dark window with small text. The rainbow rim and light sweep should appear while it reads, then everything dims and the words light up in a wave from top to bottom. Drag across several lines, double-click a word, triple-click a line, press Ctrl+A / Ctrl+C and paste into Notepad. Check the pasted line breaks.
2. Put a web address, an e-mail address and a phone number in the region. They should be underlined; Ctrl+click opens them (use a harmless address), the context menu copies the link. Press F2 on a misread word, correct it, copy again: the correction is used. Close and reopen: the picture is unchanged.
3. Select a region with no text and a very large region: expect "No text found" and the existing crop guidance, no frozen window. Close the window while it is still reading.
4. With translation enabled, select words and press Translate: Text tools opens with exactly that text. Disable translation: the button disappears.
5. Screenshot editor: draw something, toolbar ▸ **Extract text**. The text view should include the drawing in the picture; **Back to editing** must bring back the tools, the drawing and Undo history. Repeat with layout A and B.
6. Image tools: open a PNG. Find Resize, Crop, Output, Background and **Annotate** above the controls to the right of the preview. In Annotate draw, then **Check screenshot** and **Hide all found**. Switch to Crop and verify the drawing is applied as one step that Undo removes. While in Annotate, the title-bar Undo/Redo are disabled. Closing the window with unbaked drawings asks to save.
7. The title-bar picture button changes to a pen while the original is shown and back again; hover text and screen-reader name say "Show original" / "Show edited". Press it while in Annotate: the drawing is baked and the original is shown on the normal canvas.
8. Image tools **Extract text** (the text icon next to it): the workspace is replaced by the text view, title-bar Undo/Redo/Original are disabled, **Back to editing** returns to the same tab.
9. Reduced motion on: no rim animation, the text view appears at once.
10. Translations of the new strings are machine-written; have native speakers review `text-select.*.json`.

## Clipboard and recognition quality (1.2.8)

1. Copy text from the text view (**Copy selection**, **Copy all**, Ctrl+C), a screenshot (**Copy image**) and a colour from the eyedropper about thirty times in a row while Windows clipboard history (Win+V) is on and, if you use one, a clipboard manager is running. None should show "Unable to open clipboard". Paste into Notepad and a drawing program to check the text and the picture. If a copy is refused, the message should name the program using the clipboard.
2. Only the button you press shows the check mark: **Copy selection** must not tick **Copy all** and the other way round.
3. Screenshot real pages with small text (a web shop button such as "Claim offer", a settings dialog, a spreadsheet, a code editor, a dark and a light theme, 100% and 150% scale). Compare the text view with what you see. Note misreadings of 9-10 pixel text separately; it is the known weak spot.
4. With Russian as the OCR language, scan a page that mixes Russian and English; install another Windows language with a dictionary (for example German) and repeat. The second alphabet should be read only when the first result has many unknown words.

## Auto-save, selection overlay, editor shortcuts and still-screen recording

- [ ] Fresh settings: **Clipboard and folder**. Verify Windows’ redirected Screenshots folder, fallback `Pictures\Screenshots`, unique file names and clipboard recovery on write failure. Upgrade with an explicit Clipboard/Save mode and custom directory: neither changes.
- [ ] Select Text, Translate and Read QR separately: no PNG or history item. With two QR codes, choose each result; files never open and web links require a click. Start another capture and confirm Screenshot is selected.
- [ ] With freeze enabled and 3 s selected, open a menu after selection. Verify live pixels, Esc cancellation, and safe cancellation on monitor disconnect. Check 100% and 150% scaling and negative monitor coordinates.
- [ ] Place a capture against each monitor edge. Check quick actions above/below, Escape and outside-click dismissal. Copy marked pixels and compare the original PNG hash. Delete the PNG and check that Copy original PNG path prompts to save.
- [ ] In Notes, preview Markdown with HTML, image references, links and code. Check for zero automatic resource loads. Open local MD/TXT/LOG files without a warning. Cancel a downloaded file warning, accept it once, reopen unchanged, then change its contents and verify the warning returns. Cancel the unsaved changes prompt and round-trip Cyrillic, BOM and line endings.
- [ ] With the save location on a removed drive or a read-only folder, the capture is still copied and the notice says it could not be saved.
- [ ] With Auto Redact review on, the review window still opens first and nothing is saved until Copy or Save there.
- [ ] Region selection with Freeze screen on: the loupe follows the pointer and shows exact pixels, the size badge matches the saved PNG's dimensions, and both stay on screen at every edge and corner, on each monitor and scale. With Freeze off (live screen) a smart suggestion can still be clicked.
- [ ] Screenshot editor: V P H A R O T B E C choose tools, Delete removes the selected annotation, Ctrl+C copies, Ctrl+S saves, Ctrl+Shift+Z redoes; none of these fire while typing text or in a text field.
- [ ] Record a mostly still desktop for a minute with a few clicks at the end, using the patched backend: playback has no freezes and includes the ending. Repeat with a window source and with a game.

## Interface refresh (1.3.0)

- [ ] Screenshot editor: **Extract text** is a labelled toolbar button beside **Check screenshot**; it opens the text view and Back to editing returns. It is not in the More menu, and Image tools still shows only its own Extract text button.
- [ ] Settings pages, tool settings and utility windows: every row has an icon that fits its title, in English and in at least one other language; the icon lights up under the pointer. Long titles and descriptions still wrap without overlapping the control at the minimum window width.
- [ ] Plain text buttons (Cancel, Save copy, Choose folder, Check for updates and similar) show a matching icon; buttons that already had their own icon show only one.
- [ ] Context menus, the tray menu and drop-down lists unfold when opened; with Animations off, or Windows animations off, they appear at once and nothing is left half-transparent.
- [ ] Opening any tool window: the content rises into place once and ends fully opaque and in its final position.
- [ ] In a non-English language, pin and unpin a window, trigger a shortcut conflict, and open the translation picker: the notices and language names are translated.

## Optional AI models (1.3.0)

Use the shipped catalog with disposable test media and an isolated test data folder. These are cases to run, not a record of passing tests; record the date, Windows build, hardware, display scaling and result. Any case not run is **Not tested**.

- [ ] Settings → AI models: each entry shows name, purpose, licence, state and download size; **Run on** offers only Processor; the short warning is under the list. Check English and one other language, light and dark.
- [ ] Download with the network off: the consent window opens, and after accepting, a clear message names the host; nothing appears installed and no `.download-*` folder stays in `%LOCALAPPDATA%\DesktopTools\Models`.
- [ ] Start a download, quit DesktopTools from the tray part-way, restart: the pack is **Not downloaded**, the next download starts cleanly and leftovers are removed.
- [ ] Download, then **Remove**: the confirmation appears, the folder and its entry in `consents.json` are gone, and the row offers Download again.
- [ ] Consent window on a 100 % and a 200 % display: the licence text scrolls, nothing is clipped, Download is disabled until the checkbox is ticked, Escape closes without downloading.
- [ ] Damage a downloaded file (change one byte): the feature reports the damage and the page shows **Damaged** with **Download again**.
- [ ] A downloaded translation pack appears under **Translation packs**; Remove deletes it and Text tools offers it again.
- [ ] Update or repair the app with packs installed: they stay installed. Export settings: the zip has no `Models` entries. Reset all app data: the `Models` folder is gone.

### OCR pack (1.3.0)

- [ ] Text tools → Text from screenshot → **Text reader** shows Windows OCR (default) and DesktopTools OCR pack. Choosing the pack lists Latin alphabet, Cyrillic, Chinese and Japanese; the one for the Windows display language is preselected; the status line says what is missing and **Download** is shown. Check English and one other language, light and dark, 100 % and 200 %.
- [ ] **Download** with the network off: the consent window opens for the text finder, then for the alphabet; after accepting, a clear error names the host and nothing is installed. Decline the second window: nothing is downloaded. With the network on: both packs download with the progress bar, the status reads *OCR pack ready*, and Settings → AI models lists both as installed.
- [ ] With the pack chosen and installed, Scan screen text over small (9–11 px) UI text on a secondary monitor, select words and copy: the text matches the screen; repeat in Extract text (screenshot editor, Image tools).
- [ ] Choose the pack but leave an alphabet not downloaded: scanning works with Windows OCR and says the pack for that alphabet is not downloaded. Damage the chosen recognizer (change one byte of `inference.onnx` or `inference.yml`): the scan falls back with the damaged notice, and the AI models page shows **Damaged** with **Download again**.
- [ ] Remove a pack on the AI models page while a scan with it is running: the scan finishes or reports a clear error, nothing crashes, and the next scan falls back to Windows OCR with the not-downloaded notice.
- [ ] Switch the reader back to Windows OCR: the Windows language list returns, the saved Windows language is kept, and scans no longer load the pack (memory drops back within about a minute after the last pack scan).
- [ ] Chinese and Japanese: scan a real Chinese and a real Japanese page and have someone who reads them judge the result (accuracy is **Not tested** by the automated checks).

### Transcripts (1.3.0)

- [ ] Record a short clip with system audio (play speech, for example Windows text-to-speech) on a secondary monitor. The saved-recording notice shows **Transcribe**; it opens the video editor with the **Transcript** tab. With the video editor disabled, the button is not shown.
- [ ] First Transcribe: the consent notice appears once; **Cancel** transcribes nothing, **Continue** does not ask again. Then, with the network off and no model: the licence window opens, and after accepting a clear error names the host and nothing is installed. Decline the licence: *Download canceled.* and nothing is downloaded. With the network on: the model downloads, the status says it is ready, and transcription starts.
- [ ] Transcribe the clip with Fast and with Accurate, once with **Automatic** and once with the language chosen: lines appear with times; choosing a time moves the playhead; search filters lines; edit a line, close and reopen the video: the edit is kept. `<video>.srt` is next to the video and plays in the Windows Media Player as captions.
- [ ] Put your own `<video>.srt` next to a video, then transcribe: DesktopTools asks before replacing it; declining keeps your file unchanged and says the transcript is kept in DesktopTools.
- [ ] **Save captions** as `.vtt` and `.txt`; open both and check times and text. Export a trimmed MP4 with a removed middle section, accept **Save captions for the copy?**: the captions next to the copy line up with its speech.
- [ ] Transcribe a recording of 30 minutes or more: progress advances, the window stays responsive, **Cancel** stops within a few seconds, and memory returns to normal afterwards. Transcribe a video without audio: *This video has no audio track to transcribe.* Transcribe silence or music only: few or no invented lines.
- [ ] Damage a model file (change one byte): Transcribe reports the model as damaged and the AI models page shows **Damaged** with **Download again**.
- [ ] Check the tab in English and one other language, light and dark, 100 % and 200 %: nothing is clipped; long labels wrap.

### Background quality, face finder and translation (1.3.0)

- [ ] Image tools → open a photo with hair or fur → Background → **Background model** → *High quality (optional download)* → **Remove background**: the consent window opens; decline: *Download canceled.*, the image and the choice are kept and nothing is downloaded. Accept: the download progress shows, then the removal runs and compare the hair against *Built-in* and record any improvement or regression (the quality model can remove wanted content). Check on a secondary monitor, English and one other language, light and dark, 100 % and 200 %.
- [ ] On a test PC with less than 6 GiB of available commit memory, High quality is refused with the message suggesting Built-in; the image is unchanged. Damage the pack (change one byte): the status says it is damaged and offers the download again; the built-in model is not used silently.
- [ ] After a removal, **Touch up**: **Restore** brings back a removed area, **Erase** removes a leftover; change **Brush size** from 4 to 200 px; each stroke is one Undo step, and undoing past the removal turns the brush off; rotate or crop: Touch up ends. Export a PNG: the touched-up mask is in the copy and the original file is unchanged.
- [ ] Screenshot editor → **Check screenshot** on a capture containing a photo of a face: the face row under the findings offers the face finder with its size; **Download** opens the consent window; after accepting, *Face finder ready*; check again: the face is suggested with the other findings and nothing is hidden until chosen. A capture without faces suggests none.
- [ ] Text tools → choose a language pair that needs a new translation pack → **Download**: the consent window opens for each new pack; decline any: *Download canceled.* and nothing is downloaded. Accept: the packs download with progress and translation works.
- [ ] Translate a passage of about 10,000–20,000 characters: the progress bar advances, the window stays responsive, **Cancel** stops within a few seconds; text over 20,000 characters is refused with the length message. Translate again within a minute: it starts without reloading; memory drops back about a minute after the last translation.
- [ ] Have someone who reads Russian (and each language of any downloaded pack) judge a few translations; subjective quality is **Not tested** by the automated checks.

## Smart file names and hidden file details (1.3.0)

- [ ] Settings → Capture → **File names** shows "Date and time" and "Smart" with the privacy note; check English and one other language, light and dark. With "Date and time", Clipboard and folder still saves `DesktopTools-<date>-<time>.png`.
- [ ] With "Smart", capture a region over a browser tab on a secondary monitor: the saved name starts with the browser name and contains the page title; capture the bare desktop: the name is the date-and-time one; capture an Outlook or Mail window whose title shows an e-mail address: the address is not in the name. Two captures in one second give `-2`. The Save PNG dialog suggests the same smart name.
- [ ] With "Smart", capture a Notepad window with an untitled document: the name is "Notepad – Untitled – <date>" (a real title is used as it is; OCR is not tried). Capture a region of the bare desktop with a large line of text on it (for example a sticky note or wallpaper text): that headline appears in the name, or the name is the date-and-time one if OCR took longer than 800 ms.
- [ ] With "Smart", capture windows whose titles hold a phone number, an IBAN, a card number or an API key: none of it appears in the name.
- [ ] Image tools: open a phone photo with location (JPEG) and a PNG that has text chunks. Annotate → Hide data shows "This file contains hidden details: …"; Export shows the same line and the checkbox. Export unticked and ticked, then check each copy in File Explorer → Properties → Details: ticked has no GPS, camera, date taken, author or comments; the original file's Properties and modified time are unchanged.
- [ ] A tick in the Hide data panel is ticked in the export dialog for the same image; opening another image starts unticked. A screenshot in the editor says it has no hidden details and the checkbox is unavailable.
- [ ] A wide-gamut photo with an embedded Display P3 profile, exported as PNG ticked and unticked, looks the same in the Photos app as the original next to it (colours far outside sRGB may be slightly less saturated: exports are sRGB).


## Additional local AI release checks (1.3.0)

- [ ] Before consent, observe network activity: opening the pack list or consent window sends no model request. Cancel leaves files untouched. Accept a pack: only catalog publisher/download hosts are contacted, files match catalog size/SHA-256, and no test content is uploaded. Check the same flow for a translation route needing two packs; decline the second and verify neither is downloaded.
- [ ] Inspect a completed model folder for licence, attribution and source revision; a translation folder has its README, attribution and licence. Export/import settings excludes model files and acceptance records. With disposable app data, test update, repair and both uninstall data choices. Retain captions beside user videos unless the user deletes them.
- [ ] Retry a cancelled, truncated or checksum-mismatched download in a developer fixture; it starts cleanly and never offers a partial pack as installed. Change the fixture revision or licence text: the next download asks for fresh consent, while an already installed pack continues to work.
- [ ] Start a translation, then Check screenshot with the face pack installed: text findings remain usable and the face row says faces were not checked if the runtime is busy. Repeat after the translation finishes. Check harmless faceless pages for false positives and a range of consenting subjects for missed faces.
- [ ] Run repeated OCR, background removal, transcription and translation; switch between them and close each window mid-work. After idle, removal and Quit, check session/handle release. Separately run and record the design's 200-screenshot / 50-editor memory plateau scenario; idle model release alone does not prove that scenario.
- [ ] Review every new consent, OCR, transcript, filename, metadata and background/face dialog in all 12 UI languages at minimum size, both themes, 100% and 200% scale. Use the exact-string review list in [the language review](localization-review-1.3.0.md). Verify recording/sharing privacy from an actual receiving viewer; API success alone is insufficient.

## Winter desktop effects

- Enable snowfall on two displays. Drag an ordinary window slowly, then quickly, across the seam. Watch the top corners during the drag and immediately after release. The snow should follow the frame, shed more on fast moves and stop moving when the window stops.
- Line up two windows at the same height with different amounts of snow. Slide one over the other, cover the whole rear title bar, and reverse their stacking order. Each bank keeps its own profile. The higher crest should remain visible above the front window, with the foreground snow painted on top. Separate them and check both profiles immediately. Move a floating palette across the snow, then close it without changing focus. Check that the exposed snow remains and the cutout clears.
- Brush a gap in a bank. Minimize its window, hover over the taskbar thumbnail, then restore it. Check that the gap survives, the thumbnail has no bank and no floating strip appears ahead of the window. Repeat with Windows animations off and with a drag immediately after restoring.
- Repeat with a snowball resting on the window. With animations enabled, the bank and snowball should ease into view together. Start dragging during the transition and check that neither object jumps back to the old position.
- In play mode, roll a ball, drop it and right-click to scatter it. Move another window across a snowman. Only the covered part should disappear. Stop effects and check that all displays clear and idle rendering stops.
- In the integration project, run `--winter-offer-only` for fixture screenshots, window tracking, native frame intervals, effects persistence and cleanup. The intervals measure successful layer updates. Check perceived motion separately on the physical displays.
- Run `--snow-restore-only` to minimize and restore a test window over another snowy window. The rear bank should be masked on the first survey while its exposed end stays visible. Repeat manually with the taskbar button and the thumbnail switcher.
- Run `--snow-drag-only` with the desktop otherwise idle. It moves one of six overlapping test windows 192 times with snow off and again with snow on. Compare input latency, CPU time and native updates while loose snow falls from the window.
- The same check samples the actual snow HWND after 48 rapid position changes, including eight reversals with the WPF thread busy. It also exercises a custom title bar without move/size events, cropping at the display edge, immediate return from offscreen and shutdown during a drag. These timings start when `SetWindowPos` returns and exclude physical display latency. Check the visible result separately by dragging a standard and a custom title bar across both monitors, including while another window partially covers the snow.
- Run `--snow-powder-only` to shake a window on each display, scatter a snowball, then use the full particle budget. The test pauses its own UI dispatcher for 43 ms at a time and measures successful native updates with changed particle positions. Check the tail intervals as well as the average. It also checks that the fast timer stops, restarts and releases the surface when disabled. These measurements exclude compositor and panel latency.
- Run `--snow-visible-only` with each display unobstructed. It samples a small area inside its own dark test window as the window moves, stops with the drag still active, and releases. It then scatters snow with the background frozen to verify that partial updates reach the desktop on their own. Compare visible changes per second and the 95th percentile of the gaps with the native update rate. The test keeps timings only. It simulates a drag without controlling the mouse and cannot measure physical panel refresh.
- Run `--snow-exceptions-only` for the app picker, settings, scoped pause and resume, and thumbnail cleanup. It supplies the active window handle from its own fixtures, moves them across displays and checks the center pixel of a synthetic preview. In **Desktop effects → App exceptions → Manage**, also try a running app, a typed executable name and multiple local .exe files from Browse. Only executable names should persist. Switch between an excluded app and a different app, including in fullscreen. Snow and play should pause on the excluded app's display while the countdown and other displays continue. Remove the exception and restart to check persistence.
- Run `--snow-only` for offscreen pixel checks at 100%, 125%, 150% and 200% scale. Run `--snow-load-only` with the desktop idle to measure standalone process CPU, managed allocations and presentations per display at normal and maximum density. Record display sizes and scaling alongside the results. The process CPU measurement excludes the desktop compositor.
