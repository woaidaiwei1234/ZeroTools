<div align="center">

# ZeroTools 2.0.1 · 零的工具箱

**一个便携 EXE，八个常用 Windows 工具。**<br>
清 C 盘、找大文件、卸软件清残留、管开机自启、转格式缩图片、批量改名、查端口与文件占用、实时汉化。

[下载 Windows x64 便携版](https://github.com/woaidaiwei1234/ZeroTools/releases/download/v2.0.1/ZeroTools-2.0.1-win-x64.zip) · [更新说明与校验值](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v2.0.1) · [界面预览](docs/GALLERY.md) · [English](README.en.md) · [设计参考](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/sweep-night.png">
  <img src="docs/media/pulse.png" width="980" alt="ZeroTools 2.0.1 八个常用工具">
</picture>

</div>

## 快速上手

解压到可写目录，双击 `ZeroTools.exe`。要单独使用某一项，打开 `Standalone` 文件夹中的对应程序。想试用实时汉化，按 **Ctrl + 8**，再点「打开示例」。内置词典和英文识别可离线使用，额外的本地模型需自行配置。

从 1.1 升级时建议解压到新目录。图片处理现已整合到「格式转换」。如需窗口分屏、专注时钟或原版文本整理，可继续使用 [1.1.0 便携版](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v1.1.0)。

## 选一个工具

| 快捷键 | 功能 | 适合解决什么痛点 |
| :--- | :--- | :--- |
| `Ctrl + 1` | [C盘清理](docs/media/sweep-night.png) | 分类扫描系统临时文件、浏览器纯缓存、显卡着色器与回收站；彩色占比条预览 + 24 小时新文件保护 |
| `Ctrl + 2` | [空间地图](docs/media/space-night.png) | 逐层揪出占用空间最大的文件夹与大文件，按需 SHA-256 查找重复文件 |
| `Ctrl + 3` | [应用删除](docs/media/apps.png) | 枚举桌面与商店软件、导出清单、启动官方卸载，按安全白名单清理残留目录与失效快捷方式 |
| `Ctrl + 4` | [启动管理](docs/media/startup.png) | 统一查看 Run 键与启动文件夹，采用 Windows 原生 StartupApproved 标记一键启停自启项 |
| `Ctrl + 5` | [格式转换](docs/media/convert.png) | 图片缩放压缩与多格式互转（含 ICO 图标与内存体积试算）、文本编码/JSON/CSV/Base64、本机 FFmpeg 音视频转码 |
| `Ctrl + 6` | [批量改名](docs/media/names.png) | 自然排序或按修改时间重排编号，支持链式/互换两阶段安全中转与会话内撤销 |
| `Ctrl + 7` | [系统速览](docs/media/pulse.png) | 实时 CPU/内存曲线与内存增长对比、磁盘余量、TCP/UDP 监听端口查询、拖入文件查锁定进程 |
| `Ctrl + 8` | [实时汉化](docs/media/lens.png) | 直接在原窗口覆盖简体中文，支持离线 OCR、术语修正和可选的本机 Qwen3.6 35B |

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
```

`--tool=` 接受 `sweep`、`space`、`apps`、`startup`、`convert`、`names`、`pulse`、`lens`。`--solid` 减少透明度，可与 `--dark` 同时使用。

## 数据与安全边界

- **C盘清理**与**应用删除**、**启动管理**默认进入示例模式，不自动读取注册表或扫描磁盘。C 盘浏览器清理仅限缓存目录，不触碰书签、密码与登录态；默认跳过 24 小时内新文件并优先移入回收站。应用删除的残留扫描内置系统与大厂公共目录白名单，目录统一移入回收站。
- **启动管理**通过 Windows 官方 `StartupApproved` 注册表值启停，与系统任务管理器完全同步，不删原配置。
- **格式转换**始终在新建子目录输出副本，绝不覆盖源文件；音视频转码仅调用用户本机已有或手动指定的 `ffmpeg.exe`。
- **批量改名**每批最多 300 个同目录普通文件，执行前锁定整批句柄，链式重排走两阶段安全中转，绝不覆盖外部同名文件。
- **系统速览**仅做只读监控、端口枚举与 Restart Manager 文件占用排查，不自动结束进程。应用无需访问互联网，无遥测。

## 从源码构建

在 Windows x64 本地桌面使用系统自带 `.NET Framework 4.8` 编译器（无需 NuGet 或 Visual Studio）：

```powershell
.\build.cmd quick     # 只生成合辑 ZeroTools.exe
.\build.cmd           # 合辑与八个独立版
.\build.cmd test      # 编译并执行全部单元测试与冒烟验证
.\tools\package.ps1   # 重新构建、测试并生成 dist 便携包及 SHA-256 校验
```

[设计和开源参考](docs/REFERENCES.md) · [贡献与验证](CONTRIBUTING.md) · [MIT License](LICENSE) © 2026 woaidaiwei1234
