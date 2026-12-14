# OCR verification for the 2.0 preview

These measurements come from the development build tested before the preview was renumbered. They do not establish results for the final 2.0.0 binaries.

Tested on 12 December 2026 with a Release build on Windows 11 x64, build 26300. Windows OCR had English (`en-US`) and Russian (`ru`) installed. The optional PP-OCRv5 test used all seven files from the [model catalog](../src/DesktopTools/Assets/Models/catalog.json) in an isolated folder. Their sizes and SHA-256 hashes matched. All recognition ran locally.

## What changed

Windows reported a 1.2° angle on one reading of a 14 px Cambria sample and zero on another. Near the edge of the image, the same word moved about seven pixels between readings. Combining the boxes duplicated words and sometimes entire lines. DesktopTools now uses the [angle reported by Windows](https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr.ocrresult.textangle) to rotate word boxes around each tile’s centre before moving them into the source image. A regression test checks both rotation directions, magnification and tile offsets.

## Results

The ClearType benchmark used seed 7, 120 images, 704 English phrases and 84 Russian phrases. It covered 15 font and weight combinations, 9–28 px text and ten colour schemes. Each image contained one language. The matching reader and the pack received the intended language or alphabet. Automatic OCR received only the image.

| Reader | Whole images exactly matched | Mean character accuracy | Phrase hits |
|---|---:|---:|---:|
| Windows, one pass | 54/120 | 80.13% | 526/788 |
| Windows, matching language before fix | 76/120 | 84.61% | 733/788 |
| Windows, matching language after fix | 86/120 | 98.96% | 732/788 |
| Windows, automatic before fix | 63/120 | 83.91% | 710/788 |
| Windows, automatic after fix | 71/120 | 98.27% | 709/788 |
| PP-OCRv5, matching alphabet | 114/120 | 99.90% | 782/788 |

Whole-image comparisons collapse whitespace and preserve case, punctuation and order. Character accuracy averages each image’s score of `max(0, 1 − edit distance / expected length)`. A phrase hit only requires the phrase to occur within one or two consecutive output lines. Extra text can still score a hit. Both Windows modes lost one phrase hit while improving full transcripts. The harness now reports both measures and excludes unavailable languages from the averages.

The 16 separate WPF examples averaged 79.00% for one pass and 95.77% for enhanced Windows OCR. Code at 12 px remained difficult at 78% in both themes. Automatic OCR reproduced the normalized mixed English/Russian text and selectable words in both the 14 px dark and 18 px light examples.

Four 1120×800 screenshots of the application’s Home and About pages in English and Russian were reviewed separately. Automatic OCR read the body text in both alphabets. Icons sometimes became stray letters, a high-contrast capture button was missed, and version digits were misread. The synthetic scores above do not measure those screenshots.

The real pack passed English and Russian examples, a 60-line image crossing strip boundaries, and missing, damaged and removed pack fallback checks. Chinese and Japanese returned the two expected sample strings in a smoke test. **Not tested** for broader Chinese or Japanese accuracy, arbitrary desktop content or other Windows builds.

## Reproduce

Run the Release integration harness with `--ocr-consensus-only`, `--ocr-quality-only` and `--ocr-pack-only` individually. For the comparison, set `OCR_BENCH_IMAGES=120`, `OCR_BENCH_SEED=7` and `OCR_BENCH_MODES=single,current,auto,pack`, then run `--ocr-bench`. Set `OCR_PACK_SOURCE` to the directory containing the [expected model files](../tests/DesktopTools.IntegrationTests/OcrPackChecks.cs) for the pack checks. Omit `pack` for a Windows-only run. Fonts, installed languages and platform versions can affect the measurements.
