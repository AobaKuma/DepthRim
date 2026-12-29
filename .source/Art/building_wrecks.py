# Wrecks of the mod's other buildings: python building_wrecks.py [output folder] [names…]. Each finished picture is used as it is: its
# outline comes off, polygons split it into pieces, the pieces are damaged and put together again. The damage tools are the
# rimworld-ruin-art skill's ruin_kit.py. Buildings that share a picture share a wreck; placeholders, borrowed vanilla
# art and the net cage (the author's choice) have none. The crab pot exists as a wreck only.
# Coordinates are pixels of the finished picture times its scale (THINGS). The turbine has its own script, turbine_wrecks.py.
import os
import sys
from math import cos, pi, sin
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.expanduser('~/.claude/skills/rimworld-ruin-art/scripts'))
from PIL import Image
from ruin_kit import INSIDE, Part, compose, jagged, mask, strip_outline

ROOT = HERE + '/../../Textures/Things/Building/'
OUT = sys.argv[1] if len(sys.argv) > 1 else ROOT + 'Ruins'
ONLY = sys.argv[2:]
STEEL, FAR = '#3a3b3b', '#2a2a28'                # bare frame inside; far wall seen past a broken edge
THINGS = {                                       # picture, scale to work at, outline and margin in those pixels, pixels per cell, pixels saved per pixel worked on
    'CrabPot': (None, 1, 10, 0, 256, 1),          # drawn for this: krita_crab_pot_parts.py
    'Pump': ('Misc/DR_PumpSmall', 4, 12, 40, 256, .5),
    'Pressurizer': ('Misc/DR_Pressurizer', 4, 12, 60, 256, .5),
    'RopeAnchor': ('Misc/DR_RopeAnchor', 4, 12, 40, 256, .5),
    'SmallKeel': ('Ship/DR_Keel/KeelSmall', 4, 12, 40, 256, .5),
    'BoardingCraft': ('Misc/DR_BoardingCraft', 1, 10, 40, 896 / 4.2, 1),
    'SurfaceThruster': ('Ship/DR_Thruster/Thruster', 2, 18, 40, 256, .5),
    'HullCrane': ('Furniture/DR_HullRack/HullRack_south', 4, 12, 0, 256, .5),
    'DivingBell': ('Misc/DR_DivingBell', 1, 10, 0, 256, 1),
    'ShuttleBoat': ('Misc/DR_Lifeboat/Lifeboat_south', 1, 9, 80, 512 / 2.6, 1),
    'ActiveSonar': ('Misc/DR_Sonar/ActiveSonar', 1, 7, 0, 768 / 3.5, 1),
    'PassiveSonar': ('Misc/DR_Sonar/PassiveSonar', 2, 10, 60, 256, .5),
    'Keel': ('Ship/DR_Keel/Keel', 1, 6, 0, 128, 1),
    'Helm': ('Ship/DR_Helm/Helm_south', 4, 12, 0, 256, .5),
    'PlatformPillar': ('Misc/DR_PlatformPillarBase', 2, 0, 0, 128, .5),
}

DIMMED = dict.fromkeys(('Pump', 'Pressurizer', 'RopeAnchor', 'SurfaceThruster', 'Helm', 'PassiveSonar', 'Keel', 'HullCrane', 'PlatformPillar'), .78)   # dark steel needs less darkening


class Piece(Part):
    """A Part on a canvas with a margin; its coordinates stay those of the picture."""
    margin = 0
    def _in(self, region): return [(x + self.margin, y + self.margin) for x, y in region]
    def cut(self, region, *a, **k): return super().cut(self._in(region), *a, **k)
    def hole(self, region, *a, **k): return super().hole(self._in(region), *a, **k)
    def fill(self, region, *a, **k): return super().fill(self._in(region), *a, **k)
    def rust(self, x, y, *a, **k): return super().rust(x + self.margin, y + self.margin, *a, **k)
    def turn(self, angle, x, y, *a, **k): return super().turn(angle, x + self.margin, y + self.margin, *a, **k)
    def copy(self):
        q = super().copy(); q.__class__, q.margin = Piece, self.margin
        return q
    def take(self, region, seed=None, amp=10, step=20):
        """Only what lies in the region, as a new piece; torn edges when a seed is given."""
        q = self.copy(); q.a = q.a * mask(q.size, q._in(jagged(region, seed, amp, step) if seed is not None else region))
        return q


