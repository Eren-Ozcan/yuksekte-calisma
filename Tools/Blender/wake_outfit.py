# What the trainee wears after waking up (user feedback 2026-12-24: no work clothes in bed, and arms and hands there):
#   Hand_Left / Hand_Right.fbx   bare hands with a piece of forearm, in the gloves' frame (gloves.py: origin at the wrist
#                                joint, +z to the fingers, +y out of the back of the hand), so ControllerHands poses them
#                                the same way. Basis: the loosely closed hand; shape key "Open": the relaxed open hand
#                                (GloveCuff.OpenShape).
#   HandSkin.png                 their part of the MakeHuman skin texture, cropped.
#   PyjamasPalette.png           GlovesPalette.png with the jacket's cells in pyjama cloth: the same torso and sleeves,
#                                other clothes.
# The body is MPFB's (MakeHuman, CC0), like people_mpfb.py.
# Run: blender -b --factory-startup --python Tools/Blender/wake_outfit.py -- <project root> <out dir> [preview.png]
import math
import os
import sys

import addon_utils
import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
PREVIEW = (sys.argv[sys.argv.index("--") + 3:] or [None])[0]
os.makedirs(OUT, exist_ok=True)

FOREARM = 0.115          # skin kept behind the wrist, metres: past the sleeve's hem (SleeveEnd is 0.078 back)
TEXTURE = 512
CLOTH = (0.60, 0.75, 0.97)          # as GlovesKit.PyjamaCloth
SKIN_GAIN = 1.22                   # the hands read much darker than the partner's in the bedroom's light
# Degrees per finger joint (01, 02, 03) and for the thumb.
OPEN = {"index": (8, 12, 8), "middle": (11, 15, 10), "ring": (14, 18, 12), "pinky": (17, 20, 13), "thumb": (0, 6, 8)}
CLOSED = {"index": (52, 68, 38), "middle": (58, 72, 40), "ring": (62, 74, 40), "pinky": (64, 74, 40), "thumb": (10, 24, 30)}


def upd():
    bpy.context.view_layer.update()


def human():
    addon_utils.enable("bl_ext.user_default.mpfb", default_set=True)
    from bl_ext.user_default.mpfb.services.humanservice import HumanService
    info = HumanService._create_default_human_info_dict()
    info["phenotype"].update(gender=1.0, age=0.55, muscle=0.55, weight=0.55, height=0.55)
    info["phenotype"]["race"] = {"caucasian": 0.8, "asian": 0.1, "african": 0.1}
    info["name"] = "Trainee"
    info["rig"] = "game_engine"
    info["skin_mhmat"] = "middleage_caucasian_male.mhmat"
    info["skin_material_type"] = "MAKESKIN"
    settings = HumanService.get_default_deserialization_settings()
    settings["subdiv_levels"] = 0
    settings["override_rig"] = "PRESET"
    settings["override_skin_model"] = "PRESET"
    mesh = HumanService.deserialize_from_dict(info, settings)
    arm = mesh.parent if mesh.parent and mesh.parent.type == "ARMATURE" else next(o for o in bpy.data.objects if o.type == "ARMATURE")
    return mesh, arm


def pose(arm, curls):
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    upd()
    for finger, degrees in curls.items():
        for segment, angle in zip(("01", "02", "03"), degrees):
            pb = arm.pose.bones.get(f"{finger}_{segment}_r")
            if pb is None:
                raise RuntimeError(f"no bone {finger}_{segment}_r")
            upd()
            axis, head = pb.matrix.col[0].xyz.normalized(), pb.head.copy()
            turn = Matrix.Rotation(math.radians(angle), 4, axis)
            pb.matrix = Matrix.Translation(head) @ turn @ Matrix.Translation(-head) @ pb.matrix
    upd()


def posed_points(mesh):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = mesh.evaluated_get(dg)
    me = ev.to_mesh()
    points = [ev.matrix_world @ v.co for v in me.vertices]
    ev.to_mesh_clear()
    return points


def diffuse(mesh):
    for slot in mesh.material_slots:
        if slot.material is None or slot.material.node_tree is None:
            continue
        for n in slot.material.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image and "diff" in (n.image.filepath or n.image.name).lower():
                return n.image
    raise RuntimeError("no skin texture")


