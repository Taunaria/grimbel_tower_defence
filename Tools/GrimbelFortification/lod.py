"""Create lower-detail FBX copies of the B3 preview meshes in Blender."""
import sys
from pathlib import Path
import bpy

root = Path(__file__).resolve().parents[2]
output = Path(sys.argv[-1]).resolve()
output.mkdir(parents=True, exist_ok=True)
folder = root / 'Unity/Assets/Kit/Fortification'
sources = {
    'B3Straight': (folder / 'B3Straight.fbx', 275, 85),
    'B3Post': (folder / 'B3Post.fbx', 140, 60),
    'B3GateFrame': (folder / 'B3GateFrame.fbx', 180, 90),
    'B3GateLeft': (folder / 'B3GateLeft.fbx', 380, 180),
    'B3GateRight': (folder / 'B3GateRight.fbx', 380, 180),
    'B3Tower': (root / 'Unity/Assets/Resources/Pilot/Watchtower.fbx', 3200, 1100),
}
for name, (source, medium, distant) in sources.items():
    for level, target in ((1, medium), (2, distant)):
        if name == 'B3Tower' and level == 2:
            continue  # handcrafted, connected distant silhouette in models.py
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(source), use_image_search=False)
        meshes = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
        if len(meshes) != 1:
            raise RuntimeError(f'{name} expected exactly one mesh')
        obj = meshes[0]
        bpy.context.view_layer.objects.active = obj
        for other in bpy.context.selected_objects:
            other.select_set(False)
        obj.select_set(True)
        bpy.ops.object.modifier_add(type='TRIANGULATE')
        bpy.ops.object.modifier_apply(modifier=obj.modifiers[-1].name)
        count = len(obj.data.polygons)
        mod = obj.modifiers.new('B3 detail reduction', 'DECIMATE')
        mod.ratio = min(1.0, target / count)
        bpy.ops.object.modifier_apply(modifier=mod.name)
        if len(obj.data.polygons) > target:
            raise RuntimeError(f'{name} LOD{level} exceeds {target} triangles')
        name_out = f'{name}LOD{level}'
        obj.name = name_out
        path = output / (name_out + '.fbx')
        bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, bake_anim=False, colors_type='SRGB')
        print('B3_LOD', name_out, len(obj.data.polygons), tuple(round(d, 4) for d in obj.dimensions))