def load(name):
    path, k, line, margin = THINGS[name][:4]
    im = Image.open(ROOT + path + '.png').convert('RGBA')
    if k > 1: im = im.convert('RGBa').resize((im.width * k, im.height * k), Image.LANCZOS).convert('RGBA')
    if line: im = strip_outline(im, line)
    big = Image.new('RGBA', (im.width + 2 * margin, im.height + 2 * margin)); big.paste(im, (margin, margin))
    p = Piece(big); p.margin = margin
    return p.age(DIMMED.get(name, .6))


def finish(name, letter, *parts):
    path, k, line, margin, cell, save = THINGS[name]
    im = compose(parts, outline=line)
    os.makedirs(OUT + '/DR_%sWreck' % name, exist_ok=True)
    if letter == 'A': print('%-16s drawSize (%.3g,%.3g)' % (name, im.width / cell, im.height / cell))
    box = im.getbbox()
    if min(box[0], box[1], im.width - box[2], im.height - box[3]) < 4: print('   touches the edge:', name, letter, box, im.size)
    if save != 1: im = im.convert('RGBa').resize((round(im.width * save), round(im.height * save)), Image.BOX).convert('RGBA')
    im.save(OUT + '/DR_%sWreck/%sWreck%s.png' % (name, name, letter))


def box(x0, y0, x1, y1): return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
def oval(x, y, rx, ry, a0=0, a1=360, n=40): return [(x + rx * cos((a0 + (a1 - a0) * i / n) * pi / 180), y + ry * sin((a0 + (a1 - a0) * i / n) * pi / 180)) for i in range(n + (a1 - a0 < 360))]


def crab_pot(n):
    def pot():
        out = []
        for q in ('floor', 'net', 'frame', 'buoy'):
            im = Image.open(HERE + '/Parts/crabpot_%s.png' % q).convert('RGBA'); p = Piece(im); out.append(p.age(.66) if q != 'buoy' else p.age(.6, grey=.45))
        return out
    floor, net, frame, buoy = pot()                               # A: netting torn open, a corner stove in; the buoy still inside
    net.cut([(130, 130), (330, 116), (420, 170), (360, 246), (400, 330), (250, 400), (150, 330)], 1, amp=13, step=22)
    for p in (floor, net, frame): p.cut([(470, 80), (570, 80), (570, 250), (520, 216), (500, 140)], 2)
    frame.rust(110, 330, 26, 3, .8, .5).rust(330, 265, 24, 4, 3).rust(480, 448, 28, 5, 2.6).rust(150, 528, 24, 6, 2.6).rust(400, 505, 20, 7, 2)
    finish(n, 'A', floor, buoy, net, frame.rust(540, 380, 22, 8, .7))
    floor, net, frame, buoy = pot()                               # B: the door torn off its hinges and lying across the front
    door = [p.take(box(200, 256, 440, 440)) for p in (net, frame)]
    for p in (net, frame): p.cut(box(218, 274, 428, 440), 11, amp=3)
    net.cut([(420, 104), (560, 104), (560, 230), (470, 210)], 12, amp=13, step=22)
    frame.rust(110, 200, 24, 13, .8, .5).rust(230, 112, 24, 14, 3).rust(540, 330, 26, 15, .8).rust(150, 528, 26, 16, 2.6).rust(490, 265, 22, 17, 2.4)
    door[0].cut([(300, 290), (400, 280), (410, 360), (330, 400)], 18, amp=12, step=20); door[1].rust(330, 262, 22, 19, 3)
    finish(n, 'B', floor, net, frame, *[p.turn(-19, 320, 350, dx=44, dy=112, scale=.95) for p in door])
    floor, net, frame, buoy = pot()                               # C: half buried on its side: netting gone, line and buoy spilled
    net.cut([(60, 50), (580, 50), (580, 236), (420, 300), (330, 262), (220, 330), (80, 300)], 21, amp=14, step=24)
    frame.cut([(180, 40), (420, 40), (400, 140), (190, 140)], 22)
    for p in (floor, frame, net): p.cut([(60, 470), (180, 480), (170, 580), (60, 580)], 23)
    floor.cut([(180, 40), (420, 40), (380, 130), (210, 126)], 24)
    frame.rust(110, 260, 26, 25, .8, .5).rust(540, 200, 26, 26, .8).rust(420, 265, 24, 27, 3).rust(480, 528, 28, 28, 2.4).rust(250, 448, 24, 29, 2.6)
    finish(n, 'C', *[p.turn(-14, 320, 320, scale=.93) for p in (floor, net, frame)], buoy.turn(70, 300, 250, dx=130, dy=210))


