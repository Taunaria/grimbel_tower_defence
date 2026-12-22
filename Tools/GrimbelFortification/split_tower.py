"""Split visual roof from each existing tower detail mesh in Blender."""
import sys
from pathlib import Path
import bmesh
import bpy

root = Path(__file__).resolve().parents[2]
folder = root / 'Unity/Assets/Kit/Fortification'
sources = [root / 'Unity/Assets/Resources/Pilot/Watchtower.fbx',
           folder / 'B3TowerLOD1.fbx', folder / 'B3TowerLOD2.fbx']
output = Path(sys.argv[-1]).resolve()
output.mkdir(parents=True, exist_ok=True)
for level, source in enumerate(sources):
    for roof in (False, True):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(source), use_image_search=False)
        meshes = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
        if len(meshes) != 1:
            raise RuntimeError(f'{source} does not contain one mesh')
        obj = meshes[0]
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        # Preserve UVs and vertex colors. The threshold is in imported world
        # coordinates, measured in the existing pilot's Blender units.
        selected = [f for f in bm.faces if ((obj.matrix_world @ f.calc_center_median()).z >= 3.05) != roof]
        bmesh.ops.delete(bm, geom=selected, context='FACES')
        loose = [v for v in bm.verts if not v.link_faces]
        bmesh.ops.delete(bm, geom=loose, context='VERTS')
        bm.to_mesh(obj.data)
        bm.free()
        if not obj.data.polygons:
            raise RuntimeError(f'empty tower part {level} {roof}')
        obj.name = f'B3Tower{"Roof" if roof else "Body"}{level}'
        bpy.context.view_layer.objects.active = obj
        for selected_obj in bpy.context.selected_objects:
            selected_obj.select_set(False)
        obj.select_set(True)
        path = output / (obj.name + '.fbx')
        bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, bake_anim=False, colors_type='SRGB')
        print('B3_SPLIT', obj.name, len(obj.data.polygons))
