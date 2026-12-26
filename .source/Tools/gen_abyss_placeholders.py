"""Placeholder textures for the heavy-oil / marine-engine content (to be replaced by real art).

Flat shapes with a dark outline and a short code, so each building is recognisable in game.
Usage: python -I gen_abyss_placeholders.py <mod>/Textures
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFont

PX = 128  # pixels per cell
INK = (28, 30, 33, 255)
STEEL = (118, 126, 132, 255)
DARK = (74, 80, 86, 255)
OUT = sys.argv[1]


def canvas(w, h):
    img = Image.new("RGBA", (int(w * PX), int(h * PX)), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def text(d, img, s, y=0.5, size=0.34):
    font = ImageFont.load_default(int(PX * size))
    d.text((img.width / 2, img.height * y), s, font=font, fill=(240, 240, 240, 255), anchor="mm", stroke_width=5, stroke_fill=INK)


def body(d, box, fill=STEEL, r=16):
    d.rounded_rectangle(box, r, fill=fill, outline=INK, width=7)


def circle(d, cx, cy, r, fill):
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=fill, outline=INK, width=7)


def save(img, path):
    p = os.path.join(OUT, path + ".png")
    os.makedirs(os.path.dirname(p), exist_ok=True)
    img.save(p)


def machine(path, w, h, code, accent, draw=None, size=0.34, ty=0.5):
    img, d = canvas(w, h)
    body(d, (8, 8, img.width - 9, img.height - 9))
    d.rectangle((26, 26, img.width - 27, 44), fill=accent)
    if draw:
        draw(img, d)
    text(d, img, code, ty, size)
    save(img, path)


SHIP = "Things/Building/Ship/DR_Marine/"
RIG = "Things/Building/Production/DR_OilRig/"


def reactor(img, d):
    circle(d, img.width / 2, img.height * 0.36, 120, (88, 140, 120, 255))
    body(d, (60, img.height * 0.66, img.width - 60, img.height - 40), DARK)


def diesel(img, d):
    for i in range(5):
        y = 90 + i * 100
        body(d, (30, y, img.width - 30, y + 70), DARK, 10)


def generator(img, d):
    for i in range(6):
        d.line((60 + i * 52, 54, 60 + i * 52, img.height - 24), fill=INK, width=6)


def shaft(img, d):
    d.rectangle((img.width / 2 - 14, 50, img.width / 2 + 14, img.height - 60), fill=DARK, outline=INK, width=5)
    d.ellipse((14, img.height - 70, img.width - 14, img.height - 20), fill=(176, 142, 82, 255), outline=INK, width=6)


machine(SHIP + "Reactor", 3, 4, "REACTOR", (222, 188, 60, 255), reactor, 0.5)
machine(SHIP + "Diesel", 1, 5, "DSL", (196, 96, 60, 255), diesel)
machine(SHIP + "Generator", 3, 1, "GEN", (90, 150, 210, 255), generator)
machine(SHIP + "SurfaceShaft", 1, 3, "SFC", (110, 170, 200, 255), shaft)
machine(SHIP + "UnderwaterShaft", 3, 3, "SUB SHAFT", (60, 110, 160, 255), shaft, 0.42)


def pump(img, d):
    circle(d, img.width / 2, img.height * 0.56, 84, DARK)
    circle(d, img.width / 2, img.height * 0.56, 30, (90, 170, 200, 255))


machine(SHIP + "TorquePump", 2, 2, "PUMP", (90, 170, 200, 255), pump, 0.4, 0.56)

machine(SHIP + "Motor", 1, 2, "MTR", (150, 200, 120, 255), lambda i, d: body(d, (30, 70, i.width - 30, i.height - 36), DARK, 40))

# command icon: three bars, tallest first
img, d = canvas(1, 1)
for i, (h, c) in enumerate(((96, (222, 188, 60, 255)), (66, STEEL), (36, DARK))):
    d.rounded_rectangle((12 + i * 36, 112 - h, 42 + i * 36, 112), 6, fill=c, outline=INK, width=5)
save(img, "UI/Commands/DR_TorquePriority")

# rig: base only; the derrick is a separate texture drawn above it
img, d = canvas(5, 5)
body(d, (10, 10, img.width - 11, img.height - 11), DARK, 24)
for x in (90, img.width - 90):
    for y in (90, img.height - 90):
        circle(d, x, y, 54, STEEL)
circle(d, img.width / 2, img.height / 2, 90, INK)
text(d, img, "OIL RIG BASE", 0.87, 0.5)
save(img, RIG + "Base")

img, d = canvas(5, 8)
W, H = img.size
top, bottom, half_t, half_b = 60, H - 230, 46, 190
levels = 7
pts = []
for i in range(levels + 1):
    t = i / levels
    half = half_t + (half_b - half_t) * t
    pts.append((W / 2 - half, W / 2 + half, top + (bottom - top) * t))
for color, width in ((INK, 24), ((206, 128, 62, 255), 11)):
    for i, (l, r, y) in enumerate(pts):
        d.line((l, y, r, y), fill=color, width=width)
        if i:
            pl, pr, py = pts[i - 1]
            for seg in ((pl, py, l, y), (pr, py, r, y), (pl, py, r, y), (pr, py, l, y)):
                d.line(seg, fill=color, width=width)
save(img, RIG + "Tower")

img, d = canvas(3, 3)
circle(d, img.width / 2, img.height / 2, 180, DARK)
circle(d, img.width / 2, img.height / 2, 100, (150, 96, 62, 255))
d.rectangle((img.width / 2 - 170, img.height / 2 - 16, img.width / 2 + 170, img.height / 2 + 16), fill=STEEL, outline=INK, width=6)
text(d, img, "WELL", 0.5, 0.5)
save(img, RIG + "Wellhead")

machine(RIG + "Station", 3, 4, "CONTROL", (90, 190, 130, 255), lambda i, d: body(d, (50, 70, i.width - 50, 200), (46, 84, 78, 255)), 0.5, 0.62)

img, d = canvas(1, 3)
d.rectangle((38, 4, img.width - 38, img.height - 5), fill=(150, 110, 70, 255), outline=INK, width=7)
for y in (6, img.height / 2 - 18, img.height - 42):
    d.rectangle((24, y, img.width - 24, y + 36), fill=STEEL, outline=INK, width=6)
save(img, RIG + "Pipe")

img, d = canvas(1, 1)
body(d, (24, 14, 104, 114), (52, 44, 38, 255), 18)
d.rectangle((24, 48, 104, 78), fill=(190, 120, 50, 255), outline=INK, width=5)
text(d, img, "OIL", 0.49, 0.2)
save(img, "Things/Item/Resource/DR_HeavyOil")

img, d = canvas(1, 1)
d.polygon(((20, 88), (38, 40), (74, 22), (108, 56), (100, 104), (50, 112)), fill=(206, 234, 242, 255))
d.line(((20, 88), (38, 40), (74, 22), (108, 56), (100, 104), (50, 112), (20, 88)), fill=INK, width=7, joint="curve")
d.line(((38, 40), (66, 66), (108, 56)), fill=(130, 178, 196, 255), width=5)
d.line(((66, 66), (50, 112)), fill=(130, 178, 196, 255), width=5)
save(img, "Things/Item/Resource/DR_MethaneIce")

img, d = canvas(1, 1)
body(d, (12, 28, 116, 100), (222, 96, 40, 255), 12)
d.rectangle((12, 56, 116, 72), fill=(240, 240, 235, 255), outline=INK, width=4)
save(img, "Things/Item/Special/DR_BlackBox")
