# Turns an AI-generated vehicle (Rodin GLB: one dense triangle-soup mesh, wheels fused, one 2K texture set) into a
# Working at Height game vehicle: a closed low-poly body, four separate round wheels, one RGBA atlas per paint colour
# (alpha = smoothness, as SimpleLitVertigoVehicle reads it) and an FBX per colour ready for vehicle_wheels.py.
# Run (headless):
#   blender -b --factory-startup --python Tools/Blender/rodin_vehicle.py -- --glb <in.glb> --out <dir>
#       --name Hatch --length 4.10 [--body-tris 3500] [--voxel 0.02] [--wheel-sides 16] [--colours white,silver,...]
# Then split the wheels:
#   blender -b --factory-startup --python Tools/Blender/vehicle_wheels.py -- "<project root>"
#       --fbx <dir>/Hatch_white.fbx ... --out <dir>/Wheeled --spokes 10
# Axes as in the other generators: front -Y, up +Z, origin on the ground under the vehicle centre.
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

PAINT_SRGB = {
    "white": (0.93, 0.93, 0.92), "silver": (0.66, 0.68, 0.70), "black": (0.06, 0.06, 0.07),
    "blue": (0.10, 0.22, 0.48), "red": (0.62, 0.06, 0.05), "taxi": (0.98, 0.72, 0.05),
}
SMOOTH = {"paint": 0.85, "paint_black": 0.86, "glass": 0.92, "other": 0.25}


def args():
    a = sys.argv[sys.argv.index("--") + 1:]
    d = {"--body-tris": "3500", "--voxel": "0.02", "--wheel-sides": "16", "--length": "4.10",
         "--colours": "white,silver,black,blue,red", "--name": "Hatch", "--bake": "2048"}
    i = 0
    while i < len(a):
        d[a[i]] = a[i + 1]
        i += 2
    return d


A = args()
OUT = os.path.abspath(A["--out"])
os.makedirs(OUT, exist_ok=True)


def log(*m):
    print("[rodin]", *m, flush=True)


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def select_only(o):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


# ---------------------------------------------------------------- load and normalise
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=A["--glb"])
hp = next(o for o in bpy.context.selected_objects if o.type == "MESH")
select_only(hp)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
V = np.array([v.co[:] for v in hp.data.vertices])
lo, hi = V.min(0), V.max(0)
s = float(A["--length"]) / (hi[1] - lo[1])
hp.data.transform(Matrix.Scale(s, 4) @ Matrix.Translation(Vector((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))))
hp.name = "HP"
V = np.array([v.co[:] for v in hp.data.vertices])
log("size", np.round(V.max(0) - V.min(0), 3))

# ---------------------------------------------------------------- wheels: contact patches, then a circle search
g = V[V[:, 2] < 0.015]
axles = []
for side in (-1, 1):
    gy = g[np.sign(g[:, 1]) == side]
    yc0 = (gy[:, 1].min() + gy[:, 1].max()) / 2
    x_in, x_out = np.abs(gy[:, 0]).min(), np.abs(gy[:, 0]).max()
    band = (np.abs(V[:, 0]) > x_in + 0.03) & (np.abs(V[:, 0]) < x_out - 0.03)
    P = V[band & (np.abs(V[:, 1] - yc0) < 0.45) & (V[:, 2] < 0.8)]
    best = (0, 0, 0)
    for R in np.arange(0.22, 0.42, 0.0025):
        for dy in np.arange(-0.03, 0.031, 0.005):
            n = int((np.abs(np.hypot(P[:, 1] - (yc0 + dy), P[:, 2] - R) - R) < 0.006).sum())
            if n > best[0]:
                best = (n, R, dy)
    _, R, dy = best
    axles.append({"y": float(yc0 + dy), "r": float(R), "x_in": float(x_in), "x_out": float(x_out)})
    log(f"axle y {yc0 + dy:.3f} radius {R:.3f} tyre x {x_in:.3f}..{x_out:.3f}")
axles.sort(key=lambda a: a["y"])          # front (-Y) first

