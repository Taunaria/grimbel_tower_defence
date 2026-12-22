"""Blender 5.3, from the repository root. Export only the B1 library."""
from math import cos, sin, tau, pi
from pathlib import Path
import bpy
from mathutils import Vector, Euler

# Workshop palette and corner paint convention. Design in metres, then use
# KitBuild's 2 / 2.4 scale once on the Unity model child. Front is Blender -Y.
wood, oak, cut, bark = "98552d", "c37a39", "edb763", "553024"
iron, brass, gold = "393747", "c37532", "ffbd43"
red, clay, wine, ivory = "c13721", "ee6030", "771e28", "ffdf9a"
rock, slate, light = "786f70", "574f52", "aa9880"
verts, faces, paints = [], [], []
inventory = {}


def polygon(indices, color, shade=1):
    faces.append(indices)
    paints.append(tuple((int(color[i:i+2], 16)/255)**2.2 * shade for i in (0, 2, 4)) + (1,))


def solid(center, rows, color, rotation=(0, 0, 0)):
    q = Euler(rotation).to_matrix()
    n = len(rows[0])
    start = len(verts)
    for row in rows:
        verts.extend(Vector(center) + q @ Vector(p) for p in row)
    polygon(list(reversed(range(start, start+n))), color, .76)
    for row in range(len(rows)-1):
        for i in range(n):
            a = start + n*row + i
            b = start + n*row + (i+1) % n
            polygon((a, b, b+n, a+n), color, (.92, 1, .84, 1.06, .95)[i % 5])
    polygon(list(range(len(verts)-n, len(verts))), color, 1.08)


def box(center, dims, color, rotation=(0, 0, 0), bevel=False):
    x, y, z = [d/2 for d in dims]
    t = min(x, y, z)*.38 if bevel and near else 0
    corners = [(-x, -y), (x, -y), (x, y), (-x, y)]
    if t:
        corners = [(-x+t,-y),(x-t,-y),(x,-y+t),(x,y-t),(x-t,y),(-x+t,y),(-x,y-t),(-x,-y+t)]
    solid(center, [[(a,b,h) for a,b in corners] for h in (-z,z)], color, rotation)


def turn(center, profile, color, n, rotation=(0, 0, 0)):
    angles = [tau*i/n for i in range(n)]
    solid(center, [[(r*cos(a), r*sin(a), h) for a in angles] for h,r in profile], color, rotation)


def disc(center, radius, depth, color, rotation=(0,0,0), sides=None):
    turn(center, [(-depth/2,radius), (depth/2,radius)], color, sides or (10,7,5)[lod], rotation)


def window(center, angle, r):
    # Round amber panes inset into a dark reveal with a honey-coloured frame.
    x,y,z = center
    def at(offset):
        return (x+sin(angle)*offset, y-cos(angle)*offset, z)
    rot = (pi/2,0,angle)
    disc(center,r,.085,bark,rot)
    if not far:
        disc(at(.045),r*.89,.024,cut,rot)
    disc(at(.059),r*.73,.03,"ffcf58",rot)
    if not far:
        for w,h in [(r*1.65,.026),(.026,r*1.65)]:
            box(at(.079),(w,.026,h),wood,(0,0,angle))