PUMP = [(166, 90), (366, 90), (366, 356), (146, 356), (146, 186), (166, 186)]
def pump(n):
    p = load(n)                                                   # A: casing holed, a corner of the tray gone
    p.hole([(196, 104), (290, 100), (304, 160), (230, 176)], 1).hole([(300, 290), (350, 284), (354, 336), (308, 340)], 2)
    p.cut([(340, 330), (420, 330), (420, 440), (320, 440)], 3)
    p.rust(180, 300, 26, 4, 1.2).rust(150, 400, 24, 5, 2).rust(346, 150, 20, 6, 1, .6)
    finish(n, 'A', p.turn(-3, 256, 400))
    p = load(n); machine = p.take(PUMP)                           # B: the pump ripped out of its tray
    p.cut([(150, 60), (380, 60), (380, 126), (150, 126)], 11, amp=3).fill(box(146, 150, 366, 356), INSIDE).fill(box(146, 236, 366, 250), STEEL).fill(box(246, 150, 262, 356), STEEL)
    p.rust(140, 250, 22, 12, .6).rust(330, 396, 26, 13, 2.2).rust(200, 366, 18, 14, 2)
    machine.cut([(290, 40), (430, 40), (430, 200), (330, 180)], 15).rust(200, 330, 26, 16, 2).rust(220, 130, 24, 17)
    finish(n, 'B', p, machine.turn(38, 256, 230, dx=46, dy=10, scale=.92))


def pressurizer(n):
    drum = oval(256, 130, 113, 112, 180, 360) + oval(256, 206, 113, 106, 0, 180)
    p = load(n)                                                   # A: grille broken in, drum split
    p.hole([(196, 70), (300, 60), (322, 140), (250, 176), (190, 140)], 1).cut([(330, 0), (420, 0), (420, 200), (356, 170)], 2, inside=FAR)
    p.rust(190, 240, 28, 3, 1, .6).rust(330, 270, 22, 4, 1, .5).rust(170, 392, 22, 5, 2.4).rust(360, 380, 24, 6)
    finish(n, 'A', p.turn(4, 256, 400))
    p = load(n); d = p.take(drum)                                 # B: drum off its base
    p.cut(box(100, -20, 420, 118), 11, amp=3).fill(drum, INSIDE).fill(box(150, 196, 362, 210), STEEL).fill(box(230, 124, 246, 330), STEEL)
    p.rust(140, 340, 22, 12, 1).rust(330, 392, 26, 13, 2.2)
    d.cut([(120, 230), (240, 270), (220, 340), (120, 340)], 14, inside=FAR).rust(330, 200, 28, 15, 1).rust(230, 60, 22, 16, 2)
    finish(n, 'B', p, d.turn(62, 256, 190, dx=56, dy=36, scale=.94))


def rope_anchor(n):
    p = load(n)                                                   # A: a corner of the frame rusted away
    p.cut([(300, 40), (430, 40), (430, 240), (360, 244), (330, 200), (330, 130)], 1)
    p.rust(170, 390, 24, 3, 2).rust(180, 104, 22, 4, 2).rust(360, 380, 20, 5).rust(250, 280, 20, 6, 2.4)
    finish(n, 'A', p.turn(-3, 256, 400))
    p = load(n)                                                   # B: a foot gone, what is left has tipped over
    p.cut([(90, 296), (250, 316), (236, 440), (90, 440)], 11).cut([(300, 50), (420, 50), (420, 140), (330, 130)], 12)
    p.rust(180, 100, 22, 13, 2).rust(160, 200, 22, 14, 2).rust(340, 390, 24, 15, 2).rust(356, 230, 18, 16, .8)
    finish(n, 'B', p.turn(17, 256, 250))


