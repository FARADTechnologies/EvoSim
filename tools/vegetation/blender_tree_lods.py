"""Build game-ready LODs of a Poly Haven tree inside Blender.

Run by tools/vegetation/build_trees.py, not by hand:
  blender -b <tree>.blend --python blender_tree_lods.py -- <job.json>

For every variant listed in the job this
  * takes the lightest Poly Haven LOD as the starting mesh and turns its UV attribute
    into a real UV map, so it survives FBX export,
  * builds LOD0 and LOD1 by thinning the needle cards (scaling the kept ones up so the
    crown stays about as dense) and decimating trunk and branches,
  * renders orthographic albedo and occlusion passes from the front and the side
    for a crossed-quad billboard, which becomes LOD2,
  * exports <prefix>_<variant>.fbx with children named _LOD0, _LOD1 and _LOD2, from which
    Unity builds the LOD group.
The job file lists paths and reduction settings; the result is written next to the FBX
as <prefix>_<variant>.json for the texture step that follows.
"""
import json
import math
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

JOB = None  # set by main(); the helpers below are also imported by blender_detail_meshes.py


def material_kind(name):
    if name.endswith("twig"):
        return "twig"
    if "dead" in name:
        return "dead"
    if "_trunk_" in name:
        return "trunk"
    return "bark"


def uv_from_attribute(me):
    """Poly Haven stores UVs as a 3D face-corner attribute; FBX only exports UV maps."""
    attr = me.attributes.get("UVMap")
    if me.uv_layers or attr is None:
        return
    buf = np.empty(len(me.loops) * 3, np.float32)
    attr.data.foreach_get("vector", buf)
    me.attributes.remove(attr)
    uv = me.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", buf.reshape(-1, 3)[:, :2].ravel())


def new_object(name, mesh):
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def copy_at_origin(src, name):
    me = src.data.copy()
    me.name = name
    # Variants sit side by side in the source file; keep only rotation and scale.
    me.transform(src.matrix_world.to_3x3().to_4x4())
    uv_from_attribute(me)
    return new_object(name, me)


def card_groups(bm, faces):
    """Connected groups of faces: each is one needle card (or a strip of them)."""
    parent = {}

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    for f in faces:
        ids = [v.index for v in f.verts]
        for i in ids:
            parent.setdefault(i, i)
        root = find(ids[0])
        for i in ids[1:]:
            r = find(i)
            if r != root:
                parent[r] = root
    groups = {}
    for f in faces:
        groups.setdefault(find(f.verts[0].index), []).append(f)
    return list(groups.values())


def split_by_kind(ob):
    """One mesh per material kind, each keeping the full material list."""
    kinds = [material_kind(s.material.name) for s in ob.material_slots]
    parts = {}
    for kind in sorted(set(kinds)):
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if kinds[f.material_index] != kind], context="FACES")
        me = bpy.data.meshes.new(f"{ob.name}_{kind}")
        bm.to_mesh(me)
        bm.free()
        for m in ob.data.materials:
            me.materials.append(m)
        parts[kind] = me
    return parts


def thin_cards(me, keep, scale, rng):
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.index_update()
    doomed = []
    for group in card_groups(bm, list(bm.faces)):
        if rng.random() >= keep:
            doomed.extend(group)
            continue
        verts = {v for f in group for v in f.verts}
        centre = sum((v.co for v in verts), Vector()) / len(verts)
        for v in verts:
            v.co = centre + (v.co - centre) * scale
    bmesh.ops.delete(bm, geom=doomed, context="FACES")
    bm.to_mesh(me)
    bm.free()


def prune_small_parts(me, keep):
    """Drop the smallest loose pieces (thin branchlets) until about `keep` of the
    triangles remain. Collapse decimation stalls on them, since each is a separate tube."""
    if keep >= 1.0:
        return
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.index_update()
    groups = card_groups(bm, list(bm.faces))
    groups.sort(key=lambda g: sum(f.calc_area() for f in g), reverse=True)
    total = sum(len(g) for g in groups)
    kept, doomed = 0, []
    for g in groups:
        if kept >= keep * total:
            doomed.extend(g)
        else:
            kept += len(g)
    bmesh.ops.delete(bm, geom=doomed, context="FACES")
    bm.to_mesh(me)
    bm.free()


def decimate(me, ratio):
    if ratio >= 1.0:
        return me
    ob = new_object(me.name + "_dec", me)
    mod = ob.modifiers.new("decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = ratio
    mod.use_collapse_triangulate = True
    depsgraph = bpy.context.evaluated_depsgraph_get()
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(depsgraph))
    bpy.data.objects.remove(ob)
    return out


