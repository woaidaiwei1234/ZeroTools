# ZeroTools 2.2.0

A portable Windows suite with nine sections, including 26 tools in the Efficiency Center. The interface is in **Simplified Chinese**, with English aliases supported in the `Ctrl + K` command palette.

[Download Windows x64 ZIP](https://github.com/woaidaiwei1234/ZeroTools/releases/download/v2.2.0/ZeroTools-2.2.0-win-x64.zip) · [Release notes and SHA-256](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v2.2.0) · [Screenshots](docs/GALLERY.md) · [简体中文](README.md) · [References](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/efficiency-night.png">
  <img src="docs/media/efficiency.png" alt="ZeroTools 2.2.0 Efficiency Center with seven groups of tools">
</picture>

## Get started

Extract the ZIP into a writable folder and open `ZeroTools.exe`. The first eight sections also ship as individual apps under `Standalone`. Press **Ctrl + 9** in the suite for the Efficiency Center. Press **Ctrl + 8** and select **打开示例** to try the live overlay. Offline OCR and the dictionary are included. The optional local model and its inference engine are separate downloads.

When upgrading, keep a copy of your previous `LensData` folder and `ZeroLens.local.ini` if you have custom settings. Window tiling is available under 窗口管理 in the Efficiency Center. Image resizing is part of Convert.

## Efficiency Center

Press **Ctrl + 9** for the [Efficiency Center](docs/EFFICIENCY.md) or **Ctrl + K** to find a tool directly. Try `launcher`, `pdf`, `qr`, `ocr`, `sha256` or `diff`. The [desktop guide](docs/DESKTOP.md) is also included as `DesktopGuide.md` in the ZIP.

| Group | What you can do |
| --- | --- |
| [Desktop](docs/media/launch-work.png) | Launch an app, open a work group, tile windows, manually back up a game save folder to a timestamped ZIP or enable the floating shortcut menu. |
| [Everyday](docs/media/desktop-notes-compact.png) | Pin notes with reminders, enable temporary clipboard history, generate QR codes or read them from an image. |
| [Screen](docs/media/studio-editor.png) | Capture a region, stitch and annotate screenshots, pin an image, pick a color or extract English text offline. Scroll manually between captures and review the detected overlap. |
| [Files](docs/media/studio-pdf-compact.png) | Compare directories or text, check file hashes and merge, split or extract PDF pages. |
| [Transfer](docs/media/desktop-transfer-idle.png) | Collect files from different locations, preview a download folder cleanup or start a temporary LAN transfer. |
| [Text](docs/media/efficiency-words.png) | Remove duplicate lines, sort, trim whitespace, extract links and count words and characters. |
| [Favorites](docs/FAVORITES.md) | Browse 640 websites, review a browser bookmark HTML export, save places and open route queries in the default browser. |

The directory includes **350 international and 290 Chinese websites** across 31 categories. Browse it offline in `OfficialSites.html` or `OfficialSites.csv`. Use Baidu Maps for place names or Amap for routes between GCJ-02 coordinates. The toolbox never requests your location. Website and map requests go to your browser when you choose to open them. **Ctrl + 2** still opens disk usage.

### Data and temporary sessions

- Personal favorites, notes, launcher items, work groups and game profiles are stored as plain text under `%LOCALAPPDATA%\ZeroTools\Favorites` and `%LOCALAPPDATA%\ZeroTools\Desktop`. Keep passwords and private links out of these files.
- Clipboard history is off by default. Enabling it records new copies in memory until you disable it or exit. Closing the main window ends temporary sessions and closes the floating windows. There is no tray process.
- LAN transfers use plain HTTP on a trusted network for up to 10 minutes per session. Anyone with the temporary link can use the session. Keep the QR code private and avoid sensitive transfers. The app makes no firewall changes.
- Wait for your game to finish saving, then start a backup manually. Each run creates a separate ZIP for the folder you selected.
- English OCR works offline with the bundled data and the x64 VC++ runtime. Check digits and punctuation after recognition.


## Keyboard shortcuts

| Shortcut | Tool | What it solves |
| --- | --- | --- |
| `Ctrl + 1` | [Sweep](docs/media/sweep-night.png) | Categorized C: drive cleaner (temp files, browser caches only, GPU shaders, crash dumps, recycle bin) with visual breakdown bar and 24-hour new-file guard. |
| `Ctrl + 2` | [Space](docs/media/space-night.png) | Drill down into the largest folders and files on disk, plus optional SHA-256 duplicate detection. |
| `Ctrl + 3` | [Apps](docs/media/apps.png) | Enumerate desktop and Store apps, export CSV inventory, launch official uninstallers, and safely recycle allowlisted leftover folders and dead shortcuts. |
| `Ctrl + 4` | [Startup](docs/media/startup.png) | View Run keys and Startup folders, and toggle autostart via native Windows `StartupApproved` flags in sync with Task Manager. |
| `Ctrl + 5` | [Convert](docs/media/convert.png) | Resize/compress and convert images (JPG/PNG/BMP/GIF/TIFF/ICO with in-memory size estimate), convert text encodings/JSON/CSV/Base64, and bridge local `ffmpeg.exe` for audio/video. |
| `Ctrl + 6` | [Names](docs/media/names.png) | Batch rename up to 300 files in one folder with natural/time ordering, two-phase safe chained renumbering, and session undo. |
| `Ctrl + 7` | [Pulse](docs/media/pulse.png) | Live CPU/RAM trends, memory growth comparison, drive free space, native TCP/UDP listening port table, and Restart Manager file-lock lookup (File Locksmith). |
| `Ctrl + 8` | [Lens](docs/media/lens.png) | Overlay Simplified Chinese on an English window using local UI Automation, offline English OCR, custom terminology and optional Qwen3.6 35B. |
| `Ctrl + 9` | [Efficiency Center](docs/media/efficiency.png) | Browse the suite's tools by category or keyword. |

The toolbar also provides a one-click **Awake** toggle (keeps display/system awake while open), **Always on Top**, **Reduce Transparency**, and **Light/Dark** mode.

```powershell
.\ZeroTools.exe --tool=sweep --dark --solid
.\ZeroTools.exe --tool=efficiency
```

## Live translation

Open the Lens page with **Ctrl + 8** or `--tool=lens`. Use **Ctrl + Alt + Z** on the target window, **F8** to toggle the original text and **Ctrl + Alt + X** to stop. The overlay passes clicks through. The page stays active when the suite is minimized. Switching tools ends the session. Run the suite or the standalone translator one at a time.

The first OCR operation unpacks verified English components into a writable local data folder. OCR needs the x64 VC++ runtime. Copy [the example settings](ZeroLens.example.ini) to `ZeroLens.local.ini` beside your executable to select an existing local model, llama.cpp engine and data directory. The dictionary and OCR work without the model. See [third-party licences](vendor/ZeroLens/THIRD-PARTY.txt).

OCR and color sampling can read the selected window. The controls-only mode avoids image capture. Custom input fields can be missed. Stop before opening private content. Review the original before committing changes.

## Build & Verify

Requires Windows 10/11 x64 and the built-in .NET Framework 4.8 C# compiler (`csc.exe`, no Visual Studio or NuGet needed):

```powershell
.\build.cmd           # Build suite + 8 standalone EXEs
.\build.cmd local-preview  # Start on the Efficiency Center in a marked preview build
.\build.cmd test      # Run checks + full smoke suite
.\tools\package.ps1   # Build, test, and package portable ZIP + SHA-256
```

[MIT License](LICENSE) © 2026 woaidaiwei1234
