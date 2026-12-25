# Tab Magnet for Visual Studio

Tab Magnet combines related open files into one tab in Visual Studio's native editor tab strip. For example, opening `Widget.h` and `Widget.cpp` yields a tab with the shared filename `Widget` and two buttons, `.h` and `.cpp`. Click an extension to activate its editor.

The default groups cover C/C++, XAML, Avalonia, Razor, ASP.NET, designer files, and Angular components. You can define additional groups for any set of suffixes.

## Install

Choose `VSTabMagnet-VS2022.vsix` for Visual Studio 2022 x64 or `VSTabMagnet-VS2026.vsix` for Visual Studio 2026 x64. Close Visual Studio, run the VSIX, and select the intended instance. The packages include the extension and its language files and can be installed offline.

The Visual Studio 2026 package is a preview pending a runtime test on that version.

## Settings

Open **Tools → Options → Tab Magnet → Grouping**. The page includes a switch to enable merging, editable file grouping rules, custom suffix colors, two independent spacing fields, and a language selector for English and Simplified Chinese.

Enter one family per line, in display order. The files must share the name before the matched suffix. Place more specific rules before general ones.

```text
.h .hpp .c .cpp .inl
.xaml .xaml.cs .xaml.vb
.razor .razor.cs .razor.css
.component.ts .component.html .component.scss .component.spec.ts
```

Enter one suffix color per line. Suffixes without a custom color inherit the Visual Studio theme.

```text
.h #58A6FF
.cpp #D29922
```

Both spacing fields use device-independent pixels. Changes apply to existing tabs when you accept the options. Groups are scoped to an editor pane. Pinned and preview tabs retain their native behavior. For files in different directories, the extension requires an unambiguous match within the same Visual Studio project.

## Add a translation

Copy `Languages/en.xml` to a new `.xml` file in the same directory. Change the root's `code` and `name`, and translate each `text` element while preserving its key. Rebuild the VSIX or copy the resource to the installed extension's `Languages` directory and restart Visual Studio. The settings page discovers resource files automatically. Missing keys use the embedded English text.

## Recover Visual Studio 2026

Close Visual Studio and double-click `VS2026-SafeMode.cmd`. It locates the installed Visual Studio 2026 instance and launches it with third-party packages disabled for that session. In **Extensions → Manage Extensions → Installed**, uninstall **Tab Magnet**. Then restart Visual Studio normally.

If automatic discovery misses your instance, run Visual Studio 2026's `devenv.exe` with `/SafeMode`.

## Build

On Windows with Visual Studio 2022 installed, run `./Build.ps1`. It locates the installed C# compiler and SDK assemblies and produces both VSIX packages in `artifacts`. It downloads the pinned VSSDK build tools from NuGet on the first build. Use `-SdkRoot` to provide an extracted copy for offline builds, or `-VisualStudioPath` to select a particular VS 2022 installation.

The extension uses public VSSDK frame notifications and the native tab presentation implementation of the Visual Studio shell. Test compatibility in each IDE family after updating Visual Studio.

This is an independent Visual Studio extension. The VS Code extension with the same display name is a separate project.

## License

MIT. See [LICENSE](LICENSE).
