# Fixed review renders for vehicle FBX files, so every version is judged from the same cameras and light.
# Run: blender -b --factory-startup --python Tools/Blender/vehicle_review.py -- <project root>
#          --fbx <a.fbx> [--fbx <b.fbx> ...] --palette <palette.png> [--palette <palette_b.png> ...] --out <file.png>
# One row per FBX (top to bottom in argument order), one column per view:
#   side (orthographic), front (orthographic), top (orthographic), front 3/4 close, rear 3/4 close,
#   plank (eye 10.6 m above the road, 20 m away horizontally, at about Quest 2 pixel density: 20 px per degree).
# A palette is given per FBX (the last one repeats). Alpha in the palette is smoothness, as in Unity.
# The orthographic views have a 0.5 m grid on the ground plane and the same scale for every row, so the rows can be
# compared directly. Measured dimensions (length, width, height, triangles) are printed per model and written in a
# side-car text file next to the output image.
#
# Options (added 2026-12-18; without them the output is as before):
#   --headset        shade as the headset does instead of Eevee with a sky world: an emission graph that copies
#                    WorkingAtHeight/Simple Lit Vertigo on a vehicle material (URP UniversalFragmentBlinnPhong):
#                    albedo x (Trilight ambient by normal + main light x N.L) + light x spec 0.35 x
#                    pow(N.H, exp2(10 x alpha + 1)). No environment reflection, no AO beyond the texture, no cast
#                    shadow (moving cars get none), a soft dark blob under the car (CarShadow). Values from
#                    SiteGreyboxBuilder.SetupEnvironment, converted to linear (the project is in linear colour space),
#                    no tonemapping (the URP renderer has no post-processing): Standard view transform.
#   --direct <k>     scale of the main light in the headset view (default 0.35, calibrated: see HEADSET_DIRECT).
#   --views a,b,...  views to render, by name (default: side,front,top,front34,rear34,plank). Extra views:
#                    down (plank eye straight above, 2 m off), plank10 / plank20 / plank40 (eye 10.6 m up, that far
#                    away horizontally, Quest 2 density), kiri_front / kiri_steep / kiri_rear (about the angles of the
#                    reference screenshots in docs/references/vehicle_reference_gap_2026-12-18.md).
#                    steep65 / steep55 / steep47: eye 10.6 m up, 5 / 7.5 / 10 m away horizontally (about 65 / 55 / 47
#                    degrees down at 11.7-14.6 m, the trainee on the plank looking down at the street; Quest 2
#                    density), steep55r the same from the rear; street_f34 / street_r34: front / rear 3/4 at 8 m, eye
#                    1.6 m (50 mm lens); nose_close / tail_close / wheel_close: close-ups for defect checks.
#   --measure        print and write silhouette numbers measured on each mesh and its texture (see measure()).
#   --tile WxH       tile size in pixels (default 560x380); the plank and steep views keep 20 px per degree.
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0]


def values(flag):
    return [ARGS[i + 1] for i, a in enumerate(ARGS) if a == flag]


FBX = values("--fbx")
PALETTES = values("--palette")
OUT = values("--out")[0]
HEADSET = "--headset" in ARGS
VIEWS = values("--views")[0].split(",") if values("--views") else ["side", "front", "top", "front34", "rear34", "plank"]
TW, TH = (int(v) for v in values("--tile")[0].split("x")) if values("--tile") else (560, 380)
ORTHO_SCALE = 6.2  # metres across a side or top tile: fits a 4.7 m car with room; trucks use their own scale


def srgb_lin(c):
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)


