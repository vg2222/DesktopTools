# Text editor, screen OCR and translation

Use the **Text editor** for local documents, **Scan screen text** for words in a picture and **Text tools** for translation. The document editor is part of the [2.0 preview](releases/2.0.0.md).

## Text editor

Open a local `.md`, `.txt` or `.log` file with **Ctrl+O**. Markdown opens in a reading view. Press **Ctrl+E** to edit the source or return to the preview. The preview formats headings, lists and tables locally without fetching linked images or running embedded code. To make DesktopTools the default for Markdown, use **Default app for .md files** and confirm the choice in Windows Settings. You can keep your existing default.

| Task | Shortcut or action |
| --- | --- |
| Start a document in another window | Ctrl+N |
| Save or save a separate copy | Ctrl+S or Ctrl+Shift+S |
| Find text | Select a phrase and press Ctrl+F. Use **Aa** to match case. |
| Move between results | F3 or Shift+F3. Esc closes the search bar. |
| Replace text | Ctrl+H, then **Replace** or **Replace all**. Selecting a match in a Markdown preview opens the source. |
| Undo or redo in the editor | Ctrl+Z, then Ctrl+Y or Ctrl+Shift+Z |
| Mark selected Markdown as bold, italic or a link | Ctrl+B, Ctrl+I or Ctrl+K while editing source |
| Wrap long lines or reset zoom | Alt+Z in source view or Ctrl+0 for 100% zoom |

**If a file won’t open**, check its size, location and encoding. The editor accepts up to 1 MiB (1,048,576 bytes) on a local fixed or removable drive. Use UTF-8 or UTF-16 with a byte-order mark for UTF-16. Keep line endings consistent throughout the file. Network paths and files reached through junctions or symbolic links are unsupported.

Windows may mark a downloaded file as coming from the internet. Check the displayed path and open it only if you trust the source. A changed copy can prompt again. Saving preserves the original encoding and line endings. If the file changed on disk while you were editing, use **Save as** with a new name and compare the copies.

## Read or translate screen text

When you translate a capture, the app places each translated line over the original picture. Click a line to copy it. Choose **Text** to compare or edit the source and translation side by side, then **Selected area** to return to the picture. Pasted text opens directly in the editor.

DesktopTools checks the language of selected text and screen captures locally. If the text is already in your target language, the app reverses the pair for that selection. For example, with English → Russian saved, selecting Russian text gives you Russian → English. Your saved pair stays the same. For ambiguous labels or mixed languages, check both language menus before translating.

Use **F11** to fill the display and **F11** or **Esc** to return. **Ctrl++**, **Ctrl+−** and **Ctrl+0** enlarge, shrink and reset the current view. **Ctrl+Enter** starts translation.

- **Ctrl+Alt+R** opens selected text for review and translation. Choose the source and target languages, then select **Translate**. English and Russian are bundled. See [offline languages](offline-languages.md) for additional pairs. Source edits and direction changes cancel obsolete work. Unsupported applications get an explicit paste fallback. Clipboard contents are untouched until you click Copy.
- **Ctrl+Alt+E** lets you select an area of the current screen and opens it in the text view (see below): the picture is dimmed, every recognized word is outlined and can be selected and copied straight from the picture; translating hands the text to this window. No screenshot file, screenshot-history entry or automatic clipboard write is made. This uses temporary captured pixels internally; it does not require taking/saving a screenshot first.
- Both shortcuts are editable using the existing recorder on Shortcuts. The tools can also be launched from Home or the quick wheel. Direction and OCR language preferences save locally.