def base():
    n = (20,16,10)[lod]
    turn((0,0,0),[(0,.66),(.24,.68),(.29,.64)],slate,n)
    turn((0,0,0),[(.24,.63),(1.28,.68)],wood,n)
    for i in range(n):
        a = tau*i/n
        if near:
            box((.645*cos(a),.645*sin(a),.13),(.11,4.0/n,.24),
                (rock,light,rock,slate)[i%4],(0,0,a),True)
        if near:
            box((.644*cos(a),.644*sin(a),.78),(.049,.018,.98),bark,(0,-.045,a))
    for z in (() if far else (.29,1.22)):
        disc((0,0,z),.685,.076,oak,sides=n)
    for a in (.96,-.96,pi):
        window((.65*sin(a),-.65*cos(a),.805),a,.187)
    # Arched lintel, individual oak leaves, dark jambs, straps and brass pull.
    front = (pi/2,0,0)
    disc((0,-.642,.91),.318,.134,bark,front)
    disc((0,-.702,.91),.257,.052,oak,front)
    for s in (-1,1):
        box((s*.285,-.651,.56),(.09,.145,.75),bark,bevel=True)
    count = 1 if far else 5
    for i in range(count):
        x = ((i+.5)/count-.5)*.49
        box((x,-.69,.571),(.48/count,.074,.718),oak if i%2==0 else wood)
    if not far:
        for i in range(9):
            a = i*pi/8
            box((.286*cos(a),-.727,.91+.286*sin(a)),(.085,.074,.116),
                cut if i==4 else oak,(0,-a,0),True)
        if near:
            for s in (-1,1):
                box((s*.284,-.73,.613),(.046,.028,.584),oak,bevel=True)
                for z in (.335,.884):
                    disc((s*.284,-.75,z),.023,.022,gold,front,7)
        for z in (.43,.84):
            box((-.128,-.74,z),(.23,.04,.05),iron)
            if near:
                for x in (-.185,-.062):
                    disc((x,-.765,z),.014,.016,gold,front,6)
        disc((.105,-.762,.637),.061,.064,gold,front)
        disc((.105,-.799,.637),.032,.015,bark,front)
    for i in range(3):
        box((0,-.935+i*.106,.04+i*.08),(.608,.128,.08),oak if i!=1 else cut,bevel=True)


def cap(z, radius, x=0, y=0, small=False):
    # Domed workshop profile with a rolled lip. Spots follow the two roof slopes.
    n = (20,14,9)[lod]
    if small:
        n = (12,9,7)[lod]
    turn((x,y,z),[(-.04*radius,.65*radius),(.063*radius,.97*radius)],cut,n)
    profile = [(.052,.95),(.12,1),(.2,.986),(.49,.76),(.69,.425),(.74,.13)]
    if far:
        profile = [(.05,.96),(.15,1),(.49,.76),(.74,.23)]
    turn((x,y,z),[(h*radius,r*radius) for h,r in profile],red,n)
    if not far:
        disc((x,y,z+.089*radius),radius*.99,.044*radius,wine,sides=n)
    count = (13,9,5)[lod] if not small else (7,5,3)[lod]
    for i in range(count):
        a = tau*(i+.22)/count
        r,h,tilt = (.871,.343,.91) if i%2==0 else (.603,.588,.536)
        # Leave room for the chimney and the window ledge.
        if not small and ((cos(a)<-.45 and sin(a)>.28 and r<.7) or
                          (cos(a)>.46 and sin(a)<-.53 and r<.7)):
            continue
        # Chamfered cream inlays, buried slightly to meet the polygonal surface.
        size = radius*(.115 if i%3 else .072)
        center = (x+r*radius*cos(a), y+r*radius*sin(a), z+h*radius)
        turn(center,[(-.09*radius,size),(.016*radius,size*.89)],ivory,(9,6,4)[lod],(0,tilt,a))


def roof():
    cap(0,.993)
    turn((-.417,.27,0),[(.39,.083),(.84,.083),(.85,.116),(.91,.116)],iron,(10,7,5)[lod])
    turn((-.417,.27,0),[(.89,.145),(.93,.145),(1.016,.036)],brass,(10,7,5)[lod])


