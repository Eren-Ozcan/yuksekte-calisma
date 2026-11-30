# Splits a single-mesh vehicle FBX into a body and one mesh per axle, so Unity can spin the wheels (WheelSpin).
# Run (headless):
#   blender -b --factory-startup --python Tools/Blender/vehicle_wheels.py -- "<project root>"
#       --fbx <a.fbx> [--fbx <b.fbx> ...] --out <dir> [--rename <old>=<new>] [--spokes 5] [--preview <file.png>]
#   Writes <dir>/<name>.fbx (objects Body, WheelsFront, WheelsRear) and merges the axles into <dir>/Wheels.json.
#   --preview renders a close-up review strip per model (exploded, then the front axle turned 0/36/90/180 degrees).
# Also imported by the generators (vehicles.py, vehicles_v7.py): split_file() after each near FBX is written.
#
# Wheel contract (what Unity's VehicleKit.Wheels and WheelSpin need; any future vehicle model must provide it):
# - The body and every axle are separate objects in one FBX: "Body", and "WheelsFront" / "WheelsRear" (a third axle
#   would be "WheelsRear2"; the box truck's dual rear wheels share the rear axle). Body and wheels share one material,
#   so the SRP batcher keeps them in one batch.
# - Each axle object's origin is on its axle line, centred between the wheels (x = 0); its mesh rotates about the
#   axle (Unity local +X). The left and right wheel of an axle are one mesh.
# - Wheels.json lists each model's axles in Unity axes (x right, y up, z forward, metres, origin on the ground under
#   the vehicle): the axle centre, the tyre radius and the rolling radius (axle height above the ground, used for the
#   spin), and the rim's rotational symmetry (spokes: the spin is capped below the strobe limit; 0 = no cap). Unity
#   places the axles from this file, not from the FBX node transforms (an axis conversion flipped one model before).
# - Only parts that look the same whatever their turn may stay in the body (a plain inner twin tyre). A wheel that is
#   not round (an open tread, a tyre flattened at the ground) shows its gap or flat spot turning: the split keeps
#   partial rings in the body and rounds out tyre vertices that were flattened onto the ground.
#
# How the split finds the wheels (no model-specific numbers): tyres are loose parts standing on the ground (lowest
# point within 2 cm of it) whose side view is a circle (width and height within 15 %); tyres with the same centre
# along the car make an axle. Centre and radius come from a circle fit. Then every loose part that lies entirely inside
# an axle's tyre cylinder (radius + 1 cm, between the inner and outer tyre faces) joins that axle: tread, sidewall,
# rim, spokes, hub cap. Positions, UVs and the custom normals are copied loop by loop, so the texture lines up as before.
# Units are metres; Blender axes as in the generators: front is -Y, up is +Z, origin on the ground.
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

GROUND_TOL = 0.02        # a tyre's lowest point is within this of the ground
ROUND_TOL = 0.15         # a tyre's side view: width and height within 15 %
RADIUS_RANGE = (0.2, 0.7)
CYLINDER_PAD = 0.01      # a loose part within the tyre radius plus this joins the axle
X_PAD = 0.006            # ...and between the inner and outer tyre faces plus this


def blender_to_unity(v):
    """Blender (front -Y, up +Z) to Unity (front +Z, up +Y), as the FBX export (forward -Z, up Y) and Unity's import
    (which mirrors x) map it."""
    return [-v[0], v[2], -v[1]]


def read_mesh(obj):
    """World-space vertices, polygons (vertex index lists), per-loop UVs and per-loop normals of an imported object."""
    me = obj.data
    mw = obj.matrix_world
    rot = mw.to_3x3().normalized()
    verts = [mw @ v.co for v in me.vertices]
    polys = [list(p.vertices) for p in me.polygons]
    loop_start = [p.loop_start for p in me.polygons]
    uv_layer = me.uv_layers.active.data if me.uv_layers.active else None
    uvs = [tuple(uv_layer[i].uv) for i in range(len(me.loops))] if uv_layer else None
    normals = [(rot @ Vector(n.vector)).normalized() for n in me.corner_normals]
    return verts, polys, loop_start, uvs, normals


