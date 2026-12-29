# Ocean current turbine: the shapes. Run inside Krita as ['krita_depthrim.py', 'krita_current_turbine.py', <what to draw>], the last being
# krita_current_turbine_views.py (the four pictures) or krita_turbine_wreck_parts.py (loose parts for turbine_wrecks.py).
# References (looked at, not traced): OpenHydro's open-centre turbine (pale duct, blades between two rings, tubular gravity base) and the
# Rotech tidal turbine (duct about 1.3 times as long as wide, waisted, works in both directions).
# 768 px = 3 x 3 cells. All pictures are one machine turned: lengths along the ground are flattened by K, heights by H.
# The power bar (CompOceanCurrentTurbine.PostDraw) lies in the housing on top of the duct, 73 px above the middle: y = 311, 346 px long.
from math import hypot
K, H = .87, .5
C, AXIS, LONG = 384, 406, 246                                   # middle, picture height of the axis, half the duct's length
LIP, WAIST, THROAT = 190, 164, 158                              # radii
BACK, FRONT = AXIS - LONG * K, AXIS + LONG * K                  # the duct's ends when it points up or down the picture
def radius(t): return WAIST + (LIP - WAIST) * abs(t) ** 2.2     # t: -1..1 along the duct
def ring(y, r, a0=0, a1=360, n=48): return [(C + r * cos((a0 + (a1 - a0) * i / n) * pi / 180), y + r * H * sin((a0 + (a1 - a0) * i / n) * pi / 180)) for i in range(n + 1)]
def over(t0, t1, grow=0, n=8):                                  # a band over the top of the duct, seen along its axis
    y = lambda t: AXIS + t * LONG * K
    edge_r = [(C + radius(t) + grow, y(t)) for t in (t0 + (t1 - t0) * i / n for i in range(n + 1))]
    return ring(y(t0), radius(t0) + grow, 180, 360) + edge_r + ring(y(t1), radius(t1) + grow, 360, 180) + [(2 * C - x, q) for x, q in reversed(edge_r)]
def beside(t0, t1, grow=0, n=12):                               # the same band seen from the side
    p = [(C + t * LONG, radius(t) + grow) for t in (t0 + (t1 - t0) * i / n for i in range(n + 1))]
    return [(x, AXIS - r) for x, r in p] + [(x, AXIS + r) for x, r in reversed(p)]
PAINT = ((0, W5), (.14, W4), (.34, W2), (.5, W1), (.66, W2), (.86, W4), (1, W5))
SIDE_PAINT = ((0, W3), (.12, W2), (.25, W1), (.45, W2), (.72, W4), (1, W5))
SEAMS = (-.89, -.3, .3, .89)                                    # the duct is plain paint: thin joints, no coloured bands
px = OUT * 256


# The gravity base, marked out by the author on the south picture: a plate that is wide behind and narrows towards the intake, with an arm
# on each side that holds the duct's rear. It keeps to the skill's bench rules (parts.md, section 14): one plate, turned with width and depth
# swapped and never flattened, and a front edge of 9/64 cell below it whatever the side. Plan: u along the flow (+ is the intake), v across.
PLATE = ((-220, -280), (-103, -280), (221, -54), (221, 54), (-103, 280), (-220, 280))
FACE = 9 / 64 * 256
def south(u, v): return C - v, 475 + u
def north(u, v): return C + v, 475 - u
def side(s): return lambda u, v: (C + s * u, 434 + v)
def inset(p, d):                                                # a convex outline moved inwards by d
    mx, my = sum(x for x, y in p) / len(p), sum(y for x, y in p) / len(p)
    lines = []
    for (x0, y0), (x1, y1) in zip(p, p[1:] + p[:1]):
        l = hypot(x1 - x0, y1 - y0); a, b = (y1 - y0) / l, (x0 - x1) / l
        if a * (mx - x0) + b * (my - y0) < 0: a, b = -a, -b
        lines.append((a, b, a * x0 + b * y0 + d))
    out = []
    for (a, b, c), (e, g, h) in zip(lines[-1:] + lines[:-1], lines):
        det = a * g - b * e
        out.append(((c * g - b * h) / det, (a * h - c * e) / det))
    return out
