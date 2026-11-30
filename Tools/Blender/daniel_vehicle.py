# Turns one of DanielZhabotinsky's CC-BY "Low poly model" vehicles (Sketchfab GLB: many named parts, 8 materials,
# separate wheels) into Working at Height game vehicles: one low-poly mesh with four loose round wheels, one 1024 RGBA
# atlas per paint colour (alpha = smoothness, as VehicleKit's textured material reads it), a LOD1 and an FBX per colour
# ready for vehicle_wheels.py. Badges, number plates, the interior, the steering wheel and the suspension are dropped.
# Credits (CC BY 4.0): "<model> by Daniel Zhabotinsky (sketchfab.com/DanielZhabotinsky), modified".
# Run (headless):
#   blender -b --factory-startup --python Tools/Blender/daniel_vehicle.py -- --glb <in.glb> --out <dir>
#       --name Sedan --colours white,silver,black,blue,red,taxi [--body-tris 3500] [--lod-tris 600]
#       [--split-y -1.25]   (two-zone paint, colour names "<front>_<rear>", e.g. BoxTruck white_blue)
# Output: <dir>/<Name>_<colour>.fbx + .png and <dir>/LOD1/<Name>_<colour>.fbx; the taxi colour is written as Taxi_taxi.
# Axes as in the other generators: front -Y, up +Z, origin on the ground under the vehicle centre.
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

PAINT_SRGB = {
    "white": (0.92, 0.92, 0.91), "silver": (0.66, 0.68, 0.70), "black": (0.06, 0.06, 0.07),
    "blue": (0.10, 0.22, 0.48), "red": (0.62, 0.06, 0.05), "taxi": (0.98, 0.72, 0.05),
    "grey": (0.45, 0.47, 0.49), "beige": (0.80, 0.74, 0.60),
}
SMOOTH = {"paint": 0.85, "glass": 0.92, "tyre": 0.15, "other": 0.30}
GLASS_LINEAR = (0.030, 0.034, 0.040)
DROP = ("badges", "numberplate", "interior", "steering", "suspension")


def args():
    a = sys.argv[sys.argv.index("--") + 1:]
    d = {"--body-tris": "3500", "--lod-tris": "600", "--wheel-sides": "16", "--bake": "2048",
         "--colours": "white", "--name": "Sedan", "--split-y": "",
         "--pin-borders": "1", "--pin-strength": "1000", "--border-weight": "0", "--cull-hidden": "1", "--normals": "shell", "--bottom-weight": "0.25", "--uv-margin": "0.003"}
    i = 0
    while i < len(a):
        d[a[i]] = a[i + 1]
        i += 2
    return d


A = args()
OUT = os.path.abspath(A["--out"])
os.makedirs(os.path.join(OUT, "LOD1"), exist_ok=True)


def log(*m):
    print("[daniel]", *m, flush=True)


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def select_only(objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


# ---------------------------------------------------------------- load, drop, orient
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=A["--glb"])
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
for o in meshes:
    mw = o.matrix_world.copy()
    o.parent = None
    o.matrix_world = mw
for o in [o for o in bpy.data.objects if o.type != "MESH"]:
    bpy.data.objects.remove(o)
keep = []
for o in meshes:
    if any(k in o.name.lower() for k in DROP):
        bpy.data.objects.remove(o)
    else:
        keep.append(o)
select_only(keep)
bpy.ops.object.make_single_user(object=True, obdata=True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
rot = Matrix.Rotation(-math.pi / 2, 4, "Z")              # model front +X -> -Y
for o in keep:
    o.data.transform(rot)
co = np.concatenate([np.array([v.co[:] for v in o.data.vertices]) for o in keep])
lo, hi = co.min(0), co.max(0)
shift = Matrix.Translation(Vector((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2])))
for o in keep:
    o.data.transform(shift)
    o.data.update()
wheels_hp = [o for o in keep if "wheel" in o.name.lower()]
body_hp = [o for o in keep if o not in wheels_hp]
log("size", np.round(hi - lo, 3), "body parts", len(body_hp), "wheels", len(wheels_hp))

