"""Turn one downloaded animal (.glb) into a game-ready FBX inside Blender.

Run by tools/animals/prepare_animals.py, not by hand:
  blender -b --python blender_prepare_animal.py -- <job.json>

It keeps only the clips the simulation plays, under the names AnimalAnimator expects;
binds meshes that follow a single bone (antlers) to the skeleton and joins everything into
one skinned mesh, so one renderer draws the animal; turns the model to face -Y; saves its
textures; and writes <name>.fbx and <name>.json with what the next step needs.
"""
import json
import sys

import bpy
from mathutils import Matrix, Vector

JOB = json.loads(open(sys.argv[sys.argv.index("--") + 1], encoding="utf-8").read())


def load():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=JOB["glb"])
    # The importer's shape for displaying bones; not part of the model.
    for ob in list(bpy.data.objects):
        if ob.type == "MESH" and ob.name.startswith("Icosphere"):
            bpy.data.objects.remove(ob)
    # Parts left out because they do not survive the move to a game material.
    for ob in list(bpy.data.objects):
        if ob.type == "MESH" and any(m.name in JOB["dropMaterials"] for m in ob.data.materials):
            bpy.data.objects.remove(ob)
    armature = next(ob for ob in bpy.data.objects if ob.type == "ARMATURE")
    meshes = [ob for ob in bpy.data.objects if ob.type == "MESH"]
    return armature, meshes


def keep_clips(armature):
    """One action per wanted clip, named as the Animator state; all others deleted."""
    wanted = JOB["clips"]
    sources = {a.name: a for a in bpy.data.actions}
    missing = [src for src in wanted.values() if src not in sources]
    if missing:
        raise SystemExit(f"clips not in the model: {missing}; it has {sorted(sources)}")
    durations = {}
    made = []
    for state, src in wanted.items():
        action = sources[src].copy()
        action.name = "clip_" + state
        action.use_fake_user = True
        made.append((state, action))
        durations[state] = round((action.frame_range[1] - action.frame_range[0]) / bpy.context.scene.render.fps, 3)
    for action in sources.values():
        bpy.data.actions.remove(action)
    for state, action in made:
        action.name = state
    armature.animation_data_clear()
    return durations


def join_into_one_skinned_mesh(armature, meshes):
    """Bone-parented parts become skinned to that bone, then all parts join into one mesh."""
    armature.data.pose_position = "REST"
    bpy.context.view_layer.update()
    skinned = next(ob for ob in meshes if ob.vertex_groups and ob.parent_type != "BONE")
    frame = skinned.matrix_world.copy()
    for ob in meshes:
        if ob.parent_type == "BONE" or not ob.vertex_groups:
            # The bone may sit further up: the antlers hang from an empty on the head bone.
            holder = ob
            while holder is not None and holder.parent_type != "BONE":
                holder = holder.parent
            if holder is None:
                raise SystemExit(f"{ob.name} has no skin and no parent bone")
            bone = holder.parent_bone
            to_frame = frame.inverted() @ ob.matrix_world
            me = ob.data.copy()
            ob.data = me
            me.transform(to_frame)
            ob.parent = armature
            ob.parent_type = "OBJECT"
            ob.parent_bone = ""
            ob.matrix_world = frame
            group = ob.vertex_groups.new(name=bone)
            group.add([v.index for v in me.vertices], 1.0, "REPLACE")
            ob.modifiers.new("Armature", "ARMATURE").object = armature
    bpy.ops.object.select_all(action="DESELECT")
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = skinned
    bpy.ops.object.join()
    skinned.name = JOB["name"] + "_mesh"
    bpy.context.view_layer.update()
    return skinned


def correct_mirroring(armature, mesh):
    """A skeleton with negative scale mirrors its skin. Blender allows for that when drawing,
    but Unity lights such a model as if it were inside out. Reflecting the whole model in a
    vertical plane cancels the negative scale and keeps it upright; the animal is symmetric, so
    all this changes is which side is its left."""
    if armature.matrix_world.determinant() >= 0:
        return False
    reflection = Matrix.Scale(-1, 4, (1, 0, 0))
    armature.matrix_world = reflection @ armature.matrix_world
    bpy.context.view_layer.update()
    if mesh.matrix_world.determinant() < 0:  # not parented to the skeleton
        mesh.matrix_world = reflection @ mesh.matrix_world
        bpy.context.view_layer.update()
    return True


def show_idle(armature):
    """Put the skeleton in the first frame of the Idle clip: some models' rest poses are
    upside down or T-shaped, so only an animated pose shows how the animal really stands."""
    action = bpy.data.actions["Idle"]
    armature.data.pose_position = "POSE"
    data = armature.animation_data or armature.animation_data_create()
    data.action = action
    if action.slots:
        data.action_slot = action.slots[0]
    bpy.context.scene.frame_set(int(action.frame_range[0]))
    bpy.context.view_layer.update()


