"""Draws the additional Steam Workshop image: the toasts of the mod. Needs Pillow.

The sizes and colors are from the style sheet of the game (UI units). The layout is that of
src/RouteToast.cs, and the texts are those of Report and LostReport in src/JoinGate.cs.

Run: python workshop/make_toasts.py <NotoSans_Condensed-Bold.ttf>
The game contains the font. It is also free at fonts.google.com (Noto Sans).
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).parent
IMAGES = HERE.parent / "src" / "images"
SIZE, U = (1920, 1080), 1.7          # U = pixels for each UI unit: the emotes keep their real size
BACK, PANEL, TEXT = "#0c0c0d", "#323231", "#ffffff"
GREEN, ORANGE, WHITE = (46, 204, 113), (230, 160, 60), (255, 255, 255)
WIDTH, PADDING, BORDER, EMOTE, GAP, FONT = 512, 16, 4, 64, 16, 24
LINE, ASCENT = 1.362 * FONT, 1.069 * FONT   # Noto Sans
ROW_GAP = 32

SUCCESS = [  # text, frame of catJAM
    ("Routes: 19 / 67 ms. Joined at 20 ms, saved 47 ms", 62),
    ("Routes: 26 / 61 ms. Joined at 26 ms, first route was already fast", 46),
]
SMALL = "Routes: 13 / 27 ms. Small difference, joined at 16 ms"
INFO = "Brute Route: all routes are about 26 ms, nothing to improve"
WARNING = [
    "Routes: 26 / 83 ms. No fast route found, joined at 57 ms",
    "Fast route lost: ping is 61 ms, expected about 26 ms. Rejoin to try again",
    "Your router may change the route. Brute Route cannot help on this network",
]


def wrap(text, font, width):
    lines = [""]
    for word in text.upper().split():
        longer = (lines[-1] + " " + word).strip()
        if font.getlength(longer) <= width:
            lines[-1] = longer
        else:
            lines.append(word)
    return lines


def toast(text, color, emote, font):
    lines = wrap(text, font, (WIDTH - BORDER - 2 * PADDING - EMOTE - GAP) * U)
    inner = max(EMOTE, LINE * len(lines))
    im = Image.new("RGB", (round(WIDTH * U), round((inner + 2 * PADDING) * U)), PANEL)
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, round(BORDER * U) - 1, im.height), fill=color)
    scale = EMOTE * U / max(emote.size)
    e = emote.resize((round(emote.width * scale), round(emote.height * scale)), Image.LANCZOS)
    left = (BORDER + PADDING) * U
    im.paste(e, (round(left + (EMOTE * U - e.width) / 2), round((im.height - e.height) / 2)), e)
    top = (im.height - LINE * len(lines) * U) / 2
    for i, line in enumerate(lines):
        d.text((left + (EMOTE + GAP) * U, top + (LINE * i + ASCENT) * U), line, font=font, fill=TEXT, anchor="ls")
    return im


def main():
    font = ImageFont.truetype(sys.argv[1], FONT * U)
    sheet = Image.open(IMAGES / "catjam.png").convert("RGBA")
    sad = Image.open(IMAGES / "sadcat.png").convert("RGBA")
    polite = Image.open(IMAGES / "politecat.png").convert("RGBA")
    jam = lambda f: sheet.crop((f % 9 * 112, f // 9 * 112, f % 9 * 112 + 112, f // 9 * 112 + 112))
    left = [toast(t, GREEN, jam(f), font) for t, f in SUCCESS] + [toast(SMALL, WHITE, polite, font)]
    right = [toast(t, ORANGE, sad, font) for t in WARNING]

    info = toast(INFO, WHITE, polite, font)

    out = Image.new("RGB", SIZE, BACK)
    space = (SIZE[0] - 2 * left[0].width) // 3
    rows = [max(t.height for t in left + right)] * len(left)   # equal distances
    y = (SIZE[1] - sum(rows) - info.height - round(ROW_GAP * U) * len(rows)) // 2
    for a, b, h in zip(left, right, rows):
        out.paste(a, (space, y + (h - a.height) // 2))
        out.paste(b, (2 * space + a.width, y + (h - b.height) // 2))
        y += h + round(ROW_GAP * U)
    out.paste(info, ((SIZE[0] - info.width) // 2, y))   # alone in the last row
    out.save(HERE / "toasts.png", optimize=True)


main()