def palette():
    """GlovesPalette.png (gloves_v8.py KIT_PALETTE: 4 x 6 cells of 8 px, the last row the cloth's fold ramp) recoloured."""
    img = bpy.data.images.load(os.path.join(ROOT, "Assets/Models/Hands/GlovesPalette.png"))
    w, h = img.size
    px = np.array(img.pixels[:], np.float32).reshape(h, w, 4)
    cloth, trim = np.array(CLOTH), np.array(CLOTH) * 0.9
    jacket = np.array((0.20, 0.21, 0.18))
    names = ["glove", "palm", "seam", "pad", "knit", "knit2", "binding", "grip", "jacket", "jacket_dark", "lining", "zip",
             "metal", "hivis", "reflective", "inside"]
    colours = {"jacket": cloth, "jacket_dark": trim, "lining": trim * 0.8, "zip": np.array((0.86, 0.88, 0.90)), "metal": np.array((0.80, 0.79, 0.74)),
               "hivis": cloth, "reflective": cloth}
    for name, colour in colours.items():
        i = names.index(name)
        top = h - (i // 4 + 1) * 8
        px[top:top + 8, (i % 4) * 8:(i % 4 + 1) * 8] = (*colour, 0.04)
    ramp = px[0:8, :, :3].mean(axis=2, keepdims=True) / jacket.mean()     # crease depth of the jacket's cloth
    px[0:8, :, :3] = np.clip(cloth * (1 + (ramp - 1) * 0.45), 0, 1)
    px[0:8, :, 3] = 0.04
    out = bpy.data.images.new("PyjamasPalette", w, h, alpha=True)
    out.pixels = px.ravel().tolist()
    out.filepath_raw = os.path.join(OUT, "PyjamasPalette.png")
    out.file_format = "PNG"
    out.save()


def build():
    mesh, arm = human()
    for o in list(bpy.data.objects):
        if o.type == "MESH" and o != mesh:
            bpy.data.objects.remove(o, do_unlink=True)
    # The helper geometry is masked by a modifier; the evaluated points must keep the mesh's own numbering.
    group = mesh.vertex_groups.get("body")
    body = {v.index for v in mesh.data.vertices if group is None or any(g.group == group.index and g.weight > 0.5 for g in v.groups)}
    for m in list(mesh.modifiers):
        if m.type != "ARMATURE":
            mesh.modifiers.remove(m)

    pose(arm, OPEN)
    opened = posed_points(mesh)
    bones = arm.pose.bones
    at = lambda name: arm.matrix_world @ bones[name].head
    wrist, middle, index, pinky = at("hand_r"), at("middle_01_r"), at("index_01_r"), at("pinky_01_r")
    forward = (middle - wrist).normalized()
    # Out of the back of the right hand: from the little finger's side to the index finger's, across the fingers.
    up = forward.cross(index - pinky)
    up = (up - forward * up.dot(forward)).normalized()
    # The curl goes towards the palm: the closed fingertips must lie under the hand, else the back is the other way.
    pose(arm, CLOSED)
    closed = posed_points(mesh)
    tip = arm.matrix_world @ bones["middle_03_r"].tail
    print(f"[Wake] closed middle fingertip {(tip - wrist).dot(up) * 100:.1f} cm out of the back, {(tip - wrist).dot(forward) * 100:.1f} cm ahead")
    if (tip - wrist).dot(up) > 0:
        raise RuntimeError("the fingers close towards the back of the hand")
    right = forward.cross(up)
    local = lambda p: Vector(((p - wrist).dot(right), (p - wrist).dot(up), (p - wrist).dot(forward)))   # Unity axes
    thumb = local(arm.matrix_world @ bones["thumb_03_r"].tail)
    print(f"[Wake] thumb tip {tuple(round(c, 3) for c in thumb)} (the right hand's thumb is on -x)")

    # The hand and the piece of forearm, out of the whole body.
    hand_groups = {g.index for g in mesh.vertex_groups if g.name.endswith("_r") and g.name.split("_")[0] in
                   ("hand", "lowerarm", "index", "middle", "ring", "pinky", "thumb")}
    mine = {v.index for v in mesh.data.vertices
            if v.index in body and any(g.group in hand_groups and g.weight > 0.3 for g in v.groups)
            and local(opened[v.index]).z > -FOREARM - 0.02}
    bm = bmesh.new()
    bm.from_mesh(mesh.data)
    keep_order = bm.verts.layers.int.new("source")
    for v in bm.verts:
        v[keep_order] = v.index
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in mine], context="VERTS")
    bmesh.ops.triangulate(bm, faces=bm.faces)
    source = [v[keep_order] for v in bm.verts]
    uv = bm.loops.layers.uv.active
    us = [l[uv].uv.copy() for f in bm.faces for l in f.loops]
    lo = Vector((min(p.x for p in us), min(p.y for p in us)))
    size = max(max(p.x for p in us) - lo.x, max(p.y for p in us) - lo.y)
    lo -= Vector((0.02, 0.02)) * size
    size *= 1.04
    for f in bm.faces:
        f.smooth = True
        for l in f.loops:
            l[uv].uv = (l[uv].uv - lo) / size

    image = diffuse(mesh)
    w, h = image.size
    px = np.array(image.pixels[:], np.float32).reshape(h, w, 4)
    ys = np.clip(((lo.y + (np.arange(TEXTURE) + 0.5) / TEXTURE * size) * h).astype(int), 0, h - 1)
    xs = np.clip(((lo.x + (np.arange(TEXTURE) + 0.5) / TEXTURE * size) * w).astype(int), 0, w - 1)
    crop = px[np.ix_(ys, xs)].copy()
    crop[..., :3] = np.clip(crop[..., :3] * SKIN_GAIN, 0, 0.97)
    crop[..., 3] = 0.22                       # smoothness
    skin = bpy.data.images.new("HandSkin", TEXTURE, TEXTURE, alpha=True)
    skin.pixels = crop.ravel().tolist()
    skin.filepath_raw = os.path.join(OUT, "HandSkin.png")
    skin.file_format = "PNG"
    skin.save()
    material = bpy.data.materials.new("HandSkin")
    material.use_nodes = True
    node = material.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = skin
    shader = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(node.outputs["Color"], shader.inputs["Base Color"])

    hands = []
    for name, side in (("Hand_Right", 1), ("Hand_Left", -1)):
        b = lambda p: Vector((-p.x * side, -p.z, p.y))                 # Unity axes to Blender's (gloves.py u2b)
        copy = bm.copy()
        for v, i in zip(copy.verts, source):
            v.co = b(local(closed[i]))
        if side < 0:
            bmesh.ops.reverse_faces(copy, faces=copy.faces)
        data = bpy.data.meshes.new(name)
        copy.to_mesh(data)
        copy.free()
        data.attributes.remove(data.attributes["source"])
        data.materials.append(material)
        ob = bpy.data.objects.new(name, data)
        bpy.context.scene.collection.objects.link(ob)
        ob.shape_key_add(name="Basis")
        key = ob.shape_key_add(name="Open")
        for i, s in enumerate(source):
            key.data[i].co = b(local(opened[s]))
        volume = bmesh.new()
        volume.from_mesh(data)
        outward = volume.calc_volume(signed=True)
        volume.free()
        print(f"[Wake] {name}: {len(data.polygons)} triangles, {len(data.vertices)} vertices, signed volume {outward * 1e6:.0f} cm3")
        if outward < 0:
            raise RuntimeError(name + " is inside out")
        bpy.ops.object.select_all(action="DESELECT")
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"},
            apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
            mesh_smooth_type="FACE", use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False)
        hands.append(ob)
    for o in (mesh, arm):
        bpy.data.objects.remove(o, do_unlink=True)
    return hands


