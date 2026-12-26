# ZeroTools 2.1.0

A portable Windows suite with nine sections, including an Efficiency Center for screen, file and text tasks. The interface is in **Simplified Chinese**, with English aliases supported in the `Ctrl + K` command palette.

[Download Windows x64 ZIP](https://github.com/woaidaiwei1234/ZeroTools/releases/download/v2.1.0/ZeroTools-2.1.0-win-x64.zip) · [Release notes and SHA-256](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v2.1.0) · [Screenshots](docs/GALLERY.md) · [简体中文](README.md) · [References](docs/REFERENCES.md) · [MIT](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/efficiency-night.png">
  <img src="docs/media/efficiency.png" alt="ZeroTools 2.1.0 Efficiency Center with screen, file and text tools">
</picture>

## Get started

Extract the ZIP into a writable folder and open `ZeroTools.exe`. The first eight sections also ship as individual apps under `Standalone`. Press **Ctrl + 9** in the suite for the Efficiency Center. Press **Ctrl + 8** and select **打开示例** to try the live overlay. Offline OCR and the dictionary are included. The optional local model and its inference engine are separate downloads.

When upgrading, keep a copy of your previous `LensData` folder and `ZeroLens.local.ini` if you have custom settings. If you use window tiling, the focus timer or the original text cleanup tool, keep [version 1.1.0](https://github.com/woaidaiwei1234/ZeroTools/releases/tag/v1.1.0) in a separate folder. Image resizing is now part of Convert.

## Efficiency Center

Open the [Efficiency Center](docs/EFFICIENCY.md) with **Ctrl + 9**, or press **Ctrl + K** anywhere in the suite and try `ocr`, `sha256`, `diff`, or `url`.

- **Screen** tools capture a region, pin an image above other windows, pick a color or extract English text offline. If your pointer has a halo, enable **移开指针后按回车**, move the pointer away and press Enter. Check digits and punctuation after OCR.
- **File** tools compare two directory trees, verify checksums and highlight line changes side by side. You can open a pair of changed text files directly from a directory comparison.
- **Text** tools deduplicate and sort lines, trim whitespace, extract links and count words and characters. The tools share the same input until you replace or clear it.

The catalog uses built-in examples. It only reads the screen, clipboard or selected files when you request an operation. English OCR works offline with the included data and the x64 VC++ runtime.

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
| `Ctrl + 9` | [Efficiency Center](docs/media/efficiency.png) | Browse 11 local tools in three categories. Available in the suite. |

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
.\build.cmd test      # Run checks + full smoke suite
.\tools\package.ps1   # Build, test, and package portable ZIP + SHA-256
```

[MIT License](LICENSE) © 2026 woaidaiwei1234
