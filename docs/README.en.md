# Tab Magnet for Visual Studio

[简体中文](../README.md)

Tab Magnet combines related open files into one tab in Visual Studio's native editor tab strip. For example, opening `Widget.h` and `Widget.cpp` yields a tab with the shared filename `Widget` and two buttons, `.h` and `.cpp`. Click a suffix to go directly to its editor, including from another tab. Click the shared filename to reopen the group's most recently used editor in the current session, or drag the filename to reorder the merged tab.

The default groups cover C/C++, XAML, Avalonia, Razor, ASP.NET, designer files, and Angular components. You can define additional groups for any set of suffixes.

## Install

Download the package for your version of Visual Studio from [GitHub Releases](https://github.com/zhangyulong96/vs-tab-magnet/releases).

- `VSTabMagnet-VS2022.vsix` for Visual Studio 2022 x64
- `VSTabMagnet-VS2026.vsix` for Visual Studio 2026 x64

Close Visual Studio, then open the VSIX and select your instance. Both packages include the language files for offline installation.

## Settings

Open **Tools → Options → Tab Magnet → Grouping**. The merge switch, rule editor, color table, and two spacing fields each have a draft preview. The English and Simplified Chinese language selector immediately updates the settings page labels.

Enter one family per line, in display order. The files must share the name before the matched suffix. Place more specific rules before general ones.

```text
.h .hpp .c .cpp .inl
.xaml .xaml.cs .xaml.vb
.razor .razor.cs .razor.css
.component.ts .component.html .component.scss .component.spec.ts
```

The color table shows the suffix in the left column and a color swatch in the right column. Click the swatch to open the color picker. Use **Reset** to make that suffix follow the Visual Studio theme again.

Both spacing fields use device-independent pixels. Confirm the settings to apply the draft to existing tabs. Groups are scoped to an editor pane. Pinned and preview editor tabs retain their native behavior. For files in different directories, the extension requires an unambiguous match within the same Visual Studio project.

## Add a translation

Copy `src/Languages/en.xml` to a new `.xml` file in the same directory. Change the root's `code` and `name`, and translate each `text` element while preserving its key. Rebuild the VSIX or copy the resource to the installed extension's `Languages` directory and restart Visual Studio. The settings page discovers resource files automatically. Missing keys use the embedded English text.

## Recover Visual Studio 2026

Save any open files, exit Visual Studio 2026, and run [VS2026-Uninstall-Tab-Magnet.cmd](../scripts/VS2026-Uninstall-Tab-Magnet.cmd) from this repository on the machine where Visual Studio is installed. It uses the local Visual Studio installer and targets Tab Magnet by its extension ID. After successful uninstallation, start Visual Studio normally.

[VS2026-SafeMode.cmd](../scripts/VS2026-SafeMode.cmd) starts Visual Studio 2026 with third-party packages disabled for that session. Run `devenv.exe /SafeMode` directly if automatic discovery misses your instance.

## Build

On Windows with Visual Studio 2022 installed, run `./Build.ps1`. It locates the installed C# compiler and SDK assemblies and produces `VSTabMagnet-VS2022.vsix` in `artifacts`. It downloads the pinned VSSDK build tools from NuGet on the first build. Use `-SdkRoot` to provide an extracted copy for offline builds, or `-VisualStudioPath` to select a particular VS 2022 installation.

Use `-VS2026` to build the VSIX for a normal Visual Studio 2026 installation. Pushing a version tag such as `v0.2.20` runs GitHub Actions to build and publish both VSIX files in one release.

Use `-ExperimentalVS2026` to build the separate trial package. Keep [VS2026-Experiment.cmd](../scripts/VS2026-Experiment.cmd) next to the resulting VSIX and a test document named `MagnetSample.h`. Launch the trial with the script. Pass `/uninstall` to remove the trial package from the experimental profile.

The extension uses public VSSDK frame notifications and the native tab presentation implementation of the Visual Studio shell. Test compatibility in each IDE family after updating Visual Studio.

This is an independent Visual Studio extension. The VS Code extension with the same display name is a separate project.

## License

Starting with v0.2.20, new releases use the [MIT + No Claude License (MITNC-1.0)](../LICENSE). Tab Magnet's source is publicly available under these terms. The exclusions in MITNC-1.0 mean that it does not meet the OSI Open Source Definition. Releases previously distributed under the MIT License retain their original license.
