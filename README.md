# Tab Magnet for Visual Studio

[English](docs/README.en.md)

Tab Magnet 将 Visual Studio 中已打开的同名文件合并为一个编辑器标签。例如，打开 `Widget.h` 和 `Widget.cpp` 后，标签显示为 `Widget .h .cpp`。点后缀可直接切换到对应文件，点文件名会回到该组上一次使用的文件，拖动文件名可以调整标签顺序。

默认支持 C/C++、XAML、Avalonia、Razor、ASP.NET、设计器文件和 Angular 组件，也可以在设置里自定义后缀组合。

## 下载与安装

从 [GitHub Releases](https://github.com/zhangyulong96/vs-tab-magnet/releases/latest) 下载对应的安装包。

| Visual Studio | 安装包 |
| --- | --- |
| 2022 x64 | `VSTabMagnet-VS2022.vsix` |
| 2026 x64 | `VSTabMagnet-VS2026.vsix` |

先关闭 Visual Studio，再双击 VSIX 选择要安装的实例。两个安装包都包含语言资源，可离线安装。

## 设置

在 Visual Studio 中打开 **工具 → 选项 → Tab Magnet → 分组**。可以设置合并开关、后缀规则、后缀颜色、文件名与后缀的间距，以及相邻后缀之间的间距。这些设置可以先在页面预览，确认后应用到已打开的标签。语言可切换简体中文和英文，切换后设置项文字会立即更新。

每行配置一组后缀，按希望显示的顺序填写。参与分组的文件在去掉匹配后缀后需要同名。更具体的规则放在前面。

```text
.h .hpp .c .cpp .inl
.xaml .xaml.cs .xaml.vb
.razor .razor.cs .razor.css
.component.ts .component.html .component.scss .component.spec.ts
```

颜色表左侧是后缀，右侧是色块。点击色块打开颜色选择器，点 **重置** 可恢复跟随 Visual Studio 主题。间距单位为设备无关像素。分组以编辑器窗格为范围。文件位于不同目录时，需要在同一个 Visual Studio 项目中找到唯一匹配。

## VS 2026 恢复

如果安装后需要回退，保存文件并退出 VS 2026，在安装插件的电脑上运行 [VS2026-Uninstall-Tab-Magnet.cmd](scripts/VS2026-Uninstall-Tab-Magnet.cmd)，卸载后按平时的方式启动 Visual Studio。也可以运行 [VS2026-SafeMode.cmd](scripts/VS2026-SafeMode.cmd)，或在命令行执行 `devenv.exe /SafeMode`，以安全模式临时启动。

## 开发

在已安装 Visual Studio 2022 的 Windows 上，从仓库根目录运行以下命令。

```powershell
./Build.ps1
./Build.ps1 -VS2026
```

安装包生成到 `artifacts/`。首次构建会从 NuGet 下载指定版本的 VSSDK 构建工具。离线构建可用 `-SdkRoot` 指定已解压的 SDK，也可用 `-VisualStudioPath` 指定 VS 2022 的安装路径。推送与包版本一致的 `vX.Y.Z` 标签会触发 GitHub Actions，将两个 VSIX 发布到同一个 Release。

- [src/](src/) 存放 C# 源码和语言资源。
- [packaging/](packaging/) 存放 VSIX 清单、扩展注册和打包项目。
- [scripts/](scripts/) 存放 VS 2026 的安装、试验和恢复脚本。
- [samples/](samples/) 存放标签分组的复现文件。
- [docs/](docs/) 存放英文说明和开发记录。

新增翻译时，将 [en.xml](src/Languages/en.xml) 复制为同目录下的新 XML，修改根元素的 `code` 和 `name`，保留每条资源的 key，只翻译内容。重新构建，或把资源复制到已安装插件的 `Languages` 目录后重启 Visual Studio。设置页会自动发现新的语言，缺失的条目回退到英文。

## 许可证

从 v0.2.20 起，新发布版本使用 [MIT + No Claude License（MITNC-1.0）](LICENSE)。仓库源码公开，许可证包含使用方限制，不符合 OSI 的开源定义。此前以 MIT 许可证发布的版本仍沿用原许可证。