# ---------------------------------------------------------------- body: voxel shell of the whole HP, wheel wells, collapse
# The HP is a triangle soup that is only closed as a whole: cutting the wheels out first makes the voxel fill leak.
# So the shell is built from everything, then every shell vertex inside a tyre cylinder is pushed out radially to the
# well radius, which turns the fused tyre into a dark wheel-well tunnel the separate wheel turns inside.
WELL = 0.03
body = hp.copy()
body.data = hp.data.copy()
body.name = "Body"
sc.collection.objects.link(body)
body.data.materials.clear()
select_only(body)
m = body.modifiers.new("v", "REMESH")
m.mode = "VOXEL"
m.voxel_size = float(A["--voxel"])
bpy.ops.object.modifier_apply(modifier="v")
log("voxel tris", tris(body))
co = np.zeros(len(body.data.vertices) * 3, np.float64)
body.data.vertices.foreach_get("co", co)
co = co.reshape(-1, 3)
moved = 0
for a in axles:
    dy, dz = co[:, 1] - a["y"], co[:, 2] - a["r"]
    r = np.hypot(dy, dz)
    rw = a["r"] + WELL
    sel = (np.abs(co[:, 0]) > a["x_in"] - 0.06) & (r < rw)
    ang = np.arctan2(dz[sel], dy[sel])
    co[sel, 1] = a["y"] + rw * np.cos(ang)
    co[sel, 2] = a["r"] + rw * np.sin(ang)
    moved += int(sel.sum())
body.data.vertices.foreach_set("co", co.ravel())
body.data.update()
log("well vertices moved", moved)
m = body.modifiers.new("d", "DECIMATE")
m.decimate_type = "COLLAPSE"
m.ratio = int(A["--body-tris"]) / tris(body)
m.use_symmetry = True
m.symmetry_axis = "X"
bpy.ops.object.modifier_apply(modifier="d")
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(50))
log("body tris", tris(body))


# ---------------------------------------------------------------- four clean round wheels
def wheel_mesh(a, sx, n):
    """Tyre tread + outer face (rim ring and centre fan) + inner fan; loose part, round, standing on the ground."""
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
        q = (o_t[k], o_t[j], i_t[j], i_t[k])
        bm.faces.new(q if sx > 0 else q[::-1])                 # tread
        q = (o_r[k], o_r[j], o_t[j], o_t[k])
        bm.faces.new(q if sx > 0 else q[::-1])                 # sidewall
        t = (oc, o_r[j], o_r[k])
        bm.faces.new(t if sx > 0 else t[::-1])                 # rim face
        t = (ic, i_t[k], i_t[j])
        bm.faces.new(t if sx > 0 else t[::-1])                 # inner face
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("W")
    bm.to_mesh(me)
    bm.free()
    return me


n_sides = int(A["--wheel-sides"])
wheels = []
for a in axles:
    for sx in (-1, 1):
        w = bpy.data.objects.new("W", wheel_mesh(a, sx, n_sides))
        sc.collection.objects.link(w)
        wheels.append(w)
bpy.ops.object.select_all(action="DESELECT")
for w in wheels:
    w.select_set(True)
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
lp = body
lp.name = "LP"
# wheels: flat shading on the tyre edges, smooth tread
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(50))
log("total tris", tris(lp))

# ---------------------------------------------------------------- UVs and bakes
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.003)
bpy.ops.object.mode_set(mode="OBJECT")
# keep the top 6% of the atlas free for the taxi roof sign (text on its long faces, plain elsewhere)
STRIP_V = 0.94
uv = np.zeros(len(lp.data.loops) * 2, np.float32)
lp.data.uv_layers.active.data.foreach_get("uv", uv)
uv[1::2] *= STRIP_V
lp.data.uv_layers.active.data.foreach_set("uv", uv)
BAKE = int(A["--bake"])
img_c = bpy.data.images.new("bake_color", BAKE, BAKE, alpha=False)
img_m = bpy.data.images.new("bake_mask", BAKE, BAKE, alpha=False)
mat = bpy.data.materials.new("LPbake")
mat.use_nodes = True
tn = mat.node_tree.nodes.new("ShaderNodeTexImage")
mat.node_tree.nodes.active = tn
lp.data.materials.append(mat)

sc.render.engine = "CYCLES"
sc.cycles.samples = 4
bk = sc.render.bake
bk.use_selected_to_active = True
bk.cage_extrusion = 0.04
bk.max_ray_distance = 0.14
bk.margin = 8
bpy.ops.object.select_all(action="DESELECT")
hp.select_set(True)
lp.select_set(True)
bpy.context.view_layer.objects.active = lp

