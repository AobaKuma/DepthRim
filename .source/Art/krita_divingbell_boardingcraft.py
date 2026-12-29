# Diving bell and boarding craft. Run inside Krita with the rimworld-texture-art skill's krita_run.py (start, then texture_flush).
# References (looked at, not traced): the open "wet" bell of the Diving Museum in Gosport and the SWCS swimmer delivery vehicle,
# both on Wikimedia Commons. The drawing language is the mod's own: DR_Lifeboat (pale painted hull seen from above, soft chine shadow,
# navy windows, rails on short posts), DR_Keel and DR_HullRack (sand tubes fading down, slate deck, navy front edge), DR_PumpSmall (blue steel).
W1, W2, W3, W4, W5 = '#f0f0f0', '#e0e0e0', '#c6c6c6', '#a9a9a9', '#868686'   # paint, light to dark
RAIL, POST, GROOVE = '#9b9b9b', '#5f5f5f', '#7b7b7b'
NAVY, NAVYL = '#363c55', '#47506e'
ST, STL, STD, STX = '#5a6872', '#74848e', '#47535c', '#333c44'              # blue steel
SL, SLL, EDGE, DARK = '#4f535f', '#626774', '#37384b', '#25262e'            # slate deck, its rim, front edge, openings
Y, YD, YX = '#b8a772', '#978757', '#6b6045'                                 # sand tubes
OUT = .04                                                                   # outline in cells, as on the lifeboat and the hull rack
HERE = 'translate(0 0)'


def grad(p, stops, x=0, y=1):
    """A polygon with a linear gradient over its bounding box: stops are (0-1, colour); x, y is the direction."""
    GRADIENTS[0] += 1
    g = 'grad%d' % GRADIENTS[0]
    s = ''.join('<stop offset="%g" stop-color="%s"/>' % q for q in stops)
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%g" y2="%g">%s</linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, x, y, s, pts(p), g)
def veil(p, color, alpha): return '<polygon points="%s" fill="%s" fill-opacity="%g"/>' % (pts(p), color, alpha)
def soft(shape, color, steps=9, alpha=.16):
    """A shadow with a soft edge: shape(t) gives the polygon for t from 0 (widest) to 1 (core)."""
    return ''.join(veil(shape(i / (steps - 1)), color, alpha) for i in range(steps))
def rounded(x0, y0, x1, y1, r):
    return [(cx + r * cos(a + k * pi / 12), cy + r * sin(a + k * pi / 12)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, pi / 2), (x0 + r, y0 + r, pi), (x1 - r, y0 + r, 3 * pi / 2)) for k in range(7)]
def dot(x, y, r, c): return poly(ellipse(x, y, r, r, 20), c)
def bezier(p0, p1, p2, p3, n=14):
    return [tuple((1 - t) ** 3 * p0[j] + 3 * (1 - t) ** 2 * t * p1[j] + 3 * (1 - t) * t * t * p2[j] + t ** 3 * p3[j] for j in (0, 1)) for t in (k / n for k in range(n + 1))]


# ================================================================ diving bell: 768 px = 3 x 3 cells, the 2 x 2 footprint is 128..640.
# The cable is drawn from 0.9 cell above the centre (DivingBell.cs), which is y = 154 here: the eye of the lifting yoke.
# Orthographic view, as on DR_Pressurizer (its round top is .95 as high as wide): every level circle is flattened by the same K, uprights
# stay parallel, and heights are plain pixels up the picture. Place parts with level(), wall() and upright(), never by eye.
K = .92
C, R, FLARE = 384, 166, 14                                       # radius at the shoulder, and how much wider the lower rim is
CAP, DROP, DOME = 298, 70, 46                                   # centre of the shoulder circle, height of the wall, height of the dome
def level(x, y, r, a0=0, a1=360, n=48): return [(x + r * cos((a0 + (a1 - a0) * i / n) * pi / 180), y + r * K * sin((a0 + (a1 - a0) * i / n) * pi / 180)) for i in range(n + 1)]
def wall(u, v): r = R + FLARE * v / DROP; return C + r * sin(u * pi / 180), CAP + v + r * K * cos(u * pi / 180)      # u: degrees round from the front, v: down from the shoulder
def panel(u0, u1, v0, v1, n=14): return [wall(u0 + (u1 - u0) * i / n, v0) for i in range(n + 1)] + [wall(u1 - (u1 - u0) * i / n, v1) for i in range(n + 1)]
def upright(x, y, r, h, dome):                                  # a standing cylinder on (x, y) with a domed top: its outline
    top = (r * r * K * K + dome * dome) ** .5
    return [(x + r * cos(a * pi / 24), y - h - top * sin(a * pi / 24)) for a in range(25)] + [(x - r * cos(a * pi / 24), y + r * K * sin(a * pi / 24)) for a in range(25)]
