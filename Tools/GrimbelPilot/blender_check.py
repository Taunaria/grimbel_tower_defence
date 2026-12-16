"""Static pre-rig QA. Run in a disposable background Blender process."""
import argparse
import json
import math
from pathlib import Path
import sys
import tempfile

import bmesh
import bpy
from mathutils import Vector

HEIGHT = {"Worker": 1.0, "Watchtower": 4.0, "Wall": 1.2}
EPS = 0.001  # in G


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if path.suffix.lower() == ".fbx":
        result = bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False)
    elif path.suffix.lower() == ".glb":
        result = bpy.ops.import_scene.gltf(filepath=str(path))
    else:
        raise ValueError("Expected FBX or GLB")
    if "FINISHED" not in result:
        raise ValueError(f"Import failed: {path}")


def inspect_mesh(obj, errors):
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv = mesh.uv_layers.active
    if not mesh.loop_triangles:
        errors.append(f"{obj.name}: empty")
    if not uv or any(not all(map(math.isfinite, v.uv)) for v in uv.data):
        errors.append(f"{obj.name}: missing/invalid UV")
    else:
        for tri in mesh.loop_triangles:
            a, b, c = (uv.data[i].uv for i in tri.loops)
            if abs((b - a).cross(c - a)) < 1e-12:
                errors.append(f"{obj.name}: collapsed UV")
                break

    bm = bmesh.new()
    bm.from_mesh(mesh)
    # GLB splits vertices at UV/normal seams. Weld only the inspection copy.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-7)
    bm.normal_update()
    if (any(f.normal.length < 0.99 for f in bm.faces)
            or any(e.is_manifold and not e.is_contiguous for e in bm.edges)
            or (bm.edges and all(e.is_manifold for e in bm.edges)
                and bm.calc_volume(signed=True) <= 0)):
        errors.append(f"{obj.name}: check normals/winding")
    bm.free()

    materials = {}
    for slot in {face.material_index for face in mesh.polygons}:
        mat = mesh.materials[slot] if slot < len(mesh.materials) else None
        if not mat or not mat.node_tree:
            errors.append(f"{obj.name}: missing material {slot}")
            continue
        images = [n.image for n in mat.node_tree.nodes
                  if n.type == "TEX_IMAGE" and any(out.is_linked for out in n.outputs)]
        if not images or any(not img or min(img.size) == 0 for img in images):
            errors.append(f"{obj.name}: missing texture on {mat.name}")
        materials[mat.name] = sorted((img.name, list(img.size)) for img in images if img)
    return {"triangles": len(mesh.loop_triangles), "materials": materials,
            "uv_layers": len(mesh.uv_layers)}


def inventory(kind, unit, required):
    bpy.context.view_layer.update()
    errors = []
    objects = sorted(bpy.context.scene.objects, key=lambda o: o.name)
    meshes = [o for o in objects if o.type == "MESH"]
    if not meshes or any(o.type == "ARMATURE" for o in objects):
        raise ValueError("Expected static mesh before rigging")
    facts = {o.name: inspect_mesh(o, errors) for o in meshes}
    for name in sorted(set(required) - facts.keys()):
        errors.append(f"missing mesh: {name}")

    points = [o.matrix_world @ v.co / unit for o in meshes for v in o.data.vertices]
    low = Vector(map(min, zip(*points)))
    high = Vector(map(max, zip(*points)))
    size = high - low
    if abs(size.z - HEIGHT[kind]) > 0.02 * HEIGHT[kind]:
        errors.append("height")
    if kind == "Wall" and abs(size.x - 2.4) > EPS:
        errors.append("wall length")
    roots = [o for o in objects if o.parent is None]
    pivots = {o.name: list(o.matrix_world.translation / unit) for o in roots}
    if len(roots) != 1 or any(Vector(p).length > EPS for p in pivots.values()):
        errors.append("expected one root at origin")
    if abs(low.z) > EPS or (kind == "Wall" and abs(low.x + 1.2) > EPS):
        errors.append("ground or joint offset")
    return {"objects": {o.name: [o.type, o.parent.name if o.parent else None] for o in objects},
            "meshes": facts, "pivots_G": pivots, "min_G": list(low), "size_G": list(size),
            "errors": errors}


