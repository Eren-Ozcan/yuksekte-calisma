# SUPERSEDED by people_mpfb.py (the user rejected these code-built mannequins, 2026-12-07). Running this would
# overwrite the MPFB figures in Assets/Models/People; kept only for reference.
# Builds the people of the Working at Height scene in Blender, from code, and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/people.py -- <project root>
# Output: Assets/Models/People/<name>.fbx, PeoplePalette.png, and Logs/blender/people_preview.png.
#
# Bodies are grown from a stick skeleton with Blender's Skin modifier and smoothed once, so they read as people from the
# plank (6-20 m away, in the rain) at a few thousand triangles. Each body part (head, hair, coat, trousers, shoes, hands,
# umbrella) is its own chain with one palette colour; the parts are joined into one mesh per figure. Same palette
# scheme as vehicles.py: UVs at palette cell centres, palette alpha is smoothness.
#
# The walker (the pedestrian with the red umbrella who crosses under the plank) is three meshes: body, left leg and
# right leg, the legs with their origin at the hip so Unity can swing them. Standing figures are one mesh each.
# Units are metres, feet on the ground at the origin, facing -Y in Blender (+Z in Unity).
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "People")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)

CELL = 8
COLS, ROWS = 8, 2
PALETTE = {
    "skin_light": ((0.80, 0.63, 0.52), 0.25),
    "skin_mid": ((0.66, 0.48, 0.36), 0.25),
    "hair_dark": ((0.08, 0.06, 0.05), 0.3),
    "hair_brown": ((0.25, 0.16, 0.1), 0.3),
    "hair_grey": ((0.55, 0.55, 0.55), 0.3),
    "coat_navy": ((0.1, 0.13, 0.22), 0.35),     # wet coats shine a little
    "coat_brown": ((0.3, 0.2, 0.13), 0.35),
    "coat_black": ((0.05, 0.05, 0.06), 0.4),
    "coat_beige": ((0.62, 0.55, 0.42), 0.3),
    "coat_red": ((0.55, 0.1, 0.1), 0.35),
    "coat_green": ((0.18, 0.26, 0.2), 0.35),
    "jeans": ((0.14, 0.2, 0.32), 0.2),
    "trousers": ((0.1, 0.1, 0.11), 0.2),
    "shoes": ((0.04, 0.035, 0.03), 0.5),
    "umbrella": ((0.62, 0.05, 0.05), 0.6),
    "metal": ((0.4, 0.4, 0.42), 0.6),
}
NAMES = list(PALETTE.keys())


def cell_uv(name):
    i = NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


def write_palette():
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("PeoplePalette", w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for i, name in enumerate(NAMES):
        (r, g, b), a = PALETTE[name]
        cx, cy = i % COLS, i // COLS
        for y in range(CELL):
            for x in range(CELL):
                yy = (ROWS - 1 - cy) * CELL + y
                k = (yy * w + cx * CELL + x) * 4
                px[k:k + 4] = [r, g, b, a]
    img.pixels = px
    img.filepath_raw = os.path.join(OUT, "PeoplePalette.png")
    img.file_format = "PNG"
    img.save()
    return img


def chain(name, points, part, subdiv=1):
    """A skinned tube through points [(x, y, z, rx, ry), ...]; returns a mesh object with the part's UVs applied."""
    mesh = bpy.data.meshes.new(name)
    verts = [p[:3] for p in points]
    edges = [(i, i + 1) for i in range(len(points) - 1)]
    mesh.from_pydata(verts, edges, [])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    skin = obj.modifiers.new("Skin", "SKIN")
    skin.use_smooth_shade = True
    sv = mesh.skin_vertices[0].data
    for i, p in enumerate(points):
        sv[i].radius = (p[3], p[4])
        sv[i].use_root = i == 0
    if subdiv:
        sub = obj.modifiers.new("Sub", "SUBSURF")
        sub.levels = subdiv
        sub.render_levels = subdiv
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    for m in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
    obj.select_set(False)
    paint(obj, part)
    return obj


def paint(obj, part):
    me = obj.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    u, v = cell_uv(part)
    for loop in me.uv_layers[0].data:
        loop.uv = (u, v)


def ellipsoid(name, centre, radii, part, rings=8, segs=10):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2])) + Vector(centre)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    for p in me.polygons:
        p.use_smooth = True
    paint(obj, part)
    return obj