def islands(n_verts, polys):
    parent = list(range(n_verts))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for p in polys:
        r0 = find(p[0])
        for v in p[1:]:
            r = find(v)
            if r != r0:
                parent[r] = r0
    groups = {}
    for i, p in enumerate(polys):
        groups.setdefault(find(p[0]), []).append(i)
    return list(groups.values())


def fit_circle(points):
    """Least squares circle (Kasa) through (y, z) points: centre y, centre z, radius."""
    n = len(points)
    sy = sum(p[0] for p in points) / n
    sz = sum(p[1] for p in points) / n
    suu = suv = svv = suuu = svvv = suvv = svuu = 0.0
    for y, z in points:
        u, v = y - sy, z - sz
        suu += u * u
        svv += v * v
        suv += u * v
        suuu += u * u * u
        svvv += v * v * v
        suvv += u * v * v
        svuu += v * u * u
    a = [[suu, suv], [suv, svv]]
    b = [0.5 * (suuu + suvv), 0.5 * (svvv + svuu)]
    det = a[0][0] * a[1][1] - a[0][1] * a[1][0]
    if abs(det) < 1e-12:
        return None
    uc = (b[0] * a[1][1] - b[1] * a[0][1]) / det
    vc = (a[0][0] * b[1] - a[1][0] * b[0]) / det
    r = math.sqrt(uc * uc + vc * vc + (suu + svv) / n)
    return sy + uc, sz + vc, r


def island_verts(polys, faces):
    return sorted({v for f in faces for v in polys[f]})


def find_axles(verts, polys, groups):
    """Tyres (loose parts standing on the ground, round in side view) grouped into axles by their centre along y."""
    tyres = []
    for faces in groups:
        vs = [verts[i] for i in island_verts(polys, faces)]
        lo = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
        hi = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
        dy, dz = hi.y - lo.y, hi.z - lo.z
        if lo.z > GROUND_TOL or dz <= 0 or abs(dy - dz) > ROUND_TOL * dz or hi.x - lo.x > 0.45:
            continue
        if min(abs(lo.x), abs(hi.x)) < 0.3 or lo.x * hi.x < 0:
            continue                       # one side of the car, away from the centre line
        # Concentric rings: the fit of all points finds their common centre; the outer ring gives the radius.
        pts = [(v.y, v.z) for v in vs if v.z > 1e-3]
        fit = fit_circle(pts)
        if fit is None:
            continue
        cy, cz, _ = fit
        r = max(math.hypot(v.y - cy, v.z - cz) for v in vs if v.z > 1e-3)
        outer = [(v.y, v.z) for v in vs if v.z > 1e-3 and math.hypot(v.y - cy, v.z - cz) > 0.99 * r]
        fit2 = fit_circle(outer) if len(outer) >= 6 else None
        if fit2 is not None:
            cy, cz, r = fit2
        if not RADIUS_RANGE[0] <= r <= RADIUS_RANGE[1]:
            continue
        tyres.append({"y": cy, "z": cz, "r": r, "xin": min(abs(lo.x), abs(hi.x)), "xout": max(abs(lo.x), abs(hi.x)),
                      "side": 1 if hi.x > 0 else -1})
    axles = []
    for t in sorted(tyres, key=lambda t: t["y"]):
        for a in axles:
            if abs(a["tyres"][0]["y"] - t["y"]) < 0.1:
                a["tyres"].append(t)
                break
        else:
            axles.append({"tyres": [t]})
    out = []
    for a in axles:
        ts = a["tyres"]
        sides = {t["side"] for t in ts}
        if sides != {-1, 1}:
            print(f"[Wheels]   skipped a one-sided tyre group at y {ts[0]['y']:.3f}")
            continue
        out.append({"y": sum(t["y"] for t in ts) / len(ts), "z": sum(t["z"] for t in ts) / len(ts),
                    "r": max(t["r"] for t in ts), "xin": min(t["xin"] for t in ts), "xout": max(t["xout"] for t in ts),
                    "tyres": len(ts)})
    return out


