# Roadmap

See the [2.0 preview notes](releases/2.0.0.md) for changes under test and [GitHub Releases](https://github.com/vg2222/DesktopTools/releases/latest) for the latest published build. The items below describe test priorities and possible future work. They have no scheduled release dates.

## Release readiness

Use the [manual checklist](manual-testing.md) to record evidence for each candidate build.

- Check local document opening, Markdown preview, find and replace, save conflicts and Windows default-app choices with disposable files.
- Check first-run setup, confirmation dialogs, notification placement and keyboard navigation at minimum window size in all supported interface languages.
- Observe rendering and pointer behavior on physical mixed-DPI 100%, 150%, and 200% displays, including monitor disconnects.
- Reproduce the Chrome pointer-drag and window-ordering report on the affected setup.
- Validate real microphone and system-audio synchronization, additional GPU/encoder combinations, hour-long recording, and unique-frame throughput at the 144 FPS target.
- Observe capture exclusion, sharing-only blackout, controls, and ink from a separate Discord, Teams, or equivalent viewer.

These results will be recorded as compatibility evidence. Native API success alone does not establish what a remote viewer receives.

## Future candidates

- Wider hardware and screen-sharing compatibility coverage.
- Optional signing and automated provenance for published binaries.
- Additional OCR language guidance and translation pairs where suitable offline models and licenses are available.
- Improved multi-monitor annotation workflows and stylus support.
- Video editing beyond the current single-clip operations.

Remote desktop control, cloud accounts or sync, subscriptions, and cross-platform ports are outside the current scope.