tn.image = img_c
bk.use_pass_direct = False
bk.use_pass_indirect = False
bk.use_pass_color = True
bpy.ops.object.bake(type="DIFFUSE")
log("baked colour")

# glass mask: dark texels above the belt line, from the HP's own diffuse texture
hm = hp.data.materials[0]
nt = hm.node_tree
dif = next(n for n in nt.nodes if n.type == "TEX_IMAGE" and "diffuse" in n.image.name.lower())
geo = nt.nodes.new("ShaderNodeNewGeometry")
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
above = nt.nodes.new("ShaderNodeMath")
above.operation = "GREATER_THAN"
above.inputs[1].default_value = float(V[:, 2].max()) * 0.56
bw = nt.nodes.new("ShaderNodeRGBToBW")
dark = nt.nodes.new("ShaderNodeMath")
dark.operation = "LESS_THAN"
dark.inputs[1].default_value = 0.22
mul = nt.nodes.new("ShaderNodeMath")
mul.operation = "MULTIPLY"
em = nt.nodes.new("ShaderNodeEmission")
outn = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
nt.links.new(geo.outputs["Position"], sep.inputs[0])
nt.links.new(sep.outputs["Z"], above.inputs[0])
nt.links.new(dif.outputs["Color"], bw.inputs[0])
nt.links.new(bw.outputs[0], dark.inputs[0])
nt.links.new(above.outputs[0], mul.inputs[0])
nt.links.new(dark.outputs[0], mul.inputs[1])
comb = nt.nodes.new("ShaderNodeCombineColor")
nt.links.new(mul.outputs[0], comb.inputs[0])
wsum = None
for a in axles:
    sy = nt.nodes.new("ShaderNodeMath"); sy.operation = "SUBTRACT"; sy.inputs[1].default_value = a["y"]
    sz = nt.nodes.new("ShaderNodeMath"); sz.operation = "SUBTRACT"; sz.inputs[1].default_value = a["r"]
    nt.links.new(sep.outputs["Y"], sy.inputs[0]); nt.links.new(sep.outputs["Z"], sz.inputs[0])
    vec = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(sy.outputs[0], vec.inputs["Y"]); nt.links.new(sz.outputs[0], vec.inputs["Z"])
    ln = nt.nodes.new("ShaderNodeVectorMath"); ln.operation = "LENGTH"
    nt.links.new(vec.outputs[0], ln.inputs[0])
    inside = nt.nodes.new("ShaderNodeMath"); inside.operation = "LESS_THAN"; inside.inputs[1].default_value = a["r"] + 0.01
    nt.links.new(ln.outputs["Value"], inside.inputs[0])
    ax = nt.nodes.new("ShaderNodeMath"); ax.operation = "ABSOLUTE"
    nt.links.new(sep.outputs["X"], ax.inputs[0])
    outx = nt.nodes.new("ShaderNodeMath"); outx.operation = "GREATER_THAN"; outx.inputs[1].default_value = a["x_in"] - 0.04
    nt.links.new(ax.outputs[0], outx.inputs[0])
    both = nt.nodes.new("ShaderNodeMath"); both.operation = "MULTIPLY"
    nt.links.new(inside.outputs[0], both.inputs[0]); nt.links.new(outx.outputs[0], both.inputs[1])
    if wsum is None:
        wsum = both
    else:
        mx = nt.nodes.new("ShaderNodeMath"); mx.operation = "MAXIMUM"
        nt.links.new(wsum.outputs[0], mx.inputs[0]); nt.links.new(both.outputs[0], mx.inputs[1]); wsum = mx
nt.links.new(wsum.outputs[0], comb.inputs[1])
nt.links.new(comb.outputs[0], em.inputs["Color"])
nt.links.new(em.outputs[0], outn.inputs["Surface"])
tn.image = img_m
bpy.ops.object.bake(type="EMIT")
log("baked glass mask")


def px(img):
    a = np.array(img.pixels[:], dtype=np.float32).reshape(BAKE, BAKE, 4)
    return a[..., :3]


col = px(img_c)                 # linear
mk = px(img_m)
glass = mk[..., 0] > 0.5
wheel = mk[..., 1] > 0.5
half = BAKE // 1024 if BAKE >= 1024 else 1


