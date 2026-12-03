# JungleDesktop — Jungle Leopard USB Display for Windows

Turn a Jungle Leopard USB display into a **Windows extended desktop**. JungleDesktop is an open-source Windows tray app that captures a virtual monitor with Windows Graphics Capture (WGC) and sends JPEG frames to the display over USB.

![JungleDesktop turns a Jungle Leopard USB display into a Windows extended desktop — conceptual illustration](assets/hero.png)

*Conceptual illustration, not a photograph of the tested hardware.*

[![Build](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/build.yml/badge.svg)](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/build.yml) [![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE) [![Windows](https://img.shields.io/badge/platform-Windows%20x64-0078D6)](https://github.com/The-Geek-Freaks/JungleDesktop) [Download v0.1.0](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v0.1.0)

> **What 120 Hz means:** Windows reported the virtual monitor at 120 Hz. A moving test measured **85.82 completed USB JPEG frames per second** over 73.330 seconds (6,293 frames). The physical panel's actual refresh rate and ability to display more than 60 distinct frames per second remain **unknown**. These are different measurements, not interchangeable claims.

Read the [measurement notes](docs/performance.md) for what was measured and how to verify the physical panel separately.

## Compatibility

| Hardware | Status |
| --- | --- |
| Jungle Leopard D215-NOR-FL7707N-9.16inch-hor, firmware 3.2, 1920 × 462, USB VID 33C3 / PID 7792 | Tested with an extended desktop, WGC, 270° rotation and the above USB measurement. |
| Other models or firmware | Unknown; the application rejects unmatched devices. |

Windows x64, the .NET Framework 4.x runtime, and a free USB connection to the display are required. WGC requires FFmpeg with the `gfxcapture` filter. Install it with `winget install --id Gyan.FFmpeg --exact`, reopen your terminal, and check `ffmpeg -filters | findstr gfxcapture`. Version 8.1.2 was tested. The app searches `tools\ffmpeg.exe` beside the application, the WinGet links directory, and PATH. GDI is an alternative capture method. The tested display and manufacturer application cannot use the USB device at the same time.

## Quick start

1. Download the [v0.1.0 release](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v0.1.0), extract it to a permanent folder, and connect the display.
2. In PowerShell from that folder, run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Get-Dependencies.ps1`. It downloads the two pinned driver archives, verifies SHA-256 and expected signatures, and stores the extracted files under your local app data. Internet is needed for this step.
3. Run `Setup-Monitor.cmd` and accept the Windows administrator prompt. It installs the virtual display driver only if no existing installation or configuration is detected. If a reboot is requested, restart Windows.
4. Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Configure-Monitor.ps1 -Apply` to place the 1920 × 462 virtual monitor centered below the primary display at 120 Hz. Use Windows display settings to arrange it differently afterward. Running the script without `-Apply` only reports displays.
5. Launch `JungleDesktop.exe`, select the virtual screen and display, and start. Choose WGC, rotation 270°, and a target of 120 FPS for the tested setup. Minimize to the tray; exit from the window or tray to release USB. Drag a window below the primary monitor to reach the extended desktop.

Optional: run `Enable-Autostart.ps1` to add a shortcut for the **current user at sign-in**, not at machine boot. Startup can wait up to 120 seconds for the display. `Disable-Autostart.ps1` removes that shortcut. Neither script needs administrator rights.

```mermaid
flowchart LR
    A[Windows extended desktop] --> B[Virtual display driver]
    B --> C[WGC or GDI capture]
    C --> D[JungleDesktop JPEG frames]
    D -->|USB| E[Jungle Leopard display]
```

## Troubleshooting

- **No display / install refused:** the installer deliberately refuses to overwrite an existing Virtual Display Driver device or `C:\VirtualDisplayDriver` configuration. Inspect that installation before proceeding. A failed install retains an administrator-only ownership record and install log in `%ProgramData%\JungleDesktop`; do not share the log without redacting device IDs and paths. The removal tool can clean a recorded empty or config-only partial installation, and fails closed if ownership or device evidence is incomplete.
- **No WGC capture:** check the FFmpeg executable and `ffmpeg -filters` for `gfxcapture`. Select GDI if your FFmpeg build lacks it. Protected video content can be excluded by Windows.
- **USB busy or disconnected:** exit the manufacturer app before starting JungleDesktop. If a cable or topology changes, refresh the selection and start again. Exit JungleDesktop before opening the manufacturer app.
- **Unexpected orientation or position:** use 270° for the tested unit; move the virtual monitor in Windows display settings. JPEG compression can soften small colored text.
- **Startup:** check the current user's Startup folder and sign-in session. A startup shortcut cannot run before login.

## Uninstall

Exit JungleDesktop and disable autostart. Run `Remove-Monitor.cmd` as administrator to remove only device instances recorded by this installation and the unchanged owned configuration. The uninstaller refuses unknown devices, a missing ownership marker, or a modified configuration. The Windows driver-store package may remain. Remove the extracted application folder and `%LOCALAPPDATA%\JungleDesktop` when no longer needed; the latter contains application settings and downloaded dependencies. The administrator-only `%ProgramData%\JungleDesktop` retains the installation record and log for inspection. No manufacturer application or firmware is modified.

## Build and test

From a source checkout on Windows x64:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Driver-Lifecycle.Tests.ps1
$p = Start-Process .\JungleDesktop.exe -ArgumentList '--self-test' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Self-test failed: $($p.ExitCode)" }
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

The self-test checks protocol, JPEG and capture-pipeline logic without a connected device; it does not prove physical display output. The release packaging script uses an explicit allowlist, excluding local settings, logs, recovery data, and downloaded driver binaries. See [third-party notices](THIRD_PARTY_NOTICES.md) and [contributing](CONTRIBUTING.md).

The JungleDesktop executable is currently unsigned. The separately downloaded driver and installation utility are signature-checked; release assets include a SHA-256 checksum.

## Privacy and design

Frames travel locally over USB; JungleDesktop has no upload service and does not save screen recordings. The dependency download contacts GitHub only when you run it. Settings and a small status file live under `%LOCALAPPDATA%\JungleDesktop`. The signed virtual driver creates an additional Windows display, the app captures only the selected screen, and a bounded pipeline sends JPEG frames over the USB serial connection. Static desktop content can yield fewer new WGC frames; keepalives maintain the image.

Driver sources: [Virtual Display Driver 26.12.3](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3), [NefCon 1.21.1](https://github.com/nefarius/nefcon/releases/tag/v1.21.1). Protocol reference: [infopanel-1](https://github.com/emaspa/infopanel-1/blob/all-changes/JL-PROTOCOL.md). FFmpeg filter: [gfxcapture](https://ffmpeg.org/ffmpeg-filters.html#gfxcapture). JungleDesktop is MIT licensed; third-party licenses are separate.
