"""Observe virtual monitor creation on a macOS runner. Never access USB.

A supported CI WindowServer is not guaranteed. The JSON preserves that
distinction; compilation/API availability and bundle tests are separate gates.
"""
import ctypes
import json
from pathlib import Path
import subprocess
import time

base = Path(__file__).resolve().parent
result = {"virtual_display_created": False, "screen_capture_permission": False,
          "capture_verified": False, "physical_usb_tested": False}
process = subprocess.Popen([str(base / "virtual-display"), "--create"], stdout=subprocess.PIPE,
                           stderr=subprocess.PIPE, text=True)
try:
    import select
    if not select.select([process.stdout], [], [], 15)[0]:
        raise RuntimeError("Virtual display readiness timed out")
    line = process.stdout.readline()
    if not line:
        raise RuntimeError(process.stderr.read(16384) or "No readiness result")
    event = json.loads(line)
    if not event.get("ready"):
        raise RuntimeError(str(event))
    result["virtual_display_created"] = True
    result["display"] = event
    cg = ctypes.CDLL('/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics')
    cg.CGPreflightScreenCaptureAccess.restype = ctypes.c_bool
    result["screen_capture_permission"] = bool(cg.CGPreflightScreenCaptureAccess())
    if result["screen_capture_permission"]:
        from jungle_desktop_portable import capture
        import mss
        region = {key: event[key] for key in ('left', 'top', 'width', 'height')}
        with mss.mss() as screen:
            jpeg = capture.capture_one(screen, region, 270)
        result["capture_verified"] = len(jpeg) > 0
        result["jpeg_bytes"] = len(jpeg)
except Exception as error:
    result["limitation"] = str(error)
finally:
    if process.poll() is None:
        process.terminate()
    try:
        process.wait(timeout=10)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=5)
        result["cleanup_forced"] = True
    result["helper_exit"] = process.returncode
    (base / 'ci-observation.json').write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(result))
