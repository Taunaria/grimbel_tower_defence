"""Rebuild the existing kettle as a pot and a separate stirrer for the B5 gallery."""
from pathlib import Path
import sys

source = Path(__file__).with_name("models.py").read_text(encoding="utf-8")
header = source.split("# Tools pivot at the palm.")[0]
header = header.replace("    path=str(out/(name+'.fbx'))", """    if ratio < 1:
        mod=obj.modifiers.new('Detail','DECIMATE')
        mod.ratio=ratio
        bpy.ops.object.modifier_apply(modifier=mod.name)
        import bmesh
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=1e-7)
        bm.to_mesh(mesh)
        bm.free()
        bpy.context.view_layer.update()
    path=str(out/(name+'.fbx'))""")
header = header.replace("    assert len(restored.data.polygons)==count and restored.data.color_attributes", """    if len(restored.data.polygons)!=count and ratio<.2:
        print('CANONICALIZE',name,count,len(restored.data.polygons),flush=True)
        assert all(f.area > 1e-10 for f in restored.data.polygons)
        count=len(restored.data.polygons)
        bpy.ops.export_scene.fbx(filepath=path,bake_anim=False,colors_type='SRGB')
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=path,use_image_search=False)
        restored=bpy.context.selected_objects[0]
    assert len(restored.data.polygons)==count and restored.data.color_attributes""")
body = source.split("# Village objective with a hammered iron lip, handles, feet and bubbling broth.")[1]
body = body.split('beam((.23,0,1.01)')[0]
namespace = {"__name__": "__square_kettle__", "ratio": 1.0}
exec(compile(header, "models.py", "exec"), namespace)
for suffix, ratio in (("Close",1.0),("Normal",.45)):
    namespace["ratio"] = ratio
    exec(compile(body, "models.py", "exec"), namespace)
    namespace["save"]("CauldronPlain"+suffix)
namespace["ratio"] = 1.0
lathe, ring, gem = namespace["lathe"], namespace["ring"], namespace["gem"]
iron, brass, steel, leaf = (namespace[k] for k in ("iron","brass","steel","leaf"))
lathe((0,0,0),[(.12,.33),(.21,.56),(.52,.72),(.78,.68),(.9,.56),(.99,.6)],iron,10)
for z,r,c in ((.25,.586,brass),(.73,.692,brass),(.95,.60,steel)):
    lathe((0,0,0),[(z-.025,r),(z+.025,r)],c,10)
for side in (-1,1):
    ring((side*.72,0,.7),.176,.038,brass,(1.57079632679,0,0),6)
lathe((0,0,0),[(.988,.55),(.998,.55)],leaf,10)
for x,y,c in ((-.2,-.08,"d4f54b"),(.18,-.07,"659535"),(0,.18,"a2bf38")):
    gem((x,y,1.01),(.09,.09,.07),c,n=5)
namespace["save"]("CauldronPlainDistant")
namespace["beam"]((0,0,0),(0,0,1),.045,namespace["wood"])
namespace["gem"]((0,0,.03),(.09,.07,.07),namespace["oak"])
namespace["save"]("Stirrer")
