<h1><img src="docs/brand/banner.jpg" alt="REAL Capture X — screen capture and recording for Windows 11" width="100%"></h1>

[![Latest release](https://img.shields.io/github/v/release/Trbex/capture-x?label=release&color=414449&labelColor=25272a)](https://github.com/Trbex/capture-x/releases/latest)
[![Windows build status](https://img.shields.io/github/actions/workflow/status/Trbex/capture-x/build.yml?branch=main&label=Windows%20build&labelColor=25272a)](https://github.com/Trbex/capture-x/actions/workflows/build.yml)

Press **Ctrl + Shift + 1** and draw a rectangle. Your screenshot appears in a card at the edge of the screen, ready to copy, pin or annotate. For a walkthrough, record a region and trim the clip in Studio.

[![Download for Windows x64](docs/brand/download.svg)](https://github.com/Trbex/capture-x/releases/latest)

[Installation](#installation) · [Keyboard shortcuts](#keyboard-shortcuts) · [Changelog](CHANGELOG.md)

## Capture

The floating toolbar gives you six starting points. Capture a region, a window, or the display under your pointer. Scroll stitches a series of overlapping views into one image. Text runs English or Czech OCR locally. Record opens the controls for a region or an entire display.

<p align="center"><img src="docs/assets/toolbar-hover.gif" width="620" alt="The selection indicator follows the pointer across the six capture modes"></p>

**Quick Access** keeps the last capture within reach. Hover over the preview to copy or save the PNG. Open the card to annotate, or pin a reference above your work. History keeps screenshots and recordings in separate lists.

<details>
<summary>See region selection and the Quick Access card</summary>

![Dragging a selection around a sample dashboard with a live size readout](docs/assets/region-capture.gif)

<img src="docs/assets/quick-access-hover.png" width="338" alt="Quick Access card with Copy, Save and Pin controls">

</details>

## Annotate

Draw an arrow to a value, number the steps in a screenshot, or cover a name with a solid redaction. Select a mark to move it or adjust its properties. Add padding and a background for a presentation, then copy the finished image or export a PNG.

![A rectangle selected on a dashboard, with its handles on the canvas and its stroke settings on the right](docs/assets/editor-select.png)

[Watch an annotation being drawn](docs/assets/editor-annotate.gif)

## Record and trim

Choose a region or display and start recording. The setup panel offers pointer, audio, webcam and click-zoom controls. While recording, the panel collapses to a timer and a Stop button. Studio opens the finished MP4 so you can set the in and out points, adjust volume and export a shorter clip.

![Studio with a recording in the player, trim controls and an Export MP4 button](docs/assets/studio.png)

[Recording setup](docs/assets/record-setup.png) · [Recording controls in motion](docs/assets/record-capsule.gif) · [Device testing and known limits](PROGRESS.md)

## Installation

1. Open the **[latest release](https://github.com/Trbex/capture-x/releases/latest)** and download the asset ending in `win-x64.zip`.
2. Extract the entire ZIP into a folder you want to keep.
3. Launch `RealCaptureX.exe` from that folder. Keep the adjacent DLLs, `RealCaptureX.pri` and `Assets` together.

The portable build runs on **Windows 11 x64** (declared minimum build 22000) and includes the .NET and Windows App SDK runtimes. Captures, recordings and preferences are stored in `%LOCALAPPDATA%\REAL Capture X`. To check a download, compare its PowerShell `Get-FileHash` SHA-256 result with the release’s `.sha256` file.

Choose **Settings → Appearance** to follow Windows or select a theme. You can also reduce motion and turn off translucency.

<details>
<summary>Compare the light and dark themes</summary>

| Light | Dark |
| --- | --- |
| ![Light appearance settings](docs/assets/settings-light.png) | ![Dark appearance settings](docs/assets/settings-dark.png) |

</details>

## Keyboard shortcuts

| Default shortcut | Action |
| --- | --- |
| `Ctrl + Shift + 1` | Select a region on the display under the pointer |
| `Ctrl + Shift + 2` | Pick a window |
| `Ctrl + Shift + 3` | Capture the display under the pointer |
| `Ctrl + Shift + 4` | Show the capture toolbar |
| `Ctrl + Shift + 5` | Bring back Quick Access |
| `Shift` while dragging | Constrain a region to a square |
| `Esc` | Cancel a selection |

Reassign the five global shortcuts in **Settings → Shortcuts**.

## Build from source

On Windows 11 x64 with the **.NET 10 SDK**, run these commands from the repository root.

```powershell
dotnet run --project RealCaptureX.csproj
```

To build the same self-contained layout used for releases, run the following command and launch `RealCaptureX.exe` from the output directory.

```powershell
dotnet publish RealCaptureX.csproj -c Release -r win-x64 --self-contained -o artifacts/RealCaptureX
```

## Roadmap

[ROADMAP.md](ROADMAP.md) lists what works, how each feature was verified and what is planned for 1.0. The [implementation and verification notes](PROGRESS.md) record earlier test results.

## Project

OpenAI Codex contributed to the original application and the 0.2.0 redesign. Claude developed the glass surfaces and motion system, captured the product demos and fixed the two regressions in 0.2.1. [OpenAI Codex on GitHub](https://github.com/codex)

## License

Copyright © 2026 REALTRBEX.

REAL Capture X is free software: you can redistribute it and modify it under the terms of the [GNU General Public License version 3](LICENSE) as published by the Free Software Foundation (GPL-3.0-only). It is distributed in the hope that it will be useful, but **without any warranty**, without even the implied warranty of merchantability or fitness for a particular purpose.

The name REAL Capture X and its logo are not covered by the GPL. Modified builds must use a different name and icon; see the [trademark and branding policy](TRADEMARKS.md). The portable build also contains Microsoft runtime components under their own terms, listed in the [third-party notices](THIRD-PARTY-NOTICES.md).

### Additional permission under GNU GPL version 3 section 7

If you modify this Program, or any covered work, by linking or combining it with the Microsoft Windows App SDK, Win2D, the Windows ML runtime, the Microsoft Edge WebView2 SDK or the Windows SDK projection for .NET (or modified versions of those libraries), containing parts covered by the terms of their Microsoft license terms, the licensors of this Program grant you additional permission to convey the resulting work. Corresponding Source for a non-source form of such a combination need not include the source code for the parts of those libraries used.

The same text is in [LICENSE-EXCEPTION](LICENSE-EXCEPTION). [Why it exists](docs/legal/GPL-ADDITIONAL-PERMISSION.md).

[Contributing](CONTRIBUTING.md) · [Security reporting](SECURITY.md) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Trademarks](TRADEMARKS.md)
