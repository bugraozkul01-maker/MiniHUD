# MiniHUD

<p align="center">
  <a href="https://github.com/bugraozkul01-maker/MiniHUD/releases/latest">
    <img src="https://img.shields.io/github/v/release/bugraozkul01-maker/MiniHUD?style=flat-square&color=1d93a1&label=Release" alt="Latest Release" />
  </a>
  <a href="https://github.com/bugraozkul01-maker/MiniHUD/releases">
    <img src="https://img.shields.io/github/downloads/bugraozkul01-maker/MiniHUD/total?style=flat-square&color=3fc486&label=Downloads" alt="Total Downloads" />
  </a>
  <a href="https://github.com/bugraozkul01-maker/MiniHUD/stargazers">
    <img src="https://img.shields.io/github/stars/bugraozkul01-maker/MiniHUD?style=flat-square&color=facc15&label=Stars" alt="GitHub Stars" />
  </a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-51b0ef?style=flat-square" alt="Platform Windows 10/11 x64" />
  <a href="https://github.com/bugraozkul01-maker/MiniHUD/blob/main/LICENSE">
    <img src="https://img.shields.io/github/license/bugraozkul01-maker/MiniHUD?style=flat-square&color=64748b&label=License" alt="MIT License" />
  </a>
</p>

A lightweight, portable (single `.exe`), anti-cheat-friendly performance overlay and configuration utility for **Windows x64**, inspired by [MangoHud](https://github.com/flightlessmango/MangoHud) and [MangoJuice](https://github.com/radiolamp/mangojuice).

Built from scratch in C# using native Windows APIs — no installers, no external runtimes, no DLL injection, and no proprietary font files.

<p align="center">
  <img src="assets/screenshots/hud-ingame.png" alt="MiniHUD In-Game Horizontal Overlay" width="100%" />
</p>

<p align="center">
  <img src="assets/screenshots/tab-metrics.png" alt="MiniHUD Settings UI - Metrics Tab" width="88%" />
</p>

---

## Screenshots

<details open>
<summary><b>Click to expand / collapse full interface gallery</b></summary>

| Performance & Automatic ETW Detection | Appearance, Sliders & Color Order |
| :---: | :---: |
| ![Performance Tab](assets/screenshots/tab-perf.png) | ![Appearance Tab](assets/screenshots/tab-visual.png) |

| Profiles, Theme & Multi-Language (TR / EN / RU) | Hardware & Live Sensors (ADL / EMI / ETW) |
| :---: | :---: |
| ![Extras Tab](assets/screenshots/tab-extras.png) | ![Sensors Tab](assets/screenshots/tab-sensors.png) |

<p align="center">
  <b>Independent OpenGL Test Cube & In-Cube OSD</b><br/><br/>
  <img src="assets/screenshots/test-cube.png" alt="MiniHUD Independent OpenGL Test Cube" width="68%" />
</p>

</details>

---

## Features

### Automatic Game Detection & Desktop Auto-Hide
- **Zero manual game picking:** Automatically locks onto active DirectX 9/10/11/12, Vulkan, and OpenGL games and hides cleanly when you return to the desktop or switch to non-game apps (*Appearance → Games Only*).
- **Smart non-game filtering (`GameDetector.cs`):** Automatically excludes Windows shell surfaces, browsers, PWAs (Chrome, Edge, Brave, Firefox, Gemini/WebView2, Electron), and game launchers (Steam, Epic, EA, Battle.net, Riot, etc.) via process path, window class, and UI module checks — without interfering with anti-cheat protected titles.

### Anti-Cheat Safe FPS & Frame Generation Accuracy
- **Native Windows ETW Engine (`EtwFps.cs`):** Reads real present timestamps directly from Windows `advapi32.dll` (`Microsoft-Windows-DXGI`, `Microsoft-Windows-D3D9`, `Microsoft-Windows-DxgKrnl`) per `(PID, SwapChain)` with zero DLL injection — safe for BattlEye, EAC, and Vanguard.
- **Frame Generation Ready:** Handles CPU burst pairs from **XeSS FG / FSR 3 FG / DLSS FG** accurately without dropping generated frames.
- **Zero-Permission Fallback (`DxgiFps.cs`):** On standard accounts without ETW privileges, falls back cleanly to `IDXGIOutputDuplication` (`LastPresentTime`) for fullscreen games.
- **Customizable FPS Color Thresholds (MangoHud `fps_value=30,60`):** Defaults to `< 30` **Red**, `30–59` **Yellow**, `60+` **Green** — click either threshold pill in *Performance* to customize (e.g., `60 / 120`) and syncs with MangoHud `.conf`.
- **Colored GPU / CPU Load:** Neutral-to-warning scale — **White** (`0–59%`), **Yellow** (`60–84%`), **Red** (`85–100%`).
- **Accurate Low Metrics:** 99th-percentile **1% Low** and 99.9th-percentile **0.1% Low** with pause/Alt-Tab spike filtering (`> 250 ms`).

### Multi-Vendor Hardware & Hybrid CPU Telemetry

| Component | Telemetry Layers | Notes |
| :--- | :--- | :--- |
| **AMD GPU** (Radeon / APU) | `atiadlxx.dll` (ADL2) + D3DKMT/PDH VRAM | Load, temp, board power, core/mem clock, mem temp, fan RPM/%, voltage |
| **NVIDIA GPU** (GeForce / RTX) | `nvml.dll` (NVML) + D3DKMT VRAM | Load, temp, power, core/mem clock, fan % |
| **Intel GPU** (Arc / Iris Xe / UHD) | Native Windows `pdh.dll` (per-LUID) + Shared Memory / WMI | Load & VRAM built-in; temp/power/clock via HWiNFO64 or LHM/OHM |
| **CPU (AMD & Intel)** | **Hybrid 4-Layer Pipeline:** `CpuClock.cs` (live boost PDH) + `WindowsEmi.cs` (driverless RAPL watt) + `SharedSensors.cs` (**HWiNFO64** & **MSI Afterburner**) + optional **PawnIO** (`PawnIoCpu.cs`) + WMI/Ryzen Master | Live boost MHz works out of the box without admin; CPU package watt via Windows EMI where supported; full AMD/Intel CPU temp & watt via HWiNFO64, MSI Afterburner, LibreHardwareMonitor, or optional WHQL-signed **PawnIO** (`pawnio.eu`) |

### Modern UI & Multi-Language Support
- **Languages with Vector Flags:** **Türkçe**, **English**, **Русский**, and **System** auto-detection with instant live switching (no restart required).
- **Modern Controls:** Light / Dark / System themes, live HSV + HEX color picker, smooth draggable sliders with click-to-type numeric entry (`Enter` / `Esc`), one-click per-setting **Default** reset buttons, and 3 profile slots.
- **Independent OpenGL Test Cube (`/cube`):** Auto-detects monitor refresh rate (`DisplayInfo.cs`) and previews layout & frametimes without affecting an active in-game HUD.
- **MangoHud `.conf` Compatibility:** Import and export supported MangoHud options (`pci_dev`, `position`, `font_size`, `background_alpha`, `fps_value`, colors, layout, and metric flags).

---

## Fonts & Zero Licensing Risk

MiniHUD **does not bundle, embed, or redistribute any third-party or proprietary `.ttf`/`.otf` font files** (such as `Unispace`).  
Instead, it relies exclusively on standard **built-in Windows system fonts** (`Cascadia Mono` with automatic fallback to `Consolas` for the monospace HUD, plus `Segoe UI` and `Segoe MDL2 Assets` for the configuration interface). This keeps the binary tiny and completely free of font redistribution or copyright issues.

---

## Project Structure

```text
src/
├── Entry.cs                     # Entry point, single-instance Mutex, WMI sensor worker
├── Core.cs                      # Main HUD host, tray menu, global hotkeys, sampling loop
├── Config.cs                    # MangoHud .conf import / export
├── Profiles.cs                  # 3 profile slots
├── Hardware/
│   ├── AmdDriver.cs             # AMD ADL2 telemetry
│   ├── NvidiaDriver.cs          # NVIDIA NVML telemetry
│   ├── IntelDriver.cs           # Native Windows PDH (LUID) + WMI/SharedMem fallback
│   ├── Cards.cs                 # DXGI GPU discovery, PCI Bus ID, VRAM routing
│   ├── CpuClock.cs              # Live boost CPU frequency via uncapped PDH counters
│   ├── DisplayInfo.cs           # Monitor refresh-rate (Hz) detection
│   ├── WindowsEmi.cs            # Driverless Windows 10/11 EMI CPU package watt reader
│   ├── SharedSensors.cs         # HWiNFO64 (SM2) & MSI Afterburner (MAHM) shared memory bridge
│   ├── PawnIoCpu.cs             # Optional WHQL-signed PawnIO Intel & AMD direct CPU telemetry
│   └── Sensors.cs               # Hybrid CPU/GPU sensor aggregator & WMI/CLI worker
├── Capture/
│   ├── EtwFps.cs                # Native Windows ETW (DXGI / D3D9 / DxgKrnl) + FrameGen support
│   ├── DxgiFps.cs               # Zero-permission fullscreen DXGI fallback
│   ├── GameDetector.cs          # Multi-layer game vs. desktop/browser/PWA classifier
│   └── Frames.cs                # Automatic game lock, focus tracking, process lifecycle
├── Overlay/
│   ├── HudLayout.cs             # GDI+ HUD renderer, 1% Low, configurable FPS color thresholds
│   ├── HudExtras.cs             # Extra GPU/CPU/RAM metrics & 0.1% Low
│   ├── CubeWindow.cs            # Independent OpenGL test cube window
│   ├── CubePacing.cs            # Refresh-rate frame pacing scheduler
│   └── CubeOsd.cs               # Independent in-cube OSD texture renderer
├── UI/
│   ├── Locale.cs                # Localization engine (TR / EN / RU / System)
│   ├── Flags.cs                 # Crisp GDI+ vector flags for the language picker
│   ├── SettingsWindow.cs        # Top-tabbed settings UI & live preview
│   └── ColorPicker.cs           # Modern HSV + HEX color picker & flat menus
└── Tests/
    └── QA.cs                    # Debug build automated verification scenarios
```

---

## Building from Source (Windows x64)

No Visual Studio, SDK, or MinGW is required — Windows' built-in **.NET Framework 4.8 compiler (`csc.exe`)** compiles the entire project into a standalone `MiniHUD.exe`:

- Double-click **`Derle.bat`**, or
- Run in PowerShell:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\Derle.ps1
  ```
- To build the debug QA test binary:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\Derle.ps1 -Test
  ```

---

## Optional: Independent CPU Temp & Watt Setup

Windows restricts ring-0 CPU temperature and power registers from regular user-mode apps. MiniHUD automatically uses whichever source is available on your PC (in priority order):
1. **PawnIO (`pawnio.eu`):** Install WHQL-signed PawnIO and place the signed `AMDFamily17.bin` (AMD Ryzen) or `IntelMSR.bin` (Intel) module from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules/releases) into a `modules\` folder next to `MiniHUD.exe` for completely standalone CPU temp + watt with zero background apps.
2. **HWiNFO64** (enable *Shared Memory Support*) or **MSI Afterburner** running in the background.
3. **Windows Native EMI:** Automatic driverless CPU package watt on supported Windows 10/11 systems.
4. **LibreHardwareMonitor / OpenHardwareMonitor** or **AMD Ryzen Master SDK** (when running as Admin).

---

## Global Hotkeys

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Alt + M` | Open / focus Settings |
| `Ctrl + Alt + H` | Show / hide HUD |
| `Ctrl + Alt + K` | Cycle corner position (6 positions) |
| `Ctrl + Alt + V` | Toggle Horizontal / Vertical layout |
| `Ctrl + Alt + Q` | Exit MiniHUD |

---

## Acknowledgments & License

Special thanks to the open-source Linux gaming projects that inspired MiniHUD:
- **[MangoHud](https://github.com/flightlessmango/MangoHud)** (MIT License) — for inspiring the clean HUD layout, percentile low FPS metrics, `fps_value` thresholds, launcher blacklist design, and `.conf` configuration standard.
- **[MangoJuice](https://github.com/radiolamp/mangojuice)** (GPL-3.0) — for inspiring the top-tabbed settings experience, live HUD preview, and GPU selector workflow.

MiniHUD is an independent Windows C# implementation containing no copied code, binaries, or proprietary fonts from either project. See [`THIRD-PARTY-LICENSES.md`](THIRD-PARTY-LICENSES.md) for full details.

Licensed under the **MIT License** — see [`LICENSE`](LICENSE).