def on_dome(x, r=0): return CAP - DOME * (1 - (x * x + r * r) / R ** 2) ** .5                  # picture height of the dome above (x, r)

RIM = R + FLARE
SIL = (R * R * K * K + DOME * DOME) ** .5
body = [(C + R * cos(a * pi / 30), CAP - SIL * sin(a * pi / 30)) for a in range(31)] + [(C - RIM * cos(a * pi / 30), CAP + DROP + RIM * K * sin(a * pi / 30)) for a in range(31)]
skirt = level(C, CAP + DROP + 10, RIM + 6, 0, 180) + level(C, CAP + DROP - 4, RIM + 6, 180, 360)
# The stand is a steel frame in two levels: the bright upper bars carry the bell, and between them the lower level shows, the same steel
# in shade (floor grating, bearers, the rear row of braces). The front face has no highlights, each bar is one plain colour.
# Nothing is see-through; keep the lower level dim so the upper bars read first.
DIM, DIML, DEEP = '#3a3f4a', '#474d59', '#23262e'
IRON, IRONL, IROND = '#5d636e', '#7a818d', '#424752'
flip = lambda p: [(2 * C - x, y) for x, y in p]
pair = lambda p: [p, flip(p)]
back_rail, front_rail = corners(136, 152, 632, 172), corners(136, 528, 632, 550)
side_rail, plate, arm_side = pair(corners(136, 152, 156, 550)), pair(corners(150, 172, 210, 344)), pair(corners(150, 436, 236, 460))
legs = pair(corners(134, 548, 158, 636)) + [corners(372, 548, 396, 636)]
struts = pair([(158, 610), (158, 628), (178, 628), (372, 566), (372, 550), (346, 550)])
sill = corners(128, 624, 640, 646)
under = corners(136, 160, 632, 640)
feet = [corners(x, 634, x + 48, 652) for x in (122, 360, 598)]
yoke = [[(C + s * 98, on_dome(98) + 9), (C + s * 76, on_dome(76) + 13), (C + s * 6, 178), (C + s * 6, 132), (C + s * 16, 132), (C + s * 26, 142), (C + s * 26, 168)] for s in (-1, 1)]
eye = ellipse(C, 154, 28, 26)
shapes = [body, skirt, under, back_rail, front_rail, sill, eye] + side_rail + plate + arm_side + legs + struts + feet + yoke

below = poly(under, DEEP) + ''.join(box(156, y, 612, y + 7, '#2f333d') for y in range(182, 528, 22))                              # floor grating
below += ''.join(box(x, 172, x + 16, 528, DIM) + box(x, 172, x + 5, 528, DIML) for x in (222, 530)) + ''.join(box(156, y, 612, y + 16, DIM) + box(156, y, 612, y + 5, DIML) for y in (384, 494))
below += box(156, 596, 612, 626, '#2f333d') + ''.join(box(x, 596, x + 6, 626, DEEP) for x in range(178, 600, 22)) + box(156, 592, 612, 599, DIM)   # the grating again, seen under the front rail
below += ''.join(line('M %g 556 L %g 622' % q, DIM, 13) for q in ((162, 366), (606, 402)))               # rear braces, crossing the front ones
stand = below + ''.join(poly(p, IROND) for p in struts) + ''.join(box(x, 548, x + 24, 636, IRON) + box(x, 548, x + 24, 560, IROND) for x in (134, 372, 610))
stand += poly(sill, IROND) + box(128, 624, 640, 635, IRON) + ''.join(poly(p, STX) + box(p[0][0], 634, p[1][0], 642, IROND) for p in feet)
stand += ''.join(box(x, 436, x + 86, 460, IROND) + box(x, 436, x + 86, 452, IRON) + box(x, 436, x + 86, 440, IRONL) for x in (150, 532))
racks = ''.join(box(x, 172, x + 60, 344, IROND) + box(x + 4, 172, x + 56, 336, STX) for x in (150, 558))      # brackets that carry the bottles
for x in (183, 585):
    for y in (238, 308):                                        # upright bottles from back to front, all from the same drawing
        shape = upright(x, y, 21, 22, 9)
        racks += veil(level(x, y + 6, 24), '#101116', .4) + poly([(px, py + 3) for px, py in shape], STX)
        racks += grad(shape, ((0, STX), (.3, ST), (.6, STD), (1, STX)), 1, 0)
        racks += poly(level(x, y - 25, 21), STL) + poly(level(x - 3, y - 30, 14), '#84959f') + poly(level(x, y - 21, 21, 0, 180) + level(x, y - 25, 21, 180, 0), STX)
        racks += poly(level(x, y - 30, 10), STX) + poly(level(x, y - 34, 7.5), '#c2ced5')
