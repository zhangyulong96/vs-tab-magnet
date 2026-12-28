# VS 2026 development checkpoint

Updated 2026-12-25. This checkpoint covers extension version 0.2.17 on the former `vs2026-isolated-trial` branch.

## Current issue

The cloud desktop reported that forming a second composite tab can leave the editor blank and cause composite tabs to disappear. Closing members until only a single ordinary file remains restores editor rendering. This issue remains unresolved on Visual Studio 2026.

Reproduce both opening orders with two pairs of files sharing their respective stems.

1. Open `MagnetSample.h`, then `MagnetSample.cpp` to form the first composite. Open the long filename `.h`, inspect its editor, then open its matching `.cpp`. Switch between both composites and their suffixes.
2. Open both `.h` files first. Open the first matching `.cpp`, inspect the first composite and the remaining ordinary tab, then open the second `.cpp`. Inspect both composites and switch between them.

## Latest implementation

- The actually selected native document tab takes precedence over activation history when choosing a composite's visible member. The hiding path restores selected tabs instead of applying zero width or opacity to them.
- Long shared filenames use a middle ellipsis. The composite width limit adds measured suffix widths and configured spacing to the native tab width limit.
- Tab grouping no longer automatically reorders the native document collection when files open.
- Composite filename, suffix, pin, and close tooltips use Windows native tooltips positioned through system cursor coordinates. WPF tooltip suppression is restored when the composite is removed.
- Pinning toggles all members and keeps pinned files eligible for grouping.

## Verification so far

Both opening orders passed the VS 2022 isolated regression harness, including suffix navigation and checks that selected native tabs were not hidden. Those checks do not establish VS 2026 editor rendering correctness.

VS 2026 Professional 18.11.12402.416 was installed locally. Version 0.2.17 was installed into the `TabMagnet2026Exp` profile and both full reproduction sequences were verified with all four sample files: both composite tabs stay visible, the source editor and breadcrumb render, and switching among the four documents keeps the layout intact.

Root cause of the blank editor on VS 2026: the native tab overflow collapsed a hidden zero-width member tab to `Visibility=Collapsed`, which left the document group's editor empty. Hidden tab slots now use a 1px transparent width instead of 0px so overflow does not collapse them.

## Build and continue

With VS 2022 installed, run `./Build.ps1 -ExperimentalVS2026`. Copy [VS2026-Experiment.cmd](../scripts/VS2026-Experiment.cmd) and the files from [samples](../samples) into the generated `artifacts` directory. Close VS 2026 and run the copied launcher. It installs or updates the trial in `TabMagnet2026Exp`, refreshes extension registration, and launches with activity logging.

The experimental build enables grouping only in its intended experimental profile. Installing its VSIX into the regular VS 2026 profile leaves grouping disabled. Pass `/uninstall` to the launcher to uninstall the experimental package.

The build currently uses VS 2022 compiler and SDK references. It downloads the pinned VSSDK build tools on the first build. Supply `-SdkRoot` with extracted build tools for offline builds.
