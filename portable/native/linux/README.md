# X11 virtual desktop helper

Run `python3 native/linux/jungledesktop-x11.py --create` from a native X11 session with `DISPLAY` and X authorization set. Requires `xrandr` supporting RandR 1.5 and libX11. No root, driver installation, or system configuration changes are performed. Wayland and Xwayland are unsupported.

The first stdout line is JSON. On success it contains `ready: true`, `display_id: "JungleDesktop"`, and root-window crop coordinates `left`, `top`, `width`, `height`. Keep the process alive while using the region and send SIGTERM when done; Cleanup has a ten-second total deadline. Cleanup failures or skipped restoration are reported on stderr and cause a nonzero exit status. A failed operation emits `ready: false` with an error and exits nonzero. The helper adds a uniquely named 1920x462 output-less monitor at the right edge, only when the X server permits enlarging the current framebuffer. It verifies the RandR monitor geometry and actually reads the corresponding X11 root pixels. Capture by the returned coordinates; capture libraries need not enumerate output-less monitors.

A successful capture and RandR monitor record do **not** prove that the window manager recognizes it as a separate desktop or allows moving windows there. Some servers reject framebuffer resizing, omit output-less monitors, or have a fixed maximum; in these cases this helper reports unsupported instead of claiming success. Xvfb by itself is not a test of a physical desktop or window-manager support. This method does not create a real display output.

On shutdown the helper removes only its uniquely named monitor if its geometry still matches, then restores the original framebuffer size only if output configuration and all other monitors remain unchanged. If another program changed the topology it deliberately leaves the framebuffer alone and reports that on stderr. A crash or SIGKILL cannot run cleanup. Inspect `xrandr --query` and `xrandr --listmonitors` before manually correcting a leftover; never blindly remove another application's monitor.

If the server does not support this method, use an **existing X11 output** instead: configure an already available, connected output with the desktop's normal display settings, then capture its actual geometry from `xrandr --query`. This requires an actual suitable output and is not an automatically created extra screen.

RandR monitor syntax: https://gitlab.freedesktop.org/xorg/app/xrandr/-/blob/master/xrandr.man

