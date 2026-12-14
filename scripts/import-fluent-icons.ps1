param([string]$Source = 'artifacts/fluent-icons/package/icons')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$target = Join-Path $repo 'src/DesktopTools/Assets/Icons'
New-Item -ItemType Directory -Force $target | Out-Null
# A string names a Fluent SVG. Local WPF paths keep their original fill rule and 24-unit bounds.
$map = [ordered]@{
 Warning=@{ Geometry='F0 M0,0 L0,0 M24,24 L24,24 M10.45,3.8 A1.75,1.75 0 0 1 13.55,3.8 L22,19 A1.5,1.5 0 0 1 20.7,21.25 H3.3 A1.5,1.5 0 0 1 2,19 Z M12,4.4 L3.55,19.65 H20.45 Z M11.2,9 H12.8 V14.5 H11.2 Z M12,16 A1,1 0 1 1 12,18 A1,1 0 1 1 12,16 Z' }
 Color='color'; Help='question_circle'; Window='window'; Refresh='arrow_clockwise'; Lock='lock_closed'
 RotateLeft='arrow_rotate_counterclockwise'; RotateRight='arrow_rotate_clockwise'; FlipHorizontal='flip_horizontal'; FlipVertical='flip_vertical'
 Check='checkmark'; Search='search'; Background='color_background'; Select='cursor'; Shield='shield_checkmark'
 ScanText='scan_text'; Prompter='slide_text'; Ruler='ruler'; Click='cursor_click'; Image='image'; Record='record'; Video='video_clip'
 More='more_horizontal'; Notes='note'; Audio='speaker_2'; MutedAudio='speaker_off'; QR='qr_code'; Translate='translate'; Eyedropper='eyedropper'
 Timer='timer'; Star='star'; File='document'; Folder='folder'; Utilities='desktop_toolbox'; Home='home'; Pen='pen'; Draw='pen'; Capture='screenshot'
 Settings='settings'; Shortcuts='keyboard'; About='info'; Highlighter='highlight'; Arrow='arrow_up_right'; Line='line'; Rectangle='square'
 Redaction=@{ Geometry='F1 M0,0 L0,0 M24,24 L24,24 M0,0 M4 4.5h10a.75.75 0 0 1 0 1.5H4a.75.75 0 0 1 0-1.5zM5.5 9h13A2.5 2.5 0 0 1 21 11.5v1a2.5 2.5 0 0 1-2.5 2.5h-13A2.5 2.5 0 0 1 3 12.5v-1A2.5 2.5 0 0 1 5.5 9zM4 18h7a.75.75 0 0 1 0 1.5H4a.75.75 0 0 1 0-1.5z' }
 Ellipse='circle'; Text='text_font'; Swap='arrow_swap'; Copy='copy'; Save='save'; Plus='add'; Play='play'; Pause='pause'; Stop='stop'; Number='number_circle_1'
 Eraser='eraser'; Undo='arrow_undo'; Redo='arrow_redo'; Clear='delete'; Close='dismiss'; Minimize='subtract'; Maximize='maximize'; Crop='crop'; Interact='cursor'
 Present='presenter'; Monitor='desktop'; Notifications='alert'; Behavior='cursor_hover'; Laser='target'; Spotlight='flashlight'; Freeze='pause'; Pin='pin'; Options='options'
 Heart=@{ Geometry='F1 M0,0 L0,0 M24,24 L24,24 M12 21 3.5 12.7A5.6 5.6 0 0 1 12 5.4a5.6 5.6 0 0 1 8.5 7.3Z' }
 Chevron='chevron_right'
}
$geometry = [ordered]@{}
foreach ($entry in $map.GetEnumerator()) {
 if ($entry.Value -is [hashtable]) {
  $geometry[$entry.Key] = $entry.Value.Geometry
  continue
 }
 $name = $entry.Value + '_24_regular.svg'
 $file = Join-Path (Join-Path $repo $Source) $name
 if (-not (Test-Path -LiteralPath $file)) { throw "Missing Fluent asset $name" }
 $destination = Join-Path $target $name
 if ([IO.Path]::GetFullPath($file) -ne [IO.Path]::GetFullPath($destination)) {
  Copy-Item -LiteralPath $file -Destination $destination
 }
 [xml]$svg = Get-Content -LiteralPath $file -Raw
 $paths = @($svg.svg.path | ForEach-Object { $_.d })
 if ($paths.Count -eq 0) { throw "No paths in $name" }
 $geometry[$entry.Key] = 'F1 M0,0 L0,0 M24,24 L24,24 M0,0 ' + ($paths -join ' M0,0 ')
}
$geometry | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $target 'geometry.json') -Encoding utf8
@'
# DesktopTools icon sources

The interface uses [Microsoft Fluent System Icons](https://github.com/microsoft/fluentui-system-icons) 1.1.341 under the [MIT license](LICENSE.txt). The unchanged 24-unit SVGs come from the [published SVG package](https://registry.npmjs.org/@fluentui/svg-icons/-/svg-icons-1.1.341.tgz).

`scripts/import-fluent-icons.ps1` combines the SVG paths for WPF in `geometry.json`. The Warning, Redaction and Heart entries use the separate WPF paths defined in the importer. They have no corresponding Fluent SVG in this directory.

[AppIcon.svg](AppIcon.svg) is DesktopTools artwork depicting a capture frame with a central focus point. `scripts/generate-icon.ps1` renders the Windows ICO, the app PNG and the matching website PNG.
'@ | Set-Content -LiteralPath (Join-Path $target 'ATTRIBUTION.md') -Encoding utf8