# ---------------------------------------------------------------- axles from the wheel parts
axles = {}
for w in wheels_hp:
    c = np.array([v.co[:] for v in w.data.vertices])
    wl, wh = c.min(0), c.max(0)
    yc = round(float((wl[1] + wh[1]) / 2), 2)
    r = float((wh[2] - wl[2]) / 2)
    a = axles.setdefault(yc, {"y": [], "r": [], "x_in": [], "x_out": []})
    a["y"].append((wl[1] + wh[1]) / 2)
    a["r"].append(r)
    a["x_in"].append(min(abs(wl[0]), abs(wh[0])))
    a["x_out"].append(max(abs(wl[0]), abs(wh[0])))
AXLES = []
for k in sorted(axles):
    a = axles[k]
    AXLES.append({"y": float(np.mean(a["y"])), "r": float(np.mean(a["r"])),
                  "x_in": float(np.mean(a["x_in"])), "x_out": float(np.mean(a["x_out"]))})
    log(f"axle y {AXLES[-1]['y']:.3f} r {AXLES[-1]['r']:.3f} x {AXLES[-1]['x_in']:.3f}..{AXLES[-1]['x_out']:.3f}")

# ---------------------------------------------------------------- low-poly body
# Each part is reduced on its own (the inner shells sit millimetres behind the panels, and a joined collapse folds
# them into the outer skin), then takes its shading normals from its own original part.
# Paint panels carry the shape and get the larger share; dark trim, inner shells and the underbody the rest.
def weight(o):
    n = o.name.lower()
    mats = " ".join(mt.name.lower() for mt in o.data.materials)
    if "bodymat" in mats:
        return 1.0
    if "inner" in n:
        return 0.6
    if "bottom" in mats:
        return float(A["--bottom-weight"])
    return 0.8


# The originals get their smooth panels from a normal map, which the Quest vehicle shader does not use. Shading normals
# for the paint and glass come instead from a smoothed voxel shell of the whole body.
shell_parts = []
for o in body_hp:
    c = o.copy()
    c.data = o.data.copy()
    sc.collection.objects.link(c)
    shell_parts.append(c)
select_only(shell_parts)
bpy.ops.object.join()
shell = bpy.context.view_layer.objects.active
shell.name = "Shell"
m = shell.modifiers.new("v", "REMESH")
m.mode = "VOXEL"
m.voxel_size = float(A.get("--shell-voxel", "0.02"))
bpy.ops.object.modifier_apply(modifier="v")
m = shell.modifiers.new("s", "SMOOTH")
m.factor = 0.6
m.iterations = int(A.get("--shell-smooth", "6"))
bpy.ops.object.modifier_apply(modifier="s")
bpy.ops.object.shade_smooth()
shell.hide_render = True
log("shell tris", tris(shell))


def shell_normals(o):
    mats = " ".join(mt.name.lower() for mt in o.data.materials)
    return "bodymat" in mats or "transperent" in mats


# Faces no viewer can see (the underside, inner shells, the backs of panels): a face stays when a ray from just in
# front of it escapes the car in at least one direction at or above the horizon (every viewer in the film is above
# the car's floor, the trainee 10 m up). Dropping them first leaves the collapse budget to the visible skin.
from mathutils.bvhtree import BVHTree

DIRS = []
for i in range(48):                                    # Fibonacci points on the upper hemisphere, horizon included
    z = i / 47.0
    t = i * 2.39996
    r = math.sqrt(max(0.0, 1 - z * z))
    DIRS.append(Vector((r * math.cos(t), r * math.sin(t), z)))