def open_tread(verts, polys, faces, axle):
    """The tread faces of a loose part (on the tyre's outer radius, facing outwards from the axle) when they do not go
    all the way round, e.g. the inner twin tyre of a dual wheel, built with its lower tread only: turning them would
    show the gap. A plain tread looks the same turned or not, so these stay in the body. Empty if the tread is whole."""
    tread = []
    angles = []
    for f in faces:
        vs = [verts[i] for i in polys[f]]
        if min(math.hypot(v.y - axle["y"], v.z - axle["z"]) for v in vs) < 0.85 * axle["r"]:
            continue
        n = Vector((0.0, 0.0, 0.0))
        for a, b in zip(vs, vs[1:] + vs[:1]):
            n += a.cross(b)
        if n.length < 1e-9 or abs(n.normalized().x) > 0.5:
            continue                       # a side disc, not tread
        tread.append(f)
        angles += [math.atan2(v.z - axle["z"], v.y - axle["y"]) for v in vs]
    if not tread:
        return []
    angles.sort()
    gaps = [b - a for a, b in zip(angles, angles[1:])] + [angles[0] + 2 * math.pi - angles[-1]]
    return tread if max(gaps) > math.radians(45) else []


def classify(verts, polys, groups, axles):
    """Axle index (or -1 for the body) per polygon."""
    owner = [-1] * len(polys)
    for faces in groups:
        vs = [verts[i] for i in island_verts(polys, faces)]
        for k, a in enumerate(axles):
            inside = all(math.hypot(v.y - a["y"], v.z - a["z"]) <= a["r"] + CYLINDER_PAD
                         and a["xin"] - X_PAD <= abs(v.x) <= a["xout"] + X_PAD for v in vs)
            if not inside:
                continue
            keep = set(open_tread(verts, polys, faces, a))
            if keep:
                print(f"[Wheels]   axle {k}: an open tread ({len(keep)} faces) stays in the body")
            for f in faces:
                if f not in keep:
                    owner[f] = k
            break
    return owner


def round_out(verts, polys, owner, axles):
    """Tyre vertices flattened onto the ground (a contact patch) go back onto their ring: turned, a flat spot would
    roll round. Returns the indices moved."""
    moved = set()
    for k, a in enumerate(axles):
        vids = sorted({v for i, p in enumerate(polys) if owner[i] == k for v in p})
        for vi in vids:
            v = verts[vi]
            if v.z > 1e-4:
                continue
            ring = [math.hypot(verts[o].y - a["y"], verts[o].z - a["z"]) for o in vids
                    if o != vi and abs(abs(verts[o].x) - abs(v.x)) < 5e-4 and verts[o].z > 0.01]
            if not ring:
                continue
            ring.sort()
            r = ring[len(ring) // 2]
            d = Vector((0.0, v.y - a["y"], v.z - a["z"]))
            if d.length < 1e-6 or d.length >= r - 1e-4:
                continue
            d.normalize()
            verts[vi] = Vector((v.x, a["y"] + d.y * r, a["z"] + d.z * r))
            moved.add(vi)
    return moved


def build_object(name, verts, polys, loop_start, uvs, normals, faces, origin, material):
    """A new object of the given polygons, vertices relative to origin, UVs and custom normals copied per loop."""
    remap = {}
    new_verts = []
    new_polys = []
    loop_uvs = []
    loop_normals = []
    for f in faces:
        p = polys[f]
        idx = []
        for j, v in enumerate(p):
            if v not in remap:
                remap[v] = len(new_verts)
                new_verts.append(verts[v] - origin)
            idx.append(remap[v])
            li = loop_start[f] + j
            loop_uvs.append(uvs[li] if uvs else (0.0, 0.0))
            loop_normals.append(normals[li])
        new_polys.append(idx)
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in new_verts], [], new_polys)
    me.validate(clean_customdata=False)
    uv = me.uv_layers.new(name="UVMap")
    for i, l in enumerate(me.loops):
        uv.data[i].uv = loop_uvs[i]
    for p in me.polygons:
        p.use_smooth = True
    me.normals_split_custom_set([tuple(n) for n in loop_normals])
    if material is not None:
        me.materials.append(material)
    obj = bpy.data.objects.new(name, me)
    obj.location = origin
    bpy.context.scene.collection.objects.link(obj)
    return obj


