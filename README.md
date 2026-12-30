# DesktopTools

![DesktopTools in action](assets/readme/hero.gif)

🇬🇧 [English](README.md) · 🇷🇺 [Русский](README.ru.md) · 🇩🇪 [Deutsch](README.de.md) · 🇫🇷 [Français](README.fr.md) · 🇪🇸 [Español](README.es.md)

⭐ **Like having your tools in one place? [Star DesktopTools on GitHub](https://github.com/vg2222/DesktopTools) and help more people find it.**

![Windows 11 x64](https://img.shields.io/badge/Windows_11-x64-0078D4?style=flat)
[![Latest release](https://img.shields.io/github/v/release/vg2222/DesktopTools?style=flat&color=2563eb)](https://github.com/vg2222/DesktopTools/releases/latest)
[![MIT licensed](https://img.shields.io/badge/Open_source-MIT-64748b?style=flat)](LICENSE)
[![Local processing](https://img.shields.io/badge/Processing-local-0f766e?style=flat)](docs/security-checks.md)

## 🪟 Your Windows toolkit for screenshots, recording, presentations, and everyday work

## 🚀 Get DesktopTools

<p align="center">
  <a href="https://github.com/vg2222/DesktopTools/releases/latest"><strong>⬇️ Download for Windows 11 x64</strong></a> ·
  <a href="docs/releases/2.1.1.md">✨ What’s new in 2.1.1</a> ·
  <a href="https://www.desktoptools.cc/">🌐 Website</a>
</p>

| Version | How to start |
| --- | --- |
| 💻 **Setup (.exe)** | Run the file ending in `-setup.exe` to install or update DesktopTools for your Windows account. |
| 📦 **Portable (.zip)** | Extract the entire `-portable.zip` into its own writable folder. Open `DesktopTools.exe` there and keep your own files elsewhere so in-place updates work. |

🛡️ Both downloads include .NET. The builds are unsigned, so Windows may show a SmartScreen warning. [Check the SHA-256 hash](docs/security-checks.md) against the [latest checksums](https://github.com/vg2222/DesktopTools/releases/latest/download/SHA256SUMS.txt).

---

## ✨ One toolkit, fewer apps

📷 **From a quick screenshot to a full walkthrough.** Capture a region, mark the important detail, or record a window with your voice.

🎤 **Keep your audience with you.** Draw over your screen, point with a laser, bring a spotlight to the detail, or stay on track with a teleprompter and timers.

🧩 **Clear the small tasks, too.** Read text from a screenshot, translate locally with offline language packs, keep notes nearby, generate a QR code, or crop an image before sharing.

## 📸 Three ways to get started

### 🏠 A home for your everyday tools

Pin your favorite tools to Home. Press **Ctrl+K** to find a tool or a recent capture, then use the arrow keys and press **Enter** to open it.

![DesktopTools Home](assets/readme/home.png)

### ✏️ Make a guide from screenshots

1. **Capture the first step.** Press **Ctrl+Alt+S** and drag over the part of the screen you need. On a fresh install, DesktopTools copies the image and saves a PNG in the Windows Screenshots folder.
2. **Show where to click.** Choose **Edit** in the notification. Add an arrow or cover a private detail, then save a copy.
3. **Put the steps in order.** Press **Ctrl+K** in the main window and find **Step-by-step guide**. Use **+** on thumbnails in **Folder** or **Recent**, then choose **Add selected**. Add captions, drag steps to reorder them and export one PNG.

![Screenshot editor with annotations](assets/readme/editor.png)

### 🎬 Record the right view

Prefer video? [Record a window, region or screen](docs/screen-recorder.md) with microphone or system audio, then [trim and crop a copy](docs/video-editor.md). A short test recording helps you check the sound before a long take.

![Screen recorder with a selected source](assets/readme/recorder.png)

## ⌨️ Everyday shortcuts

| Action | Default shortcut |
| --- | --- |
| 🔍 Find a tool or recent capture | **Ctrl+K** |
| ✂️ Capture a region | **Ctrl+Alt+S** |
| 🔤 Extract text from the screen | **Ctrl+Alt+E** |
| 🖌️ Draw / interact | **Ctrl+Alt+D** |
| 👁️ Show / hide drawing controls | **Ctrl+Alt+H** |
| 🔴 Laser pointer | **Ctrl+Alt+L** |
| 🔦 Spotlight | **Ctrl+Alt+O** |
| ❄️ Freeze frame | **Ctrl+Alt+F** |

## 🧰 More everyday tools

| Task | Try this |
| --- | --- |
| 🔤 Read text in an image | Press **Ctrl+Alt+E** and select an area. Copy individual lines or use [offline translation](docs/offline-languages.md). |
| 📝 Edit a document | Open a local Markdown, TXT or LOG file in the [text editor](docs/text-tools.md). **Ctrl+E** switches between Markdown source and the formatted page. |
| 🔗 Share a link | Paste a URL into **QR Generator**, choose colors and corner style, then copy or save the PNG. Scan it before sharing. |

🌍 The interface is available in **12 languages**. Offline translation supports **20 languages**, with English–Russian included. You can also keep notes on screen, follow a teleprompter or turn a recording into editable subtitles.

## 🤖 Optional local AI tools

- 🔎 **Read text:** keep Windows OCR or download the OCR pack for Latin, East Slavic Cyrillic or Chinese/Japanese text. Scan screen text and Extract text follow your choice.
- 🎙️ **Transcribe recordings:** the video editor's Transcript tab makes searchable, editable timed lines with Fast or Accurate speech models. Save SRT, VTT or text; an MP4 export can have a separate caption file matched to its edits.
- 🖼️ **Improve images:** an optional background quality pack adds finer masks, with Restore/Erase touch-up. The optional face finder suggests faces to cover in Check screenshot; you decide what to hide.
- 🧹 **Names and hidden details:** turn on Smart screenshot names based on the app and window title, or tick Remove hidden details when exporting an image copy. Both leave the original unchanged and need no model download.

## 🔒 Privacy and screen sharing

DesktopTools processes screenshots, recordings and documents on your PC. No account is required. Update and news checks contact GitHub and can be turned off separately. [Optional models](docs/ai-models.md) for transcription, OCR and image editing download after you accept the publisher’s license.

👀 Windows can exclude controls and floating notes from some captures. Drawings and pointer effects are meant to be seen. [Check the viewer’s screen](docs/sharing-blackout.md) before presenting anything sensitive.

## ⚙️ Make it yours

🎨 Choose a sidebar or top bar, try different corner shapes and preview animations in **Settings → Appearance**.

📌 Closing the main window leaves DesktopTools in the system tray. Click the tray icon to reopen it, or choose **Quit** to exit. If a shortcut conflicts with another app, change it in **Shortcuts**.

<details>
<summary><strong>Requirements and troubleshooting</strong></summary>

Windows 11 x64. Recording, offline translation and background removal require the Microsoft Visual C++ x64 Redistributable. Recording and video editing use Windows Media Foundation. Open **Diagnostics** to check installed components, OCR languages and shortcuts.

[Compatibility](docs/compatibility.md) · [Updates and repair](docs/updates.md) · [Report a bug](https://github.com/vg2222/DesktopTools/issues/new?template=bug_report.yml)

</details>

<details>
<summary><strong>Build and contribute</strong></summary>

Use the .NET SDK specified in [global.json](global.json). Run these commands in PowerShell from the repository root.

```powershell
./scripts/fetch-translation-models.ps1
./scripts/build.ps1
./scripts/test.ps1 -NoBuild
```

[Contributing](CONTRIBUTING.md) · [Architecture](docs/architecture.md)

</details>

## Help make DesktopTools better

If DesktopTools earns a place on your desktop, [give it a star](https://github.com/vg2222/DesktopTools). Found something that needs attention? [Report a bug](https://github.com/vg2222/DesktopTools/issues/new?template=bug_report.yml) or [request a feature](https://github.com/vg2222/DesktopTools/issues/new?template=feature_request.yml).

[Help translate or test DesktopTools](https://www.desktoptools.cc/support/)

---

[MIT](LICENSE) · [Security](SECURITY.md) · [Third-party notices](THIRD-PARTY-NOTICES.md)
