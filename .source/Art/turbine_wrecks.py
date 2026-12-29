# Three wrecks of the ocean current turbine: python turbine_wrecks.py [output folder]. The parts come from krita_turbine_wreck_parts.py;
# the damage tools are the rimworld-ruin-art skill's ruin_kit.py. 768 px = 3 x 3 cells, outline 10 px as on the working turbine.
import os
import sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.expanduser('~/.claude/skills/rimworld-ruin-art/scripts'))
from ruin_kit import Part, compose

OUT = sys.argv[1] if len(sys.argv) > 1 else HERE + '/../../Textures/Things/Building/Ruins/DR_CurrentTurbineWreck'
os.makedirs(OUT, exist_ok=True)
part = lambda name: Part(HERE + '/Parts/' + name + '.png').age()
def finish(letter, *parts): compose(parts, outline=10).save(OUT + '/CurrentTurbineWreck' + letter + '.png')


# A: still standing, leaning; the shell is holed, the lip torn, blades gone
base, body = part('south_base'), part('south_machine')
base.cut([(610, 230), (700, 230), (700, 330), (636, 320)], 2)
base.rust(120, 380, 34, 3).rust(330, 715, 30, 4).rust(640, 390, 26, 5).rust(180, 280, 22, 6)
body.hole([(232, 262), (322, 246), (330, 330), (286, 372), (238, 340)], 11)
body.cut([(480, 60), (620, 60), (620, 190), (540, 170)], 12)
body.rust(214, 480, 40, 13, 1, .8).rust(545, 200, 34, 14, 1, .5).rust(556, 520, 30, 15, 1).rust(300, 676, 30, 16, 2.4).rust(470, 420, 26, 17)
body.rust(462, 300, 14, 18, 1, .6)
finish('A', base, body.turn(-5, 384, 640))

# B: snapped in two; the intake end has dropped off the narrow end of the base
base, body = part('east_base'), part('east_machine')
torn = body.copy()
body.cut([(452, 0), (768, 0), (768, 768), (418, 768), (470, 420)], 21, inside='#2a2a28')
torn.cut([(486, 0), (0, 0), (0, 768), (456, 768), (505, 420)], 22, inside='#2a2a28')
base.rust(180, 200, 28, 23, 1, 1).rust(250, 728, 36, 24).rust(420, 600, 30, 25)
body.rust(330, 236, 18, 26, 2).rust(400, 540, 40, 27, 1.2).rust(168, 560, 36, 28, 1, .4).rust(260, 470, 24, 29, 2)
torn.rust(618, 300, 18, 30, 1, .8).rust(600, 540, 34, 31, 1).rust(560, 420, 20, 32)
finish('B', base, body.turn(-3, 300, 500, dx=-14), torn.turn(24, 550, 420, dx=30, dy=100))

# C: torn off its arms and lying across the base
base, body = part('north_base'), part('north_machine')
base.cut([(80, 520), (250, 520), (232, 640), (80, 610)], 41)
base.rust(140, 700, 36, 42, 2.4).rust(560, 720, 34, 43, 2.4).rust(600, 520, 24, 44).rust(400, 280, 26, 45)
body.hole([(440, 330), (520, 320), (530, 400), (462, 420)], 51)
body.cut([(120, 60), (300, 60), (270, 128), (200, 175), (120, 190)], 52)
body.rust(260, 220, 36, 53, 1).rust(240, 560, 44, 54, 1, .4).rust(500, 520, 34, 55, 1.4).rust(440, 700, 32, 56, 2.2).rust(300, 400, 24, 57)
finish('C', base, body.turn(38, 384, 400, dx=10, dy=-10, scale=.94))
