# 参与 ZeroTools

反馈问题时，请注明 Windows 版本、显示缩放、合辑或单独版、可复现步骤、预期和实际结果。涉及文件操作时，建议先用临时目录和虚构文件名复现。请避免上传真实窗口标题、私人文档、剪贴板、账号信息或含个人路径的日志。

## 构建和检查

在 Windows 10 / 11 x64 本地交互桌面上使用 .NET Framework 4.8。构建脚本从系统目录读取 `Framework64\v4.0.30319\csc.exe`、WPF 和标准库。使用 C# 5 语法。默认输出在 `bin`，编译临时目录和测试文件在 `test-output`。测试需要可写的本地目录，硬链接测试请使用 NTFS。

| PowerShell 命令 | 用途 |
| --- | --- |
| `.\build.cmd quick` | 仅构建合辑 |
| `.\build.cmd local-preview` | 生成 `bin\ZeroTools-Preview.exe`，带本机预览标识并默认打开效率中心 |
| `.\build.cmd` | 构建合辑与 8 个独立程序 |
| `.\build.cmd preview` | 合辑、功能检查、合成数据预览图和隐藏窗口的排布测试 |
| `.\build.cmd test` | 以上检查加所有发布程序的独立启动和操作测试 |
| `.\tools\package.ps1` | 再次构建并测试，在 `dist` 输出文件树、ZIP 和 SHA-256 校验文本 |

发布时同步修改 `Common/Program.cs` 的 `ReleaseVersion`、`app.manifest` 和文档。打包脚本从清单读取版本，检查每个 EXE 的程序集、文件和产品版本，并拒绝覆盖同名输出。保留或移走上次结果后再运行。无需将 `bin`、`dist`、`test-output` 加入 Git。脚本不会发布网络内容。

## 源码地图

- `src/zero-desk/Common` 负责窗口、顶栏防休眠、命令搜索、主题、绘图和本地文件/回收站安全检查。主题配色在 `Glass.cs`，视图结构在 `Shell.xaml` 和 `Theme.xaml`。
- `src/zero-desk/Sweep`、`Space`、`Apps`、`Startup`、`Convert`、`Names`、`Pulse`、`Lens` 各含一个高频工具的界面与领域逻辑。
- `src/zero-desk/Efficiency` 只编入合辑。分组列表和命令搜索共用 `Catalog.cs`。`ToolExamples.cs` 提供内置示意图，实际工具在打开时才加载。参见[效率中心指南](docs/EFFICIENCY.md)和[交互参考](docs/REFERENCES.md)。
- `src/zero-desk/Tests` 覆盖外壳与防休眠、C盘清理与24小时保护、空间地图与查重、应用卸载与残留、开机启动项、格式转换与图片缩放、两阶段批量改名、CPU/端口/Restart Manager 文件占用、实时汉化、效率中心与全部独立版冒烟测试。

- `Lens/Core` 包含离线识别、控件读取、术语、浮层与模型管理。`vendor/ZeroLens` 包含随程序内嵌的英文 OCR 归档和许可证。构建不下载组件。不要提交 `ZeroLens.local.ini`、`LensData`、真实窗口截图或个人词条。

## 提交前

1. 新功能加一条可复现的检查。修改公共组件时，同时检查合辑和独立版的条件编译。
2. 搜索结果只打开页面或切换非破坏性选项。读取完整文件、改名、导出或移动真实窗口时，保留用户可理解的入口和确认范围。
3. 用 `.\build.cmd test` 跑完检查。系统监控会在本地读取短时采样，日志只输出数量和耗时。分屏的原生测试限制在本进程明确创建的两个隐藏窗口。
4. 检查明暗两套主题及小窗口。文档配图只选择 `test-output` 中由虚构数据生成并人工核对过的 PNG。避免粘贴日常使用时的监控或文件列表。

提交的源码与图文应允许按项目的 [MIT 许可](LICENSE) 分发。请注明借鉴的设计，保留必要的署名。
