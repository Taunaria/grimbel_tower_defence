"""Blender 5.3 · handcrafted Grimbel kit in pilot units. Run from repo root."""
import math
import random
import sys
from pathlib import Path
from math import sin, cos, pi, tau
import bpy
from mathutils import Vector as V, Euler

out = Path(sys.argv[-1]).resolve()
out.mkdir(parents=True, exist_ok=True)
rng = random.Random(759)
wood, oak, cut, bark = '98552d', 'c37a39', 'edb763', '553024'
iron, steel, brass, gold = '393747', '817b80', 'c37532', 'ffbd43'
red, clay, wine, ivory = 'c13721', 'ee6030', '771e28', 'ffdf9a'
moss, leaf, pine, lime = '659535', 'a2bf38', '235641', 'd4f54b'
rock, slate, light, blue = '655f68', '474555', '9c9390', '207885'
verts, faces, colors = [], [], []


def face(indices, color, value=1):
    faces.append(indices)
    colors.append(tuple((int(color[i:i+2],16)/255)**2.2 * value for i in (0,2,4)) + (1,))


def loft(rows, color):
    n = len(rows[0])
    start = len(verts)
    for row in rows:
        verts.extend(row)
    face(list(reversed(range(start, start+n))),color,.78)
    for j in range(len(rows)-1):
        for i in range(n):
            a = start + j*n+i
            b = start + j*n+(i+1)%n
            face((a,b,b+n,a+n),color,rng.uniform(.86,1.08))
    end = start+(len(rows)-1)*n
    face(list(range(end,end+n)),color,1.12)


def lathe(p, profile, color, n=12, rot=(0,0,0), wobble=0):
    q = Euler(rot).to_matrix() if isinstance(rot,tuple) else rot
    points = [(cos(i*tau/n),sin(i*tau/n),rng.uniform(-1,1)*wobble) for i in range(n)]
    loft([[V(p)+q@V((x*r*(1+d),y*r*(1+d),z+d*r*.38)) for x,y,d in points]
          for z,r in profile],color)


def beam(a,b,r,color,square=False):
    a,b = V(a),V(b)
    length = (b-a).length
    q = (b-a).to_track_quat('Z','Y').to_matrix()
    bevel = min(length*.15,r*.15)
    lathe(a,[(0,.82*r),(bevel,r),(length-bevel,r),(length,.82*r)],color,4 if square else 9,q)


def plank(p,size,color,rot=(0,0,0)):
    x,y,z = [i/2 for i in size]
    t = min(x,y,z)*.28
    q = Euler(rot).to_matrix()
    ring = [(x-t,y),(-x+t,y),(-x,y-t),(-x,-y+t),(-x+t,-y),(x-t,-y),(x,-y+t),(x,y-t)]
    loft([[V(p)+q@V((a*f,b*f,h)) for a,b in ring]
          for h,f in ((-z,.94),(-z+t,1),(z-t,1),(z,.94))],color)


def gem(p,scale,color,rot=(0,0,0),n=9):
    q = Euler(rot).to_matrix()
    loft([[V(p)+q@(V((cos(tau*i/n)*cos(t),sin(tau*i/n)*cos(t),sin(t)))*V(scale))
           for i in range(n)] for t in (-1.35,-.65,0,.65,1.35)],color)


def ring(p,r,t,color,rot=(0,0,0),n=16):
    q = Euler(rot).to_matrix()
    base = len(verts)
    for i in range(n):
        for k in range(6):
            a,b = tau*i/n,tau*k/6
            verts.append(V(p)+q@V(((r+t*cos(b))*cos(a),(r+t*cos(b))*sin(a),t*sin(b))))
    for i in range(n):
        for k in range(6):
            face([base+(j%n)*6+l%6 for j,l in ((i,k),(i+1,k),(i+1,k+1),(i,k+1))],color)


def save(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    assert not mesh.validate(), name
    attr = mesh.color_attributes.new(name="Paint", type='BYTE_COLOR', domain='CORNER')
    for f,c in zip(mesh.polygons,colors):
        assert f.area > 1e-10
        for i in f.loop_indices:
            attr.data[i].color=c
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    # Triangulate before export so concave caps and bevels import consistently.
    mod=obj.modifiers.new('Facets','TRIANGULATE')
    bpy.ops.object.modifier_apply(modifier=mod.name)
    path=str(out/(name+'.fbx'))
    count=len(mesh.polygons)
    dims=obj.dimensions.copy()
    bpy.ops.export_scene.fbx(filepath=path,bake_anim=False,colors_type='SRGB')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path,use_image_search=False)
    restored=bpy.context.selected_objects[0]
    assert len(restored.data.polygons)==count and restored.data.color_attributes
    assert (restored.dimensions-dims).length<.0001,name
    print('REIMPORT',name,count,tuple(round(x,3) for x in dims))
    verts.clear()
    faces.clear()
    colors.clear()


