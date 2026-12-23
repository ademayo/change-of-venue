"""Derive olive skin textures from the fair set (warm ivory with olive undertone)."""

import os
import struct
import zlib
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SKIN = os.path.join(ROOT, "assets", "characters", "skin")


def read_png(path):
    data = open(path, "rb").read()
    assert data[:8] == b"\x89PNG\r\n\x1a\n"
    pos = 8
    idat = bytearray()
    width = height = channels = 0
    while pos < len(data):
        length, tag = struct.unpack(">I4s", data[pos:pos + 8])
        chunk = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if tag == b"IHDR":
            width, height, depth, color = struct.unpack(">IIBB", chunk[:10])
            assert depth == 8 and color in (2, 6)
            channels = 3 if color == 2 else 4
        elif tag == b"IDAT":
            idat.extend(chunk)
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    out = np.zeros((height, stride), dtype=np.uint8)
    prev = np.zeros(stride, dtype=np.int32)
    offset = 0
    for y in range(height):
        kind = raw[offset]
        offset += 1
        row = np.frombuffer(raw, dtype=np.uint8, count=stride, offset=offset).astype(np.int32)
        offset += stride
        if kind == 1:
            for i in range(channels, stride):
                row[i] = (row[i] + row[i - channels]) & 255
        elif kind == 2:
            row = (row + prev) & 255
        elif kind == 3:
            for i in range(stride):
                left = row[i - channels] if i >= channels else 0
                row[i] = (row[i] + ((left + prev[i]) >> 1)) & 255
        elif kind == 4:
            for i in range(stride):
                a = row[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pred = a if pa <= pb and pa <= pc else (b if pb <= pc else c)
                row[i] = (row[i] + pred) & 255
        out[y] = row
        prev = row
    return out.reshape(height, width, channels)


def write_png(path, arr):
    height, width, channels = arr.shape
    color = 2 if channels == 3 else 6
    raw = b"".join(b"\x00" + arr[y].tobytes() for y in range(height))

    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, color, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9))
    png += chunk(b"IEND", b"")
    open(path, "wb").write(png)


def main():
    # Fair is pink-ivory; pull down red/blue and keep green so it reads warm olive.
    gain = np.array([0.96, 1.00, 0.85])
    for gender in ("male", "female"):
        src = read_png(os.path.join(SKIN, f"{gender}_fair.png"))
        rgb = src[..., :3].astype(np.float32) / 255.0
        out = np.clip(rgb * gain, 0.0, 1.0)
        out8 = (out * 255.0 + 0.5).astype(np.uint8)
        if src.shape[2] == 4:
            out8 = np.dstack([out8, src[..., 3]])
        write_png(os.path.join(SKIN, f"{gender}_olive.png"), out8)
        print(f"wrote {gender}_olive.png")


if __name__ == "__main__":
    main()
