"""DepthRim seabed plants, corals and other sessile life. Drawn with the rimworld-flora-art skill (flora_run.py); see README.md here."""


def root(R, dx, y=GROUND - 6, rise=.3):
    """Height of a root dx beside the middle: the outer ones stand further back, so a clump never ends in one straight line."""
    return y - abs(dx) * rise + R.uniform(-7, 5)


def branches(R, x, y, angle, length, width, levels, spread=32, shrink=.74, taper=.72, bend=18, kids=2, tips=None):
    """Limbs of a branching colony, trunk first; tips collects the end points (x, y, angle, width)."""
    line = curve(x, y, angle, length, R.uniform(-bend, bend), 7)
    out = [ribbon(line, lambda t: width * (1 - (1 - taper) * t))]
    ex, ey = line[-1]
    a = heading(line, 7)
    if not levels:
        if tips is not None: tips.append((ex, ey, a, width * taper))
        return out
    for i in range(kids):
        side = (i - (kids - 1) / 2) * 2 / max(1, kids - 1)
        out += branches(R, ex, ey, a + side * spread * R.uniform(.7, 1.25), length * shrink * R.uniform(.82, 1.12), width * taper, levels - 1, spread, shrink, taper, bend, kids, tips)
    return out


# ---------------- kelp forest

@species('Kelp', variants=4, px=256)
def kelp(a):
    R = a.R
    a.low = .3
    count = R.choice((3, 4))
    drift = R.choice((-1, 1))              # the whole plant leans with the current
    for s in range(count):
        depth = .76 + .24 * s / (count - 1)
        spread = ([-78, 70, -8] if count == 3 else [-96, 92, -34, 36])[s] + R.uniform(-10, 10)
        line = curve(256 + spread * .22, GROUND - 14, 90 - spread * .16, R.uniform(395, 440) - abs(spread) * .5, -drift * R.uniform(4, 16), 24, 17, R.uniform(0, 6))
        a.part(ribbon(line, lambda t: 10 - 4 * t), '#8a7433', 4.5, depth=depth, light=1.05)
        side = R.choice((-1, 1))
        for i in range(4, 24, 3):
            side = -side
            px, py = line[i]
            h, t = heading(line, i), i / 24
            up = curve(px, py, h - side * R.uniform(40, 60), R.uniform(118, 146) * (1.05 - .35 * t), side * R.uniform(10, 30) + drift * 14, 14, 24, R.uniform(0, 6))
            a.part(leaf(up, 23 - 4 * t, .34, .3), R.choice(('#828a38', '#75803a', '#94913f')), 4.5, depth=depth, light=1.2)
            a.detail(oval(up[1][0], up[1][1], 11, 8.5, heading(up, 1)), '#bda650', 4, depth)
        for k in (-20, 14): a.part(leaf(curve(line[-1][0], line[-1][1], heading(line, 24) + k, 88, k, 10, 18), 19, .34, .3), '#94913f', 4.5, depth=depth)
    a.layer('holdfast')
    for i in range(7):
        a.part(ribbon(curve(256 + (i - 3) * 6, GROUND - 24, -90 + (i - 3) * 22, 34, (3 - i) * 8, 6), lambda t: 13 - 6 * t), '#6f5c2f', 5, light=1.05)


@species('Seagrass', variants=3)
def seagrass(a):
    R = a.R
    a.rimless(1.9)
    xs = sorted((R.uniform(70, 442) for _ in range(17)), key=lambda x: R.random())
    for i, x in enumerate(xs):
        y = 380 + 98 * i / 16
        line = curve(x, y, 90 + R.uniform(-12, 12), R.uniform(210, 310), R.uniform(-30, 30), 12)
        a.part(ribbon(line, lambda t: 21 * (1 - .5 * t)), R.choice(('#5f9a55', '#54904f', '#6ea35a')), 3.5, depth=.8 + .2 * i / 16, light=1.22, dark=.68)
    a.gloss = .1


@species('RedAlgae', variants=3)
def red_algae(a):
    """Flat forked fronds that get wider towards their notched ends; broad and leafy, so it is not taken for a coral."""
    R = a.R
    a.rimless(1.5)
    for i, (lean, depth) in enumerate(((-30, .74), (28, .76), (-14, .86), (15, .88), (0, 1))):
        def frond(x, y, h, length, w, level):
            line = curve(x, y, h, length, R.uniform(-16, 16), 7)
            shapes = [ribbon(line, lambda t: w * (1 + .45 * t))]
            ex, ey = line[-1]
            if level:
                for s in (-1, 1): shapes += frond(ex, ey, heading(line, 7) + s * R.uniform(15, 25), length * R.uniform(.6, .74), w * 1.22, level - 1)
            else:
                for s in (-1, 1): shapes.append(leaf(curve(ex, ey, heading(line, 7) + s * 26, 46, 0, 6), w * 1.5, .5, .7))
            return shapes
        limbs = frond(256 + lean * 1.9, root(R, lean * 1.9, GROUND - 6, .55), 90 - lean, R.uniform(150, 175), 21, 2)
        a.tree(limbs, '#a3434f', 7, None, depth)


@species('SeaGrapes', variants=3)
def sea_grapes(a):
    R = a.R
    # the runner snakes in and out between the stems instead of closing the clump off with a straight line
    for x, y, h in ((100, 428, 14), (300, 446, -10)):
        a.part(ribbon(curve(x, y, h, 128, -26 if h > 0 else 34, 10, 16, x), lambda t: 13 - 5 * t), '#6b8a4c', 5, depth=.84)
    stems = sorted(((i + R.uniform(-.14, .14), i) for i in range(5)), key=lambda s: -abs(s[0] - 2))
    for k, (u, i) in enumerate(stems):
        x, depth = 80 + u * 88, .82 + .18 * k / 4
        n = R.choice((5, 6, 7))
        line = curve(x, root(R, x - 256, GROUND - 18, .3), 90 + (256 - x) * -.07 + R.uniform(-8, 8), n * 42, R.uniform(-20, 20), n)
        a.part(ribbon(line, 11), '#6b8a4c', 4, depth=depth)
        for j in range(n + 1):
            r = 24 - 9 * abs(j / n - .4)
            px, py = line[j]
            for sx in ((-1, 1) if 0 < j < n else (0,)): a.part(oval(px + sx * r * .9, py + R.uniform(-5, 5), r, r), '#7fa94f', 5, depth=depth, light=1.1, dark=.84)


# ---------------- shallow reef

