<div align="center">

# ZeroTools 2.2.0 · 零的工具箱

**九个常用工具入口，一个 Windows 便携程序。**<br>
按 Ctrl + 9 打开效率中心，使用 26 项工具。按 Ctrl + K 搜「官网」「地图」「长截图」或「游戏存档」。

[下载 Windows x64 便携版](https://github.com/woaidaiwei1234/ZeroTools/releases/download/v2.2.0/ZeroTools-2.2.0-win-x64.zip) · [更新说明与校验值](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v2.2.0) · [界面预览](docs/GALLERY.md) · [English](README.en.md) · [设计参考](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/efficiency-night.png">
  <img src="docs/media/efficiency.png" width="980" alt="零的工具箱 2.2.0 效率中心，七组工具与快速启动示例">
</picture>

</div>

## 快速上手

解压到新的可写目录，双击 `ZeroTools.exe`。按 **Ctrl + 9** 打开效率中心，或按 **Ctrl + K** 搜索「提字」「校验」或「去重」后回车。前八个工具另有独立程序，放在 `Standalone` 文件夹中。原有快捷键不变。

升级时请保留旧目录中的 `LensData` 和 `ZeroLens.local.ini`（如有）。确认新版可用后，再按需迁移自定义词条和本机配置。窗口分屏可以在「窗口管理」里找到，图片处理在「格式转换」里。

## 效率中心

**7 组，26 项工具**。按 `Ctrl + F` 查找，按方向键浏览，回车打开，按 `Esc` 返回总览。详见[效率中心指南](docs/EFFICIENCY.md)和[桌面工具指南](docs/DESKTOP.md)。

| 分类 | 工具 | 可以这样用 |
| --- | --- | --- |
| [桌面](docs/media/launch-work.png) | 快速启动、一键工作模式、窗口管理、游戏助手、龙娘悬浮球 | 把项目文件夹、编辑器和官网存成工作组，下次一键打开。 |
| [日用](docs/media/desktop-notes-compact.png) | 桌面便签、剪贴板历史、二维码 | 把待办钉在桌面，设置倒计时。离线生成二维码或从图片识别。 |
| [屏幕](docs/media/studio-editor.png) | 选区截图、截图增强、贴图置顶、屏幕取色、英文 OCR 提字 | 手动滚动分段截图，自动匹配重叠处，确认接缝后画箭头、打马赛克。 |
| [文件](docs/media/studio-pdf-compact.png) | 双目录对比、文件校验、文本差异对照、PDF 工具 | 对照两份文本，核对 ZIP 的 SHA-256，或从 PDF 中按顺序提取指定页面。 |
| [传送](docs/media/desktop-transfer-idle.png) | 文件中转站、下载整理、局域网互传 | 分批拖入文件再打包。整理下载前先预览，确认后移动，本次运行内可撤销。 |
| [文字](docs/media/efficiency-words.png) | 去重排序、清理空白、提取链接、字数统计 | 点「用作原文」继续处理，按 Ctrl + Z 撤销。 |
| [收藏](docs/FAVORITES.md) | 官网收藏、地图与路线 | 用别名查官网，预览并导入浏览器导出的书签，或用常用地点填写路线。 |

### 官网收藏与地图

[内置目录](src/zero-desk/Efficiency/OfficialSites.tsv)收录 **640 个官网**，国外 350 个、国内 290 个，共 31 类。按 `Ctrl + L` 搜「油管」或「B站」。内置官网和个人收藏分开展示。压缩包内的 `OfficialSites.html` 和 `OfficialSites.csv` 可离线查阅。

按 `Ctrl + K` 搜「地图」进入路线查询。百度支持地名，高德路线需要两端的高德坐标。无需密钥，不自动定位。点击打开后才交给默认浏览器。磁盘「空间地图」仍用 `Ctrl + 2`。[查看地图与书签用法](docs/FAVORITES.md)

| 国外官网 | 收藏地点与路线 |
| --- | --- |
| [![官网收藏](docs/media/favorites-international.png)](docs/media/favorites-international.png) | [![地图与路线](docs/media/favorites-map-compact-night.png)](docs/media/favorites-map-compact-night.png) |


## 快捷键

| 快捷键 | 功能 | 主要用途 |
| :--- | :--- | :--- |
| `Ctrl + 1` | [C盘清理](docs/media/sweep-night.png) | 分类扫描系统临时文件、浏览器纯缓存、显卡着色器与回收站；彩色占比条预览 + 24 小时新文件保护 |
| `Ctrl + 2` | [空间地图](docs/media/space-night.png) | 逐层揪出占用空间最大的文件夹与大文件，按需 SHA-256 查找重复文件 |
| `Ctrl + 3` | [应用删除](docs/media/apps.png) | 枚举桌面与商店软件、导出清单、启动官方卸载，按安全白名单清理残留目录与失效快捷方式 |
| `Ctrl + 4` | [启动管理](docs/media/startup.png) | 统一查看 Run 键与启动文件夹，采用 Windows 原生 StartupApproved 标记一键启停自启项 |
| `Ctrl + 5` | [格式转换](docs/media/convert.png) | 图片缩放压缩与多格式互转（含 ICO 图标与内存体积试算）、文本编码/JSON/CSV/Base64、本机 FFmpeg 音视频转码 |
| `Ctrl + 6` | [批量改名](docs/media/names.png) | 自然排序或按修改时间重排编号，支持链式/互换两阶段安全中转与会话内撤销 |
| `Ctrl + 7` | [系统速览](docs/media/pulse.png) | 实时 CPU/内存曲线与内存增长对比、磁盘余量、TCP/UDP 监听端口查询、拖入文件查锁定进程 |
| `Ctrl + 8` | [实时汉化](docs/media/lens.png) | 直接在原窗口覆盖简体中文，支持离线 OCR、术语修正和可选的本机 Qwen3.6 35B |
| `Ctrl + 9` | [效率中心](docs/EFFICIENCY.md) | 按分类或关键词打开合辑内的工具 |

顶栏右侧附带一键 **防休眠开关（Awake）**、**窗口置顶**、**减少透明度** 与 **深浅外观切换**；按 `Ctrl + K` 可随时中英文关键词搜索所有工具与操作。

适用于 Windows 10 / 11 x64，需要 .NET Framework 4.8。无需安装，不驻留后台服务，关闭主窗口即退出（并自动释放防休眠请求）。

## 实时汉化

按 **Ctrl + 8** 或在 **Ctrl + K** 中搜索「一键汉化」。点击「打开示例」，或切到英文窗口，按 **Ctrl + Alt + Z** 开始。**F8** 可对照原文，**Ctrl + Alt + X** 停止并释放模型。点击右栏对照可以改译或保留原文。程序专用规则按进程名匹配。

![实时汉化页](docs/media/lens.png)

- 合辑内置识别、翻译和浮层。也可单独运行 `Standalone/ZeroLens.exe`。两个入口轮流使用，退出独立版或离开原汉化页后，等待中的页面会接管快捷键。最小化合辑时可以继续，切换工具时停止。
- 默认只翻译选定的前台窗口。开启「跟随所属弹窗」可跟踪同进程且明确属于该窗口的对话框。自动补全和增强识别会读取窗口画面用于识别或取色。仅控件模式不读取画面，仍读取控件文字。自绘窗口、提权软件或滚动时可能漏字或错位，敏感界面请先停止。重要操作请先按 F8 核对。
- 内置 733 条词典及英文识别组件。首次使用 OCR 时在数据目录内校验并解压组件，需要 x64 VC++ 运行库。手动保存的术语和界面选项默认放在程序旁的 `LensData` 目录，程序不保存窗口截图和自动译文。
- 可在对应 EXE 旁按 [配置示例](ZeroLens.example.ini) 设置 `ZeroLens.local.ini`，指向已有的 Qwen3.6-35B-A3B-UD-IQ4_XS 模型、可信的本地 llama.cpp 和可写数据目录。推理在本机临时端口 127.0.0.1 运行。模型和推理引擎不随包提供，未配置时仍能用词典、术语表和 OCR。详见 [快速入门](QuickStart.txt) 和 [识别组件许可](vendor/ZeroLens/THIRD-PARTY.txt)。

## 命令行启动参数

```powershell
.\ZeroTools.exe --tool=sweep --dark
.\ZeroTools.exe --tool=pulse --solid
.\ZeroTools.exe --tool=lens
.\ZeroTools.exe --tool=efficiency
```

`--tool=` 接受 `sweep`、`space`、`apps`、`startup`、`convert`、`names`、`pulse`、`lens`、`efficiency`。`--solid` 减少透明度，可与 `--dark` 同时使用。

## 数据与安全边界

- **本机资料**保存在当前用户的 `%LOCALAPPDATA%\ZeroTools\Favorites` 和 `%LOCALAPPDATA%\ZeroTools\Desktop`。网址、地点、便签、启动项、工作组和游戏档案使用明文文件，请勿记录口令或私密链接。
- **剪贴板历史**默认关闭，开启后只在内存中记录新内容，关闭记录或退出即清空。**悬浮球**和全局启动器快捷键需要手动开启。最小化可继续使用，关闭主窗口后停止，无托盘常驻。
- **局域网互传**按次开启，在可信局域网内使用明文 HTTP，会话有效期 10 分钟。持有临时链接的人可使用当前会话。请勿转发二维码或传输敏感文件。工具箱不修改防火墙。
- **游戏存档**只备份选定目录。等游戏写入结束，再手动生成带时间的 ZIP。已有备份会保留。

- **C盘清理**与**应用删除**、**启动管理**默认进入示例模式，不自动读取注册表或扫描磁盘。C 盘浏览器清理仅限缓存目录，不触碰书签、密码与登录态；默认跳过 24 小时内新文件并优先移入回收站。应用删除的残留扫描内置系统与大厂公共目录白名单，目录统一移入回收站。
- **启动管理**通过 Windows 官方 `StartupApproved` 注册表值启停，与系统任务管理器完全同步，不删原配置。
- **格式转换**始终在新建子目录输出副本，绝不覆盖源文件；音视频转码仅调用用户本机已有或手动指定的 `ffmpeg.exe`。
- **批量改名**每批最多 300 个同目录普通文件，执行前锁定整批句柄，链式重排走两阶段安全中转，绝不覆盖外部同名文件。
- **系统速览**仅做只读监控、端口枚举与 Restart Manager 文件占用排查，不自动结束进程。没有遥测。打开网站和查地图时，浏览器按你的操作联网。

## 从源码构建

在 Windows x64 本地桌面使用系统自带 `.NET Framework 4.8` 编译器（无需 NuGet 或 Visual Studio）：

```powershell
.\build.cmd quick     # 只生成合辑 ZeroTools.exe
.\build.cmd local-preview  # 带本机预览标识，直接进入效率中心
.\build.cmd           # 合辑与八个独立版
.\build.cmd test      # 编译并执行全部单元测试与冒烟验证
.\tools\package.ps1   # 重新构建、测试并生成 dist 便携包及 SHA-256 校验
```

[设计和开源参考](docs/REFERENCES.md) · [贡献与验证](CONTRIBUTING.md) · [MIT License](LICENSE) © 2026 woaidaiwei1234
