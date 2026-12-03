# macOS virtual display helper

Build on macOS with Xcode command line tools (the result uses the host architecture):

```sh
clang -fobjc-arc -Wall -Wextra -O2 -framework Foundation -framework AppKit -framework CoreGraphics virtual-display.m -o virtual-display
./virtual-display --self-test
```

For a universal build use `-arch arm64 -arch x86_64` with an SDK and deployment target supporting both. `--self-test` checks class and essential selector availability without creating a display; success does not prove a WindowServer session can create one. `--create` (also the default with no arguments) creates a 1920 × 462, non-HiDPI, 60 Hz display named JungleDesktop. Once it appears in the active display list and has the expected dimensions, the process writes one JSON line to stdout with `ready`, `display_id`, `left`, `top`, `width`, and `height`. Coordinates are Core Graphics global display bounds. Errors go to stderr with nonzero exit status. Keep the process alive to retain the display; SIGTERM or SIGINT releases it and exits. Arrangement and later display changes are controlled by macOS and the user; the initial coordinates can change after the event. The helper does not set the main display or change mirroring. Arrange the display in System Settings if needed.

This relies on **private, undocumented CoreGraphics classes**, not a stable public Apple API. macOS updates or a headless/noninteractive environment can make it unavailable or prevent creation. The synthetic descriptor identifiers are project-specific values, not a claim of a registered hardware vendor. API declarations are adapted from [DeskPad's private header](https://github.com/Stengo/DeskPad/blob/main/DeskPad/CGVirtualDisplayPrivate.h), originally credited there to Khaos Tian; see `LICENSE-DeskPad.txt`. The creation sequence follows [DeskPad](https://github.com/Stengo/DeskPad/blob/main/DeskPad/Frontend/Screen/ScreenViewController.swift).

Capturing the display is separate from creating it. macOS requires the user to grant the capturing app Screen Recording access in System Settings; see [Apple's screen capture documentation](https://developer.apple.com/documentation/screencapturekit/capturing-screen-content-in-macos) and [privacy settings](https://support.apple.com/guide/mac-help/mchld6aa7d23/mac). This helper does not change permissions. A locally built executable is unsigned and not notarized; distribution may encounter Gatekeeper restrictions. Signing and notarization are separate release steps.
