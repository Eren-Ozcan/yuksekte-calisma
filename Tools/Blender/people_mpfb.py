# Builds the people of the Working at Height scene with MPFB (MakeHuman for Blender) and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/people_mpfb.py -- <project root>
# Needs: the MPFB extension installed in the user_default repository and the MakeHuman system asset pack (CC0) in
# MPFB's user data folder. MPFB's code is GPL, but the bodies, clothes, hair and skins it loads are CC0, and so is what
# this script exports.
#
# Each figure is a MakeHuman body (low-poly proxy) with clothes, shoes, hair and eyes, posed with the game-engine rig
# (arms down, a phone at the ear, or an umbrella), then frozen into one static mesh. All figures share one texture
# atlas, Assets/Models/People/PeoplePalette.png: every source texture (skin, clothes, shoes, hair, eyes) is resampled
# into its own cell and the part's UVs are mapped into that cell, so Unity draws all people with one material. The
# atlas alpha is smoothness, as in the other palette kits.
#
# Exported names are the ones PeopleKit already uses. Each figure also gets a reduced copy in People/LOD1 for the
# farther sidewalks. The walker (the pedestrian under the plank) is cut into a body and two legs with their origin at
# the hip, so ScriptedMover can swing them; the hip positions go to People/People.json.
import json
import math
import os
import sys

import addon_utils
import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "People")
OUT_LOD1 = os.path.join(OUT, "LOD1")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
for d in (OUT, OUT_LOD1, PREVIEW):
    os.makedirs(d, exist_ok=True)

ATLAS = 4096
PAD = 8
FULL_TRIS = 1800      # per figure, near sidewalks (seen from 10 m up and more)
LOD1_TRIS = 550       # per figure, farther sidewalks
WALK_TRIS = 1500      # per sidewalk walker (body and legs together); the plank walker gets FULL_TRIS

addon_utils.enable("bl_ext.user_default.mpfb", default_set=True)
from bl_ext.user_default.mpfb.services.humanservice import HumanService  # noqa: E402