def small_keel(n):
    slab = box(172, 148, 340, 317)
    p = load(n)                                                   # A: slab cracked, a corner of the block gone
    p.cut([(330, 100), (420, 100), (420, 250), (370, 226), (320, 170)], 1).hole([(190, 220), (250, 200), (270, 270), (210, 296)], 2)
    p.rust(150, 350, 24, 3, 1).rust(300, 390, 26, 4, 2.4).rust(300, 300, 20, 5, 2)
    finish(n, 'A', p)
    p = load(n); s = p.take(slab)                                 # B: slab knocked off its seat
    p.fill(slab, INSIDE).fill(box(172, 224, 340, 240), STEEL).fill(box(248, 148, 264, 317), STEEL).cut([(90, 340), (180, 360), (190, 440), (90, 440)], 11)
    p.rust(360, 200, 24, 12, .8).rust(270, 392, 24, 13, 2.4)
    s.cut([(300, 130), (360, 130), (360, 210), (320, 190)], 14).rust(200, 290, 24, 15, 1.4)
    finish(n, 'B', p, s.turn(28, 256, 232, dx=52, dy=-22))


def boarding_craft(n):
    bow = [(700, 60), (896, 60), (896, 560), (610, 560), (610, 420), (700, 400)]
    p = load(n)                                                   # A: whole, but shot through; boarding collar gone
    p.cut([(722, 60), (980, 60), (980, 560), (712, 560), (736, 330)], 1, inside=FAR)
    p.hole([(196, 262), (262, 236), (276, 330), (214, 352)], 2).hole([(430, 236), (504, 240), (496, 308), (436, 312)], 3, edge=None)
    p.hole([(548, 400), (612, 392), (606, 452), (560, 462)], 4)
    p.rust(330, 170, 26, 5, 3).rust(420, 456, 32, 6, 2.6).rust(120, 180, 24, 7).rust(230, 470, 28, 8, 1.6).rust(680, 240, 24, 9, 1, .6)
    finish(n, 'A', p.turn(-4, 448, 300))
    p = load(n); aft = p.copy()                                   # B: broken in two
    aft.cut([(400, 0), (896, 0), (896, 640), (376, 640), (420, 330)], 11, inside=FAR)
    p.cut([(446, 0), (0, 0), (0, 640), (420, 640), (466, 330)], 12, inside=FAR).cut([(820, 60), (900, 60), (900, 330), (826, 300)], 13)
    aft.rust(230, 180, 26, 14, 2.4).rust(300, 440, 30, 15, 2).rust(110, 440, 24, 16).hole([(230, 260), (280, 250), (284, 310), (240, 318)], 17)
    p.rust(560, 440, 30, 18, 2).rust(640, 210, 28, 19, 2).rust(760, 420, 22, 20)
    finish(n, 'B', aft.turn(-13, 230, 300, dx=-14, dy=4), p.turn(17, 640, 300, dx=10, dy=16))
    p = load(n); pod = p.take([(40, 408), (326, 408), (326, 530), (40, 530)])          # C: stripped shell; cabin and thruster off
    p.cut([(30, 404), (150, 404), (190, 500), (190, 540), (30, 540)], 21)
    room = [(296, 222), (540, 222), (600, 250), (600, 320), (540, 348), (296, 348)]
    p.hole(room, 22, amp=12, step=26).fill(box(360, 234, 370, 338), STEEL).fill(box(430, 234, 440, 338), STEEL).fill(box(500, 234, 510, 338), STEEL)
    p.fill([(150, 404), (320, 404), (320, 488), (180, 488)], FAR, 23).cut([(90, 80), (180, 80), (170, 130), (90, 150)], 24)
    p.rust(230, 200, 28, 25, 2.4).rust(470, 460, 32, 26, 2.6).rust(660, 340, 30, 27, 1).rust(780, 180, 22, 28, 2)
    finish(n, 'C', p, pod.rust(210, 430, 24, 29, 2).turn(-22, 180, 460, dx=14, dy=52))