hidden_by = {}
if A["--cull-hidden"] == "1":
    tri_co, tri_ix = [], []
    for o in body_hp + wheels_hp:
        base = len(tri_co)
        tri_co.extend(v.co.copy() for v in o.data.vertices)
        tri_ix.extend([base + i for i in p.vertices] for p in o.data.polygons)
    tree = BVHTree.FromPolygons(tri_co, tri_ix)
    for o in body_hp:
        keep_f = []
        for poly in o.data.polygons:
            c0 = poly.center
            seen_f = False
            for side in (1, -1):                       # single panels can be seen from either side
                start = c0 + poly.normal * (0.004 * side)
                for d in DIRS:
                    if d.dot(poly.normal * side) <= 0.02:
                        continue
                    if tree.ray_cast(start, d, 20.0)[0] is None:
                        seen_f = True
                        break
                if seen_f:
                    break
            keep_f.append(seen_f)
        hidden_by[o.name] = [i for i, k in enumerate(keep_f) if not k]
    log("hidden faces", sum(len(v) for v in hidden_by.values()), "of", sum(len(o.data.polygons) for o in body_hp))

src_tris = sum(tris(o) for o in body_hp)


def visible_tris(o):
    return tris(o) * (1 - len(hidden_by.get(o.name, [])) / max(1, len(o.data.polygons)))


k = int(A["--body-tris"]) / sum(visible_tris(o) * weight(o) for o in body_hp)
lp_parts = []
for o in body_hp:
    c = o.copy()
    c.data = o.data.copy()
    sc.collection.objects.link(c)
    # The original open borders are where this part meets its neighbours: weight 0 keeps them out of the collapse.
    # glTF splits vertices at every UV seam and hard edge, so those are welded first and only real part borders stay
    # open (the shading comes back from the normal transfer below, the UVs are made anew). The borders are marked
    # before the hidden faces go, so the new cut edges in hidden places may still collapse freely.
    bm = bmesh.new()
    bm.from_mesh(c.data)
    bm.faces.ensure_lookup_table()
    hidden = [bm.faces[i] for i in hidden_by.get(o.name, [])]
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
    border = {v for e in bm.edges if e.is_boundary for v in e.verts}
    hidden = [f for f in hidden if f.is_valid]
    if hidden:
        bmesh.ops.delete(bm, geom=hidden, context="FACES")
    c.vertex_groups.new(name="inner")
    dl = bm.verts.layers.deform.verify()
    bw = float(A["--border-weight"])
    for v in bm.verts:
        if v not in border:
            v[dl][0] = 1.0
        elif bw > 0:                       # > 0 lets the border collapse too, only less readily
            v[dl][0] = bw
    bm.to_mesh(c.data)
    bm.free()
    if not c.data.polygons:
        bpy.data.objects.remove(c)
        continue
    ratio = min(1.0, k * weight(o))
    c.data.materials.clear()
    select_only([c])
    if ratio < 1.0 and tris(c) > 24:
        m = c.modifiers.new("d", "DECIMATE")
        m.decimate_type = "COLLAPSE"
        m.ratio = ratio
        if A["--pin-borders"] == "1":
            m.vertex_group = "inner"
            m.vertex_group_factor = float(A["--pin-strength"])
        bpy.ops.object.modifier_apply(modifier="d")
    bpy.ops.object.shade_smooth()
    m = c.modifiers.new("n", "DATA_TRANSFER")
    m.object = shell if (A["--normals"] == "shell" and shell_normals(o)) else o
    m.use_loop_data = True
    m.data_types_loops = {"CUSTOM_NORMAL"}
    m.loop_mapping = "NEAREST_POLYNOR"
    bpy.ops.object.modifier_apply(modifier="n")
    c["src"] = o.name
    lp_parts.append(c)
log("body tris", src_tris, "->", sum(tris(c) for c in lp_parts))


