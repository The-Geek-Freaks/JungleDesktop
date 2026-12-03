# Third-party notices

JungleDesktop's own code is MIT licensed. Third-party components are distributed separately and retain their own licenses.

- [Virtual Display Driver 26.12.3](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3): see `driver/LICENSE-Virtual-Display-Driver.txt`.
- [NefCon 1.21.1](https://github.com/nefarius/nefcon/releases/tag/v1.21.1): see `driver/LICENSE-nefcon.txt`.
- [FFmpeg](https://ffmpeg.org/legal.html): installed separately by the user; its build and enabled components determine its applicable license. `gfxcapture` is required for WGC.
- The USB protocol implementation was informed by [infopanel-1's protocol documentation](https://github.com/emaspa/infopanel-1/blob/all-changes/JL-PROTOCOL.md).

The two driver archives are fetched only on request, pinned by SHA-256, and checked for expected Authenticode signers. No third-party binaries are committed in this repository.
