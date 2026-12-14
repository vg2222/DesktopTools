# DesktopTools icon sources

The interface uses [Microsoft Fluent System Icons](https://github.com/microsoft/fluentui-system-icons) 1.1.341 under the [MIT license](LICENSE.txt). The unchanged 24-unit SVGs come from the [published SVG package](https://registry.npmjs.org/@fluentui/svg-icons/-/svg-icons-1.1.341.tgz).

`scripts/import-fluent-icons.ps1` combines the SVG paths for WPF in `geometry.json`. The Warning, Redaction and Heart entries use the separate WPF paths defined in the importer. They have no corresponding Fluent SVG in this directory.

[AppIcon.svg](AppIcon.svg) is DesktopTools artwork depicting a capture frame with a central focus point. `scripts/generate-icon.ps1` renders the Windows ICO, the app PNG and the matching website PNG.