# Tools pivot at the palm. The working edge is along local +Z.
beam((0,0,-.11),(0,0,.39),.035,oak)
for i in range(5):
    ring((0,0,-.09+i*.031),.033,.007,wine)
plank((0,0,.36),(.28,.11,.13),iron)
for s in (-1,1):
    plank((s*.125,0,.36),(.055,.122,.147),steel)
    gem((0,s*.059,.36),(.034,.012,.034),gold)
ring((0,0,.281),.036,.01,brass)
save('Hammer')

beam((0,0,-.2),(0,0,.48),.028,oak)
ring((0,0,-.23),.071,.018,iron,(pi/2,0,0))
beam((-.07,0,-.26),(.07,0,-.26),.023,red)
lathe((0,0,.31),[(0,.034),(.11,.048),(.17,.032)],iron)
plank((0,0,.51),(.24,.033,.22),steel)
for s in (-1,1):
    plank((s*.06,0,.615),(.14,.036,.048),iron,(0,.34*s,0))
plank((0,0,.477),(.036,.054,.15),iron)
save('Shovel')

lathe((0,0,0),[(0,.01),(.14,.055),(.68,.052),(.71,.044)],oak,7)
for z in (.47,.64):
    ring((0,0,z),.055,.013,wine)
plank((.07,0,.56),(.43,.076,.147),red,(0,-.1,0))
for s in (-1,1):
    for t in (-1,1):
        plank((.15,s*.04,.57+t*.027),(.095,.012,.025),ivory,(0,t*.53,0))
    gem((0,s*.046,.55),(.018,.014,.018),iron)
save('Stake')

# Cask hoops, inset end-grain and two retaining stakes.
for j in range(3):
    for i in range(4-j):
        y=(i-(3-j)/2)*.24
        z=.126+j*.205
        x=rng.uniform(.52,.63)
        beam((-x,y,z),(x,y,z),.121,rng.choice([bark,wood,oak]))
        for s in (-1,1):
            beam((s*x,y,z),(s*(x+.012),y,z),.094,cut)
            ring((s*(x+.012),y,z),.061,.006,oak,(0,pi/2,0),9)
for s in (-1,1):
    beam((0,s*.45,0),(0,s*.52,.49),.052,bark)
    beam((.01,s*.46,.14),(.01,s*.09,.645),.027,ivory)
beam((.01,-.09,.645),(.01,.09,.645),.027,ivory)
save('Logs')

for s in (-1,1):
    beam((-.58,s*.095,.22),(.94,s*.27,.54),.055,wood)
    beam((.39,s*.231,.45),(.45,s*.25,.015),.044,bark)
    beam((.72,s*.25,.5),(.96,s*.27,.546),.061,wine)
    for j in range(3):
        plank((0,s*(.25+.026*j),.468+.096*j),(.89+.048*j,.049,.097),[wood,oak,wood][j],(-s*.23,0,0))
    for x in (-.34,.34):
        plank((x,s*.31,.565),(.054,.044,.33),iron,(-s*.23,0,0))
        gem((x,s*.36,.68),(.019,.016,.019),brass)
    plank((s*.46,0,.56),(.055,.53,.27),oak,(0,s*.18,0))
plank((0,0,.41),(.94,.52,.06),bark)
ring((-.53,0,.228),.18,.047,bark,(pi/2,0,0))
ring((-.53,0,.228),.222,.012,iron,(pi/2,0,0))
for i in range(4):
    v=V((.18*cos(pi*i/4),0,.18*sin(pi*i/4)))
    beam(V((-.53,0,.228))-v,V((-.53,0,.228))+v,.018,oak)
beam((-.53,-.18,.228),(-.53,.18,.228),.065,iron)
save('Barrow')

for s in (-1,1):
    for y in (-.39,.39):
        x=s*.86
        beam((x,y,0),(x,y,1.74),.067,wood)
        for z in (.22,1.03,1.57):
            ring((x,y,z),.073,.018,cut)
    beam((s*.86,-.4,1.56),(s*.86,.4,1.56),.05,oak)
    beam((s*.86,-.39,.17),(-s*.86,-.39,1.01),.044,bark)
    beam((s*.86,.39,.17),(-s*.86,.39,1.01),.044,bark)
    beam((-.88,s*.39,1.58),(.88,s*.39,1.58),.045,wood)
