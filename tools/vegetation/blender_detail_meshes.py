"""Export small plants from a Poly Haven .blend as single meshes for Unity terrain details.

Run by tools/vegetation/build_details.py, not by hand:
  blender -b <plant>.blend --python blender_detail_meshes.py -- <job.json>

Each job entry names a source object (one of Poly Haven's lighter LODs) and an output
name. The mesh is moved to the origin, its UV attribute becomes a UV map, and its normals
point mostly up and a little away from the middle, so a clump lights like the ground it
grows from rather than blade by blade. All faces move to the first material, since Unity
terrain details draw one material per mesh. Each is written as <name>.fbx without texture
links.
"""
import json
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from blender_tree_lods import copy_at_origin, export_fbx, foliage_normals, triangles  # noqa: E402


def main():
    job = json.loads(open(sys.argv[sys.argv.index("--") + 1], encoding="utf-8").read())
    built = []
    for item in job["meshes"]:
        ob = copy_at_origin(bpy.data.objects[item["source"]], item["name"])
        foliage_normals(ob, up=item["up"], kind=None)
        # Terrain details draw one material per mesh; the plants' parts share one texture.
        for poly in ob.data.polygons:
            poly.material_index = 0
        while len(ob.data.materials) > 1:
            ob.data.materials.pop()
        built.append(ob)

    for mat in bpy.data.materials:
        mat.use_nodes = False
    report = {}
    for ob in built:
        export_fbx([ob], f"{job['out_dir']}/{ob.name}.fbx")
        report[ob.name] = {"triangles": triangles(ob), "size": [round(d, 3) for d in ob.dimensions],
                           "materials": [m.name for m in ob.data.materials]}
        print("DETAIL", ob.name, report[ob.name])
    with open(f"{job['out_dir']}/report.json", "w", encoding="utf-8", newline="\n") as f:
        json.dump(report, f, indent=2)


main()