def umbrella(hand):
    """Red umbrella: stick from the hand up, an eight-rib canopy with scalloped edge."""
    parts = []
    top = Vector(hand) + Vector((0, 0, 0.72))
    parts.append(chain("Stick", [(*hand, 0.012, 0.012), (*top, 0.012, 0.012)], "metal", subdiv=0))
    bm = bmesh.new()
    ribs, r, drop = 8, 0.52, 0.22
    apex = bm.verts.new(top + Vector((0, 0, 0.04)))
    rim, mid = [], []
    for i in range(ribs * 2):
        a = 2 * math.pi * i / (ribs * 2)
        rr = r if i % 2 == 0 else r * 0.93
        rim.append(bm.verts.new(top + Vector((rr * math.cos(a), rr * math.sin(a), -drop if i % 2 == 0 else -drop * 0.8))))
        mid.append(bm.verts.new(top + Vector((rr * 0.55 * math.cos(a), rr * 0.55 * math.sin(a), -drop * 0.25))))
    n = ribs * 2
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new([apex, mid[i], mid[j]])
        bm.faces.new([mid[i], rim[i], rim[j], mid[j]])
    # Underside: same faces reversed, so the canopy reads from below too (seen from the plank it is from above).
    dup = bmesh.ops.duplicate(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces))
    bmesh.ops.reverse_faces(bm, faces=[g for g in dup["geom"] if isinstance(g, bmesh.types.BMFace)])
    me = bpy.data.meshes.new("Canopy")
    bm.to_mesh(me)
    bm.free()
    can = bpy.data.objects.new("Canopy", me)
    bpy.context.scene.collection.objects.link(can)
    paint(can, "umbrella")
    parts.append(can)
    return parts


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()
    return o


def leg(side, coat_len_z, trouser, x0=0.1, hip_z=0.92, origin_at_hip=False, stride=0.0):
    """One leg: trouser tube from the hip to the ankle, a shoe. stride tilts the leg forward (+) or back (-)."""
    ox, oz = (side * x0, hip_z) if origin_at_hip else (0.0, 0.0)
    knee = (side * (x0 + 0.01), -0.02 - stride * 0.4, 0.5)
    ankle = (side * (x0 + 0.01), 0.0 - stride * 0.85, 0.09)
    pts = [(side * x0, 0.0, hip_z, 0.085, 0.09), (*knee, 0.062, 0.066), (*ankle, 0.045, 0.048)]
    pts = [(p[0] - ox, p[1], p[2] - oz, p[3], p[4]) for p in pts]
    tube = chain("Leg", pts, trouser)
    a = Vector(ankle) - Vector((ox, 0, oz))
    shoe = chain("Shoe", [(a.x, a.y + 0.05, a.z - 0.04, 0.045, 0.05), (a.x, a.y - 0.12, a.z - 0.06, 0.045, 0.03)], "shoes")
    return [tube, shoe]


def upper_body(coat, skin, hair, pose, long_coat=False, long_hair=False):
    """Torso, coat skirt, neck, head, hair, arms and hands. pose: 'down', 'phone', 'umbrella', 'pockets'."""
    parts = []
    hem = 0.55 if long_coat else 0.72
    parts.append(chain("Coat", [
        (0, 0, hem, 0.19, 0.13), (0, 0, 0.95, 0.18, 0.12), (0, 0, 1.12, 0.16, 0.11),
        (0, 0, 1.3, 0.19, 0.12), (0, 0, 1.4, 0.17, 0.1)], coat))
    # Shoulders across, so the arms hang from a frame and not from a tube; a collar hides the neck's base.
    parts.append(chain("Shoulders", [(-0.19, 0.01, 1.39, 0.075, 0.075), (0, 0.01, 1.42, 0.1, 0.09), (0.19, 0.01, 1.39, 0.075, 0.075)], coat))
    parts.append(chain("Collar", [(0, 0.005, 1.43, 0.075, 0.07), (0, 0.005, 1.49, 0.065, 0.06)], coat, subdiv=1))
    parts.append(chain("Neck", [(0, 0.005, 1.47, 0.045, 0.045), (0, 0.005, 1.56, 0.042, 0.042)], skin))
    parts.append(ellipsoid("Head", (0, -0.01, 1.64), (0.085, 0.1, 0.115), skin))
    parts.append(ellipsoid("Hair", (0, 0.015, 1.68), (0.092, 0.1, 0.095), hair))
    if long_hair:
        parts.append(chain("HairBack", [(0, 0.06, 1.68, 0.09, 0.05), (0, 0.07, 1.45, 0.1, 0.04)], hair))

    def arm(side, elbow, wrist):
        sh = (side * 0.2, 0, 1.4)
        parts.append(chain("Arm", [(*sh, 0.06, 0.06), (*elbow, 0.05, 0.05), (*wrist, 0.042, 0.042)], coat))
        parts.append(ellipsoid("Hand", wrist, (0.035, 0.03, 0.05), skin, rings=5, segs=6))

    hand_r = None
    if pose == "umbrella":
        arm(-1, (-0.25, 0.0, 1.13), (-0.27, 0.02, 0.88))
        hand_r = (0.1, -0.24, 1.28)
        arm(1, (0.24, -0.14, 1.15), hand_r)
    elif pose == "phone":
        arm(-1, (-0.25, 0.0, 1.13), (-0.27, 0.02, 0.88))
        arm(1, (0.23, -0.12, 1.3), (0.11, -0.03, 1.6))
    elif pose == "pockets":
        for s in (-1, 1):
            arm(s, (s * 0.26, 0.04, 1.14), (s * 0.18, -0.05, 0.98))
    else:
        for s in (-1, 1):
            arm(s, (s * 0.25, 0.0, 1.13), (s * 0.27, 0.02, 0.88))
    return parts, hand_r


