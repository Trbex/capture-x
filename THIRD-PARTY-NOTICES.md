# Third-party components

REAL Capture X is licensed under the [GNU General Public License version 3 only](LICENSE) (GPL-3.0-only). Copyright © 2026 REALTRBEX.

The portable Windows build is self-contained, so it ships the components below next to the application. The license column shows the terms each package declares in its NuGet metadata or license file, as read on 4 December 2026 from the packages restored for version 0.2.1. The .NET runtime row is taken from the dotnet/runtime repository and was not re-read from the shipped files.

## Free and open-source components

These licenses are compatible with GPLv3: MIT and BSD-style terms are permissive, and the Apache License 2.0 is compatible with GPLv3 in this direction.

| Component | Files in the portable build | License | Source |
| --- | --- | --- | --- |
| .NET 10 runtime | `coreclr.dll`, `hostfxr.dll`, `System.*.dll` and other runtime files | MIT, with the runtime's own third-party notices | [dotnet/runtime](https://github.com/dotnet/runtime) |
| NAudio Core and WASAPI 2.2.1 | `NAudio.Core.dll`, `NAudio.Wasapi.dll` | MIT. See `Assets/Licenses/NAudio.txt`. | [naudio/NAudio](https://github.com/naudio/NAudio/tree/v2.2.1) |
| Tesseract .NET wrapper 5.2.0 | `Tesseract.dll` | Apache-2.0 | [charlesw/tesseract](https://github.com/charlesw/tesseract) |
| Tesseract OCR engine | `x64/tesseract50.dll` | Apache-2.0 | [tesseract-ocr/tesseract](https://github.com/tesseract-ocr/tesseract) |
| Leptonica 1.82.0 | `x64/leptonica-1.82.0.dll` | BSD-style. See `Assets/Licenses/Leptonica.txt`. | [DanBloomberg/leptonica](https://github.com/DanBloomberg/leptonica/tree/1.82.0) |
| Tesseract English and Czech language data | `Assets/tessdata/*.traineddata` | Apache-2.0. See `Assets/tessdata/LICENSE`. | [tessdata_fast 4.1.0](https://github.com/tesseract-ocr/tessdata_fast/tree/4.1.0) |
| System.Numerics.Tensors 9.0.0 | `System.Numerics.Tensors.dll` (pulled in by Windows ML, unused) | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) |
| WebView2 SDK 1.0.3719.77 | `Microsoft.Web.WebView2.Core*.dll`, `WebView2Loader.dll` (pulled in by the Windows App SDK, unused) | BSD-style license from Microsoft, in the package's `LICENSE.txt` | [WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) |

## Components under Microsoft license terms

These binaries are redistributable under Microsoft's terms but are not free software. They are not part of Windows itself, so the GPL's System Library exception does not cover them. REAL Capture X grants an additional permission under GPLv3 section 7 to convey the program combined with them; see [LICENSE-EXCEPTION](LICENSE-EXCEPTION), which ships with the portable build.

| Component | Files in the portable build | Terms |
| --- | --- | --- |
| Windows App SDK 2.7.0, including WinUI 3 | `Microsoft.WindowsAppRuntime*.dll`, `Microsoft.ui.xaml.dll`, `Microsoft.UI*.dll`, `Microsoft.WinUI.dll`, `DWriteCore.dll`, `CoreMessagingXP.dll`, `MRM.dll` and related files | Microsoft Software License Terms for the Windows App SDK (package `license.txt`). Files the NuGet package places in the app output are redistributable. |
| Windows ML runtime 2.5.96 | `Microsoft.Windows.AI.*.dll`, `Microsoft.ML.OnnxRuntime.dll`, `onnxruntime.dll`, `DirectML.dll` (pulled in by the Windows App SDK, unused) | Microsoft Software License Terms for the Windows ML Runtime (package `license.txt`), with open-source notices for its components in `ThirdPartyNotices.txt` |
| Win2D 1.4.0 | `Microsoft.Graphics.Canvas.dll`, `Microsoft.Graphics.Canvas.Interop.dll` | The NuGet package links to Microsoft's Win2D license terms. The Win2D source on GitHub is MIT-licensed; whether that license covers these binaries was **not verified**. |
| Windows SDK projection for .NET 10.0.26100.57 | `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` | The NuGet package links to the Windows SDK license terms, which were **not read** for this notice. `WinRT.Runtime.dll` is built from CsWinRT, which is MIT-licensed on GitHub; that the binary carries the MIT license was **not verified**. |

## Adapted source code

Small routines adapted into REAL Capture X's own source files. They are compiled into `RealCaptureX.dll`, not shipped as separate files.

| Component | Where | License | Source |
| --- | --- | --- | --- |
| FilmCraft trim and move clamps (`trim_caption`, `move_captions` in `crates/edit/src/captions.rs`) | `TimelineEdit` in `StudioProject.cs` | MIT (FilmCraft is offered under MIT or Apache-2.0; MIT was chosen). Copyright (c) 2026 ArtCraft Team and the FilmCraft contributors. See `Assets/Licenses/FilmCraft.txt`. | [storytold/filmcraft](https://github.com/storytold/filmcraft) at commit `d69e50cb1d2922ed787e5daa0e26cc4c21cd503a` |

The zoom keyframe evaluation in `ZoomMath` follows the approach of EffectCraft's `crates/keyframe/src/lib.rs` (`evaluate`) at commit `cacf3ebba787579f1173bd928acb52bd8fdf40b8`. It was studied but no code was copied, so no notice is required for it.

## Project marks

The GPL covers copyright only. The name REAL Capture X and its logo are covered by the [trademark and branding policy](TRADEMARKS.md).
