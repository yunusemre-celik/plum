<p align="center">
  <img src="assets/plum-wordmark.svg" alt="Plum" height="72" />
</p>

<p align="center">
  <strong>Ultra-lightweight local video wallpaper engine for Windows 10 & Windows 11.</strong>
</p>

<p align="center">
  <a href="https://github.com/yunusemre-celik/plum/releases/latest"><img src="https://img.shields.io/github/v/release/yunusemre-celik/plum?style=flat-square&color=9333EA" alt="Release" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-9333EA?style=flat-square" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-1C1C22?style=flat-square" alt="Windows 10/11 x64" />
</p>

<p align="center">
  <img src="assets/og-banner.png" alt="Plum Preview" width="840" />
</p>

Plum plays your own downloaded videos as live desktop wallpapers with near-zero RAM and CPU overhead — no online store, no community workshop bloat, no Electron/WebView overhead, and zero telemetry.

---

## Features

- **Ultra-low resource footprint:** Native Win32 + `libmpv` (`D3D11VA` hardware decoding) with a capped `16 MiB` demuxer buffer — typically ~25–45 MB RAM and ~0–1% CPU in the background.
- **Zero background UI RAM:** Runs headless in the System Tray. Opening the dark Library window loads thumbnails via Windows Shell (`IShellItemImageFactory`); closing it completely disposes the UI and all thumbnail bitmaps from memory.
- **Independent multi-monitor control:** Assign a different video to each monitor, mirror the same video, or turn individual monitors off (normal wallpaper). Full `PerMonitorV2` DPI awareness and negative virtual-desktop coordinate support.
- **Smart per-monitor Auto-Pause:**
  - Automatically pauses *only* the monitor covered by a fullscreen game or maximized window.
  - Pauses all monitors when Windows is locked, display turns off, or laptop switches to battery power.
  - Respects manual pause — auto-resume never overrides a monitor you paused by hand.
- **Windows 11 24H2 / 25H2+ ready:** Dual `Progman`/`WorkerW` desktop host supporting both classic Windows 10/11 and modern Windows 11 raised-desktop architecture, plus automatic recovery on `explorer.exe` restart and clean wallpaper restoration on exit.
- **100% local & offline:** Plays your own `.mp4`, `.mkv`, `.webm`, `.mov`, `.avi`, `.wmv`, and `.m4v` files. Zero internet requests, zero accounts, zero admin rights required.

---

## Download

1. Go to [**Releases**](https://github.com/yunusemre-celik/plum/releases/latest) and download **`Plum-v1.0.1-win-x64.zip`**.
2. Extract the ZIP folder anywhere you like (portable — no installer or `.NET` runtime required).
3. Double-click **`Plum.exe`** — it automatically creates a **Plum** app icon on your Desktop on first run.
4. Double-click the purple **Plum** icon on your Desktop or in the System Tray to choose your local video folder and assign videos to each monitor.

### Windows SmartScreen & Verification

Plum is open-source and currently distributed without a paid code-signing certificate, so Windows Defender SmartScreen may show *"Windows protected your PC"* on first launch:
- Click **More info → Run anyway**, or build directly from source below.
- Every release includes a **`SHA256SUMS.txt`** file so you can verify archive integrity:
  ```powershell
  Get-FileHash .\Plum-v1.0.0-win-x64.zip -Algorithm SHA256
  ```

---

## Build from Source

**Requirements:** Windows 10/11 (x64) and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/yunusemre-celik/plum.git
cd plum

# Download x64 libmpv-2.dll into libs/
powershell -ExecutionPolicy Bypass -File scripts/fetch-libmpv.ps1

# Run unit tests
dotnet test Plum.sln -c Release

# Publish portable self-contained win-x64 build
dotnet publish src/Plum.App/Plum.App.csproj -c Release -r win-x64 --self-contained true -o dist/Plum
```

---

## Architecture

- `src/Plum.Core` — Models, interfaces, atomic `%AppData%\Plum\config.json` persistence, Shell thumbnail library scanner, deterministic auto-pause rules, and multi-monitor orchestrator.
- `src/Plum.Win32` — Dual Windows 10/11 24H2+ `WorkerW` desktop host, direct `libmpv-2.dll` P/Invoke engine, and Win32 fullscreen/power/session watcher.
- `src/Plum.App` — Single-instance headless System Tray host and on-demand dark WinForms Library UI.
- `tests/Plum.Tests` — xUnit test suite covering config recovery, coordinate translation, library filtering, auto-pause precedence, and multi-monitor orchestration.

---

## License

[MIT](LICENSE)
