# ZeroTools 2.0

Seven high-frequency portable Windows utilities in one 340 KB zero-dependency WPF executable. The interface is in **Simplified Chinese**, with English aliases supported in the `Ctrl + K` command palette.

[Download Windows x64 release](https://github.com/woaidaiwei1234/ZeroTools/releases/latest) · [Screenshots](docs/GALLERY.md) · [简体中文](README.md) · [References](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/sweep-night.png">
  <img src="docs/media/pulse.png" alt="ZeroTools 2.0 everyday Windows utilities">
</picture>

## Seven everyday tools

| Shortcut | Tool | What it solves |
| --- | --- | --- |
| `Ctrl + 1` | [Sweep](docs/media/sweep-night.png) | Categorized C: drive cleaner (temp files, browser caches only, GPU shaders, crash dumps, recycle bin) with visual breakdown bar and 24-hour new-file guard. |
| `Ctrl + 2` | [Space](docs/media/space-night.png) | Drill down into the largest folders and files on disk, plus optional SHA-256 duplicate detection. |
| `Ctrl + 3` | [Apps](docs/media/apps.png) | Enumerate desktop and Store apps, export CSV inventory, launch official uninstallers, and safely recycle allowlisted leftover folders and dead shortcuts. |
| `Ctrl + 4` | [Startup](docs/media/startup.png) | View Run keys and Startup folders, and toggle autostart via native Windows `StartupApproved` flags in sync with Task Manager. |
| `Ctrl + 5` | [Convert](docs/media/convert.png) | Resize/compress and convert images (JPG/PNG/BMP/GIF/TIFF/ICO with in-memory size estimate), convert text encodings/JSON/CSV/Base64, and bridge local `ffmpeg.exe` for audio/video. |
| `Ctrl + 6` | [Names](docs/media/names.png) | Batch rename up to 300 files in one folder with natural/time ordering, two-phase safe chained renumbering, and session undo. |
| `Ctrl + 7` | [Pulse](docs/media/pulse.png) | Live CPU/RAM trends, memory growth comparison, drive free space, native TCP/UDP listening port table, and Restart Manager file-lock lookup (File Locksmith). |

The toolbar also provides a one-click **Awake** toggle (keeps display/system awake while open), **Always on Top**, **Reduce Transparency**, and **Light/Dark** mode.

```powershell
.\ZeroTools.exe --tool=sweep --dark --solid
```

## Build & Verify

Requires Windows 10/11 x64 and the built-in .NET Framework 4.8 C# compiler (`csc.exe`, no Visual Studio or NuGet needed):

```powershell
.\build.cmd           # Build suite + 7 standalone EXEs
.\build.cmd test      # Run 144 unit checks + full smoke suite
.\tools\package.ps1   # Build, test, and package portable ZIP + SHA-256
```

[MIT License](LICENSE) © 2026 woaidaiwei1234
