import argparse
import json
import os
import subprocess
import sys
import threading
import time
from pathlib import Path

from PySide6.QtCore import QObject, QTimer, Signal, QLockFile, QDir, QSettings, Qt
from PySide6.QtNetwork import QLocalServer, QLocalSocket
from PySide6.QtWidgets import (QApplication, QComboBox, QFormLayout, QHBoxLayout, QLabel,
    QMainWindow, QMenu, QMessageBox, QPushButton, QSpinBox, QSystemTrayIcon, QVBoxLayout, QWidget)
from PySide6.QtGui import QIcon

from . import capture, protocol, stream, __version__


class Events(QObject):
    status = Signal(str)
    finished = Signal()
    virtual_ready = Signal(dict)


class Window(QMainWindow):
    def __init__(self, app, start=False, tray=False):
        super().__init__()
        self.app, self.stop_event, self.worker, self.helper = app, None, None, None
        self.settings = QSettings('TheGeekFreaks', 'JungleDesktop')
        self.autostart_deadline = None
        self.helper_region = None
        self.autostart_helper_attempted = False
        self.helper_stopping = False
        self.helper_stop_deadline = None
        self.events = Events()
        self.events.status.connect(self.set_status)
        self.events.finished.connect(self.finished)
        self.events.virtual_ready.connect(self.virtual_ready)
        self.setWindowTitle('JungleDesktop')
        self.resize(520, 360)
        body = QWidget(); self.setCentralWidget(body)
        layout = QVBoxLayout(body); form = QFormLayout(); layout.addLayout(form)
        self.port = QComboBox(); self.monitor = QComboBox(); self.rotation = QComboBox()
        self.rotation.addItems(['270', '90'])
        self.fps = QSpinBox(); self.fps.setRange(1, 120); self.fps.setValue(50)
        form.addRow('USB device', self.port); form.addRow('Monitor', self.monitor)
        self.coords = []
        region = QHBoxLayout()
        for name, value in [('Left', 0), ('Top', 0), ('Width', 1920), ('Height', 462)]:
            spin = QSpinBox(); spin.setRange(-100000 if name in ('Left', 'Top') else 1, 100000); spin.setValue(value)
            region.addWidget(QLabel(name)); region.addWidget(spin); self.coords.append(spin)
        form.addRow('Capture region (pixels)', region)
        form.addRow('Rotation', self.rotation); form.addRow('Target FPS', self.fps)
        row = QHBoxLayout(); layout.addLayout(row)
        for label, fn in [('Refresh', self.refresh), ('Create virtual display', self.virtual), ('Start', self.start), ('Stop', self.stop)]:
            button = QPushButton(label); button.clicked.connect(fn); row.addWidget(button)
        self.status = QLabel('Ready'); self.status.setWordWrap(True); layout.addWidget(self.status)
        self.monitor.currentIndexChanged.connect(self.select_monitor)
        self.tray = QSystemTrayIcon(self)
        icon = self.style().standardIcon(self.style().StandardPixmap.SP_ComputerIcon)
        self.setWindowIcon(icon); self.tray.setIcon(icon); self.tray.setToolTip('JungleDesktop')
        menu = QMenu(); menu.addAction('Show', self.showNormal); menu.addAction('Start', self.start); menu.addAction('Stop', self.stop); menu.addAction('Quit', self.quit_app)
        self.tray.setContextMenu(menu); self.tray.activated.connect(lambda reason: self.showNormal() if reason == QSystemTrayIcon.ActivationReason.Trigger else None)
        if QSystemTrayIcon.isSystemTrayAvailable(): self.tray.show()
        self.refresh()
        self.restore_selection()
        if start:
            self.autostart_deadline = time.monotonic() + 120
            QTimer.singleShot(0, self.try_autostart)
        if not tray or not self.tray.isVisible(): self.show()

    def set_status(self, message): self.status.setText(message); self.tray.setToolTip('JungleDesktop: ' + message[:100])
    def refresh(self):
        self.port.clear(); self.port.addItems(protocol.ports())
        self.monitor.clear()
        try:
            found = capture.monitors()
            for i, m in enumerate(found): self.monitor.addItem(f"{i + 1}: {m['width']} x {m['height']} at {m['left']}, {m['top']}", m)
            matches = [i for i, m in enumerate(found) if (m['width'], m['height']) == (1920, 462)]
            if len(matches) == 1: self.monitor.setCurrentIndex(matches[0]); self.select_monitor(matches[0])
            elif len(matches) > 1: self.monitor.setCurrentIndex(-1); self.set_status('Multiple matching monitors: select one explicitly.')
            elif found:
                self.monitor.setCurrentIndex(-1)
                self.set_status('Select a monitor and set an explicit 1920 x 462 crop region.')
            else: self.set_status('No monitors found.')
        except Exception as exc: self.set_status('Capture unavailable: ' + str(exc))
        if self.helper_region and self.helper and self.helper.poll() is None:
            self.monitor.addItem('Virtual display (helper)', self.helper_region)
            self.monitor.setItemData(self.monitor.count() - 1, 'helper', Qt.ItemDataRole.UserRole + 1)
        if self.port.count() > 1: self.port.setCurrentIndex(-1); self.set_status('Multiple devices found: select one explicitly.')

    def saved_selection(self):
        raw = self.settings.value('selection', '')
        try:
            value = json.loads(raw)
            if not isinstance(value, dict): return None
            return value
        except (ValueError, TypeError): return None

    def restore_selection(self):
        saved = self.saved_selection()
        if not saved: return False
        port_index = self.port.findText(saved.get('port', ''))
        helper_selection = saved.get('kind') == 'helper'
        if helper_selection:
            matches = [i for i in range(self.monitor.count()) if self.monitor.itemData(i, Qt.ItemDataRole.UserRole + 1) == 'helper']
        else:
            matches = [i for i in range(self.monitor.count()) if self.monitor.itemData(i) == saved.get('monitor') and self.monitor.itemData(i, Qt.ItemDataRole.UserRole + 1) != 'helper']
        if port_index < 0 or len(matches) != 1: return False
        self.port.setCurrentIndex(port_index)
        self.monitor.setCurrentIndex(matches[0])
        try:
            values = saved['region']
            if helper_selection:
                current = self.monitor.currentData()
                values = [current['left'], current['top'], 1920, 462]
            if len(values) != 4 or any(not isinstance(x, int) for x in values): return False
            for widget, value in zip(self.coords, values): widget.setValue(value)
            rotation = str(saved['rotation'])
            if rotation not in ('90', '270'): return False
            rate = int(saved['fps'])
            if not 1 <= rate <= 120: return False
            self.rotation.setCurrentText(rotation); self.fps.setValue(rate)
            return True
        except (KeyError, TypeError, ValueError): return False

    def try_autostart(self):
        if self.autostart_deadline is None: return
        if not self.saved_selection():
            self.set_status('Autostart requires a previously saved selection.'); return
        saved = self.saved_selection()
        if saved.get('kind') == 'helper' and not self.autostart_helper_attempted:
            self.autostart_helper_attempted = True
            self.virtual()
        self.refresh()
        if self.restore_selection():
            self.autostart_deadline = None
            self.start()
        elif time.monotonic() < self.autostart_deadline:
            self.set_status('Waiting for the saved device and monitor (up to 120 seconds)...')
            QTimer.singleShot(2000, self.try_autostart)
        else:
            self.autostart_deadline = None
            self.set_status('Autostart timed out waiting for the saved device and monitor.')

    def select_monitor(self, index):
        m = self.monitor.itemData(index)
        if m:
            for spin, value in zip(self.coords, (m['left'], m['top'], 1920, 462)): spin.setValue(value)

    def virtual(self):
        if self.helper and self.helper.poll() is None: self.set_status('Virtual display helper already running.'); return
        base = Path(getattr(sys, '_MEIPASS', Path(__file__).resolve().parents[2])) / 'native'
        path = base / ('macos/virtual-display' if sys.platform == 'darwin' else 'linux/jungledesktop-x11.py')
        if not path.exists(): self.set_status('Virtual display helper is not included in this build. Select an existing monitor or crop.'); return
        cmd = [str(path), '--create'] if sys.platform == 'darwin' else [sys.executable if not getattr(sys, 'frozen', False) else 'python3', str(path), '--create']
        try:
            self.helper = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
            # Helper startup and its output are read off the UI thread.
            def read():
                try:
                    line = self.helper.stdout.readline()
                    if not line:
                        detail = self.helper.stderr.read().strip()
                        raise RuntimeError(detail or 'Helper exited without a result')
                    result = json.loads(line)
                    if not result.get('ready', True): raise RuntimeError(result.get('error', 'Helper failed'))
                    self.events.virtual_ready.emit(result)
                except Exception as exc: self.events.status.emit('Virtual display failed: ' + str(exc))
            threading.Thread(target=read, daemon=True).start()
        except Exception as exc: self.set_status('Virtual display failed: ' + str(exc))

    def virtual_ready(self, result):
        self.refresh()
        try:
            region = {key: int(result[key]) for key in ('left', 'top', 'width', 'height')}
            if (region['width'], region['height']) != (1920, 462):
                raise ValueError('Helper returned an unexpected display size')
            self.helper_region = region
            self.monitor.addItem('Virtual display (helper)', region)
            self.monitor.setItemData(self.monitor.count() - 1, 'helper', Qt.ItemDataRole.UserRole + 1)
            self.monitor.setCurrentIndex(self.monitor.count() - 1)
            self.set_status('Virtual display ready. Select Start to stream.')
        except (KeyError, TypeError, ValueError) as exc:
            self.set_status('Virtual display created; select its monitor manually: ' + str(exc))

    def start(self):
        if self.worker and self.worker.is_alive(): return
        if not self.port.currentText(): self.set_status('No device selected. Connect the matching USB device and refresh.'); return
        if self.monitor.currentIndex() < 0: self.set_status('Select a monitor first.'); return
        left, top, width, height = (s.value() for s in self.coords)
        if (width, height) != (1920, 462): self.set_status('Region must be exactly 1920 x 462 pixels.'); return
        m = self.monitor.currentData()
        if left < m['left'] or top < m['top'] or left + width > m['left'] + m['width'] or top + height > m['top'] + m['height']:
            self.set_status('Region must fit inside the selected monitor.'); return
        self.autostart_deadline = None
        self.settings.setValue('selection', json.dumps({'port': self.port.currentText(), 'monitor': m,
            'kind': 'helper' if self.monitor.currentData(Qt.ItemDataRole.UserRole + 1) == 'helper' else 'monitor',
            'region': [left, top, width, height], 'rotation': int(self.rotation.currentText()), 'fps': self.fps.value()}))
        self.settings.sync()
        self.stop_event = threading.Event()
        args = (self.port.currentText(), dict(left=left, top=top, width=width, height=height), int(self.rotation.currentText()), self.fps.value(), self.stop_event, self.events.status.emit)
        def run():
            try: stream.run_stream(*args)
            except InterruptedError: pass
            except Exception as exc: self.events.status.emit('Error: ' + str(exc))
            finally: self.events.finished.emit()
        self.worker = threading.Thread(target=run, daemon=True); self.worker.start(); self.set_status('Connecting...')

    def stop(self):
        self.autostart_deadline = None
        if self.stop_event: self.stop_event.set(); self.set_status('Stopping...')
    def finished(self):
        if not self.status.text().startswith(('Error:', 'Stop marker failed:')): self.set_status('Stopped')
    def closeEvent(self, event):
        if self.tray.isVisible(): self.hide(); event.ignore()
        else: self.quit_app(); event.accept()
    def quit_app(self):
        self.stop()
        if self.worker and self.worker.is_alive():
            QTimer.singleShot(100, self.quit_app); return
        if self.helper and self.helper.poll() is None:
            if not self.helper_stopping:
                self.helper.terminate()
                self.helper_stopping = True
                self.helper_stop_deadline = time.monotonic() + 45
            if time.monotonic() > self.helper_stop_deadline:
                self.set_status('Waiting for virtual display cleanup; see helper instructions if it does not finish.')
                self.showNormal()
            else:
                self.set_status('Waiting for virtual display cleanup...')
            QTimer.singleShot(200, self.quit_app); return
        if self.helper and self.helper.returncode not in (0, None):
            detail = self.helper.stderr.read().strip()
            QMessageBox.warning(self, 'Virtual display cleanup incomplete',
                'The helper could not confirm cleanup. Display topology may have been preserved. '
                'Inspect the display arrangement and follow the helper recovery instructions.\n\n' +
                (detail or f'Helper exited with code {self.helper.returncode}.'))
        self.tray.hide(); self.app.quit()