def surface_thruster(n):
    p = load(n)                                                   # A: plating holed, a corner gone
    p.hole([(290, 220), (430, 200), (460, 340), (350, 380), (280, 330)], 1, amp=12, step=24).cut([(540, 60), (700, 60), (700, 290), (610, 240), (590, 150)], 2)
    p.hole([(230, 700), (300, 690), (310, 800), (240, 820)], 3)
    p.rust(180, 560, 44, 4, 1, .6).rust(520, 600, 46, 5, 2.4).rust(600, 860, 34, 6, 1).rust(200, 150, 34, 7, 1.6).rust(420, 860, 34, 8, 3)
    finish(n, 'A', p.turn(-2, 384, 800))
    p = load(n); plate = p.take(box(212, 200, 556, 636))          # B: the cover plate torn loose, the frame bare below it
    p.fill(box(212, 200, 556, 636), INSIDE)
    for y in (300, 420, 540): p.fill(box(212, y, 556, y + 18), STEEL)
    p.fill(box(372, 200, 394, 636), STEEL).cut([(90, 60), (220, 60), (190, 160), (90, 210)], 11)
    plate.cut([(440, 180), (580, 180), (580, 330), (490, 300)], 12).rust(270, 580, 40, 13, 2).rust(480, 480, 34, 14, 1.2)
    p.rust(170, 700, 44, 15, 1, .6).rust(600, 620, 40, 16, 1, .5).rust(400, 860, 34, 17, 3)
    finish(n, 'B', p, plate.turn(17, 384, 420, dx=66, dy=70, scale=.95))
    p = load(n); noz = p.take(box(208, 648, 560, 880))            # C: nozzle dropped out, one arm broken off
    p.fill(box(208, 660, 560, 900), INSIDE).cut(box(190, 790, 574, 940), 21).cut([(560, 740), (700, 700), (700, 940), (560, 940)], 22)
    p.fill(box(300, 640, 322, 800), STEEL).fill(box(446, 640, 468, 800), STEEL)
    p.rust(170, 640, 40, 23, 1, .6).rust(400, 580, 44, 24, 3).rust(600, 300, 40, 25, 1, .6).rust(260, 160, 34, 26, 2)
    finish(n, 'C', p, noz.rust(260, 840, 34, 27, 2).rust(500, 720, 30, 28).turn(24, 384, 764, dx=40, dy=60, scale=.94))


def hull_crane(n):
    p = load(n); post = p.take([(880, 100), (1050, 100), (1050, 400), (880, 380)], 1)  # A: one post snapped off and lying on the beam
    p.cut([(870, 90), (1060, 90), (1060, 400), (960, 372), (870, 392)], 2)
    p.rust(300, 480, 30, 3, 1, .5).rust(560, 520, 30, 4, 3).rust(980, 500, 32, 5, 1.4).rust(326, 200, 20, 6, .8)
    finish(n, 'A', p, post.rust(966, 200, 20, 7, .8).turn(-68, 966, 250, dx=-250, dy=120))
    p = load(n); arm = p.take(box(296, 128, 358, 420))            # B: one arm fallen out of its post, the beam rusted through
    p.cut(box(270, 90, 380, 238), 11, amp=2).fill(box(296, 236, 358, 420), INSIDE).hole([(600, 410), (740, 404), (760, 480), (640, 492)], 12).cut([(1000, 380), (1070, 380), (1070, 580), (960, 580)], 13)
    p.rust(300, 490, 32, 14, 1.4).rust(480, 520, 28, 15, 3).rust(966, 300, 20, 16, .8).rust(900, 480, 28, 17, 1.6)
    finish(n, 'B', p, arm.rust(326, 330, 20, 18, .8).turn(-78, 326, 274, dx=170, dy=236))