racks += ''.join(box(x, 326, x + 60, 340, YD) + box(x, 324, x + 60, 332, Y) for x in (150, 558))
ring = grad(skirt, ((0, STD), (.3, STL), (.6, ST), (1, STX)), 1, 0) + poly(level(C, CAP + DROP + 10, RIM + 6, 0, 180) + level(C, CAP + DROP + 3, RIM + 6, 180, 0), STX)
hull = grad(body, ((0, W5), (.12, W3), (.34, W2), (.6, W3), (.86, W4), (1, W5)), 1, 0)                 # the upright wall
dome = [(C + R * cos(a * pi / 30), CAP - SIL * sin(a * pi / 30)) for a in range(31)] + level(C, CAP, R, 180, 0)
hull += poly(dome, W3) + ''.join(veil(level(C - 14 * t, CAP - 8 - 30 * t, R * (1 - .72 * t) - 4), '#ffffff', .032) for t in (k / 39 for k in range(40)))
hull += poly(level(C, CAP, R, 0, 180) + level(C, CAP + 6, R, 180, 0), W5)      # shoulder seam, lower band
hull += ''.join(poly(level(*wall(u, 57), 4.5), '#6f6f6f') for u in (-74, -58, -42, -28, 28, 42, 58, 74))
hatch = poly(level(C, on_dome(0) + 6, 62), W4) + poly(level(C, on_dome(0), 62), STD) + poly(level(C, on_dome(0) - 3, 55), ST)
hatch += ''.join(dot(C + 46 * cos(a * pi / 180), on_dome(0) - 3 + 46 * K * sin(a * pi / 180), 4, STX) for a in range(0, 360, 45))
pads = ''.join(poly(level(C + s * 87, on_dome(87) + 8, 18), W5) + poly(level(C + s * 87, on_dome(87) + 5, 18), STD) for s in (-1, 1))
lift = pads + poly(yoke[0], STL) + poly(yoke[1], ST) + poly(eye, ST) + poly(ellipse(C, 151, 23, 21), STL) + dot(C, 154, 11, DARK)
port = poly(panel(-21, 21, 9, 66), W4) + poly(panel(-21, 21, 6, 61), W1) + poly(panel(-15.5, 15.5, 15, 52), W5) + poly(panel(-13.5, 13.5, 19, 52), NAVY)
port += veil([wall(-7, 52), wall(-1, 19), wall(5, 19), wall(-1, 52)], '#8a96b8', .35) + ''.join(dot(*wall(u, v), 3.5, W5) for u in (-18.5, 0, 18.5) for v in (11, 57))
side = poly(panel(34, 50, 10, 50), STD) + poly(panel(34, 50, 10, 44), ST) + poly(panel(37, 47, 17, 22), '#d8dcde') + poly(panel(37, 43, 27, 32), '#d8dcde')
side += ''.join(poly(panel(a, b, 18, 40), '#858585') for a, b in ((-56, -53.5), (-51.5, -49), (-46.5, -42), (-40.5, -38.5), (-37, -34.5)))        # stencilled number
rails = poly(back_rail, YD) + box(136, 152, 632, 164, Y)
rails += ''.join(box(x, 152, x + 20, 550, YD) + box(x + dx, 152, x + dx + 14, 550, Y) for x, dx in ((136, 0), (612, 6)))
front = poly(front_rail, YD) + box(136, 528, 632, 541, Y) + ''.join(box(x, 528, x + 6, 550, YX) for x in (166, 360, 402, 596))
px = OUT * 256
d, n = document('DR_DivingBell', 768, [stroked('Bell', shapes, px, HERE, ('Steel stand', stand, HERE), ('Rear and side rails', rails, HERE), ('Bottles', racks, HERE),
    ('Skirt', ring, HERE), ('Chamber', hull, HERE), ('Hatch and yoke', hatch + lift, HERE), ('Fittings', port + side, HERE), ('Front rail', front, HERE))])
