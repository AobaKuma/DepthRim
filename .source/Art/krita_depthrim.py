# Colours and helpers shared by DepthRim's drawing scripts. Run it before a drawing, in one namespace, with the rimworld-texture-art
# skill's krita_run.py: start(S, '<mod>/.source/Art', [['krita_depthrim.py', '<drawing>.py']]), then texture_flush() in a second call.
# The drawing language is DR_Lifeboat (pale painted hull), DR_Keel and DR_HullRack (sand tubes, slate), DR_PumpSmall (blue steel).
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

# Orthographic view shared by the round machines: level circles are flattened by K, upright ones by H, and nothing shrinks with distance.
IRON, IRONL, IROND = '#5d636e', '#7a818d', '#424752'
DIM, DIML, DEEP = '#3a3f4a', '#474d59', '#23262e'                          # the same steel in shade, for what shows between the bars
