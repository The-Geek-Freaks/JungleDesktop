import collections
import threading
import sys
import time

import mss

from . import capture, protocol


class Latest:
    def __init__(self):
        self.condition = threading.Condition()
        self.value = None
        self.error = None

    def put(self, value):
        with self.condition:
            self.value = value
            self.condition.notify()

    def take(self, timeout):
        with self.condition:
            if self.value is None and self.error is None:
                self.condition.wait(timeout)
            if self.error: raise self.error
            value, self.value = self.value, None
            return value

    def fail(self, error):
        with self.condition:
            self.error = error
            self.condition.notify_all()


class Pacer:
    def __init__(self, fps):
        self.interval = 1 / fps
        self.last = None

    def wait(self, stop):
        if self.last is not None:
            stop.wait(max(0, self.last + self.interval - time.monotonic()))

    def sent(self):
        self.last = time.monotonic()


def run_stream(port_name, region, rotation, fps, stop, report):
    port = None
    capture_thread = None
    latest = Latest()
    live = False
    cursor_note = ['; macOS cursor not captured' if sys.platform == 'darwin' else '']
    try:
        capture.check_platform(request_permission=True)
        port, info = protocol.open_and_probe(port_name, stop)
        report('Validated ' + info['model'] + ' firmware ' + str(info['version']))
        def produce():
            try:
                options = {'with_cursor': True} if sys.platform.startswith('linux') else {}
                with mss.mss(**options) as screen:
                    capture_pacer = Pacer(max(fps, 60))
                    if sys.platform.startswith('linux') and not screen.with_cursor:
                        cursor_note[0] = '; X11 cursor capture unavailable'
                    while not stop.is_set():
                        capture_pacer.wait(stop)
                        if stop.is_set(): break
                        capture_pacer.sent()
                        latest.put(capture.capture_one(screen, region, rotation))
            except Exception as exc:
                latest.fail(exc)
        capture_thread = threading.Thread(target=produce, daemon=True)
        capture_thread.start()
        protocol.write_all(port, protocol.command(0x11), stop)
        live = True
        last_ping = time.monotonic()
        ticks = collections.deque()
        last_report = 0.0
        pacer = Pacer(fps)
        while not stop.is_set():
            pacer.wait(stop)
            if stop.is_set(): break
            frame = latest.take(.1)
            now = time.monotonic()
            if now - last_ping >= 1.5:
                protocol.write_all(port, protocol.command(0x11), stop)
                last_ping = time.monotonic()
            if frame is None: continue
            if stop.is_set(): break
            pacer.sent()
            protocol.write_all(port, protocol.envelope(frame), stop)
            now = time.monotonic()
            ticks.append(now)
            while ticks and ticks[0] < now - 2: ticks.popleft()
            if now - last_report >= .5:
                report(f'Streaming: {len(ticks) / 2:.1f} FPS (rolling 2 s)' + cursor_note[0])
                last_report = now
    finally:
        stop.set()
        if capture_thread: capture_thread.join(timeout=2)
        if port:
            if live:
                try:
                    # Stop marker is the only requested end-of-stream operation.
                    protocol.write_all(port, protocol.END, threading.Event())
                except Exception as exc:
                    report('Stop marker failed: ' + str(exc))
            port.close()
