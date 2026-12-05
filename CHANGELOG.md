# Changelog

## 0.3.0 · 5 December 2026

- **Recording Studio** is redesigned for non-destructive editing.
  - It has a large preview with playback controls, and **Export MP4** stays in place.
  - The timeline has a ruler, a playhead, trim handles and a zoom segment you can move and resize.
  - A Trim/Zoom inspector sets the zoom strength, focus, easing and target. A collapsible curve shows the zoom easing.
  - Older recordings open with a manual zoom target: click the preview to aim.
- With **Smart zoom on clicks** on, recordings remember where you clicked. Studio starts with a zoom that follows those clicks.
- **Fixed:** Recordings and zoomed Studio exports could contain black frames when another app came to the front.
- REAL Capture X is now licensed under the GNU General Public License version 3 only (GPL-3.0-only), copyright REALTRBEX. The portable build includes the license, and **Settings → About** shows it. Added a [trademark and branding policy](TRADEMARKS.md) and per-component license information in the [third-party notices](THIRD-PARTY-NOTICES.md). A GPLv3 section 7 additional permission ([LICENSE-EXCEPTION](LICENSE-EXCEPTION)) allows conveying the program with the bundled Microsoft runtime components.
- **Fixed:** Deleting a screenshot from History removed it permanently instead of moving it to the Recycle Bin.
- Added **Move to Recycle Bin** to the Quick Access menu.
- Added **Capture region after delay** to the command menu. Choose 3, 5 or 10 seconds in **Settings → Capture**, and press Esc to cancel the countdown.
- History has a search box (Ctrl+F) that filters by type, date and size.
- Release builds record fatal errors in `%LOCALAPPDATA%\REAL Capture X\crash.log`.
- CI runs the built-in self-check and fails on NuGet packages with known vulnerabilities.
- Added [ROADMAP.md](ROADMAP.md) with the verified status of every feature.

[Changes since 0.2.1](https://github.com/Trbex/capture-x/compare/v0.2.1...v0.3.0)

## 0.2.1 · 26 November 2026

- Fixed a crash when switching appearance modes while a floating window was open. The custom glass backdrop now handles WinUI configuration changes itself.
- Restored enough height in the recording setup panel to show the full **Start recording** button.
- Updated the Windows application icon and added an English product guide with demos from the running application.

[Changes since 0.2.0](https://github.com/Trbex/capture-x/compare/v0.2.0...v0.2.1)

## 0.2.0 · 26 November 2026

- Introduced the graphite toolbar, floating glass menus and Quick Access card. Appearance settings include System, Light and Dark themes, translucency and reduced motion.
- Expanded Annotate with selection handles, editable marks, inline text, blur and redaction. Added recording controls, Studio trimming and thumbnail history to the redesigned interface.
- Published the first portable Windows x64 release through GitHub Actions, with bundled runtimes, OCR data and a SHA-256 checksum.

[0.2.0 release](https://github.com/Trbex/capture-x/releases/tag/v0.2.0)
