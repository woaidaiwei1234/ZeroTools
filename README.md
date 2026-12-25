<div align="center">

# ZeroTools 2.0 · 零的工具箱

**一个便携 EXE，七件高频 Windows 实用工具。**<br>
清 C 盘、找大文件、卸软件清残留、管开机自启、转格式缩图片、批量改名、查端口与文件占用。

[下载 Windows x64 便携版](https://github.com/woaidaiwei1234/ZeroTools/releases/latest) · [界面预览](docs/GALLERY.md) · [设计参考](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/sweep-night.png">
  <img src="docs/media/pulse.png" width="980" alt="ZeroTools 2.0 黄金七合一实用工具箱">
</picture>

</div>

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

顶栏右侧附带一键 **防休眠开关（Awake）**、**窗口置顶**、**减少透明度** 与 **深浅外观切换**；按 `Ctrl + K` 可随时中英文关键词搜索所有工具与操作。

适用于 Windows 10 / 11 x64，需要 .NET Framework 4.8。无需安装，不驻留后台服务，关闭主窗口即退出（并自动释放防休眠请求）。

## 命令行启动参数

```powershell
.\ZeroTools.exe --tool=sweep --dark
.\ZeroTools.exe --tool=pulse --solid
```

`--tool=` 接受 `sweep`、`space`、`apps`、`startup`、`convert`、`names`、`pulse`。`--solid` 减少透明度，可与 `--dark` 同时使用。

## 数据与安全边界

- **C盘清理**与**应用删除**、**启动管理**默认进入示例模式，不自动读取注册表或扫描磁盘。C 盘浏览器清理仅限缓存目录，不触碰书签、密码与登录态；默认跳过 24 小时内新文件并优先移入回收站。应用删除的残留扫描内置系统与大厂公共目录白名单，目录统一移入回收站。
- **启动管理**通过 Windows 官方 `StartupApproved` 注册表值启停，与系统任务管理器完全同步，不删原配置。
- **格式转换**始终在新建子目录输出副本，绝不覆盖源文件；音视频转码仅调用用户本机已有或手动指定的 `ffmpeg.exe`。
- **批量改名**每批最多 300 个同目录普通文件，执行前锁定整批句柄，链式重排走两阶段安全中转，绝不覆盖外部同名文件。
- **系统速览**仅做只读监控、端口枚举与 Restart Manager 文件占用排查，不自动结束进程。应用全程零联网、无遥测。

## 从源码构建

在 Windows x64 本地桌面使用系统自带 `.NET Framework 4.8` 编译器（无需 NuGet 或 Visual Studio）：

```powershell
.\build.cmd quick     # 只生成合辑 ZeroTools.exe
.\build.cmd           # 合辑与七个独立版
.\build.cmd test      # 编译并执行全部单元测试与冒烟验证
.\tools\package.ps1   # 重新构建、测试并生成 dist 便携包及 SHA-256 校验
```

[设计和开源参考](docs/REFERENCES.md) · [贡献与验证](CONTRIBUTING.md) · [MIT License](LICENSE) © 2026 woaidaiwei1234
