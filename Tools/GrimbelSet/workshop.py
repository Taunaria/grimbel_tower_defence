"""Generate the B2 gallery library. Blender -Y faces the viewer, +Z is up."""
from math import pi, sin, cos, tau
from pathlib import Path
import sys
import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import cottage as kit
from cottage import (box, disc, turn, window, wood, oak, cut, bark, iron,
                     brass, gold, clay, wine, ivory, rock, slate, light)

output = Path("Unity/Assets/Kit/Models/Buildings/B2/Tinker.fbx").resolve()
output.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
front = (pi/2, 0, 0)
side = (0, pi/2, 0)
steel = "b9c3c6"


def post(x, y, h, width):
    box((x,y,h/2), (width,width,h), oak, bevel=True)
    if not far:
        box((x,y,.102), (width+.064,width+.064,.204), rock, bevel=True)
        box((x,y,.245), (width+.018,width+.018,.084), brass)


def spanner(x,y,z,length):
    # Open jaws with an angled handle and iron socket at the heel.
    def at(u,v=0):
        return x+length*(.94*u-.34*v), y, z+length*(.34*u+.94*v)
    box(at(0), (length*.81,.046,length*.122), steel, (0,-.347,0))
    disc(at(-.38),length*.13,.06,steel,front)
    if not far:
        disc(Vector(at(-.38))-Vector((0,.034,0)),length*.064,.019,iron,front,6)
    box(at(.30),(.14*length,.058,.33*length),steel,(0,-.347,0))
    for s in (-1,1):
        box(at(.402,s*.139),(.217*length,.058,.084*length),steel,(0,-.347-s*.13,0))
    if near:
        for i in (-.18,.16):
            box(at(i),(.048,.075,.132),gold,(0,-.347,0),True)


def house():
    # Keep a recessed doorway between jambs. No platform across the approach.
    box((0,.47,.635),(1.32,.37,1.27),"edbd80",bevel=True)
    box((0,.271,.58),(.79,.055,1.16),"391f1c")
    box((0,-.304,.026),(.7,1.27,.052),wood)
    if not far:
        for i in range(6):
            box((0,-.83+i*.182,.05),(.696,.177,.024),oak if i%2 else wood)
        for i in range(3):
            box((0,.159,.235+i*.285),(.7,.163,.051),oak)
            for x in (-.231,-.101,.167):
                disc((x,.137,.331+i*.285),.054,.143,brass if x>0 else clay)
    for s in (-1,1):
        box((s*.508,-.105,.635),(.304,.78,1.27),"edbd80",bevel=True)
        box((s*.516,-.105,.115),(.321,.813,.23),slate,bevel=True)
        if near:
            for i in range(5):
                box((s*.654,-.37+.222*i,.11),(.092,.216,.213),
                    (rock,light,slate)[i%3],bevel=True)
            box((s*.677,.113,.476),(.127,.528,.084),wood,bevel=True)
            for i in range(4):
                disc((s*.712,-.054+i*.113,.538),.065,.083,"80ac39",sides=6)
        for i in range(3 if not far else 1):
            a = (i+.5)*pi/6
            box((s*.389*cos(a),-.769,.746+.389*sin(a)),(.094,.208,.212),oak,
                (0,-s*a,0),True)
        post(.633*s,.632,1.31,.114)
        post(.633*s,-.451,1.28,.114)
        post(.417*s,-.774,1.115,.144)
        window((.66*s,.11,.744),pi/2*s,.219)
        box((s*.255,-.655,1.246),(.676,.533,.103),wood,(0,s*.542,0))
        box((s*.255,-.888,1.231),(.682,.098,.123),cut,(0,s*.542,0),True)
        if not far:
            box((.648*s,.075,.32),(.074,1.18,.086),wood)
            box((s*.41,-.866,1.062),(.157,.114,.137),gold,bevel=True)
            for i in range(3):
                box((s*(.074+.15*i),-.656,1.42-.091*i),(.186,.478,.064),
                    (clay,wood,oak)[i],(0,s*.542,0))
    window((0,.654,.74),pi,.236)
    box((0,-.743,1.128),(.735,.282,.242),bark)
    spanner(0,-.946,1.226,.71)
    kit.cap(1.252,.959,0,.026)
    turn((-.398,.26,1.25),[(.39,.09),(.85,.093),(.86,.132),(.91,.132)],iron,(12,8,5)[lod])
    turn((-.398,.26,1.25),[(.89,.145),(.94,.145),(1.03,.024)],gold,(12,8,5)[lod])
    if not far:
        window((0,-.818,1.632),0,.136)
        for s in (-1,1):
            box((s*.095,-.771,1.79),(.257,.24,.055),oak,(0,s*.613,0))
        # Hoop-bound barrel and rear crate.
        turn((-.716,-.65,0),[(0,.124),(.166,.156),(.333,.119)],wood,10)
        for z in (.057,.257):
            disc((-.716,-.65,z),.152,.046,iron)
        box((.36,.812,.131),(.29,.252,.262),oak,bevel=True)
        for s in (-1,1):
            box((.36,.945,.131),(.341,.03,.044),cut,(0,s*.635,0))
        for y,z in ((.752,.08),(.912,.08),(.832,.21856)):
            disc((-.242,y,z),.08,.51,wood,side,8)
        if near:
            for x in (-.418,.418):
                for z in (.234,1.02):
                    disc((x,-.931,z),.029,.025,gold,front,7)
            for i in range(6):
                box((-.54+i*.214,.651,.121),(.209,.088,.229),rock if i%2 else light,bevel=True)
            for s in (-1,1):
                box((s*.284,.665,.733),(.116,.083,.46),oak,bevel=True)
                for z in (.596,.876):
                    box((s*.284,.716,z),(.124,.035,.038),iron)
            box((0,.689,.47),(.766,.116,.069),wood)
            box((.377,-.914,.865),(.096,.09,.148),"ffdf5b",bevel=True)
            for z in (.779,.947):
                box((.377,-.914,z),(.14,.125,.043),iron,bevel=True)
            box((.377,-.905,1.01),(.024,.024,.105),brass)