def down(a):
    if half == 1:
        return a
    h, w = a.shape[:2]
    return a.reshape(h // half, half, w // half, half, *a.shape[2:]).mean(axis=(1, 3))


def to_srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


srgb = to_srgb(col)
lum = srgb.mean(-1)
sat = srgb.max(-1) - srgb.min(-1)
paint = (lum > 0.62) & (sat < 0.10) & ~glass & ~wheel
log(f"paint texels {paint.mean():.3f} glass {glass.mean():.3f}")
ref = float(np.median(lum[paint])) if paint.any() else 0.9

# ---------------------------------------------------------------- taxi roof sign
SIGN_PX = 1024                          # final atlas size
TXT_C0, TXT_C1, TXT_R0, TXT_R1 = 0, 256, 973, 1022     # text region (pixels, row 0 = bottom)
PLN_C0, PLN_C1, PLN_R0, PLN_R1 = 280, 330, 976, 1018   # plain sign colour
SIGN_RGB = (0.97, 0.95, 0.86)
TEXT_RGB = (0.03, 0.03, 0.03)


def roof_point():
    co = np.array([v.co[:] for v in lp.data.vertices])
    sel = co[(np.abs(co[:, 0]) < 0.25) & (co[:, 1] < 0.4) & (co[:, 1] > -0.6)]
    top = sel[np.argmax(sel[:, 2])]
    return float(top[1]), float(top[2])


def add_sign(me):
    """Trapezoid roof sign (as the v12 taxi): base 0.50 x 0.14 m, top 0.44 x 0.10 m, 0.118 m tall; 12 triangles.
    The two long faces carry the 'TAKSİ' text region, the rest the plain sign colour."""
    y0, z0 = roof_point()
    z0 -= 0.006
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl = bm.loops.layers.uv.active
    lo = [(-0.25, y0 - 0.07, z0), (0.25, y0 - 0.07, z0), (0.25, y0 + 0.07, z0), (-0.25, y0 + 0.07, z0)]
    hi = [(-0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 - 0.05, z0 + 0.118), (0.22, y0 + 0.05, z0 + 0.118),
          (-0.22, y0 + 0.05, z0 + 0.118)]
    v = [bm.verts.new(c) for c in lo + hi]
    u0, u1 = TXT_C0 / SIGN_PX, TXT_C1 / SIGN_PX
    t0, t1 = TXT_R0 / SIGN_PX, TXT_R1 / SIGN_PX
    pu, pv = (PLN_C0 + PLN_C1) / 2 / SIGN_PX, (PLN_R0 + PLN_R1) / 2 / SIGN_PX
    # front face (normal -Y): seen from the front, +X is to the right
    faces = [((0, 1, 5, 4), [(u0, t0), (u1, t0), (u1 - (u1 - u0) * 0.06, t1), (u0 + (u1 - u0) * 0.06, t1)]),
             # back face (normal +Y): seen from behind, -X is to the right
             ((2, 3, 7, 6), [(u0, t0), (u1, t0), (u1 - (u1 - u0) * 0.06, t1), (u0 + (u1 - u0) * 0.06, t1)]),
             ((4, 5, 6, 7), None), ((0, 3, 2, 1), None), ((1, 2, 6, 5), None), ((3, 0, 4, 7), None)]
    for idx, uvs in faces:
        f = bm.faces.new([v[i] for i in idx])
        for k, l in enumerate(f.loops):
            l[uvl].uv = uvs[k] if uvs else (pu + 0.01 * math.cos(k * 1.57), pv + 0.01 * math.sin(k * 1.57))
        f.smooth = False
    new = bm.faces[-6:]
    bmesh.ops.triangulate(bm, faces=list(new))
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()


def text_pixels():
    """Renders 'TAKSİ' (black on the sign colour) with Workbench into an RGB array the size of the text region."""
    w, h = (TXT_C1 - TXT_C0) * 2, (TXT_R1 - TXT_R0) * 2
    ts = bpy.data.scenes.new("sign_text")
    cu = bpy.data.curves.new("t", "FONT")
    cu.body = "TAKS\u0130"
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    to = bpy.data.objects.new("t", cu)
    ts.collection.objects.link(to)
    cam = bpy.data.objects.new("tc", bpy.data.cameras.new("tc"))
    ts.collection.objects.link(cam)
    ts.camera = cam
    cam.data.type = "ORTHO"
    cam.location = (0, 0, 5)
    ts.render.engine = "BLENDER_WORKBENCH"
    ts.display.shading.light = "FLAT"
    ts.display.shading.color_type = "SINGLE"
    ts.display.shading.single_color = TEXT_RGB
    ts.display.shading.background_type = "VIEWPORT"
    ts.display.shading.background_color = SIGN_RGB
    ts.view_settings.view_transform = "Standard"
    ts.render.resolution_x, ts.render.resolution_y = w, h
    ts.render.film_transparent = False
    tm = bpy.data.meshes.new_from_object(to.evaluated_get(ts.view_layers[0].depsgraph))
    xs = [v.co.x for v in tm.vertices]
    ys = [v.co.y for v in tm.vertices]
    bpy.data.meshes.remove(tm)
    tw, th = max(xs) - min(xs), max(ys) - min(ys)
    cam.data.ortho_scale = max(tw / 0.80, th / 0.66 * w / h)
    cam.location = ((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, 5)
    path = os.path.join(OUT, "_sign_text.png")
    ts.render.filepath = path
    bpy.ops.render.render(write_still=True, scene=ts.name)
    im = bpy.data.images.load(path)
    a = np.array(im.pixels[:], np.float32).reshape(h, w, 4)[..., :3]
    a = a.reshape(h // 2, 2, w // 2, 2, 3).mean(axis=(1, 3))
    bpy.data.images.remove(im)
    os.remove(path)
    return a                                    # already sRGB (Standard view transform)


TEXT = text_pixels()
log("sign text", TEXT.shape, f"dark share {(TEXT.mean(-1) < 0.5).mean():.2f}")

# ---------------------------------------------------------------- per colour atlas + FBX
lp.data.materials.clear()
names = []
for colour in A["--colours"].split(","):
    pc = np.array(PAINT_SRGB[colour])
    rgb = srgb.copy()
    shade = np.clip(lum / ref, 0, 1.25)[..., None]
    rgb[paint] = np.clip(pc * shade[paint], 0, 1)
    alpha = np.full(lum.shape, SMOOTH["other"], np.float32)
    alpha[paint] = SMOOTH["paint_black"] if colour == "black" else SMOOTH["paint"]
    alpha[glass] = SMOOTH["glass"]
    rgba = np.concatenate([down(rgb), down(alpha)[..., None]], -1)
    rgba[int(STRIP_V * SIGN_PX) - 2:, :, :3] = SIGN_RGB
    rgba[int(STRIP_V * SIGN_PX) - 2:, :, 3] = 0.5
    rgba[TXT_R0:TXT_R1, TXT_C0:TXT_C1, :3] = TEXT
    h = rgba.shape[0]
    im = bpy.data.images.new(f"{A['--name']}_{colour}", h, h, alpha=True)
    im.colorspace_settings.name = "sRGB"
    im.alpha_mode = "CHANNEL_PACKED"
    im.pixels[:] = rgba.astype(np.float32).ravel()
    path_png = os.path.join(OUT, f"{A['--name']}_{colour}.png")
    im.filepath_raw = path_png
    im.file_format = "PNG"
    im.save()
    m = bpy.data.materials.new(f"Vehicle_{A['--name']}_{colour}")
    m.use_nodes = True
    pb = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    tx = m.node_tree.nodes.new("ShaderNodeTexImage")
    tx.image = im
    m.node_tree.links.new(tx.outputs["Color"], pb.inputs["Base Color"])
    ob = bpy.data.objects.new(f"{A['--name']}_{colour}", lp.data.copy())
    if colour == "taxi":
        add_sign(ob.data)
    ob.data.materials.clear()
    ob.data.materials.append(m)
    sc.collection.objects.link(ob)
    select_only(ob)
    path = os.path.join(OUT, f"{A['--name']}_{colour}.fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    names.append(path)
    log("wrote", path, tris(ob))

lp.data.materials.append(bpy.data.materials[f"Vehicle_{A['--name']}_white"] if "white" in A["--colours"] else mat)
bpy.data.objects.remove(hp)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"{A['--name']}.blend"))
log("DONE", len(names), "files")