def standing(name, coat, trouser, skin, hair, pose, long_coat=False, long_hair=False, umbrella_on=False):
    parts, hand = upper_body(coat, skin, hair, "umbrella" if umbrella_on else pose, long_coat, long_hair)
    for s in (-1, 1):
        parts += leg(s, 0, trouser)
    if umbrella_on:
        parts += umbrella(hand)
    return join(parts, name)


def walker():
    """The pedestrian under the plank: body with the umbrella, and two legs with their origin at the hip."""
    parts, hand = upper_body("coat_navy", "skin_light", "hair_dark", "umbrella")
    parts += umbrella(hand)
    body = join(parts, "Walker_Body")
    legs = []
    for s, name in ((-1, "Walker_LegL"), (1, "Walker_LegR")):
        legs.append(join(leg(s, 0, "trousers", origin_at_hip=True), name))
    return body, legs


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    print(f"[People] {obj.name}: {len(obj.data.polygons)} triangles -> {path}")


def preview(objs, palette_img):
    scene = bpy.context.scene
    mat = bpy.data.materials.new("PeoplePreview")
    mat.use_nodes = True
    nt = mat.node_tree
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = palette_img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
    x = 0.0
    for o in objs:
        if not o.data.materials:
            o.data.materials.append(mat)
        o.location.x += x
        x += 0.9
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=30)
    gm = bpy.data.meshes.new("Ground")
    gb.to_mesh(gm)
    gb.free()
    scene.collection.objects.link(bpy.data.objects.new("Ground", gm))
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 2.5
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(45), 0, math.radians(20))
    scene.collection.objects.link(so)
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.52, 0.56, 1)
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    cam.lens = 50
    co = bpy.data.objects.new("Cam", cam)
    centre = Vector(((x - 0.9) / 2, 0, 0.9))
    co.location = centre + Vector((0, -7.5, 2.2))
    co.rotation_euler = (centre - co.location).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(co)
    scene.camera = co
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1800, 800
    scene.render.filepath = os.path.join(PREVIEW, "people_preview.png")
    bpy.ops.render.render(write_still=True)
    print("[People] Preview:", scene.render.filepath)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    figures = [
        standing("Man_Standing_Brown", "coat_brown", "trousers", "skin_mid", "hair_grey", "pockets"),
        standing("Man_Phone_Black", "coat_black", "jeans", "skin_light", "hair_dark", "phone"),
        standing("Woman_Umbrella_Beige", "coat_beige", "trousers", "skin_light", "hair_brown", "down", long_coat=True,
                 long_hair=True, umbrella_on=True),
        standing("Woman_Standing_Red", "coat_red", "jeans", "skin_mid", "hair_dark", "pockets", long_coat=True, long_hair=True),
        standing("Man_Standing_Green", "coat_green", "jeans", "skin_mid", "hair_dark", "down"),
        standing("Shopkeeper", "coat_navy", "trousers", "skin_mid", "hair_dark", "pockets"),
    ]
    body, legs = walker()
    for o in figures + [body] + legs:
        export(o)
    for l in legs:
        l.location = (l.location.x + (-0.1 if "LegL" in l.name else 0.1), 0, 0.92)
    preview(figures + [body] + legs, palette)


main()