# Headset lighting (SiteGreyboxBuilder.SetupEnvironment; colours are sRGB there, linear here). Moving cars take their
# ambient from light probes baked from this Trilight ambient; the probes also hold bounce and occlusion that this view
# does not have, so it is a model of the headset, checked against Logs/snapshots/19_car_close.png (see PROGRESS.md).
HEADSET_SKY = srgb_lin((0.62, 0.65, 0.70))
HEADSET_EQUATOR = srgb_lin((0.50, 0.52, 0.54))
HEADSET_GROUND = srgb_lin((0.28, 0.28, 0.27))
# Main light scale, calibrated on the v7 silver sedan in Logs/snapshots/19_car_close.png (texture texels against screen
# pixels): faces up are lit about 0.5-0.57 there, the shaded side about 0.3. Trilight plus the full light (0.59) would
# give 0.86 and 0.23-0.57, so the probes plus light on moving cars act like the ambient plus about a third of the light.
HEADSET_DIRECT = float(values("--direct")[0]) if values("--direct") else 0.35
HEADSET_LIGHT = tuple(c * 0.75 * HEADSET_DIRECT for c in srgb_lin((0.90, 0.90, 0.92)))  # URP: linear colour x intensity
HEADSET_SPEC = srgb_lin((0.35, 0.35, 0.35))                     # VehicleKit: _SpecColor 0.35, smoothness = albedo alpha
# OvercastLight: Euler(55, 30, 0), i.e. 55 degrees above the horizon. Its azimuth relative to a car depends on the
# car's heading; here it comes from the front left, so the front 3/4 view sees lit sides and the rear 3/4 the shade.
_el, _az = math.radians(55), math.radians(-150)
HEADSET_L = (math.cos(_el) * math.sin(_az), math.cos(_el) * math.cos(_az), math.sin(_el))
GROUND_ALBEDO = 0.06                                            # asphalt, linear (19_car_close: about 49/255 lit)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.eevee.taa_render_samples = 32
scene.render.resolution_x, scene.render.resolution_y = TW, TH
_vt = [i.identifier for i in scene.view_settings.bl_rna.properties["view_transform"].enum_items]
if HEADSET:
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
else:
    scene.view_settings.view_transform = "AgX" if "AgX" in _vt else "Filmic"

# Overcast morning with a little sun, like the scene: a sky gradient gives glass and paint something to reflect.
world = bpy.data.worlds.new("Review")
world.use_nodes = True
nt = world.node_tree
bg = next(n for n in nt.nodes if n.type == "BACKGROUND")
geo = nt.nodes.new("ShaderNodeTexCoord")
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
ramp = nt.nodes.new("ShaderNodeValToRGB")
half = nt.nodes.new("ShaderNodeMath")  # view direction z in -1..1 mapped to 0..1
half.operation = "MULTIPLY_ADD"
half.inputs[1].default_value = 0.5
half.inputs[2].default_value = 0.5
nt.links.new(geo.outputs["Generated"], sep.inputs[0])
nt.links.new(sep.outputs["Z"], half.inputs[0])
nt.links.new(half.outputs[0], ramp.inputs[0])
ramp.color_ramp.elements[0].position = 0.0
ramp.color_ramp.elements[0].color = (0.30, 0.31, 0.32, 1)   # ground bounce below the horizon
ramp.color_ramp.elements[1].position = 1.0
ramp.color_ramp.elements[1].color = (0.80, 0.84, 0.90, 1)   # bright overcast zenith
mid = ramp.color_ramp.elements.new(0.5)
mid.color = (0.62, 0.65, 0.70, 1)
nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
bg.inputs["Strength"].default_value = 1.0
scene.world = world

sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy = 1.6
sun.data.angle = math.radians(8)
sun.rotation_euler = (math.radians(45), 0, math.radians(35))
scene.collection.objects.link(sun)