def build_lod(src, name, settings, seed):
    base = copy_at_origin(src, name + "_tmp")
    parts = split_by_kind(base)
    rng = random.Random(seed)
    meshes = []
    for kind, me in parts.items():
        ratio = settings[kind]
        if kind == "twig":
            thin_cards(me, ratio, settings["twig_scale"], rng)
        elif ratio <= 0:
            continue
        else:
            prune_small_parts(me, settings.get(kind + "_prune", 1.0))
            me = decimate(me, ratio)
        meshes.append(me)
    bm = bmesh.new()
    for me in meshes:
        bm.from_mesh(me)  # appends; all parts share the material list
    out = bpy.data.meshes.new(name)
    bm.to_mesh(out)
    bm.free()
    for m in base.data.materials:
        out.materials.append(m)
    bpy.data.objects.remove(base)
    ob = new_object(name, out)
    foliage_normals(ob)
    return ob


def foliage_normals(ob, up=0.5, kind="twig"):
    """Point foliage normals away from the plant's vertical axis and a little up.

    Cards are drawn from both sides, and URP Lit does not flip the normal of a back face,
    so with the modelled normals half the needles light as if facing away from the sun.
    Normals radiating from the crown light the whole tree like one volume instead, the
    usual treatment for game foliage. Only faces of material kind `kind` change (bark
    keeps its own normals); None changes every face.
    """
    me = ob.data
    kinds = [material_kind(m.name) for m in me.materials]
    n_loops = len(me.loops)
    normals = np.empty(n_loops * 3, np.float32)
    me.corner_normals.foreach_get("vector", normals)
    normals = normals.reshape(-1, 3)
    loop_vert = np.empty(n_loops, np.int32)
    me.loops.foreach_get("vertex_index", loop_vert)
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    loop_face = np.empty(n_loops, np.int32)
    for poly in me.polygons:
        loop_face[poly.loop_start:poly.loop_start + poly.loop_total] = poly.index
    face_mat = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("material_index", face_mat)
    twig = np.array([kind is None or kinds[m] == kind for m in face_mat[loop_face]])

    p = co[loop_vert[twig]]
    radial = p.copy()
    radial[:, 2] = 0
    length = np.linalg.norm(radial, axis=1, keepdims=True)
    radial /= np.maximum(length, 0.3)          # near the trunk the direction fades out
    radial[:, 2] = up
    normals[twig] = radial / np.linalg.norm(radial, axis=1, keepdims=True)
    for poly in me.polygons:
        poly.use_smooth = True
    me.normals_split_custom_set(normals.tolist())