def main():
    parser = argparse.ArgumentParser(description='JungleDesktop portable bridge')
    parser.add_argument('--version', action='version', version=__version__)
    for flag in ('self-test', 'list-monitors', 'probe', 'autostart', 'tray', 'capture-smoke', 'gui-smoke'): parser.add_argument('--' + flag, action='store_true')
    args = parser.parse_args()
    if args.self_test:
        assert protocol.command(0x11).hex() == '55aa0700111701'
        assert protocol.envelope(bytes.fromhex('ffd8ffd9')).hex() == '04000000ffd8ffd9b303'
        from PIL import Image
        data = capture.encode(Image.new('RGB', (1920, 462)), 270)
        assert Image.open(__import__('io').BytesIO(data)).size == (462, 1920)
        print('PASS: protocol vectors and JPEG dimensions'); return 0
    if args.list_monitors: print(json.dumps(capture.monitors())); return 0
    if args.capture_smoke:
        import mss
        capture.check_platform(request_permission=True)
        found = [m for m in capture.monitors() if (m['width'], m['height']) == (1920, 462)]
        if len(found) != 1: raise RuntimeError('Capture smoke requires exactly one 1920 x 462 monitor')
        with mss.mss() as screen: data = capture.capture_one(screen, found[0], 270)
        print(json.dumps({'jpeg_bytes': len(data), 'width': 462, 'height': 1920})); return 0
    if args.probe:
        devices = protocol.ports()
        if len(devices) != 1: raise RuntimeError(f'Expected exactly one matching USB device, found {len(devices)}')
        p, info = protocol.open_and_probe(devices[0], threading.Event()); p.close(); print(json.dumps(info)); return 0
    app = QApplication(sys.argv[:1]); app.setQuitOnLastWindowClosed(False)
    if args.gui_smoke:
        window = Window(app)
        app.processEvents()
        assert window.windowTitle() == 'JungleDesktop' and window.isVisible()
        assert window.port is not None and window.monitor is not None
        window.tray.hide(); window.deleteLater(); app.processEvents()
        print('PASS: GUI created and rendered'); return 0
    name = 'jungle-desktop-' + str(os.getuid() if hasattr(os, 'getuid') else os.environ.get('USERNAME', 'user'))
    socket = QLocalSocket(); socket.connectToServer(name)
    if socket.waitForConnected(300): socket.write(b'show'); socket.flush(); socket.waitForBytesWritten(300); socket.disconnectFromServer(); return 0
    lock = QLockFile(QDir.tempPath() + '/' + name + '.lock')
    if not lock.tryLock(0):
        raise RuntimeError('Another JungleDesktop instance is starting or running.')
    # The lock proves no live owner can be using a stale socket with this name.
    QLocalServer.removeServer(name)
    server = QLocalServer()
    if not server.listen(name):
        raise RuntimeError('Could not establish single-instance server: ' + server.errorString())
    window = Window(app, args.autostart, args.tray)
    def incoming():
        client = server.nextPendingConnection()
        if client: client.disconnectFromServer()
        window.showNormal(); window.raise_(); window.activateWindow()
    server.newConnection.connect(incoming)
    return app.exec()


if __name__ == '__main__':
    try: sys.exit(main())
    except Exception as exc: print('Error: ' + str(exc), file=sys.stderr); sys.exit(1)