for j in range(5):
    plank((0,(j-2)*.206,1.12),(2.03,.197,.082),[oak,wood,oak,red,oak][j])
for x in (-.23,.23):
    beam((x,-.93,.01),(x,-.5,1.21),.037,bark)
for j in range(5):
    beam((-.26,-.88+j*.08,.16+j*.22),(.26,-.88+j*.08,.16+j*.22),.035,oak)
save('Scaffold')

# Village objective with a hammered iron lip, handles, feet and bubbling broth.
for i in range(3):
    a=tau*i/3
    beam((.57*cos(a),.57*sin(a),.01),(.38*cos(a),.38*sin(a),.33),.105,iron)
lathe((0,0,0),[(.12,.33),(.21,.56),(.52,.72),(.78,.68),(.9,.56),(.99,.6)],iron,20)
for z,r,t,c in ((.25,.586,.037,brass),(.73,.692,.037,brass),(.95,.60,.065,steel)):
    ring((0,0,z),r,t,c,n=20)
for i in range(16):
    a=tau*i/16
    gem((.712*cos(a),.712*sin(a),.68),(.035,)*3,gold,n=6)
for s in (-1,1):
    ring((s*.72,0,.7),.176,.038,brass,(pi/2,0,0))
gem((0,0,.994),(.55,.55,.064),leaf,n=20)
for i in range(18):
    a=tau*i/18
    r=rng.uniform(.09,.403)
    gem((r*cos(a),r*sin(a),1.032),(.078,)*3,lime if i%3 else moss)
beam((.23,0,1.01),(.59,.1,1.54),.048,wood)
ring((.59,.1,1.54),.059,.017,brass,(pi/2,0,0))
save('Cauldron')

# Mushroom workshop with a patched roof, warm windows, chimney and hammer sign.
lathe((0,0,0),[(0,1.1),(.2,1.16),(.39,1),(1.6,1.06)],cut,16)
for i in range(16):
    a=tau*i/16
    x,y=cos(a),sin(a)
    plank((x*1.04,y*1.04,.18),(.29,.434,.36),[rock,slate,light][i%3],(0,0,a))
    beam((x*.97,y*.97,.31),(x*1.07,y*1.07,1.65),.069,bark)
for z in (.39,1.47):
    ring((0,0,z),1.03,.095,wood)
for s in (-1,1):
    gem((s*1.03,0,.94),(.083,.322,.322),gold)
    ring((s*1.092,0,.94),.326,.054,wood,(0,pi/2,0))
    for a in (0,pi/2):
        plank((s*1.13,0,.94),(.044,.62,.045),bark,(a,0,0))
for i in range(-2,3):
    plank((i*.16,-1.14,.6),(.154,.102,1.13-i*i*.032),wood if i%2 else oak)
for s in (-1,1):
    plank((s*.451,-1.13,.599),(.145,.21,1.21),bark)
    plank((0,-1.204,.55+s*.31),(.78,.05,.077),iron)
    gem((s*.28,-1.23,.86),(.033,)*3,brass)
gem((.25,-1.25,.56),(.066,)*3,gold)
plank((0,-1.15,.058),(1.2,.53,.116),light)
lathe((0,0,0),[(1.48,.96),(1.58,1.53),(1.72,1.61),(2.14,1.31),(2.53,.81),(2.69,.41),(2.71,.12)],red,24,wobble=.07)
ring((0,0,1.64),1.55,.064,wine,n=24)
for i in range(12):
    a=tau*i/12
    r,z,tilt=(1.376,2.02,.91) if i%2 else (.925,2.417,.633)
    gem((r*cos(a),r*sin(a),z),(.238,.177,.075),ivory,(0,tilt,a))
for j in range(4):
    plank((.59,.28,2.52+j*.164),(.4,.364,.173),[slate,rock,slate,iron][j],(0,0,j*.06))
plank((.59,.28,3.126),(.27,.23,.012),bark)
plank((0,-1.33,1.366),(1.04,.14,.409),wine,(0,-.061,0))
beam((-.15,-1.42,1.202),(.108,-1.42,1.459),.044,gold)
plank((.092,-1.42,1.446),(.291,.072,.126),ivory,(0,.73,0))
save('Workshop')

