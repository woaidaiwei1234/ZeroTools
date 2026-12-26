# 设计与实现参考

下面列出促成具体设计取舍的项目。ZeroTools 采用 C#、WPF、Windows API 和 .NET Framework 标准库实现。构建不下载这些项目，便携包不包含它们的源码、可执行文件、图标或截图。

| 参考 | 在 ZeroTools 中的取舍 |
| --- | --- |
| [Apple Materials](https://developer.apple.com/design/human-interface-guidelines/materials)、[awesome-liquid-glass](https://github.com/GetStream/awesome-liquid-glass)、[wpf-liquid-glass](https://github.com/Ack-Hunter-Lee/wpf-liquid-glass) | 沿用先前版本的可选背景效果，降低导航与顶栏的色彩强度，表格与输入框保留实底，支持一键减少透明度 |
| [Roomy](https://github.com/krezio/roomy)（MIT）、[Win Cleaner](https://github.com/danilovl/win-cleaner)（MIT） | 借鉴 C 盘分类安全扫描规则、浏览器纯缓存边界、24 小时新文件保护与可视占比条 |
| [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller)（Apache-2.0） | 借鉴 32/64 位注册表卸载项枚举、MSI `/I` → `/X` 规范化、严格系统/大厂保护白名单的残留与失效快捷方式核查 |
| [Microsoft PowerToys](https://github.com/microsoft/PowerToys)（MIT） | 借鉴高频痛点组合：Image Resizer 尺寸压缩试算、PowerRename 批量重排、File Locksmith（Restart Manager 文件占用查询）及顶栏 Awake 防休眠开关 |
| [Filee](https://github.com/KnifeLemon/Filee)（MIT）、[File Converter](https://github.com/Tichau/FileConverter) | 借鉴离线多格式批处理交互：内置图片/ICO 与文本编码/JSON/CSV/Base64 转换，自动探测本机 FFmpeg |
| [Stats](https://github.com/exelban/stats)、[Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) | 借鉴 CPU/内存/磁盘一屏速览与 `Ctrl + K` 关键词快速命令面板 |

## 效率中心的交互参考

| 参考项目 | 在效率中心采用的做法 |
| --- | --- |
| [ShareX](https://github.com/ShareX/ShareX) | 用拖动框选确定范围。截图后保留预览，用户从复制、另存和贴图等操作中自行选择。 |
| [Microsoft PowerToys](https://github.com/microsoft/PowerToys) | 参考 Color Picker 的放大取色、颜色格式展示和 Text Extractor 的区域提字。入口放在工具箱内，无需注册系统全局热键。 |
| [WinMerge](https://github.com/WinMerge/winmerge) | 目录按相对路径配对，列出每侧的状态和核对依据。文本并排显示行号，标记增删改，可逐处跳转。 |
| [DevToys](https://github.com/DevToys-app/DevToys) | 统一分类、关键词检索和工具切换。文字工具并排显示原文与结果，文件校验可直接比对预期值。 |

文字处理沿用本仓库 `v1.1.0` 的 `src/zero-desk/Clean/TextTools.cs` 中的部分思路。英文提字复用本仓库已有的离线识别组件。以上四项是交互参考，没有引入相应项目的代码、素材或服务。

## 界面改版参考

| 项目 | 在合辑中的应用 |
| --- | --- |
| [Impeccable](https://github.com/pbakaus/impeccable) | 对照实际窗口检查重复结构和操作层级。侧栏图标共用线条和颜色，突出当前工具及主要动作。 |
| [vibecoding-humanizer 的界面诊断](https://github.com/LearnPrompt/vibecoding-humanizer/blob/main/references/mode-ui.md) | 精简重复标题、数量和说明。用分组间距组织工具清单，在真实窗口尺寸核对中文文本和交互。保留读取条件、错误提示和可撤销说明。 |
| [de-ai-ui 的设计自查清单](https://github.com/Florious95/de-ai-ui-skill/blob/main/skills/de-ai-ui/references/slop-checklist.md) | 收起多层边框、阴影和彩色图标底座，校对行高、对齐、焦点与深浅主题。保留零的浅紫配色作为选中态。 |
| [WPF UI](https://github.com/lepoco/wpfui) | 参考 Windows 桌面应用中导航栏、工具栏、页面内容和主题之间的分工。 |
| [CommunityToolkit 的设置控件讨论](https://github.com/CommunityToolkit/Labs-Windows/discussions/129) | 把图标、工具名、简短说明和进入箭头放在一行。相邻条目共享一块背景，分成屏幕、文件、文字三组。 |
| [Windows 11 界面分层](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering)和[导航视图](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/navigationview) | 使用中性底色、轻描边的分组列表与细竖线选中标记。用本地 WPF 控件实现，保留原主题开关、龙娘头像和键盘入口。 |

示意图由 WPF 原生元素、项目自带头像和自建示例生成，浏览时无需读取用户内容。没有安装这些项目的技能、框架或运行时依赖。

## 便于查阅的 Windows 接口

- `GetSystemTimes` / `GetProcessTimes`：整机与进程 CPU 占用差值。
- `GetExtendedTcpTable` / `GetExtendedUdpTable`（`iphlpapi.dll`）：无子进程枚举本机 TCP/UDP 监听端口及所属 PID。
- `RmStartSession` / `RmRegisterResources` / `RmGetList`（`rstrtmgr.dll`）：只读查询锁定目标文件的进程。
- `SetThreadExecutionState`：顶栏一键防休眠开关，窗口退出自动释放。
- `SetFileInformationByHandle`：句柄级不覆盖原子改名与两阶段链式重排。
- `SHFileOperationW` / `SHQueryRecycleBinW` / `SHEmptyRecycleBinW`：安全移入回收站与回收站统计清理。
- `Explorer\StartupApproved`：与 Windows 任务管理器同步的开机启动项启停标记。

## 随包资源

各工具的导航图标使用向量路径。程序图标和侧栏头像由[项目中的小龙插图](../src/zero-desk/Common/Zero.png)生成。界面预览使用测试程序创建的虚构示例。

实时汉化与效率中心的英文提字共用 Tesseract、Leptonica 和英文识别数据。[组件清单和许可](../vendor/ZeroLens/THIRD-PARTY.txt)列出了来源、版本与校验值。Qwen3.6 35B 和 llama.cpp 由用户在本机另行配置。

上述参考项目及品牌各自独立，未对 ZeroTools 提供背书。
