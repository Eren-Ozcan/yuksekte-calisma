# Builds the trainee's work boots (the feet seen when looking down on the plank) in Blender, from code, and exports
# them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/boots.py -- <project root>
# Output: Assets/Models/Boots/Boot_Left.fbx, Boot_Right.fbx, Leg.fbx, Hips.fbx, Torso.fbx and a preview render in Logs/blender/boots_preview.png.
#
# A work boot (v2, audit 2026-12-09: v1 read as a dress shoe) is lofted from a footprint outline: a thick lugged
# rubber sole with a heel block, a matte leather upper whose top rises from a high domed toe box over the laced tongue
# to the ankle shaft, a rubber toe bumper, criss-cross laces. No subdivision (4,256 to 1,664 triangles per boot).
# Straight work trousers with a bunched hem (Leg) and the hips are built here too. Three material slots, in this
# order: 0 leather, 1 rubber sole, 2 cloth (cuff and laces); SiteGreyboxBuilder assigns the Unity materials.
# Units are metres; front is -Y in Blender, which is +Z in Unity. Origin: under the middle of the sole.
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "Boots")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
PREFIX = os.environ.get("BOOTS_PREFIX", "boots_preview")
os.makedirs(PREVIEW, exist_ok=True)

LENGTH = 0.30          # sole length
SOLE = 0.036           # sole thickness at the forefoot
HEEL_EXTRA = 0.012     # the heel block is this much thicker
N = 48                 # outline points (even)
RINGS = 7              # upper rings from the sole to the top edge
ACROSS = 6             # top surface steps from one side to the other


def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def half_width(u):
    """Half width of the footprint at u (0 toe tip, 1 heel)."""
    ball = 0.050
    waist = 0.040
    heel = 0.041
    if u < 0.3:
        return ball
    if u < 0.6:
        return ball + (waist - ball) * smooth(0.3, 0.6, u)
    return waist + (heel - waist) * smooth(0.6, 0.85, u)


def outline(scale=1.0):
    """Footprint points (x, y, u) around the sole, counter-clockwise seen from above, toe at -Y."""
    pts = []
    for i in range(N):
        th = 2.0 * math.pi * i / N
        c = math.cos(th)
        # Superellipse along the length: blunter toe and heel than an ellipse.
        y = -math.copysign(abs(c) ** 0.6, c) * LENGTH / 2.0
        u = (y + LENGTH / 2.0) / LENGTH
        sn = math.sin(th)
        # Superellipse across too: a wide, round safety toe cap instead of a point.
        x = math.copysign(abs(sn) ** 0.55, sn) * half_width(u)
        pts.append((x * scale, y * (1.0 + (scale - 1.0) * 0.5), u))
    return pts


def top_height(u):
    """Height of the upper's side edge: low over the toe box, rising over the instep to the ankle shaft."""
    return 0.088 + (0.18 - 0.088) * smooth(0.32, 0.62, u)


def dome(u):
    """How far the top surface bulges above its side edges."""
    return (0.030 * (1.0 - smooth(0.35, 0.62, u)) + 0.008) * smooth(0.0, 0.10, u)


def inset(u):
    """How much the side walls lean in towards the top: a lot round the toe box, little along the shaft."""
    return 0.12 * (1.0 - smooth(0.3, 0.6, u)) + 0.06