# Ground with a 0.5 m grid (wet asphalt grey).
gm = bpy.data.materials.new("Ground")
gm.use_nodes = True
gn = gm.node_tree
gb = next(n for n in gn.nodes if n.type == "BSDF_PRINCIPLED")
tc = gn.nodes.new("ShaderNodeTexCoord")
mp = gn.nodes.new("ShaderNodeMapping")
mp.inputs["Scale"].default_value = (2, 2, 2)
chk = gn.nodes.new("ShaderNodeTexBrick")
chk.inputs["Color1"].default_value = (0.11, 0.11, 0.115, 1)
chk.inputs["Color2"].default_value = (0.11, 0.11, 0.115, 1)
chk.inputs["Mortar"].default_value = (0.2, 0.2, 0.21, 1)
chk.inputs["Mortar Size"].default_value = 0.01
chk.offset = 0.0
chk.inputs["Brick Width"].default_value = 1.0
chk.inputs["Row Height"].default_value = 1.0
gn.links.new(tc.outputs["Object"], mp.inputs[0])
gn.links.new(mp.outputs[0], chk.inputs["Vector"])
gn.links.new(chk.outputs["Color"], gb.inputs["Base Color"])
gb.inputs["Roughness"].default_value = 0.55
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=60)
gmesh = bpy.data.meshes.new("Ground")
bm.to_mesh(gmesh)
bm.free()
ground = bpy.data.objects.new("Ground", gmesh)
ground.data.materials.append(gm)
scene.collection.objects.link(ground)


# ---- Headset view: emission graph = Simple Lit Vertigo's Blinn-Phong (see the header) ----
def headset_graph(t, albedo, alpha, shadow=None):
    """Adds nodes to node tree t that light `albedo` (colour socket) with smoothness `alpha` (value socket or float)
    as UniversalFragmentBlinnPhong does; returns the emission shader output. shadow: optional value socket that
    scales the whole result (the blob under the car)."""
    def vmath(op, a, b=None, scale=None):
        n = t.nodes.new("ShaderNodeVectorMath")
        n.operation = op
        for i, s in enumerate((a, b)):
            if s is None:
                continue
            if isinstance(s, (tuple, list)):
                n.inputs[i].default_value = s
            else:
                t.links.new(s, n.inputs[i])
        if scale is not None:
            if isinstance(scale, (int, float)):
                n.inputs[3].default_value = scale
            else:
                t.links.new(scale, n.inputs[3])
        return n

    def math_(op, a, b=None):
        n = t.nodes.new("ShaderNodeMath")
        n.operation = op
        for i, s in enumerate((a, b)):
            if s is None:
                continue
            if isinstance(s, (int, float)):
                n.inputs[i].default_value = s
            else:
                t.links.new(s, n.inputs[i])
        return n.outputs[0]

    geo = t.nodes.new("ShaderNodeNewGeometry")
    N = geo.outputs["Normal"]
    sep = t.nodes.new("ShaderNodeSeparateXYZ")
    t.links.new(N, sep.inputs[0])
    nz = sep.outputs["Z"]
    up = math_("MAXIMUM", nz, 0.0)
    dn = math_("MAXIMUM", math_("MULTIPLY", nz, -1.0), 0.0)
    sky_d = tuple(s - e for s, e in zip(HEADSET_SKY, HEADSET_EQUATOR))
    gnd_d = tuple(g - e for g, e in zip(HEADSET_GROUND, HEADSET_EQUATOR))
    amb = vmath("ADD", vmath("SCALE", sky_d, scale=up).outputs["Vector"], HEADSET_EQUATOR)
    amb = vmath("ADD", vmath("SCALE", gnd_d, scale=dn).outputs["Vector"], amb.outputs["Vector"])
    ndl = math_("MAXIMUM", vmath("DOT_PRODUCT", N, HEADSET_L).outputs["Value"], 0.0)
    diffuse = vmath("ADD", vmath("SCALE", HEADSET_LIGHT, scale=ndl).outputs["Vector"], amb.outputs["Vector"])
    lit = vmath("MULTIPLY", albedo, diffuse.outputs["Vector"])
    H = vmath("NORMALIZE", vmath("ADD", geo.outputs["Incoming"], HEADSET_L).outputs["Vector"])
    ndh = math_("MAXIMUM", vmath("DOT_PRODUCT", N, H.outputs["Vector"]).outputs["Value"], 0.0)
    if isinstance(alpha, (int, float)):
        shin = 2.0 ** (10 * alpha + 1)
    else:
        shin = math_("POWER", 2.0, math_("ADD", math_("MULTIPLY", alpha, 10.0), 1.0))
    spec = math_("POWER", ndh, shin)
    specc = vmath("SCALE", tuple(l * s for l, s in zip(HEADSET_LIGHT, HEADSET_SPEC)), scale=spec)
    out = vmath("ADD", lit.outputs["Vector"], specc.outputs["Vector"])
    if shadow is not None:
        out = vmath("SCALE", out.outputs["Vector"], scale=shadow)
    em = t.nodes.new("ShaderNodeEmission")
    em.inputs["Strength"].default_value = 1.0
    t.links.new(out.outputs["Vector"], em.inputs["Color"])
    return em.outputs[0]