def preview(hands):
    """Both hands open and closed, the back and the palm."""
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next((e for e in engines if "EEVEE" in e), engines[0])
    for row, (weight, turn) in enumerate(((1, 0), (1, 180), (0, 0), (0, 180))):
        for ob in hands:
            copy = ob.copy()
            copy.data = ob.data.copy()
            scene.collection.objects.link(copy)
            copy.data.shape_keys.key_blocks["Open"].value = weight
            copy.rotation_euler.y = math.radians(turn)
            copy.location = ((-0.09 if ob.name == "Hand_Right" else 0.09) + row * 0.36, 0, 0)
    for ob in hands:
        ob.hide_render = True
    world = bpy.data.worlds.new("w")
    scene.world = world
    world.use_nodes = True
    next(n for n in world.node_tree.nodes if n.type == "BACKGROUND").inputs[0].default_value = (0.35, 0.36, 0.38, 1)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (0.5, 0.4, 0)
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new("eye", bpy.data.cameras.new("eye"))
    scene.collection.objects.link(camera)
    camera.location = (0.54, -0.04, 1.5)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 1.45
    scene.camera = camera
    scene.render.resolution_x, scene.render.resolution_y = 1600, 420
    scene.view_settings.view_transform = "Standard"
    scene.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
palette()
made = build()
if PREVIEW:
    preview(made)
