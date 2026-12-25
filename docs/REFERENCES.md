# 设计与实现参考

下面列出促成具体设计取舍的项目。ZeroTools 采用 C#、WPF、Windows API 和 .NET Framework 标准库实现。构建不下载这些项目，便携包不包含它们的源码、可执行文件、图标或截图。

| 参考 | 在 ZeroTools 中的取舍 |
| --- | --- |
| [Apple Materials](https://developer.apple.com/design/human-interface-guidelines/materials)、[Sidebars](https://developer.apple.com/design/human-interface-guidelines/sidebars)、[Toolbars](https://developer.apple.com/design/human-interface-guidelines/toolbars) | 把透光效果用在导航与工具条，给表格和文本输入保留实底，提供减少透明度的开关 |
| [awesome-liquid-glass](https://github.com/GetStream/awesome-liquid-glass)、[wpf-liquid-glass](https://github.com/Ack-Hunter-Lee/wpf-liquid-glass) | 研究高光和边缘折射。`Glass.cs` 只对程序生成的静态底图变换坐标，窗口尺寸或外观改变时重绘 |
| [Stats](https://github.com/exelban/stats) | 让处理器、内存与磁盘读数能同时看到，用趋势和工作集增量辅助排查 |
| [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) | 通过输入关键词、方向键和 Enter 切换工具。搜索只查内置命令，不索引本机文件 |
| [Rectangle](https://github.com/rxhanson/Rectangle) | 以可见工作区为准设计窗口布局，加入比例、间距、预览和会话内恢复 |
| [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller)（Apache-2.0） | 借鉴注册表 32/64 位卸载项枚举、MSI `/I` → `/X` 命令规范化，以及带严格系统/大厂保护白名单的残留目录与孤儿注册表核查 |
| [Roomy](https://github.com/krezio/roomy)（MIT）、[Win Cleaner](https://github.com/danilovl/win-cleaner)（MIT） | 借鉴零依赖 C# 分类扫描架构与 C 盘安全清理规则（系统/浏览器/GPU/应用缓存分类预览，先只读扫描再显式确认） |
| [Filee](https://github.com/KnifeLemon/Filee)（MIT）、[File Converter](https://github.com/Tichau/FileConverter) | 借鉴离线多格式批量转换交互：内置图片（含 ICO）与文本编码/JSON/CSV 转换，音视频自动探测本机 FFmpeg |

## 便于查阅的 Windows 接口

- [GetSystemTimes](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes) 和 [GetProcessTimes](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-getprocesstimes) 用于 CPU 时间差。内核时间包含空闲时间。超过 64 个逻辑处理器的机器有处理器组限制，读数可能只代表部分处理器。
- [SetThreadExecutionState](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate) 用于专注时钟的可选保持唤醒请求。手动休眠、合盖和系统电源策略仍可能生效。
- [SetFileInformationByHandle](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle) 用于在句柄上执行不覆盖目标的文件改名。
- [SetWindowPos](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setwindowpos) 用于应用窗口布局。目标应用可以自行调整位置和最小尺寸。
- [SHFileOperationW](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shfileoperationw)、[SHQueryRecycleBinW](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shqueryrecyclebinw) 和 [SHEmptyRecycleBinW](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw) 用于将残留目录与缓存安全移入回收站及按需清空回收站。

工具图标与小龙图案由项目内的向量路径绘制。所有预览都来自测试程序创建的虚构示例。上述参考项目及品牌各自独立，未对 ZeroTools 提供背书。