def write_fbx(objs, path):
    """Same export settings as the generators (vehicles.py, vehicles_v7.py)."""
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before and o.type == "MESH"]


def axle_names(n):
    return ["WheelsFront"] + ["WheelsRear" + ("" if i == 0 else str(i + 1)) for i in range(n - 1)]


def loop_keys(objs):
    """Per-loop normals keyed by (position, uv) in Blender world space, for the round-trip check."""
    keys = {}
    for o in objs:
        verts, polys, loop_start, uvs, normals = read_mesh(o)
        for f, p in enumerate(polys):
            for j, v in enumerate(p):
                li = loop_start[f] + j
                k = (tuple(round(c, 3) for c in verts[v]), tuple(round(c, 4) for c in uvs[li]))
                keys.setdefault(k, []).append(normals[li])
    return keys


def unmatched(want, got):
    """Loops of `want` without a loop of `got` at the same position and UV (within one rounding step: a value on a
    rounding boundary may land in the next key) whose normal is within about 3 degrees."""
    count = 0
    steps = (-1, 0, 1)
    for k, normals in want.items():
        pool = list(got.get(k, []))
        for n in normals:
            best = max(range(len(pool)), key=lambda i: pool[i].dot(n), default=None)
            if best is not None and pool[best].dot(n) > 0.998:
                pool.pop(best)
                continue
            near = [m for dx in steps for dy in steps for dz in steps for du in steps for dv in steps
                    for m in got.get(((round(k[0][0] + dx * 1e-3, 3), round(k[0][1] + dy * 1e-3, 3), round(k[0][2] + dz * 1e-3, 3)),
                                      (round(k[1][0] + du * 1e-4, 4), round(k[1][1] + dv * 1e-4, 4))), [])]
            if not any(m.dot(n) > 0.998 for m in near):
                count += 1
    return count


