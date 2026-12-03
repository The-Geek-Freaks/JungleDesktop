import io
import os
import sys
import threading

import mss
from PIL import Image

LIMIT = 90 * 1024
_permission_lock = threading.Lock()
_permission_requested = False


def check_platform(request_permission=False):
    global _permission_requested
    if sys.platform.startswith('linux') and (os.environ.get('XDG_SESSION_TYPE', '').lower() == 'wayland' or os.environ.get('WAYLAND_DISPLAY')):
        raise RuntimeError('Wayland capture is not supported. Log into an X11 session to capture the screen.')
    if sys.platform == 'darwin' and request_permission:
        import ctypes
        cg = ctypes.CDLL('/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics')
        if hasattr(cg, 'CGPreflightScreenCaptureAccess'):
            cg.CGPreflightScreenCaptureAccess.restype = ctypes.c_bool
            if not cg.CGPreflightScreenCaptureAccess():
                with _permission_lock:
                    if not _permission_requested and hasattr(cg, 'CGRequestScreenCaptureAccess'):
                        _permission_requested = True
                        cg.CGRequestScreenCaptureAccess.restype = ctypes.c_bool
                        cg.CGRequestScreenCaptureAccess()
                if not cg.CGPreflightScreenCaptureAccess():
                    raise RuntimeError('Screen Recording permission is required for JungleDesktop. Grant access in macOS Privacy & Security, then restart the app.')


def monitors():
    check_platform()
    with mss.mss() as screen:
        return [dict(m) for m in screen.monitors[1:]]


def encode(image, rotation):
    if image.size != (1920, 462):
        raise ValueError('Capture region must be exactly 1920 x 462 pixels')
    if rotation not in (90, 270): raise ValueError('Rotation must be 90 or 270')
    # PIL uses counter-clockwise angles; Windows uses clockwise angles.
    image = image.convert('RGB').rotate(-rotation, expand=True)
    for quality in range(85, 9, -5):
        output = io.BytesIO()
        image.save(output, format='JPEG', quality=quality, subsampling=2, progressive=False, optimize=False)
        data = output.getvalue()
        if len(data) <= LIMIT: return data
    raise ValueError('JPEG could not be reduced below 90 KiB')


def capture_one(screen, region, rotation):
    shot = screen.grab(region)
    return encode(Image.frombytes('RGB', shot.size, shot.rgb), rotation)