def headset_material(name, img=None, colour=(0.5, 0.5, 0.5), smooth=0.0, shadow_attr=None):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    t = mat.node_tree
    for nd in list(t.nodes):
        t.nodes.remove(nd)
    out = t.nodes.new("ShaderNodeOutputMaterial")
    if img is not None:
        tex = t.nodes.new("ShaderNodeTexImage")
        tex.image = img
        img.alpha_mode = "CHANNEL_PACKED"     # alpha is smoothness, not coverage
        tex.interpolation = "Closest" if max(img.size) <= 128 else "Linear"
        albedo, alpha = tex.outputs["Color"], tex.outputs["Alpha"]
    else:
        rgb = t.nodes.new("ShaderNodeRGB")
        rgb.outputs[0].default_value = (colour[0], colour[1], colour[2], 1.0)
        albedo, alpha = rgb.outputs[0], smooth
    shadow = None
    if shadow_attr:
        at = t.nodes.new("ShaderNodeAttribute")
        at.attribute_name = shadow_attr
        shadow = at.outputs["Fac"]
    t.links.new(headset_graph(t, albedo, alpha, shadow), out.inputs["Surface"])
    return mat


def blob_shadow(lo, hi):
    """CarShadow: a dark soft rectangle under the car (core 0.6 dark, soft edge), multiplying the ground."""
    c = (lo + hi) / 2
    hx, hy = (hi.x - lo.x) / 2, (hi.y - lo.y) / 2
    rings = [(hx * 0.80, hy * 0.92, 0.40), (hx * 1.05, hy * 1.03, 0.62), (hx * 1.30, hy * 1.12, 1.0)]
    verts, faces, fac = [], [], []
    for rx, ry, f in rings:
        for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append((c.x + sx * rx, c.y + sy * ry, 0.004))
            fac.append(f)
    faces.append((0, 1, 2, 3))
    for k in range(2):
        a, b = 4 * k, 4 * (k + 1)
        for i in range(4):
            j = (i + 1) % 4
            faces.append((a + i, a + j, b + j, b + i))
    me = bpy.data.meshes.new("Blob")
    me.from_pydata(verts, [], faces)
    at = me.attributes.new("shade", "FLOAT", "POINT")
    for i, f in enumerate(fac):
        at.data[i].value = f
    me.materials.append(headset_material("BlobMat", colour=(GROUND_ALBEDO,) * 3, shadow_attr="shade"))
    obj = bpy.data.objects.new("Blob", me)
    scene.collection.objects.link(obj)
    return obj


if HEADSET:
    # Every material is pure emission, so the world (kept as the background) and the sun light nothing.
    sun.hide_render = True
    ground.data.materials.clear()
    ground.data.materials.append(headset_material("GroundHeadset", colour=(GROUND_ALBEDO,) * 3, smooth=0.05))

cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scene.collection.objects.link(cam)
scene.camera = cam