def awning():
    if near:
        for i in range(7):
            box(((i-3)*.116,-.343,1.016),(.107,.137,.049),cut if i%2 else oak,(.193,0,0),True)
    for s in (-1,1):
        post(s*.352,.25,1.03,.083)
        if not far:
            box((s*.352,.08,.94),(.062,.5,.062),wood,(.55,0,0))
    box((0,.03,1.023),(.863,.824,.086),bark,(.193,0,0))
    if not far:
        for i in range(7):
            box(((i-3)*.116,.018,1.074),(.111,.831,.05),oak if i%2 else wood,(.193,0,0),True)


def bench():
    box((0,.184,.4645),(.582,.057,.929),bark)
    box((0,0,.396),(.601,.346,.081),cut,bevel=True)
    for s in (-1,1):
        box((s*.232,-.114,.187),(.083,.084,.374),wood,bevel=True)
        if not far:
            box((s*.232,.133,.188),(.083,.084,.376),wood)
    if near:
        for z in (.24,.48,.72):
            box((0,.218,z),(.587,.036,.048),wood)
        for i in range(5):
            box((-.226+i*.113,.215,.465),(.109,.015,.906),oak if i%2 else wood)
    box((0,.126,.747),(.564,.05,.05),oak)
    if not far:
        box((0,0,.096),(.48,.272,.052),oak)
        for i in range(4):
            x = -.204+i*.136
            box((x,.093,.673),(.034,.042,.252),steel if i%2 else cut)
            box((x,.088,.796),(.107,.063,.071),iron if i%2==0 else steel,bevel=True)
        box((.184,-.14,.381),(.086,.176,.166),iron,bevel=True)
        disc((.184,-.239,.365),.025,.156,steel)
        if near:
            box((-.119,0,.44),(.212,.153,.01),ivory,(0,0,.2))
            disc((.044,.07,.485),.048,.097,brass)
            for x in (-.255,.256):
                disc((x,.093,.744),.021,.028,gold,front)


