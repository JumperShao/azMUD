#!/usr/bin/env python3
"""Draws the azMUD placeholder app icon with the standard library only (no Pillow, no numpy).

The icon is a macOS-style rounded square with a dark blue gradient, three lines of "MUD output" in ANSI-like
colours and an amber prompt chevron with a cursor. Every shape is a signed distance field, so each size is drawn
directly at its resolution (no resampling) and the edges are anti-aliased.

Writes, next to this script:
  azMUD.iconset/     the PNGs iconutil turns into azMUD.icns (macOS: iconutil -c icns azMUD.iconset)
  azMUD.ico          Windows icon (PNG-compressed entries, 16-256 px)
  png/azMUD-<n>.png  Linux hicolor sizes (16-512) and the 1024 px master

Usage: python3 build/icon/make-icon.py        (build/package-macos.sh runs iconutil afterwards)
"""

import math
import os
import struct
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))


# ---------------------------------------------------------------- colours

def hex_rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


BG_TOP = hex_rgb("#2E4379")
BG_BOTTOM = hex_rgb("#0E1628")
GLOW = hex_rgb("#3FA7C9")
GREEN = hex_rgb("#6FD3A5")
GREY = hex_rgb("#B8C4DA")
BLUE = hex_rgb("#7FA8FF")
AMBER = hex_rgb("#F4B63F")
CURSOR = hex_rgb("#EAF0FA")


# ---------------------------------------------------------------- signed distance functions (1024-unit space)

def sd_squircle(x, y, cx, cy, half, n=5.0):
    """Approximate distance to a superellipse |x|^n + |y|^n = half^n (Apple's icon shape is close to n = 5)."""
    ax, ay = abs(x - cx) / half, abs(y - cy) / half
    if ax == 0 and ay == 0:
        return -half
    r = (ax ** n + ay ** n) ** (1.0 / n)
    return (r - 1.0) * half


def sd_round_rect(x, y, x0, y0, x1, y1, radius):
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    hx, hy = (x1 - x0) / 2 - radius, (y1 - y0) / 2 - radius
    qx, qy = abs(x - cx) - hx, abs(y - cy) - hy
    outside = math.hypot(max(qx, 0.0), max(qy, 0.0))
    inside = min(max(qx, qy), 0.0)
    return outside + inside - radius


def sd_segment(x, y, ax, ay, bx, by, radius):
    pax, pay, bax, bay = x - ax, y - ay, bx - ax, by - ay
    h = max(0.0, min(1.0, (pax * bax + pay * bay) / (bax * bax + bay * bay)))
    return math.hypot(pax - bax * h, pay - bay * h) - radius


def coverage(d, px):
    """Anti-aliased coverage of a shape at signed distance d (in 1024-units); px = one pixel in 1024-units."""
    t = 0.5 - d / px
    return 0.0 if t <= 0 else 1.0 if t >= 1 else t


# ---------------------------------------------------------------- the drawing

CENTER, HALF = 512.0, 412.0          # 824 px shape on the 1024 canvas, as in Apple's icon grid

# (x0, x1, y, colour, alpha): three lines of "output"
TEXT_ROWS = [
    [(236, 420, 312, GREEN, 0.95), (452, 700, 312, GREY, 0.55)],
    [(236, 560, 396, GREY, 0.55), (592, 760, 396, BLUE, 0.85)],
    [(236, 352, 480, AMBER, 0.85), (384, 620, 480, GREY, 0.55)],
]
TEXT_HALF_HEIGHT = 17

CHEVRON = [((250, 578), (372, 652)), ((372, 652), (250, 726))]
CHEVRON_RADIUS = 27
CURSOR_RECT = (420, 700, 590, 744, 12)