BELL = oval(384, 300, 168, 166, 180, 360) + [(566, 400), (556, 440), (520, 490), (460, 522), (384, 534), (308, 522), (248, 490), (212, 440), (202, 400)]
def diving_bell(n):
    shell = BELL[:21] + [(410, 134), (384, 122), (358, 134)] * 0 + BELL[21:]
    def frame():
        p = load(n); b = p.take(shell)
        p.cut(oval(384, 150, 90, 40, 180, 360) + [(474, 152), (294, 152)], 1, amp=1)
        p.fill(shell, INSIDE)
        for x in range(236, 560, 40): p.fill(box(x, 172, x + 14, 525), '#2c2d2e')
        return p.fill(box(150, 330, 620, 344), STEEL), b
    p, b = frame()                                                # A: still in its cradle, leaning, dome holed
    p.cut([(560, 110), (680, 110), (680, 300), (600, 270), (590, 170)], 2)
    b.hole([(420, 220), (510, 230), (530, 330), (460, 350), (410, 290)], 3, amp=11, step=20).hole([(340, 470), (430, 470), (424, 512), (344, 512)], 4, edge=None)
    b.rust(270, 300, 34, 5, 1, .7).rust(480, 460, 32, 6, 2).rust(300, 180, 24, 7)
    p.rust(150, 420, 26, 8, .8).rust(420, 545, 26, 9, 3).rust(560, 630, 28, 10, 2)
    finish(n, 'A', p, b.turn(-9, 384, 480, dx=-4, dy=6))
    p, b = frame()                                                # B: rolled out over the broken front rail
    p.cut([(330, 530), (560, 530), (540, 680), (350, 680)], 11).cut([(100, 110), (230, 110), (200, 180), (100, 220)], 12)
    p.rust(600, 420, 26, 13, .8).rust(200, 640, 28, 14, 2).rust(600, 590, 26, 15, 1).rust(330, 156, 22, 16, 3)
    b.cut([(180, 240), (260, 200), (290, 300), (230, 360), (180, 360)], 17, inside=FAR).rust(420, 330, 36, 18, 1.4).rust(470, 480, 28, 19, 2).rust(330, 220, 26, 20)
    finish(n, 'B', p, b.turn(68, 384, 340, dx=36, dy=84, scale=.92))
    p, b = frame()                                                # C: dome smashed, only the lower shell left in the cradle
    b.cut([(180, 60), (600, 60), (600, 320), (500, 380), (420, 330), (330, 400), (180, 330)], 21, inside=FAR, rim=30, amp=15, step=26)
    p.cut([(90, 560), (260, 560), (240, 680), (90, 680)], 22)
    p.rust(610, 300, 26, 23, .8).rust(420, 640, 30, 24, 2.4).rust(300, 545, 24, 25, 3); b.rust(280, 450, 32, 26, 1.4).rust(500, 460, 30, 27, 1.2)
    lid = load(n).take(oval(384, 250, 100, 92), 28).rust(420, 290, 28, 29)
    finish(n, 'C', p, b, lid.turn(-35, 384, 250, dx=170, dy=300, scale=.8))


def shuttle_boat(n):
    p = load(n)                                                   # A: aground, side stove in, windows gone
    p.hole([(330, 470), (420, 440), (436, 540), (360, 590)], 1, amp=11, step=20).cut([(40, 200), (110, 210), (120, 330), (90, 400), (40, 400)], 2, inside=FAR)
    p.hole([(222, 140), (294, 140), (290, 230), (228, 236)], 3, edge=None)
    p.rust(140, 480, 32, 4, 1, .5).rust(256, 620, 32, 5, 1, .6).rust(400, 200, 26, 6, 1).rust(120, 110, 24, 7).rust(210, 380, 20, 8)
    finish(n, 'A', p.turn(8, 256, 384))
    side = [(372, 40), (480, 40), (480, 420), (400, 420), (372, 330)]                   # B: one side float torn off
    p = load(n); q = p.take(side)
    p.cut(side, 11).hole([(150, 520), (220, 500), (240, 580), (170, 600)], 12)
    p.rust(110, 300, 30, 13, 1, .6).rust(256, 620, 30, 14, 1, .6).rust(350, 520, 28, 15, 1).rust(256, 200, 22, 16)
    finish(n, 'B', p.turn(-5, 256, 400, dx=-24), q.cut(box(340, 20, 394, 440), 18, amp=2).rust(420, 160, 26, 17, 1, .6).turn(19, 420, 230, dx=58, dy=60))
    p = load(n)                                                   # C: gutted hull, bow crushed
    p.cut([(140, 800), (190, 640), (260, 670), (320, 600), (420, 610), (420, 800)], 21, inside=FAR, rim=26, amp=15, step=26)
    p.hole([(180, 130), (336, 130), (336, 420), (300, 480), (214, 480), (180, 420)], 22, amp=12, step=26)
    for y in (190, 260, 330, 400): p.fill(box(190, y, 326, y + 12), STEEL)
    p.rust(120, 420, 34, 23, 1, .5).rust(400, 360, 32, 24, 1, .5).rust(370, 540, 26, 25).rust(130, 180, 24, 26)
    finish(n, 'C', p.turn(-26, 256, 384))


