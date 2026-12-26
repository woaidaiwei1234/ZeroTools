# 设计与实现参考

下面列出促成具体设计取舍的项目。ZeroTools 采用 C#、WPF、Windows API 和 .NET Framework 标准库实现。构建不下载这些项目，便携包不包含它们的源码、可执行文件、图标或截图。

| 参考 | 在 ZeroTools 中的取舍 |
| --- | --- |
| [Apple Materials](https://developer.apple.com/design/human-interface-guidelines/materials)、[awesome-liquid-glass](https://github.com/GetStream/awesome-liquid-glass)、[wpf-liquid-glass](https://github.com/Ack-Hunter-Lee/wpf-liquid-glass) | 导航与顶栏采用程序化静态折射玻璃，表格与输入框保留实底，支持一键减少透明度 |
| [Roomy](https://github.com/krezio/roomy)（MIT）、[Win Cleaner](https://github.com/danilovl/win-cleaner)（MIT） | 借鉴 C 盘分类安全扫描规则、浏览器纯缓存边界、24 小时新文件保护与可视占比条 |
| [Bulk Crap Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller)（Apache-2.0） | 借鉴 32/64 位注册表卸载项枚举、MSI `/I` → `/X` 规范化、严格系统/大厂保护白名单的残留与失效快捷方式核查 |
| [Microsoft PowerToys](https://github.com/microsoft/PowerToys)（MIT） | 借鉴高频痛点组合：Image Resizer 尺寸压缩试算、PowerRename 批量重排、File Locksmith（Restart Manager 文件占用查询）及顶栏 Awake 防休眠开关 |
| [Filee](https://github.com/KnifeLemon/Filee)（MIT）、[File Converter](https://github.com/Tichau/FileConverter) | 借鉴离线多格式批处理交互：内置图片/ICO 与文本编码/JSON/CSV/Base64 转换，自动探测本机 FFmpeg |
| [Stats](https://github.com/exelban/stats)、[Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) | 借鉴 CPU/内存/磁盘一屏速览与 `Ctrl + K` 关键词快速命令面板 |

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

实时汉化内置 Tesseract、Leptonica 和英文识别数据。[组件清单和许可](../vendor/ZeroLens/THIRD-PARTY.txt)列出了来源、版本与校验值。Qwen3.6 35B 和 llama.cpp 由用户在本机另行配置。

上述参考项目及品牌各自独立，未对 ZeroTools 提供背书。
