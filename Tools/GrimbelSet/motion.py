"""Bake in-place actions against the approved skeleton without changing its mesh."""
from pathlib import Path
import sys
import bpy
from math import sin, cos, pi, tau
from mathutils import Quaternion, Vector, Matrix

out = Path(sys.argv[-1]).resolve()
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(Path('Unity/Assets/Resources/Pilot/Worker.fbx').resolve()),
                         use_image_search=False, use_anim=False)
scene = bpy.context.scene
arm = next(o for o in scene.objects if o.type=='ARMATURE')
skin = next(o for o in scene.objects if o.type=='MESH')
for b in arm.pose.bones:
    b.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
assert abs(skin.dimensions.z-1)<.01 and len(skin.data.polygons)==5646
assert all(sum(g.weight for g in v.groups)>.98 for v in skin.data.vertices)
assert len(skin.data.uv_layers)>0 and all(f.area>0 for f in skin.data.polygons)
bones = {b.name.split(':')[-1]:b for b in arm.pose.bones}
rest = {k:(arm.matrix_world@b.bone.matrix_local) for k,b in bones.items()}
scene.render.fps=30
scene.frame_start=1
X,Y,Z=(1,0,0),(0,1,0),(0,0,1)
actions=['Idle','Run','Hammer','Dig','Hurt','Fall','Climb']


def rotate(bone,axis,angle):
    ref=rest[bone].to_quaternion()
    q=ref.inverted()@Quaternion(axis,angle)@ref
    b=bones[bone]
    b.rotation_mode='QUATERNION'
    q.make_compatible(b.rotation_quaternion)
    b.rotation_quaternion=q
    b.keyframe_insert(data_path='rotation_quaternion', frame=frame)


def pose(name,f):
    t=f*tau
    # Short downswing, longer recovery. Always return to the same loop pose.
    strike=(.5-.5*cos(t))**.61
    lift=sin(t)
    recoil=sin(pi*f)**2
    drop=(1-cos(pi*f))*.5
    bend=.028+.021*sin(t)
    nod=-.018
    crouch=.003*(1-cos(t))
    shift=0
    tip=0
    if name=='Hammer':
        bend=.06+.46*strike
        crouch=.068*strike
        nod=-.21*strike
    if name=='Dig':
        crouch=.075*strike
        bend=.19+.55*strike
        nod=-.42*strike
        shift=.055*lift
    if name=='Run':
        bend=.24
        nod=-.16
        crouch=.014+.032*cos(2*t)
    if name=='Hurt':
        bend=-.52*recoil
        nod=.28*recoil
        shift=-.089*recoil
        crouch=.053*recoil
    if name=='Fall':
        bend=.1*drop
        nod=.15*drop
        tip=-1.57*drop
        shift=-.34*drop
        crouch=.19*drop
    if name=='Climb':
        bend=.23
        nod=-.46
        crouch=.041*cos(2*t)
    hip=bones['Hips']
    hip.location=rest['Hips'].to_3x3().inverted()@Vector((shift,.014*sin(t),-crouch))
    hip.keyframe_insert(data_path='location',frame=frame)
    rotate('Hips',Y,tip)
    rotate('Spine',Y,bend)
    rotate('Head',Y,nod)
    rotate('Spine2',Z,(.14 if name=='Run' else .034)*sin(t))
    for sign,side in ((1,'Left'),(-1,'Right')):
        s=sign*sin(t)
        knee=crouch*8
        thigh=-.49*knee
        shoulder=.075*s
        elbow=-.14
        wrist=0
        if name=='Run':
            knee=.67+.58*max(0,-sign*cos(t))
            thigh=-.77*s-.31
            shoulder=.83*s+.29
            elbow=-.92
        elif name=='Climb':
            thigh=-.68+.69*s
            knee=.76-.58*s
            shoulder=-2.31-.53*s
            elbow=-.56+.36*s
        elif name=='Hammer' and sign<0:
            shoulder=-1.67+1.31*strike
            elbow=-.87+.44*strike
            wrist=1.26+.73*strike-bend-shoulder-elbow-pi
        elif name=='Dig' and sign<0:
            shoulder=-.97+.39*strike+.26*lift
            elbow=-.54+.35*strike
            wrist=2.09+.95*strike+.28*lift-bend-shoulder-elbow-pi
        elif name in ('Hammer','Dig'):
            shoulder=.17*strike
            elbow=-.53
        elif name=='Hurt':
            shoulder=-.72*recoil
        elif name=='Fall':
            shoulder=-.89*sin(f*pi)
        rotate(side+'Arm',Y,shoulder)
        rotate(side+'ForeArm',Y,elbow)
        rotate(side+'Hand',Y,wrist)
        rotate(side+'UpLeg',Y,thigh)
        rotate(side+'Leg',Y,knee)
        rotate(side+'Foot',Y,-thigh-knee)


# Separate takes share a timeline. Unity clips are split at 31-frame intervals.
reference={}
for i,name in enumerate(actions):
    for j in range(31):
        frame=1+31*i+j
        pose(name,j/30)
        scene.frame_set(frame)
        # Keep the soles on the ground through the work cycle. Measure the
        # deformed sole, including the boot geometry beyond the ankle joint.
        if name in ("Hammer","Dig","Hurt","Idle"):
            evaluated=skin.evaluated_get(bpy.context.evaluated_depsgraph_get())
            floor=min((evaluated.matrix_world@v.co).z for v in evaluated.data.vertices)
            hip=bones['Hips']
            hip.location-=rest['Hips'].to_3x3().inverted()@Vector((0,0,floor))
            hip.keyframe_insert(data_path='location',frame=frame)
            scene.frame_set(frame)
        if j in (0,7,15,23,30):
            if name in ("Hammer","Dig"):
                hand=bones["RightHand"]
                end=arm.matrix_world@hand.matrix@rest["RightHand"].inverted()@(rest["RightHand"].translation+Vector((0,0,-(.36 if name=="Hammer" else .41))))
                print(name,j,tuple(round(x,3) for x in end))
            reference[frame]=[arm.matrix_world@bones[k].head for k in ('RightHand','Head','LeftFoot')]
scene.frame_end=frame
dst=str(out/'Motion.fbx')
bpy.ops.export_scene.fbx(filepath=dst,object_types={'ARMATURE'},add_leaf_bones=False,
                         bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,
                         bake_anim_simplify_factor=0)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=dst,anim_offset=0,use_image_search=False)
arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
bones={b.name.split(':')[-1]:b for b in arm.pose.bones}
err=0
for frame,points in reference.items():
    bpy.context.scene.frame_set(frame)
    for k,p in zip(('RightHand','Head','LeftFoot'),points):
        err=max(err,(arm.matrix_world@bones[k].head-p).length)
print('REIMPORT',len(reference),'poses',err,'G',list(arm.animation_data.action.frame_range))
assert err<.0001
