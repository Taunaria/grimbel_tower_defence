"""Build the B3 modular fortification in pilot units with Blender 5.3."""
import sys
from pathlib import Path

# Reuse the established kit's mesh, color and FBX reimport helpers without
# executing its production of unrelated assets.
kit = Path(__file__).resolve().parents[1] / 'GrimbelSet' / 'models.py'
source = kit.read_text(encoding='utf-8').split('# Tools pivot at the palm.')[0]
exec(compile(source, str(kit), 'exec'))

# One game cell is 1.2 pilot units. Posts are separate so a shared joint
# remains a single object even when four rotated modules meet.
for x in (-.45, -.27, -.09, .09, .27, .45):
    lathe((x, 0, .04), [(0, .081), (.9, .081), (1.12, .005)], oak, 6)
for z in (.29, .72):
    plank((0, -.085, z), (1.04, .08, .11), wood)
    for x in (-.43, 0, .43):
        gem((x, -.133, z), (.028, .015, .028), brass, n=6)
save('B3Straight')

# A stand-alone post is reusable as an end or a corner connection.
lathe((0, 0, 0), [(0, .12), (.94, .12), (1.07, .09)], wood, 8)
for z in (.16, .78):
    ring((0, 0, z), .12, .014, brass, n=10)
save('B3Post')

# Fixed posts and two independent leaves export separately. The leaves'
# origins are their hinge axes. Placement in Unity specifies their offsets.
for x in (-1.12, 1.12):
    lathe((x, 0, 0), [(0, .13), (1.3, .13), (1.38, .11)], wood, 8)
    ring((x, 0, 1.2), .13, .018, brass, n=10)
save('B3GateFrame')
for side in (-1, 1):
    for j in range(5):
        x = side * (.10 + .19*j)
        plank((x, 0, .62), (.18, .10, 1.20), oak)
    for z in (.24, .93):
        plank((side*.48, -.07, z), (.97, .06, .105), wood)
        for x in (.12, .48, .84):
            gem((side*x, -.105, z), (.026, .012, .026), brass, n=6)
    beam((side*.10, -.11, .26), (side*.84, -.11, .91), .045, wood, True)
    save('B3GateLeft' if side == 1 else 'B3GateRight')

# A distinct red pennant for the existing watchtower. It is an optional
# visual attachment and has no collision or simulation state.
plank((0, 0, 0), (.48, .035, .55), red)
gem((0, -.026, .10), (.13, .012, .07), ivory, n=8)
plank((0, -.023, -.04), (.065, .012, .16), ivory)
beam((-.28, 0, .30), (.28, 0, .30), .025, brass)
save('B3TowerPennant')

# The original tower is a single detailed mesh. A raw decimation tears its
# ladder and roof, so the distant silhouette is built from simple solid parts.
for x in (-.72, .72):
    for y in (-.65, .65):
        lathe((x*1.12,y*1.12,0), [(0,.18),(.22,.15)], rock, n=5)
        beam((x*1.12,y*1.12,0),(x,y,2.95),.12,wood,True)
plank((0,0,2.12),(1.85,1.7,.16),oak)
for x in (-.72,.72):
    for y in (-.65,.65):
        beam((x,y,2.1),(x,y,3.3),.065,wood,True)
for y in (-.65,.65):
    beam((-.72,y,2.65),(.72,y,2.65),.045,wood,True)
lathe((0,0,3.15),[(0,1.15),(.20,1.28),(.42,1.03),(.70,.40),(.76,.06)],red,n=10)
for x,y,z in ((-.58,-.38,3.75),(.48,-.4,3.78),(0,.57,3.79)):
    gem((x,y,z),(.17,.16,.055),ivory,n=5)
for x in (-.22,.22):
    beam((x,-1.06,0),(x,-.83,2.12),.045,wood,True)
for z in (.40,.80,1.20,1.60):
    beam((-.22,-1.06+.23*z/2.12,z),(.22,-1.06+.23*z/2.12,z),.035,oak,True)
save('B3TowerLOD2')

# Optional repair board, separate from the shared straight section.
plank((.08, .14, .53), (.42, .065, .18), red, (0, -.12, 0))
for x in (-.08, .24):
    gem((x, .181, .53), (.025, .012, .025), brass, n=3)
save('B3Repair')