# Axis of the wheel is X. The free line leaves the front tangent.
axle = (.342,-1.045,1.543)
radius = .091


def wheel(center):
    x,y,z = center
    disc(center,radius,.105,oak,side)
    for s in (-1,1):
        disc((x+s*.054,y,z),.108,.026,brass,side)
        if not far:
            disc((x+s*.074,y,z),.045,.034,iron,side)
            box((x+s*.071,y,z),(.014,.148,.019),gold)


def crane():
    x,y,z = axle
    post(x,0,1.565,.139)
    box((x,-.414,z),(.126,.976,.121),oak,bevel=True)
    for s in (-1,1):
        box((x+s*.093,-.948,z),(.036,.265,.064),iron)
    disc(axle,.026,.228,gold,side,8)
    box((x,-.284,1.252),(.093,.808,.091),wood,(-.788,0,0))
    if near:
        for h in (.34,1.052,1.493):
            box((x,0,h),(.166,.165,.062),iron,bevel=True)
            disc((x,-.086,h),.023,.022,gold,front,7)
        for i in range(3):
            box((x,-.179-i*.289,z),(.154,.044,.154),iron,bevel=True)
        for s in (-1,1):
            disc((x+s*.079,0,1.481),.044,.052,gold,side,8)
    else:
        wheel(axle)


def sling():
    # Origin is the top of the hook assembly, 0.48 m above the ground at rest.
    disc((0,0,-.038),.047,.076,brass)
    for j in range(5):
        a = (j-2)*.64
        box((-.052*sin(a),0,-.103-.052*cos(a)),(.048,.032,.029),iron,(0,a,0))
    box((.049,0,-.077),(.029,.032,.089),iron)
    for s in (-1,1):
        box((0,s*.083,-.222),(.021,.235,.022),cut,(-s*.716,0,0))
        box((0,s*.134,-.389),(.298,.031,.182),brass)
    for i in range(2):
        box((0,0,-.437+i*.086),(.279,.392,.0859),oak if i else wood,bevel=True)


def part(name, build, parent=None, location=(0,0,0)):
    build()
    obj = kit.finish(name)
    obj.parent = parent
    obj.location = Vector(location)*1.2
    return obj


for lod, limit in enumerate((10000,4500,1500)):
    near, far = lod == 0, lod == 2
    kit.lod, kit.near, kit.far = lod, near, far
    count = len(kit.inventory)
    part("House",house)
    part("Canopy",awning)
    part("Bank",bench)
    mast = part("Mast",crane)
    if near:
        part("Wheel",lambda: wheel((0,0,0)),mast,axle)
    outlet = (axle[0],axle[1]-radius,axle[2])
    part("Line",lambda: disc((0,0,-.5),.013,1,cut,sides=6),mast,outlet)
    part("Hook",sling,mast,(outlet[0],outlet[1],.48))
    total = sum(v[0] for v in list(kit.inventory.values())[count:])
    print("B2",lod,total,limit,flush=True)
    assert total <= limit

pivots = {o.name: (o.parent.name if o.parent else None, o.location.copy())
          for o in bpy.context.scene.objects}
bpy.ops.export_scene.fbx(filepath=str(output),bake_anim=False,colors_type='SRGB')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(output),use_image_search=False)
for obj in bpy.context.selected_objects:
    count, dims = kit.inventory.pop(obj.name)
    parent, origin = pivots[obj.name]
    assert (obj.parent.name if obj.parent else None) == parent
    assert (obj.location-origin).length < .001, obj.name
    assert len(obj.data.polygons)==count and obj.data.color_attributes
    assert (obj.dimensions-dims).length<.001, obj.name
    assert all(f.area>1e-10 and f.normal.length>.99 for f in obj.data.polygons)
assert not kit.inventory
print("B2 reimport passed",len(pivots))