def render(size):
    px = 1024.0 / size
    pixels = bytearray(size * size * 4)

    def blend(i, colour, alpha):
        if alpha <= 0:
            return
        r0, g0, b0, a0 = (pixels[i] / 255.0, pixels[i + 1] / 255.0, pixels[i + 2] / 255.0, pixels[i + 3] / 255.0)
        a = alpha + a0 * (1 - alpha)
        if a <= 0:
            return
        out = [(c * alpha + c0 * a0 * (1 - alpha)) / a for c, c0 in zip(colour, (r0, g0, b0))]
        pixels[i:i + 4] = bytes(int(max(0.0, min(1.0, v)) * 255 + 0.5) for v in (*out, a))

    def box(x0, y0, x1, y1):
        """Pixel range covering a 1024-unit box (plus an anti-aliasing margin)."""
        lo_x, hi_x = max(0, int((x0 - 2 * px) / px)), min(size, int((x1 + 2 * px) / px) + 1)
        lo_y, hi_y = max(0, int((y0 - 2 * px) / px)), min(size, int((y1 + 2 * px) / px) + 1)
        for py in range(lo_y, hi_y):
            for pxi in range(lo_x, hi_x):
                yield pxi, py, (pxi + 0.5) * px, (py + 0.5) * px, (py * size + pxi) * 4

    # soft shadow below the shape
    for _, _, x, y, i in box(60, 80, 964, 1000):
        d = sd_squircle(x, y - 14, CENTER, CENTER, HALF - 6)
        if d < 40:
            blend(i, (0, 0, 0), 0.32 * (1 - max(0.0, d) / 40) ** 2)

    # background: vertical gradient plus a teal glow at the top left, clipped to the squircle
    for _, _, x, y, i in box(CENTER - HALF, CENTER - HALF, CENTER + HALF, CENTER + HALF):
        c = coverage(sd_squircle(x, y, CENTER, CENTER, HALF), px)
        if c <= 0:
            continue
        t = (y - (CENTER - HALF)) / (2 * HALF)
        base = [top + (bottom - top) * t for top, bottom in zip(BG_TOP, BG_BOTTOM)]
        g = max(0.0, 1 - math.hypot(x - 300, y - 230) / 520) ** 2 * 0.28
        colour = [b + (gl - b) * g for b, gl in zip(base, GLOW)]
        # thin light rim along the top edge
        rim = coverage(-(sd_squircle(x, y, CENTER, CENTER, HALF) + 5), px) * max(0.0, 1 - t * 3) * 0.10
        colour = [cc + (1 - cc) * rim for cc in colour]
        blend(i, colour, c)

    # output lines (skipped at the smallest sizes, where they would only be noise)
    if size >= 32:
        for row in TEXT_ROWS:
            for x0, x1, yc, colour, alpha in row:
                h = TEXT_HALF_HEIGHT
                for _, _, x, y, i in box(x0, yc - h, x1, yc + h):
                    blend(i, colour, alpha * coverage(sd_round_rect(x, y, x0, yc - h, x1, yc + h, h), px))

    # prompt chevron and cursor
    for (a, b) in CHEVRON:
        r = CHEVRON_RADIUS
        for _, _, x, y, i in box(min(a[0], b[0]) - r, min(a[1], b[1]) - r, max(a[0], b[0]) + r, max(a[1], b[1]) + r):
            blend(i, AMBER, coverage(sd_segment(x, y, a[0], a[1], b[0], b[1], r), px))
    x0, y0, x1, y1, rad = CURSOR_RECT
    for _, _, x, y, i in box(x0, y0, x1, y1):
        blend(i, CURSOR, 0.95 * coverage(sd_round_rect(x, y, x0, y0, x1, y1, rad), px))

    return pixels


# ---------------------------------------------------------------- file formats

def png_bytes(size, rgba):
    raw = b"".join(b"\x00" + bytes(rgba[y * size * 4:(y + 1) * size * 4]) for y in range(size))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9))
            + chunk(b"IEND", b""))


def ico_bytes(pngs):
    """ICO with PNG-compressed entries (supported since Windows Vista)."""
    header = struct.pack("<HHH", 0, 1, len(pngs))
    offset = 6 + 16 * len(pngs)
    entries, data = b"", b""
    for size, png in pngs:
        dim = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(png), offset + len(data))
        data += png
    return header + entries + data


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def main():
    sizes = [16, 24, 32, 48, 64, 128, 256, 512, 1024]
    pngs = {}
    for s in sizes:
        pngs[s] = png_bytes(s, render(s))
        print(f"rendered {s}x{s}")

    iconset = os.path.join(HERE, "azMUD.iconset")
    for base in (16, 32, 128, 256, 512):
        write(os.path.join(iconset, f"icon_{base}x{base}.png"), pngs[base])
        write(os.path.join(iconset, f"icon_{base}x{base}@2x.png"), pngs[base * 2])

    write(os.path.join(HERE, "azMUD.ico"), ico_bytes([(s, pngs[s]) for s in (16, 24, 32, 48, 64, 128, 256)]))

    for s in (16, 24, 32, 48, 64, 128, 256, 512, 1024):
        write(os.path.join(HERE, "png", f"azMUD-{s}.png"), pngs[s])
    print("wrote azMUD.iconset/, azMUD.ico and png/")


if __name__ == "__main__":
    main()