export(d, n, TEX + '/Building/Misc/DR_DivingBell.png'); save(d, n, 'DR_DivingBell')


# ================================================================ boarding craft: 896 x 640 px = 4.2 x 3 cells, bow to the right.
bow_top = bezier((520, 156), (620, 156), (680, 186), (736, 232))
bow_low = bezier((736, 404), (690, 456), (640, 486), (560, 486))
hull = [(150, 188), (176, 156)] + bow_top + bow_low + [(196, 486), (196, 474), (150, 466)]
chine = lambda t: [(150, 398 + 22 * t), (500, 398 + 22 * t)] + bezier((500, 398 + 22 * t), (600, 398 + 22 * t), (680, 372 + 20 * t), (736, 306 + 26 * t)) + bow_low + [(196, 486), (196, 474), (150, 466)]
collar, gasket = rounded(760, 208, 812, 428, 8), rounded(806, 220, 830, 416, 6)
neck = corners(728, 236, 766, 400)
cradle = [(672, 180), (812, 180), (812, 460), (672, 460)]          # guide frame behind collar and clamps: no slivers of ground between them
foot = rounded(634, 446, 700, 488, 6)
fin = [(96, 196), (110, 92), (170, 92), (226, 160), (226, 200)]
claw = lambda y, s: [(646, y - s * 14), (838, y - s * 14), (858, y + s * 2), (858, y + s * 36), (840, y + s * 40), (832, y + s * 14), (646, y + s * 14)]   # s: 1 hooks down, -1 hooks up
far, near = claw(174, 1), claw(466, -1)
def pod(y, h):                                                   # a ducted thruster: nozzle, steel casing, painted cowl
    nozzle, case = [(52, y + 10), (76, y), (76, y + h), (52, y + h - 10)], corners(76, y, 150, y + h)
    cowl = [(150, y - 6), (270, y - 6), (318, y + h * .32), (318, y + h * .62), (270, y + h + 6), (150, y + h + 6)]
    art = grad(nozzle, ((0, STD), (.3, STD), (1, DARK))) + ''.join(box(56, y + h * k, 76, y + h * k + 6, DARK) for k in (.28, .5, .72))
    art += grad(case, ((0, ST), (.28, STL), (.6, ST), (1, STX))) + box(94, y, 102, y + h, STD) + box(136, y, 150, y + h, STX) + box(108, y + 14, 130, y + 20, '#a9b8c1')
    art += grad(cowl, ((0, W3), (.25, W1), (.55, W2), (1, W5))) + box(150, y - 6, 158, y + h + 6, W4)
    art += line('M 236 %g L 236 %g' % (y + 2, y + h - 2), W4, 4) + ''.join(box(x, y + h * .56, x + 9, y + h * .56 + 20, GROOVE, 3) for x in (178, 194, 210))
    return [nozzle, case, cowl], art
pod_far, art_far = pod(174, 70)
pod_near, art_near = pod(416, 92)
stern = corners(96, 214, 176, 452)
shapes = [hull, cradle, foot, collar, gasket, neck, fin, far, near, stern] + pod_far + pod_near