def triangles(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


# --- billboard -------------------------------------------------------------------------

def setup_render():
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for backend in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = backend
            prefs.get_devices()
            if any(d.type == backend for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == backend
                scene.cycles.device = "GPU"
                break
        except TypeError:
            continue
    scene.cycles.samples = JOB["billboard"]["samples"]
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 0
    scene.cycles.transparent_max_bounces = 64
    scene.render.film_transparent = True
    scene.render.resolution_percentage = 100
    settings = scene.render.image_settings
    if hasattr(settings, "media_type"):  # Blender 5 splits multilayer out as a media type
        settings.media_type = "MULTI_LAYER_IMAGE"
    settings.file_format = "OPEN_EXR_MULTILAYER"
    scene.render.image_settings.color_depth = "16"
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.light_settings.distance = JOB["billboard"]["ao_distance"]
    layer = bpy.context.view_layer
    layer.use_pass_diffuse_color = True
    layer.use_pass_ambient_occlusion = True
    return scene


def render_view(scene, tree, view, rect, pixels, path):
    """rect = (left, right, bottom, top) in the view plane, metres."""
    cam_data = bpy.data.cameras.new("bb_cam")
    cam_data.type = "ORTHO"
    width, height = rect[1] - rect[0], rect[3] - rect[2]
    cam_data.ortho_scale = max(width, height)
    cam_data.sensor_fit = "AUTO"
    cam_data.clip_start, cam_data.clip_end = 0.1, 200.0
    cam = new_object("bb_cam", cam_data)
    cx, cy = (rect[0] + rect[1]) / 2, (rect[2] + rect[3]) / 2
    if view == "front":    # looks along +Y; image right = +X, up = +Z
        cam.location = (cx, -50.0, cy)
        cam.rotation_euler = (math.radians(90), 0, 0)
    elif view == "side":   # looks along -X; image right = +Y, up = +Z
        cam.location = (50.0, cx, cy)
        cam.rotation_euler = (math.radians(90), 0, math.radians(90))
    else:                  # looks down; image right = +X, up = +Y
        cam.location = (cx, cy, 100.0)
        cam.rotation_euler = (0, 0, 0)
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = pixels
    scene.render.filepath = path
    for ob in scene.objects:
        # The source file also holds the other variants and a geometry-nodes tree.
        ob.hide_render = ob not in (tree, cam)
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    bpy.data.cameras.remove(cam_data)


def billboard(src, name, out_dir, prefix_variant):
    """Two crossed quads textured from orthographic renders of the tree (front | side).

    A horizontal quad seen from above was tried as well; from the usual oblique views it
    read as a plate of needles floating at the foot of the tree, so it was dropped.
    """
    cfg = JOB["billboard"]
    tree = copy_at_origin(src, name + "_render")
    co = np.empty(len(tree.data.vertices) * 3, np.float32)
    tree.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    zmin, zmax = min(float(co[:, 2].min()), 0.0), float(co[:, 2].max())
    radius = float(np.abs(co[:, :2]).max()) * 1.02
    height = (zmax - zmin) * 1.01

    atlas_w, atlas_h = cfg["atlas"]
    cell_px = (atlas_w // 2, atlas_h)
    aspect = cell_px[0] / cell_px[1]
    half_w = max(radius, height * aspect / 2)
    view_h = 2 * half_w / aspect
    bottom, top = zmin, zmin + view_h

    scene = setup_render()
    renders = {}
    for view in ("front", "side"):
        path = f"{out_dir}/{prefix_variant}_{view}.exr"
        render_view(scene, tree, view, (-half_w, half_w, bottom, top), cell_px, path)
        renders[view] = path
    bpy.data.objects.remove(tree)

    cells = {"front": (0.0, 0.5, 0.0, 1.0), "side": (0.5, 1.0, 0.0, 1.0)}
    quads = {
        # corners: bottom-left, bottom-right, top-right, top-left, so each face normal
        # points at the camera the view was rendered from
        "front": [(-half_w, 0, bottom), (half_w, 0, bottom), (half_w, 0, top), (-half_w, 0, top)],
        "side": [(0, -half_w, bottom), (0, half_w, bottom), (0, half_w, top), (0, -half_w, top)],
    }
    verts, faces, uvs = [], [], []
    for view, corners in quads.items():
        u0, u1, v0, v1 = cells[view]
        base = len(verts)
        verts.extend(corners)
        faces.append((base, base + 1, base + 2, base + 3))
        uvs.extend([(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    uv = me.uv_layers.new(name="UVMap")
    for loop in me.loops:
        uv.data[loop.index].uv = uvs[loop.vertex_index]
    mat = bpy.data.materials.new(f"{prefix_variant}_billboard")
    me.materials.append(mat)
    ob = new_object(name, me)
    return ob, {
        "renders": renders,
        "atlas": [atlas_w, atlas_h],
        "cells": cells,
        "height": zmax - zmin,
        "radius": radius,
    }


def export_fbx(objects, path):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="FACE", use_mesh_modifiers=False, use_tspace=False,
        colors_type="NONE", add_leaf_bones=False, bake_anim=False,
        path_mode="STRIP", embed_textures=False)


def main():
    prefix, out_dir = JOB["prefix"], JOB["out_dir"]
    # The source file already uses the <prefix>_<variant>_LODn names the export needs.
    for ob in list(bpy.data.objects):
        ob.name = "source_" + ob.name
    built = []
    for variant in JOB["variants"]:
        src = bpy.data.objects[f"source_{prefix}_{variant}_{JOB['source_lod']}"]
        name = f"{prefix}_{variant}"
        seed = JOB["seed"] + ord(variant)
        lod0 = build_lod(src, f"{name}_LOD0", JOB["lod0"], seed)
        lod1 = build_lod(src, f"{name}_LOD1", JOB["lod1"], seed + 1)
        render_src = bpy.data.objects[f"source_{prefix}_{variant}_{JOB['billboard']['source_lod']}"]
        lod2, bb = billboard(render_src, f"{name}_LOD2", out_dir, name)
        built.append((variant, name, [lod0, lod1, lod2], bb))

    # Unity maps the materials by name onto its own, so the FBX needs no texture links;
    # without them it also carries no absolute paths to this machine's texture files.
    for mat in bpy.data.materials:
        mat.use_nodes = False
    for variant, name, lods, bb in built:
        export_fbx(lods, f"{out_dir}/{name}.fbx")
        report = {"variant": variant, "triangles": [triangles(ob) for ob in lods], "billboard": bb}
        with open(f"{out_dir}/{name}.json", "w", encoding="utf-8", newline="\n") as f:
            json.dump(report, f, indent=2)
        print("TREE", name, report["triangles"])


if __name__ == "__main__":
    JOB = json.loads(open(sys.argv[sys.argv.index("--") + 1], encoding="utf-8").read())
    main()
