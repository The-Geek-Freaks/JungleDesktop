# Third-party notices

JungleDesktop's own code is MIT licensed. Third-party components retain their own licenses; distribution bundles may contain third-party binaries and their applicable notices.

- [Virtual Display Driver 26.12.3](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3) and [NefCon 1.21.1](https://github.com/nefarius/nefcon/releases/tag/v1.21.1): see the corresponding license files under `driver/`. On Windows their pinned archives are fetched on request and checked by SHA-256 and expected Authenticode signer.
- [FFmpeg](https://ffmpeg.org/legal.html): installed separately by the user for Windows WGC; the selected build and enabled components determine its applicable license.
- The Linux/macOS bridge uses [PySide6 and Qt](https://doc.qt.io/qtforpython-6/), [python-mss](https://github.com/BoboTiG/python-mss), [Pillow](https://python-pillow.org/) and [pySerial](https://github.com/pyserial/pyserial); see their respective distributions for license terms and bundled notices.
- The macOS virtual-display helper draws on [DeskPad](https://github.com/Stengo/DeskPad); its MIT license is in `portable/native/macos/LICENSE-DeskPad.txt`.
- The USB protocol implementation was informed by [infopanel-1's protocol documentation](https://github.com/emaspa/infopanel-1/blob/all-changes/JL-PROTOCOL.md).