def palette_material(path):
    img = bpy.data.images.load(path, check_existing=True)
    if HEADSET:
        return headset_material("Headset_" + os.path.basename(path), img)
    mat = bpy.data.materials.new("Palette_" + os.path.basename(path))
    mat.use_nodes = True
    t = mat.node_tree
    b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    tex = t.nodes.new("ShaderNodeTexImage")
    tex.image = img
    # A small palette is sampled per cell; a baked texture (stage 4 and later) is filtered as in Unity.
    tex.interpolation = "Closest" if max(img.size) <= 128 else "Linear"
    t.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    inv = t.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    t.links.new(tex.outputs["Alpha"], inv.inputs[1])
    t.links.new(inv.outputs[0], b.inputs["Roughness"])
    return mat


def import_model(path, mat):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    objs = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(mat)
    return objs


def bounds(objs):
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def tris(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)


def aim(at):
    cam.rotation_euler = (at - cam.location).to_track_quat("-Z", "Y").to_euler()


def render_tile(path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    import numpy as np
    px = np.array(img.pixels[:], dtype=np.float32).reshape(TH, TW, 4)
    bpy.data.images.remove(img)
    os.remove(path)
    return px


def views(lo, hi):
    """(name, setup) pairs; front is -Y as in vehicles.py."""
    c = (lo + hi) / 2
    length = hi.y - lo.y
    scale = max(ORTHO_SCALE, length * 1.3)

    def side():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale
        cam.location = Vector((c.x - 20, c.y, (hi.z) / 2 + 0.6))
        aim(Vector((c.x, c.y, hi.z / 2 + 0.6)))

    def front():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale * 0.62
        cam.location = Vector((c.x, lo.y - 20, hi.z / 2 + 0.4))
        aim(Vector((c.x, c.y, hi.z / 2 + 0.4)))

    def top():
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = scale
        cam.location = Vector((c.x, c.y, 30))
        cam.rotation_euler = (0, 0, math.radians(90))

    def close(direction, dist):
        def f():
            cam.data.type = "PERSP"
            cam.data.lens = 35
            d = Vector(direction).normalized()
            cam.location = Vector((c.x, c.y, 0.75)) + d * dist * max(1.0, length / 4.6)
            aim(Vector((c.x, c.y, 0.6)))
        return f

    def plank_at(dist, az_deg=-135):
        def f():
            cam.data.type = "PERSP"
            # 72 mm on a 36 mm sensor is a 28 degree wide tile: 560 px / 28 deg = 20 px per degree, about the Quest 2's
            # pixel density, so the car is as many pixels across as the trainee sees it.
            # With --tile the lens keeps 20 px per degree for any tile width (36 mm sensor width).
            cam.data.lens = 18 / math.tan(math.radians(TW / 20) / 2) if values("--tile") else 72 * TW / 560
            az = math.radians(az_deg)
            cam.location = Vector((c.x + dist * math.sin(az), c.y + dist * math.cos(az), 10.6))
            aim(Vector((c.x, c.y, 0.5)))
        return f

    def ref(direction, dist, lens):
        """About the angles of the Sketchfab reference screenshots (kiri_1_front34, kiri_4_steep, kiri_3_rear34)."""
        def f():
            cam.data.type = "PERSP"
            cam.data.lens = lens
            d = Vector(direction).normalized()
            cam.location = Vector((c.x, c.y, 0.6)) + d * dist * max(1.0, length / 4.6)
            aim(Vector((c.x, c.y, 0.55)))
        return f

    def look_at(direction, target, dist):
        """Close-up for defect checks: camera `dist` m from `target` along `direction` (35 mm)."""
        def f():
            cam.data.type = "PERSP"
            cam.data.lens = 35
            t = Vector(target)
            cam.location = t + Vector(direction).normalized() * dist
            aim(t)
        return f

    def street(az_deg, dist=8.0, eye=1.6, lens=50):
        """Street level: a pedestrian's eye height, `dist` m from the car centre (az from the front, degrees)."""
        def f():
            cam.data.type = "PERSP"
            cam.data.lens = lens * TW / 560
            az = math.radians(az_deg)
            cam.location = Vector((c.x + dist * math.sin(az), c.y - dist * math.cos(az), eye))
            aim(Vector((c.x, c.y, 0.65)))
        return f

    return [("side", side), ("front", front), ("top", top),
            ("steep65", plank_at(5.0)), ("steep55", plank_at(7.5)), ("steep47", plank_at(10.0)),
            ("steep55r", plank_at(7.5, 45)), ("nose_close", look_at((-0.5, -1.0, 0.9), (0, lo.y + 0.5, 0.75), 2.6)),
            ("tail_close", look_at((0.6, 1.0, 0.7), (0, hi.y - 0.4, 0.85), 2.4)),
            ("wheel_close", look_at((-1.0, -0.25, 0.15), (lo.x, lo.y + 0.85, 0.32), 1.5)), ("street_f34", street(-40)), ("street_r34", street(140)),
            ("front34", close((-0.75, -1.0, 0.45), 6.2)), ("rear34", close((0.8, 1.0, 0.5), 6.2)),
            ("plank", plank_at(20)), ("down", plank_at(2.0, -100)), ("plank10", plank_at(10)),
            ("plank20", plank_at(20)), ("plank40", plank_at(40)),
            ("kiri_front", ref((-0.62, -1.0, 1.05), 7.0, 40)), ("kiri_steep", ref((-0.25, -0.75, 2.2), 7.5, 40)),
            ("kiri_rear", ref((0.55, 1.0, 0.95), 7.0, 40))]


def measure(objs, pal_path):
    """Silhouette numbers measured on the imported mesh and its texture (no generator constants), for a sedan whose
    glass is dark in the texture (use the white variant): axles from the flat hub-cap discs, overhangs from the bounds,
    the belt as the lowest side-glass point at the A-pillar base and at the rear end of the side glass, the windscreen
    base in plan (its front-most dark raked points at the centre and at the corners)."""
    import numpy as np
    img = bpy.data.images.load(pal_path, check_existing=True)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    faces = []
    for o in objs:
        me = o.data
        uvl = me.uv_layers.active.data
        mw = o.matrix_world
        rot = mw.to_3x3()
        for p in me.polygons:
            uv = sum((uvl[li].uv for li in p.loop_indices), Vector((0, 0))) / len(p.loop_indices)
            t = px[min(h - 1, max(0, int(uv.y * h))), min(w - 1, max(0, int(uv.x * w))), :3]
            n = (rot @ p.normal).normalized()
            vs = [mw @ me.vertices[i].co for i in p.vertices]
            faces.append((mw @ p.center, n, float(t.mean()), vs, p.area))
    lo, hi = bounds(objs)
    # Tyre contact patches: the only vertices on the ground (the tyres are flattened there symmetrically about the
    # axle; the axle is the middle of each cluster's y range).
    hubs = sorted({round(v.y, 5) for c, n, _, vs, a in faces for v in vs if v.z < 0.002 and 0.6 < abs(v.x) < 0.95})
    axles = []
    for y in hubs:
        if not axles or y - axles[-1][-1] > 0.3:
            axles.append([y])
        else:
            axles[-1].append(y)
    ax = [(min(a) + max(a)) / 2 for a in axles]
    out = {}
    if len(ax) == 2:
        yf, yr = ax
        out["wheelbase"] = yr - yf
        out["front overhang"] = yf - lo.y
        out["rear overhang"] = hi.y - yr
    # Dark glass faces above 1 m (texture values as stored, sRGB: white paint ~0.9; glass, frit and black plastic under 0.45).
    dark = [(c, n, vs) for c, n, t, vs, _ in faces if t < 0.45 and c.z > 1.0]
    side = [(c, n, vs) for c, n, vs in dark if abs(n.x) > 0.5 and n.z > 0.2 and 0.55 < abs(c.x) < 0.83]
    screen = [(c, n, vs) for c, n, vs in dark if n.z > 0.75 and c.y < 0 and abs(c.x) < 0.75]
    if len(ax) == 2:
        side = [f for f in side if f[0].y < ax[1] + 0.40]      # not the tail lamps' wrap
    if side and len(ax) == 2:
        ys = [v.y for _, _, vs in side for v in vs]
        y0, y1 = min(ys), max(ys)
        def belt_at(y, span=0.12):
            zs = [v.z for _, _, vs in side for v in vs if abs(v.y - y) < span]
            return min(zs) if zs else float("nan")
        out["belt z at A-pillar base"] = belt_at(y0 + 0.06)
        out["belt z at rear end of side glass"] = belt_at(y1 - 0.06)
        out["belt rise"] = out["belt z at rear end of side glass"] - out["belt z at A-pillar base"]
    if screen and len(ax) == 2:
        pts = [v for _, _, vs in screen for v in vs]
        xe = max(abs(v.x) for v in pts)
        corner = min(v.y for v in pts if abs(v.x) > xe - 0.12)
        centre = min(v.y for v in pts if abs(v.x) < 0.1)
        out["cowl (screen base corner) behind front axle"] = corner - ax[0]
        out["screen base bow in plan (centre ahead of corners)"] = corner - centre
    out["length"], out["width"], out["height"] = hi.y - lo.y, hi.x - lo.x, hi.z - lo.z
    return out


def main():
    import numpy as np
    models = []
    for i, path in enumerate(FBX):
        pal = PALETTES[min(i, len(PALETTES) - 1)]
        objs = import_model(path, palette_material(pal))
        models.append((path, objs))
    rows = len(models)
    ncol = len(VIEWS)
    grid = np.zeros((TH * rows, TW * ncol, 4), dtype=np.float32)
    report = []
    tmp = os.path.join(os.path.dirname(OUT), "_review_tile.png")
    blobs = {}
    for r, (path, objs) in enumerate(models):
        if HEADSET:
            blobs[r] = blob_shadow(*bounds(objs))
    for r, (path, objs) in enumerate(models):
        for _, other in models:
            for o in other:
                o.hide_render = other is not objs
        for k, b in blobs.items():
            b.hide_render = k != r
        lo, hi = bounds(objs)
        line = (f"{os.path.basename(path)}: length {hi.y - lo.y:.3f} m, width {hi.x - lo.x:.3f} m, "
                f"height {hi.z - lo.z:.3f} m, ground {lo.z:.3f}, triangles {tris(objs)}")
        print("[Review]", line)
        report.append(line)
        if "--measure" in ARGS:
            pal = PALETTES[min(r, len(PALETTES) - 1)]
            for k, v in measure(objs, pal).items():
                report.append(f"  {k}: {v:.3f} m")
                print(f"[Measure] {os.path.basename(path)} {k}: {v:.3f}")
        table = dict(views(lo, hi))
        for k, name in enumerate(VIEWS):
            table[name]()
            px = render_tile(tmp)
            y0 = (rows - 1 - r) * TH  # Blender pixels start at the bottom row
            grid[y0:y0 + TH, k * TW:(k + 1) * TW] = px
    out = bpy.data.images.new("review", TW * ncol, TH * rows, alpha=True)
    out.pixels = grid.ravel().tolist()
    out.filepath_raw = OUT
    out.file_format = "PNG"
    out.save()
    with open(os.path.splitext(OUT)[0] + ".txt", "w", encoding="utf-8") as f:
        f.write(f"shading: {'headset (Simple Lit Vertigo model)' if HEADSET else 'Eevee, sky world'}\n")
        f.write("columns: " + ", ".join(VIEWS) + " (plank: 10.6 m up, 20 m away; plankN: N m away)\n")
        f.write("\n".join(report) + "\n")
    print("[Review] Wrote", OUT)


main()
