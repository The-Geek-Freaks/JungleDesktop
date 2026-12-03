import io
import threading

import pytest
from PIL import Image

from jungle_desktop_portable import capture, protocol, stream


class Fragmented:
    def __init__(self, data): self.data = bytearray(data)
    def read(self, n):
        if not self.data: return b''
        return bytes([self.data.pop(0)])


def test_framed_fragmented_and_corrupt():
    frame = protocol.command(6, b'{"cmd":"info"}')
    assert protocol.read_frame(Fragmented(b'noise' + frame), threading.Event()) == b'{"cmd":"info"}'
    bad = bytearray(frame); bad[-1] ^= 1
    with pytest.raises(ValueError, match='checksum'): protocol.read_frame(Fragmented(bad), threading.Event())


def test_identity_and_vectors():
    assert protocol.command(17).hex() == '55aa0700111701'
    assert protocol.envelope(bytes.fromhex('ffd8ffd9')).hex() == '04000000ffd8ffd9b303'
    good = b'{"cmd":"info","data":{"model":"D215-NOR-FL7707N-9.16inch-hor","version":"3.2","width":1920,"height":462}}'
    assert protocol.validate_info(good)['width'] == 1920
    with pytest.raises(ValueError): protocol.validate_info(good.replace(b'3.2', b'3.3'))
    with pytest.raises(ValueError): protocol.validate_info(good.replace(b'"data":', b'"other":'))


def test_jpeg_and_rotation():
    im = Image.new('RGB', (1920, 462), 'black')
    for x in range(150):
        for y in range(150): im.putpixel((x, y), (255, 0, 0))
    for angle, position in [(270, (20, 1890)), (90, (440, 20))]:
        data = capture.encode(im, angle)
        decoded = Image.open(io.BytesIO(data))
        assert decoded.size == (462, 1920) and len(data) <= capture.LIMIT
        assert decoded.getpixel(position)[0] > 200
        assert decoded.layer[0][1:3] == (2, 2)
    with pytest.raises(ValueError): capture.encode(Image.new('RGB', (2, 2)), 270)


def test_latest_slot_replaces_old():
    slot = stream.Latest(); slot.put(b'old'); slot.put(b'new')
    assert slot.take(0) == b'new'
    assert slot.take(0) is None


def test_pacing_never_catches_up(monkeypatch):
    clock = [10.0]
    monkeypatch.setattr(stream.time, 'monotonic', lambda: clock[0])
    waits = []
    class Stop:
        def wait(self, duration): waits.append(duration); clock[0] += duration
    pacer = stream.Pacer(50); pacer.sent(); clock[0] += .005; pacer.wait(Stop())
    assert waits[-1] == pytest.approx(.015)
    pacer.sent(); clock[0] += 1; pacer.wait(Stop()); pacer.sent(); pacer.wait(Stop())
    assert waits[-1] == pytest.approx(.02)


def test_partial_writes():
    class Partial:
        data = b''
        def write(self, data): self.data += data[:2]; return min(2, len(data))
    p = Partial(); protocol.write_all(p, b'abcdef', threading.Event()); assert p.data == b'abcdef'

def test_saved_helper_restores_new_geometry(monkeypatch):
    import json
    import os
    os.environ.setdefault('QT_QPA_PLATFORM', 'offscreen')
    from PySide6.QtCore import Qt
    from PySide6.QtWidgets import QApplication
    from jungle_desktop_portable import __main__ as ui
    app = QApplication.instance() or QApplication([])
    class Settings:
        def __init__(self): self.values = {}
        def setValue(self, key, value): self.values[key] = value
        def value(self, key, default=''): return self.values.get(key, default)
        def sync(self): pass
    settings = Settings()
    monkeypatch.setattr(ui, 'QSettings', lambda *args: settings)
    monkeypatch.setattr(ui.protocol, 'ports', lambda: ['/dev/test'])
    monkeypatch.setattr(ui.capture, 'monitors', lambda: [{'left': 0, 'top': 0, 'width': 1920, 'height': 1080}])
    saved = {'port': '/dev/test', 'kind': 'helper', 'monitor': {'left': 1920, 'top': 0, 'width': 1920, 'height': 462},
             'region': [1920, 0, 1920, 462], 'rotation': 270, 'fps': 50}
    settings.setValue('selection', json.dumps(saved))
    w = ui.Window(app)
    class Helper:
        def poll(self): return None
    w.helper = Helper()
    w.helper_region = {'left': 3000, 'top': 100, 'width': 1920, 'height': 462}
    w.refresh()
    assert w.restore_selection()
    assert w.monitor.currentData(Qt.ItemDataRole.UserRole + 1) == 'helper'
    assert [spin.value() for spin in w.coords] == [3000, 100, 1920, 462]
    w.tray.hide(); w.deleteLater(); app.processEvents()