TOWER = [(312, 82), (456, 82), (470, 105), (494, 190), (532, 262), (536, 366), (456, 502), (312, 502), (234, 366), (238, 262), (276, 190), (300, 105)]
def active_sonar(n):
    def base():
        p = load(n); t = p.take(TOWER)
        p.cut(box(260, 40, 510, 190), 1, amp=1).fill(TOWER, INSIDE).fill(box(234, 330, 536, 346), STEEL).fill(box(376, 190, 392, 502), STEEL)
        return p, t
    p, t = base()                                                 # A: leaning, one array panel out
    t.fill(box(322, 212, 446, 318), INSIDE).fill(box(378, 212, 388, 318), STEEL).cut([(420, 60), (500, 60), (500, 180), (450, 150)], 2, inside=FAR)
    t.rust(300, 420, 30, 3, 1, .5).rust(470, 330, 26, 4, 1, .6).rust(360, 480, 22, 5, 2.4)
    p.rust(220, 520, 28, 6, 2).rust(560, 260, 24, 7, .8).cut([(520, 520), (600, 500), (600, 620), (500, 620)], 8)
    finish(n, 'A', p, t.turn(-7, 384, 480))
    p, t = base()                                                 # B: thrown off its mount
    t.hole([(340, 350), (430, 340), (430, 420), (350, 430)], 11).cut([(220, 240), (300, 230), (280, 330), (220, 360)], 12, inside=FAR).rust(440, 170, 28, 13, 1).rust(400, 480, 26, 14, 2).rust(470, 400, 24, 15)
    p.rust(230, 230, 26, 16).rust(330, 560, 26, 17, 2.4).rust(540, 460, 26, 18, .8)
    finish(n, 'B', p, t.turn(58, 384, 330, dx=70, dy=24, scale=.92))
    p, t = base()                                                 # C: upper half sheared off
    t.cut([(200, 40), (570, 40), (570, 300), (470, 330), (380, 270), (300, 340), (200, 300)], 21, inside=FAR, rim=28, amp=14, step=24)
    p.cut([(160, 160), (280, 160), (250, 240), (160, 270)], 22).rust(560, 500, 28, 23, .8).rust(260, 560, 26, 24, 2.4); t.rust(300, 420, 30, 25, 1).rust(480, 400, 28, 26, 1, .5)
    finish(n, 'C', p, t)


DISH = oval(320, 138, 268, 142)
def passive_sonar(n):
    def base():
        p = load(n); d = p.take(DISH)
        p.cut(box(-60, -60, 700, 215), 1, amp=2).cut(box(-60, 200, 184, 246), 1, amp=1).cut(box(456, 200, 700, 246), 1, amp=1).fill(box(180, 200, 460, 280), INSIDE).fill(box(290, 214, 350, 290), STEEL)
        return p, d
    p, d = base()                                                 # A: dish bitten and holed
    d.cut([(470, -40), (640, -40), (640, 170), (540, 140), (500, 60)], 2).hole([(150, 100), (240, 90), (250, 160), (180, 190)], 3)
    d.rust(420, 230, 32, 5, 2.4).rust(100, 160, 26, 6, 1.6).rust(420, 90, 24, 7); p.rust(220, 440, 28, 8, 2).rust(420, 380, 24, 9)
    finish(n, 'A', p, d.turn(7, 320, 230))
    p, d = base()                                                 # B: dish fallen in front of its mount
    d.cut([(20, 160), (120, 150), (170, 300), (20, 300)], 11).rust(440, 90, 32, 12, 2).rust(300, 240, 28, 13, 3).rust(200, 90, 24, 14)
    p.rust(420, 440, 28, 15, 2).rust(210, 260, 24, 16, 1)
    finish(n, 'B', p.turn(0, 0, 0, dy=-30), d.turn(-34, 320, 138, dx=-50, dy=278, scale=.8))
    p, d = base()                                                 # C: the dish rusted through to its ribs
    d.hole([(200, 40), (420, 30), (500, 110), (440, 200), (300, 226), (170, 170)], 21, amp=15, step=26)
    for x, y in ((180, 60), (320, 20), (470, 70), (500, 190), (320, 250), (150, 190)):
        l = ((x - 320) ** 2 + (y - 130) ** 2) ** .5; u, v = -(y - 130) / l * 6, (x - 320) / l * 6
        d.fill([(320 + u, 130 + v), (x + u, y + v), (x - u, y - v), (320 - u, 130 - v)], '#5a5753')
    d.cut([(30, 40), (130, 20), (120, 90), (40, 120)], 22).rust(130, 180, 30, 23, 2).rust(500, 200, 28, 24, 2).rust(330, 256, 24, 25, 3)
    p.rust(240, 380, 26, 26, 2).rust(420, 450, 26, 27, 2)
    finish(n, 'C', p, d.turn(-6, 320, 200))

