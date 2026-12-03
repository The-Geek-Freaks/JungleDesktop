#!/usr/bin/env python3
"""Create a temporary, output-less RandR monitor on an X11 root window."""
import ctypes
import ctypes.util
import json
import os
import re
import signal
import subprocess
import sys
import time
import uuid

WIDTH, HEIGHT = 1920, 462
cleanup_deadline = None
SCREEN = re.compile(r'^Screen \d+: minimum (\d+) x (\d+), current (\d+) x (\d+), maximum (\d+) x (\d+)', re.M)
MONITOR = re.compile(r'^\s*\d+:\s+(\S+)\s+(\d+)/(\d+)x(\d+)/(\d+)\+(-?\d+)\+(-?\d+)(?:\s+.*)?\s*$', re.M)


def run(*args):
    timeout = 10 if cleanup_deadline is None else cleanup_deadline - time.monotonic()
    if timeout <= 0:
        raise RuntimeError('Cleanup deadline exceeded')
    p = subprocess.run(['xrandr', *args], text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout)
    if p.returncode:
        raise RuntimeError('xrandr ' + ' '.join(args) + ': ' + (p.stderr.strip() or 'failed'))
    return p.stdout


def parse_query(query):
    m = SCREEN.search(query)
    if not m:
        raise RuntimeError('Cannot parse xrandr screen dimensions')
    nums = tuple(map(int, m.groups()))
    # All output/mode lines must stay identical before a size restore.
    return nums, '\n'.join(query.splitlines()[1:])


def parse_monitors(data):
    lines = data.splitlines()
    if not lines or not re.fullmatch(r'Monitors: \d+', lines[0].strip()):
        raise RuntimeError('Cannot parse xrandr monitor list')
    result = {}
    for line in lines[1:]:
        m = MONITOR.fullmatch(line)
        if not m:
            raise RuntimeError('Cannot parse xrandr monitor: ' + line)
        name = m.group(1).lstrip('+*')
        w, mw, h, mh, x, y = map(int, m.groups()[1:])
        if name in result:
            raise RuntimeError('Duplicate monitor name')
        result[name] = (w, mw, h, mh, x, y)
    if len(result) != int(lines[0].split(':')[1]):
        raise RuntimeError('Monitor count mismatch')
    return result


def root_capture(x, y, width, height):
    libname = ctypes.util.find_library('X11')
    if not libname:
        raise RuntimeError('libX11 is unavailable')
    lib = ctypes.CDLL(libname)
    lib.XOpenDisplay.argtypes = [ctypes.c_char_p]; lib.XOpenDisplay.restype = ctypes.c_void_p
    lib.XDefaultRootWindow.argtypes = [ctypes.c_void_p]; lib.XDefaultRootWindow.restype = ctypes.c_ulong
    lib.XGetGeometry.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.POINTER(ctypes.c_ulong), ctypes.POINTER(ctypes.c_int), ctypes.POINTER(ctypes.c_int), ctypes.POINTER(ctypes.c_uint), ctypes.POINTER(ctypes.c_uint), ctypes.POINTER(ctypes.c_uint), ctypes.POINTER(ctypes.c_uint)]
    lib.XGetImage.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_int, ctypes.c_uint, ctypes.c_uint, ctypes.c_ulong, ctypes.c_int]; lib.XGetImage.restype = ctypes.c_void_p
    lib.XDestroyImage.argtypes = [ctypes.c_void_p]; lib.XCloseDisplay.argtypes = [ctypes.c_void_p]
    d = lib.XOpenDisplay(None)
    if not d:
        raise RuntimeError('Cannot open DISPLAY with X11')
    try:
        root = lib.XDefaultRootWindow(d)
        root_return = ctypes.c_ulong(); gx = ctypes.c_int(); gy = ctypes.c_int()
        gw = ctypes.c_uint(); gh = ctypes.c_uint(); border = ctypes.c_uint(); depth = ctypes.c_uint()
        if not lib.XGetGeometry(d, root, ctypes.byref(root_return), ctypes.byref(gx), ctypes.byref(gy), ctypes.byref(gw), ctypes.byref(gh), ctypes.byref(border), ctypes.byref(depth)):
            raise RuntimeError('Cannot query X11 root bounds')
        if x < 0 or y < 0 or x + width > gw.value or y + height > gh.value:
            raise RuntimeError('New region exceeds X11 root bounds')
        image = lib.XGetImage(d, root, x, y, width, height, ctypes.c_ulong(-1).value, 2)
        if not image:
            raise RuntimeError('X11 root capture failed')
        lib.XDestroyImage(image)
    finally:
        lib.XCloseDisplay(d)


