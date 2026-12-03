# Contributing

Issues and pull requests are welcome. Describe the operating system, display model and firmware, expected behavior, and steps to reproduce. Never post serial numbers, device instance IDs, private paths, screenshots containing sensitive information, or unredacted logs. Distinguish automated tests, native capture, virtual-display creation and physical USB tests in reports.

On Windows, run `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`, then run `JungleDesktop.exe --self-test` and inspect its exit code. The portable Linux/macOS implementation and development instructions are in [portable/README.md](portable/README.md); native virtual-display helper details are in [Linux](portable/native/linux/README.md) and [macOS](portable/native/macos/README.md). A successful build or mock test does not prove operation on a physical display.

Keep changes focused, preserve third-party licenses, and describe how the change was checked. Hardware-dependent results should name the tested hardware and firmware without identifying the individual device.
