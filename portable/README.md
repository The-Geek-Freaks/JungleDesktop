# JungleDesktop portable bridge

Linux X11 and macOS bridge for the 1920 × 462 JungleDesktop USB display. Windows continues to use the native application in the repository root. Python 3.11 is used for development and release builds.

## Run from source

Install Python 3.11 and [uv](https://docs.astral.sh/uv/), then run:

```sh
cd portable
uv sync --locked
uv run python -m jungle_desktop_portable
```

Connect the device and select its USB port and monitor. One exact 1920 × 462 monitor is selected automatically; otherwise select a monitor and specify a 1920 × 462 region within it. Choose clockwise rotation 270 or 90 and a target frame rate. Start validates the device model, resolution and firmware before sending images. Stop ends the stream. Closing the window hides it in the tray when a system tray is available; use Quit in the tray menu to exit.

Linux requires an X11 session; native Wayland capture is unsupported. USB serial port access may require membership in the distribution's serial-device group and a new login. macOS requires Screen Recording permission for this application; grant it in Privacy & Security and restart the app. No permission is changed automatically.

`Create virtual display` uses the packaged platform helper if available; support depends on OS and graphics configuration. The helper is stopped when the app exits. Existing displays and explicit crops remain available when virtual display creation is unsupported. On Linux the helper operates on the current X11 session.

## Diagnostics and release build

```sh
uv run python -m jungle_desktop_portable --version
uv run python -m jungle_desktop_portable --gui-smoke
uv run python -m jungle_desktop_portable --self-test
uv run python -m jungle_desktop_portable --list-monitors
uv run python -m jungle_desktop_portable --capture-smoke
uv run python -m jungle_desktop_portable --probe
uv run pytest -q
uv run pyinstaller JungleDesktop.spec --noconfirm
```

`--capture-smoke` requires one exact-size display, captures once in memory and prints JPEG metadata; it never writes the image. `--probe` opens exactly one matching USB device and validates its info; it sends the protocol reset and info query but does not stream or change settings. `--autostart` waits up to 120 seconds for the previously saved device and monitor and never chooses a different one; `--tray` starts hidden when a tray exists. No persistent operating-system autostart entry is installed. PyInstaller produces a one-folder bundle in `dist/JungleDesktop`; build separately on each target OS and architecture. Virtual-display native helpers must be built and placed in `native` before packaging.

The bridge uses 2 Mbaud 8N1 with no handshake. Each JPEG is baseline RGB, 4:2:0 and at most 90 KiB; the producer retains only the latest frame. Frame rate is a target, not a guarantee. A physical-device test and actual Linux/macOS capture and helper validation are required before asserting hardware or platform compatibility.

The selected device, monitor geometry, crop, rotation and frame rate are stored in per-user Qt settings when streaming starts. On Linux, run `sh _internal/install-linux-launcher.sh` from the unpacked Linux bundle to install a per-user application menu entry; it does not install a system autostart entry. The portable distribution includes third-party notices in `licenses/`.

Linux capture requests the X11 cursor (subject to XFixes availability). The MSS macOS backend does not include the cursor.