**Text reader** in the text-tools window chooses how text is read: By default text is read with the DesktopTools OCR pack once its alphabet is downloaded and with Windows OCR until then; choosing one of the two keeps it. **Windows OCR** uses Windows-installed language packs; install missing OCR languages in Windows Settings. **DesktopTools OCR pack** uses optional models (about 13–21 MB per alphabet) that read small text more accurately; its language list shows the Latin, Cyrillic and Chinese/Japanese alphabets. **Download** asks you to accept each missing model's licence first and then downloads it from the publisher; nothing is downloaded before you accept. Until the pack is downloaded, or if it is damaged, text is read with Windows OCR and the result says so. The choice applies to Scan screen text and Extract text too. Details, sizes and accuracy: [Optional AI models](ai-models.md#ocr-pack). Region selection follows the capture monitor setting, including the default all-monitor desktop. Escape cancels region selection and prior drawing mode is restored. Freeze-frame content is ignored for screen-text recognition: it reads the live desktop. DesktopTools control windows are temporarily hidden while reading pixels.

The processing indicator pulses only while work is active and visible, and respects disabled/reduced animation preferences. Cancel/Escape stops processing; close cancels and releases resources. OCR has a two-minute operation timeout; translation has a 30-minute timeout and can be cancelled. Native model initialization can take a moment to respond to cancellation.

## Translation limits

Translation runs locally. English and Russian are bundled. A request can contain up to 20,000 characters. DesktopTools splits long sentences at clause or word boundaries to stay within the model’s 256-token limit. A single unbroken string may still exceed that limit. The translator preserves line breaks, tabs and indentation, and leaves recognized web addresses, email addresses and inline code in backticks unchanged. Check names, numbers and technical terms before using the result.

The translator uses up to four beams for each sentence. Repeated sentences within a request share a translation. The app discards this lookup table when the request ends. The models and tokenizer stay available for subsequent requests until the runtime releases the models after 60 seconds of inactivity, a model change or exit. Translation through English uses two pairs of models. Cancel stops the current request, and editing the source discards stale results.

**Additional translation packs** (other language pairs) are optional downloads. **Download** in Text tools first shows each new pack's licence in the same consent window as Settings → AI models; declining any of them downloads nothing and says *Download canceled.* Packs come from their publisher at a pinned revision and are checked against their SHA-256 checksums; downloaded packs are listed, and can be removed, on Settings → AI models. The selected-text provider uses UI Automation TextPattern, avoids password fields and does not inject Ctrl+C. Slow providers time out after three seconds; at most one provider query can remain pending. Applications without accessible selections, elevated apps and browser-specific selection behavior may require paste or OCR.

## Build and licensing

Run `./scripts/fetch-translation-models.ps1` before building from a clean checkout. ONNX weights are excluded from Git history; the script fetches only pinned manifest URLs and verifies SHA256. Portable users need no separate .NET installation; English–Russian models are included, while other translation directions and the OCR pack are optional downloads. Package creation checks every model asset and required notices. CI downloads the pinned models before building.

See the translation credits in [third-party notices](../THIRD-PARTY-NOTICES.md). EN→RU model: Apache-2.0; RU→EN: CC BY 4.0. Conversion/quantization by Xenova. ONNX Runtime and Microsoft.ML.Tokenizers are MIT. App source remains MIT.

## Verification

`--translation-only` integration checks actual EN↔RU sentences, preservation of opening sentences/paragraphs, input limits, canceled requests and reuse after cancellation. `--text-tools-only` checks the window, animation visibility, stale results, OCR fixture, UI Automation extraction from a known helper, direct screen-region OCR, cancellation/disable cleanup, history preservation and clipboard sequence stability. Native desktop/OCR checks need an interactive Windows session and an installed English OCR pack. Tests do not synthesize keyboard or mouse input.

Foreground hotkey selection in every editor/browser, mixed-DPI screen-text accuracy, large OCR areas and subjective translation quality still need broader manual compatibility testing. Windows refused unattended foreground activation of the helper, so selection extraction was verified against its known UI Automation element without forcing user focus.

## Text recognition quality