def keel(n):
    p = load(n)                                                   # A: rails gone, a corner crushed
    p.cut(box(170, 70, 470, 112), 1, amp=2).cut([(420, 440), (540, 420), (540, 560), (400, 560)], 2).cut([(456, 100), (540, 100), (540, 230), (470, 200)], 3)
    p.rust(150, 300, 24, 4, .8).rust(240, 505, 24, 5, 2.6).rust(300, 200, 22, 6, 2).rust(480, 340, 22, 7, .8).rust(300, 420, 18, 8, 2.4)
    finish(n, 'A', p)
    p = load(n); brace = p.take(box(186, 226, 456, 384), 21, 5)   # B: opened up, the brace hanging out
    p.fill(box(180, 180, 460, 384), INSIDE, 22, 5).fill(box(226, 180, 238, 384), STEEL).fill(box(400, 180, 412, 384), STEEL).cut([(110, 90), (200, 80), (180, 200), (110, 230)], 23)
    p.rust(480, 200, 24, 24, .8).rust(150, 460, 24, 25, 1).rust(400, 505, 24, 26, 2.6)
    finish(n, 'B', p, brace.rust(230, 360, 20, 27, 2).rust(410, 240, 18, 28).turn(27, 320, 305, dx=34, dy=74, scale=.95))


def helm(n):
    p = load(n)                                                   # A: desk broken open, a corner gone
    p.hole([(420, 270), (620, 250), (660, 380), (560, 450), (410, 420)], 1, amp=13, step=26).fill(box(500, 270, 514, 430), STEEL).cut([(800, 60), (960, 60), (960, 300), (870, 250), (830, 170)], 2)
    p.rust(190, 540, 40, 3, 2).rust(760, 560, 40, 4, 2.4).rust(230, 260, 34, 5, 1.6).rust(480, 640, 28, 6, 3)
    finish(n, 'A', p)
    p = load(n); top = p.take(box(130, 206, 890, 545))            # B: desk top torn off, empty cabinet below
    p.fill(box(150, 220, 874, 530), INSIDE)
    for x in (300, 506, 712): p.fill(box(x, 220, x + 16, 530), STEEL)
    p.cut([(100, 480), (230, 540), (210, 700), (100, 700)], 21).rust(800, 590, 36, 22, 2).rust(400, 610, 32, 23, 3).rust(140, 330, 24, 24, .6)
    top.cut([(120, 180), (420, 180), (380, 320), (470, 420), (400, 560), (120, 560)], 25).rust(800, 480, 36, 26, 2).rust(600, 260, 32, 27, 2)
    finish(n, 'B', p, top.turn(17, 660, 380, dx=10, dy=70, scale=.95))


def platform_pillar(n):
    core = box(192, 100, 448, 382)
    p = load(n)                                                   # A: a corner broken away, core rusted through
    p.cut([(400, 0), (640, 0), (640, 240), (470, 210), (440, 130)], 1, inside=FAR).hole([(250, 190), (370, 180), (390, 290), (300, 330), (240, 280)], 2, amp=12, step=24)
    p.rust(170, 400, 32, 3, 1.4).rust(400, 430, 32, 4, 2.4).rust(160, 180, 26, 5, .8).rust(300, 480, 24, 6, 3)
    finish(n, 'A', p)
    p = load(n)                                                   # B: the core gone, the front rail eaten away at one end
    p.fill(core, INSIDE, 11, amp=4).fill(box(192, 232, 448, 246), STEEL).fill(box(312, 100, 328, 382), STEEL)
    p.cut([(60, 400), (190, 412), (262, 470), (250, 560), (60, 560)], 12, inside=FAR)
    p.rust(160, 200, 30, 13, .8).rust(480, 160, 28, 14, .8).rust(420, 420, 30, 15, 2.4).rust(480, 480, 26, 16, 1.4)
    finish(n, 'B', p)

DRAW = {'CrabPot': crab_pot, 'Pump': pump, 'Pressurizer': pressurizer, 'RopeAnchor': rope_anchor, 'SmallKeel': small_keel, 'BoardingCraft': boarding_craft,
        'SurfaceThruster': surface_thruster, 'HullCrane': hull_crane, 'DivingBell': diving_bell, 'ShuttleBoat': shuttle_boat, 'ActiveSonar': active_sonar,
        'PassiveSonar': passive_sonar, 'Keel': keel, 'Helm': helm, 'PlatformPillar': platform_pillar}
def draw(name): DRAW[name](name)
if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(4) as pool: list(pool.map(draw, ONLY or DRAW))