# ---------------------------------------------------------------- four round wheels
def wheel_mesh(a, sx, n):
    bm = bmesh.new()
    R, rim = a["r"], a["r"] * 0.70
    xo, xi = sx * a["x_out"], sx * a["x_in"]

    def ring(x, r):
        return [bm.verts.new((x, a["y"] + r * math.cos(2 * math.pi * k / n), a["r"] + r * math.sin(2 * math.pi * k / n)))
                for k in range(n)]
    o_t, i_t, o_r = ring(xo, R), ring(xi, R), ring(xo - sx * 0.012, rim)
    oc = bm.verts.new((xo - sx * 0.03, a["y"], a["r"]))
    ic = bm.verts.new((xi, a["y"], a["r"]))
    for k in range(n):
        j = (k + 1) % n
        for f in ((o_t[k], o_t[j], i_t[j], i_t[k]), (o_r[k], o_r[j], o_t[j], o_t[k]), (oc, o_r[j], o_r[k]),
                  (ic, i_t[k], i_t[j])):
            bm.faces.new(f if sx > 0 else f[::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("W")
    bm.to_mesh(me)
    bm.free()
    return me


ws = []
for a in AXLES:
    for sx in (-1, 1):
        w = bpy.data.objects.new("W", wheel_mesh(a, sx, int(A["--wheel-sides"])))
        sc.collection.objects.link(w)
        w.data.shade_smooth()
        w["src"] = "*wheels"
        ws.append(w)
parts = lp_parts + ws


def clean(me):
    """Zero-area and duplicate triangles left by the collapse: FBX importers drop them, which breaks the
    wheeled == single-mesh check."""
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges[:])
    seen = set()
    bad = []
    for f in bm.faces:
        key = tuple(sorted(v.index for v in f.verts))
        if f.calc_area() < 1e-10 or key in seen:
            bad.append(f)
        seen.add(key)
    bmesh.ops.delete(bm, geom=bad, context="FACES")
    bm.to_mesh(me)
    bm.free()


for c in list(parts):
    clean(c.data)
    if not c.data.polygons:                     # nothing left: an empty part crashes the Cycles bake
        parts.remove(c)
        if c in lp_parts:
            lp_parts.remove(c)
        bpy.data.objects.remove(c)
        continue
    while c.data.uv_layers:
        c.data.uv_layers.remove(c.data.uv_layers[0])
    c.data.uv_layers.new(name="UVMap")

# ---------------------------------------------------------------- UVs (top 6% kept for the taxi sign)
# The parts stay separate until after the bakes: each part is baked from its own original only, so rays can never
# pick up a neighbouring panel, an inner shell or the underbody through the gaps between parts.
select_only(parts)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=float(A["--uv-margin"]))
bpy.ops.object.mode_set(mode="OBJECT")
STRIP_V = 0.94
for c in parts:
    uv = np.zeros(len(c.data.loops) * 2, np.float32)
    c.data.uv_layers.active.data.foreach_get("uv", uv)
    uv[1::2] *= STRIP_V
    c.data.uv_layers.active.data.foreach_set("uv", uv)