def main():
    if sys.argv[1:] != ['--create']:
        print(json.dumps({'ready': False, 'error': 'Usage: jungledesktop-x11.py --create'}), flush=True)
        return 2
    name = 'JungleDesktop_' + uuid.uuid4().hex
    original = None
    old_monitors = None
    original_outputs = None
    expanded = None
    stop = False
    def request_stop(_sig, _frame):
        nonlocal stop
        stop = True
    signal.signal(signal.SIGTERM, request_stop)
    signal.signal(signal.SIGINT, request_stop)
    try:
        if not os.environ.get('DISPLAY'):
            raise RuntimeError('DISPLAY is unset; an X11 session is required')
        if os.environ.get('WAYLAND_DISPLAY') or os.environ.get('XDG_SESSION_TYPE', '').lower() == 'wayland':
            raise RuntimeError('Wayland/Xwayland is unsupported; use a native X11 session')
        original, original_outputs = parse_query(run('--query'))
        old_monitors = parse_monitors(run('--listmonitors'))
        _, _, old_w, old_h, max_w, max_h = original
        if old_h < HEIGHT or max_w < old_w + WIDTH or max_h < old_h:
            raise RuntimeError('X11 framebuffer maximum or height is insufficient for 1920x462')
        if name in old_monitors:
            raise RuntimeError('Generated monitor name already exists')
        expanded = (old_w + WIDTH, old_h)
        run('--fb', '%dx%d' % expanded)
        run('--setmonitor', name, '%d/508x%d/122+%d+0' % (WIDTH, HEIGHT, old_w), 'none')
        current, _ = parse_query(run('--query'))
        monitors = parse_monitors(run('--listmonitors'))
        if current[2:4] != expanded or monitors.get(name) != (WIDTH, 508, HEIGHT, 122, old_w, 0):
            raise RuntimeError('X server did not expose the requested monitor and framebuffer')
        if {k:v for k,v in monitors.items() if k != name} != old_monitors:
            raise RuntimeError('Existing monitor topology changed during creation')
        root_capture(old_w, 0, WIDTH, HEIGHT)
        if stop:
            raise RuntimeError('Creation interrupted')
        print(json.dumps({'ready': True, 'display_id': 'JungleDesktop', 'left': old_w, 'top': 0, 'width': WIDTH, 'height': HEIGHT}), flush=True)
        while not stop:
            time.sleep(0.2)
        return 0
    except (OSError, RuntimeError, subprocess.SubprocessError) as e:
        print(json.dumps({'ready': False, 'error': str(e)}), flush=True)
        return 1
    finally:
        global cleanup_deadline
        cleanup_failed = False
        if original is not None and expanded is not None:
            cleanup_deadline = time.monotonic() + 10
            try:
                monitors = parse_monitors(run('--listmonitors'))
                own = monitors.get(name)
                expected = (WIDTH, 508, HEIGHT, 122, original[2], 0)
                # Never remove a monitor that no longer has the exact geometry we created.
                if own == expected:
                    run('--delmonitor', name)
                elif own is not None:
                    cleanup_failed = True
                    print('Cleanup skipped: own monitor was modified', file=sys.stderr, flush=True)
                current, outputs = parse_query(run('--query'))
                monitors = parse_monitors(run('--listmonitors'))
                if current[2:4] == expanded and outputs == original_outputs and monitors == old_monitors:
                    run('--fb', '%dx%d' % (original[2], original[3]))
                elif current[2:4] != original[2:4]:
                    cleanup_failed = True
                    print('Cleanup skipped framebuffer restore: topology changed', file=sys.stderr, flush=True)
            except (OSError, RuntimeError, subprocess.SubprocessError) as e:
                cleanup_failed = True
                print('Cleanup failed: ' + str(e), file=sys.stderr, flush=True)
            finally:
                cleanup_deadline = None
        if cleanup_failed and sys.exc_info()[0] is None:
            return 1


if __name__ == '__main__':
    sys.exit(main())


