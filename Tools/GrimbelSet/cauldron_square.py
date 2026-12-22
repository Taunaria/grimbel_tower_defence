"""Generate separate B5 props in metres. Blender -Y is the front."""
from math import pi, sin, cos, tau
from pathlib import Path
import sys
import bpy
from mathutils import Euler, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import cottage as kit
from cottage import box, disc, turn, wood, oak, cut, bark, iron, brass, gold, red, ivory, rock, slate, light

output = Path("Unity/Assets/Kit/Models/Buildings/B5/Square.fbx").resolve()
output.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

def stone():
    n = (12, 8, 6)[kit.lod]
    for i in range(n):
        a = tau*i/n
        box((.67*cos(a),.67*sin(a),.07),(.19,.28,.14),
            (rock,slate,light)[i%3],(0,0,a),True)

def platform():
    box((0,0,.34),(.63,.48,.68),bark)
    for i in range(3 if kit.near else 1):
        box(((i-1)*.205 if kit.near else 0,0,.697),
            (.198 if kit.near else .61,.46,.035),oak)
    if not kit.far:
        for x in (-.26,.26):
            box((x,0,.36),(.045,.5,.72),wood)
        box((0,-.31,.12),(.55,.18,.24),wood)
        box((0,-.25,.34),(.55,.18,.24),oak)

def banner():
    box((0,0,.68),(.11,.11,1.36),oak,bevel=True)
    box((0,0,.10),(.19,.19,.20),rock,bevel=True)
    box((0,0,1.31),(.54,.09,.09),wood)
    box((.14,0,1.05),(.27,.035,.42),red)
    if not kit.far:
        disc((.14,-.024,1.08),.068,.022,ivory,(pi/2,0,0))
        box((-.18,0,1.12),(.04,.04,.30),brass)
        box((-.18,0,.94),(.13,.13,.20),gold,bevel=True)
        for z in (.83,1.05):
            box((-.18,0,z),(.15,.15,.035),iron)

def bench():
    box((0,0,.33),(.7,.25,.07),oak,bevel=True)
    for x in (-.26,.26):
        box((x,0,.16),(.08,.18,.32),wood)

def barrel():
    turn((0,0,0),[(0,.13),(.15,.16),(.30,.13)],wood,(10,8,6)[kit.lod])
    if not kit.far:
        for z in (.06,.24):
            disc((0,0,z),.155,.025,iron)

def crate():
    box((0,0,.15),(.30,.30,.30),oak,bevel=True)
    if not kit.far:
        for z in (.05,.25):
            box((0,-.153,z),(.32,.025,.04),wood)
        box((0,-.164,.15),(.33,.02,.035),wood,(0,.65,0))

def basket():
    turn((0,0,0),[(0,.13),(.18,.18),(.20,.18)],oak,(12,8,6)[kit.lod])
    if not kit.far:
        for z in (.055,.13,.19):
            disc((0,0,z),.18,.012,bark)
        box((-.18,0,.25),(.025,.025,.22),wood)
        box((.18,0,.25),(.025,.025,.22),wood)
        box((0,0,.36),(.38,.025,.025),wood)

for lod in range(3):
    kit.lod, kit.near, kit.far = lod, lod == 0, lod == 2
    for name, build in [('Stone',stone),('Platform',platform),('Banner',banner),
                        ('Bench',bench),('Barrel',barrel),('Crate',crate),('Basket',basket)]:
        build()
        kit.finish(name)
    # Keep individual parts above; bake a display-only combination per LOD.
    for build,x,z,yaw in ((stone,0,0,0),(platform,-.98,-.8,0),
                          (banner,-1.15,.95,0),(banner,1.15,.95,180),
                          (bench,-1.12,-1.13,45),(barrel,1.19,-1.12,0),
                          (crate,.88,-1.18,0)):
        start = len(kit.verts)
        build()
        rotation = Euler((0,0,-yaw*pi/180)).to_matrix()
        for i in range(start,len(kit.verts)):
            kit.verts[i] = rotation @ Vector(kit.verts[i]) + Vector((-x,-z,0))
    kit.finish("Stage")

bpy.ops.export_scene.fbx(filepath=str(output),bake_anim=False,colors_type='SRGB')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(output),use_image_search=False)
for obj in bpy.context.selected_objects:
    count, dims = kit.inventory.pop(obj.name)
    assert len(obj.data.polygons) == count and obj.data.color_attributes
    assert (obj.dimensions-dims).length < .001, obj.name
    assert all(f.area > 1e-10 for f in obj.data.polygons)
    print("B5 REIMPORT",obj.name,count,flush=True)
assert not kit.inventory