def split_file(src, out_dir, name=None, spokes=5, verify=True):
    """Splits one single-mesh vehicle FBX into out_dir/<name>.fbx and merges its axles into out_dir/Wheels.json.
    Returns the record written to the JSON, or None if no axle was found (the file is then not written)."""
    name = name or os.path.splitext(os.path.basename(src))[0]
    objs = import_fbx(src)
    if len(objs) != 1:
        raise RuntimeError(f"{src}: expected one mesh, found {len(objs)}")
    obj = objs[0]
    material = obj.data.materials[0] if obj.data.materials else None
    verts, polys, loop_start, uvs, normals = read_mesh(obj)
    groups = islands(len(verts), polys)
    axles = find_axles(verts, polys, groups)
    if len(axles) < 2:
        print(f"[Wheels] {name}: found {len(axles)} axles, not split")
        bpy.data.objects.remove(obj)
        return None
    owner = classify(verts, polys, groups, axles)
    original = [v.copy() for v in verts]
    moved = round_out(verts, polys, owner, axles)
    names = axle_names(len(axles))
    made = [build_object("Body", verts, polys, loop_start, uvs, normals,
                         [i for i, o in enumerate(owner) if o == -1], Vector((0, 0, 0)), material)]
    record = {"name": name, "axles": []}
    for k, a in enumerate(axles):
        faces = [i for i, o in enumerate(owner) if o == k]
        origin = Vector((0.0, a["y"], a["z"]))
        made.append(build_object(names[k], verts, polys, loop_start, uvs, normals, faces, origin, material))
        tris = sum(len(polys[f]) - 2 for f in faces)
        print(f"[Wheels] {name} {names[k]}: centre y {a['y']:.4f} z {a['z']:.4f}, tyre radius {a['r']:.4f}, "
              f"tyre faces |x| {a['xin']:.3f}..{a['xout']:.3f}, {a['tyres']} tyres, {len(faces)} faces, {tris} triangles")
        record["axles"].append({"mesh": names[k], "centre": [round(c, 5) for c in blender_to_unity(origin)],
                                "tyreRadius": round(a["r"], 5), "rollingRadius": round(a["z"], 5), "spokes": spokes})
    body_tris = sum(len(polys[i]) - 2 for i, o in enumerate(owner) if o == -1)
    print(f"[Wheels] {name}: body {body_tris} triangles, rounded out {len(moved)} flattened tyre vertices "
          f"(largest move {max([(verts[i] - original[i]).length for i in moved], default=0.0) * 1000:.1f} mm)")
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, name + ".fbx")
    write_fbx(made, path)
    if verify:
        # Round trip: the split file must hold the same loops (position, UV, normal) as the source, axles put back at
        # their centres; only the rounded-out vertices may differ.
        back = import_fbx(path)
        got = loop_keys(back)
        src_objs = [obj]
        want = loop_keys(src_objs)
        missing = unmatched(want, got)
        moved_loops = sum(1 for f, p in enumerate(polys) for v in p if v in moved)
        print(f"[Wheels] {name}: round trip {sum(len(n) for n in want.values())} loops, {missing} differ "
              f"(rounded-out vertices own {moved_loops}){'' if missing <= moved_loops else '  MISMATCH'}")
        record["roundTripMismatch"] = max(0, missing - moved_loops)
        for o in back:
            bpy.data.objects.remove(o)
    for o in made:
        bpy.data.objects.remove(o)
    bpy.data.objects.remove(obj)
    json_path = os.path.join(out_dir, "Wheels.json")
    data = {"models": []}
    if os.path.exists(json_path):
        with open(json_path, "r", encoding="utf-8") as f:
            data = json.load(f)
    data["models"] = [m for m in data["models"] if m["name"] != name]
    data["models"].append({k: v for k, v in record.items() if k != "roundTripMismatch"})
    data["models"].sort(key=lambda m: m["name"])
    with open(json_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, indent=1)
        f.write("\n")
    print(f"[Wheels] {name} -> {path}")
    return record