@species('StaghornCoral', variants=3)
def staghorn(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #e19b60
    for dx, depth in ((-92, .78), (88, .78), (-44, .9), (48, .92), (0, 1)):
        tips = []
        limbs = branches(R, 256 + dx * .85, root(R, dx, GROUND - 6, .42), 90 - dx * .22, R.uniform(140, 160), 40, 2, 21, .8, .8, 12, 2, tips)
        for x, y, h, w in tips[::2]: limbs.append(ribbon(curve(x, y, h + R.choice((-50, 50)), 40, 0, 4), lambda t: 18 - 4 * t))
        a.tree(limbs, '#ebebeb', 9, [(oval(x, y, w * .5, w * .5), mute('#ffffff')) for x, y, h, w in tips], depth)


@species('BrainCoral', variants=3)
def brain(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #d3b45a
    rx, ry = R.uniform(196, 210), R.uniform(150, 166)
    cy = GROUND - ry * .6
    dome = [(x, y if y < cy else cy + (y - cy) * .6) for x, y in blob(R, 256, cy, rx, ry, .035)]      # flatter below, never straight
    a.part(dome, '#ebebeb', 13, light=1.14, dark=.74)
    a.layer('grooves')
    # The maze is laid out flat and wrapped on the dome, so that it gets denser towards the edge.
    def wrap(p):
        u, v = (p[0] - 256) / 236, (p[1] - 256) / 236
        r = hypot(u, v) or 1e-6
        k = sin(min(r, 1) * pi / 2 * .94) / r
        return 256 + u * k * rx * .93, cy + v * k * ry * .92
    def on_dome(p):                                  # inside the outline, with room for the width of the groove
        x, y = wrap(p)
        return ((x - 256) / (rx * .9)) ** 2 + ((y - cy) / (ry * (.86 if y < cy else .46))) ** 2 < 1
    for run in maze(R, lambda x, y: hypot(x - 256, y - 256) < 232 and on_dome((x, y)), 46, 9, 34):
        run = [wrap(p) for p in run]
        a.line(run, mute('#a3a3a3'), 13)


def plate(a, R, cx, cy, rx, ry, depth):
    c = '#ebebeb'
    n = int(rx * .3)
    rim = []                                     # short branch tips all around the edge
    for i in range(n):
        t = 2 * pi * (i + R.uniform(-.25, .25)) / n
        k = R.uniform(1.0, 1.07)
        rim.append(oval(cx + rx * k * cos(t), cy + ry * k * sin(t), 11, 9))
    top = blob(R, cx, cy, rx, ry, .045, 9)
    a.tree([[(x, y + 15) for x, y in top]] + [[(x, y + 9) for x, y in p] for p in rim], tone(c, .72), 8, None, depth)
    a.part(top, c, 0, depth=depth, light=1.1, dark=.9)
    for p in rim: a.spot(p, tone(c, depth))
    for i in range(int(rx / 13)):                # a few plain patches of branch tips
        u, r = 2.4 * i + R.uniform(-.3, .3), ((i + .5) / int(rx / 13)) ** .5 * .82
        a.spot(blob(R, cx + rx * r * cos(u), cy + ry * r * sin(u), 21, 10, .16, 5), mute('#ffffff', depth))


@species('TableCoral', variants=3, px=256)
def table(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #8a92c8
    side = R.choice((-1, 1))
    a.part(ribbon(curve(256 + side * 64, GROUND - 34, 90 - side * 34, 90, 0, 6), 44), '#c2c2c2', 8, depth=.8)
    plate(a, R, 256 + side * 112, 376, 104, 38, .82)
    a.part(ribbon(curve(256 - side * 14, GROUND - 4, 90, 200, -side * 10, 8), lambda t: 92 - 46 * sin(pi * min(1, t * 1.1)) + 36 * t), '#c2c2c2', 9, dark=.7)
    plate(a, R, 256 - side * 12, 252, 200, 78, 1)


@species('SeaFan', variants=3, px=256)
def sea_fan(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #bc64a1
    limbs, nets = [], []
    limbs.append(ribbon(curve(256, GROUND - 4, 90, 74, R.uniform(-8, 8), 6), lambda t: 46 - 26 * min(1, t * 1.6)))
    top, n, lines = GROUND - 74, 11, []
    for i in range(n):
        u = (i - (n - 1) / 2) / ((n - 1) / 2)
        line = curve(256 + 4 * u, top + 6, 90 - 68 * u, 350 - 92 * abs(u) ** 1.6 + R.uniform(-14, 14), 34 * u + R.uniform(-6, 6), 12, 5, R.uniform(0, 6))
        lines.append(line)
        limbs.append(ribbon(line, lambda t: 15 - 7 * t))
    for i in range(n - 1):
        for j in range(3, 12):
            k = min(12, j + R.choice((0, 1)))
            if R.random() < .9: nets.append(ribbon([lines[i][j], ((lines[i][j][0] + lines[i + 1][k][0]) / 2, (lines[i][j][1] + lines[i + 1][k][1]) / 2 - 4), lines[i + 1][k]], 7, False))
    a.tree(nets + limbs, '#ebebeb', 5)


@species('TubeSponge', variants=3)
def tube_sponge(a):
    R = a.R
    a.rimless(1.5)
    spots = [(-120, .8, 210), (112, .82, 235), (-50, .9, 330), (58, .94, 290), (-92, 1, 165), (4, 1, 225), (92, 1, 140)]
    for i, (dx, depth, high) in enumerate(spots):
        high *= R.uniform(.88, 1.1)
        line = curve(256 + dx * .7, root(R, dx, GROUND - 12, .34) - 90 * (1 - depth), 90 - dx * .1, high, -dx * .03 + R.uniform(-5, 5), 9)
        w = R.uniform(76, 88)
        a.part(ribbon(line, lambda t: w * (.72 + .28 * t), False), '#d3a83a', 9, depth=depth, toward='right', light=1.16, dark=.72)
        x, y = line[-1]
        lean = heading(line, 9) - 90
        a.part(oval(x, y, w * .52, w * .27, lean), '#e6c25c', 8, depth=depth, light=1.08, rim_color=rim_of('#d3a83a'))
        a.spot(oval(x, y + 2, w * .33, w * .155, lean), '#5e4212')


@species('GiantClam', variants=3)
def clam(a):
    R = a.R
    mantle, freckle = [('#3f8fa8', '#8fe0d8'), ('#5a6bb8', '#a9c4f2'), ('#3f9a7a', '#b5ecb0')][int(R.random() * 3)]
    waves, phase = 3, R.uniform(-.25, .25)
    def lip(y, high, inset=0):     # wavy edge from left to right
        return [(56 + inset + (400 - 2 * inset) * i / 60, y - high * sin(pi * i / 60) ** .6 + 25 * cos(waves * 2 * pi * i / 60 + phase) * sin(pi * i / 60) ** .4) for i in range(61)]
    back = lip(268, 92)
    a.part(back + [(430, 330), (82, 330)], '#a79c86', 11, depth=.86)
    front = lip(338, 22)
    inner = lip(286, 82, 26) + lip(338, 14, 20)[::-1]
    a.part(inner, mantle, 7, light=1.18, dark=.78)
    for i in range(9):
        u = .1 + .1 * i + R.uniform(-.03, .03)
        a.spot(oval(56 + 400 * u, 290 - 40 * sin(pi * u) + 25 * cos(waves * 2 * pi * u + phase) + (-6 if i % 2 else 14), 15, 9), mute(freckle, .92))
    a.spot(oval(256, 300, 70, 13, R.uniform(-5, 5)), tone(mantle, .38))
    bowl = front + [(256 + 200 * cos(pi * i / 24), 330 + 138 * sin(pi * i / 24) ** .8) for i in range(25)]
    a.part(bowl, '#c9bda2', 11, light=1.14, dark=.72)
    for i in range(1, 8):          # ribs run from the lip to the hinge below
        x, y = front[int(60 * i / 8)]
        a.line([(x, y + 14), (256 + (x - 256) * .86, y + 58), (256 + (x - 256) * .5, 450)], '#9d927c', 9)


@species('SeaAnemone', variants=3)
def anemone(a):
    R = a.R
    # a squat body in the tentacles' own hue, mostly hidden under them; a tall brown one reads as a flower pot
    body = curve(256, GROUND - 4, 90, 118, 0, 8)
    a.part(ribbon(body, lambda t: 250 - 120 * sin(pi / 2 * min(1, t * 1.5)) + 30 * t, False, .3), '#8f9a78', 10, dark=.7)
    # few fat tentacles; the tips are a dull tint of the same limb, without a rim of their own
    for n, y, long, depth in ((7, 326, 172, .8), (6, 344, 132, .9), (5, 362, 84, 1)):
        for i in sorted(range(n), key=lambda i: -abs(i - (n - 1) / 2) if depth < 1 else abs(i - (n - 1) / 2)):
            u = (i - (n - 1) / 2) / ((n - 1) / 2)
            line = curve(256 + 74 * u, y + 10 * (1 - u * u), 90 - 80 * u + R.uniform(-6, 6), long * R.uniform(.88, 1.1), -40 * u + R.uniform(-18, 18), 12)
            c = tone('#9cb089', depth)
            a.part(ribbon(line, lambda t: 50 - 8 * t), '#9cb089', 6, depth=depth, light=1.08, dark=.88, rim_color=rim_of(c, .62))
            a.spot(ribbon(line[9:], 42, True, .5), tone('#b58fa0', depth))


# ---------------- deep reef

@species('BubblegumCoral', variants=3, px=256)
def bubblegum(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #d54d62
    for lean, depth in ((-24, .8), (24, .82), (0, 1)):
        tips = []
        limbs = branches(R, 256 + lean * 1.1, root(R, lean, GROUND - 6, .7), 90 - lean, 122 if lean else 138, 42 if lean else 50, 3, 25, .8, .72, 20, 2, tips)
        ends = [blob(R, x, y, w * 1.02, w * .98, .12) for x, y, h, w in tips]
        nodes = []
        for limb in limbs[3:]:
            x, y = limb[R.randrange(len(limb))]
            nodes.append(blob(R, x, y, 13, 12, .12))
        a.tree(limbs + nodes + ends, '#ebebeb', 8, [(blob(R, x - 1, y - 2, w * .7, w * .66, .1), mute('#ffffff')) for x, y, h, w in tips], depth)


@species('IvoryCoral', variants=3)
def ivory(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #f0e5d1
    for dx, y, depth in ((-88, 400, .72), (90, 404, .72), (4, 392, .76), (-96, 440, .86), (98, 442, .86), (-46, 470, .95), (54, 472, 1)):
        tips = []
        limbs = branches(R, 256 + dx, y, 90 - dx * .16 + R.uniform(-8, 8), R.uniform(92, 110), 25, 2, 30, .8, .86, 26, 2, tips)
        cups = [ribbon(curve(x, q, h, 19, 0, 3), lambda t: 20 + 15 * t, False) for x, q, h, w in tips]
        a.tree(limbs + cups, '#ebebeb', 7, None, depth)
        for x, q, h, w in tips:
            px, py = curve(x, q, h, 19, 0, 1)[-1]
            a.spot(oval(px, py, 16, 8, h - 90), tone('#b9b9b9', depth))


@species('BambooCoral', variants=3, px=256)
def bamboo(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #e5d5b4
    # thick limbs with a few wide, pale joints: thin dark rings and rows of polyps turn into noise at game size
    base = '#ebebeb'
    def joints(line, w, depth, at):
        for i in at: a.spot(ribbon([line[i], line[i + 1]], w, False, 0), tone('#bababa', depth))
    trunk = curve(256, GROUND - 4, 90, 150, R.uniform(-8, 8), 8)
    arms = []
    for k, off in enumerate((-138, 138, R.choice((-14, 14)))):
        side, wide = (1 if off > 0 else -1), abs(off) > 20
        x0, y0 = trunk[4 + k] if wide else trunk[-2]
        reach = curve(x0, y0, 90 - 66 * side if wide else 90, 150 if wide else 40, 56 * side if wide else 0, 6)
        up = curve(reach[-1][0], reach[-1][1], heading(reach, 6), R.uniform(150, 200) if wide else R.uniform(170, 215), R.uniform(-8, 8), 10)
        line = reach[:-1] + up
        fork = curve(line[8][0], line[8][1], heading(line, 8) + (46 * side if wide else -44 * side), R.uniform(100, 150), (-26 if wide else 24) * side, 8)
        arms.append((line, fork, .86 if wide else 1))
    for line, fork, depth in arms:
        # the middle limb and the trunk are one piece, in front of the side limbs
        a.tree([ribbon(fork, 28), ribbon(line, lambda t: 36 - 6 * t)] + [ribbon(trunk, lambda t: 50 - 14 * t)] * (depth == 1), base, 8, depth=depth)
        joints(line, 31, depth, (5, 10, 14) if depth < 1 else (6, 11)); joints(fork, 28, depth, (5,))
    joints(trunk, 46, 1, (2,))


# ---------------- polar shelf

@species('VaseSponge', variants=3, px=256)
def vase(a):
    """Glass sponge: a knobbly barrel with a narrow foot and a ragged lip. Smooth sides read as pottery."""
    R = a.R
    a.rimless(1.5)
    def one(cx, y, high, w, depth):
        line = curve(cx, y, 90 + R.uniform(-7, 7), high, R.uniform(-12, 12), 30)
        p1, p2 = R.uniform(0, 6), R.uniform(0, 6)
        def shape(t): return w * (.42 + .72 * sin(pi * min(1, .06 + t * .8)) ** 1.1 - .1 * t) * (1 + .06 * sin(t * 21 + p1) + .035 * sin(t * 37 + p2))
        c = '#cdc6a8'
        a.part(ribbon(line, shape, False), c, 11, depth=depth, toward='right', light=1.13, dark=.72)
        for i in range(4, 27, 5):                    # knobs in staggered rows: few, plain
            half, n = shape(i / 30) / 2, max(2, round(shape(i / 30) / 56))
            for k in range(n):
                u = (k + .5 + .22 * (-1) ** (i // 5)) / n * 2 - 1
                a.spot(oval(line[i][0] + sin(u * 1.2) * half * .86, line[i][1] + 8 * (1 - u * u) + R.uniform(-5, 5), 17 * cos(u), 12), tone('#aba589', depth))
        (x, q), r = line[-1], shape(1) / 2
        a.part(blob(R, x, q, r + 5, r * .42, .07, 9), '#e4dec4', 8, depth=depth, light=1.05, rim_color=rim_of(tone(c, depth)))
        a.spot(blob(R, x, q + 3, r * .74, r * .27, .06, 8), '#4d4632')
    side = R.choice((-1, 1))
    one(256 + side * 118, GROUND - 40, R.uniform(170, 215), 112, .84)
    one(256 - side * 24, GROUND - 6, R.uniform(330, 375), 190, 1)


@species('PolarSoftCoral', variants=3)
def soft_coral(a):
    R = a.R
    a.neutral()                                  # white: coloured in game, tint #eb9b9f
    a.rimless(1.5)
    a.tree([ribbon(curve(256 + dx * .66, y, 90 - dx * .2, 190, dx * .1, 8), lambda t: 44 - 12 * t) for dx, y in ((-108, 428 + R.uniform(-8, 8)), (104, 416 + R.uniform(-8, 8)), (44, 470), (-32, GROUND))], '#dedede', 8)
    for dx, y, depth in ((-54, 236, .8), (52, 228, .82), (-124, 306, .88), (126, 300, .9), (-46, 336, .96), (50, 342, 1)):
        k0 = R.uniform(.82, 1)
        lobes = [(256 + dx + 46 * k0 * cos(t), y + 36 * k0 * sin(t)) for t in (2 * pi * i / 6 + R.uniform(-.3, .3) for i in range(6))] + [(256 + dx, y - 6)]
        for x, q in sorted(lobes, key=lambda v: v[1]):
            a.part(blob(R, x, q, 32, 29, .1), '#ebebeb', 5, depth=depth, light=1.14, dark=.72, rim_color=tone('#ebebeb', .62 * depth, 1.1))
            a.spot(oval(x - 4, q - 6, 13, 10), tone('#ffffff', depth))


# ---------------- abyssal plain and trench

@species('SeaPen', variants=3, px=256)
def sea_pen(a):
    """Umbellula: a long bare stalk with one drooping bunch of large polyps at the end."""
    R = a.R
    side = R.choice((-1, 1))
    line = curve(256 - side * 30, GROUND - 4, 90 + side * 6, 350, -side * R.uniform(34, 56), 20)
    a.part(ribbon(line, lambda t: 15 + 24 * max(0, .2 - t) / .2), '#c9a68e', 7, toward='right')
    x, y = line[-1]
    for u, depth, long in ((-1.05, .8, 100), (1.05, .8, 100), (-.7, .88, 122), (.7, .88, 122), (-.32, .95, 128), (.36, .95, 126), (0, 1, 92)):
        arm = curve(x, y, -90 + 100 * u + R.uniform(-6, 6), long * R.uniform(.92, 1.08), -48 * u, 9)
        a.part(ribbon(arm, lambda t: 15 + 8 * t), '#a8566c', 6, depth=depth)
        px, py = arm[-1]
        turn = R.uniform(0, 1)                       # a polyp: one plain star with a dull centre
        a.detail([(px + r * cos(turn + pi * j / 24), py + r * sin(turn + pi * j / 24)) for j in range(48) for r in (27 + 9 * cos(6 * pi * j / 24),)], '#d79a9a', 5, depth)
        a.spot(oval(px, py, 12, 12), mute('#94506a', depth))
    a.part(blob(R, x, y, 27, 24, .06), '#b85c74', 7)


@species('SeaLily', variants=3, px=256)
def sea_lily(a):
    """A stalked crinoid: jointed stem with whorls of short hooks, and arms that rise into a cup. Arms spread flat read as a palm tree."""
    R = a.R
    line = curve(256 + R.uniform(-24, 24), GROUND - 4, 90, 262, R.uniform(-24, 24), 18, 6)
    for i in (1, 6, 11):
        for s in (-1, 1):
            for k in (0, 1): a.part(ribbon(curve(line[i][0], line[i][1], 90 - s * (100 - 34 * k), 44, -s * 40, 6), lambda t: 11 - 4 * t), '#a89684', 4, depth=.9, light=1)
    a.part(ribbon(line, 15), '#c4aa8c', 6, toward='right')
    for i in range(3, 18, 5): a.line([(line[i][0] - 6, line[i][1]), (line[i][0] + 6, line[i][1])], '#8b7a68', 7)
    x, y = line[-1]
    lean = heading(line, 18)
    for u in (-.55, .55, 0, -1, 1, -.28, .28, -.8, .8):
        depth = .78 if u in (-.55, .55, 0) else 1 if abs(u) < .5 else .9
        arm = curve(x + 16 * u, y - 8, lean - 74 * u, 214 - 30 * abs(u) + R.uniform(-10, 10), 84 * u, 16)   # out, then up again
        arm = arm[:11] + curve(arm[10][0], arm[10][1], heading(arm, 10), 78, -70 * u + R.uniform(-10, 10), 6)[1:]  # tips roll outwards
        n = len(arm) - 1
        def feather(t): return (32 * sin(pi * min(1, .12 + .8 * t)) ** .6 + 3) * (1 if int(t * n + .5) % 2 else .84)     # notched edge instead of drawn barbs
        a.part(ribbon(arm, feather), '#bf6f6a', 5, depth=depth, light=1.14)
        a.line(arm, tone('#8f6260', depth), 7)
    a.part(blob(R, x, y - 2, 24, 20, .05), '#c4aa8c', 6)


@species('Xenophyophore', variants=3)
def xeno(a):
    """A single giant cell that builds a fragile, folded ball out of sediment."""
    R = a.R
    ball = blob(R, 256, 346, 172, 128, .1, 9)
    a.part(ball, '#6e6053', 11, light=1.05, dark=.72)
    def inside(x, y): return ((x - 256) / 146) ** 2 + ((y - 340) / 102) ** 2 < 1
    for run in sorted(maze(R, inside, 42, 8, 40), key=lambda r: max(p[1] for p in r)):
        # frills: a wavy ridge catching light above its own shadow
        a.line([(x, y + 9) for x, y in run], '#4d443c', 21)
        a.line(run, '#9c8f7e', 20)


# ---------------- vents and seeps

@species('TubeWorm', variants=4, px=256)
def tube_worm(a):
    R = a.R
    spots = sorted(((256 + R.uniform(-1, 1) * 34 + (i - 5) * 28, R.uniform(0, 1)) for i in range(11)), key=lambda s: s[1])
    for i, (x, v) in enumerate(spots):
        depth = .74 + .26 * v
        high = R.uniform(215, 330) * (1.12 - .4 * v) * (1.05 - abs(x - 256) / 520)
        line = curve(256 + (x - 256) * .8, root(R, x - 256, GROUND - 40 + 34 * v, .22), 90 - (x - 256) * .12 + R.uniform(-6, 6), high, R.uniform(-20, 20), 12)
        px, py = line[-1]
        h = heading(line, 12)
        plume = curve(px, py, h, R.uniform(92, 112), R.uniform(-34, 34), 12)
        def feather(t): return (30 + 24 * sin(pi * min(1, t * 1.15)) - 12 * t) * (1 if int(t * 12 + .5) % 2 else .78)      # ragged edge
        a.part(ribbon(plume, feather), '#bb3b38', 6, depth=depth, tip='#e0665a')
        a.line(plume[:9], tone('#8c4a48', depth), 7)
        a.part(ribbon(line, lambda t: 25 + 6 * t, False), '#dcd6c6', 7, depth=depth, toward='right', light=1.08, dark=.74)
        a.part(oval(px, py, 17, 8, h - 90), '#efeadb', 5, depth=depth, rim_color=rim_of('#dcd6c6'))


@species('VentMussels', variants=3)
def mussels(a):
    R = a.R
    spots = sorted(((256 + 170 * R.uniform(-1, 1), 350 + 105 * R.uniform(-1, 1)) for _ in range(90)), key=lambda q: q[1])
    kept = []
    for x, y in spots:
        if ((x - 256) / 170) ** 2 + ((y - 350) / 108) ** 2 < 1 and all(hypot(x - u, (y - v) * 1.4) > 62 for u, v in kept): kept.append((x, y))
    for x, y in kept:                                # drop shape: pointed hinge at the bottom, broad round end up
        h = 90 - (x - 256) * .22 + R.uniform(-30, 30)
        long, wide, c, s = R.uniform(56, 64), R.uniform(38, 43), cos(radians(h)), sin(radians(h))
        def place(u, v): return x + u * c + v * s, y - u * s + v * c
        def shell(k):
            out = []
            for i in range(40):
                t = 2 * pi * i / 40
                u = cos(t)
                out.append(place(long * (k * (u + 1) - 1), wide * k * sin(t) * (.72 + .3 * u + .06 * sin(t))))
            return out
        a.part(shell(1), '#5e6076', 8, light=1.2, dark=.68)
        a.line(shell(.7)[-9:] + shell(.7)[:10], '#83859a', 7)       # one growth line
        a.spot(oval(*place(-long * .7, 0), 15, 11, h), '#a19480')


@species('BacterialMat', variants=3)
def mat(a):
    """A thin film lying flat on the seabed: soft edge, low contrast, like vanilla moss and bryolux."""
    R = a.R
    a.low, a.gloss = .06, .08
    a.rimless()
    patches = []
    for i in range(10):
        t = 2 * pi * i / 10
        patches.append(blob(R, 256 + 128 * cos(t) * R.uniform(.4, 1), 310 + 84 * sin(t) * R.uniform(.4, 1), R.uniform(52, 84), R.uniform(36, 54), .2, 6))
    for _ in range(4):
        t = R.uniform(0, 2 * pi)
        patches.append(blob(R, 256 + 208 * cos(t), 310 + 140 * sin(t), R.uniform(16, 26), R.uniform(11, 18), .2, 5))
    a.tree(patches, '#c3bd9f', 5)
    for i in range(4): a.spot(blob(R, 190 + 46 * i, 286 + 46 * (i % 2) + R.uniform(-12, 12), R.uniform(34, 46), R.uniform(17, 24), .2), '#c2ad83')


# ---------------- compound reefs: 2 x 2 and 3 x 3 cells, research sources (Defs/World/Ocean_Reefs.xml)
# Red and green parts of the mask are coloured in game (first and second colour); the rock keeps its own colour.


def boulders(a, lumps, c, holes=()):
    """The dead limestone the corals grow on: lumps (x, y, rx, ry), far ones first. Half buried: no line at the foot, the lower edge
    fades into the ground, with sediment drifted over it and some rubble around."""
    R = a.R
    a.region = None
    rubble = []
    for i in range(5):
        x, y, rx, ry = lumps[R.randrange(len(lumps))]
        t = R.uniform(.12, .88) * pi
        r = R.uniform(13, 24)
        rubble.append((min(490, max(22, x + cos(t) * rx * 1.1)), min(486, y + sin(t) * ry * 1.08), r * 1.3, r))
    shapes = [blob(R, x, y, rx, ry, .09, 5) for x, y, rx, ry in lumps]
    pebbles = [blob(R, x, y, rx, ry, .12, 4) for x, y, rx, ry in rubble]
    a.tree(shapes + pebbles, tone(c, .68), 6)
    for i, ((x, y, rx, ry), s) in enumerate(zip(lumps, shapes)):
        a.part(s, c, 0, depth=.84 + .16 * i / max(1, len(lumps) - 1), light=1.12, dark=.78)
    for s in pebbles: a.part(s, c, 0, light=1.1, dark=.8)
    for x, y, rx, ry in holes: a.spot(blob(R, x, y, rx, ry, .12, 5), tone(c, .5))
    low = [l for l in lumps if l[1] > 300]
    a.sink(lumps + rubble, [(x + R.uniform(-.8, .8) * rx, y + ry * R.uniform(.72, .95), R.uniform(20, 38)) for x, y, rx, ry in low for _ in range(3)])


# The corals of the reefs are drawn for the reefs: broad colonies that spread over the rock, with few and thick parts. They are not the
# single corals from above made smaller. Every one takes (a, x, y of the foot, depth, ...); a.u is the size of a detail (larger on 2 x 2).
W = '#ebebeb'


def crust(a, x, y, depth, rx, ry):
    """Living skin on the rock."""
    a.part(blob(a.R, x, y, rx, ry, .16, 5), W, 4 * a.u, depth=.8 * depth, light=1.06, dark=.86)


def thicket(a, x, y, depth, w, h):
    """Staghorn field: thick forked antlers rising from all over a low mound, the middle ones upright, the outer ones leaning out."""
    R, u = a.R, a.u
    a.tree([blob(R, x, y - h * .1, w * .4, h * .2, .13, 5)], W, 5 * u, depth=depth * .62)
    n = max(3, round(w / (46 * u)))
    for row, (up, tall, dim) in enumerate(((.24, .78, .74), (.1, .66, .87), (-.04, .5, 1))):
        limbs, tips, m = [], [], n - (row == 1)
        for i in range(m):
            t = 2 * i / (m - 1) - 1 + R.uniform(-.1, .1)
            line = curve(x + t * w * (.27 + .05 * row), y - h * up - t * t * h * .1, 90 - t * 44 + R.uniform(-8, 8), h * tall * (1 - .16 * t * t) * R.uniform(.86, 1.1), t * 16, 8)
            limbs.append(ribbon(line, lambda q: (23 - 6 * q) * u))
            ends = [line[-1]]
            for k, side in ((3, R.choice((-1, 1))), (5, 0)):
                if not side and (row == 2 or i % 2): continue
                side = side or (1 if t < 0 else -1)
                fork = curve(line[k][0], line[k][1], heading(line, k) + side * 46, h * R.uniform(.2, .27), -side * 30, 5)
                limbs.append(ribbon(fork, lambda q: (18 - 4 * q) * u)); ends.append(fork[-1])
            tips += [(oval(e[0], e[1], 6.5 * u, 6.5 * u), '#ffffff') for e in ends]
        a.tree(limbs, W, 5 * u, tips, depth * dim)


def knolls(a, x, y, depth, lobes):
    """Brain coral grown into one lumpy mass: lobes (dx, dy, rx, ry), far ones first, a few broad grooves each."""
    R, u = a.R, a.u
    a.tree([blob(R, x + dx, y + dy, rx, ry, .05) for dx, dy, rx, ry in lobes], W, 7 * u, depth=depth * .7)
    for dx, dy, rx, ry in lobes:
        cx, cy = x + dx, y + dy
        a.part([(px, py if py < cy else cy + (py - cy) * .8) for px, py in blob(R, cx, cy, rx, ry, .05)], W, 4 * u, depth=depth, light=1.1, dark=.74, rim_color=tone(W, .56 * depth))
        inside = lambda px, py: ((px - cx) / (rx * .86)) ** 2 + ((py - cy + ry * .07) / (ry * .76)) ** 2 < 1
        for run in maze(R, inside, 21 * u, 6, 34, 600, 4): a.line(run, tone('#bcbcbc', depth), 7.5 * u)


def ruffle(R, cx, cy, rx, ry):
    """The edge of a coral plate: an oval with rounded scallops of uneven size."""
    p, q, k = R.uniform(0, 6), R.uniform(0, 6), R.choice((8, 9, 10))
    f = lambda t: 1 + .06 * sin(2 * t + p) + .075 * abs(sin(k * t / 2 + q + .5 * sin(t + p)))
    return [(cx + rx * f(t) * cos(t), cy + ry * f(t) * sin(t)) for t in (2 * pi * i / 90 for i in range(90))]


def terraces(a, x, y, depth, plates):
    """Table coral as brackets on the rock: plates (dx, dy, rx, ry), the lowest first; a scalloped pale edge around a darker middle."""
    R, u = a.R, a.u
    for i, (dx, dy, rx, ry) in enumerate(plates):
        d1 = depth * (.86 + .14 * (i + 1) / len(plates))
        cx, cy = x + dx, y + dy
        edge = ruffle(R, cx, cy, rx, ry)
        shrink = lambda k, down: [(cx + (px - cx) * k, cy + down + (py - cy) * k) for px, py in edge]
        a.part(shrink(.84, ry * .42), tone(W, .48), 5 * u, depth=d1, light=1)      # the shaded underside
        a.part(shrink(1, 9 * u), tone(W, .72), 5 * u, depth=d1, light=1)           # thickness of the plate
        a.part(edge, W, 0, depth=d1, light=1.04, dark=.96)
        a.part(shrink(.76, -ry * .02), tone(W, .84), 0, depth=d1, light=1.06, dark=.94)


def fan(a, x, y, depth, w, h, lean=0):
    """Sea fan: flat forked branches on one plane with a darker web between them. A net of thin lines would only be noise at this size."""
    R, u = a.R, a.u
    ribs, webs = [], []
    stem = [(x, y), (x + lean * .1, y - h * .16)]
    for i in range(5):
        t = i / 2 - 1
        rib = curve(stem[1][0], stem[1][1], 90 - lean - t * 62, h * (.74 - .14 * t * t) * R.uniform(.94, 1.06), t * 30, 9)
        ribs.append(ribbon(rib, lambda q: (13 - 4 * q) * u))
        webs.append(ribbon(rib[:-1], lambda q: w * (.05 + .2 * q)))
        for k, side in ((3, -1), (4, 1), (6, -1), (7, 1)):
            twig = curve(rib[k][0], rib[k][1], heading(rib, k) + side * 32, h * .19 * R.uniform(.85, 1.15), -side * 20, 5)
            ribs.append(ribbon(twig, lambda q: (10 - 2 * q) * u))
    a.tree([ribbon(stem, 22 * u)] + webs + ribs, tone(W, .66), 4 * u, depth=depth)
    a.tree([ribbon(stem, 18 * u)] + ribs, W, 0, depth=depth)


def pillars(a, x, y, depth, w, h):
    """Pillar coral: a clump of fat fingers of different height."""
    R, u = a.R, a.u
    crust(a, x, y, depth, w * .55, h * .16)
    n = max(4, round(w / (34 * u)))
    order = sorted(range(n), key=lambda i: (i % 2, i))
    for i in order:
        t = 2 * i / (n - 1) - 1
        front = i % 2
        line = curve(x + t * w * .36, y - (0 if front else h * .1), 90 - t * 16 + R.uniform(-4, 4), h * (.62 if front else .92) * (1 - .22 * abs(t)) * R.uniform(.9, 1.08), R.uniform(-8, 8), 7)
        a.part(ribbon(line, lambda q: (34 + 5 * sin(pi * q)) * u), W, 5 * u, depth=depth * (1 if front else .84), light=1.08, dark=.8)


def bush(a, x, y, depth, w, h):
    """Cold-water ivory coral: a rounded heap of short, stubby branches with open cups, on a dark core instead of gaps."""
    R, u = a.R, a.u
    a.part(blob(R, x, y - h * .34, w * .44, h * .4, .1, 6), tone(W, .52), 5 * u, depth=depth, light=1)
    for row, n in ((0, 5), (1, 4)):
        limbs, cups = [], []
        for i in range(n):
            t = 2 * i / (n - 1) - 1
            line = curve(x + t * w * .24, y - h * (.36 if row == 0 else .06), 90 - t * (62 if row == 0 else 48) + R.uniform(-6, 6), h * (.52 if row == 0 else .5) * R.uniform(.9, 1.1), -t * 12, 6)
            limbs.append(ribbon(line, lambda q: (20 + 9 * q) * u))
            cups.append((oval(line[-1][0], line[-1][1], 9 * u, 6 * u, heading(line, 6) - 90), '#b4b4b4'))
            if i % 2 == row:
                f = curve(line[3][0], line[3][1], heading(line, 3) + R.choice((-52, 52)), h * .2, 0, 3)
                limbs.append(ribbon(f, lambda q: (17 + 8 * q) * u))
        a.tree(limbs, W, 5 * u, cups, depth * (1 if row else .84))


def gumtree(a, x, y, depth, h, lean=0):
    """Bubblegum coral as an old, gnarled tree: a heavy trunk, few crooked arms, swollen ends."""
    R, u = a.R, a.u
    crust(a, x, y, depth, h * .2, h * .07)
    trunk = curve(x, y, 90 - lean * .4, h * .62, -lean, 10, 9, R.uniform(0, 6))
    back, front, bulbs = [], [ribbon(trunk, lambda q: (40 - 14 * q) * u)], []
    for k, (at, off, size) in enumerate(((3, 58, .46), (5, -54, .5), (7, 40, .42), (10, -30, .36), (10, 24, .38))):
        off = off * (1 if a.variant % 2 else -1) + R.uniform(-8, 8)
        arm = curve(trunk[at][0], trunk[at][1], heading(trunk, at) + off, h * size * R.uniform(.9, 1.08), -off * .7, 8, 10, R.uniform(0, 6))
        limbs = back if k in (0, 2) else front
        limbs.append(ribbon(arm, lambda q: (24 - 6 * q) * u))
        ends = [arm[-1]]
        if k in (0, 1, 3):
            twig = curve(arm[4][0], arm[4][1], heading(arm, 4) + (40 if off < 0 else -40), h * .17, 0, 4)
            limbs.append(ribbon(twig, lambda q: (18 - 3 * q) * u)); ends.append(twig[-1])
        for e in ends: limbs.append(blob(R, e[0], e[1], 16 * u, 15 * u, .1)); bulbs.append((k in (0, 2), (oval(e[0] - 2 * u, e[1] - 3 * u, 9 * u, 8 * u), '#ffffff')))
    a.tree(back, W, 6 * u, [b for far, b in bulbs if far], depth * .76)
    a.tree(front, W, 6 * u, [b for far, b in bulbs if not far], depth)


def reef(a, rock, lumps, holes, corals):
    """corals: (function, x, y of the foot, region, its own numbers...); drawn from back to front."""
    a.neutral()
    a.low = .2
    boulders(a, lumps, rock, holes)
    a.layer('corals')
    far, near = min(c[2] for c in corals), max(c[2] for c in corals)
    for f, x, y, region, *more in sorted(corals, key=lambda c: (c[0] is not crust, c[2])):
        a.region = region
        f(a, x, y, .82 + .18 * (y - far) / max(1, near - far), *more)


LIMESTONE, DARK_ROCK = '#9a917f', '#6d6a6c'
REEFS = dict(
    # 2 x 2
    ReefStaghorn=(LIMESTONE, [
        ([(320, 250, 140, 90), (170, 310, 130, 100), (300, 380, 180, 90)], [(150, 424, 34, 18)],
         [(crust, 400, 330, 'g', 74, 40), (thicket, 290, 280, 'r', 290, 200), (thicket, 200, 390, 'r', 210, 150), (knolls, 370, 410, 'g', [(24, -22, 46, 36), (-22, 0, 48, 34)])]),
        ([(190, 250, 130, 90), (340, 310, 140, 110), (210, 390, 160, 80)], [(330, 420, 34, 18)],
         [(crust, 130, 330, 'g', 60, 44), (thicket, 330, 340, 'r', 310, 230), (knolls, 160, 400, 'g', [(-20, -34, 50, 38), (34, -6, 52, 38)])]),
        ([(256, 230, 120, 80), (140, 340, 110, 90), (370, 350, 120, 90), (256, 410, 130, 66)], [(330, 440, 30, 15)],
         [(thicket, 160, 300, 'r', 220, 180), (crust, 262, 300, 'g', 70, 36), (thicket, 376, 370, 'r', 230, 190), (knolls, 200, 420, 'g', [(-40, -14, 44, 34), (22, -4, 50, 36)])])]),
    ReefBrain=(LIMESTONE, [
        ([(300, 260, 150, 90), (180, 350, 140, 90), (330, 380, 140, 84)], [(120, 414, 28, 16)],
         [(fan, 380, 250, 'g', 190, 200, 14), (knolls, 250, 330, 'r', [(-10, -80, 96, 72), (-84, -6, 82, 62), (54, 6, 104, 76)]), (crust, 226, 430, 'g', 56, 22)]),
        ([(200, 260, 150, 100), (350, 340, 130, 100), (190, 390, 140, 76)], [(300, 432, 32, 16)],
         [(fan, 130, 270, 'g', 190, 200, -16), (knolls, 290, 320, 'r', [(-10, -70, 88, 66), (86, -8, 88, 72), (-40, 26, 98, 70)]), (crust, 400, 420, 'g', 50, 22)]),
        ([(256, 250, 170, 90), (150, 370, 100, 80), (340, 370, 150, 90)], [(238, 440, 32, 15)],
         [(knolls, 160, 340, 'r', [(10, -80, 84, 64), (-34, 20, 80, 64)]), (fan, 300, 280, 'g', 180, 200, 4), (knolls, 350, 370, 'r', [(46, -44, 74, 58), (-20, 6, 98, 68)])])]),
    ReefIvory=(DARK_ROCK, [
        ([(280, 260, 150, 90), (160, 350, 120, 90), (340, 380, 140, 80)], [(140, 416, 30, 16)],
         [(gumtree, 380, 270, 'g', 240, 14), (bush, 200, 340, 'r', 270, 210), (bush, 350, 420, 'r', 200, 150)]),
        ([(200, 250, 130, 80), (350, 320, 120, 90), (220, 390, 170, 76)], [(400, 380, 28, 16)],
         [(gumtree, 160, 280, 'g', 230, -16), (bush, 330, 340, 'r', 260, 210), (bush, 176, 428, 'r', 190, 140)]),
        ([(256, 240, 140, 80), (370, 360, 110, 90), (170, 370, 130, 90)], [(278, 430, 30, 18)],
         [(bush, 256, 260, 'r', 210, 160), (bush, 150, 400, 'r', 230, 180), (gumtree, 376, 390, 'g', 250, 10)])]),
    # 3 x 3
    ReefTable=(LIMESTONE, [
        ([(320, 200, 130, 80), (150, 260, 110, 90), (390, 320, 90, 90), (240, 370, 180, 90)], [(340, 424, 32, 16), (92, 346, 22, 13)],
         [(terraces, 310, 230, 'r', [(70, 26, 96, 36), (0, -34, 130, 48)]), (pillars, 150, 270, 'g', 120, 110), (terraces, 160, 390, 'r', [(-46, 34, 74, 28), (30, 8, 100, 38), (-20, -30, 92, 36)]), (thicket, 330, 340, 'g', 110, 90), (terraces, 390, 400, 'r', [(-30, 14, 66, 25), (14, -22, 86, 34)])]),
        ([(190, 190, 120, 80), (360, 250, 110, 90), (130, 330, 100, 90), (300, 380, 170, 80)], [(206, 432, 32, 16)],
         [(terraces, 180, 220, 'r', [(-50, 34, 82, 31), (10, -20, 124, 46)]), (thicket, 330, 240, 'g', 130, 110), (terraces, 350, 340, 'r', [(-40, 44, 82, 31), (56, 16, 92, 35), (0, -26, 104, 40)]), (pillars, 230, 380, 'g', 110, 90), (terraces, 120, 380, 'r', [(26, 26, 62, 24), (-10, -6, 82, 32)])]),
        ([(256, 180, 150, 70), (130, 290, 90, 90), (380, 290, 100, 100), (250, 380, 150, 84)], [(330, 436, 32, 15)],
         [(pillars, 340, 200, 'g', 130, 110), (terraces, 200, 230, 'r', [(-70, 40, 80, 31), (0, -10, 118, 44)]), (terraces, 370, 330, 'r', [(-36, 46, 74, 28), (30, 20, 92, 36), (0, -28, 98, 38)]), (thicket, 140, 380, 'g', 130, 110), (terraces, 240, 420, 'r', [(0, -14, 84, 32)])])]),
    ReefGarden=(LIMESTONE, [
        ([(200, 190, 130, 80), (370, 260, 100, 100), (120, 320, 90, 90), (280, 370, 180, 90)], [(170, 414, 32, 16), (448, 330, 18, 13)],
         [(fan, 180, 200, 'r', 160, 160, -10), (pillars, 340, 230, 'g', 160, 140), (knolls, 140, 330, 'r', [(-8, -40, 62, 46), (30, 0, 66, 48)]), (thicket, 390, 390, 'g', 150, 130), (terraces, 270, 340, 'g', [(20, 20, 60, 23), (-6, -12, 72, 28)]), (knolls, 270, 420, 'r', [(-32, 0, 48, 34), (26, 6, 46, 32)])]),
        ([(330, 190, 130, 80), (150, 250, 110, 90), (400, 340, 80, 90), (230, 380, 180, 80)], [(326, 432, 32, 16)],
         [(thicket, 200, 220, 'g', 170, 140), (fan, 370, 220, 'r', 160, 160, 12), (knolls, 260, 310, 'r', [(-34, -24, 62, 46), (34, -10, 70, 52)]), (terraces, 400, 360, 'g', [(-20, 26, 62, 24), (6, -10, 78, 30)]), (pillars, 130, 390, 'g', 130, 110), (knolls, 230, 420, 'r', [(0, 0, 58, 38)])]),
        ([(256, 190, 170, 80), (130, 300, 90, 100), (380, 320, 110, 100), (240, 390, 140, 74)], [(300, 440, 30, 15)],
         [(knolls, 160, 220, 'r', [(-10, -26, 66, 48), (50, 4, 56, 42)]), (pillars, 300, 230, 'g', 150, 130), (fan, 420, 300, 'r', 150, 150, 14), (thicket, 130, 370, 'g', 150, 130), (knolls, 370, 390, 'r', [(26, -30, 60, 46), (-26, 4, 72, 52)]), (terraces, 226, 410, 'g', [(0, -10, 74, 28)])])]),
    ReefMound=(DARK_ROCK, [
        ([(280, 190, 150, 80), (130, 280, 100, 90), (400, 310, 90, 100), (250, 370, 170, 90)], [(300, 430, 34, 17), (84, 340, 20, 13)],
         [(gumtree, 280, 230, 'r', 250, 10), (bush, 400, 340, 'g', 160, 130), (gumtree, 150, 380, 'r', 210, -14), (bush, 270, 390, 'g', 140, 110)]),
        ([(200, 190, 130, 80), (370, 240, 110, 90), (130, 340, 90, 90), (300, 370, 160, 90)], [(210, 430, 34, 17)],
         [(bush, 180, 230, 'g', 170, 140), (gumtree, 360, 290, 'r', 260, 12), (bush, 256, 340, 'g', 130, 100), (gumtree, 130, 400, 'r', 190, -10), (bush, 360, 420, 'g', 160, 120)]),
        ([(256, 180, 130, 70), (140, 270, 110, 90), (380, 290, 110, 90), (256, 380, 180, 80)], [(320, 432, 32, 16), (440, 370, 20, 13)],
         [(bush, 320, 210, 'g', 150, 120), (gumtree, 170, 270, 'r', 250, -8), (gumtree, 380, 370, 'r', 220, 12), (bush, 190, 410, 'g', 180, 140)])]),
)


def reef_species(name, rock, layouts, px):
    def draw(a):
        a.R.seed('%s-%d' % (name, a.variant))
        a.u = 1 if px > 256 else 1.25
        reef(a, rock, *layouts[a.variant])
    species(name, variants=len(layouts), px=px, mask=True)(draw)


for _name in REEFS: reef_species(_name, *REEFS[_name], px=256 if _name in ('ReefStaghorn', 'ReefBrain', 'ReefIvory') else 512)
