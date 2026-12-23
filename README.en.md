# ZeroTools

Seven portable Windows utilities in one small WPF application. The interface is in **Simplified Chinese**. English keywords work in the command palette.

[Download the Windows x64 release](https://github.com/woaidaiwei1234/ZeroTools/releases/latest) · [Screenshots](docs/GALLERY.md) · [简体中文](README.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/pulse-night.png">
  <img src="docs/media/pulse.png" alt="ZeroTools showing CPU and RAM history, local drives and grouped processes">
</picture>

Choose the `-win-x64.zip` asset, extract it and launch **ZeroTools.exe**. Each executable under `Standalone` also works by itself. Requires Windows 10 or 11 x64 and .NET Framework 4.8. The executables are unsigned. Verify the release owner and compare `Get-FileHash -Algorithm SHA256` with the accompanying `.sha256` file.

## A minute with ZeroTools

Press **Ctrl + K**, type `memory`, `disk`, `timer` or `snap` and press Enter. Use **Ctrl + F** to focus an available filter, **F1** for page help and **Esc** to dismiss the palette. The shortcuts only apply while the app has focus.

| Shortcut | Tool | Example |
| --- | --- | --- |
| Ctrl + 1 | [Pulse](docs/media/comparison.png) | Select **对比内存**, open a project, then sort by working-set growth. Groups are keyed by process name, and shared pages may be counted more than once. |
| Ctrl + 2 | [Space](docs/media/space-night.png) | Choose a folder and click a colored segment to drill down. Optional duplicate checks group same-size files of at least 1 MiB by SHA-256. No delete action. |
| Ctrl + 3 | [Names](docs/media/names.png) | Preview replacements, prefixes, suffixes or sequences for up to 300 files in one folder. Conflicts block the batch. Undo is available during the session. |
| Ctrl + 4 | [Focus](docs/media/focus.png) | Use a floating countdown for up to 12 hours. An optional awake request lasts only while the timer runs. |
| Ctrl + 5 | [Clean](docs/media/clean.png) | Join wrapped text, normalize spaces and deduplicate lines in source order. Clipboard access is explicit. |
| Ctrl + 6 | [Images](docs/media/images.png) | Estimate encoded size before exporting resized JPEG or PNG copies. Metadata is discarded. Choose PNG for transparency. |
| Ctrl + 7 | [Tiles](docs/media/tiles-night.png) | Try layouts with synthetic windows. Select **读取窗口** to list local titles, arrange up to four windows and restore groups during this session. |

![Dark theme showing a three-window layout](docs/media/tiles-night.png)

### Local controls

Use the toolbar to pin the window, reduce transparency or switch themes. The glass uses an in-app backdrop. The program does not capture the desktop or send telemetry. Monitoring stops on minimize or when leaving Pulse. All screenshots use synthetic data.

To start directly in a particular view, pass a tool name from the table and optional theme flags.

```powershell
.\ZeroTools.exe --tool=focus --dark --solid
```

### Limits

Back up important files before renaming. Undo can fail if paths or file identities change. The disk view reports logical lengths and stops after 180,000 entries. Window placement and restoration depend on the target application, monitor layout and minimum window size. ZeroTools keeps up to 12 groups of window positions in memory. Closing the application clears session state.

### Build

Use `.\build.cmd` on Windows x64 with the .NET Framework 4.8 compiler available. `.\build.cmd test` also runs the test suite and startup checks on an interactive Windows desktop. `.\tools\package.ps1` builds, tests and prepares the ZIP. See [verification notes](CONTRIBUTING.md) and [design references](docs/REFERENCES.md).

[MIT License](LICENSE) © 2026 woaidaiwei1234
