<div align="center">

# ZeroTools · 零的工具箱

**一个便携 EXE，十件 Windows 日常工具。**<br>
看内存变化、找大文件、整理照片、分屏、转格式、卸软件、清 C 盘。

[下载 Windows x64 便携版](https://github.com/woaidaiwei1234/ZeroTools/releases/latest) · [界面预览](docs/GALLERY.md) · [English](README.en.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/pulse-night.png">
  <img src="docs/media/pulse.png" width="980" alt="资源速览显示处理器、物理内存、四块磁盘与按 CPU 排序的示例进程">
</picture>

</div>

## 先试一下

1. 从 [Releases](https://github.com/woaidaiwei1234/ZeroTools/releases/latest) 下载文件名以 `-win-x64.zip` 结尾的便携包。解压后双击 **ZeroTools.exe**。如果只用其中一个工具，`Standalone` 中的 EXE 可以单独运行。
2. 按 **Ctrl + K**，输入「分屏」「查重」或「CPU」，用 ↑ ↓ 选择，再按 Enter。分屏台内置示例，试布局时不会移动你的窗口。
3. 想知道打开一份大文件后谁占了更多内存？点 **对比内存**，正常使用电脑一会儿，回来看“工作集变化”。点 **结束对比** 清除这次记录。

适用于 Windows 10 / 11 x64，需要 .NET Framework 4.8。中文界面。无需注册，不安装系统服务，关闭主窗口即退出。发布文件未做代码签名，下载后请核对发布账号及 [SHA-256](#校验下载)。

## 选一个工具

| 快捷键 | 功能 | 适合做什么 |
| :--- | :--- | :--- |
| `Ctrl + 1` | [资源速览](docs/media/comparison.png) | 每两秒采样 CPU 与工作集，比较前后变化。点磁盘可带着路径进入空间地图 |
| `Ctrl + 2` | [空间地图](docs/media/space-night.png) | 点颜色条逐层看目录，按大小找文件，按需核对重复候选 |
| `Ctrl + 3` | [批量改名](docs/media/names.png) | 替换文字、加前后缀、按自然顺序或修改时间编号，先预览冲突再改名 |
| `Ctrl + 4` | [专注时钟](docs/media/focus.png) | 开个计时小窗，编译或下载时可临时请求电脑保持唤醒 |
| `Ctrl + 5` | [文本整理](docs/media/clean.png) | 拼接中英文断行，去掉多余空格，按原顺序给名单去重 |
| `Ctrl + 6` | [图片轻装](docs/media/images.png) | 试算 JPEG / PNG 的输出体积，批量缩小长边，生成新副本 |
| `Ctrl + 7` | [窗口分屏](docs/media/tiles-night.png) | 在目标屏幕排布 1 至 4 个窗口，调整比例与间隙，按组恢复位置 |
| `Ctrl + 8` | [格式转换](docs/media/convert.png) | 离线批量转换图片（含 ICO）、文本编码/JSON/CSV，探测本机 FFmpeg 后支持音视频 |
| `Ctrl + 9` | [应用删除](docs/media/apps.png) | 枚举本机桌面与商店应用，调用官方卸载程序，按安全白名单扫描并回收残留 |
| `Ctrl + 0` | [C盘清理](docs/media/sweep-night.png) | 分类扫描系统临时文件、浏览器/GPU/应用缓存与回收站，预览明细后安全释放空间 |

| 内存变化 | 分屏预览 |
| :---: | :---: |
| [![变化列按增长量排列](docs/media/comparison.png)](docs/media/comparison.png) | [![深色分屏台](docs/media/tiles-night.png)](docs/media/tiles-night.png) |

图中均为程序使用虚构数据渲染的界面。可在工具条切换深浅色、减少透明度、置顶窗口。半透明表面只显示应用自己生成的背景，无需截取屏幕。

## 习惯键盘的话

`Ctrl + F` 聚焦当前页面的筛选框，`F1` 打开该工具的使用说明，`Esc` 关闭面板。快捷键只在程序内生效。外观选择只保留本次运行。也可以把常用参数加到桌面快捷方式目标的末尾。

```powershell
.\ZeroTools.exe --tool=focus --dark
.\ZeroTools.exe --tool=tiles --solid
```

`--tool=` 接受 `pulse`、`space`、`names`、`focus`、`clean`、`images`、`tiles`、`convert`、`apps`、`sweep`。`--solid` 减少透明度，可与 `--dark` 同时使用。

## 数据和操作范围

- **资源速览**按名称合并进程。共享内存页可能重复计入，新出现的组没有可比值。单次增量无法判断内存泄漏。离开页面或最小化会停止采样，程序不结束进程。空间地图最多收录 18 万项，统计文件逻辑长度。查重需确认，按大小和 SHA-256 分组，只读取同大小且至少 1 MiB 的候选文件，不提供删除操作。
- **批量改名**每批最多处理 300 个同目录普通文件，已存在的目标不会被覆盖。撤销记录只保留在当前会话，源文件变化或断电可能影响回退，请先备份重要文件。图片每批最多 80 张，另存副本时会重新编码并去掉原元数据，透明图请用 PNG。
- **文本整理**不会监听剪贴板。分屏页点「读取窗口」才会枚举可用窗口，位置记录最多 12 组，退出后丢弃。最小尺寸、显示器变更和程序自身限制可能影响排布与恢复。保持唤醒默认关闭，暂停、结束或退出时释放请求。
- **格式转换**始终在新建子目录输出副本，绝不覆盖源文件；音视频模式仅调用用户本机已有或手动指定的 `ffmpeg.exe`。
- **应用删除**与 **C盘清理**默认进入示例模式，不自动读取注册表或扫描磁盘。应用删除优先启动官方卸载程序，残留目录默认移入回收站，受保护的系统及大厂公共目录不会被自动勾选；C 盘清理浏览器分类严格限定在缓存目录，不触碰登录态、书签与密码。应用没有联网、遥测或自动更新逻辑。

## 校验下载

在下载目录打开 PowerShell，版本号按实际文件名填写。结果应为 `True`。校验用于检查文件是否与发布的摘要一致，不能代替代码签名。

```powershell
$file = 'ZeroTools-1.1.0-win-x64.zip'
$expected = ((Get-Content -LiteralPath "$file.sha256" -Raw) -split '\s+')[0]
(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $expected
```

## 从源码构建

在 Windows x64 的交互式桌面中打开本地检出目录。构建脚本使用 .NET Framework 自带的 C# 编译器和 WPF，不需要 NuGet 包或 Visual Studio。

```powershell
.\build.cmd quick     # 只生成合辑
.\build.cmd           # 合辑与七个独立版
.\build.cmd test      # 编译并执行功能和启动检查
.\tools\package.ps1   # 重新构建、测试并生成 dist 便携包及校验文件
```

测试会读取本机资源计数，在 `test-output` 生成临时文件和示例截图。窗口移动测试只操作测试进程自己创建的两个隐藏窗口。详细步骤见 [贡献与验证](CONTRIBUTING.md)。

[设计和项目参考](docs/REFERENCES.md) · [提交问题](https://github.com/woaidaiwei1234/ZeroTools/issues) · [MIT License](LICENSE) © 2026 woaidaiwei1234
