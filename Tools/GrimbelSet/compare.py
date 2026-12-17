"""Blender reimport of the village layout. Arguments: Unity Assets directory and JPEG destination."""
import bpy
import sys
import math
from mathutils import Vector, Matrix
from pathlib import Path

assets=Path(sys.argv[-2]).resolve()
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
unit=2/2.4
paint=bpy.data.materials.new('Paint')
paint.use_nodes=True
nodes=paint.node_tree.nodes
colors=nodes.new('ShaderNodeVertexColor')
paint.node_tree.links.new(colors.outputs[0],nodes.get('Principled BSDF').inputs['Base Color'])


def model(name,x,y,yaw=0,z=0):
    pilot=name in ('Watchtower','Wall','Worker')
    folder='Resources/Pilot' if pilot else 'Kit/Models'
    bpy.ops.import_scene.fbx(filepath=str(assets/folder/(name+'.fbx')),use_image_search=False,anim_offset=0)
    objects=list(bpy.context.selected_objects)
    mesh=next(o for o in objects if o.type=='MESH')
    mesh.data.materials.clear()
    if pilot:
        mat=bpy.data.materials.new(name)
        mat.use_nodes=True
        tree=mat.node_tree
        shader=tree.nodes.get('Principled BSDF')
        for role in ['Color','NormalGL','ORM']:
            tex=tree.nodes.new('ShaderNodeTexImage')
            tex.image=bpy.data.images.load(str(next((assets/folder).glob(name+role+'.???'))))
            assert tuple(tex.image.size)==(2048,2048)
            if role=='Color':
                tree.links.new(tex.outputs[0],shader.inputs['Base Color'])
            else:
                tex.image.colorspace_settings.name='Non-Color'
                if role=='NormalGL':
                    normal=tree.nodes.new('ShaderNodeNormalMap')
                    tree.links.new(tex.outputs[0],normal.inputs['Color'])
                    tree.links.new(normal.outputs[0],shader.inputs['Normal'])
                else:
                    sep=tree.nodes.new('ShaderNodeSeparateColor')
                    tree.links.new(tex.outputs[0],sep.inputs[0])
                    tree.links.new(sep.outputs[1],shader.inputs['Roughness'])
                    tree.links.new(sep.outputs[2],shader.inputs['Metallic'])
        mesh.data.materials.append(mat)
    else:
        assert mesh.data.color_attributes
        mesh.data.materials.append(paint)
    bpy.ops.object.empty_add(location=(-x,-y,z),rotation=(0,0,-math.radians(yaw)))
    root=bpy.context.object
    if name!='Plinth':
        root.scale=(unit,)*3
    for obj in objects:
        if not obj.parent:
            obj.parent=root
    return root


model('Plinth',0,0)
model('Watchtower',-2.34,1.58,162)
model('Ballista',-2.34,1.58,162,4*unit)
model('Workshop',2.16,1.64,194)
model('Tree',.03,3.01)
model('Wall',-.13,1.27)
model('Boulder',3.41,-.27,23)
model('Scaffold',-3.14,-.57,165)
model('Logs',-2.18,-1.62,27)
model('Barrow',2.61,-1.66,-38)
model('Stake',-1.56,-2.61,180)
model('Cauldron',.08,-.07)
for x,y,a in ((-1.19,-1.1,-109),(1.33,-1.1,-66),(0,-2.63,-58)):
    root=model('Worker',x,y,a)
    bones=root.children[0].pose.bones
    def attach(name,bone,offset=0):
        obj=model(name,0,0)
        obj.parent=root
        socket=bones['mixamorig:'+bone]
        mat=socket.matrix@socket.bone.matrix_local.inverted()@Matrix.Translation(socket.bone.head_local)
        if name=='GuardCap':
            mat=mat@Matrix.Translation((0,0,.053))
        if name=='Goggles':
            mat=mat@Matrix.Translation((0,0,.018))
        if bone=='RightHand':
            mat=mat@Matrix.Rotation(math.pi,4,'Y')@Matrix.Translation((0,0,offset))
        obj.matrix_basis=mat

    scene.frame_set(10)
    if x!=0:
        root.children[0].animation_data_clear()
    if x<0:
        attach('GuardCap','Head')
    elif x>0:
        attach('Goggles','Head')
        attach('Pack','Spine2')
    else:
        arm=root.children[0]
        bpy.ops.import_scene.fbx(filepath=str(assets/'Kit/Models/Motion.fbx'),anim_offset=0)
        src=bpy.context.selected_objects[0]
        arm.animation_data_clear()
        scene.frame_set(68)
        bpy.context.view_layer.update()
        # The motion-only take has no skin bind matrices. Copy the absolute
        # joint frames onto the original, skinned FBX skeleton.
        for bone in arm.pose.bones:
            bone.matrix=src.pose.bones[bone.name].matrix.copy()
            bpy.context.view_layer.update()
        for bone in arm.pose.bones:
            assert (bone.head-src.pose.bones[bone.name].head).length<.0001
        attach('Hammer','RightHand')
scene.render.engine='CYCLES'
scene.cycles.samples=6
scene.cycles.use_denoising=True
scene.render.resolution_x=1440
scene.render.resolution_y=900
scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new("Sky")
scene.world.color=(.67,.76,.92)
scene.view_settings.view_transform="AgX"
scene.view_settings.look="AgX - Medium High Contrast"
bpy.ops.object.light_add(type='SUN',rotation=(-.7,.45,.2))
bpy.context.object.data.energy=3
bpy.context.object.data.angle=.13
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.8))
mat=bpy.data.materials.new('Backdrop')
mat.diffuse_color=(.025,.06,.067,1)
bpy.context.object.data.materials.append(mat)
bpy.ops.object.camera_add()
cam=scene.camera=bpy.context.object
cam.data.type='ORTHO'
cam.data.ortho_scale=11.94
cam.rotation_euler=(math.radians(63),0,math.pi)
cam.location=Vector((0,0,1.09))+cam.rotation_euler.to_matrix()@Vector((0,0,24))
scene.render.image_settings.file_format='JPEG'
scene.render.image_settings.quality=91
scene.render.filepath=str(Path(sys.argv[-1]).resolve())
bpy.ops.render.render(write_still=True)
