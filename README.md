# JungleDesktop — turn your Jungle Leopard USB display into a Windows desktop

That little display showing CPU temperatures can do more. **JungleDesktop turns a supported Jungle Leopard USB panel into extra Windows desktop space**: drag a normal window off your main screen and onto the panel. Keep a music player, chat, or a small code window nearby while you work.

![Conceptual view of a Windows desktop extended onto a narrow USB display beneath the main monitor](assets/hero.png)

*Conceptual illustration; the tested hardware may look different.*

[![Build](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/build.yml/badge.svg)](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/build.yml) [![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE) [![Windows](https://img.shields.io/badge/platform-Windows%20x64-0078D6)](https://github.com/The-Geek-Freaks/JungleDesktop)

**[Download JungleDesktop v0.1.3 for Windows](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v0.1.3)** · [Quick start](#quick-start) · [Compatibility](#compatibility)

**[Get the Jungle Leopard display on Amazon.de ↗](https://www.amazon.de/dp/B0G1YBL3GQ?tag=theg08-21)** — affiliate link. As an Amazon Associate, The Geek Freaks earns from qualifying purchases. Check the [tested model and firmware](#compatibility) before installing; a retail listing does not guarantee a particular hardware revision.

## From a status panel to extra screen space

![Conceptual before-and-after comparison: a USB status display showing system statistics becomes a place for a Windows application window](assets/before-after.png)

*Conceptual illustration.*

The panel stays connected over USB. Windows sees an additional desktop area, and you choose what to put there using ordinary windows. JungleDesktop runs in the notification area, so it can keep sending the picture while you use the rest of your PC.

## How does a USB panel become a desktop?

![Conceptual diagram showing a Windows virtual monitor captured by JungleDesktop and sent as JPEG frames over USB to the physical Jungle Leopard panel](assets/how-it-works.png)

*Conceptual illustration.*

1. **The driver creates a software monitor.** Virtual Display Driver adds an extra display to Windows, even though the panel is not connected as a conventional monitor.
2. **Windows draws your windows there.** Arrange the virtual monitor in Windows display settings, then drag a window onto that area.
3. **JungleDesktop sends the picture to the real panel.** The app captures the virtual screen, turns the images into JPEG frames, and transfers them over USB. Windows Graphics Capture (WGC) is the recommended capture method for the tested setup; GDI is an alternative.

The display's firmware is not flashed, and its USB connection is not converted into HDMI. The app translates the software monitor's picture into the panel's USB protocol.

## Compatibility

| Hardware | Status |
| --- | --- |
| Jungle Leopard D215-NOR-FL7707N-9.16inch-hor, firmware 3.2, 1920 × 462, USB VID 33C3 / PID 7792 | Tested with an extended desktop, WGC, 270° rotation and the USB measurement below. |
| Other models or firmware | Unknown; the application rejects unmatched devices. |

Windows x64, the .NET Framework 4.x runtime, and a free USB connection to the display are required. WGC requires FFmpeg with the `gfxcapture` filter. Install it with `winget install --id Gyan.FFmpeg --exact`, reopen your terminal, and check `ffmpeg -filters | findstr gfxcapture`. Version 8.1.2 was tested. The app searches `tools\ffmpeg.exe` beside the application, the WinGet links directory, and PATH. GDI is an alternative capture method. The tested display and manufacturer application cannot use the USB device at the same time.

## Performance: three different numbers

The recommended default is now **50 paced USB frames/s**, with a separate WGC capture target of at least 60 FPS. The sender selects the newest available picture after waiting and never sends catch-up bursts. v0.1.3 uses one WGC encoder thread, a buffered JPEG reader, and a high-resolution waitable timer when available; the timer reports a fallback to sleep if unavailable. In a controlled PC-side test, median paint-to-complete-JPEG time fell from 35 to 17 ms. The operator also reported more direct response with motion remaining calm. These observations are not panel VSync or an instrumented capture-to-glass latency measurement, and do not claim to eliminate LCD pixel trails.

Windows can report the **virtual monitor at 120 Hz**. Earlier throughput tests reached **85.82 USB JPEG frames/s**, but a high write count does not prove smooth motion or physical refresh. The physical panel's actual presentation rate remains unmeasured. [Measurement notes](docs/performance.md) separate these values and document the pacing comparison.

## Quick start

1. Download the [v0.1.3 release](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v0.1.3), extract it to a permanent folder, and connect the display.
2. In PowerShell from that folder, run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Get-Dependencies.ps1`. It downloads the two pinned driver archives, verifies SHA-256 and expected signatures, and stores the extracted files under your local app data. Internet is needed for this step.
3. Run `Setup-Monitor.cmd` and accept the Windows administrator prompt. It installs the virtual display driver only if no existing installation or configuration is detected. If a reboot is requested, restart Windows.
4. Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Configure-Monitor.ps1 -Apply` to place the 1920 × 462 virtual monitor centered below the primary display at 120 Hz. Use Windows display settings to arrange it differently afterward. Running the script without `-Apply` only reports displays.
5. Launch `JungleDesktop.exe`, select the virtual screen and display, and start. Choose WGC, rotation 270°, and **USB FPS limit 50** for the tested setup. Existing saved settings are preserved, so users upgrading from an earlier 120-FPS configuration should change the limit explicitly. Minimize to the tray; exit from the window or tray to release USB. Drag a window below the primary monitor to reach the extended desktop.

Optional: run `Enable-Autostart.ps1` to add a shortcut for the **current user at sign-in**, not at machine boot. Startup can wait up to 120 seconds for the display. `Disable-Autostart.ps1` removes that shortcut. Neither script needs administrator rights.


## Troubleshooting

- **No display / install refused:** the installer deliberately refuses to overwrite an existing Virtual Display Driver device or `C:\VirtualDisplayDriver` configuration. Inspect that installation before proceeding. A failed install retains an administrator-only ownership record and install log in `%ProgramData%\JungleDesktop`; do not share the log without redacting device IDs and paths. The removal tool can clean a recorded empty or config-only partial installation, and fails closed if ownership or device evidence is incomplete.
- **No WGC capture:** check the FFmpeg executable and `ffmpeg -filters` for `gfxcapture`. Select GDI if your FFmpeg build lacks it. Protected video content can be excluded by Windows.
- **USB busy or disconnected:** exit the manufacturer app before starting JungleDesktop. If a cable or topology changes, refresh the selection and start again. Exit JungleDesktop before opening the manufacturer app.
- **Unexpected orientation or position:** use 270° for the tested unit; move the virtual monitor in Windows display settings. JPEG compression can soften small colored text.
- **Tearing or trailing:** start with the paced 50-FPS profile. Lowering only the capture limit was not enough in the reported case. The USB sender has no confirmed panel-VSync feedback, and LCD pixel response can still cause trails. The status shows a rolling two-second USB rate; zero during an unchanged desktop can be normal.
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
