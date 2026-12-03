import json
import struct
import time

import serial
from serial.tools import list_ports

MODEL = 'D215-NOR-FL7707N-9.16inch-hor'
RESET = bytes.fromhex('ffd9ffd900000000')
END = bytes.fromhex('ffd9ffd9')


def command(key, payload=b''):
    data = b'\x55\xaa' + struct.pack('<H', len(payload) + 7) + bytes([key]) + payload
    return data + struct.pack('<H', sum(data) & 0xffff)


def envelope(jpeg):
    data = struct.pack('<I', len(jpeg)) + jpeg
    return data + struct.pack('<H', sum(data) & 0xffff)


def ports():
    return [p.device for p in list_ports.comports() if p.vid == 0x33c3 and p.pid == 0x7792]


def write_all(port, data, stop):
    offset = 0
    while offset < len(data):
        if stop.is_set():
            raise InterruptedError('Stopped')
        n = port.write(data[offset:])
        if not n:
            raise TimeoutError('Serial write made no progress')
        offset += n


def read_frame(port, stop, timeout=5):
    deadline = time.monotonic() + timeout
    def read_exact(n):
        out = bytearray()
        while len(out) < n:
            if stop.is_set():
                raise InterruptedError('Stopped')
            if time.monotonic() >= deadline:
                raise TimeoutError('Device response timed out')
            out.extend(port.read(n - len(out)))
        return bytes(out)
    prev = b''
    while True:
        c = read_exact(1)
        if prev == b'\x55' and c == b'\xaa':
            break
        prev = c
    header = b'\x55\xaa' + read_exact(2)
    length = struct.unpack('<H', header[2:])[0]
    if not 7 <= length <= 16384:
        raise ValueError('Invalid response length')
    frame = header + read_exact(length - 4)
    if sum(frame[:-2]) & 0xffff != struct.unpack('<H', frame[-2:])[0]:
        raise ValueError('Response checksum mismatch')
    if frame[4] != 6:
        raise ValueError('Unexpected response command')
    return frame[5:-2]


def validate_info(payload):
    root = json.loads(payload)
    if not isinstance(root, dict) or root.get('status', 200) != 200 or root.get('cmd') != 'info':
        raise ValueError('Invalid device info response')
    info = root.get('data')
    if not isinstance(info, dict) or info.get('model') != MODEL or str(info.get('version')) != '3.2':
        raise ValueError('Device model or firmware mismatch')
    if (info.get('width'), info.get('height')) not in ((1920, 462), (462, 1920)):
        raise ValueError('Device resolution mismatch')
    return info


def open_and_probe(name, stop):
    port = serial.Serial(name, 2000000, bytesize=8, parity='N', stopbits=1,
                         timeout=0.1, write_timeout=0.5, xonxoff=False, rtscts=False, dsrdtr=False)
    try:
        if stop.wait(.2): raise InterruptedError('Stopped')
        write_all(port, RESET, stop)
        if stop.wait(.2): raise InterruptedError('Stopped')
        write_all(port, command(6), stop)
        info = validate_info(read_frame(port, stop))
        return port, info
    except BaseException:
        port.close()
        raise
