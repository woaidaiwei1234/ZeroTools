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

`tools/Export-SiteList.ps1` 从合辑的 `OfficialSites.tsv` 和静态模板生成 `OfficialSites.html` 与 `OfficialSites.csv`，不访问用户目录或查询网站。打包时还会将 `docs/DESKTOP.md` 作为 `DesktopGuide.md` 放入 ZIP。所有新增文件均参与校验。

## 源码地图

- `src/zero-desk/Common` 负责窗口、顶栏防休眠、命令搜索、主题、绘图和本地文件/回收站安全检查。主题配色在 `Glass.cs`，视图结构在 `Shell.xaml` 和 `Theme.xaml`。
- `src/zero-desk/Sweep`、`Space`、`Apps`、`Startup`、`Convert`、`Names`、`Pulse`、`Lens` 各含一个高频工具的界面与领域逻辑。
- `src/zero-desk/Efficiency` 只编入合辑。分组列表和命令搜索共用 `Catalog.cs`。`ToolExamples.cs` 提供内置示意图，实际工具在打开时才加载。参见[效率中心指南](docs/EFFICIENCY.md)和[交互参考](docs/REFERENCES.md)。
- [官网和地点收藏](docs/FAVORITES.md)的测试通过 `FavoriteContext` 指定临时目录，用回调记录待打开的网址。自动测试不得访问真实收藏、启动浏览器或请求定位。手动核对地图落地页只用虚构示例与公开地标。
- 内置目录来自 [OfficialSites.tsv](src/zero-desk/Efficiency/OfficialSites.tsv)，按显示顺序存放地区、分类、名称、HTTPS 网址和搜索别名。保留 UTF-8、制表符和首行列名。新增时核对官方来源、用途和跳转目的地，避免重复入口、跟踪参数和个人资料。目录作为资源编入合辑。
- [桌面功能](docs/DESKTOP.md)在合辑中按需载入。启动时只恢复已保存的便签提醒。测试需在窗口 `Loaded` 前注入独立的 `EfficiencyPage.DataRoot`，对收藏单独注入 `FavoriteContext`。用模拟剪贴板、启动回调和专门的测试窗，禁止以真实浏览器记录、剪贴板、下载目录、游戏或用户窗口做样本。局域网测试仅用回环地址和自己生成的文件。
- `vendor/DeskKit/references.rsp` 是合辑的编译引用与内嵌资源清单。[组件来源](vendor/DeskKit/SOURCES.csv)记录 NuGet 归档路径和校验值。升级组件时核对清单、[许可证](vendor/DeskKit/Licenses/THIRD-PARTY.txt)与打包白名单。独立版不加载这些库。不要提交个人资料、书签导出、存档备份或传输中的临时文件。
- `src/zero-desk/Tests` 覆盖外壳与防休眠、C盘清理与24小时保护、空间地图与查重、应用卸载与残留、开机启动项、格式转换与图片缩放、两阶段批量改名、CPU/端口/Restart Manager 文件占用、实时汉化、效率中心与全部独立版冒烟测试。

- `Lens/Core` 包含离线识别、控件读取、术语、浮层与模型管理。`vendor/ZeroLens` 包含随程序内嵌的英文 OCR 归档和许可证。构建不下载组件。不要提交 `ZeroLens.local.ini`、`LensData`、真实窗口截图或个人词条。

## 提交前

1. 新功能加一条可复现的检查。修改公共组件时，同时检查合辑和独立版的条件编译。
2. 搜索结果只打开页面或切换非破坏性选项。读取完整文件、改名、导出或移动真实窗口时，保留用户可理解的入口和确认范围。
3. 用 `.\build.cmd test` 跑完检查。系统监控会在本地读取短时采样，日志只输出数量和耗时。分屏的原生测试限制在本进程明确创建的两个隐藏窗口。
4. 检查明暗两套主题及 870 × 548 小窗口，验证 Ctrl + K、同组切换、关闭后停止计时器和监听。文档配图只选择 `test-output` 中由虚构数据生成并人工核对过的 PNG。避免粘贴日常使用时的监控、互传口令或文件列表。

提交的源码与图文应允许按项目的 [MIT 许可](LICENSE) 分发。请注明借鉴的设计，保留必要的署名。