With Windows OCR in use (the default until the OCR pack is downloaded), screen text, text tools and the text view read pictures with Windows OCR plus local preparation. The optional OCR pack uses its own pipeline; see [OCR pack](ai-models.md#ocr-pack). The first reading is made at 2x and tells how large the text is. Further readings follow at the magnification that suits it (3x for ordinary UI text, 4x for very small text, 2x for large): the picture as it is, as plain luma grey (which removes the coloured fringes of ClearType) and as a polarity-neutral "ink" map (every pixel compared with its neighbourhood, which rescues light-on-dark text), in overlapping tiles so large screenshots work. The number of readings is limited by a pixel budget, so a full-screen capture costs about three seconds.

The readings are combined word by word (`OcrConsensus`): lines of different readings that sit on top of each other form a row, and words that sit on top of each other form a place. For every place the candidate of each reading is scored with the Windows spelling dictionary for the word's alphabet (the language you selected, and English or Russian for the other alphabet when Windows has a dictionary) plus the agreement of the other readings; unknown words, mixed alphabets and stray accents count against a candidate. A word the dictionary does not know that is a few cheap OCR confusions away from a real word (rn for m, an accent mark for a letter, l for i) or that Windows itself suggests with such a difference is replaced by it ("Claün offer" becomes "Claim offer"). A second alphabet is read only when the first result has many unknown words, and its words compete place by place. Languages without a Windows dictionary keep the readings' agreement and the alphabet checks.

`--ocr-bench` draws phrases the way programs draw text (GDI ClearType, coloured sub-pixel edges) in 15 fonts, 10 sizes and 10 colour schemes, with English and Russian phrases, and reports exact phrase matches by size, scheme and font plus the worst misreadings (`OCR_BENCH_IMAGES`, `OCR_BENCH_SEED`, `OCR_BENCH_MODES`; modes `single`, `current` and `v:<plain|ink|gray>:<scale>:<hq|legacy>` for single readings, and an oracle row for the best of all). On the development PC (English and Russian OCR installed), seed 21, 1,582 phrases: plain Windows OCR 69.9% exact, this reader 92.9% (98.5% of characters). 12 pixel text and larger is 95-100% exact; 9-10 pixel text is 69-72%, with thin serif and Courier fonts the weakest. `--ocr-quality-only` keeps the earlier synthetic cases (dark themes, gradients, Russian, code): average 79% to 96%. `--ocr-consensus-only` checks the word choice and repair with a fixed word list. These are synthetic images; real screenshots are noisier.

The sensitive-data check (Hide private data) keeps its own readings with the original magnification it was tuned on; it does not use the word choice.

## Text view (Scan screen text, Extract text)

The text view shows the picture with everything dimmed except the recognized words, which stay at full brightness inside a thin outline, so it is clear what can be copied. While the picture is being read the same rainbow rim and sweeping light as **Check screenshot** run; with reduced motion they are replaced by a still rim.

- **Selecting:** drag over the words (reading order, like a PDF); double-click selects a word, triple-click a line, **Ctrl+A** everything, **Esc** or a click on empty space clears. **Ctrl+C**, **Copy selection** and **Copy all** copy plain text, words joined by spaces and lines by new lines.
- **Links:** web addresses, e-mail addresses and phone numbers get a second colour and an underline. **Ctrl+click** opens them; the right-click menu can copy the link.
- **Fix text:** **F2** or the context menu on a word opens a small box over it. A fix only changes what is copied or translated; the picture is never touched.
- **Translate** sends the selection (or all text) to the local translator in Text tools when translation is enabled.
- **Zoom:** **Ctrl+wheel** zooms, middle-button drag or **Space+drag** pans, **Ctrl+0** fits.
- **Where it lives:** the large "Scan screen text" window; **Extract text** in the screenshot editor toolbar and in Image tools. In both editors a **Back to editing** button returns to the tools with nothing lost.

Words come from the same best-line selection as the plain text reading (`LocalOcr.RecognizeWordsAsync`), so the boxes and the copied text agree. `--text-selection-only` checks the layout, the dimming (pixels inside and outside the word boxes), selection, fixes, a blank picture, cancelling mid-scan, the standalone window and both editor integrations; the unit tests cover the selection model and the link detector.
