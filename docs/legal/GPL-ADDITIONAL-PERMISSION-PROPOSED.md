# Proposed GPLv3 section 7 additional permission

**Status: proposal, not adopted and not reviewed by a lawyer.** Only the copyright holder can grant this permission. Until it is adopted, it has no effect.

## Why it is needed

The portable Windows build is self-contained. Next to the GPL-licensed REAL Capture X code it ships Microsoft binaries that are distributed under Microsoft license terms, not under a free software license (see [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)). They are not "System Libraries" in the GPL's sense, because they are not part of Windows itself.

Without an additional permission, a recipient who conveys the binary cannot provide Corresponding Source for those components, so redistributing the portable build would not comply with the GPL. The copyright holder can remove that conflict with a section 7 additional permission. The text below adapts the linking-exception template in the Free Software Foundation's GPL FAQ. The template's optional last sentence requires the library's source to be included; these Microsoft libraries have no public source for their binaries, so the adaptation says the opposite.

## Proposed text

> Additional permission under GNU GPL version 3 section 7
>
> If you modify this Program, or any covered work, by linking or combining it with the Microsoft Windows App SDK, Win2D, the Windows ML runtime, the Microsoft Edge WebView2 SDK or the Windows SDK projection for .NET (or modified versions of those libraries), containing parts covered by the terms of their Microsoft license terms, the licensors of this Program grant you additional permission to convey the resulting work. Corresponding Source for a non-source form of such a combination need not include the source code for the parts of those libraries used.

## Adopting it

1. Add the proposed text, without the quote markers, below a short heading at the end of the README license section and in a new `LICENSE-EXCEPTION` file. Leave `LICENSE` verbatim.
2. Ship `LICENSE-EXCEPTION` with the portable build and add it to the CI file check.
3. Add a sentence to CONTRIBUTING saying that contributions are accepted under the GPL with this permission.

## Open items beyond the GPL

The permission only settles the GPL side. The Windows App SDK license terms set their own conditions for anyone who distributes its redistributable files (sections 3(b) and 3(c) of the package `license.txt`), including terms that protect Microsoft and restrictions on combining the code with copyleft licenses. Whether shipping them next to GPL code meets those conditions needs a separate review.

## Reducing the need for it

The build bundles the entire Windows App SDK, including ONNX Runtime, DirectML, Windows ML, WebView2 and Widgets components that REAL Capture X does not use. Referencing only the Windows App SDK sub-packages the app needs would shrink the download and the list of Microsoft-licensed files. The WinUI, Foundation and Win2D runtime would remain, so the permission would still be required.