def frame():
    for s in (-1,1):
        for t in ((-1,) if far else (-1,1)):
            box((.485*s,.485*t,.766),(.115,.115,1.08),oak,bevel=True)
            if near:
                box((.485*s,.485*t,.365),(.139,.139,.114),brass,bevel=True)
    disc((0,0,1.19),.73,.112,oak,sides=(16,12,8)[lod])
    if near:
        for i in range(12):
            a = tau*i/12
            disc((.73*cos(a),.73*sin(a),1.19),.029,.026,gold,(0,pi/2,a),6)
    box((.693,-.49,1.184),(.55,.088,.09),oak,bevel=True)
    box((.851,-.49,1.038),(.024,.024,.23),iron)
    turn((.851,-.49,.77),[(0,.06),(.075,.117),(.195,.08)],"ffe477",(9,7,5)[lod])
    for z in (() if far else (.777,.965)):
        disc((.851,-.49,z),.107,.046,brass)
    if near:
        for s in (-1,1):
            box((.851+s*.087,-.49,.866),(.018,.021,.17),iron)


def annex():
    # The origin sits in the middle of the additional 1 x 2 plot.
    for s in (-1,1):
        for t in (-1,1):
            box((s*.371,t*.501,.412),(.105,.106,.824),wood,bevel=True)
    box((0,0,.12),(.85,1.11,.24),rock,bevel=True)
    box((0,.48,.54),(.75,.066,.68),bark)
    # Tie the roof to the inner posts and bridge the gap to the round wall.
    if not far:
        for t in (-1,1):
            box((.371,t*.501,.905),(.105,.106,.23),oak,bevel=True)
            box((.516,t*.314,.788),(.48,.088,.106),wood,bevel=True)
        for z in (.38,.635):
            box((-.372,0,z),(.066,1.08,.14),oak,bevel=True)
        box((-.38,0,.742),(.127,1.212,.106),wood,bevel=True)
        if near:
            for t in (-1,1):
                for z in (.326,.662):
                    box((-.371,t*.501,z),(.129,.13,.06),brass,bevel=True)
            for x in (-.156,.22,.58):
                box((x,0,.986+.352*x),(.04,1.26,.034),wine,(0,-.339,0))
    for j in range(3 if not far else 2):
        for i in range(3-j):
            x = (i-(2-j)*.5)*.216
            z = .35+j*.182
            disc((x,-.01,z),.108,.968,wood,(pi/2,0,0),(9,6,5)[lod])
            if near:
                disc((x,-.502,z),.087,.025,cut,(pi/2,0,0),8)
                disc((x,-.519,z),.043,.011,oak,(pi/2,0,0),7)
    # A shallow lean-to meets the house at local +X (Unity -X).
    box((.216,0,.96),(1.30,1.259,.09),bark,(0,-.339,0))
    count = (6,4,1)[lod]
    for i in range(count):
        box((.201,1.246*((i+.5)/count-.5),1.034),(1.304,1.224/count,.081),
            red if i%2==0 else clay,(0,-.339,0),True)
    if not far:
        for s in (-1,1):
            box((.201,s*.63,.99),(1.32,.052,.11),oak,(0,-.339,0))