# ---- Preview: one strip per model, close to the front wheel, so the split and the pivot can be judged ----
def preview(paths, textures, out):
    import numpy as np
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 32
    tw, th = 480, 360
    scene.render.resolution_x, scene.render.resolution_y = tw, th
    world = bpy.data.worlds.new("Review")
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.62, 0.65, 0.70, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.0
    sun.rotation_euler = (math.radians(50), 0, math.radians(-60))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    ground = bpy.data.meshes.new("Ground")
    ground.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
    gobj = bpy.data.objects.new("Ground", ground)
    gm = bpy.data.materials.new("Asphalt")
    gm.use_nodes = True
    next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.1, 0.1, 0.105, 1)
    ground.materials.append(gm)
    scene.collection.objects.link(gobj)

    def textured(path):
        img = bpy.data.images.load(path, check_existing=True)
        mat = bpy.data.materials.new("Tex_" + os.path.basename(path))
        mat.use_nodes = True
        t = mat.node_tree
        b = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
        tex = t.nodes.new("ShaderNodeTexImage")
        tex.image = img
        tex.interpolation = "Closest" if max(img.size) <= 128 else "Linear"
        t.links.new(tex.outputs["Color"], b.inputs["Base Color"])
        inv = t.nodes.new("ShaderNodeMath")
        inv.operation = "SUBTRACT"
        inv.inputs[0].default_value = 1.0
        t.links.new(tex.outputs["Alpha"], inv.inputs[1])
        t.links.new(inv.outputs[0], b.inputs["Roughness"])
        return mat

    def aim(at):
        cam.rotation_euler = (at - cam.location).to_track_quat("-Z", "Y").to_euler()

    columns = ["exploded", "front 0", "front 36", "front 90", "front 180"]
    grid = np.zeros((th * len(paths), tw * len(columns), 4), dtype=np.float32)
    tmp = os.path.join(os.path.dirname(out), "_wheels_tile.png")
    loaded = []
    for i, path in enumerate(paths):
        objs = import_fbx(path)
        mat = textured(textures[min(i, len(textures) - 1)])
        for o in objs:
            o.data.materials.clear()
            o.data.materials.append(mat)
        loaded.append(objs)
    for r, objs in enumerate(loaded):
        for other in loaded:
            for o in other:
                o.hide_render = other is not objs
        body = next(o for o in objs if o.name.startswith("Body"))
        wheels = sorted([o for o in objs if o.name.startswith("Wheels")], key=lambda o: o.matrix_world.translation.y)
        front = wheels[0]
        rest = {o: (o.location.copy(), o.rotation_euler.copy(), o.matrix_world.copy()) for o in wheels}
        fc = front.matrix_world.translation.copy()
        for c, label in enumerate(columns):
            for o in wheels:
                o.matrix_world = rest[o][2]
            if label == "exploded":
                # Wheels pulled out sideways and up: each axle is one object, pivot (its origin) on the axle.
                for o in wheels:
                    o.matrix_world = Matrix.Translation((0, 0, 0.9)) @ rest[o][2]
                lo_y = min(v.co.y for v in body.data.vertices)
                hi_y = max(v.co.y for v in body.data.vertices)
                cam.data.lens = 30
                cam.location = Vector((5.2, fc.y + (hi_y - lo_y) * 0.2 - 3.0, 2.6))
                aim(Vector((0.0, (lo_y + hi_y) / 2, 0.8)))
            else:
                angle = float(label.split()[1])
                # Turned about the axle (Blender local X), as Unity's WheelSpin does: forward roll.
                front.matrix_world = rest[front][2] @ Matrix.Rotation(math.radians(-angle), 4, "X")
                cam.data.lens = 50
                cam.location = fc + Vector((2.4, -0.6, 0.35))
                aim(fc + Vector((0.4, 0.0, 0.0)))
            scene.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(tmp)
            px = np.array(img.pixels[:], dtype=np.float32).reshape(th, tw, 4)
            bpy.data.images.remove(img)
            y0 = (len(loaded) - 1 - r) * th
            grid[y0:y0 + th, c * tw:(c + 1) * tw] = px
        for o in wheels:
            o.matrix_world = rest[o][2]
    if os.path.exists(tmp):
        os.remove(tmp)
    img = bpy.data.images.new("wheels", tw * len(columns), th * len(paths), alpha=True)
    img.pixels = grid.ravel().tolist()
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    print("[Wheels] Preview:", out, "columns:", ", ".join(columns))


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

    def values(flag):
        return [args[i + 1] for i, a in enumerate(args) if a == flag]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    out_dir = values("--out")[0] if values("--out") else None
    spokes = int(values("--spokes")[0]) if values("--spokes") else 5
    renames = dict(r.split("=", 1) for r in values("--rename"))
    written = []
    textures = []
    for src in values("--fbx"):
        base = os.path.splitext(os.path.basename(src))[0]
        name = renames.get(base, base)
        rec = split_file(src, out_dir, name, spokes)
        if rec is not None:
            written.append(os.path.join(out_dir, name + ".fbx"))
            own = os.path.join(os.path.dirname(src), base + ".png")
            textures.append(own if os.path.exists(own) else os.path.join(os.path.dirname(src), "VehiclePalette.png"))
    if values("--preview") and written:
        preview(written, textures, values("--preview")[0])


if __name__ == "__main__":
    main()
