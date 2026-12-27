"""Draws the Steam Workshop preview image. Needs Pillow.

Run: python workshop/make_preview.py
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

SIZE, S = 1024, 4  # S = supersampling
N = SIZE * S
# Dark theme: --bg, --text, --bad, --accent-steel
BACK, TEXT, SLOW, FAST = "#0c0c0d", "#e4e4e1", "#de6461", "#7eaecf"

LEFT, RIGHT, BASE = 100, 924, 806
FAST_ROUTE = [(LEFT, BASE), (RIGHT, BASE)]
# Slow pings are in the range of the measured slow ports: 57 to 83 ms (docs/research.md).
SLOW_ROUTES = [
    ("83 ms", 600, [(LEFT, BASE), (LEFT, 600), (RIGHT, 600), (RIGHT, BASE)]),
    ("64 ms", 698, [(LEFT, BASE), (LEFT + 108, 698), (RIGHT - 108, 698), (RIGHT, BASE)]),
    ("76 ms", 926, [(LEFT, BASE), (LEFT + 120, 926), (RIGHT - 120, 926), (RIGHT, BASE)]),
]


def dot(d, x, y, r, color):
    d.ellipse([v * S for v in (x - r, y - r, x + r, y + r)], fill=color)


def rounded(points, radius=44):
    """Replaces each corner with a curve."""
    out = [points[0]]
    for a, b, c in zip(points, points[1:], points[2:]):
        p, q = ([b[i] + (e[i] - b[i]) * radius / math.dist(e, b) for i in (0, 1)] for e in (a, c))
        out += [tuple((1 - t) ** 2 * p[i] + 2 * t * (1 - t) * b[i] + t * t * q[i] for i in (0, 1))
                for t in (k / 24 for k in range(25))]
    return out + [points[-1]]


def route(d, points, width, color):
    for a, b in zip(points, points[1:]):
        n = math.ceil(math.dist(a, b) * 2)
        for i in range(n + 1):
            dot(d, a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n, width / 2, color)


def text(d, y, value, color, size=None, width=None, gap=0):
    """Centered text. y is the middle of the capital letters. gap clears the line behind it."""
    def font(z):
        f = ImageFont.truetype("bahnschrift.ttf", int(z * S))
        f.set_variation_by_name("Bold")
        return f
    def ink(f):  # left and right edge of the visible pixels
        im = Image.new("L", (N * 2, N))
        ImageDraw.Draw(im).text((N // 2, N // 2), value, font=f, fill=255, anchor="ls")
        box = im.getbbox()
        return box[0] - N // 2, 0, box[2] - N // 2
    if width:
        box = ink(font(100))
        size = 100 * width * S / (box[2] - box[0])
    f = font(size)
    x0, _, x1 = ink(f)
    _, top, _, bottom = f.getbbox("E", anchor="ls")
    x, base = N / 2 - (x0 + x1) / 2, y * S - (top + bottom) / 2
    if gap:
        d.rectangle((x + x0 - gap * S, base + top, x + x1 + gap * S, base), fill=BACK)
    d.text((x, base), value, font=f, fill=color, anchor="ls")


def main():
    img = Image.new("RGB", (N, N), BACK)
    d = ImageDraw.Draw(img)
    text(d, 156, "BRUTE", TEXT, width=904)
    text(d, 414, "ROUTE", TEXT, width=904)

    for ping, y, points in SLOW_ROUTES:
        route(d, rounded(points), 14, SLOW)
        text(d, y, ping, SLOW, size=68, gap=22)
    route(d, FAST_ROUTE, 32, FAST)
    text(d, BASE, "26 ms", FAST, size=108, gap=28)
    for x in (LEFT, RIGHT):
        dot(d, x, BASE, 52, BACK)
        dot(d, x, BASE, 40, TEXT)

    out = Path(__file__).with_name("preview.png")
    img.resize((SIZE, SIZE), Image.LANCZOS).save(out, optimize=True)
    print(out, out.stat().st_size, "bytes")


main()