def loft():
    disc((0,0,1.54),.63,.623,wood,sides=(16,12,8)[lod])
    for s in (-1,1):
        for t in (-1,1):
            box((s*.464,t*.464,1.52),(.106,.106,.69),cut,bevel=True)
    for z in (() if far else (1.32,1.78)):
        disc((0,0,z),.732,.097,bark,sides=(16,12,8)[lod])
    # Rear ladder and front porch.
    for s in (-1,1):
        if not far:
            box((s*.163,.783,.8142),(.056,.067,1.632),oak,(.119,0,0))
        box((s*.388,-.812,.63),(.092,.094,1.247),wood,bevel=True)
        box((s*.388,-.812,.12),(.15,.16,.24),light,bevel=True)
        box((s*.235,-.672,1.32),(.59,.57,.085),red,(0,s*.479,0),True)
        box((s*.235,-.949,1.277),(.59,.068,.097),cut,(0,s*.479,0))
    for i in range(0 if far else 7):
        z = .166+i*(.196 if not far else .34)
        box((0,.88-.119*z,z),(.387,.053,.05),cut)
    for a in (() if far else (-1.32,1.32)):
        window((.63*sin(a),-.63*cos(a),1.549),a,.147)
    # Offset upper cap and dormer silhouette, visible even at the far LOD.
    turn((.374,.012,2.24),[(0,.337),(.501,.325)],oak,(13,10,7)[lod])
    cap(2.665,.487,.374,.012,True)
    if not far:
        window((.374,-.341,2.538),0,.136)
        box((.374,-.422,2.428),(.352,.135,.068),wood)
        if near:
            for s in (-1,1):
                box((.374+s*.095,-.323,2.706),(.232,.28,.05),oak,(0,s*.542,0),True)
                box((.374+s*.095,-.461,2.701),(.232,.038,.06),cut,(0,s*.542,0))
            for i in range(4):
                disc((.255+i*.077,-.479,2.469),.038,.052,ivory,(pi/2,0,0),6)
            # Hanging patch and bronze fasteners beside the porch.
            box((.549,-.479,.54),(.186,.037,.393),wine,(0,.082,.64))
            box((.549,-.479,.745),(.248,.062,.062),gold,(0,0,.64))
        box((-.534,-.542,.403),(.39,.17,.125),oak)
        for i in range(5):
            x = -.664+i*.065
            z = .501+.026*(i%2)
            disc((x,-.56,.471),.056,.065,"74a33e",sides=6)
            disc((x,-.606,z),.042,.059,ivory if i%2 else clay,(pi/2,0,0),6)
            if near:
                disc((x,-.641,z),.017,.014,gold,(pi/2,0,0),6)
        for s in (-1,1):
            box((-.558+s*.042,-.518,1.504),(.209,.047,.061),cut,(0,s*.58,-.8))


def finish(name, pivot=0):
    name += ("Close","Normal","Distant")[lod]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(p-Vector((0,0,pivot)))*1.2 for p in verts],[],faces)
    assert not mesh.validate(), name
    attr = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for f,c in zip(mesh.polygons,paints):
        for i in f.loop_indices:
            attr.data[i].color=c
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    mod=obj.modifiers.new('Facets','TRIANGULATE')
    bpy.ops.object.modifier_apply(modifier=mod.name)
    assert all(f.area > 1e-10 for f in mesh.polygons), name
    inventory[name] = (len(mesh.polygons), obj.dimensions.copy())
    verts.clear()
    faces.clear()
    paints.clear()
    return obj


if __name__ == "__main__":
    output = Path("Unity/Assets/Kit/Models/Buildings/B1/Cottage.fbx").resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)

    for lod in range(3):
        near, far = lod == 0, lod == 2
        for name,build in [('Shell',base),('Woodstore',annex),('Cap',roof),('Frame',frame),('Loft',loft)]:
            if not near and name in ('Frame','Loft'):
                continue
            build()
            finish(name)
        # Only the close model needs independent trim. Bake the smaller crown
        # sets together to keep normal and distant views at three renderers.
        if not near:
            for tall in (False,True):
                roof()
                rise = 1.828 if tall else 1.26
                for v in verts:
                    v.z += rise
                frame()
                if tall:
                    loft()
                finish('High' if tall else 'Braced',rise)

    for detail, limit in zip(("Close","Normal","Distant"), (8000,3500,1200)):
        modules = ["Shell","Woodstore"] + (["Cap","Frame","Loft"] if detail=="Close" else ["High"])
        total = sum(inventory[name+detail][0] for name in modules)
        print("Cottage III",detail,total,limit)
        assert total <= limit

    bpy.ops.export_scene.fbx(filepath=str(output),bake_anim=False,colors_type='SRGB')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(output),use_image_search=False)
    for obj in bpy.context.selected_objects:
        count, dims = inventory.pop(obj.name)
        assert len(obj.data.polygons)==count and obj.data.color_attributes
        assert (obj.dimensions-dims).length<.0001, obj.name
        print('REIMPORT',obj.name,count,tuple(round(x/1.2,3) for x in dims))
    assert not inventory