def base(at):                                                   # the plate, its visible edges and the arms, in one of the views
    top = [at(*q) for q in PLATE]
    mx = sum(x for x, y in top) / 6; my = sum(y for x, y in top) / 6
    faces, art = [], poly(top, IRON)
    for (x0, y0), (x1, y1) in zip(top, top[1:] + top[:1]):
        l = hypot(x1 - x0, y1 - y0); a, b = (y1 - y0) / l, (x0 - x1) / l
        if a * ((x0 + x1) / 2 - mx) + b * ((y0 + y1) / 2 - my) < 0: a, b = -a, -b
        if b > .01:
            faces.append([(x0, y0), (x1, y1), (x1, y1 + FACE), (x0, y0 + FACE)])
            art += poly(faces[-1], IROND if abs(a) < .1 else '#3b404a')
    hole = inset(top, 22)
    bar = lambda u0, v0, u1, v1, c: poly([at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)], c)
    deck = poly(top, DEEP) + ''.join(bar(u, -280, u + 7, 280, '#2f333d') for u in range(-209, 221, 22))
    deck += bar(-220, -120, 221, -102, DIM) + bar(-220, 102, 221, 120, DIM) + bar(-106, -280, -90, 280, DIM)
    arms, reach = '', []
    for v in (-1, 1):
        (x0, y0), (x1, y1), (x2, y2), (x3, y3) = at(-175, v * 253), at(-123, v * 253), at(-123, v * 170), at(-175, v * 170)
        p = [(x0, y0), (x1, y1), (x2, y2 - 56), (x3, y3 - 56)]
        reach.append(p)
        arms += poly([(x, y + 12) for x, y in p], YX) + poly(p, YD)
    return [top] + faces + reach, [('Base', art, HERE), ('Deck', deck, HERE, [(hole, 255)]), ('Arms', arms, HERE)]
def housing(x0, y0, x1, y1, face):                              # the generator's housing, with the slot for the power bar
    return [corners(x0, y0, x1, y1 + face)], poly(rounded(x0, y0, x1, y1 + face, 6), STX) + poly(rounded(x0, y0, x1, y1, 6), ST) + poly(rounded(x0 + 9, y0 + 9, x1 - 9, y1 - 9, 4), DARK)


PARTS = ''                                                      # set by krita_turbine_wreck_parts.py: base and machine apart, no outline
def finish(name, under, art, shapes, layers):
    if PARTS:
        for part, content in (('base', art), ('machine', layers)):
            d, n = document(PARTS + '_' + part, 768, content)
            export(d, n, ART + '/Parts/' + PARTS + '_' + part + '.png')
        return
    d, n = document(name, 768, [stroked('Turbine', shapes + under, px, HERE, *art, *layers)])
    export(d, n, TEX + '/Building/Power/DR_CurrentTurbine/' + name.replace('DR_', '') + '.png'); save(d, n, name)


def end_on(name, intake, blades=range(8)):                                       # the duct points down the picture; intake: we look into its front
    duct = ring(BACK, LIP, 180, 360) + [(C + radius(i / 10), AXIS + i / 10 * LONG * K) for i in range(-10, 11)] + ring(FRONT, LIP, 0, 180) + [(C - radius(i / 10), AXIS + i / 10 * LONG * K) for i in range(10, -11, -1)]
    under, art = base(south if intake else north)
    skin = poly(duct, W4) + grad(over(-1, 1), PAINT, 1, 0)
    skin += ''.join(poly(over(t - .008, t + .008), W4) for t in SEAMS)
    mouth, deep = ring(FRONT, THROAT), FRONT - 40
    lip = poly(ring(FRONT, LIP), W2) + poly(ring(FRONT, LIP, 0, 180) + ring(FRONT, LIP - 9, 180, 0), W4) + poly(ring(FRONT - 3, THROAT + 8), W4)
    spoke = lambda r, a: (C + r * cos(a * pi / 180), deep + r * H * sin(a * pi / 180))
    rotor = poly(ring(FRONT, THROAT + 3), W5) + poly(ring(FRONT - 14, THROAT), '#6d7076') + poly(ring(deep + 6, THROAT), STD) + poly(ring(deep, THROAT - 4), DARK)
    turn = 1 if intake else -1
    for k in blades:
        a = k * 45 + 14
        rotor += poly([spoke(48, a - turn * 11), spoke(48, a + turn * 12), spoke(THROAT - 6, a + turn * 13), spoke(THROAT - 6, a - turn * 3)], W4 if intake else W5)
    rotor += poly(ring(deep + 5, 58), STD) + poly(ring(deep, 58), STL if intake else ST) + poly(ring(deep, 38), DEEP)
    if not intake:                                              # the outlet has the stay vanes that hold the stator
        for a in (90, 210, 330): rotor += line('M %g %g L %g %g' % (*spoke(56, a), *spoke(THROAT, a)), ST, 13)
    where, top = housing(C - 45, 311 - 190, C + 45, 311 + 184, 12)
    finish(name, under, art, [duct] + where, [('Duct', skin, HERE), ('Housing', top, HERE), ('Lip', lip, HERE), ('Rotor', rotor, HERE, [(ring(FRONT, THROAT + 3), 255)])])


def broadside(name, s):                                         # the duct lies across the picture, its intake to the right (s = 1) or left
    under, art = base(side(s))
    skin = grad(beside(-1, 1), SIDE_PAINT)
    skin += ''.join(poly(beside(t - .008, t + .008), W4) for t in SEAMS)
    skin += ''.join(box(C - s * 190 + o, 424, C - s * 190 + o + w, 454, '#8d8d8d') for o, w in ((-22, 6), (-12, 6), (0, 12), (16, 6)))     # stencilled number on the outlet end
    where, top = housing(C - 215, 311 - 45, C + 215, 311 + 45, 14)
    finish(name, under, art, [beside(-1, 1)] + where, [('Duct', skin, HERE), ('Housing', top, HERE)])