# name, phenotype, skin, hair, clothes, eyes, pose, umbrella colour (linear-ish sRGB) or None, smoothness of the clothes
FIGURES = [
    ("Man_Standing_Brown", dict(gender=1.0, age=0.55, muscle=0.55, weight=0.6, height=0.55),
     "middleage_caucasian_male", "short02", ["male_casualsuit03", "shoes02"], "brown", "down", None, None),
    ("Man_Phone_Black", dict(gender=1.0, age=0.45, muscle=0.5, weight=0.45, height=0.6),
     "young_caucasian_male", "short01", ["male_casualsuit04", "shoes06"], "brownlight", "phone", None,
     (0.16, 0.16, 0.17)),
    ("Woman_Umbrella_Beige", dict(gender=0.0, age=0.5, muscle=0.45, weight=0.5, height=0.45),
     "young_caucasian_female", "bob02", ["female_casualsuit01", "shoes03"], "brown", "umbrella", (0.12, 0.16, 0.28),
     (0.72, 0.62, 0.47)),
    ("Woman_Standing_Red", dict(gender=0.0, age=0.62, muscle=0.4, weight=0.62, height=0.4),
     "middleage_caucasian_female", "ponytail01", ["female_elegantsuit01", "shoes05"], "green", "down", None,
     (0.5, 0.12, 0.13)),
    ("Man_Standing_Green", dict(gender=1.0, age=0.72, muscle=0.45, weight=0.65, height=0.45),
     "old_caucasian_male", "short04", ["male_worksuit01", "shoes01"], "grey", "down", None, (0.33, 0.4, 0.27)),
    ("Shopkeeper", dict(gender=1.0, age=0.68, muscle=0.5, weight=0.72, height=0.5),
     "middleage_caucasian_male", "short03", ["male_casualsuit06", "shoes04"], "brown", "down", None, None),
    ("Walker", dict(gender=1.0, age=0.5, muscle=0.55, weight=0.5, height=0.55),
     "young_caucasian_male", "short02", ["male_casualsuit02", "shoes02"], "brownlight", "umbrella", (0.62, 0.05, 0.05),
     (0.17, 0.21, 0.33)),
    # Rainy-day clothes from the CC0 community packs (suits01, shirts01, pants01, hats01, shoes01).
    ("Man_Suit_Umbrella", dict(gender=1.0, age=0.6, muscle=0.5, weight=0.55, height=0.6),
     "middleage_caucasian_male", "short02", ["toigo_male_suit_tie_and_jacket", "toigo_ankle_boots_male"], "brown",
     "umbrella", (0.05, 0.05, 0.06), None),
    ("Man_Sweater_Cap", dict(gender=1.0, age=0.8, muscle=0.4, weight=0.6, height=0.42),
     "old_caucasian_male", "short04", ["toigo_fisherman_sweater", "toigo_wool_pants", "jujube_newsboy_cap",
                                       "toigo_ankle_boots_male"], "grey", "down", None, (0.3, 0.32, 0.26)),
    ("Woman_Suit_Umbrella", dict(gender=0.0, age=0.42, muscle=0.45, weight=0.45, height=0.5),
     "young_caucasian_female2", "ponytail01", ["toigo_female_suit_2", "toigo_ankle_boots_female"], "green",
     "umbrella", (0.1, 0.42, 0.45), (0.5, 0.42, 0.33)),
    ("Man_Polo_Phone", dict(gender=1.0, age=0.38, muscle=0.6, weight=0.5, height=0.55),
     "young_caucasian_male2", "short03", ["namuhekam_male_polo_shirt", "cortu_cargo_pants", "shoes06"], "brown",
     "phone", None, None),
    # Sidewalk walkers (cut at the hips like the plank walker).
    ("PedA", dict(gender=1.0, age=0.55, muscle=0.5, weight=0.6, height=0.52),
     "middleage_caucasian_male", "short01", ["toigo_male_double-breasted_suit", "toigo_ankle_boots_male"], "brown",
     "umbrella", (0.08, 0.08, 0.09), None),
    ("PedB", dict(gender=0.0, age=0.6, muscle=0.4, weight=0.6, height=0.42),
     "middleage_caucasian_female", "bob01", ["toigo_female_double-breasted_suit", "aethelraed_unraed_cloche_hat",
                                             "toigo_ankle_boots_female"], "brownlight", "umbrella", (0.72, 0.58, 0.12),
     None),
    ("PedC", dict(gender=1.0, age=0.3, muscle=0.55, weight=0.45, height=0.62),
     "young_caucasian_male", "short01", ["toigo_fisherman_sweater", "cortu_cargo_pants", "shoes02"], "grey", "down",
     None, (0.2, 0.24, 0.34)),
    ("PedD", dict(gender=0.0, age=0.35, muscle=0.45, weight=0.45, height=0.5),
     "young_caucasian_female", "bob02", ["female_casualsuit01", "shoes03"], "brown", "umbrella", (0.36, 0.14, 0.42),
     (0.3, 0.33, 0.38)),
]
WALKERS = ("Walker", "PedA", "PedB", "PedC", "PedD")
# The last field recolours the figure's suit texture (not the shoes): its luminance times this colour, so the fabric
# detail stays but the MakeHuman demo colours (blue shirt with logo, light jeans) give way to rainy-day clothes.

LEFT_LEG = ("thigh_l", "calf_l", "foot_l", "ball_l")
RIGHT_LEG = ("thigh_r", "calf_r", "foot_r", "ball_r")


