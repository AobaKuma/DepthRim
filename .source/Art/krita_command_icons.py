# 指令按鈕圖標（256 px）：放養、自動重複放養、收成、緊急收成、調查地標。
# 用 rimworld-texture-art 的 krita_run.py 執行；畫風沿用 DR_Anchoring 等潛艇圖標：深灰＋暗紅的主體、白色符號、粗黑邊。
S, EDGE = 256, 9
GREY, RED, WHITE, SHADE, YELLOW = '#454545', '#7a2b2b', '#e8e8e6', '#b4b6b4', '#e0b93c'
OUT = TEX + '/../UI/Commands/'

body = smooth([(22, 130), (58, 94), (108, 78), (158, 100), (190, 118), (236, 78), (236, 78), (216, 128), (236, 178), (236, 178), (190, 138), (158, 160), (108, 178), (58, 164)])
fin = smooth([(88, 90), (112, 50), (112, 50), (156, 100), (156, 100)])
belly = smooth([(22, 130), (22, 130), (100, 140), (190, 134), (190, 138), (158, 160), (108, 178), (58, 164)])


def fish(x, y, scale, angle=0):
    t = 'translate(%g %g) rotate(%g) scale(%g) translate(-128 -128)' % (x, y, angle, scale)
    return stroked('Fish', [body, fin], EDGE, t, ('Fish fill', poly(fin, GREY) + poly(body, GREY) + poly(belly, RED) + poly(ellipse(62, 118, 10, 10), WHITE), t))


def symbol(name, svg): return name, [(name + ' fill', svg, 'translate(0 0)')], EDGE + 1


def icon(name, *groups):
    d, n = document(name, S, list(groups))
    export(d, n, OUT + name + '.png'); save(d, n, name)


# 放養：魚＋加號
icon('DR_CageStock', fish(120, 108, .92), symbol('Plus', box(183, 146, 211, 240, WHITE) + box(150, 179, 244, 207, WHITE)))

# 自動重複放養：兩支循環箭頭圍著魚
def turn(start, end, r=94):
    p = lambda a, q=r: (128 + q * cos(a * pi / 180), 128 + q * sin(a * pi / 180))
    e, f = p(end), (-sin(end * pi / 180), cos(end * pi / 180))
    tip = (e[0] + 40 * f[0], e[1] + 40 * f[1])
    return ('<path d="M %g %g A %g %g 0 0 1 %g %g" fill="none" stroke="%s" stroke-width="20"/>' % (*p(start), r, r, *e, WHITE)) + poly([p(end, r - 29), p(end, r + 29), tip], WHITE)
icon('DR_CageAutoRestock', fish(128, 128, .56), symbol('Cycle', turn(200, 318) + turn(20, 138)))

# 收成：魚被撈網撈起
bag = smooth([(30, 122), (30, 122), (48, 184), (104, 232), (160, 184), (178, 122), (178, 122)])
mesh = ''.join(line(p, WHITE, 6) for p in ('M 66 134 L 84 214', 'M 104 136 L 104 226', 'M 142 134 L 124 214', 'M 40 160 Q 104 178 168 160', 'M 58 194 Q 104 210 150 194'))
net = symbol('Net', line('M 180 116 L 230 70', GREY, 20) + poly(bag, '#5d676d') + mesh + line('M 28 118 Q 104 142 180 118', WHITE, 16))
catch = fish(104, 92, .68, 62)
icon('DR_CageHarvest', catch, net)
# 緊急收成：同一張網＋警告三角。放左上角：下方會被兩行文字蓋住，右上角是開關的勾叉
icon('DR_CageEmergencyHarvest', fish(124, 92, .68, 80), net, symbol('Warning', poly([(56, 18), (102, 102), (12, 102)], YELLOW) + box(51, 46, 61, 76, '#1c1c1c') + box(51, 82, 61, 92, '#1c1c1c')))

# 調查地標：放大鏡裡的地標
pin = smooth([(108, 152), (108, 152), (80, 104), (84, 74), (108, 62), (132, 74), (136, 104)])
icon('DR_Investigate', symbol('Lens', line('M 160 156 L 222 218', GREY, 32) + poly(ellipse(108, 104, 80, 80), WHITE) + poly(ellipse(108, 104, 62, 62), '#4f646e')),
     symbol('Pin', poly(pin, RED) + poly(ellipse(108, 94, 11, 11), '#1c1c1c')))