# Ballista socket descends into the pilot roof. Pivot at roof apex.
lathe((0,0,0),[(-.35,.27),(-.12,.42),(.06,.43),(.12,.31),(.38,.245)],bark,14)
for z,r in ((-.105,.415),(.04,.44),(.33,.25)):
    ring((0,0,z),r,.044,brass)
plank((0,0,.46),(.32,1.56,.225),wood)
for s in (-1,1):
    plank((s*.139,0,.538),(.055,1.56,.12),oak)
    beam((0,-.53,.5),(s*.69,-.39,.51),.112,iron)
    beam((s*.66,-.4,.51),(s*1.21,.012,.51),.081,steel)
    beam((s*1.21,.012,.51),(0,.64,.59),.014,ivory)
    gem((s*1.21,.012,.51),(.091,)*3,brass)
    plank((s*.061,.464,.665),(.08,.27,.112),red,(0,0,-s*.2))
beam((0,.63,.637),(0,-1.05,.637),.052,cut)
lathe((0,-.91,.637),[(0,.161),(.37,.008)],steel,4,(pi/2,0,0))
save('Ballista')

lathe((0,0,0),[(0,.4),(.36,.237),(1.68,.169),(2.32,.08)],bark,9,wobble=.12)
for i in range(7):
    a=i*2.4
    x,y=cos(a),sin(a)
    beam((0,0,.34),(.622*x,.622*y,.062),.102,wood)
    beam((0,0,.83+.14*i),(.639*x,.639*y,1.68+.12*i),.093,wood)
    for k in range(2):
        gem((.63*x,.63*y,1.68+.12*i+k*.29),(.698,.635,.55),[pine,moss,leaf][k+i%2],(.14,.26,a))
gem((0,0,2.86),(.89,.834,.737),moss)
gem((-.12,0,3.19),(.667,.629,.495),leaf)
save('Tree')

for i,(x,y,r,h) in enumerate(((0,0,.72,.92),(.49,-.19,.47,.54),(-.41,-.35,.32,.383))):
    lathe((x,y,0),[(.03,r*.83),(h*.39,r),(h*.84,r*.771),(h,r*.469)],(rock,slate,light)[i],8,wobble=.17)
    gem((x,y,h),(.461*r,.404*r,.078),moss)
for i in range(6):
    gem((.22+i*.056,-.59,.122),(.072,.075,.19),leaf,(0,(i-3)*.267,0))
save('Boulder')

# Two different silhouettes for the shared goblin skeleton.
# Guard wears a riveted cap and a plume. Climber has goggles and a grapnel pack.
lathe((0,0,0),[(.119,.229),(.163,.237),(.284,.184),(.338,.081)],iron,14)
ring((0,0,.148),.232,.026,brass)
for i in range(10):
    a=tau*i/10
    gem((.24*cos(a),.24*sin(a),.17),(.017,)*3,gold,n=6)
for i in range(6):
    gem((.11-i*.051,0,.326-i*.011),(.059,.047,.106),red if i%2 else clay,(0,-.46,0))
save('GuardCap')
for s in (-1,1):
    gem((.186,s*.078,.095),(.056,.072,.071),blue)
    ring((.22,s*.078,.095),.072,.014,brass,(0,pi/2,0))
    gem((.237,s*.078,.12),(.01,.024,.016),ivory)
beam((.218,-.03,.098),(.218,.03,.098),.014,iron)
save('Goggles')
plank((-.216,0,0),(.173,.38,.35),bark)
for i in range(4):
    ring((-.301-i*.023,0,.05),.145,.019,cut,(0,pi/2,0))
beam((-.22,-.13,-.11),(-.27,.235,.354),.022,steel)
for s in (-1,1):
    beam((-.27,.235,.354),(-.27,.235+s*.112,.289),.029,iron)
    beam((-.27,.235+s*.112,.289),(-.27,.18+s*.119,.214),.022,steel)
save('Pack')


# Display plinth only. No additional game prop.
lathe((0,0,0),[(-.75,4.16),(-.49,4.5),(-.12,4.53)],slate,36)
lathe((0,0,0),[(-.24,4.47),(-.11,4.61),(0,4.5)],'677548',36)
ring((0,0,-.45),4.51,.037,brass,n=36)
for i in range(72):
    a=tau*i/72
    x,y=cos(a),sin(a)
    if i%4==0:
        gem((4.31*x,4.31*y,.02),(.139,.099,.075),rock)
    elif i%3==0:
        for j in range(3):
            gem((4.29*x+.045*j,4.29*y,.06),(.04,.04,.12),leaf,(0,(j-1)*.52,a),6)
save('Plinth')