# ---------------------------------------------------------------- bakes: colour and masks as emission
def base_color_socket(mt):
    pb = next((n for n in mt.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if pb is None:
        return None, (0.5, 0.5, 0.5, 1)
    s = pb.inputs["Base Color"]
    return (s.links[0].from_socket if s.links else None), tuple(s.default_value)


def set_emission(mode):
    for mt in bpy.data.materials:
        if not mt.use_nodes or mt.name.startswith(("LPbake", "Vehicle_")):
            continue
        nt = mt.node_tree
        out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
        em = nt.nodes.get("_em") or nt.nodes.new("ShaderNodeEmission")
        em.name = "_em"
        name = mt.name.lower()
        for l in list(em.inputs["Color"].links):
            nt.links.remove(l)
        if mode == "colour":
            if "transperent" in name or "transparent" in name:
                em.inputs["Color"].default_value = (*GLASS_LINEAR, 1)
            else:
                sock, val = base_color_socket(mt)
                if sock is not None:
                    nt.links.new(sock, em.inputs["Color"])
                else:
                    em.inputs["Color"].default_value = val
        else:
            em.inputs["Color"].default_value = (
                1.0 if ("transperent" in name or "transparent" in name) else 0.0,
                1.0 if "bodymat" in name else 0.0,
                1.0 if "tire" in name else 0.0, 1)
        nt.links.new(em.outputs[0], out.inputs["Surface"])


BAKE = int(A["--bake"])
img_c = bpy.data.images.new("bake_color", BAKE, BAKE, alpha=True, float_buffer=True)
img_m = bpy.data.images.new("bake_mask", BAKE, BAKE, alpha=True, float_buffer=True)
mat = bpy.data.materials.new("LPbake")
mat.use_nodes = True
tn = mat.node_tree.nodes.new("ShaderNodeTexImage")
mat.node_tree.nodes.active = tn
for c in parts:
    c.data.materials.append(mat)
sc.render.engine = "CYCLES"
sc.cycles.samples = 1
bk = sc.render.bake
bk.use_selected_to_active = True
bk.cage_extrusion = 0.03
bk.max_ray_distance = 0.10
bk.margin = 0
bk.use_clear = False
bpy.data.objects.remove(shell)
# Clear lamp lenses (Headlights_Glass, Taillights_Glass) stay in the low-poly shape but are left out of the bake,
# so the rays reach the lamp under them; only the windows bake as dark glass.
LENS = [o for o in keep if "lights_glass" in o.name.lower()]
bake_src = [o for o in keep if o not in LENS]
LAMPS = [o for o in keep if any(mt.name.lower().endswith("lights_and_glass") for mt in o.data.materials)]
log("lenses baked through", [o.name for o in LENS])
BY_NAME = {o.name: o for o in keep}


def sources(c):
    if c["src"] == "*wheels":
        return wheels_hp
    o = BY_NAME[c["src"]]
    return LAMPS if o in LENS else [o]


def dilate(img, steps=10):
    """Grows the baked texels into the empty ones around each island (the per-part bakes run with no margin, so
    one part's margin cannot overwrite another part's island)."""
    a = np.array(img.pixels[:], dtype=np.float32).reshape(BAKE, BAKE, 4)
    have = a[..., 3] > 0.5
    for _ in range(steps):
        acc = np.zeros_like(a[..., :3])
        cnt = np.zeros(have.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sh = np.roll(have, (dy, dx), (0, 1))
            acc += np.where(sh[..., None], np.roll(a[..., :3], (dy, dx), (0, 1)), 0)
            cnt += sh
        grow = (~have) & (cnt > 0)
        a[grow, :3] = acc[grow] / cnt[grow, None]
        have = have | grow
    a[..., 3] = 1
    img.pixels[:] = a.ravel()


def bake_all(img):
    img.pixels[:] = np.zeros(BAKE * BAKE * 4, np.float32)
    tn.image = img
    for c in parts:
        select_only([c] + sources(c))
        bpy.context.view_layer.objects.active = c
        bpy.ops.object.bake(type="EMIT")
    dilate(img)


set_emission("colour")
bake_all(img_c)
log("baked colour")
set_emission("mask")
bake_all(img_m)
log("baked masks")


def px(img):
    return np.array(img.pixels[:], dtype=np.float32).reshape(BAKE, BAKE, 4)[..., :3]


def down(a):
    f = BAKE // 1024
    if f <= 1:
        return a
    h, w = a.shape[:2]
    return a.reshape(h // f, f, w // f, f, *a.shape[2:]).mean(axis=(1, 3))


def to_srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


srgb = down(to_srgb(px(img_c)))
mk = down(px(img_m))
glass, paint, tyre = mk[..., 0] > 0.5, mk[..., 1] > 0.5, mk[..., 2] > 0.5
lum = srgb.mean(-1)
ref = float(np.median(lum[paint])) if paint.any() else 0.8
log(f"paint {paint.mean():.3f} glass {glass.mean():.3f} tyre {tyre.mean():.3f} paint lum {ref:.2f}")

# texel positions (for two-zone paint): bake object-space Y into the atlas
zone_rear = None
if A["--split-y"]:
    split = float(A["--split-y"])
    for mt in bpy.data.materials:
        if not mt.use_nodes or mt.name.startswith(("LPbake", "Vehicle_")):
            continue
        nt = mt.node_tree
        em = nt.nodes["_em"]
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        sep = nt.nodes.new("ShaderNodeSeparateXYZ")
        gt = nt.nodes.new("ShaderNodeMath")
        gt.operation = "GREATER_THAN"
        gt.inputs[1].default_value = split
        nt.links.new(geo.outputs["Position"], sep.inputs[0])
        nt.links.new(sep.outputs["Y"], gt.inputs[0])
        for l in list(em.inputs["Color"].links):
            nt.links.remove(l)
        nt.links.new(gt.outputs[0], em.inputs["Color"])
    bake_all(img_m)
    zone_rear = down(px(img_m))[..., 0] > 0.5
    log(f"rear zone {zone_rear.mean():.3f}")

select_only(parts)
bpy.context.view_layer.objects.active = lp_parts[0]
bpy.ops.object.join()
lp = bpy.context.view_layer.objects.active
lp.name = "LP"
log("total tris", tris(lp))

# ---------------------------------------------------------------- taxi roof sign
PX = 1024
TXT_C0, TXT_C1, TXT_R0, TXT_R1 = 0, 256, 973, 1022
PLN_C0, PLN_C1, PLN_R0, PLN_R1 = 280, 330, 976, 1018
SIGN_RGB = (0.97, 0.95, 0.86)
TEXT_RGB = (0.03, 0.03, 0.03)


def add_sign(me):
    """Trapezoid roof sign as the v12 taxi: base 0.50 x 0.14 m, top 0.44 x 0.10 m, 0.118 m tall, 12 triangles."""
    c = np.array([v.co[:] for v in me.vertices])
    sel = c[(np.abs(c[:, 0]) < 0.25) & (np.abs(c[:, 1]) < 0.6)]
    top = sel[np.argmax(sel[:, 2])]
    y0, z0 = float(top[1]), float(top[2]) - 0.006
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl = bm.loops.layers.uv.active
    lo_ = [(-0.25, y0 - 0.07, z0), (0.25, y0 - 0.07, z0), (0.25, y0 + 0.07, z0), (-0.25, y0 + 0.07, z0)]
    hi_ = [(-0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 + 0.05, z0 + 0.118),
           (-0.22, y0 + 0.05, z0 + 0.118)]
    v = [bm.verts.new(p) for p in lo_ + hi_]
    u0, u1, t0, t1 = TXT_C0 / PX, TXT_C1 / PX, TXT_R0 / PX, TXT_R1 / PX
    pu, pv = (PLN_C0 + PLN_C1) / 2 / PX, (PLN_R0 + PLN_R1) / 2 / PX
    face_uv = [(u0, t0), (u1, t0), (u1 - (u1 - u0) * 0.06, t1), (u0 + (u1 - u0) * 0.06, t1)]
    new = []
    for idx, uvs in (((0, 1, 5, 4), face_uv), ((2, 3, 7, 6), face_uv), ((4, 5, 6, 7), None), ((0, 3, 2, 1), None),
                     ((1, 2, 6, 5), None), ((3, 0, 4, 7), None)):
        f = bm.faces.new([v[i] for i in idx])
        for k, l in enumerate(f.loops):
            l[uvl].uv = uvs[k] if uvs else (pu + 0.01 * math.cos(k * 1.57), pv + 0.01 * math.sin(k * 1.57))
        f.smooth = False
        new.append(f)
    bmesh.ops.triangulate(bm, faces=new)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()


def text_pixels():
    w, h = (TXT_C1 - TXT_C0) * 2, (TXT_R1 - TXT_R0) * 2
    ts = bpy.data.scenes.new("sign_text")
    cu = bpy.data.curves.new("t", "FONT")
    cu.body = "TAKSİ"
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    to = bpy.data.objects.new("t", cu)
    ts.collection.objects.link(to)
    cam = bpy.data.objects.new("tc", bpy.data.cameras.new("tc"))
    ts.collection.objects.link(cam)
    ts.camera = cam
    cam.data.type = "ORTHO"
    ts.render.engine = "BLENDER_WORKBENCH"
    ts.display.shading.light = "FLAT"
    ts.display.shading.color_type = "SINGLE"
    ts.display.shading.single_color = TEXT_RGB
    ts.display.shading.background_type = "VIEWPORT"
    ts.display.shading.background_color = SIGN_RGB
    ts.view_settings.view_transform = "Standard"
    ts.render.resolution_x, ts.render.resolution_y = w, h
    tm = bpy.data.meshes.new_from_object(to.evaluated_get(ts.view_layers[0].depsgraph))
    xs = [p.co.x for p in tm.vertices]
    ys = [p.co.y for p in tm.vertices]
    bpy.data.meshes.remove(tm)
    tw, th = max(xs) - min(xs), max(ys) - min(ys)
    cam.data.ortho_scale = max(tw / 0.80, th / 0.66 * w / h)
    cam.location = ((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, 5)
    path = os.path.join(OUT, "_sign_text.png")
    ts.render.filepath = path
    bpy.ops.render.render(write_still=True, scene=ts.name)
    im = bpy.data.images.load(path)
    a = np.array(im.pixels[:], np.float32).reshape(h, w, 4)[..., :3]
    bpy.data.images.remove(im)
    os.remove(path)
    return a.reshape(h // 2, 2, w // 2, 2, 3).mean(axis=(1, 3))


TEXT = text_pixels() if "taxi" in A["--colours"].split(",") else None

# ---------------------------------------------------------------- LOD1 (shares the atlas)
lod = lp.copy()
lod.data = lp.data.copy()
sc.collection.objects.link(lod)
select_only([lod])
m = lod.modifiers.new("d", "DECIMATE")
m.decimate_type = "COLLAPSE"
m.ratio = int(A["--lod-tris"]) / tris(lod)
bpy.ops.object.modifier_apply(modifier="d")
log("LOD1 tris", tris(lod))
for o in keep:
    o.hide_render = True


def export(ob, path):
    select_only([ob])
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)


# ---------------------------------------------------------------- per colour atlas + FBX
lp.data.materials.clear()
lod.data.materials.clear()
written = []
for colour in A["--colours"].split(","):
    parts = colour.split("_")
    front = np.array(PAINT_SRGB[parts[0]])
    rear = np.array(PAINT_SRGB[parts[-1]])
    pc = np.where(zone_rear[..., None], rear, front) if zone_rear is not None else np.broadcast_to(front, srgb.shape)
    rgb = srgb.copy()
    shade = np.clip(lum / ref, 0, 1.3)[..., None]
    rgb[paint] = np.clip(pc[paint] * shade[paint], 0, 1)
    alpha = np.full(lum.shape, SMOOTH["other"], np.float32)
    alpha[paint] = SMOOTH["paint"]
    alpha[glass] = SMOOTH["glass"]
    alpha[tyre] = SMOOTH["tyre"]
    rgba = np.concatenate([rgb, alpha[..., None]], -1)
    rgba[int(STRIP_V * PX) - 2:, :, :3] = SIGN_RGB
    rgba[int(STRIP_V * PX) - 2:, :, 3] = 0.5
    if TEXT is not None:
        rgba[TXT_R0:TXT_R1, TXT_C0:TXT_C1, :3] = TEXT
    name = "Taxi_taxi" if colour == "taxi" else f"{A['--name']}_{colour}"
    im = bpy.data.images.new(name, PX, PX, alpha=True)
    im.alpha_mode = "CHANNEL_PACKED"
    im.pixels[:] = rgba.astype(np.float32).ravel()
    im.filepath_raw = os.path.join(OUT, name + ".png")
    im.file_format = "PNG"
    im.save()
    mt = bpy.data.materials.new("Vehicle_" + name)
    mt.use_nodes = True
    pb = next(n for n in mt.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    tx = mt.node_tree.nodes.new("ShaderNodeTexImage")
    tx.image = im
    mt.node_tree.links.new(tx.outputs["Color"], pb.inputs["Base Color"])
    for src, path in ((lp, os.path.join(OUT, name + ".fbx")), (lod, os.path.join(OUT, "LOD1", name + ".fbx"))):
        ob = bpy.data.objects.new(name, src.data.copy())
        ob.data.materials.append(mt)
        sc.collection.objects.link(ob)
        if colour == "taxi" and src is lp:
            add_sign(ob.data)
        export(ob, path)
        log("wrote", path, tris(ob))
        bpy.data.objects.remove(ob)
    written.append(name)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, A["--name"] + ".blend"))
log("DONE", ",".join(written))