def compare(before, after):
    diff = []
    for key in ("objects", "meshes"):
        for name in sorted(before[key].keys() | after[key].keys()):
            if before[key].get(name) != after[key].get(name):
                diff.append(f"{key}: {name}")
    for key in ("min_G", "size_G"):
        if (Vector(before[key]) - Vector(after[key])).length > EPS:
            diff.append(key)
    return diff


def export_glb(path):
    result = bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB",
                                       export_animations=False)
    if "FINISHED" not in result:
        raise ValueError("GLB export failed")


def fixture(directory):
    # Synthetic test data only. Two distinct mesh names and one embedded map.
    bpy.ops.wm.read_factory_settings(use_empty=True)
    image = bpy.data.images.new("Swatch", width=4, height=4)
    image.filepath_raw = str(directory / "Swatch.png")
    image.file_format = "PNG"
    image.save()
    mat = bpy.data.materials.new("Sample")
    if not mat.node_tree:
        mat.use_nodes = True
    tree = mat.node_tree
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tree.links.new(tex.outputs["Color"], tree.nodes.get("Principled BSDF").inputs["Base Color"])
    root = bpy.data.objects.new("Root", None)
    bpy.context.scene.collection.objects.link(root)
    for n, z in enumerate((0.25, 0.75)):
        bpy.ops.mesh.primitive_cube_add(size=0.5, location=(0, 0, z))
        obj = bpy.context.object
        obj.name = f"Sample{n}"
        obj.parent = root
        obj.data.materials.append(mat)
    path = directory / "fixture.glb"
    export_glb(path)
    return path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--source", type=Path)
    parser.add_argument("--reimport", type=Path)
    parser.add_argument("--kind", choices=HEIGHT, default="Worker")
    parser.add_argument("--unit", type=float, default=1.0)
    parser.add_argument("--require", action="append", default=[])
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    if not bpy.app.background or not math.isfinite(args.unit) or args.unit <= 0:
        parser.error("Use background mode and a positive G")
    if args.self_test and (args.source or args.reimport or args.require):
        parser.error("Self-test takes no assets")
    if not args.self_test and not args.source:
        parser.error("Provide --source or --self-test")
    with tempfile.TemporaryDirectory() as tmp:
        directory = Path(tmp)
        load(fixture(directory) if args.self_test else args.source.resolve())
        required = ["Sample0", "Sample1"] if args.self_test else args.require
        before = inventory(args.kind, args.unit, required)
        target = directory / "roundtrip.glb"
        if args.reimport:
            target = args.reimport.resolve()
        else:
            export_glb(target)
        load(target)
        after = inventory(args.kind, args.unit, required)
        diff = compare(before, after)
        print("GTD_QA=" + json.dumps({"before": before, "after": after, "diff": diff}))
        if before["errors"] or after["errors"] or diff:
            raise ValueError("Review GTD_QA")
        if args.self_test:
            bpy.data.objects.remove(bpy.data.objects["Sample1"], do_unlink=True)
            obj = bpy.data.objects["Sample0"]
            tree = obj.data.materials[0].node_tree
            next(n for n in tree.nodes if n.type == "TEX_IMAGE").image = None
            if "Sample0: missing texture on Sample" not in inventory("Worker", 1, required)["errors"]:
                raise ValueError("Missing texture was not detected")
            obj.data.uv_layers.remove(obj.data.uv_layers.active)
            obj.data.materials.clear()
            obj.data.flip_normals()
            obj.parent.location.x = 1
            broken = inventory("Worker", 1, required)
            expected = {"missing mesh: Sample1", "height", "expected one root at origin",
                        "Sample0: missing/invalid UV", "Sample0: missing material 0",
                        "Sample0: check normals/winding"}
            if not expected.issubset(broken["errors"]) or "meshes: Sample1" not in compare(before, broken):
                raise ValueError(broken)
            print("GTD_NEGATIVE_OK", broken["errors"])


if __name__ == "__main__":
    main()
