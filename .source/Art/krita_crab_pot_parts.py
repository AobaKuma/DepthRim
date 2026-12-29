# Parts of a crab pot without an outline, for building_wrecks.py: ART/Parts/crabpot_{floor,net,frame,buoy}.png. There is no working crab
# pot in the mod. Run after krita_depthrim.py.
# Reference (looked at, not traced): Alaskan king crab pots, 213 x 213 x 86 cm: a box of steel bar under diamond netting, an oval ring
# as the way in, a door in the top, buoys and line kept inside. 640 px = 2.5 x 2.5 cells; the pot covers 2 x 2.
X0, Y0, X1, Y1, LOW = 90, 104, 550, 440, 536                     # the top, and the foot of the front side
BAR, BARL, BARD = '#83878a', '#a2a6a8', '#5c6063'
def netting(x0, y0, x1, y1, step, color, width):
    out, n = '', int((x1 - x0 + y1 - y0) / step) + 1
    for i in range(1, n):
        s = i * step                                             # x + y = s, and its mirror image
        a, b = (min(s, x1 - x0), max(0, s - (x1 - x0))), (max(0, s - (y1 - y0)), min(s, y1 - y0))
        if a[0] <= b[0]: continue
        k = width * .8; a, b = (a[0] - k, a[1] + k), (b[0] + k, b[1] - k)          # the round ends stay inside the panel
        if a[0] <= b[0]: continue
        for f in (lambda q: x0 + q, lambda q: x1 - q): out += line('M %g %g L %g %g' % (f(a[0]), y0 + a[1], f(b[0]), y0 + b[1]), color, width)
    return out
def bar_h(x0, x1, y, w=18): return box(x0, y, x1, y + w, BAR) + box(x0, y, x1, y + 5, BARL) + box(x0, y + w - 4, x1, y + w, BARD)
def bar_v(y0, y1, x, w=18): return box(x, y0, x + w, y1, BAR) + box(x + w - 5, y0, x + w, y1, BARD)

floor_ = box(X0, Y0, X1, LOW, '#33362f') + netting(X0, Y0, X1, LOW, 34, '#44473f', 4) + box(X0, Y1, X1, LOW, '#2b2d28')
net = box(X0, Y0, X1, Y1, '#5a5d50') + netting(X0, Y0, X1, Y1, 30, '#9a987f', 5) + box(X0, Y1, X1, LOW, '#43463d') + netting(X0, Y1, X1, LOW, 24, '#6f6e5c', 5)
frame = bar_v(Y0, Y1, X0) + bar_v(Y0, Y1, X1 - 18) + bar_h(X0, X1, Y0) + bar_h(X0, X1, 256) + bar_v(256, Y1, 200, 12) + bar_v(256, Y1, 428, 12)
frame += bar_v(Y1, LOW, X0) + bar_v(Y1, LOW, X1 - 18) + bar_h(X0, X1, LOW - 16, 16) + bar_h(X0, X1, Y1)
ring = lambda r, c: poly(ellipse(320, 489, 92 - r, 30 - r), c)
frame += ring(0, BARD) + ring(3, BAR) + ring(11, '#1f201d')
buoy = line('M 270 210 C 200 250 250 330 330 300 S 420 220 350 200 S 250 270 320 330', '#8f8767', 9)
buoy += dot(290, 200, 46, '#a8501f') + dot(286, 194, 40, '#cf6a2c') + dot(276, 182, 20, '#e08546') + box(281, 142, 299, 160, '#5c6063', 4)
for part, art in (('floor', floor_), ('net', net), ('frame', frame), ('buoy', buoy)):
    d, n = document('crabpot_' + part, 640, [('Part', art, HERE)])
    export(d, n, ART + '/Parts/crabpot_%s.png' % part)
