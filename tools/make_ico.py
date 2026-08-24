#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Pure-python PNG decoder/encoder (8-bit RGBA/RGB, non-interlaced) used to
produce a crisp multi-size Windows .ico from the generated logo - no PIL
required. Box-average downscaling keeps edges smooth.
"""
import struct
import sys
import zlib
from pathlib import Path


def decode_png(data):
    assert data[:8] == b"\x89PNG\r\n\x1a\n", "not png"
    pos = 8
    width = height = 0
    bit_depth = color_type = 0
    interlace = 0
    idat = bytearray()
    palette = b""
    while pos < len(data):
        length, ctype = struct.unpack(">I4s", data[pos:pos + 8])
        chunk = data[pos + 8:pos + 8 + length]
        if ctype == b"IHDR":
            width, height, bit_depth, color_type, comp, filt, interlace = struct.unpack(">IIBBBBB", chunk)
        elif ctype == b"PLTE":
            palette = chunk
        elif ctype == b"IDAT":
            idat.extend(chunk)
        elif ctype == b"IEND":
            break
        pos += 12 + length
    if bit_depth != 8 or interlace != 0:
        raise ValueError("unsupported png (depth=%d interlace=%d)" % (bit_depth, interlace))

    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color_type]
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    px = bytearray(height * stride)

    prev = bytearray(stride)
    ptr = 0
    for y in range(height):
        f = raw[ptr]; ptr += 1
        line = bytearray(raw[ptr:ptr + stride]); ptr += stride
        if f == 1:  # Sub
            for i in range(channels, stride):
                line[i] = (line[i] + line[i - channels]) & 0xFF
        elif f == 2:  # Up
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 0xFF
        elif f == 3:  # Average
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                line[i] = (line[i] + ((left + prev[i]) >> 1)) & 0xFF
        elif f == 4:  # Paeth
            for i in range(stride):
                a = line[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                pp = a + b - c
                pa, pb, pc = abs(pp - a), abs(pp - b), abs(pp - c)
                pred = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pred) & 0xFF
        px[y * stride:(y + 1) * stride] = line
        prev = line

    def get_rgba(x, y):
        o = y * stride + x * channels
        if color_type == 6:
            return px[o], px[o + 1], px[o + 2], px[o + 3]
        if color_type == 2:
            return px[o], px[o + 1], px[o + 2], 255
        if color_type == 3:
            i = px[o] * 3
            return palette[i], palette[i + 1], palette[i + 2], 255
        if color_type == 0:
            v = px[o]
            return v, v, v, 255
        if color_type == 4:
            v = px[o]
            return v, v, v, px[o + 1]
        return 0, 0, 0, 255

    return width, height, get_rgba


def encode_png(width, height, rgba_rows):
    raw = bytearray()
    for row in rgba_rows:
        raw.append(0)  # filter none
        raw.extend(row)
    comp = zlib.compress(bytes(raw), 9)

    def chunk(ctype, payload):
        c = ctype + payload
        return struct.pack(">I", len(payload)) + c + struct.pack(">I", zlib.crc32(c) & 0xFFFFFFFF)

    out = b"\x89PNG\r\n\x1a\n"
    out += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    out += chunk(b"IDAT", comp)
    out += chunk(b"IEND", b"")
    return out


def resize_rgba(src_w, src_h, get_rgba, dst):
    """Box-average resample to dst x dst."""
    rows = []
    for y in range(dst):
        row = bytearray()
        y0 = y * src_h // dst
        y1 = max(y0 + 1, (y + 1) * src_h // dst)
        for x in range(dst):
            x0 = x * src_w // dst
            x1 = max(x0 + 1, (x + 1) * src_w // dst)
            r = g = b = a = n = 0
            for yy in range(y0, min(y1, src_h)):
                for xx in range(x0, min(x1, src_w)):
                    pr, pg, pb, pa = get_rgba(xx, yy)
                    r += pr * pa; g += pg * pa; b += pb * pa; a += pa
                    n += 1
            if a == 0:
                row.extend((0, 0, 0, 0))
            else:
                row.extend((r // a, g // a, b // a, a // n))
        rows.append(row)
    return rows


def build_ico(src_png_path, out_ico_path, sizes=(16, 24, 32, 48, 64, 128, 256)):
    data = Path(src_png_path).read_bytes()
    w, h, get_rgba = decode_png(data)
    print("decoded %dx%d" % (w, h))

    images = []
    for s in sizes:
        rows = resize_rgba(w, h, get_rgba, s)
        png = encode_png(s, s, rows)
        images.append((s, png))
        print("  -> %dx%d (%d bytes)" % (s, s, len(png)))

    header = struct.pack("<HHH", 0, 1, len(images))
    dir_bytes = bytearray()
    offset = 6 + 16 * len(images)
    for s, png in images:
        declared = 0 if s >= 256 else s
        dir_bytes += struct.pack("<BBBBHHII", declared, declared, 0, 0, 1, 32, len(png), offset)
        offset += len(png)
    ico = header + bytes(dir_bytes)
    for _, png in images:
        ico += png
    Path(out_ico_path).write_bytes(ico)
    print("ico written: %s (%d bytes, %d sizes)" % (out_ico_path, len(ico), len(images)))


if __name__ == "__main__":
    src = sys.argv[1] if len(sys.argv) > 1 else "assets/icon_raw.png"
    dst = sys.argv[2] if len(sys.argv) > 2 else "assets/app.ico"
    build_ico(src, dst)