def lin(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    addon_utils.enable("bl_ext.user_default.mpfb", default_set=True)


# ---------------------------------------------------------------- building and posing

def human(name, pheno, skin, hair, clothes, eyes):
    info = HumanService._create_default_human_info_dict()
    p = info["phenotype"]
    p.update({k: v for k, v in pheno.items()})
    p["race"] = {"caucasian": 0.8, "asian": 0.1, "african": 0.1}
    info["name"] = name
    info["rig"] = "game_engine"
    info["proxy"] = ("male1591" if pheno["gender"] > 0.5 else "female1605") + ".proxy"
    info["eyes"] = "low-poly.mhclo"
    info["hair"] = hair + ".mhclo"
    info["clothes"] = [c + ".mhclo" for c in clothes]
    info["skin_mhmat"] = skin + ".mhmat"
    info["skin_material_type"] = "MAKESKIN"
    info["eyes_material_type"] = "MAKESKIN"
    info["eyes_material_settings"] = {}
    settings = HumanService.get_default_deserialization_settings()
    settings["subdiv_levels"] = 0
    settings["override_rig"] = "PRESET"
    settings["override_skin_model"] = "PRESET"
    basemesh = HumanService.deserialize_from_dict(info, settings)
    arm = basemesh.parent if basemesh.parent and basemesh.parent.type == "ARMATURE" else None
    if arm is None:
        arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    # Eye colour: MPFB's eye material is procedural; we only need the texture, so remember which one.
    return basemesh, arm


def aim(arm, bone, direction):
    """Rotates a pose bone about its head so it points along a world direction (armature at the origin)."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones[bone]
    cur = (pb.tail - pb.head).normalized()
    q = cur.rotation_difference(Vector(direction).normalized())
    head = pb.head.copy()
    pb.matrix = Matrix.Translation(head) @ q.to_matrix().to_4x4() @ Matrix.Translation(-head) @ pb.matrix
    bpy.context.view_layer.update()


def aim_at(arm, bone, point):
    bpy.context.view_layer.update()
    pb = arm.pose.bones[bone]
    aim(arm, bone, Vector(point) - pb.head)


def side_sign(arm, suffix):
    return 1.0 if arm.pose.bones["upperarm_" + suffix].head.x > 0 else -1.0


def pose(arm, kind):
    """The figures face -Y. Arms hang down a little out from the body, unless holding a phone or an umbrella."""
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    for s in ("l", "r"):
        x = side_sign(arm, s)
        aim(arm, "upperarm_" + s, (0.17 * x, 0.04, -1))
        aim(arm, "lowerarm_" + s, (0.08 * x, -0.18, -1))
        aim(arm, "hand_" + s, (0.04 * x, -0.12, -1))
    # MakeHuman's rest stance is wide; bring the feet in under the hips.
    for s in ("l", "r"):
        x = 1.0 if arm.pose.bones["thigh_" + s].head.x > 0 else -1.0
        aim(arm, "thigh_" + s, (0.03 * x, 0.0, -1))
        aim(arm, "calf_" + s, (0.01 * x, 0.03, -1))
    holder = "r"
    x = side_sign(arm, holder)
    head = arm.pose.bones["head"]
    if kind == "phone":
        aim(arm, "upperarm_r", (0.35 * x, -0.25, -0.9))
        ear = head.head + Vector((0.075 * x, -0.02, 0.07))
        aim_at(arm, "lowerarm_r", ear)
        aim(arm, "hand_r", (0.0, -0.1, 1))
    elif kind == "umbrella":
        aim(arm, "upperarm_r", (0.2 * x, -0.45, -0.85))
        aim(arm, "lowerarm_r", (0.0, -1.0, 0.45))
        aim(arm, "hand_r", (0.0, -0.6, 0.8))
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.view_layer.update()
    return arm.pose.bones["hand_" + holder].tail.copy()


# ---------------------------------------------------------------- freezing into one mesh

def diffuse_image(mat):
    """The colour texture of an MPFB material (MakeSkin), or None."""
    if mat is None or not mat.use_nodes:
        return None
    imgs = [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image is not None]
    for im in imgs:
        p = (im.filepath or im.name).lower()
        if "diff" in p or "_eye" in p or p.endswith("eyebrow001.png"):
            return im
    for im in imgs:
        p = (im.filepath or im.name).lower()
        if not any(k in p for k in ("normal", "norm", "_ao", "-ao", "bump", "rough", "spec", "metal")):
            return im
    return None


def freeze(arm, skip=("tongue", "teeth", "eyelashes", "eyebrow")):
    """Evaluates every mesh child of the armature (pose, proxy fit) into plain meshes, keeping vertex groups."""
    dg = bpy.context.evaluated_depsgraph_get()
    parts = []
    children = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    has_proxy = any("proxy" in o.name.lower() or "1591" in o.name or "1605" in o.name for o in children)
    for o in children:
        low = o.name.lower()
        if any(s in low for s in skip):
            continue
        if has_proxy and low.endswith(".body"):
            continue  # the basemesh is masked away by the proxy
        ev = o.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
        if len(me.polygons) == 0:
            continue
        mats = [s.material for s in o.material_slots]
        ob = bpy.data.objects.new("part_" + o.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.matrix_world = o.matrix_world.copy()
        me.materials.clear()
        for m in mats:
            me.materials.append(m)
        # Vertex groups: new_from_object keeps the weights in the mesh, but the names live on the object.
        for g in o.vertex_groups:
            ob.vertex_groups.new(name=g.name)
        parts.append(ob)
    return parts


def umbrella(hand, colour):
    """Stick from the hand up to 2.05 m, an eight-panel canopy (radius 0.52 m) with a slight droop."""
    me = bpy.data.meshes.new("umbrella")
    bm = bmesh.new()
    top = Vector((hand.x, hand.y, 2.12))
    base = Vector((hand.x, hand.y, hand.z - 0.08))
    # Stick: a thin eight-sided tube.
    ring0, ring1 = [], []
    for i in range(6):
        a = i / 6 * math.tau
        off = Vector((math.cos(a) * 0.009, math.sin(a) * 0.009, 0))
        ring0.append(bm.verts.new(base + off))
        ring1.append(bm.verts.new(top + off))
    for i in range(6):
        bm.faces.new((ring0[i], ring0[(i + 1) % 6], ring1[(i + 1) % 6], ring1[i]))
    # Canopy: apex, a mid ring and a scalloped rim, both sides so it reads from above and below.
    apex = bm.verts.new(top + Vector((0, 0, 0.04)))
    n = 16
    mid = [bm.verts.new(top + Vector((math.cos(i / n * math.tau) * 0.3, math.sin(i / n * math.tau) * 0.3, -0.07)))
           for i in range(n)]
    rim = []
    for i in range(n):
        a = i / n * math.tau
        r = 0.52 if i % 2 == 0 else 0.49
        rim.append(bm.verts.new(top + Vector((math.cos(a) * r, math.sin(a) * r, -0.22 if i % 2 == 0 else -0.19))))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((apex, mid[i], mid[j]))
        bm.faces.new((mid[i], rim[i], rim[j], mid[j]))
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("part_umbrella", me)
    bpy.context.scene.collection.objects.link(ob)
    canopy = bpy.data.materials.new("Umbrella")
    canopy["flat_colour"] = list(colour)
    me.materials.append(canopy)
    # Double-sided: duplicate the canopy faces reversed.
    bm = bmesh.new()
    bm.from_mesh(me)
    canopy_faces = [f for f in bm.faces if f.calc_center_median().z > top.z - 0.3]
    dup = bmesh.ops.duplicate(bm, geom=canopy_faces)
    bmesh.ops.reverse_faces(bm, faces=[g for g in dup["geom"] if isinstance(g, bmesh.types.BMFace)])
    bm.to_mesh(me)
    bm.free()
    return ob


class Atlas:
    """Cells in one square texture; identical source images share a cell."""

    def __init__(self):
        self.cells = {}   # key -> index
        self.sources = []  # (key, image or colour, smoothness)

    def cell_for(self, key, source, smooth):
        if key not in self.cells:
            self.cells[key] = len(self.sources)
            self.sources.append((key, source, smooth))
        return self.cells[key]

    def layout(self):
        self.grid = max(1, math.ceil(math.sqrt(len(self.sources))))
        self.size = ATLAS // self.grid

    def rect(self, index):
        """Inner UV rectangle (u0, v0, u1, v1) of a cell, inside its padding."""
        gx, gy = index % self.grid, index // self.grid
        s = self.size
        x0, y0 = gx * s + PAD, gy * s + PAD
        return x0 / ATLAS, y0 / ATLAS, (x0 + s - 2 * PAD) / ATLAS, (y0 + s - 2 * PAD) / ATLAS

    def write(self, path):
        out = np.zeros((ATLAS, ATLAS, 4), np.float32)
        s = self.size
        inner = s - 2 * PAD
        for index, (key, source, smooth) in enumerate(self.sources):
            tint = None
            if isinstance(source, tuple) and isinstance(source[0], bpy.types.Image):
                source, tint = source
            if isinstance(source, bpy.types.Image):
                w, h = source.size
                px = np.array(source.pixels[:], dtype=np.float32).reshape(h, w, 4)
                rgb, a = px[..., :3], px[..., 3]
                # Byte images hold sRGB values; work in linear like the flat colours.
                rgb = np.where(rgb <= 0.04045, rgb / 12.92, np.power((rgb + 0.055) / 1.055, 2.4))
                if tint is not None:
                    lum = rgb @ np.array([0.2126, 0.7152, 0.0722], np.float32)
                    mask = a >= 0.5
                    mean = float(lum[mask].mean()) if mask.any() else float(lum.mean())
                    rgb = np.clip(lum / max(mean, 1e-4), 0, 2.5)[..., None] * np.array(lin(tint), np.float32)
                if (a < 0.5).any() and (a >= 0.5).any():
                    # Hair and eyebrow cards: fill the transparent texels with the mean opaque colour, so the
                    # opaque Unity material shows hair colour, not whatever the card holds there.
                    mean = rgb[a >= 0.5].mean(axis=0)
                    rgb = np.where((a < 0.5)[..., None], mean, rgb)
                ao = find_ao(source)
                if ao is not None:
                    rgb = rgb * (0.35 + 0.65 * ao[..., None])
                ys = (np.arange(inner) + 0.5) / inner * h
                xs = (np.arange(inner) + 0.5) / inner * w
                cell = rgb[np.clip(ys.astype(int), 0, h - 1)][:, np.clip(xs.astype(int), 0, w - 1)]
                # Box-average when shrinking a lot, to avoid aliasing: average the 2x2 neighbourhood too.
                if w > inner * 2:
                    step = max(1, int(w / inner / 2))
                    acc = np.zeros_like(cell)
                    for dy in range(-step, step + 1, step):
                        for dx in range(-step, step + 1, step):
                            acc += rgb[np.clip((ys + dy).astype(int), 0, h - 1)][:, np.clip((xs + dx).astype(int), 0, w - 1)]
                    cell = acc / 9.0
            else:
                cell = np.ones((inner, inner, 3), np.float32) * np.array(lin(source), np.float32)
            cell = np.pad(cell, ((PAD, PAD), (PAD, PAD), (0, 0)), mode="edge")
            gx, gy = index % self.grid, index // self.grid
            out[gy * s:(gy + 1) * s, gx * s:(gx + 1) * s, :3] = cell
            out[gy * s:(gy + 1) * s, gx * s:(gx + 1) * s, 3] = smooth
        rgb = np.clip(out[..., :3], 0, 1)
        out[..., :3] = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.power(rgb, 1 / 2.4) - 0.055)
        img = bpy.data.images.new("PeoplePalette", ATLAS, ATLAS, alpha=True, float_buffer=False)
        img.colorspace_settings.name = "sRGB"
        img.pixels.foreach_set(out.ravel())
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        return img


def find_ao(image):
    p = bpy.path.abspath(image.filepath)
    if "_diffuse" not in p:
        return None
    ao_path = p.replace("_diffuse", "_ao")
    if not os.path.exists(ao_path):
        return None
    ao = bpy.data.images.load(ao_path)
    ao.colorspace_settings.name = "Non-Color"
    w, h = ao.size
    px = np.array(ao.pixels[:], dtype=np.float32).reshape(h, w, 4)[..., 0]
    iw, ih = image.size
    if (w, h) != (iw, ih):
        ys = (np.arange(ih) + 0.5) / ih * h
        xs = (np.arange(iw) + 0.5) / iw * w
        px = px[ys.astype(int)][:, xs.astype(int)]
    return px


def smoothness(key):
    k = key.lower()
    if "umbrella" in k:
        return 0.62  # wet nylon
    if "eye" in k:
        return 0.7
    if "skin" in k or "lightskinned" in k or "darkskinned" in k or "young_" in k or "old_" in k or "middleage" in k:
        return 0.3
    if "shoes" in k:
        return 0.35
    if "hair" in k or "short" in k or "bob" in k or "ponytail" in k:
        return 0.25
    return 0.12


def register_parts(parts, atlas, tint=None):
    """Assigns every material of every part an atlas cell; returns per-part lists of cell indices per slot."""
    plan = []
    for ob in parts:
        slots = []
        if len(ob.data.materials) == 0:
            print(f"[people] {ob.name}: no material, flat grey")
            slots.append(atlas.cell_for("colour:0.35", (0.35, 0.35, 0.36), 0.12))
        for m in ob.data.materials:
            if m is not None and "flat_colour" in m:
                key = "umbrella:" + ",".join(f"{c:.3f}" for c in m["flat_colour"])
                slots.append(atlas.cell_for(key, tuple(m["flat_colour"]), smoothness("umbrella")))
                continue
            im = diffuse_image(m)
            if im is None:
                colour = (0.5, 0.5, 0.5)
                if m is not None and m.use_nodes:
                    for n in m.node_tree.nodes:
                        if n.type == "BSDF_PRINCIPLED":
                            c = n.inputs["Base Color"].default_value
                            colour = tuple(float(x) ** (1 / 2.2) for x in c[:3])
                key = "colour:" + ",".join(f"{c:.3f}" for c in colour)
                slots.append(atlas.cell_for(key, colour, 0.12))
                print(f"[people] {ob.name}: material {m.name if m else None} has no texture, flat {colour}")
            else:
                key = bpy.path.abspath(im.filepath) or im.name
                smooth = smoothness(os.path.basename(key))
                norm = key.replace("\\", "/").lower()
                if tint is not None and "/clothes/" in norm and "/shoes" not in norm:
                    slots.append(atlas.cell_for(key + "|" + ",".join(f"{c:.3f}" for c in tint), (im, tint), smooth))
                else:
                    slots.append(atlas.cell_for(key, im, smooth))
        plan.append(slots)
    return plan


def remap_uvs(parts, plan, atlas):
    """Moves every face's UVs into its material's cell; untextured parts collapse to the cell centre."""
    for ob, slots in zip(parts, plan):
        me = ob.data
        if not me.uv_layers:
            me.uv_layers.new(name="UVMap")
        uv = me.uv_layers.active.data
        for poly in me.polygons:
            idx = slots[poly.material_index] if poly.material_index < len(slots) else slots[0]
            u0, v0, u1, v1 = atlas.rect(idx)
            src = atlas.sources[idx][1]
            flat = not (isinstance(src, bpy.types.Image) or (isinstance(src, tuple) and isinstance(src[0], bpy.types.Image)))
            for li in poly.loop_indices:
                if flat:
                    uv[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
                else:
                    u, v = uv[li].uv
                    u = min(max(u - math.floor(u) if u > 1.0001 or u < -0.0001 else u, 0.0), 1.0)
                    v = min(max(v - math.floor(v) if v > 1.0001 or v < -0.0001 else v, 0.0), 1.0)
                    uv[li].uv = (u0 + u * (u1 - u0), v0 + v * (v1 - v0))
        # Keep only the active UV layer.
        active = me.uv_layers.active.name
        for layer in [l for l in me.uv_layers if l.name != active]:
            me.uv_layers.remove(layer)


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object
    ob.name = name
    ob.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return ob


def single_material(ob, material):
    ob.data.materials.clear()
    ob.data.materials.append(material)
    for p in ob.data.polygons:
        p.material_index = 0


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def decimate(ob, target):
    tris = tri_count(ob)
    if tris <= target:
        return
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    mod = ob.modifiers.new("Decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = target / tris
    mod.use_collapse_triangulate = True
    mod.delimit = {"UV"}
    bpy.ops.object.modifier_apply(modifier=mod.name)


def leg_split(ob):
    """Cuts the walker into body and legs by the rig weights; returns (body, legL, legR) with hips."""
    me = ob.data
    names = {g.index: g.name for g in ob.vertex_groups}
    left = np.zeros(len(me.vertices))
    right = np.zeros(len(me.vertices))
    for v in me.vertices:
        for g in v.groups:
            n = names.get(g.group, "")
            if n in LEFT_LEG:
                left[v.index] += g.weight
            elif n in RIGHT_LEG:
                right[v.index] += g.weight
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    side = []
    for f in bm.faces:
        idx = [v.index for v in f.verts]
        l, r = left[idx].mean(), right[idx].mean()
        side.append("L" if l > 0.5 and l >= r else ("R" if r > 0.5 else "B"))
    bm.free()
    pieces = {}
    for key in ("L", "R"):
        bpy.ops.object.select_all(action="DESELECT")
        dup = ob.copy()
        dup.data = ob.data.copy()
        bpy.context.scene.collection.objects.link(dup)
        bm = bmesh.new()
        bm.from_mesh(dup.data)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f, s in zip(bm.faces, side) if s != key], context="FACES")
        bm.to_mesh(dup.data)
        bm.free()
        pieces[key] = dup
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[f for f, s in zip(bm.faces, side) if s != "B"], context="FACES")
    bm.to_mesh(me)
    bm.free()
    return ob, pieces["L"], pieces["R"]


def set_origin(ob, point):
    ob.data.transform(Matrix.Translation(-Vector(point)))
    ob.location = Vector(point)


def export(ob, folder):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    path = os.path.join(folder, ob.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, use_custom_props=False)
    print(f"[people] {ob.name}: {tri_count(ob)} triangles -> {path}")


def main():
    clear()
    atlas = Atlas()
    built = []  # (name, list of parts, slot plan, hips)
    keep = []
    for i, (name, pheno, skin, hair, clothes, eyes, kind, brolly, tint) in enumerate(FIGURES):
        basemesh, arm = human(name, pheno, skin, hair, clothes, eyes)
        hand = pose(arm, kind)
        hips = None
        if name in WALKERS:
            hips = {sd: arm.pose.bones["thigh_" + sd].head.copy() for sd in ("l", "r")}
        parts = freeze(arm)
        if brolly is not None:
            parts.append(umbrella(hand, brolly))
        # Move this figure off to the side, so the scene can hold all of them; undone before export.
        plan = register_parts(parts, atlas, tint)
        # Remove the MPFB rig and source objects of this figure.
        for o in [o for o in bpy.data.objects if o.parent == arm] + [arm]:
            bpy.data.objects.remove(o, do_unlink=True)
        built.append((name, parts, plan, hips))
        print(f"[people] built {name}: {len(parts)} parts")
    atlas.layout()
    print(f"[people] atlas: {len(atlas.sources)} cells, grid {atlas.grid}, cell {atlas.size}px")
    atlas_img = atlas.write(os.path.join(OUT, "PeoplePalette.png"))

    material = bpy.data.materials.new("PeoplePalette")
    material.use_nodes = True
    tex = material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = atlas_img
    atlas_img.alpha_mode = "CHANNEL_PACKED"  # alpha is smoothness, not coverage
    bsdf = material.node_tree.nodes["Principled BSDF"]
    material.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.7

    meta = {"legs": []}
    finals = []
    for name, parts, plan, hips in built:
        remap_uvs(parts, plan, atlas)
        ob = join(parts, name)
        single_material(ob, material)
        bpy.ops.object.shade_smooth()
        if name in WALKERS:
            body, leg_l, leg_r = leg_split(ob)
            # thigh_l is the character's left leg; MakeHuman puts it at +X (the figure faces -Y).
            for leg, sd, label in ((leg_l, "l", name + "_LegL"), (leg_r, "r", name + "_LegR")):
                leg.name = label
                set_origin(leg, hips[sd])
                # Unity: x = -Blender x (the FBX import mirrors x; see bedroom_kit.py), y = Blender z, z = -Blender y.
                meta["legs"].append({"name": label, "hip": [-hips[sd].x, hips[sd].z, -hips[sd].y]})
            body.name = name + "_Body"
            pieces = [body, leg_l, leg_r]
            budget = FULL_TRIS if name == "Walker" else WALK_TRIS
            total = sum(tri_count(pc) for pc in pieces)
            for pc in pieces:
                decimate(pc, int(budget * tri_count(pc) / total))
                pc["walker"] = True
            finals += pieces
        else:
            finals.append(ob)
    for ob in finals:
        if "walker" not in ob:
            decimate(ob, FULL_TRIS)
        export(ob, OUT)
    # Reduced copies for the farther sidewalks (the walker is always close).
    for ob in finals:
        if "walker" in ob:
            continue
        lod = ob.copy()
        lod.data = ob.data.copy()
        bpy.context.scene.collection.objects.link(lod)
        decimate(lod, LOD1_TRIS)
        name = ob.name
        ob.name = name + "_full"
        lod.name = name
        export(lod, OUT_LOD1)
        bpy.data.objects.remove(lod, do_unlink=True)
        ob.name = name
    meta["triangles"] = {ob.name: tri_count(ob) for ob in finals}
    with open(os.path.join(OUT, "People.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)
    preview(finals, material)


def preview(objs, material):
    """Lines the figures up and renders them front-on and from above at an angle, for a visual check."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 2800, 900
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Overcast")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.7, 0.72, 0.75, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 2.0
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(40), 0, math.radians(-30))
    scene.collection.objects.link(sun)
    x = 0.0
    for ob in objs:
        if "_Leg" in ob.name:
            continue
        ob.location.x += x
        if ob.name.endswith("_Body"):
            prefix = ob.name[:-len("_Body")]
            for leg in objs:
                if leg.name.startswith(prefix + "_Leg"):
                    leg.location.x += x
        x += 0.9
    bpy.ops.mesh.primitive_plane_add(size=80, location=(x / 2, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new("Ground")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.2, 0.2, 0.21, 1)
    ground.data.materials.append(gm)
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 50
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    centre = Vector((x / 2 - 0.45, 0, 1.0))
    back = max(9.5, x * 1.25)
    for label, loc in (("front", (0, -back, 1.2)), ("above", (0, -back * 1.3, back * 1.1))):
        cam.location = centre + Vector(loc) - Vector((0, 0, 1.0 if label == "front" else 0))
        direction = centre - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, f"people_mpfb_{label}.png")
        bpy.ops.render.render(write_still=True)


main()