def posed_bounds(mesh):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = mesh.evaluated_get(depsgraph)
    me = evaluated.to_mesh()
    corners = [evaluated.matrix_world @ v.co for v in me.vertices]
    evaluated.to_mesh_clear()
    return Vector(min(c[k] for c in corners) for k in range(3)), Vector(max(c[k] for c in corners) for k in range(3))


def head_position(armature):
    """World position of the head bone in the current pose."""
    words = ("head", "kopf")  # the wolf's skeleton is named in German
    named = [b for b in armature.pose.bones if any(w in b.name.lower() for w in words) and "end" not in b.name.lower()]
    if not named:
        raise SystemExit(f"no head bone among {[b.name for b in armature.pose.bones][:40]}")
    return armature.matrix_world @ named[0].head


def face_minus_y(armature, mesh):
    """Turn the whole model about the vertical so the head points along -Y, and stand it
    with its feet at zero and its body over the origin."""
    low, high = posed_bounds(mesh)
    centre = (low + high) / 2
    head = head_position(armature) - centre
    head.z = 0
    angle = head.to_2d().angle_signed(Vector((0, -1)))
    turn = Matrix.Rotation(angle, 4, "Z")
    armature.matrix_world = turn @ armature.matrix_world
    bpy.context.view_layer.update()
    low, high = posed_bounds(mesh)
    armature.matrix_world = Matrix.Translation((-(low.x + high.x) / 2, -(low.y + high.y) / 2, -low.z)) @ armature.matrix_world
    bpy.context.view_layer.update()


def save_textures(mesh):
    """Each material's maps as PNG files, and what the Unity material needs."""
    materials = {}
    prefix = JOB["name"]
    for slot_index, mat in enumerate(mesh.data.materials):
        new_name = f"{prefix}_{slot_index}"
        entry = {"name": new_name, "cutout": mat.blend_method != "OPAQUE"}
        nodes = mat.node_tree.nodes
        bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        entry["baseColor"] = [round(v, 3) for v in bsdf.inputs["Base Color"].default_value[:3]]

        def image_behind(socket):
            stack = [socket]
            seen = set()
            while stack:
                s = stack.pop()
                for link in s.links:
                    n = link.from_node
                    if n.name in seen:
                        continue
                    seen.add(n.name)
                    if n.type == "TEX_IMAGE" and n.image:
                        return n.image
                    stack.extend(i for i in n.inputs if i.is_linked)
            return None

        for key, socket_name in (("albedo", "Base Color"), ("normal", "Normal"), ("metalRough", "Roughness")):
            image = image_behind(bsdf.inputs[socket_name])
            if image is not None:
                path = f"{JOB['raw_dir']}/{new_name}_{key}.png"
                image.save(filepath=path)
                entry[key] = path
        materials[new_name] = entry
        mat.name = new_name
    return list(materials.values())


def export(armature, mesh):
    armature.name = "Armature"
    armature.animation_data.action = None
    bpy.ops.object.select_all(action="DESELECT")
    armature.select_set(True)
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = armature
    # Unity maps materials onto its own by name; no links to this machine's files.
    for mat in bpy.data.materials:
        mat.use_nodes = False
    bpy.ops.export_scene.fbx(
        filepath=JOB["fbx"], use_selection=True, object_types={"ARMATURE", "MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_NONE",
        axis_forward="-Z", axis_up="Y", bake_space_transform=False,
        mesh_smooth_type="FACE", use_tspace=False, colors_type="NONE", add_leaf_bones=False,
        primary_bone_axis="Y", secondary_bone_axis="X", use_armature_deform_only=False,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=1.0,
        path_mode="STRIP", embed_textures=False)


def main():
    armature, meshes = load()
    durations = keep_clips(armature)
    mesh = join_into_one_skinned_mesh(armature, meshes)
    mirrored = correct_mirroring(armature, mesh)
    show_idle(armature)
    face_minus_y(armature, mesh)
    low, high = posed_bounds(mesh)
    size = high - low
    materials = save_textures(mesh)
    triangles = sum(len(p.vertices) - 2 for p in mesh.data.polygons)
    export(armature, mesh)
    report = {"name": JOB["name"], "triangles": triangles, "bones": len(armature.data.bones), "clips": durations,
              "lengthMeters": round(size.y, 3), "widthMeters": round(size.x, 3), "heightMeters": round(size.z, 3),
              "minHeightMeters": round(low.z, 3), "mirrored": mirrored, "materials": materials}
    with open(JOB["report"], "w", encoding="utf-8", newline="\n") as f:
        json.dump(report, f, indent=2)
    print("ANIMAL", {k: report[k] for k in ("name", "triangles", "bones", "lengthMeters", "widthMeters", "heightMeters", "mirrored")})


main()
