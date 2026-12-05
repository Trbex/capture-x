# Roadmap to REAL Capture X 1.0

Audit date: 4 December 2026, against `claude/apple-fluid-motion` at `e65a6f5` (version 0.2.1 plus the unreleased motion work in [PR #4](https://github.com/Trbex/capture-x/pull/4)). Observations from earlier sessions are in [PROGRESS.md](PROGRESS.md).

## How to read the status

Every row says what kind of evidence stands behind it. Source code alone never counts as "working".

| Label | Meaning |
| --- | --- |
| **Automated** | Checked by the build or the `--self-check` routine. |
| **Verified 4 Dec** | Observed in this audit. |
| **Verified 0.2.x** | Observed in the running app in an earlier session (see PROGRESS.md). Most of these predate the three motion commits in PR #4 and need a recheck. |
| **Unverified** | Code exists, but nobody has watched it work. |
| **Missing** | No implementation. |

## Release blockers

1. **License.** Resolved 4 Dec: GPL-3.0-only, copyright REALTRBEX, with a [trademark policy](TRADEMARKS.md). Still open: the portable build ships Microsoft runtime binaries under non-free terms (Windows App SDK, Windows ML, Win2D binaries). The section 7 additional permission for them was adopted on 4 Dec ([LICENSE-EXCEPTION](LICENSE-EXCEPTION), [rationale](docs/legal/GPL-ADDITIONAL-PERMISSION.md)). Still open: whether shipping them next to GPL code meets the Windows App SDK distribution terms (sections 3(b) and 3(c)). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
2. **No macOS application.** [REAL-Capture-X-macOS](https://github.com/Trbex/REAL-Capture-X-macOS) is private and contains Phase 0 research only: an environment report from the MacBook Air 2017 target (macOS 13.7.8, Intel HD 6000, hardware H.264 but no HEVC), a compatibility study and a feature-parity matrix. There is no Swift source. Command Line Tools 14.3.1 cannot run `swift build`, so Phase 1 needs Xcode 15.2 on that Mac. A Windows machine cannot build, sign or test the macOS app. Its own roadmap lives in that repository's `docs/ROADMAP.md`.
3. **Release builds kept no crash record.** Diagnostics were compiled out of Release, so a user's crash left only an Application Event Log entry. Fixed in M1.
4. **The self-check never ran in CI.** Fixed in M1. The new CI steps passed when run locally; they have not run on GitHub yet.
5. **"Delete" in History deleted permanently.** The dialog promised the Recycle Bin, but `StorageFile.DeleteAsync` removed the file for good in this unpackaged app (confirmed 4 Dec: the file was absent from the Recycle Bin and from `$Recycle.Bin`). Fixed in M2: History and Quick Access now move files to the Recycle Bin through the shell, confirmed with the file and its original location listed in the Recycle Bin.

## Measured baseline (4 Dec, Debug build, isolated QA profile, Windows 11 26300)

| Metric | Result |
| --- | --- |
| Debug build | 0 errors, 0 warnings, 19 s |
| `--self-check` | Exit code 0 |
| Launch to first visible window | 938 ms |
| Idle CPU, 10 s after start | 0.00 % of one core |
| Working set / private bytes | 162 MB / 121 MB, 60 threads |
| Vulnerable NuGet packages, including transitive | None reported |
| Outdated packages | NAudio.Wasapi 2.2.1 → 3.3.0 available (major version, not adopted) |
| DPI awareness | `PerMonitorV2` in `app.manifest` |
| Crash events in the Application log | Ten `0xc000027b` events between 25 and 26 Nov from 0.1.0 and 0.2.0 dev builds, all matching bugs fixed before 0.2.1. No crash events from normal use since 26 Nov. The two `0xc000027b` events on 4 Dec are the deliberate crash-log tests. |

Release build, same machine, real profile, read only: main window after 1.2 s (measured until `MainWindowHandle` is set, so not directly comparable with the Debug figure), 0.00 % idle CPU, 156 MB working set, 119 MB private bytes. All 26 files required by CI were present.

## Windows feature status

### Screen capture

| Feature | Status | Notes |
| --- | --- | --- |
| Region, window, display, repeat region | Verified 0.2.x | Window capture uses Windows.Graphics.Capture per HWND. |
| Scrolling capture, vertical and horizontal | Verified 0.2.x (vertical), Unverified (horizontal) | Stitching logic is Automated. No automatic scrolling. |
| Delayed capture | Verified 4 Dec | "Capture region after delay" in the command menu. The desktop freezes after 3, 5 or 10 s (Settings → Capture), then region selection starts. Measured with the 5 s default: toast after 1.4 s, selection overlay at 5.5 s, 600 × 360 capture from a 600 × 360 drag. After choosing 3 s in Settings and saving, `settings.json` held `Delay: 3` and the overlay appeared at 3.2 to 3.3 s. A 0.2.1 `settings.json` without the field loads with 5 s. Esc cancels the countdown: the app claims Esc only while counting down, and the toast mentions Esc only when the claim succeeded. Verified: canceled toast, no overlay, no file, Esc free again afterwards. Checked in the dark theme only. |
| Multiple monitors | Verified 0.2.x on a second monitor | A selection cannot span monitors. Mixed DPI is untested. |
| High DPI | Unverified | Manifest is PerMonitorV2. 125 % and 150 % untested. |
| Configurable shortcuts | Verified 0.2.x | Five global shortcuts. Parsing is Automated. |
| Optional cursor | Unverified | Setting exists and is passed to the capture API. |
| OCR (English, Czech) | Verified 0.2.x | Tesseract, local. |

### Quick Access

| Feature | Status | Notes |
| --- | --- | --- |
| Animated preview, copy, save, pin, open editor, drag out | Verified 0.2.x | Spring motion rewritten in PR #4. |
| Delete | Verified 4 Dec | More actions → Move to Recycle Bin. With more captures the next one is shown; deleting the last one closed the card. Checked in the dark theme only. |
| Several captures at once | Partial | One card with back and forward browsing, not a stack. → M3 |
| Position and timeout | Verified 0.2.x | Four corners, 0 to 600 s. |

### Editor

| Feature | Status |
| --- | --- |
| Arrow, rectangle, ellipse, pen, highlighter, text, counter, blur, pixelate, redact, crop, undo, redo, zoom | Verified 0.2.x |
| Straight line without a head | Missing (arrowheads are open, filled or dot) → M3 |
| Image resize on export | Missing → M3 |
| Background colour, padding, corner radius, aspect ratio, screenshot shadow | Verified 0.2.x (shadow Unverified) |
| PNG export and copy | Verified 0.2.x |
| JPEG or WebP export, editable project files | Missing → M4 |

### Recording

| Feature | Status | Notes |
| --- | --- | --- |
| Region and display recording to MP4 (H.264, hardware encoder) | Verified 0.2.x | Fixed 30 fps, downscaled to fit 3840 × 2160. |
| Window recording | Missing → M3 | |
| Microphone, system audio, webcam inset, click zoom | Unverified | Never exercised with physical devices. |
| Timer and stop controls | Verified 0.2.x | No pause. |
| Configurable frame rate and resolution | Missing → M3 | |
| GIF export | Missing → M3 | |
| Studio trim and volume | Verified 0.2.x | |
| Recovery after a crash mid-recording | Missing | An unfinished MP4 has no index. → M4 |

### History, integration, settings

| Feature | Status |
| --- | --- |
| Persistent screenshot and recording lists with thumbnails | Verified 0.2.x |
| Open, copy, save, pin | Verified 0.2.x |
| Delete to Recycle Bin | Fixed and verified 4 Dec (was permanent deletion). History → Delete screenshot → Delete moved the file to the Recycle Bin. |
| Search and filtering | Verified 4 Dec | Search box above the list (Ctrl+F). Every term must match the type, local date, ISO date, month or size. With 13 captures, "600x360" and "region 600" each left 8 rows, "zzz" showed "No captures match your search". Under a filter, Up, Down, Home and End skip hidden rows (checked through UI Automation). Deleting the selected capture under a filter kept the query, showed "7 of 12 screenshots" and selected the next match. Ctrl+F focuses the box. Checked in light and dark themes. Matching is covered by `--self-check`. |
| Retention settings | Missing → M3 |
| Obsidian vault export and Markdown links | Missing → M4 |
| Settings: Appearance, Capture, Quick Access, Shortcuts, About | Verified 0.2.x |
| Settings: Recording, Storage, Updates | Missing → M3, M4 |

## Milestones

Each milestone ends with a Debug build, `--self-check`, a live check of the changed workflow under the QA profile, and a Release publish that passes the CI file check.

### M1 · Reliability foundation (done 4 Dec)

- Write a crash log in Release builds: unhandled UI, background and unobserved task exceptions go to `%LOCALAPPDATA%\REAL Capture X\crash.log`. Errors are recorded, never swallowed.
  Exceptions escaping async continuations never reach `Application.UnhandledException` (CsWinRT reports them straight to Windows), so the UI thread runs a logging `SynchronizationContext`. Verified in a Release build: a forced async exception was written to `crash.log` and the process still terminated with `0xC000027B`. Callbacks queued directly with `DispatcherQueue.TryEnqueue` are not covered. Quit from the full menu exited with code 0, wrote no `crash.log` and logged no crash event.
- Make `--self-check` report failure through its exit code, and run it in CI. It now runs from `Program.Main` before XAML starts. A deliberately broken assertion returned exit code 1 with the message on stderr.
- Add a vulnerable-package check to CI.
- Write this roadmap.

### M2 · Small capture gaps

- Done 4 Dec: delete from Quick Access, Recycle Bin fix for History, delayed region capture.
- Done 4 Dec: History search, Esc to cancel a delayed capture.
- Next: delayed window and display capture.

### M3 · Recording and editor parity

- Window recording, frame rate (15, 30, 60) and resolution caps, a Recording settings page.
- GIF export from Studio.
- A stack of Quick Access cards instead of one card with browsing.
- A straight-line tool and image resize on export.
- Retention settings in a Storage page.

### M4 · Integration and distribution

- Obsidian export: configurable vault and attachment folder, Markdown link to the clipboard, collision-safe names.
- Recovery of interrupted recordings, or at least detection and a clear message.
- A Windows installer next to the portable ZIP. MSIX requires a signing certificate, which is a paid decision for the owner.
- An update check against GitHub Releases, off by default.
- JPEG export.

### M5 · Release 1.0

- Recheck every **Verified 0.2.x** row on the current build, including at 125 % and 150 % scaling and on two monitors.
- Test microphone, system audio and webcam on physical devices.
- Measure Release startup and memory.
- Choose and add the license. Update README, CHANGELOG, SECURITY and CONTRIBUTING.
- Capture new screenshots and GIFs from the running build.
- Tag `v1.0.0` only after the owner approves the public release.

### macOS track (separate repository)

Phase 1 starts on the Mac with Xcode 15.2. The target is macOS 13 on Intel. ScreenCaptureKit screenshots need macOS 14 (`SCScreenshotManager`), so macOS 13 takes still frames from an `SCStream`. Vision OCR has no Czech on macOS 13. HEVC is unavailable on the target, so recordings use H.264. A DMG and an Intel plus Apple Silicon universal build come after the app runs on the target.

## Testing strategy

| Layer | Today | Planned |
| --- | --- | --- |
| Pure logic: cropping, stitching, transposition, shortcut parsing, spring physics | `--self-check`, now in CI | Add settings parsing, file-name parsing and retention rules as they are written. |
| Packaging | CI checks 26 required files and the ZIP listing, and writes a SHA-256 file | Launch the published app in CI and wait for the first window. |
| Capture, recording, editor workflows | Manual, in the running app under the QA profile | Scripted with the QA harness in the Obsidian notes, which refuses input when the target window is not in the foreground. |
| Multiple monitors, DPI, HDR, audio devices | Manual on physical hardware | Recorded per release in PROGRESS.md. |
| Permission and storage failures | Not tested | Read-only capture folder, full disk, denied microphone. |
| Restart and upgrade | Settings survive a restart (Verified 0.2.x) | Load a 0.2.1 `settings.json` in every new version. |