tail = poly(stern, DARK) + ''.join(box(x, 236, x + 10, 440, POST) for x in (104, 124, 144)) + box(96, 300, 160, 346, ST) + box(96, 300, 160, 312, STL)
tail += grad(fin, ((0, W2), (1, W4))) + poly([(170, 92), (226, 160), (226, 200), (212, 200), (212, 166), (160, 104), (110, 104), (110, 92)], W3)
tail += ''.join(box(x, 126, x + w, 140, GROOVE) for x, w in ((118, 6), (128, 10), (142, 5), (151, 18), (173, 6)))
arm = lambda p, y, lit, dim: poly(p, dim) + box(646, y - 14, 832, y, lit) + box(700, y - 14, 708, y + 14, YX) + box(796, y - 14, 804, y + 14, YX)
front = poly(cradle, STX) + arm(far, 174, YD, YX)
front += grad(neck, ((0, STD), (.3, ST), (1, STX))) + ''.join(box(x, 236, x + 6, 400, STX) for x in (738, 751))
front += grad(gasket, ((0, STD), (.4, '#3f4a52'), (1, DARK))) + ''.join(box(820, y, 830, y + 16, '#a9b8c1') for y in (238, 274, 310, 346, 382))
front += grad(collar, ((0, ST), (.25, STL), (.55, ST), (1, STX))) + box(772, 208, 778, 428, STD) + ''.join(dot(794, y, 5, STX) for y in (232, 276, 318, 360, 404))
skin = poly(hull, W2)
skin += poly([(150, 188), (176, 156)] + bow_top + [(736, 252)] + bezier((700, 232), (650, 196), (600, 186), (520, 186)) + [(176, 186), (150, 214)], W3)   # far side of the deck
skin += soft(chine, '#7a7a7a', 9, .11) + soft(lambda t: [(196, 448 + 22 * t), (560, 448 + 22 * t), (640, 430 + 22 * t)] + bow_low[4:] + [(196, 486)], '#555555', 6, .08)
skin += line('M 176 398 L 500 398', W4, 5) + ''.join(box(x, 392, x + 7, 404, POST, 3) for x in range(344, 500, 38))
skin += poly(rounded(186, 238, 262, 334, 6), W3) + poly(rounded(192, 244, 256, 328, 4), W2) + ''.join(box(200, y, 248, y + 6, W4) for y in range(254, 322, 13))
skin += line('M 664 206 L 664 430', W4, 4)
skin += ''.join(line('M %g %g L %g %g' % q, W4, 9) for q in ((640, 206, 646, 222), (610, 390, 622, 402))) + poly(rounded(520, 432, 600, 458, 5), W5) + ''.join(box(x, 432, x + 6, 458, POST) for x in (538, 556, 574))
# deckhouse: roof, its near wall with windows, and the wrap-around windscreen
house = [(288, 214), (540, 214)] + bezier((540, 214), (596, 214), (622, 244), (622, 284)) + bezier((622, 284), (622, 326), (596, 358), (540, 358)) + [(288, 358)]
roof = [(296, 220), (524, 220)] + bezier((524, 220), (566, 220), (586, 246), (586, 276)) + bezier((586, 276), (586, 306), (566, 330), (524, 330)) + [(296, 330)]
glass = bezier((548, 222), (592, 226), (614, 254), (614, 284)) + bezier((614, 284), (614, 318), (592, 344), (548, 350)) + bezier((548, 326), (574, 316), (588, 300), (588, 276)) + bezier((588, 276), (588, 250), (574, 234), (548, 226))
cabin = poly([(x + 4, y + 10) for x, y in house], W4) + poly(house, W3) + poly(glass, NAVY) + poly(corners(584, 276, 616, 284), W3)
cabin += poly(roof, W1) + ''.join(poly([(x, 336), (x + 72, 336), (x + 72, 351), (x, 351)], NAVY) for x in (306, 388, 470))
cabin += poly(corners(306, 232, 400, 318), W2) + poly(corners(412, 232, 506, 318), W2) + poly(corners(318, 244, 388, 306), W1) + poly(corners(424, 244, 494, 306), W1)
cabin += ''.join(box(x, 230, x + 5, 320, GROOVE) for x in (300, 401, 409, 508))
cabin += ''.join(box(x, 268, x + 24, 275, GROOVE, 3) for x in (341, 447))
cabin += dot(546, 280, 25, W4) + dot(546, 275, 25, '#ffffff') + line('M 538 275 L 554 275', GROOVE, 6)
rails = ''.join(box(x, 194, x + 9, 210, POST, 3) + box(x, 366, x + 9, 382, POST, 3) for x in (304, 368, 432, 496))
rails += line('M 540 200 L 282 200', RAIL, 10) + line('M 540 370 L 282 370', RAIL, 10)
piston = line('M 664 450 L 764 404', STX, 14) + line('M 706 431 L 764 404', '#a9b8c1', 7)
reach = poly(foot, W4) + poly(rounded(634, 446, 700, 480, 6), W3) + arm(near, 466, Y, YD) + dot(668, 466, 9, YX)
px = OUT * 896 / 4.2
d, n = document('DR_BoardingCraft', (896, 640), [stroked('Craft', shapes, px, HERE, ('Stern', tail, HERE), ('Far thruster', art_far, HERE), ('Boarding collar', front, HERE),
    ('Hull', skin, HERE), ('Deckhouse', cabin + rails, HERE), ('Near thruster', art_near, HERE), ('Clamp', piston + reach, HERE))])
export(d, n, TEX + '/Building/Misc/DR_BoardingCraft.png'); save(d, n, 'DR_BoardingCraft')
