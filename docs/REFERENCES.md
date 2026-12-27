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
| [CommunityToolkit 的设置控件讨论](https://github.com/CommunityToolkit/Labs-Windows/discussions/129) | 把图标、工具名、简短说明和进入箭头放在一行。相邻条目共享一块背景，按用途分组。 |
| [Windows 11 界面分层](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering)和[导航视图](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/navigationview) | 使用中性底色、轻描边的分组列表与细竖线选中标记。用本地 WPF 控件实现，保留原主题开关、龙娘头像和键盘入口。 |

示意图由 WPF 原生元素、项目自带头像和自建示例生成，浏览时无需读取用户内容。没有安装这些项目的技能、框架或运行时依赖。

## 收藏工具的网页入口

- [百度地图 URI 概览](https://lbsyun.baidu.com/docs/webapi/mapadjustment/uri)与[Web 调起指南](https://lbsyun.baidu.com/docs/webapi/mapadjustment/uri/web)列出地点查询、标注和路线参数。百度接收纬度在前的坐标。输入高德坐标时，程序对调顺序并指定 `coord_type=gcj02`。
- 高德的[地点搜索](https://lbs.amap.com/api/uri-api/guide/search/search)、[单点标注](https://lbs.amap.com/api/uri-api/guide/mobile-web/point)和[路径规划](https://lbs.amap.com/api/uri-api/guide/travel/route)采用经度在前的坐标。用户可以手动打开[坐标拾取器](https://www.amap.com/ssr/coordinate-picker)。
- 桌面浏览器实测中，百度会把查询内容再次嵌入落地页参数，部分符号需多转义一次。高德 URI 中转可能拆开包含 `&` 或 `#` 的搜索词，程序对带保留字符的关键词直接使用高德网页搜索入口。复查时可用 `测试站 A+B & #2?/100% 西门` 核对传参，再用北京站、北京南站核对路线。网站仍可能自行改写搜索词。

[官网目录](../src/zero-desk/Efficiency/OfficialSites.tsv)逐条保存公开入口。产品名称和网址可对照 [Google 产品目录](https://about.google/products/)、[Microsoft 365 应用目录](https://www.microsoft.com/en-us/microsoft-365/products-apps-services)、[Meta 产品](https://about.meta.com/technologies/)、[腾讯产品与服务](https://www.tencent.com/zh-cn/what-we-create/everything-we-create/)和[百度产品大全](https://www.baidu.com/more/)。个人数据边界见[收藏工具指南](FAVORITES.md)。

## 便于查阅的 Windows 接口

- `GetSystemTimes` / `GetProcessTimes`：整机与进程 CPU 占用差值。
- `GetExtendedTcpTable` / `GetExtendedUdpTable`（`iphlpapi.dll`）：无子进程枚举本机 TCP/UDP 监听端口及所属 PID。
- `RmStartSession` / `RmRegisterResources` / `RmGetList`（`rstrtmgr.dll`）：只读查询锁定目标文件的进程。
- `SetThreadExecutionState`：顶栏一键防休眠开关，窗口退出自动释放。
- `SetFileInformationByHandle`：句柄级不覆盖原子改名与两阶段链式重排。
- `SHFileOperationW` / `SHQueryRecycleBinW` / `SHEmptyRecycleBinW`：安全移入回收站与回收站统计清理。
- `Explorer\StartupApproved`：与 Windows 任务管理器同步的开机启动项启停标记。

## 桌面工具

- 剪贴板的订阅、变更序号和隐私排除标记参照 Microsoft 的 [AddClipboardFormatListener](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-addclipboardformatlistener)、[GetClipboardSequenceNumber](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getclipboardsequencenumber) 和 [Clipboard Formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats)。程序仅在用户开启记录后订阅。
- 窗口透明度参照 [SetLayeredWindowAttributes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setlayeredwindowattributes)。窗口管理保留本次修改前的位置和样式，尽力还原。
- 局域网互传使用临时 IPv4 会话。地址筛选参考 [RFC 1918](https://www.rfc-editor.org/rfc/rfc1918)。网页以 [URI 片段](https://developer.mozilla.org/en-US/docs/Web/URI/Reference/Fragment)接收临时口令，读取后清掉地址栏片段。停止时除调用 [TcpListener.Stop](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener.stop) 外，也断开已接收的连接。HTTP 明文传输只适用于可信网络。
- 浏览器书签操作见 [Chrome 书签导入导出](https://support.google.com/chrome/answer/96816) 和 [Firefox 导出 HTML 书签](https://support.mozilla.org/en-US/kb/export-firefox-bookmarks-to-backup-or-transfer)。用户选择已导出的 HTML 文件后，工具箱在本机解析并显示待导入项。

## 随包资源

各工具的导航图标使用向量路径。程序图标和侧栏头像由[项目中的小龙插图](../src/zero-desk/Common/Zero.png)生成。界面预览使用测试程序创建的虚构示例。

实时汉化与效率中心的英文提字共用 Tesseract、Leptonica 和英文识别数据。[组件清单和许可](../vendor/ZeroLens/THIRD-PARTY.txt)列出了来源、版本与校验值。Qwen3.6 35B 和 llama.cpp 由用户在本机另行配置。

合辑的 PDF、二维码、书签 HTML 分别使用 [PDFsharp-GDI 6.2.4](https://www.nuget.org/packages/PDFsharp-GDI/6.2.4)、[ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11) 和 [HtmlAgilityPack 1.12.4](https://www.nuget.org/packages/HtmlAgilityPack/1.12.4)。[来源和校验值](../vendor/DeskKit/SOURCES.csv)及[署名与许可](../vendor/DeskKit/Licenses/THIRD-PARTY.txt)包括随附的 .NET 库。

上述参考项目及品牌各自独立，未对 ZeroTools 提供背书。
