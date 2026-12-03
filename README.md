# JungleDesktop — Jungle Leopard USB display as an extended desktop

Turn a supported Jungle Leopard USB display into extra desktop space for **Windows, Linux or macOS**. Drag a window onto the small screen to keep music, chat, or a compact tool in view while you work. JungleDesktop is open source and sends the picture locally over USB.

![Conceptual view of a desktop extended onto a narrow USB display beneath the main monitor](assets/hero.png)

*Conceptual illustration; the tested hardware may look different.*

[![Build](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/release-build.yml/badge.svg)](https://github.com/The-Geek-Freaks/JungleDesktop/actions/workflows/release-build.yml) [![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**[Download JungleDesktop 1.0.1](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v1.0.1)** · [Quick start](#quick-start) · [Compatibility and test status](#compatibility-and-test-status)

**[Get the Jungle Leopard display on Amazon.de ↗](https://www.amazon.de/dp/B0G1YBL3GQ?tag=theg08-21)** — affiliate link. As an Amazon Associate, The Geek Freaks earns from qualifying purchases. A retail listing does not guarantee the tested hardware revision; check the model and firmware below.

## From a status panel to extra screen space

![Conceptual before-and-after comparison: system statistics on a USB panel give way to a desktop application window](assets/before-after.png)

*Conceptual illustration.*

The panel stays connected over USB. Your operating system draws an extra desktop area and JungleDesktop sends its picture to the physical panel. You choose the window to put there.

![Conceptual diagram of a software monitor captured by JungleDesktop and sent as JPEG frames over USB to the physical panel](assets/how-it-works.png)

*Conceptual illustration.*

1. A **virtual display** provides an extra software screen for the operating system to draw on.
2. Arrange it in your display settings and drag a window onto that area.
3. JungleDesktop captures the selected screen, encodes JPEG frames, and transfers them to the panel over USB.

The virtual display is a software monitor, not the physical panel itself. JungleDesktop bridges the two: it does not flash the panel firmware or convert its USB connection to HDMI.

## Compatibility and test status

The tested hardware is **Jungle Leopard D215-NOR-FL7707N-9.16inch-hor**, firmware **3.2**, 1920 × 462, USB VID `33C3` / PID `7792`. Other models and firmware are unknown and unmatched devices are rejected. The manufacturer's app and JungleDesktop cannot use the same USB device simultaneously.

| Platform | Capture and virtual display | Validation |
| --- | --- | --- |
| Windows x64 | Native app; Windows Graphics Capture (WGC) or GDI. A separately installed Virtual Display Driver supplies the extra monitor. | Physical USB display, extended desktop, WGC and 270° rotation verified on the model above. |
| Linux x86_64 | X11 capture; optional RandR virtual-display helper depends on the X server and window manager. Wayland and Xwayland are unsupported. | Standalone bundle, GUI construction and real X11 capture tested in CI. Successful RandR virtual-display creation on a desktop window manager and physical USB operation remain unverified. |
| macOS arm64 / x86_64 | Screen capture requires permission; the optional helper uses a private macOS virtual-display API that may change or be unavailable. | App bundles, 1920 × 462 virtual-display creation and capture tested on macOS 15 Intel and macOS 26 Apple silicon in CI. Physical USB operation remains unverified. |

Windows can report a **120 Hz virtual monitor**; this does not establish the panel's physical refresh or presentation rate. A separate Windows test reached 85.82 completed USB JPEG writes per second, which also does not establish physical refresh. See the [measurement notes](docs/performance.md) for methods and limits. Performance results from Windows should not be assumed for Linux or macOS.

## Quick start

Download the appropriate file from the [current release](https://github.com/The-Geek-Freaks/JungleDesktop/releases/tag/v1.0.1). Connect the display and close the manufacturer's display app before starting JungleDesktop.

### Windows x64

1. Run `JungleDesktop-1.0.1-Setup.exe`. The per-user installer adds Start menu entries and offers sign-in autostart as an opt-in. The application and installer are unsigned; Windows may display a publisher warning.
2. Open the **Setup wizard** from the Start menu or the app's **Setup** button. Use its buttons to download the pinned, verified driver files, install the virtual driver with administrator approval, and configure the monitor. Configure FFmpeg explicitly using the wizard if WGC is wanted. An existing virtual driver is detected rather than overwritten.
3. Launch JungleDesktop, select the virtual screen and USB device, choose WGC and 270° rotation, and start. The tested starting point is a 50 USB-FPS limit. Arrange the virtual monitor in Windows display settings, then drag a window onto it. FFmpeg must support `gfxcapture`; GDI is an alternative.

The `JungleDesktop-1.0.1-windows-x64.zip` release is available for portable use. Optional autostart runs after the user signs in; it does not run before login.

### Linux x86_64

Extract `JungleDesktop-1.0-linux-x86_64.tar.gz` and start the bundled application from a **native X11 session**. The optional `install-linux-launcher.sh` installs a per-user desktop launcher. Select an existing suitable display, or try **Create virtual display** where the X server and window manager support it. If virtual-display creation is unavailable, the application reports the failure; an existing output or explicit capture region can still be used. The optional helper requires `xrandr` with RandR 1.5 and libX11. Grant your normal user appropriate serial-device access using your distribution's device-access rules or group (often `dialout`); do not run the desktop app as root or make the device globally writable. Log out and back in if a group change requires it.

### macOS

Open the DMG matching your Mac's architecture: `JungleDesktop-1.0-macos-arm64.dmg` for Apple silicon or `JungleDesktop-1.0-macos-x86_64.dmg` for Intel. Launch the application as your normal user and grant Screen Recording permission when macOS requests it. **Create virtual display** starts an optional helper; its virtual screen lasts while the helper is running and is released on normal application exit. The helper uses a private API and may not work on every macOS version. The macOS capture currently does not include the mouse cursor. The app uses ad-hoc signing rather than an Apple Developer ID and is not notarized, so macOS may block it; do not disable system security protections to run it.

## Troubleshooting and removal

- **Windows USB reconnect:** after a running display is unplugged, the app waits up to 120 seconds for exactly one matching USB device and verifies its in-memory device identity before resuming, including a changed COM number. Stop or Exit cancels the retry. Capture, firmware/model and identity errors require inspection instead of automatic retries.
- **No device:** check the model and firmware, USB connection and serial permissions; close the manufacturer's app and refresh the device list. Do not share device serial numbers or unredacted logs in an issue.
- **Windows setup:** the wizard checks prerequisites. Driver installation needs UAC approval; the app itself does not. WGC requires FFmpeg with `gfxcapture` (`ffmpeg -filters | findstr gfxcapture`). If unavailable, install it through the wizard or select GDI.
- **Linux:** use native X11, not Wayland or Xwayland. Virtual-display creation depends on the current graphics setup; an existing output or capture region is an alternative.
- **macOS:** check Screen Recording permission and whether macOS permits the unsigned app to open. A virtual display depends on the private API being present and supported.
- **Orientation or position:** use 270° for the tested panel and arrange the software monitor in the OS display settings. JPEG compression can soften small colored text. Protected video surfaces may not be capturable.
- **Remove:** exit JungleDesktop. On Windows, use the Start menu uninstaller for the application; the separate virtual driver can be removed with the provided `Remove-Monitor.cmd`, which checks its ownership record and unchanged configuration. The Windows driver-store package may remain. Linux and macOS bundles can be removed from their extracted or installed location; their virtual helpers stop with the app on normal exit.

## Privacy and development

Screen frames are sent locally to the USB display. JungleDesktop has no upload service and does not save screen recordings. On Windows, dependency downloads contact their publishers only when requested. See [contributing](CONTRIBUTING.md), [performance methodology](docs/performance.md), and [third-party notices](THIRD_PARTY_NOTICES.md). The project is MIT licensed; third-party components have their own licenses.