def material(name, colour, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*colour, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    return m


LEATHER = material("Leather", (0.22, 0.15, 0.09), 0.8)
RUBBER = material("Rubber", (0.03, 0.03, 0.03), 0.8)
CLOTH = material("Cloth", (0.06, 0.07, 0.10), 0.9)
JACKET = material("Jacket", (0.10, 0.11, 0.09), 0.9)


def new_object(name, bm, mats, subdivide=0):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for m in mats:
        obj.data.materials.append(m)
    if subdivide:
        mod = obj.modifiers.new("Subdivision", "SUBSURF")
        mod.levels = subdivide
        mod.render_levels = subdivide
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj


def ring_loft(bm, rings, close_bottom=False):
    """Quads between consecutive rings of equal length; returns the vertex rings."""
    vrings = [[bm.verts.new(p) for p in ring] for ring in rings]
    for a, b in zip(vrings, vrings[1:]):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if close_bottom:
        bm.faces.new(list(reversed(vrings[0])))
    return vrings


def build_sole():
    bm = bmesh.new()
    big = outline(1.06)
    heel = lambda u: HEEL_EXTRA * smooth(0.62, 0.70, u)
    lug = lambda i: 1.0 if i % 2 == 0 else 0.975          # notched side: reads as a lugged work sole
    rings = [
        [(x * 0.97, y * 0.985, 0.0) for x, y, u in big],
        [(x * lug(i), y * (1.0 + (lug(i) - 1.0) * 0.3), 0.010) for i, (x, y, u) in enumerate(big)],
        [(x * lug(i), y * (1.0 + (lug(i) - 1.0) * 0.3), 0.016 + heel(u)) for i, (x, y, u) in enumerate(big)],
        [(x, y, 0.020 + heel(u)) for x, y, u in big],
        [(x, y, SOLE - 0.004 + heel(u)) for x, y, u in big],
        [(x * 0.99, y * 0.995, SOLE + heel(u)) for x, y, u in big],
    ]
    vr = ring_loft(bm, rings, close_bottom=True)
    bm.faces.new(vr[-1])
    # Heel block: the back third is a little thicker (a separate heel under the shaft).
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return new_object("Sole", bm, [RUBBER])


def build_upper():
    bm = bmesh.new()
    base = outline(1.0)
    rings = []
    for k in range(RINGS + 1):
        t = k / RINGS
        ring = []
        for x, y, u in base:
            s = 1.0 - inset(u) * t * t
            z0 = SOLE + HEEL_EXTRA * smooth(0.62, 0.70, u)
            z = z0 + t * (top_height(u) - z0)
            ring.append((x * s, y, z))
        rings.append(ring)
    vr = ring_loft(bm, rings)
    top = vr[-1]
    # Top surface: a grid from the right side edge to the left side edge, domed in the middle. Outline point i and
    # N - i sit at the same y on opposite sides; the toe and heel tips (0 and N/2) close the grid's two ends.
    half = N // 2
    rows = []
    for i in range(1, half):
        a = top[i]
        b = top[N - i]
        u = (a.co.y + LENGTH / 2.0) / LENGTH
        row = [a]
        for s in range(1, ACROSS):
            f = s / ACROSS
            p = a.co.lerp(b.co, f)
            p.z += dome(u) * math.sin(math.pi * f)
            row.append(bm.verts.new(p))
        row.append(b)
        rows.append(row)
    for r0, r1 in zip(rows, rows[1:]):
        for s in range(ACROSS):
            bm.faces.new((r0[s], r1[s], r1[s + 1], r0[s + 1]))
    # Ends: fans to the tip vertices.
    for tip, row in ((top[0], rows[0]), (top[half], rows[-1])):
        for s in range(ACROSS):
            bm.faces.new((tip, row[s], row[s + 1]) if tip is top[half] else (tip, row[s + 1], row[s]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = new_object("Upper", bm, [LEATHER, RUBBER])
    # Rubber toe bumper: the lower front of the toe box, as on safety boots.
    # The ring loft made its faces first, band by band (N faces each): the lowest two bands round the toe.
    for band in range(2):
        for i in range(N):
            u = (base[i][2] + base[(i + 1) % N][2]) / 2.0
            if u < 0.20 - 0.04 * band:
                obj.data.polygons[band * N + i].material_index = 1
    return obj


def surface_z(obj, x, y):
    """Height of the upper's top at (x, y), by a ray from above."""
    hit, loc, _, _ = obj.ray_cast(Vector((x, y, 1.0)), Vector((0.0, 0.0, -1.0)))
    return loc.z if hit else top_height((y + LENGTH / 2.0) / LENGTH)


def build_laces(upper):
    bm = bmesh.new()
    # Laces: thin bars across the tongue, from the instep up towards the shaft.
    for k in range(6):
        y = -0.050 + k * 0.020
        z = surface_z(upper, 0.0, y)
        for a in (0.45, -0.45):
            bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.LocRotScale(
                Vector((0.0, y, z + 0.002)), Matrix.Rotation(a, 3, "Z").to_quaternion(), Vector((0.036, 0.004, 0.004))))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return new_object("Cloth", bm, [CLOTH])


LEG_BOTTOM = 0.13      # trouser hem height over the boot shaft, above the sole bottom
HIP_JOINT_X = 0.10     # leg top centres, left and right of the hips' centre


def build_leg():
    """A trouser leg along +Z from 0 (the hem over the boot shaft) to 1 (hip joint); Unity stretches it to fit.
    v2 (2026-12-10, user: the legs looked like pipes once they stood upright): a shaped leg instead of a near-even
    tube. Front is -y. The hem is wide and breaks over the boot; the shin is narrow with the calf behind it; the knee
    stands forward; the thigh widens to the hip. Each section has its own front and back depth."""
    bm = bmesh.new()
    # (height 0..1, half width x, front depth, back depth, forward shift; front is -y). The leg is about 0.8 m long,
    # so 0.1 is 8 cm.
    sections = [(0.00, 0.072, 0.078, 0.080, 0.000),   # hem, resting on the boot
                (0.035, 0.069, 0.074, 0.075, -0.004),  # the break: a soft fold in front
                (0.08, 0.060, 0.058, 0.066, 0.000),   # ankle
                (0.18, 0.055, 0.052, 0.066, 0.000),   # lower shin, the calf starts behind
                (0.30, 0.059, 0.054, 0.080, 0.000),   # calf
                (0.42, 0.057, 0.058, 0.066, -0.002),  # below the knee
                (0.50, 0.061, 0.070, 0.058, -0.006),  # knee, standing forward
                (0.58, 0.060, 0.063, 0.062, -0.003),  # above the knee
                (0.75, 0.064, 0.068, 0.068, 0.000),   # thigh
                (0.90, 0.068, 0.070, 0.070, 0.004),
                (1.00, 0.068, 0.066, 0.068, 0.006)]   # hip joint, inside the hips: no wider than the hips seen from above
    n = 24
    rings = []
    for h, rx, rf, rb, dy in sections:
        ring = []
        for i in range(n):
            th = 2.0 * math.pi * i / n
            c, s_ = math.cos(th), math.sin(th)
            depth = rb if c > 0 else rf
            # Cloth: a few soft folds near the hem, fading out by the shin.
            fold = 1.0 + 0.035 * max(0.0, 1.0 - h / 0.12) * math.sin(5 * th + 0.7)
            ring.append((s_ * rx * fold, dy + c * depth * fold, h))
        rings.append(ring)
    vr = ring_loft(bm, rings, close_bottom=True)
    bm.faces.new(vr[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = new_object("Leg", bm, [CLOTH])
    return obj


def build_hips():
    """Trouser seat and belt over the two hip joints; origin at the joints' height, centred; front is -y.
    v2 (2026-12-10, user: the body looked cut off from the legs): a subdivided box shrank to a ball narrower than the
    legs, so the leg tops stuck out of it. Now a lofted seat as wide as both thighs, from the crotch up to the belt,
    with the leg tops buried inside it; the belt is a band around its top, under the jacket's hem."""
    def squircle(rx, ry, dy, h, n=24, k=0.45):
        ring = []
        for i in range(n):
            th = 2.0 * math.pi * i / n
            c, s_ = math.cos(th), math.sin(th)
            ring.append((math.copysign(abs(s_) ** (1 - k), s_) * rx, dy + math.copysign(abs(c) ** (1 - k), c) * ry, h))
        return ring
    bm = bmesh.new()
    # (height over the hip joints, half width, half depth, forward shift): crotch, upper thighs, hip joints, waist.
    # The seat is no deeper in front than the thigh tops (it bulged past them like a ball and hid the legs), and the
    # crotch is high, so looking down the two thighs come out of it.
    # Its top and the belt fit just inside the jacket's hem (the seat used to bulge out on both sides under it).
    sections = [(-0.07, 0.110, 0.060, 0.012), (-0.04, 0.150, 0.066, 0.010), (0.00, 0.162, 0.070, 0.010),
                (0.05, 0.162, 0.072, 0.010), (0.10, 0.156, 0.066, 0.012), (0.13, 0.152, 0.062, 0.012)]
    vr = ring_loft(bm, [squircle(*sec[1:], sec[0]) for sec in sections], close_bottom=True)
    bm.faces.new(vr[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    hips = new_object("HipsCloth", bm, [CLOTH], subdivide=1)
    bm = bmesh.new()
    vr = ring_loft(bm, [squircle(0.158, 0.069, 0.012, 0.095), squircle(0.158, 0.069, 0.012, 0.140)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    belt = new_object("Belt", bm, [LEATHER])
    bpy.ops.object.select_all(action="DESELECT")
    hips.select_set(True)
    belt.select_set(True)
    bpy.context.view_layer.objects.active = hips
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = obj.data.name = "Hips"
    return obj


def build_torso():
    """Work jacket from inside the belt up to the chest, with a small belly (user feedback 2026-12-10: looking down
    showed only the top of the hips). Origin at the hip joints' height, like the hips; FeetStandIn stretches it so its
    top stays below the eyes."""
    bm = bmesh.new()
    # (height over the hip joints, half width x, half depth y, forward shift y; front is -y): inside the belt, just
    # above it, belly, lower chest, chest, top. The belly reaches about 0.09 ahead of the hips' centre, still behind
    # the eyes, so looking straight down shows its curve at the bottom of the view and the boots past it.
    # v2 (2026-12-10): slimmer, the chest leaning back, so the boots on the plank stay in view when looking down.
    # v3 (2026-12-10, user: the belly covered the boots while stepping): flat in front, set back; the front reaches
    # only about 0.05 ahead of the hips' centre (was 0.09).
    sections = [(0.12, 0.160, 0.068, 0.012), (0.155, 0.162, 0.066, 0.016), (0.22, 0.164, 0.065, 0.018),
                (0.29, 0.166, 0.065, 0.021), (0.37, 0.168, 0.065, 0.027), (0.45, 0.168, 0.062, 0.036),
                (0.50, 0.145, 0.050, 0.044)]
    rings = []
    for h, rx, ry, dy in sections:
        ring = []
        for i in range(20):
            th = 2.0 * math.pi * i / 20
            # A squarer section than an ellipse: a torso is flat in front and behind.
            c, s_ = math.cos(th), math.sin(th)
            k = 0.35
            ring.append((math.copysign(abs(s_) ** (1 - k), s_) * rx, dy + math.copysign(abs(c) ** (1 - k), c) * ry, h))
        rings.append(ring)
    vr = ring_loft(bm, rings, close_bottom=True)
    bm.faces.new(vr[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = new_object("Torso", bm, [JACKET], subdivide=1)
    return obj


def build_boot(side):
    bpy.ops.object.select_all(action="DESELECT")
    sole = build_sole()
    upper = build_upper()
    cloth = build_laces(upper)
    # One object, three material slots in a fixed order: leather, rubber, cloth.
    for obj in (sole, upper, cloth):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = upper
    bpy.ops.object.join()
    boot = bpy.context.view_layer.objects.active
    order = {"Leather": 0, "Rubber": 1, "Cloth": 2}
    slots = [s.material.name.split(".")[0] for s in boot.material_slots]
    mapping = [order[name] for name in slots]
    for p in boot.data.polygons:
        p.material_index = mapping[p.material_index]
    while len(boot.data.materials) < 3:
        boot.data.materials.append(None)
    for i, m in enumerate((LEATHER, RUBBER, CLOTH)):
        boot.material_slots[i].material = m
    if side == "Left":
        # Mirror across x; the footprint is symmetric, the mirror keeps the lacing and cuff centred.
        boot.scale.x = -1.0
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")
    boot.name = f"Boot_{side}"
    boot.data.name = f"Boot_{side}"
    return boot


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"[Boots] {obj.name}: {tris} triangles -> {path}")


def preview(objects):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 900
    scene.render.resolution_y = 700
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.5, 0.52, 1.0)
    scene.world = world
    # A wet plank under the boots.
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, 0.0, -0.04))
    plank = bpy.context.active_object
    plank.scale = (0.4, 1.2, 0.08)
    plank.data.materials.append(material("Plank", (0.25, 0.16, 0.09), 0.5))
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.0
    sun.rotation_euler = (0.6, 0.2, 0.8)
    bpy.context.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    shots = {PREFIX + "_down.png": ((0.0, -0.12, 1.65), (0.0, -0.30, 0.0)),
             PREFIX + "_side.png": ((0.75, -0.55, 0.35), (0.0, 0.0, 0.08)),
             PREFIX + "_look.png": ((0.0, -0.25, 1.65), (0.0, -0.55, 0.0)),
             PREFIX + "_straight_down.png": ((0.0, -0.12, 1.65), (0.0, -0.13, 0.0))}
    for name, (eye, target) in shots.items():
        cam.location = eye
        direction = Vector(target) - Vector(eye)
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, name)
        bpy.ops.render.render(write_still=True)


def main():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    right = build_boot("Right")
    left = build_boot("Left")
    leg = build_leg()
    hips = build_hips()
    torso = build_torso()
    for obj in (right, left, leg, hips, torso):
        export(obj)
    # Preview as the trainee sees them, in the FeetStandIn frame (Blender y = -Unity z): boots 0.02 ahead of the
    # root, eyes 0.12 ahead, hips centred 0.04 behind the root, leg tops 0.02 behind, hips at 0.92.
    right.location = (0.11, -0.02, 0.0)
    left.location = (-0.11, -0.02, 0.0)
    hip_z = 0.92
    hips.location = (0.0, 0.04, hip_z)
    torso.location = (0.0, 0.04, hip_z)
    for i, x in enumerate((0.11, -0.11)):
        copy = leg if i == 0 else leg.copy()
        if i:
            copy.data = leg.data.copy()
            bpy.context.collection.objects.link(copy)
        bottom = Vector((x, -0.02 + LENGTH * 0.30, LEG_BOTTOM))
        top = Vector((math.copysign(HIP_JOINT_X, x), 0.02, hip_z))
        d = top - bottom
        copy.location = bottom
        copy.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
        copy.scale = (1.0, 1.0, d.length)
    preview([left, right])


main()
