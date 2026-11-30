# Builds the street vehicles of the Working at Height scene in Blender, from code, and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/vehicles.py -- <project root> [--out <dir>] [--quick]
# Output: Assets/Models/Vehicles/<model>_<colour>.fbx, LOD1/<model>_<colour>.fbx, VehiclePalette.png (or the --out
# folder), Wheeled/<model>_<colour>.fbx and Wheeled/Wheels.json (the near mesh split into a body and one mesh per axle
# for moving vehicles, by vehicle_wheels.py), and a contact sheet per view in Logs/blender/<sheet>_<view>.png.
# Warning: it still builds the v6 Sedan_* and Taxi_taxi; use --out to a staging folder and copy only the v6 kinds.
#
# Car bodies are lofted from cross-sections along the side outline, smoothed by one subdivision level, with the wheel
# arches cut by booleans. The greenhouse is cut by planes wherever a colour changes (side glass following the roof
# line, black B-pillars and window seals, windscreen and rear window with a dark frit border), so glass edges are
# straight lines instead of face-centre staircases. Lights, grilles, intakes and shut lines are thin shells laid on
# the curved panels by ray casts, a few millimetres proud and with no side walls, so they read as flush parts of the
# body. Headlights and tail lights wrap round the corners ("Wrap": rays aimed at a pivot inside the car), long and slim,
# swept back along the wing to the bonnet shut line. Where a decimated panel turns sharply between two ray hits the shell
# gets just enough extra lift that its straight edges stay out of the paint. Number plates are flat, as real ones are.
# Tyres stand flush with the body side under flared haunches (cars keep a slight arch lip, the van does not). Wheels
# have 24 sides: a sidewall, a tread, a rim lip and five broad spokes over a dark dish, and a round hub cap.
# The far version (LOD1) starts from a coarse body without glass frames and small details, is reduced by a planar
# dissolve that never moves a vertex (colour boundaries stay straight) and only then by a small collapse; its mirrors
# (one box) and 10-sided wheels are added after the reduction so they keep their shape.
# The box truck has a tilt cab with rounded corners (bevel weights), a raked windscreen over the upper 45 % of the front,
# a narrow grille band, a door with shut lines and a framed window, and a cab step.
# Rears (v6): a separate wraparound bumper shell cast round the tail (shadow gap on top, rounded bulge, black lower
# band, tuck-under towards the floor; the van's is black plastic with a step), tail lamps as framed clusters (dark
# housing, lens standing out of it, tiles for smoked band, brake, tail and reverse lenses, a dark gap where the lamp
# crosses the boot or tailgate shut line), plates on a dark holder, bumper-corner reflectors, a fog lamp and an exhaust
# tip, a hatch roof spoiler with a high brake light and a wiper, a boot-lid chrome strip on the sedan, and on the van a
# stronger plan taper at the tail, D-pillar lamps, a door handle recess and a high brake light. The box truck has
# housed lamp clusters, corner reflectors, a rear portal with hinges and lock rods, and mud flaps.
# Older versions: Tools/Blender/previous/vehicles_v1.py (extruded silhouettes), vehicles_v2.py (lofted body, box
# lights), vehicles_v3.py (lights and plates as raised boxes with walls, coupe-like sedan, minivan-like hatchback),
# vehicles_v5.py (v5 fronts; rears were flat slabs with strip lamps and plate bumpers).
#
# Every vehicle is one mesh with one material: faces are coloured by pointing their UVs at a cell of a small palette
# texture (paint, glass, tyre, rim, plastic, lights, plates). Alpha in the palette is smoothness (wet paint and glass
# shine, tyres stay matte). One draw call per vehicle on Quest.
#
# Shapes follow the reference repo (C:\Projects\turkey-street-references): common Turkish street vehicles are white,
# grey and dark hatchbacks and sedans, yellow Istanbul taxis, Doblo/Caddy-type high-roof vans and light box trucks.
# Generic shapes only; no brand is copied. Units are metres; front is -Y in Blender, which is +Z in Unity.
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import vehicle_wheels  # noqa: E402  (Tools/Blender/vehicle_wheels.py: splits the wheels off for WheelSpin)

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0] if ARGS and not ARGS[0].startswith("--") else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "Vehicles")
# Options after the project root:
#   --out <dir>        write the FBX files, LOD1/ and the palette there instead of Assets/Models/Vehicles
#   --quick            build only the five preview kinds and render the contact sheet; no FBX
#   --sheet <prefix>   contact sheet file prefix in Logs/blender (default vehicles_v6)
#   --views <a,b>      render only these contact sheet views
#   --kinds <a,b>      with --quick: build and preview only these vehicles (e.g. Van_white)
if "--out" in ARGS:
    OUT = os.path.abspath(ARGS[ARGS.index("--out") + 1])
QUICK = "--quick" in ARGS
if QUICK and "--out" not in ARGS:
    OUT = os.path.join(ROOT, "Logs", "blender", "vehicles_staging")  # a preview run never touches Assets
SHEET = ARGS[ARGS.index("--sheet") + 1] if "--sheet" in ARGS else "vehicles_v6"
ONLY_VIEWS = ARGS[ARGS.index("--views") + 1].split(",") if "--views" in ARGS else None  # e.g. --views front,side
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(PREVIEW, exist_ok=True)

# ---- Palette: 8 x 4 cells of 8 px; RGB = colour, A = smoothness ----
# Cell position is dict order: new cells are only ever appended (row 3), never inserted.
CELL = 8
COLS, ROWS = 8, 4
PALETTE = {
    # paints (row 0)
    "white": ((0.86, 0.87, 0.87), 0.78),
    "silver": ((0.55, 0.57, 0.59), 0.80),
    "black": ((0.05, 0.05, 0.06), 0.82),
    "blue": ((0.08, 0.16, 0.36), 0.80),
    "red": ((0.52, 0.06, 0.05), 0.80),
    "taxi": ((0.95, 0.72, 0.05), 0.78),
    "green": ((0.16, 0.26, 0.20), 0.78),
    "beige": ((0.70, 0.64, 0.52), 0.75),
    # fixed parts (row 1)
    "glass": ((0.07, 0.08, 0.095), 0.86),     # less of a mirror: from above it reads as glass, not sky
    "tyre": ((0.035, 0.035, 0.035), 0.20),
    "rim": ((0.55, 0.56, 0.58), 0.70),
    "plastic": ((0.07, 0.07, 0.075), 0.35),
    "chrome": ((0.75, 0.76, 0.78), 0.90),
    "headlight": ((0.92, 0.93, 0.95), 0.95),
    "taillight": ((0.55, 0.03, 0.03), 0.90),
    "indicator": ((0.95, 0.45, 0.05), 0.90),
    # row 2
    "plate": ((0.93, 0.93, 0.92), 0.40),
    "plateblue": ((0.05, 0.15, 0.55), 0.40),
    "underside": ((0.025, 0.025, 0.025), 0.10),
    "cargo_white": ((0.88, 0.88, 0.86), 0.55),
    "cargo_blue": ((0.12, 0.25, 0.50), 0.55),
    "cargo_grey": ((0.45, 0.47, 0.48), 0.50),
    "taxisign": ((0.95, 0.95, 0.90), 0.50),
    "chassis": ((0.12, 0.12, 0.12), 0.30),
    # row 3 (added with the v3 detail pass)
    "trim": ((0.02, 0.02, 0.022), 0.60),        # window seals, B-pillars, frit border, shut lines, grille
    "reverse": ((0.78, 0.78, 0.80), 0.95),      # reverse-light lens
    "lamp_inner": ((0.32, 0.33, 0.35), 0.92),   # headlamp reflector behind the clear lens
    "rim_dark": ((0.09, 0.09, 0.10), 0.40),     # wheel dish between the spokes
    "sidewall": ((0.065, 0.065, 0.065), 0.25),  # tyre sidewall, a shade lighter than the tread
    "plate_text": ((0.03, 0.03, 0.035), 0.30),  # characters on the number plate
    "drl": ((1.0, 1.0, 1.0), 0.98),             # daytime running light strip
    "brakelight": ((0.78, 0.06, 0.05), 0.92),   # bright inner band of the tail cluster
}
NAMES = list(PALETTE.keys())


def write_palette():
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("VehiclePalette", w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for name in PALETTE_NAMES:
        (r, g, b), a = PALETTE[name]
        i = PALETTE_NAMES.index(name)
        cx, cy = i % COLS, i // COLS
        for y in range(CELL):
            for x in range(CELL):
                # Blender images start at the bottom row.
                yy = (ROWS - 1 - cy) * CELL + y
                xx = cx * CELL + x
                k = (yy * w + xx) * 4
                px[k:k + 4] = [r, g, b, a]
    img.pixels = px
    img.filepath_raw = os.path.join(OUT, "VehiclePalette.png")
    img.file_format = "PNG"
    img.save()
    return img


# ---- Mesh building with bmesh; each face carries a part index in an int layer ----
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")
        # Faces whose winding is set by hand (open shells: decals, strips, spokes); normals are not recalculated.
        self.fixed = self.bm.faces.layers.int.new("fixed")

    def faces_from(self, verts_faces, part):
        verts, faces = verts_faces
        vs = [self.bm.verts.new(v) for v in verts]
        made = []
        for f in faces:
            try:
                face = self.bm.faces.new([vs[i] for i in f])
                face[self.part] = NAMES.index(part)
                made.append(face)
            except ValueError:
                pass
        return made

    def face(self, verts, part, facing):
        """A face on existing verts, wound so its normal points along facing; kept out of normal recalculation."""
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.normal_update()
        if f.normal.dot(facing) < 0:
            f.normal_flip()
        f[self.part] = NAMES.index(part)
        f[self.fixed] = 1
        return f

    def box(self, center, size, part, bevel=0.0, yaw=0.0, pitch=0.0, segments=2):
        """An axis box, optionally turned about Z (yaw) and then tilted about X (pitch), around its centre.
        With flat set (far versions), a box thinner than 1 cm along Y is only its outer face (front or rear)."""
        sx, sy, sz = (s / 2 for s in size)
        if getattr(self, "flat", False) and size[1] <= 0.01 and not yaw and not pitch:
            out = -1 if center[1] < 0 else 1
            y = center[1] + out * sy
            vs = [self.bm.verts.new((center[0] + u * sx, y, center[2] + v * sz))
                  for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            self.face(vs, part, Vector((0, out, 0)))
            return
        rot = Matrix.Rotation(yaw, 3, "Z") @ Matrix.Rotation(pitch, 3, "X")
        c = Vector(center)
        verts = [tuple(c + rot @ Vector((x * sx, y * sy, z * sz)))
                 for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        made = self.faces_from((verts, faces), part)
        if bevel > 0:
            edges = list({e for f in made for e in f.edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=segments, affect="EDGES", profile=0.5)
        return made

    def extrude_profile(self, profile, width, part):
        """Side silhouette in (forward, up) extruded across the width (X). Forward maps to -Y (front is -Y)."""
        n = len(profile)
        left = [self.bm.verts.new((-width / 2, -p[0], p[1])) for p in profile]
        right = [self.bm.verts.new((width / 2, -p[0], p[1])) for p in profile]
        faces = []
        faces.append(self.bm.faces.new(left))
        faces.append(self.bm.faces.new(list(reversed(right))))
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new([left[i], left[j], right[j], right[i]]))
        for f in faces:
            f[self.part] = NAMES.index(part)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        return faces, left + right

    def to_object(self, name, paint):
        mesh = bpy.data.meshes.new(name)
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces if not f[self.fixed]])
        # Underside faces that point down are never seen: the trainee looks down on the street from 9 m and the cars
        # stand on the ground (audit 2026-12-09, about 4k triangles over the scene). Arch liners and the inner tyre
        # discs face sideways and stay.
        self.bm.normal_update()
        under = NAMES.index("underside")
        hidden = [f for f in self.bm.faces if f[self.part] == under and f.normal.z < -0.7]
        if hidden:
            bmesh.ops.delete(self.bm, geom=hidden, context="FACES_ONLY")
        uv = self.bm.loops.layers.uv.new("UVMap")
        for f in self.bm.faces:
            part = NAMES[f[self.part]]
            if part == "paint":
                part = paint
            u, v = cell_uv(part)
            for loop in f.loops:
                loop[uv].uv = (u, v)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces)
        # Smooth curved panels; hard edges at real corners (over 40 degrees) and where two parts meet (paint to glass,
        # body to bumper insert), where long triangles would otherwise smear one part's shading into the other.
        for f in self.bm.faces:
            f.smooth = True
        for e in self.bm.edges:
            if len(e.link_faces) != 2:
                e.smooth = False
                continue
            fa, fb = e.link_faces
            e.smooth = fa[self.part] == fb[self.part] and e.calc_face_angle(0.0) <= math.radians(40)
        counts = {}
        for f in self.bm.faces:
            k = NAMES[f[self.part]]
            counts[k] = counts.get(k, 0) + 1
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj["parts"] = ", ".join(f"{k} {v}" for k, v in sorted(counts.items(), key=lambda kv: -kv[1]))
        return obj


NAMES.insert(0, "paint")  # placeholder part, replaced by the colour at export
PALETTE_NAMES = NAMES[1:]


def cell_uv(name):
    i = PALETTE_NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


def envelope(profile_top, x):
    """Height of the body's upper outline at x: the highest crossing of the profile polyline."""
    best = None
    for (x0, z0), (x1, z1) in zip(profile_top, profile_top[1:]):
        lo, hi = min(x0, x1), max(x0, x1)
        if lo - 1e-6 <= x <= hi + 1e-6:
            z = z0 if abs(x1 - x0) < 1e-6 else z0 + (z1 - z0) * (x - x0) / (x1 - x0)
            if abs(x1 - x0) < 1e-6:
                z = max(z0, z1)
            best = z if best is None else max(best, z)
    return best if best is not None else profile_top[0][1]


def smoothstep(e0, e1, v):
    t = min(1.0, max(0.0, (v - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def simplify(points, eps):
    """Ramer-Douglas-Peucker on a 2D polyline."""
    if len(points) < 3:
        return points
    (x0, z0), (x1, z1) = points[0], points[-1]
    dx, dz = x1 - x0, z1 - z0
    ln = math.hypot(dx, dz) or 1e-9
    far, idx = 0.0, 0
    for i, (x, z) in enumerate(points[1:-1], 1):
        d = abs(dz * (x - x0) - dx * (z - z0)) / ln
        if d > far:
            far, idx = d, i
    if far < eps:
        return [points[0], points[-1]]
    return simplify(points[:idx + 1], eps)[:-1] + simplify(points[idx:], eps)


def cut(b, co, no, sel=None):
    """Bisect the painted faces (optionally only those passing sel) by a plane. Flat cuts add no shading."""
    b.bm.normal_update()
    paint = NAMES.index("paint")
    faces = [f for f in b.bm.faces if f[b.part] == paint and (sel is None or sel(f))]
    if not faces:
        return
    geom = list({x for f in faces for x in list(f.verts) + list(f.edges) + [f]})
    bmesh.ops.bisect_plane(b.bm, geom=geom, plane_co=co, plane_no=no)


def car_body(b, s, ratio=None):
    """
    A lofted body: cross-sections along the car (rounded sills, the widest point low on the doors, a shoulder at the
    belt line and a greenhouse that leans in towards the roof) following the side outline, smoothed by one level of
    subdivision, with the wheel arches cut out by booleans. Panels curve the way a real car's do instead of being an
    extruded silhouette. Then the greenhouse is cut and coloured (see the file header).
    s: the model's spec (see hatchback()).
    """
    L, W, profile_top, belt = s["L"], s["W"], s["top"], s["belt"]
    wheelbase, wheel_r, tumble = s["wheelbase"], s["wheel_r"], s.get("tumble", 0.84)
    ground = 0.17
    xmin, xmax = min(p[0] for p in profile_top), max(p[0] for p in profile_top)
    end_z = {xmin: min(p[1] for p in profile_top if abs(p[0] - xmin) < 0.05),
             xmax: min(p[1] for p in profile_top if abs(p[0] - xmax) < 0.05)}
    centres = (-wheelbase / 2, wheelbase / 2)
    arch_r = s["arch_r"]
    zc = wheel_r
    # Subdivision pulls the cage in; the cage is built a little larger so the smooth body keeps the outline.
    grow = 0.04
    # Stations: a few spread along the car plus every break of the side outline (bonnet to windscreen, windscreen to
    # roof, roof to tailgate), so subdivision keeps those creases instead of melting them.
    n_st = 9
    xs = [xmin - grow + (xmax - xmin + 2 * grow) * (1 - math.cos(math.pi * i / (n_st - 1))) / 2 for i in range(n_st)]
    xs += [p[0] for p in profile_top if xmin + 0.15 < p[0] < xmax - 0.15]
    # Stations over each axle and either side of it carry the wheel-arch flare.
    xs += [c + d for c in centres for d in (-0.42, 0.0, 0.42)]
    xs.sort()
    merged = [xs[0]]
    for x in xs[1:]:
        if x - merged[-1] > 0.06:
            merged.append(x)
    merged[-1] = xs[-1]
    xs = merged
    top = max(p[1] for p in profile_top)

    def zt_of(x):
        return envelope(profile_top, min(xmax, max(xmin, x))) + grow

    def bottom(x):
        z = ground - grow * 0.5
        z = max(z, ground + (end_z[xmax] - ground) * smoothstep(xmax - 0.6, xmax, x))
        z = max(z, ground + (end_z[xmin] - ground) * smoothstep(xmin + 0.6, xmin, x))
        return z

    def plan(x):
        """Half width seen from above: corners round in towards both bumpers (the van's tail more so)."""
        taper, ln = s.get("rear_taper", (0.11, 0.65)) if x < 0 else (0.11, 0.65)
        s_ = max(0.0, (abs(x) - (L / 2 - ln)) / ln)
        flare = sum(s.get("flare", 0.012) * math.exp(-((x - c) / 0.38) ** 2) for c in centres)
        return (W / 2 + grow) * (1.0 - taper * s_ ** 2.5) + flare

    loops = []
    for x in xs:
        zt = zt_of(x)
        zb = min(bottom(x), zt - 0.1)
        w = plan(x)
        zbelt = min(belt, zt - 0.05)
        g = smoothstep(belt - 0.02, belt + 0.2, zt)   # 0 over the bonnet and boot, 1 along the cabin
        h = zbelt - zb
        # Sides stand nearly upright from the sill (a real car tucks in only a few centimetres at the bottom).
        half = [(0.0, zb), (w * 0.93, zb), (w * 0.99, zb + h * 0.28), (w * 1.0, zb + h * 0.62), (w * 0.985, zbelt)]
        hood = [(w * 0.94, zbelt + 0.5 * (zt - zbelt)), (w * 0.8, zt - 0.008), (w * 0.4, zt)]
        cabin = [(w * 0.955, zbelt + 0.03), (w * tumble, zt - 0.07), (w * tumble * 0.88, zt - 0.012)]
        for (hy, hz), (cy, cz) in zip(hood, cabin):
            half.append((hy + (cy - hy) * g, hz + (cz - hz) * g))
        half.append((0.0, zt))
        loops.append(half + [(-y, z) for y, z in reversed(half[1:-1])])
    cage = bmesh.new()
    rings = [[cage.verts.new((y, -x, z)) for y, z in loop] for x, loop in zip(xs, loops)]
    n = len(rings[0])
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            cage.faces.new([r0[i], r0[j], r1[j], r1[i]])
    # Close the ends with quads (a strip of rows) so subdivision stays smooth: pair the loop's two sides.
    for ring in (rings[0], rings[-1]):
        m = n // 2
        for i in range(1, m - 1):
            q = [ring[i], ring[i + 1], ring[n - i - 1], ring[n - i]]
            cage.faces.new(q)
        cage.faces.new([ring[0], ring[1], ring[n - 1]])
        cage.faces.new([ring[m - 1], ring[m], ring[m + 1]])
    bmesh.ops.recalc_face_normals(cage, faces=cage.faces[:])
    me = bpy.data.meshes.new("cage")
    cage.to_mesh(me)
    cage.free()
    ob = bpy.data.objects.new("cage", me)
    bpy.context.scene.collection.objects.link(ob)
    sub = ob.modifiers.new("Sub", "SUBSURF")
    sub.levels = sub.render_levels = 1
    cutters = []
    for xc in centres:
        bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=arch_r, depth=W * 2, location=(0, -xc, zc),
                                            rotation=(0, math.pi / 2, 0))
        cyl = bpy.context.active_object
        cyl.hide_render = True
        mod = ob.modifiers.new(f"Arch{len(cutters)}", "BOOLEAN")
        mod.operation = "DIFFERENCE"
        mod.object = cyl
        cutters.append(cyl)
    # Thin the smooth shell before any colour cut: flat stretches lose loops, curves keep them.
    dec = ob.modifiers.new("Thin", "DECIMATE")
    dec.decimate_type = "COLLAPSE"
    dec.ratio = ratio or s.get("body_ratio", BODY_RATIO)
    deps = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(deps)
    tmp = bmesh.new()
    tmp.from_mesh(ev.to_mesh())
    ev.to_mesh_clear()
    vmap = {v: b.bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        try:
            nf = b.bm.faces.new([vmap[v] for v in f.verts])
            nf[b.part] = NAMES.index("paint")
        except ValueError:
            pass
    tmp.free()
    for o in cutters + [ob]:
        bpy.data.objects.remove(o)
    bpy.data.meshes.remove(me)
    bmesh.ops.recalc_face_normals(b.bm, faces=b.bm.faces[:])
    roof = max(v.co.z for v in b.bm.verts)
    fine = ratio is None               # the far version (coarse ratio) gets no glass frames

    # ---- Greenhouse cuts: every colour boundary is a plane, so edges are straight ----
    k = W / 2 * tumble - 0.13          # windscreen half width (A-pillars outside it)
    kr = k - s.get("rear_narrow", 0.05)
    ws_top = s["ws_top"]               # x where the windscreen meets the roof
    rw_top_x, rw_top_z, rw_bot = s["rw"]
    dlo_front, dlo_rear_belt, dlo_rear_top = s["dlo"]
    pillar_in, roof_in = s.get("pillar_in", 0.12), s.get("roof_in", 0.075)
    seal = belt + 0.02                 # side glass starts here; a black seal strip sits between belt and seal

    def fxz(f):
        c = f.calc_center_median()
        return -c.y, c.z, c

    def house(f):
        return f.calc_center_median().z > belt - 0.04

    def side_house(f):
        return house(f) and abs(f.normal.x) > 0.3 and abs(f.calc_center_median().x) > k - 0.02

    def end_house(f, front):
        fx, z, c = fxz(f)
        return z > belt - 0.04 and abs(c.x) < k + 0.08 and (fx > 0) == front

    def ztop(x):
        return min(top - roof_in, envelope(profile_top, min(xmax, max(xmin, x))) - pillar_in)

    def rear_edge(z):
        t = (z - seal) / max(0.01, ztop(dlo_rear_top) - seal)
        return dlo_rear_belt + (dlo_rear_top - dlo_rear_belt) * min(1.0, max(0.0, t))

    cut(b, (0, 0, belt), (0, 0, 1), side_house)
    cut(b, (0, 0, seal), (0, 0, 1), house)
    # Top of the side glass: the roof line moved in, simplified to a few straight segments.
    samples = [(x / 100, ztop(x / 100)) for x in range(int((dlo_rear_top - 0.25) * 100), int((dlo_front + 0.25) * 100))]
    line = simplify(samples, 0.006)
    for (xa, za), (xb, zb) in zip(line, line[1:]):
        lo, hi = min(xa, xb) - 0.12, max(xa, xb) + 0.12
        cut(b, (0, -xa, za), (0, zb - za, xb - xa),
            lambda f, lo=lo, hi=hi: side_house(f) and lo < fxz(f)[0] < hi)
    cut(b, (0, -dlo_front, 0), (0, 1, 0), side_house)
    zr = ztop(dlo_rear_top)
    cut(b, (0, -dlo_rear_belt, seal), (0, zr - seal, dlo_rear_top - dlo_rear_belt), side_house)
    for xa, xb in s["pillars"]:
        cut(b, (0, -xa, 0), (0, 1, 0), side_house)
        cut(b, (0, -xb, 0), (0, 1, 0), side_house)
    # Windscreen: glass inside the A-pillars, a dark frit border inside that.
    front = lambda f: end_house(f, True)
    rear = lambda f: end_house(f, False)
    for kk in ((k, k - 0.055) if fine else (k,)):
        cut(b, (kk, 0, 0), (1, 0, 0), front)
        cut(b, (-kk, 0, 0), (1, 0, 0), front)
    cut(b, (0, -ws_top, 0), (0, 1, 0), front)
    if fine:
        cut(b, (0, -(ws_top + 0.06), 0), (0, 1, 0), front)
        cut(b, (0, 0, seal + 0.05), (0, 0, 1), front)
    # Rear window (tailgate glass, sedan backlight or the van's rear-door glass), same frame.
    for kk in ((kr, kr - 0.05) if fine else (kr,)):
        cut(b, (kk, 0, 0), (1, 0, 0), rear)
        cut(b, (-kk, 0, 0), (1, 0, 0), rear)
    cut(b, (0, -rw_top_x, 0), (0, 1, 0), rear)
    cut(b, (0, 0, rw_bot), (0, 0, 1), rear)
    if rw_top_z < 9:
        cut(b, (0, 0, rw_top_z), (0, 0, 1), rear)
    if fine:
        cut(b, (0, -(rw_top_x - 0.05), 0), (0, 1, 0), rear)
        cut(b, (0, 0, rw_bot + 0.045), (0, 0, 1), rear)
        if rw_top_z < 9:
            cut(b, (0, 0, rw_top_z - 0.045), (0, 0, 1), rear)

    # ---- Colour by region ----
    b.bm.normal_update()
    paint = NAMES.index("paint")
    for f in b.bm.faces:
        if f[b.part] != paint:
            continue
        fx, z, c = fxz(f)
        nrm = f.normal
        in_arch = any(math.hypot(fx - xc, z - zc) < arch_r + 0.005 for xc in centres)
        if in_arch or nrm.z < -0.5 or z < ground + 0.03:
            f[b.part] = NAMES.index("underside")
            continue
        if abs(c.x) < k and z > seal and fx > ws_top and nrm.y < 0.1:
            frame = fine and (abs(c.x) > k - 0.055 or fx < ws_top + 0.06 or z < seal + 0.05)
            f[b.part] = NAMES.index("trim" if frame else "glass")
            continue
        if abs(c.x) < kr and rw_bot < z < rw_top_z and fx < rw_top_x and nrm.y > -0.1:
            frame = fine and (abs(c.x) > kr - 0.05 or fx > rw_top_x - 0.05 or z < rw_bot + 0.045
                              or z > rw_top_z - 0.045)
            f[b.part] = NAMES.index("trim" if frame else "glass")
            continue
        if abs(nrm.x) > 0.3 and abs(c.x) > k - 0.02 and rear_edge(z) < fx < dlo_front:
            if belt < z < seal:
                f[b.part] = NAMES.index("trim")
            elif seal < z < ztop(fx):
                pillar = any(xb < fx < xa for xa, xb in s["pillars"])
                f[b.part] = NAMES.index("trim" if pillar else "glass")
    return roof


def body_trim(b, s):
    """Bumpers, lower valance and side cladding by colour: cut on level lines, then recolour the band."""
    wb, arch_r, zc = s["wheelbase"], s["arch_r"], s["wheel_r"]
    paint = NAMES.index("paint")

    def ends(f):
        fx = -f.calc_center_median().y
        return abs(fx) > wb / 2

    if s.get("black_bumpers"):
        zf, zr = s["bumper"]
        cut(b, (0, 0, zf), (0, 0, 1), lambda f: -f.calc_center_median().y > wb / 2)
        cut(b, (0, 0, zr), (0, 0, 1), lambda f: -f.calc_center_median().y < -wb / 2)
        # The bumpers end on a straight line at the outer edge of each wheel arch.
        cut(b, (0, -(wb / 2 + arch_r), 0), (0, 1, 0))
        cut(b, (0, wb / 2 + arch_r, 0), (0, 1, 0))
    valance = 0.17 + s.get("valance", 0.11)
    cut(b, (0, 0, valance), (0, 0, 1), None if s.get("cladding") else ends)
    b.bm.normal_update()
    for f in b.bm.faces:
        if f[b.part] != paint:
            continue
        c = f.calc_center_median()
        fx = -c.y
        if c.z < valance and (s.get("cladding") or abs(fx) > wb / 2):
            f[b.part] = NAMES.index("plastic")
        elif s.get("black_bumpers"):
            zf, zr = s["bumper"]
            if (fx > wb / 2 + arch_r and c.z < zf) or (fx < -wb / 2 - arch_r and c.z < zr):
                f[b.part] = NAMES.index("plastic")


# ---- Ray-cast surface and shells projected onto it ----
class Surface:
    """Ray casts against the body (built straight after the body, before wheels and details)."""
    def __init__(self, b, L, W):
        b.bm.normal_update()
        self.tree = BVHTree.FromBMesh(b.bm)
        self.L, self.W = L, W

    def hit(self, origin, direction, dist=20.0):
        loc, nrm, _, _ = self.tree.ray_cast(Vector(origin), Vector(direction).normalized(), dist)
        if loc is None:
            return None
        return loc, nrm

    def end_y(self, x, z, front):
        d = 1 if front else -1
        h = self.hit((x, -d * 10, z), (0, d, 0))
        return h[0].y if h else -d * self.L / 2

    def side_x(self, y, z, s):
        h = self.hit((s * 5, y, z), (-s, 0, 0))
        return h[0].x if h else s * self.W / 2


# Shell lifts are scaled up on the far version: it is seen from far away, where depth precision is coarse.
LIFT = {"scale": 1.0}


def decal(b, surf, anchor, d, U, V, corners, part, nu=2, nv=1, lift=0.003, wall=0.0):
    """
    A thin shell on the body: the quad corners (u, v) in the plane through anchor spanned by U and V are projected
    along d onto the surface on a nu x nv grid and lifted along the surface normal (see cluster and layered).
    """
    cluster(b, surf, anchor, d, U, V, corners, [(part, FULL, lift)], nu, nv, wall)


def strip(b, surf, rays, width, part="trim", lift=0.002):
    """A thin band along the surface through the hits of the given rays (origin, direction): shut lines, seams."""
    hits = [h for h in (surf.hit(o, d) for o, d in rays) if h]
    lift *= LIFT["scale"]
    if len(hits) < 2:
        return
    left, right, nsum = [], [], Vector((0, 0, 0))
    for i, (p, n) in enumerate(hits):
        a, c = hits[max(0, i - 1)][0], hits[min(len(hits) - 1, i + 1)][0]
        t = (c - a).normalized()
        side = n.cross(t).normalized()
        # Extra lift where the panel turns between neighbouring hits, so the straight band does not dip into it.
        extra = 0.0
        for k in (i - 1, i + 1):
            if 0 <= k < len(hits):
                turn = math.acos(max(-1.0, min(1.0, n.dot(hits[k][1]))))
                extra = max(extra, 0.5 * (p - hits[k][0]).length * math.sin(turn / 2))
        q = p + n * (lift + extra)
        left.append(b.bm.verts.new(q - side * width / 2))
        right.append(b.bm.verts.new(q + side * width / 2))
        nsum += n
    for i in range(len(hits) - 1):
        b.face([left[i], left[i + 1], right[i + 1], right[i]], part, (hits[i][1] + hits[i + 1][1]) / 2)


def end_frame(surf, x, z, front, yaw_deg, side):
    """Anchor and projection frame for a decal on the nose or tail. yaw turns the rays towards the side so the shell
    wraps round the corner; U points outwards (towards the car's side), V up."""
    fwd = 1 if front else -1           # rays travel +Y from the front, -Y from the rear
    a = math.radians(yaw_deg)
    d = Vector((-side * math.sin(a), fwd * math.cos(a), 0)).normalized()
    U = d.cross(Vector((0, 0, 1))).normalized()
    if U.x * side < 0:
        U = -U
    h = surf.hit((x, -fwd * 10, z), (0, fwd, 0))
    anchor = h[0] if h else Vector((x, -fwd * surf.L / 2, z))
    return anchor, d, U, Vector((0, 0, 1))


def end_decal(b, surf, x, z, front, side, corners, part, yaw=0.0, nu=2, nv=1, lift=0.003, wall=0.0):
    # Outlines are given with u outwards, so one outline serves both sides (end_frame flips U on the left).
    anchor, d, U, V = end_frame(surf, x, z, front, yaw, side)
    decal(b, surf, anchor, d, U, V, corners, part, nu, nv, lift, wall)


def side_decal(b, surf, fx, z, side, corners, part, lift=0.003, nu=1, nv=1):
    """A decal on the car's side; u runs forward."""
    d = Vector((-side, 0, 0))
    h = surf.hit((side * 5, -fx, z), d)
    if not h:
        return
    decal(b, surf, h[0], d, Vector((0, -1, 0)), Vector((0, 0, 1)), corners, part, nu, nv, lift)


def rect(w, h, cx=0.0, cz=0.0):
    return [(cx - w / 2, cz - h / 2), (cx + w / 2, cz - h / 2), (cx + w / 2, cz + h / 2), (cx - w / 2, cz + h / 2)]


def shrink(corners, e):
    """The quad moved in by about e on every side."""
    cx = sum(c[0] for c in corners) / 4
    cz = sum(c[1] for c in corners) / 4
    out = []
    for u, v in corners:
        du, dv = cx - u, cz - v
        out.append((u + math.copysign(min(e, abs(du)), du), v + math.copysign(min(e, abs(dv)), dv)))
    return out


FULL = [(0, 0), (1, 0), (1, 1), (0, 1)]


def ST(s0, t0, s1, t1):
    """A rectangle in a cluster's normalised coordinates (s across from inner to outer end, t up)."""
    return [(s0, t0), (s1, t0), (s1, t1), (s0, t1)]


def layered(b, hits, nu, nv, layers, wall=0.0, dome=0.0):
    """
    Build layered shells on one grid of surface hits (rows j = 0..nv, columns i = 0..nu; each a (point, normal) or
    None). Every layer (part, quad in normalised (s, t), lift) is built on the same piecewise-bilinear surface, so
    layers with more lift stay above the ones below at any curvature. The first layer may get a wall into the body; a
    layer given as (part, quad, lift, wall) gets its own wall (a lamp lens standing proud of its housing). dome lifts
    every layer above the first by up to that much more in the middle (a rounded lens; all those layers get the same
    dome, so they keep their order).
    """
    # Where the body turns sharply between two hits (a decimated corner), the straight edge between them cuts into
    # the panel. Each hit gets the extra lift that keeps such an edge out: half the gap times the sine of half the
    # turn. Flat panels get none, so lamps and plates stay flush there.
    extra = [[0.0] * (nu + 1) for _ in range(nv + 1)]
    for j in range(nv + 1):
        for i in range(nu + 1):
            h = hits[j][i]
            if not h:
                continue
            for dj, di in ((0, 1), (0, -1), (1, 0), (-1, 0)):
                jj, ii = j + dj, i + di
                if 0 <= jj <= nv and 0 <= ii <= nu and hits[jj][ii]:
                    o = hits[jj][ii]
                    turn = math.acos(max(-1.0, min(1.0, h[1].dot(o[1]))))
                    extra[j][i] = max(extra[j][i], 0.5 * (h[0] - o[0]).length * math.sin(turn / 2))

    def at(s_, t_):
        fi, fj = min(nu - 1e-6, max(0.0, s_ * nu)), min(nv - 1e-6, max(0.0, t_ * nv))
        i, j = int(fi), int(fj)
        a, c = fi - i, fj - j
        q = [hits[j][i], hits[j][i + 1], hits[j + 1][i + 1], hits[j + 1][i]]
        if not all(q):
            return None
        w = [(1 - a) * (1 - c), a * (1 - c), a * c, (1 - a) * c]
        p = sum((h[0] * k for h, k in zip(q, w)), Vector())
        n = sum((h[1] * k for h, k in zip(q, w)), Vector()).normalized()
        e = sum(x * k for x, k in zip((extra[j][i], extra[j][i + 1], extra[j + 1][i + 1], extra[j + 1][i]), w))
        return p + n * e, n

    for li, layer in enumerate(layers):
        part, quad, lift = layer[:3]
        layer_wall = layer[3] if len(layer) > 3 else (wall if li == 0 else 0.0)
        # Layers are rectangles in (s, t). Their vertices fall on every grid line of the hit grid inside them, so
        # each layer is an exact offset copy of the one below and never cuts through it.
        s_lo, s_hi = min(q[0] for q in quad), max(q[0] for q in quad)
        t_lo, t_hi = min(q[1] for q in quad), max(q[1] for q in quad)
        ss = sorted({s_lo, s_hi} | {i / nu for i in range(nu + 1) if s_lo < i / nu < s_hi})
        ts = sorted({t_lo, t_hi} | {j / nv for j in range(nv + 1) if t_lo < j / nv < t_hi})
        lnu, lnv = len(ss) - 1, len(ts) - 1
        grid = []
        for t_ in ts:
            row = []
            for s_ in ss:
                h = at(s_, t_)
                d_ = dome * math.sin(math.pi * s_) * math.sin(math.pi * t_) if li > 0 else 0.0
                row.append((b.bm.verts.new(h[0] + h[1] * (lift * LIFT["scale"] + d_)), h[0], h[1]) if h else None)
            grid.append(row)
        nsum = sum((e[2] for row in grid for e in row if e), Vector())
        if nsum.length == 0:
            continue
        facing = nsum.normalized()
        for j in range(lnv):
            for i in range(lnu):
                q = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
                if all(q):
                    b.face([e[0] for e in q], part, facing)
        if layer_wall > 0:
            ring = [grid[0][i] for i in range(lnu + 1)] + [grid[j][lnu] for j in range(1, lnv + 1)] + \
                   [grid[lnv][i] for i in range(lnu - 1, -1, -1)] + [grid[j][0] for j in range(lnv - 1, 0, -1)]
            ring = [e for e in ring if e]
            centre = sum((e[1] for e in ring), Vector()) / len(ring)
            base = [b.bm.verts.new(e[1] + e[2] * (lift * LIFT["scale"] - layer_wall)) for e in ring]
            for a in range(len(ring)):
                c_ = (a + 1) % len(ring)
                b.face([ring[a][0], ring[c_][0], base[c_], base[a]], part,
                       (ring[a][1] + ring[c_][1]) / 2 - centre)


def cluster(b, surf, anchor, d, U, V, corners, layers, nu, nv, wall=0.0):
    """A light cluster projected along one direction d over the housing outline (u along U, v along V)."""
    d = Vector(d).normalized()
    anchor = Vector(anchor)
    (u0, v0), (u1, v1), (u2, v2), (u3, v3) = corners
    hits = []
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            s_, t_ = i / nu, j / nv
            u = (1 - s_) * (1 - t_) * u0 + s_ * (1 - t_) * u1 + s_ * t_ * u2 + (1 - s_) * t_ * u3
            v = (1 - s_) * (1 - t_) * v0 + s_ * (1 - t_) * v1 + s_ * t_ * v2 + (1 - s_) * t_ * v3
            row.append(surf.hit(anchor + U * u + V * v - d * 0.8, d, 3.0))
        hits.append(row)
    layered(b, hits, nu, nv, layers, wall)


class Wrap:
    """
    A lamp outline wrapped round a body corner: horizontal rays aimed at a pivot inside the car, the ray angle running
    from a0 at the inner end (0 = straight along the car, towards the nose or the tail) to a1 at the outer end
    (90 = sideways). At every s (0 inner .. 1 outer) the outline runs from zb(s) up to zt(s). Rays stay close to the
    panel normal all the way round the corner, so the lamp follows the wing instead of stretching.
    spec: pivot (x from the centre line, distance in from the end), a (a0, a1), zb (inner, outer), zt (inner, outer),
    bow (how the lower edge rises towards the outer end).
    """
    def __init__(self, surf, spec, L, front, side):
        self.surf, self.front, self.side = surf, front, side
        px, back = spec["pivot"]
        self.pivot = Vector((side * px, -(L / 2 - back) if front else (L / 2 - back), 0))
        self.a0, self.a1 = spec["a"]
        (self.zb0, self.zb1), (self.zt0, self.zt1) = spec["zb"], spec["zt"]
        self.bow = spec.get("bow", 1.5)

    def zb(self, s_):
        return self.zb0 + (self.zb1 - self.zb0) * s_ ** self.bow

    def zt(self, s_):
        return self.zt0 + (self.zt1 - self.zt0) * s_

    def ray(self, s_, z):
        a = math.radians(self.a0 + (self.a1 - self.a0) * s_)
        out = Vector((self.side * math.sin(a), (-1 if self.front else 1) * math.cos(a), 0))
        return Vector((self.pivot.x, self.pivot.y, z)) + out * 3, -out

    def point(self, s_, t_):
        """The surface point, or None when the ray passes over the wing and would land on a panel behind the pivot."""
        o, d = self.ray(s_, self.zb(s_) + (self.zt(s_) - self.zb(s_)) * t_)
        return self.surf.hit(o, d, 2.95)

    def grid(self, nu, nv):
        return [[self.point(i / nu, j / nv) for i in range(nu + 1)] for j in range(nv + 1)]


# Headlight layers in the housing's (s inner to outer, t up): a black surround, the reflector, two projector lenses
# and a DRL strip along the bottom. Lifts are a few millimetres: the lamp sits flush in the paint.
HEAD_LAYERS = [
    ("trim", FULL, 0.003),
    ("lamp_inner", ST(0.03, 0.14, 0.97, 0.86), 0.0045),
    ("headlight", ST(0.06, 0.40, 0.30, 0.82), 0.006),
    ("headlight", ST(0.34, 0.42, 0.56, 0.80), 0.006),
    ("drl", ST(0.05, 0.16, 0.95, 0.32), 0.006),
]
# Far version (LOD1): the near lamp reduced to what reads at 20-40 m - a dark lamp with one light lens in its inner
# part, and a dark tail lamp with the red lens in its lower part (the near lamp's smoked band on top).
HEAD_LAYERS_FAR = [("lamp_inner", FULL, 0.003), ("headlight", ST(0.06, 0.38, 0.56, 0.82), 0.005)]
TAIL_LAYERS_FAR = [("trim", FULL, 0.003), ("taillight", ST(0.04, 0.10, 0.96, 0.60), 0.005)]


def plate(b, surf, x, z, front, detail, holder=False):
    """
    Turkish number plate: a flat plate (real plates do not bend with the bumper) standing just clear of the panel,
    square to the car and tilted with the bumper. A thin black border, the white plate, the blue TR strip on the left
    and the characters as dark bars (34 ABC 123), each a millimetre or so above the one below.
    """
    w, h = 0.52, 0.11
    fwd = 1 if front else -1                     # rays travel +Y from the front, -Y from the rear
    d = Vector((0, fwd, 0))
    U = Vector((1, 0, 0)) if front else Vector((-1, 0, 0))   # the viewer's right
    pts, nsum = [], Vector()
    # Sample a little wider than the plate, over its recess too, so a convex panel never pokes through it.
    for i in range(9):
        u = (-w / 2 - 0.05) + (w + 0.10) * i / 8
        for j in range(5):
            v = (-h / 2 - 0.03) + (h + 0.06) * j / 4
            hit = surf.hit((x + U.x * u, -fwd * 10, z + v), d)
            if hit:
                pts.append(hit[0])
                nsum += hit[1]
    if not pts:
        return
    n = Vector((0.0, nsum.y, nsum.z)).normalized()           # facing out of the bumper, no yaw
    off = max(p.dot(n) for p in pts) + 0.007       # a plate on its holder stands clear of the panel
    p0 = Vector((x, -fwd * 10, z))
    t = (off - p0.dot(n)) / d.dot(n)
    centre = p0 + d * t
    V = n.cross(U).normalized()
    if V.z < 0:
        V = -V

    def quad(cu, cv, qw, qh, part, lift):
        c = centre + n * lift * LIFT["scale"] + U * cu + V * cv
        vs = [b.bm.verts.new(c + U * (su * qw / 2) + V * (sv * qh / 2)) for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        b.face(vs, part, n)

    if holder:
        # A dark plate holder in the recess behind the plate, standing out round it.
        quad(0, 0, w + 0.07, h + 0.05, "plastic", -0.004)
    if detail:
        quad(0, 0, w + 0.012, h + 0.012, "plate_text", 0.0)
    quad(0, 0, w, h, "plate", 0.001)
    quad(-w / 2 + 0.03, 0, 0.045, h - 0.012, "plateblue", 0.002)
    if detail:
        u = -0.173
        for group in (2, 3, 3):
            for _ in range(group):
                quad(u + 0.016, 0, 0.032, 0.05, "plate_text", 0.002)
                u += 0.044
            u += 0.023


def car_details(b, surf, s, detail):
    L, W = s["L"], s["W"]
    hw = W / 2 * 0.86
    wb, arch_r, zc = s["wheelbase"], s["arch_r"], s["wheel_r"]
    xf, xr = wb / 2, -wb / 2
    nu = 3 if detail else 1
    lamps = {}
    for side in (-1, 1):
        # Headlight: long and slim, wrapped round the corner and swept back up along the wing to the bonnet line.
        head = Wrap(surf, s["head"], L, True, side)
        lamps[side] = head
        hnu, hnv = (10, 2) if detail else (4, 1)
        layered(b, head.grid(hnu, hnv), hnu, hnv, HEAD_LAYERS if detail else HEAD_LAYERS_FAR)
        # Tail light: black surround, red lens, then the model's inner bands (brake, reverse, indicator).
        # The lens stands about a centimetre proud of a dark housing, with its own edge down into the body.
        layers = [("trim", FULL, 0.003), ("taillight", ST(0.03, 0.06, 0.97, 0.94), 0.010, 0.012)] + s["tail_inner"]
        out = s.get("tail_out", 0.0)
        if out:
            # A lamp unit standing off the panel: the dark housing raised on its own wall, the lens on top of it.
            layers = [("trim", FULL, 0.003 + out, 0.003 + out)] + [(l_[0], l_[1], l_[2] + out) + tuple(l_[3:])
                                                                   for l_ in layers[1:]]
        if "tail" in s:
            tspec = s["tail"]
            if not detail:
                # Far version: the coarse corner would throw the wrapped end out like a wing; stop before it.
                tspec = dict(tspec, a=(tspec["a"][0], min(tspec["a"][1], 50)))
            tail = Wrap(surf, tspec, L, False, side)
            tnu, tnv = s.get("tail_grid", (6, 3)) if detail else (3, 1)
            layered(b, tail.grid(tnu, tnv), tnu, tnv, layers if detail else TAIL_LAYERS_FAR,
                    dome=s.get("tail_dome", 0.0) if detail else 0.0)
        else:
            anchor, d, U, V = end_frame(surf, side * (hw - s.get("tail_in", 0.15)), s["z_tail"], False,
                                        s.get("tail_yaw", 38), side)
            cluster(b, surf, anchor, d, U, V, s["tail_shape"], layers if detail else TAIL_LAYERS_FAR,
                    4 if detail else 2, 3 if detail else 1)
    # ---- Front face: a wide grille between the headlights, the plate on the bumper below it, a wide lower intake
    # with fog-lamp pockets at the corners ----
    hd = s["head"]
    inner = [lamps[sd].point(0.0, t) for sd in (-1, 1) for t in (0.0, 1.0)]
    xi = min(abs(h[0].x) for h in inner if h) - 0.008
    g_top, g_bot = hd["zt"][0] - 0.004, hd["zb"][0] - s.get("grille_drop", 0.05)
    za = (g_top + g_bot) / 2
    taper = s.get("grille_taper", 0.04)
    end_decal(b, surf, 0.0, za, True, 1, [(-xi + taper, g_bot - za), (xi - taper, g_bot - za), (xi, g_top - za),
                                          (-xi, g_top - za)], "trim", 0, 6 if detail else 2, 3 if detail else 1, lift=0.003)
    if detail:
        # Grille bars, a shade lighter than the grille.
        for k_ in range(1, 4):
            z_ = g_bot + (g_top - g_bot) * k_ / 4
            w_ = xi - taper * (1 - k_ / 4) - 0.03
            end_decal(b, surf, 0.0, z_, True, 1, rect(2 * w_, 0.008), "plastic", 0, 6, 1, lift=0.0042)
        end_decal(b, surf, 0.0, za, True, 1, rect(0.07, 0.04), "chrome", 0, 1, 1, lift=0.0055)
    z_plate = s.get("z_plate", g_bot - 0.085)
    plate(b, surf, 0.0, z_plate, True, detail)
    iw, ih = s["intake"]
    if not detail:
        # The coarse bumper turns under sooner; a full-height intake would hang below it as a slab.
        ih *= 0.55
    i_top = z_plate - 0.055 - 0.025
    i_bot = i_top - ih
    zi = (i_top + i_bot) / 2
    end_decal(b, surf, 0.0, zi, True, 1, [(-iw / 2 + 0.05, -ih / 2), (iw / 2 - 0.05, -ih / 2), (iw / 2, ih / 2),
                                          (-iw / 2, ih / 2)], "trim", 0, 6 if detail else 4, 2 if detail else 1, lift=0.003)
    if detail and s.get("fog", True):
        # Fog-lamp pockets at the bumper corners, level with the top of the intake.
        fx_ = s.get("fog_x", iw / 2 + 0.10)
        zf = i_top - 0.035
        for side in (-1, 1):
            end_decal(b, surf, side * fx_, zf, True, side, [(-0.09, -0.04), (0.08, -0.045), (0.09, 0.04),
                                                            (-0.08, 0.045)], "trim", 25, 3 if detail else 1,
                      2 if detail else 1, lift=0.003)
            if detail:
                end_decal(b, surf, side * fx_, zf, True, side, rect(0.045, 0.035, -0.01), "reverse", 25, 1, 1,
                          lift=0.0045)
    plate(b, surf, s.get("x_plate_r", 0.0), s["z_plate_r"], False, detail, holder=True)
    if not detail:
        return
    if s.get("tail_split"):
        # The tailgate or boot-lid gap runs through the tail lamp: a dark line over the lens.
        tx, z0, z1 = s["tail_split"]
        for side in (-1, 1):
            strip(b, surf, [((side * tx, 10, z0 + (z1 - z0) * i / 4), (0, -1, 0)) for i in range(5)], 0.008,
                  lift=0.0125)
    # ---- Shut lines: only the real ones, thin and flush ----
    sw, sl = 0.007, 0.002
    belt = s["belt"]
    for side in (-1, 1):
        for fx, z_low in s["doors"]:
            zs = [belt - 0.03 - 0.08 * i for i in range(20)]
            zs = [z for z in zs if z > z_low]
            rays = []
            for z in zs:
                # Stop at the wheel arch: a ray that reaches far inside the body side has gone into the arch.
                h_ = surf.hit((side * 4, -fx, z), (-side, 0, 0))
                if not h_ or abs(h_[0].x) < W / 2 - 0.12:
                    break
                rays.append(((side * 4, -fx, z), (-side, 0, 0)))
            strip(b, surf, rays, sw, lift=sl)
    if s.get("bonnet"):
        # Bonnet outline: from the A-pillar base forward along the top of the wing to the headlight's outer top
        # corner, then just above the headlight and across the top of the grille.
        rays = []
        x0, bx0 = s["bonnet"]
        for side in (-1, 1):
            head = lamps[side]
            c = head.point(1.0, 1.0)
            part = []
            if c:
                cx, cfx = c[0].x, -c[0].y
                for i in range(11):
                    t_ = i / 10 * 0.93
                    x_ = side * bx0 + (cx - side * bx0) * t_
                    fx_ = x0 + (cfx - x0) * t_
                    part.append(((x_, -fx_, 4), (0, 0, -1)))
            for i in range(6, -1, -1):
                s_ = i / 6
                part.append(head.ray(s_, head.zt(s_) + 0.012))
            rays.append(part)
        left, right = rays[0], rays[1]
        across = [((x_, -10, hd["zt"][0] + 0.012), (0, 1, 0)) for x_ in [xi * (k_ / 4 - 1) for k_ in range(1, 8)]]
        strip(b, surf, left + across + list(reversed(right)), sw, lift=sl)
    if s.get("boot"):
        # Boot lid: across the deck at the rear window, back along both shoulders, down the tail inside the lamps
        # and across above the bumper.
        x0, bx, zlow = s["boot"]
        fxs = [x0 + (-L / 2 + 0.06 - x0) * i / 8 for i in range(9)]
        rays = [((-bx, -fx_, 4), (0, 0, -1)) for fx_ in reversed(fxs)]
        rays += [((x_, -x0, 4), (0, 0, -1)) for x_ in [bx * (k_ / 4 - 1) for k_ in range(1, 8)]]
        rays += [((bx, -fx_, 4), (0, 0, -1)) for fx_ in fxs]
        strip(b, surf, rays, sw, lift=sl)
        zd = surf.hit((bx, L / 2 - 0.06, 3), (0, 0, -1))
        ztop = (zd[0].z - 0.03) if zd else zlow + 0.2
        for side in (-1, 1):
            strip(b, surf, [((side * bx, 10, ztop - (ztop - zlow) * i / 6), (0, -1, 0)) for i in range(7)], sw,
                  lift=sl)
        strip(b, surf, [((x_, 10, zlow), (0, -1, 0)) for x_ in [bx * (k_ / 4 - 1) for k_ in range(9)]], sw, lift=sl)
    if s.get("tailgate"):
        # Tailgate: two sides up the back panel from above the bumper to the glass, and its lower edge.
        tgx, zlow = s["tailgate"]
        z1 = s["rw"][2] - 0.01
        for side in (-1, 1):
            strip(b, surf, [((side * tgx, 10, zlow + (z1 - zlow) * i / 6), (0, -1, 0)) for i in range(7)], sw,
                  lift=sl)
        strip(b, surf, [((x_, 10, zlow), (0, -1, 0)) for x_ in [tgx * (k_ / 4 - 1) for k_ in range(9)]], sw, lift=sl)
    # Door handles: body-coloured, in a dark recess, flush.
    for x, z in s["handles"]:
        for side in (-1, 1):
            side_decal(b, surf, x, z, side, rect(0.16, 0.034), "trim", lift=0.002)
            side_decal(b, surf, x, z, side, rect(0.14, 0.02), "paint", lift=0.0035)


def arch_lips(b, surf, s, part="paint"):
    """A slight lip round each wheel arch: a band just outside the cut, standing a few millimetres proud."""
    arch_r, zc = s["arch_r"], s["wheel_r"]
    for xc in (-s["wheelbase"] / 2, s["wheelbase"] / 2):
        for side in (-1, 1):
            rays = []
            # Over the top of the arch only: low down the lip would run into the bumper corner or the cladding.
            z_min = 0.17 + s.get("valance", 0.11) + 0.03 if s.get("cladding") else 0.3
            for i in range(13):
                a = math.radians(5 + 170 * i / 12)
                r_ = arch_r + 0.018
                fx, z = xc + r_ * math.cos(a), zc + r_ * math.sin(a)
                if z < z_min:
                    continue
                rays.append(((side * 4, -fx, z), (-side, 0, 0)))
            strip(b, surf, rays, 0.03, part, lift=0.004)


def mirrors(b, surf, W, fx, z, detail):
    """Door mirrors: a black base on the door, a painted housing with the glass facing back."""
    for side in (-1, 1):
        sx = surf.side_x(-fx, z - 0.04, side)
        hx = sx + side * 0.08
        if not detail:
            # Far version: one housing box reaching back to the door (12 triangles).
            b.box((sx + side * 0.06, -fx + 0.01, z), (0.15, 0.085, 0.10), "paint")
            continue
        b.box((sx + side * 0.02, -fx, z - 0.03), (0.06, 0.1, 0.06), "trim")
        b.box((hx, -fx + 0.01, z), (0.13, 0.085, 0.11), "paint", bevel=0.025 if detail else 0.0, yaw=side * 0.12,
              segments=1)
        if detail:
            b.box((hx + side * 0.005, -fx + 0.055, z), (0.10, 0.012, 0.08), "glass", yaw=side * 0.12)


def wheels(b, s, detail, surf=None, dual_rear=False):
    """Tyres stand flush with the body side: the outer sidewall is placed just inside the panel measured beside the
    arch at hub height."""
    wb, r, W = s["wheelbase"], s["wheel_r"], s["W"]
    width = s.get("tyre_w", 0.205)
    for y in (-wb / 2, wb / 2):
        for side in (-1, 1):
            out = W / 2
            if surf:
                gap = s["arch_r"] + 0.05
                out = min(abs(surf.side_x(y + d, r + 0.08, side)) for d in (-gap, gap))
            x = side * (out - s.get("tyre_inset", 0.012) - width / 2)
            wheel(b, (x, y, r), r, width, side, detail)
            if dual_rear and y > 0:
                wheel(b, (x - side * (width + 0.02), y, r), r, width, side, detail)


def wheel(b, centre, r, width, side, detail=True, spokes=5, bare=False):
    """
    A tyre and rim; the outer face points along side.
    Near: 24 sides; tread with a rounded outer shoulder and sidewall, a silver rim lip going down into a dark dish, five
    broad spokes that widen towards the rim, and a round hub cap. The inner sidewall is left plain (only seen from under
    the car).
    Far (LOD1): 10 sides; the outer sidewall ring, a flat rim disc and the lower part of the tread (the top of the tyre
    sits inside the arch), about 40 triangles.
    """
    cx, cy, cz = centre
    sides = 24 if detail else 12
    out_dir = Vector((side, 0, 0))

    def ring_at(x, rad, phase=0.0):
        return [b.bm.verts.new((x, cy + rad * math.cos(2 * math.pi * i / sides + phase),
                                cz + rad * math.sin(2 * math.pi * i / sides + phase))) for i in range(sides)]

    def band(ra, rb, part, keep=None):
        for i in range(sides):
            if keep and not keep(i):
                continue
            j = (i + 1) % sides
            f = b.bm.faces.new([ra[i], ra[j], rb[j], rb[i]])
            f[b.part] = NAMES.index(part)

    xo = cx + side * 0.5 * width
    if not detail:
        inner = ring_at(cx - side * 0.5 * width, r * 0.97)
        outer = ring_at(xo, r * 0.97)
        # Lower tread only: quads whose middle is below the hub plus the two either side.
        band(inner, outer, "tyre", keep=lambda i: math.sin(2 * math.pi * (i + 0.5) / sides) < 0.45)
        if bare:
            # Inner twin of a dual wheel: only its tread shows between the outer tyre and the chassis.
            return
        # The sidewall as one flat dark disc, and the wheel as a smaller disc a little inside it, mid-grey like the
        # near rim's silver lip, spokes and dark dish seen from afar (about 32 triangles a wheel).
        f = b.bm.faces.new(outer)
        f[b.part] = NAMES.index("tyre")
        disc = ring_at(xo + side * 0.004, r * 0.60, math.pi / sides)
        f = b.bm.faces.new(disc)
        f[b.part] = NAMES.index("rim_dark" if FAR_RIM_DARK else "rim")
        return
    rings = [(-0.5, 0.97, "tyre"), (0.36, 1.0, "tyre"), (0.46, 0.93, "sidewall"), (0.5, 0.70, None)]
    vs = [ring_at(cx + side * o * width, r * k_) for o, k_, _ in rings]
    for idx, (ra, rb) in enumerate(zip(vs, vs[1:])):
        band(ra, rb, rings[idx][2])
    f = b.bm.faces.new(vs[0])
    f[b.part] = NAMES.index("underside")
    # Rim lip straight down into the dark dish.
    dish = ring_at(xo - side * 0.07, r * 0.60)
    band(vs[-1], dish, "rim")
    f = b.bm.faces.new(dish)
    f[b.part] = NAMES.index("rim_dark")
    # Spokes: broad bars from the hub to the rim lip, widening outwards, standing out of the dish with side walls.
    xs_front, xs_back = xo - side * 0.02, xo - side * 0.068
    for k_ in range(spokes):
        a = 2 * math.pi * k_ / spokes + 0.3
        ca, sa = math.cos(a), math.sin(a)
        pa, pb = -sa, ca
        pts = []
        for rad, hw_ in ((r * 0.17, 0.034), (r * 0.62, 0.058)):
            for sgn in (-1, 1):
                pts.append((cy + rad * ca + sgn * hw_ * pa, cz + rad * sa + sgn * hw_ * pb))
        # pts: hub-left, hub-right, rim-left, rim-right
        fr = [b.bm.verts.new((xs_front, y, z)) for y, z in pts]
        bk = [b.bm.verts.new((xs_back, y, z)) for y, z in pts]
        b.face([fr[0], fr[1], fr[3], fr[2]], "rim", out_dir)
        for i0, i1 in ((0, 2), (1, 3)):
            mid = Vector((0, (pts[i0][0] + pts[i1][0]) / 2 - cy, (pts[i0][1] + pts[i1][1]) / 2 - cz))
            radial = Vector((0, ca, sa))
            nrm = (mid - radial * mid.dot(radial)).normalized()
            b.face([fr[i0], fr[i1], bk[i1], bk[i0]], "rim", nrm)
    # Round hub cap, slightly domed.
    hub_sides = 12
    ring_h = [b.bm.verts.new((xo - side * 0.022, cy + r * 0.19 * math.cos(2 * math.pi * i / hub_sides),
                              cz + r * 0.19 * math.sin(2 * math.pi * i / hub_sides))) for i in range(hub_sides)]
    top = [b.bm.verts.new((xo - side * 0.012, cy + r * 0.11 * math.cos(2 * math.pi * i / hub_sides),
                           cz + r * 0.11 * math.sin(2 * math.pi * i / hub_sides))) for i in range(hub_sides)]
    for i in range(hub_sides):
        j = (i + 1) % hub_sides
        mid = (ring_h[i].co + ring_h[j].co) / 2 - Vector((ring_h[i].co.x, cy, cz))
        b.face([ring_h[i], ring_h[j], top[j], top[i]], "rim", out_dir * 0.6 + mid.normalized())
    b.face(top, "rim", out_dir)


# ---- Rear end (v6): a bumper with volume, spoiler, plate recess, reflectors, exhaust ----
def rear_path(surf, s, z, detail):
    """
    Rays that walk round the tail at height z, from the end of the bumper beside one rear wheel arch, round the corner,
    across the back and round to the other arch: straight back across the middle, from a pivot inside each corner
    round the corners, sideways along the flanks. Returns [(origin, direction)].
    """
    L, W = s["L"], s["W"]
    rb = s["rear_bumper"]
    y_arch = s["wheelbase"] / 2 + s["arch_r"] + 0.03       # Blender +Y is the rear
    rc = rb.get("corner", 0.42)
    xc, yp = W / 2 - rc, L / 2 - rc
    nc, na = (4, 5) if detail else (3, 3)
    rays = []
    for side in (-1, 1):
        part = []
        # Along the flank, from the arch back to the corner pivot.
        for i in range(1):
            y = y_arch
            part.append(((side * 5, y, z), (-side, 0, 0)))
        for i in range(na + 1):
            a = math.radians(90 - 90 * i / na)
            out = Vector((side * math.sin(a), math.cos(a), 0))
            part.append((Vector((side * xc, yp, z)) + out * 3, -out))
        if side < 0:
            rays += part
        else:
            right = list(reversed(part))
    for i in range(1, nc):
        x = -xc + 2 * xc * i / nc
        rays.append(((x, 10, z), (0, -1, 0)))
    return rays + right


def rear_bumper(b, surf, s, detail):
    """
    The rear bumper as a volume of its own, wrapped round the tail from one rear wheel arch to the other: a dark shadow
    gap along its top, a rounded face standing a few centimetres proud of the body, and a lower edge that turns in
    under the car (the body tucks in under it). The lower band is black plastic on the cars (a diffuser), the whole
    bumper on the van, whose top is a flat loading step. Every point is cast onto the body at its own height, so the
    bumper follows the tail's curvature.
    """
    rb = s["rear_bumper"]
    z_lo, z_hi = rb["z"]
    part, lower, z_band = rb.get("part", "paint"), rb.get("lower", "plastic"), rb.get("band", z_lo + 0.10)
    bulge, step = rb.get("bulge", 0.035), rb.get("step", 0.0)
    zm = (z_lo + z_hi) / 2
    # Profile from the top down: (z, outward offset from the body at that height). Per column the lower rows stretch
    # down to just under the body's own lower edge (which drops towards the arches), so the last row turns in below the
    # body and never crosses it.
    if detail:
        prof = [(z_hi, -0.012), (z_hi - 0.006, 0.006 + step), (z_hi - 0.025 - step * 0.3, bulge * 0.8 + step),
                (zm + 0.03, bulge + step * 0.6), (z_band, bulge * 0.95 + step * 0.3),
                (z_lo + 0.03, bulge * 0.85 + step * 0.2), (z_lo + 0.005, -0.16)]
    else:
        prof = [(z_hi, -0.01), (zm, bulge + step * 0.6), (z_band, bulge + step * 0.3), (z_lo, -0.05)]
    # Keep only rays whose hits run steadily back from each arch: on a short tail the first corner rays land in front
    # of the arch ray and would fold the shell back on itself there.
    hits = []
    for o, d in rear_path(surf, s, zm, detail):
        h = surf.hit(Vector(o), Vector(d))
        if h:
            hits.append((Vector(o), Vector(d), h))
    half = len(hits) // 2
    keep = []
    for seq in (hits[:half], list(reversed(hits[half:]))):
        run, y_prev = [], -1e9
        for e in seq:
            if e[2][0].y > y_prev + 0.02 or abs(e[2][0].x) < s["W"] / 2 - 0.45:
                run.append(e)
                y_prev = max(y_prev, e[2][0].y)
        keep.append(run)
    grid = []
    for o, d, h in keep[0] + list(reversed(keep[1])):
        n0 = Vector((h[1].x, h[1].y, 0)).normalized()
        inner = h[0] - n0 * 0.06
        hb = surf.hit(Vector((inner.x, inner.y, -1.0)), Vector((0, 0, 1)))
        z_low = min(z_lo, hb[0].z - 0.012) if hb and hb[0].z < zm else z_lo
        col = []
        last = h[0]
        for z, off in prof:
            if z < z_band and z_low < z_lo:
                z = z_band - (z_band - z) * (z_band - z_low) / (z_band - z_lo)
            hz = surf.hit(Vector((o.x, o.y, z)), d)
            # Under the body's lower edge there is nothing to hit: carry the last point straight down, and keep the
            # furthest-out point of the column so the lower rows stand clear of the decimated edge above them.
            p = hz[0] if hz and abs(hz[0].z - z) < 0.01 else Vector((last.x, last.y, z))
            if col and (p - last).dot(n0) < 0:
                p = p + n0 * min(0.03, -(p - last).dot(n0)) if z < z_band else p
            last = p
            col.append(p + n0 * off)
        grid.append((col, n0))
    nz = len(prof)
    verts = [[b.bm.verts.new(p) for p in col] for col, _ in grid]
    for i in range(len(grid) - 1):
        n = (grid[i][1] + grid[i + 1][1]).normalized()
        for j in range(nz - 1):
            (za, oa), (zb, ob) = prof[j], prof[j + 1]
            facing = n * (za - zb) + Vector((0, 0, ob - oa))     # outward normal of the profile segment
            row_part = "trim" if j == 0 and detail else (lower if zb < z_band - 1e-4 else part)
            b.face([verts[i][j], verts[i + 1][j], verts[i + 1][j + 1], verts[i][j + 1]], row_part, facing)
    # End caps beside the arches.
    for i, k in ((0, 1), (len(grid) - 1, len(grid) - 2)):
        p0, p1 = grid[i][0][0], grid[k][0][0]
        b.face(verts[i], part, Vector((0, p0.y - p1.y, 0)))
    return grid


def spoiler(b, surf, s, detail):
    """Hatchback roof spoiler over the tailgate glass: a body-coloured lip standing out over the glass, a high brake
    light in its trailing edge."""
    _, kr_in = s["rw"][0], s["W"] / 2 * s["tumble"] - 0.13 - s.get("rear_narrow", 0.05)
    y0 = -s["rw"][0] - 0.10                  # spoiler root, on the roof (Blender y)
    y1 = -s["rw"][0] + 0.02                  # over the top of the glass
    nx = 8 if detail else 3
    hw = kr_in + 0.06
    rows = []
    for i in range(nx + 1):
        x = -hw + 2 * hw * i / nx
        ha, hb = surf.hit((x, y0, 4), (0, 0, -1)), surf.hit((x, y1, 4), (0, 0, -1))
        if not (ha and hb):
            continue
        za, zb = ha[0].z, hb[0].z
        sec = [(y0 - 0.02, za - 0.004), (y0 + 0.06, za + 0.028), (y1 + 0.06, zb + 0.004), (y1 + 0.05, zb - 0.03),
               (y1 - 0.02, zb - 0.012)]
        rows.append([b.bm.verts.new((x * (1 - 0.06 * (k >= 2)), y, z)) for k, (y, z) in enumerate(sec)])
    # Section faces: 0 the front slope (up), 1 the top (up, a little back), 2 the trailing edge (back), 3 the underside.
    facing = (Vector((0, -0.4, 1)), Vector((0, 0.3, 1)), Vector((0, 1, 0)), Vector((0, 0.2, -1)))
    for i in range(len(rows) - 1):
        xm = (rows[i][0].co.x + rows[i + 1][0].co.x) / 2
        for k in range(4):
            part = "paint"
            if k == 2 and detail and abs(xm) < 0.18:
                part = "brakelight"
            elif k == 3:
                part = "trim"
            b.face([rows[i][k], rows[i + 1][k], rows[i + 1][k + 1], rows[i][k + 1]], part, facing[k])
    for r, sgn in ((rows[0], -1), (rows[-1], 1)):
        b.face(r, "paint", Vector((sgn, 0, 0)))


def rear_details(b, surf, s, detail):
    """Reflectors on the bumper corners, a rear fog lamp, the exhaust, the boot-lid chrome strip and the wiper."""
    rb = s["rear_bumper"]
    z_lo, z_hi = rb["z"]
    hw = s["W"] / 2 * 0.86
    if detail:
        for side in (-1, 1):
            z_band = rb.get("band", z_lo + 0.10)
            end_decal(b, surf, side * (hw - 0.04), rb.get("z_reflector", (z_lo + z_band) / 2 + 0.01), False, side,
                      rect(0.11, 0.03), "taillight", 35, 2, 1, lift=0.005)
        if rb.get("fog"):
            end_decal(b, surf, rb["fog"], z_lo + 0.06, False, 1, rect(0.16, 0.035), "taillight", 0, 2, 1, lift=0.003)
        if rb.get("exhaust"):
            # A short pipe under the bumper, its dark end just visible.
            x = rb["exhaust"]
            h = surf.hit((x, 10, z_lo + 0.02), (0, -1, 0))
            y = (h[0].y if h else s["L"] / 2) - 0.02
            b.box((x, y - 0.06, z_lo - 0.03), (0.055, 0.16, 0.045), "chassis", bevel=0.012, segments=1)
            b.box((x, y + 0.021, z_lo - 0.03), (0.035, 0.006, 0.026), "underside")
    if detail and s.get("chrome_r"):
        # Chrome strip across the boot lid above the plate.
        end_decal(b, surf, 0.0, s["chrome_r"], False, 1, rect(0.66, 0.02), "chrome", 0, 4, 1, lift=0.003)
    if detail and s.get("rear_wiper"):
        # Wiper parked along the bottom of the rear glass, from the centre pivot.
        zb = s["rw"][2] + 0.07
        rays = [((x_, 10, zb + 0.02 * (x_ / 0.5)), (0, -1, 0)) for x_ in [-0.02 + 0.07 * i for i in range(8)]]
        strip(b, surf, rays, 0.014, "trim", lift=0.008)


# ---- Models ----
# Spec keys: L, W (length, width), top (side outline, front bumper over the roof to the rear bumper, x forward), belt,
# wheelbase, wheel_r, arch_r, tumble, dlo (side glass: front x, rear x at the belt, rear x at the top), pillars (black
# bands between side windows), ws_top (x where windscreen meets roof), rw (rear glass: top x, top z, bottom z),
# head/tail (wrapped light outlines, see Wrap; a model without "tail" uses tail_shape/z_tail/tail_yaw/tail_in instead),
# tail_inner (inner tail-light bands), grille_drop (grille bottom below the headlight's inner end), z_plate (front plate
# centre; default under the grille), intake (lower intake width, height), z_plate_r, x_plate_r, doors (shut lines: x,
# lowest z), bonnet (x of the windscreen base, half width there), boot (deck front x, lid half width, lid bottom z),
# tailgate (half width, bottom z), handles, mirror (x, z), cladding/valance/black_bumpers/bumper, lip (arch lip part),
# flare (wheel-arch haunch), body_ratio, y_rear (rear bound kept from v5), rear_bumper (see rear_bumper()), rear_taper
# (plan taper, length at the tail), spoiler, rear_wiper, chrome_r, tail_split (x, z0, z1 of the gap through the lamp).

def fit_rear(b, y_max, span=0.40):
    """
    Keep the v5 length so the files swap in Unity: if the bumper, plate or rear hardware stand past y_max, squeeze the
    last `span` metres of the vehicle linearly back to it (a few percent, unseen; wheels are added afterwards).
    """
    top = max(v.co.y for v in b.bm.verts)
    if top <= y_max:
        return
    y0 = y_max - span
    k = (y_max - y0) / (top - y0)
    for v in b.bm.verts:
        if v.co.y > y0:
            v.co.y = y0 + (v.co.y - y0) * k


def car(name, paint, s, detail, extra=None):
    LIFT["scale"] = 1.0 if detail else 3.0
    b = Builder()
    # The far version starts from a coarse body, so its colour cuts are straight before the final collapse.
    car_body(b, s, None if detail else LOD_BODY_RATIO)
    body_trim(b, s)
    surf = Surface(b, s["L"], s["W"])
    # The far version keeps the body's own bumper colours: a separate shell and the spoiler would cost the triangles
    # the body needs for its silhouette, and collapse into wings.
    if detail and "rear_bumper" in s:
        rear_bumper(b, surf, s, detail)
    if detail and s.get("spoiler"):
        spoiler(b, surf, s, detail)
    # Cast the details on the body with its bumper and spoiler.
    surf = Surface(b, s["L"], s["W"])
    car_details(b, surf, s, detail)
    rear_details(b, surf, s, detail)
    if detail and s.get("lip"):
        arch_lips(b, surf, s, s["lip"])
    if extra:
        extra(b, surf)
    fit_rear(b, s["y_rear"])
    if detail:
        mirrors(b, surf, s["W"], s["mirror"][0], s["mirror"][1], detail)
        wheels(b, s, detail, surf)
        return b.to_object(name, paint)
    # Far version: mirrors and wheels are built clean and added after the collapse, which would turn them into
    # spikes and hexagons.
    obj = b.to_object(name, paint)
    b2 = Builder()
    mirrors(b2, surf, s["W"], s["mirror"][0], s["mirror"][1], False)
    wheels(b2, s, False, surf)
    return lod_join(obj, b2.to_object(name + "_parts", paint))


def smooth_far(obj):
    """
    Far-version shading: the collapsed body is coarse, so plain smooth normals still show every facet and hard edges
    at 40 degrees cut the bonnet into slabs. Mark only real corners (over 60 degrees) hard and weight each vertex normal
    by face area, so big panels shade flat and smooth and narrow strips bend instead. The normals are stored as custom
    normals and go into the FBX (Unity: Normals = Import).
    """
    # Hard edges: real corners, and every edge between two palette parts (glass to paint, lamp to body), so one part's
    # shading never smears into the next.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.active
    for e in bm.edges:
        if len(e.link_faces) != 2:
            e.smooth = False
            continue
        fa, fb = e.link_faces
        same = (fa.loops[0][uv].uv - fb.loops[0][uv].uv).length < 1e-4
        e.smooth = same and e.calc_face_angle(0.0) <= math.radians(60)
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(obj.data)
    bm.free()
    mod = obj.modifiers.new("Weighted", "WEIGHTED_NORMAL")
    mod.mode = "FACE_AREA"
    mod.keep_sharp = True
    mod.weight = 70
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)


def lod_join(body, parts):
    """Collapse the body to what is left of LOD1_TRIS after the parts, then join the parts on."""
    target = LOD1_TRIS - tri_count(parts)
    before = tri_count(body)
    angle = dissolve(body, target)
    print(f"[Vehicles] LOD {body.name} ({body.get('parts')}): body {before} -> {tri_count(body)} (planar {angle:.0f} deg), "
          f"target {target}, parts {tri_count(parts)}")
    collapse(body, target)
    smooth_far(body)
    bpy.ops.object.select_all(action="DESELECT")
    parts.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body["lod_done"] = True
    return body


def lens_tiles(t_smoke, s_rev, t_brake):
    """
    Tail-lamp face tiles over the whole lens (s 0.03..0.97, t 0.06..0.94) at one lift, so no inner layer can dip
    into the lens below: a smoked upper band, and under it the reverse lens at the inner end, a bright brake band and
    the tail red.
    """
    lift = 0.0125
    return [("trim", ST(0.03, t_smoke, 0.97, 0.94), lift), ("reverse", ST(0.03, 0.06, s_rev, t_smoke), lift),
            ("brakelight", ST(s_rev, t_brake, 0.97, t_smoke), lift), ("taillight", ST(s_rev, 0.06, 0.97, t_brake), lift)]


# Hatchback (Clio-sized): short bonnet, roof sloping down to a raked tailgate, thick C-pillar, no quarter glass.
HATCH = dict(
    y_rear=2.06,   # rear bound of v5, kept
    L=4.05, W=1.74, belt=0.99, wheelbase=2.58, wheel_r=0.315, arch_r=0.35, tumble=0.84,
    top=[(2.00, 0.32), (2.03, 0.50), (2.02, 0.64), (1.97, 0.74), (1.84, 0.83), (1.45, 0.90), (0.98, 0.96),
         (0.62, 1.19), (0.28, 1.40), (-0.30, 1.44), (-0.95, 1.41), (-1.35, 1.33), (-1.70, 1.12), (-1.90, 0.97),
         (-1.99, 0.88), (-2.02, 0.60), (-2.00, 0.32)],
    dlo=(0.86, -1.15, -0.95), pillars=[(0.03, -0.08)], ws_top=0.30, rw=(-1.37, 99, 1.04), rear_narrow=0.08,
    head=dict(pivot=(0.40, 0.58), a=(-4, 42), zb=(0.645, 0.715), zt=(0.735, 0.755), bow=1.4),
    tail=dict(pivot=(0.30, 0.45), a=(8, 80), zb=(0.87, 0.91), zt=(1.04, 1.035), bow=1.0),
    tail_inner=lens_tiles(0.58, 0.27, 0.25),
    tail_split=(0.56, 0.86, 1.06), spoiler=True, rear_wiper=True,
    rear_bumper=dict(z=(0.30, 0.64), band=0.40, fog=0.30, exhaust=-0.45),
    grille_drop=0.04, z_plate=0.51, intake=(0.95, 0.08), z_plate_r=0.79,
    doors=[(0.90, 0.24), (0.0, 0.24), (-0.94, 0.27)], bonnet=(0.98, 0.62), tailgate=(0.56, 0.66),
    handles=[(0.18, 0.88), (-0.75, 0.88)], mirror=(0.82, 1.04), cladding=True, lip="paint",
)

# Sedan (Egea/Megane-sized): long cabin, rear screen down to a real boot deck, small quarter glass behind the doors.
SEDAN = dict(
    y_rear=2.32,
    L=4.55, W=1.77, belt=1.0, wheelbase=2.65, wheel_r=0.315, arch_r=0.35, tumble=0.84,
    top=[(2.27, 0.32), (2.29, 0.50), (2.28, 0.64), (2.23, 0.75), (2.10, 0.84), (1.65, 0.92), (1.12, 0.98),
         (0.70, 1.20), (0.32, 1.42), (-0.30, 1.47), (-0.80, 1.42), (-1.10, 1.33), (-1.50, 1.10), (-1.62, 1.06),
         (-2.18, 1.03), (-2.27, 0.94), (-2.29, 0.60), (-2.26, 0.32)],
    dlo=(0.95, -1.30, -0.95), pillars=[(0.06, -0.06), (-0.98, -1.04)], ws_top=0.36, rw=(-0.86, 99, 1.12),
    head=dict(pivot=(0.42, 0.60), a=(-5, 42), zb=(0.665, 0.735), zt=(0.755, 0.775), bow=1.4),
    tail=dict(pivot=(0.40, 0.45), a=(6, 78), zb=(0.85, 0.87), zt=(0.99, 1.0), bow=1.0),
    tail_inner=lens_tiles(0.62, 0.26, 0.28),
    tail_split=(0.60, 0.84, 1.01), chrome_r=0.885,
    rear_bumper=dict(z=(0.30, 0.70), band=0.40, exhaust=-0.45),
    grille_drop=0.05, intake=(1.0, 0.11), z_plate_r=0.79,
    doors=[(0.98, 0.24), (0.04, 0.24), (-1.0, 0.27)], bonnet=(1.10, 0.66), boot=(-1.58, 0.60, 0.72),
    handles=[(0.24, 0.88), (-0.78, 0.88)], mirror=(0.92, 1.04), lip="paint",
)

# High-roof van (Doblo/Caddy type): big lamps swept back towards the A-pillars, black bumpers and side cladding.
VAN = dict(
    y_rear=2.25,
    L=4.40, W=1.83, belt=1.08, wheelbase=2.75, wheel_r=0.325, arch_r=0.36, tumble=0.95,
    top=[(2.20, 0.34), (2.22, 0.60), (2.20, 0.78), (2.10, 0.90), (1.90, 0.98), (1.45, 1.06), (1.15, 1.25),
         (0.80, 1.78), (0.55, 1.84), (-2.05, 1.85), (-2.18, 1.80), (-2.21, 1.4), (-2.22, 0.34)],
    dlo=(1.06, -0.85, -0.85), pillars=[(0.26, 0.10)], ws_top=0.82, rw=(-2.02, 1.74, 1.30), pillar_in=0.13,
    rear_narrow=0.14,
    head=dict(pivot=(0.45, 0.60), a=(-3, 40), zb=(0.78, 0.84), zt=(0.88, 0.90), bow=1.4),
    tail=dict(pivot=(0.62, 0.25), a=(6, 80), zb=(0.90, 0.92), zt=(1.40, 1.38), bow=1.0),
    tail_inner=[("brakelight", ST(0.03, 0.66, 0.97, 0.94), 0.0125), ("taillight", ST(0.03, 0.56, 0.97, 0.66), 0.0125),
                ("reverse", ST(0.03, 0.42, 0.97, 0.56), 0.0125), ("taillight", ST(0.03, 0.06, 0.97, 0.42), 0.0125)],
    rear_bumper=dict(z=(0.26, 0.62), part="plastic", band=0.30, bulge=0.04, step=0.045, z_reflector=0.36),
    tail_out=0.018, tail_dome=0.022, tail_grid=(4, 6),
    rear_taper=(0.17, 0.5), x_plate_r=0.40,
    grille_drop=0.04, z_plate=0.50, intake=(0.9, 0.09), z_plate_r=0.93,
    doors=[(1.08, 0.24), (0.18, 0.24), (-0.95, 0.27)], bonnet=(1.18, 0.70),
    handles=[(0.30, 0.97), (0.02, 0.97)], mirror=(1.0, 1.17), black_bumpers=True, bumper=(0.64, 0.64),
    cladding=True, valance=0.10,
)


def hatchback(paint, detail=True, name=None):
    return car(name or f"Hatchback_{paint}", paint, HATCH, detail)


def sedan(paint, taxi=False, detail=True, name=None):
    def sign(b, surf):
        if taxi:
            # Istanbul taxi roof sign on a black base.
            h = surf.hit((0, 0.2, 5), (0, 0, -1))
            z = h[0].z if h else 1.47
            b.box((0.0, 0.2, z + 0.03), (0.66, 0.26, 0.05), "plastic")
            b.box((0.0, 0.2, z + 0.14), (0.62, 0.22, 0.17), "taxisign", bevel=0.02 if detail else 0.0)
    return car(name or f"{'Taxi' if taxi else 'Sedan'}_{paint}", paint, SEDAN, detail, sign)


def van(paint, detail=True, name=None):
    def extras(b, surf):
        # Roof rails on feet, seated on the roof; sliding-door rail and the rear-door split.
        for side in (-1, 1):
            x = side * 0.66
            y0, y1 = -0.40, 1.70
            hz = []
            for y in (y0, (y0 + y1) / 2, y1):
                h = surf.hit((x, y, 5), (0, 0, -1))
                hz.append(h[0].z if h else 1.84)
            zr = max(hz) + 0.045
            b.box((x, (y0 + y1) / 2, zr), (0.035, y1 - y0, 0.03), "plastic")
            for y, zz in zip((y0, y1), (hz[0], hz[2])):
                b.box((x, y, (zz + zr) / 2), (0.05, 0.1, zr - zz + 0.02), "plastic")
            if detail:
                strip(b, surf, [((side * 4, -fx, 1.06), (-side, 0, 0)) for fx in [-0.9 - 0.12 * i for i in range(10)]],
                      0.025, "trim")
        if detail:
            strip(b, surf, [((0, 10, 0.70 + 0.1 * i), (0, -1, 0)) for i in range(12)], 0.012, "trim")
            # Door handle recess beside the split, and the high brake light above the glass.
            end_decal(b, surf, -0.14, 0.93, False, 1, rect(0.17, 0.065), "trim", 0, 2, 1, lift=0.003)
            end_decal(b, surf, -0.14, 0.93, False, 1, rect(0.13, 0.025), "plastic", 0, 2, 1, lift=0.0045)
            end_decal(b, surf, 0.0, 1.80, False, 1, rect(0.26, 0.035), "brakelight", 0, 2, 1, lift=0.004)
    return car(name or f"Van_{paint}", paint, VAN, detail, extras)


def truck_cab(b, W, axle_f, r, detail):
    """
    The tilt cab of a light truck (generic NPR / Canter / Daily type): a box with well rounded vertical front corners
    and roof edges (bevel weights), a slightly raked windscreen over the upper 45 % of the front, and the front wheel arch
    cut by a boolean. Built as an object so the bevel and boolean modifiers can be used, then copied into the builder.
    """
    # Side outline (forward, up): front panel, windscreen, roof, back.
    profile = [(3.30, 0.50), (3.33, 1.40), (3.14, 2.20), (3.02, 2.32), (1.55, 2.32), (1.55, 0.50)]
    # Bevel weight per outline segment (the side-panel edge along it) and per outline vertex (the edge across the cab).
    seg_w = [1.0, 1.0, 1.0, 0.8, 0.35, 0.0]
    vtx_w = [0.0, 0.25, 0.7, 0.7, 0.45, 0.0]
    cb = bmesh.new()
    left = [cb.verts.new((-W / 2, -x, z)) for x, z in profile]
    right = [cb.verts.new((W / 2, -x, z)) for x, z in profile]
    n = len(profile)
    cb.faces.new(left)
    cb.faces.new(list(reversed(right)))
    for i in range(n):
        j = (i + 1) % n
        cb.faces.new([left[i], left[j], right[j], right[i]])
    bmesh.ops.recalc_face_normals(cb, faces=cb.faces[:])
    bw = cb.edges.layers.float.new("bevel_weight_edge")
    cb.edges.ensure_lookup_table()
    for e in cb.edges:
        a, c = e.verts
        ia = (left.index(a) if a in left else right.index(a))
        ic = (left.index(c) if c in left else right.index(c))
        if ia == ic:                       # across the cab
            e[bw] = vtx_w[ia]
        else:                              # along an outline segment on one side
            k = ia if (ia + 1) % n == ic else ic
            e[bw] = seg_w[k]
    me = bpy.data.meshes.new("cab")
    cb.to_mesh(me)
    cb.free()
    ob = bpy.data.objects.new("cab", me)
    bpy.context.scene.collection.objects.link(ob)
    bev = ob.modifiers.new("Round", "BEVEL")
    bev.limit_method = "WEIGHT"
    bev.width = 0.17
    bev.segments = 4 if detail else 1
    bev.profile = 0.5
    bev.harden_normals = False
    bpy.ops.mesh.primitive_cylinder_add(vertices=24 if detail else 10, radius=0.52, depth=W * 2,
                                        location=(0, -axle_f, r + 0.06), rotation=(0, math.pi / 2, 0))
    cyl = bpy.context.active_object
    boo = ob.modifiers.new("Arch", "BOOLEAN")
    boo.operation = "DIFFERENCE"
    boo.object = cyl
    deps = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(deps)
    tmp = bmesh.new()
    tmp.from_mesh(ev.to_mesh())
    ev.to_mesh_clear()
    vmap = {v: b.bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        try:
            nf = b.bm.faces.new([vmap[v] for v in f.verts])
            nf[b.part] = NAMES.index("paint")
        except ValueError:
            pass
    tmp.free()
    bpy.data.objects.remove(cyl)
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    bmesh.ops.recalc_face_normals(b.bm, faces=b.bm.faces[:])
    # Colour cuts: windscreen with a black seal, side window in a black frame, the door, the arch.
    # The far version has no window frames: only the glass outline is cut.
    for z in ((1.42, 1.47, 2.13, 2.18) if detail else (1.42, 2.18)):
        cut(b, (0, 0, z), (0, 0, 1))
    for xx in ((W / 2 - 0.16, W / 2 - 0.21) if detail else (W / 2 - 0.16,)):
        cut(b, (xx, 0, 0), (1, 0, 0))
        cut(b, (-xx, 0, 0), (1, 0, 0))
    for yy in ((-2.98, -2.93, -2.02, -1.97) if detail else (-2.93, -2.02)):
        cut(b, (0, yy, 0), (0, 1, 0))
    b.bm.normal_update()
    for f in b.bm.faces:
        if f[b.part] != NAMES.index("paint"):
            continue
        c, nrm = f.calc_center_median(), f.normal
        ax = abs(c.x)
        if nrm.y < -0.55 and 1.42 < c.z < 2.18 and ax < W / 2 - 0.16:
            frame = detail and (c.z < 1.47 or c.z > 2.13 or ax > W / 2 - 0.21)
            f[b.part] = NAMES.index("trim" if frame else "glass")
        elif abs(nrm.x) > 0.7 and 1.42 < c.z < 2.18 and -2.98 < c.y < -1.97:
            frame = detail and (c.z < 1.47 or c.z > 2.13 or c.y < -2.93 or c.y > -2.02)
            if not detail and not -2.93 < c.y < -2.02:
                continue
            f[b.part] = NAMES.index("trim" if frame else "glass")
        elif math.hypot(-c.y - axle_f, c.z - (r + 0.06)) < 0.525 and abs(nrm.x) < 0.7:
            f[b.part] = NAMES.index("underside")


def box_truck(paint, cargo, detail=True, name=None):
    """Light box truck (Turkish city delivery truck): tilt cab with rounded corners and a front wheel arch, ladder
    chassis, a box body seated on its subframe, dual rear wheels. Lamps sit flush in the bumper and the rear cross
    member. The far version gets its wheels and mirrors after the collapse (see car)."""
    LIFT["scale"] = 1.0 if detail else 3.0
    b = Builder()
    W = 2.05
    front = -3.3  # cab front at y = -3.3 (front is -Y)
    axle_f, r = 2.45, 0.42
    b.flat = not detail
    truck_cab(b, W, axle_f, r, detail)
    surf = Surface(b, 6.6, W)
    # Bumper with the lamps flush in its face, grille band, plate.
    by = front - 0.05
    b.box((0.0, by, 0.70), (W - 0.02, 0.16, 0.28), "plastic", bevel=0.02 if detail else 0.0)
    face_y = by - 0.08
    for side in (-1, 1):
        x = side * (W / 2 - 0.27)
        b.box((x, face_y - 0.001, 0.73), (0.34, 0.006, 0.15), "trim")
        b.box((x, face_y - 0.003, 0.73), (0.30, 0.006, 0.11), "headlight")
        b.box((side * (W / 2 - 0.07), face_y - 0.003, 0.73), (0.07, 0.006, 0.10), "indicator")
        if detail:
            # Cab step behind the front wheel, under the door.
            b.box((side * (W / 2 - 0.08), -1.78, 0.46), (0.2, 0.34, 0.05), "plastic")
            b.box((side * (W / 2 - 0.02), -1.78, 0.52), (0.04, 0.3, 0.12), "plastic")
            side_decal(b, surf, 3.0, 1.12, side, rect(0.05, 0.03), "indicator", lift=0.003)
            # Door: front edge behind the corner down to the arch, rear edge down to the step, bottom edge.
            fr_rays = [((side * 4, -2.98, z), (-side, 0, 0)) for z in (2.2, 1.9, 1.6, 1.3, 1.08)]
            strip(b, surf, fr_rays, 0.008)
            strip(b, surf, [((side * 4, -1.62, 2.2 - 0.25 * i), (-side, 0, 0)) for i in range(7)], 0.008)
            strip(b, surf, [((side * 4, yy, 0.66), (-side, 0, 0)) for yy in (-1.62, -1.75, -1.88)], 0.008)
            side_decal(b, surf, 1.85, 1.25, side, rect(0.14, 0.03), "trim", lift=0.003)
    # Grille: a narrow black band with two bars between the lamps and the windscreen.
    end_decal(b, surf, 0.0, 1.12, True, 1, rect(1.25, 0.13), "trim", 0, 3, 1, lift=0.003)
    if detail:
        for i in range(2):
            end_decal(b, surf, 0.0, 1.09 + 0.06 * i, True, 1, rect(1.15, 0.016), "plastic", 0, 2, 1, lift=0.0045)
        end_decal(b, surf, 0.0, 1.27, True, 1, rect(1.5, 0.02), "trim", 0, 3, 1, lift=0.003)
    b.box((0.0, face_y - 0.003, 0.62), (0.52, 0.006, 0.11), "plate")
    b.box((-0.235, face_y - 0.006, 0.62), (0.045, 0.006, 0.10), "plateblue")
    if detail:
        for cx, cw in ((-0.14, 0.075), (0.0, 0.13), (0.16, 0.13)):
            b.box((cx, face_y - 0.006, 0.62), (cw, 0.006, 0.055), "plate_text")
    # Ladder chassis from behind the bumper to the rear cross member; the box sits on a subframe on the rails.
    box_len = 4.6
    y0 = -1.35                     # box front, just behind the cab
    yb = y0 + box_len              # box rear face
    rail_top = 0.72
    for side in (-1, 1):
        if detail:
            b.box((side * 0.42, (front + 0.2 + yb) / 2, 0.62), (0.12, yb - front - 0.2, 0.2), "chassis")
            # Subframe runners on the rails and the box's side sills.
            b.box((side * 0.42, (y0 + yb) / 2, rail_top + 0.04), (0.12, box_len, 0.08), "chassis")
            b.box((side * 1.09, (y0 + yb) / 2, rail_top + 0.04), (0.07, box_len, 0.08), "chassis")
    if detail:
        for k_ in range(5):
            b.box((0.0, y0 + 0.2 + (box_len - 0.4) * k_ / 4, rail_top + 0.04), (2.2, 0.08, 0.06), "chassis")
    else:
        # Far version: one dark slab for the subframe and sills, one block for both rails.
        b.box((0.0, (y0 + yb) / 2, rail_top + 0.04), (2.25, box_len, 0.08), "chassis")
        b.box((0.0, (front + 0.2 + yb) / 2, 0.62), (0.96, yb - front - 0.2, 0.2), "chassis")
    zb_ = rail_top + 0.08
    b.box((0.0, (y0 + yb) / 2, zb_ + 1.25), (2.25, box_len, 2.5), cargo, bevel=0.03 if detail else 0.0)
    # Rear door split and edge posts, a few millimetres proud of the rear face.
    zc = zb_ + 1.25
    b.box((0.0, yb + 0.003, zc), (0.03, 0.006, 2.3), "chassis")
    for side in ((-1, 1) if detail else ()):
        b.box((side * 1.05, yb + 0.003, zc), (0.04, 0.006, 2.3), "chassis")
    if detail:
        # Rear portal: a header and a sill round the doors; on each door four hinges at the outer edge and two lock
        # rods with handles.
        b.box((0.0, yb + 0.012, zb_ + 2.45), (2.25, 0.024, 0.10), "chassis")
        b.box((0.0, yb + 0.012, zb_ + 0.05), (2.25, 0.024, 0.10), "chassis")
        for side in (-1, 1):
            for k_ in range(4):
                b.box((side * 1.05, yb + 0.02, zb_ + 0.35 + 0.6 * k_), (0.09, 0.03, 0.11), "chassis")
            for xr in (0.32, 0.80):
                x_ = side * xr
                b.box((x_, yb + 0.025, zc), (0.028, 0.028, 2.3), "rim")
                for zz in (zb_ + 0.18, zb_ + 2.32):
                    b.box((x_, yb + 0.02, zz), (0.07, 0.03, 0.06), "chassis")
                b.box((x_ + side * 0.06, yb + 0.045, zb_ + 1.15), (0.14, 0.024, 0.035), "rim")
            # Mud flap behind the rear wheels.
            b.box((side * (W / 2 - 0.15 - 0.13), 1.75 + 0.62, 0.36), (0.55, 0.012, 0.44), "plastic")
    # Rear cross member under the box: lamps and plate flush in its rear face; under-run bar on two brackets.
    b.box((0.0, yb - 0.07, 0.60), (2.0, 0.14, 0.18), "chassis")
    for side in (-1, 1):
        if detail:
            # Rear lamp cluster: a black housing on the cross member, three lenses standing out of it (indicator
            # outboard, tail and brake, reverse inboard), and a red reflector under the box corner.
            b.box((side * 0.78, yb + 0.012, 0.60), (0.40, 0.024, 0.15), "trim", bevel=0.008, segments=1)
            b.box((side * 0.93, yb + 0.03, 0.60), (0.09, 0.014, 0.11), "indicator", bevel=0.004, segments=1)
            b.box((side * 0.79, yb + 0.03, 0.60), (0.16, 0.014, 0.11), "taillight", bevel=0.004, segments=1)
            b.box((side * 0.65, yb + 0.03, 0.60), (0.09, 0.014, 0.11), "reverse", bevel=0.004, segments=1)
            b.box((side * 1.02, yb + 0.01, zb_ + 0.06), (0.14, 0.012, 0.05), "taillight")
        else:
            b.box((side * 0.78, yb + 0.003, 0.60), (0.36, 0.006, 0.12), "taillight")
        # Side guard between the axles, hung from the box sill; under-run bar brackets.
        b.box((side * 1.06, -0.35, 0.50), (0.04, 3.2, 0.06), "chassis")
        if detail:
            b.box((side * 0.42, yb - 0.2, 0.47), (0.08, 0.08, 0.22), "chassis")
            for yy in (-1.6, 0.9):
                b.box((side * 1.06, yy, 0.63), (0.04, 0.06, 0.22), "chassis")
    b.box((0.0, yb - 0.2, 0.40), (2.0, 0.1, 0.12), "chassis")
    b.box((0.0, yb + 0.003, 0.60), (0.52, 0.006, 0.11), "plate")
    b.box((0.235, yb + 0.006, 0.60), (0.045, 0.006, 0.10), "plateblue")
    name = name or f"BoxTruck_{paint}_{cargo.split('_')[1]}"
    # Mirrors and wheels; the far version adds them after the body collapse (see car).
    fit_rear(b, 3.26)
    b2 = b if detail else Builder()
    for side in (-1, 1):
        # Mirror on two arms from the A-pillar, standing out beside the windscreen corner.
        ay = -3.05
        for az in ((1.95, 1.50) if detail else ()):
            b2.box((side * (W / 2 + 0.07), ay, az), (0.18, 0.03, 0.03), "plastic")
        b2.box((side * (W / 2 + 0.18), ay, 1.72), (0.05, 0.16, 0.36), "plastic", bevel=0.01 if detail else 0.0)
        if detail:
            b2.box((side * (W / 2 + 0.18), ay + 0.082, 1.72), (0.04, 0.006, 0.32), "glass")
    # Wheels: front single, rear dual.
    for y, dual in ((-axle_f, False), (1.75, True)):
        for side in (-1, 1):
            x = side * (W / 2 - 0.15)
            wheel(b2, (x, y, r), r, 0.24, side, detail)
            if dual:
                wheel(b2, (x - side * 0.26, y, r), r, 0.24, side, False, bare=not detail)
    if detail:
        return b.to_object(name, paint)
    return lod_join(b.to_object(name, paint), b2.to_object(name + "_parts", paint))


BODY_RATIO = 0.30
LOD_BODY_RATIO = 0.06   # far version: coarse body before the colour cuts
FAR_RIM_DARK = False   # far wheels: rim disc colour (rim = silver, rim_dark = dark grey)
LOD1_TRIS = 420    # far version (D-009 budget); built from the low-detail variant, then collapsed


def dissolve(obj, target, max_angle=35.0):
    """
    Planar dissolve: merge nearly flat neighbours, never across a palette part boundary, with the smallest angle that
    reaches target triangles (or max_angle). Unlike a collapse it never moves a vertex, so colour boundaries stay
    straight. Returns the angle used.
    """
    def tris_at(angle):
        mod = obj.modifiers.new("Flat", "DECIMATE")
        mod.decimate_type = "DISSOLVE"
        mod.angle_limit = math.radians(angle)
        mod.delimit = {"UV"}
        deps = bpy.context.evaluated_depsgraph_get()
        me = obj.evaluated_get(deps).to_mesh()
        n = sum(len(p.vertices) - 2 for p in me.polygons)
        obj.evaluated_get(deps).to_mesh_clear()
        obj.modifiers.remove(mod)
        return n
    lo, hi = 0.5, max_angle
    if tris_at(hi) > target:
        lo = hi
    else:
        for _ in range(8):
            mid = (lo + hi) / 2
            if tris_at(mid) > target:
                lo = mid
            else:
                hi = mid
    mod = obj.modifiers.new("Flat", "DECIMATE")
    mod.decimate_type = "DISSOLVE"
    mod.angle_limit = math.radians(hi)
    mod.delimit = {"UV"}
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    # Concave n-gons are fine for the FBX exporter, but triangulate here so counts and shading match Unity.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.set_sharp_from_angle(angle=math.radians(40))
    return hi


def collapse(obj, target):
    """Collapse decimation to about target triangles, never across a palette part boundary (UV delimit)."""
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if tris <= target or obj.get("lod_done"):
        return
    mod = obj.modifiers.new("Decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = target / tris
    mod.delimit = {"UV"}
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    # Collapsing merges smooth and sharp regions; mark the real corners again so boxes do not shade like blobs.
    obj.data.set_sharp_from_angle(angle=math.radians(40))


def write_fbx(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def export(obj):
    path = os.path.join(OUT, obj.name + ".fbx")
    tris = write_fbx(obj, path)
    vs = [v.co for v in obj.data.vertices]
    lo = [min(v[i] for v in vs) for i in range(3)]
    hi = [max(v[i] for v in vs) for i in range(3)]
    print(f"[Vehicles] {obj.name}: {tris} triangles ({obj['parts']}) -> {path}")
    print(f"[Vehicles]   bounds x {lo[0]:.2f}..{hi[0]:.2f}, y {lo[1]:.2f}..{hi[1]:.2f}, z {lo[2]:.2f}..{hi[2]:.2f}")
    return tris


def export_lod1(lod, name, keep=False):
    """The far version (parked rows, side streets, the main road): the low-detail build collapsed to about LOD1_TRIS
    triangles, never across a palette part boundary (UV delimit). Written to <out>/LOD1/<name>.fbx."""
    collapse(lod, LOD1_TRIS)
    folder = os.path.join(OUT, "LOD1")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, name + ".fbx")
    tris = write_fbx(lod, path)
    print(f"[Vehicles] {name} LOD1: {tris} triangles -> {path}")
    if not keep:
        bpy.data.objects.remove(lod)
    return tris


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


# Contact sheet views: name -> (camera offset from the vehicle's origin, look-at point, lens in mm).
# Front is -Y. "above9m" is the trainee's view: eyes about 10.6 m over the street (9 m slab plus standing height),
# the car about 7 m away across the street, so the line of sight drops about 55 degrees.
VIEWS = {
    "front3q": ((3.9, -5.4, 1.5), (0.0, -0.4, 0.62), 32),
    "front": ((0.0, -6.5, 0.95), (0.0, 0.0, 0.62), 40),
    "side": ((8.5, 0.0, 1.0), (0.0, 0.0, 0.75), 38),
    "rear3q": ((-3.9, 5.4, 1.6), (0.0, 0.4, 0.7), 32),
    "above9m": ((-5.0, -5.0, 10.6), (0.0, 0.0, 0.5), 50),
    "above9m_rear": ((5.0, 5.0, 10.6), (0.0, 0.0, 0.5), 50),
    "frontclose": ((2.0, -3.4, 1.05), (0.35, -1.9, 0.7), 45),
    "rearclose": ((-2.0, 3.6, 1.15), (-0.35, 1.9, 0.72), 45),
    "rear": ((0.0, 5.5, 1.0), (0.0, 0.0, 0.75), 40),
}


def sheet_material(palette_img):
    mat = bpy.data.materials.new("VehiclePreview")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = palette_img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


def sheet_stage():
    """Ground, sun and an overcast sky, as in the scene."""
    scene = bpy.context.scene
    ground = bpy.data.meshes.new("Ground")
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=1000)
    gb.to_mesh(ground)
    gb.free()
    g = bpy.data.objects.new("Ground", ground)
    scene.collection.objects.link(g)
    gm = bpy.data.materials.new("Asphalt")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.08, 0.08, 0.085, 1)
    gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6
    g.data.materials.append(gm)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 2.5
    sun_obj = bpy.data.objects.new("Sun", sun)
    sun_obj.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun_obj)
    world = bpy.data.worlds.new("Overcast")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.58, 0.62, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.2
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    cam_obj = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 16
    return cam_obj


def contact_sheets(rows, palette_img):
    """
    rows: (label, [objects], views) - each row is rendered per view as tiles in a 3 x 2 grid (one object per tile, the others
    hidden) and saved as Logs/blender/<SHEET>_<label><view>.png.
    """
    import numpy as np
    scene = bpy.context.scene
    mat = sheet_material(palette_img)
    cam_obj = sheet_stage()
    tw, th = 800, 520
    scene.render.resolution_x, scene.render.resolution_y = tw, th
    all_objs = [o for _, objs, _ in rows for o in objs]
    for i, o in enumerate(all_objs):
        if not o.data.materials:
            o.data.materials.append(mat)
        o.location = (i * 25.0, 0, 0)
        o.rotation_euler = (0, 0, 0)
    tmp = os.path.join(PREVIEW, "_sheet_tile.png")
    for label, objs, views in rows:
        for view in views:
            if ONLY_VIEWS and (label + view) not in ONLY_VIEWS:
                continue
            off, look, lens = VIEWS[view]
            grid = np.zeros((th * 2, tw * 3, 4), dtype=np.float32)
            grid[..., :3] = 0.35
            grid[..., 3] = 1.0
            for k, o in enumerate(objs):
                for a in all_objs:
                    a.hide_render = a is not o
                base = Vector(o.location)
                # Longer vehicles (the box truck) are framed from further away.
                length = max(v.co.y for v in o.data.vertices) - min(v.co.y for v in o.data.vertices)
                cam_obj.location = base + Vector(off) * max(1.0, length / 4.6)
                cam_obj.rotation_euler = (base + Vector(look) - cam_obj.location).to_track_quat("-Z", "Y").to_euler()
                cam_obj.data.lens = lens
                scene.render.filepath = tmp
                bpy.ops.render.render(write_still=True)
                img = bpy.data.images.load(tmp)
                px = np.array(img.pixels[:], dtype=np.float32).reshape(th, tw, 4)
                bpy.data.images.remove(img)
                r, c = divmod(k, 3)
                # Blender pixels start at the bottom row; the grid is filled bottom-up too, so row 0 goes on top.
                y0 = (1 - r) * th
                grid[y0:y0 + th, c * tw:(c + 1) * tw] = px
            out = bpy.data.images.new("sheet", tw * 3, th * 2, alpha=True)
            out.pixels = grid.ravel().tolist()
            out.filepath_raw = os.path.join(PREVIEW, f"{SHEET}_{label}{view}.png")
            out.file_format = "PNG"
            out.save()
            bpy.data.images.remove(out)
            print("[Vehicles] Sheet:", os.path.join(PREVIEW, f"{SHEET}_{label}{view}.png"))
    if os.path.exists(tmp):
        os.remove(tmp)


def distance_sheets(near, far, distances=(20.0, 40.0), eye=10.6, azimuths=(-135.0, 45.0)):
    """
    The real viewing case for the far version: the trainee's eyes about 10.6 m over the street, the vehicle 20 or 40 m
    away (straight-line distance). Rendered at about 20 pixels per degree, roughly a Quest 2 eye, then every pixel
    shown as a 2 x 2 block. Per distance one sheet: near version on the top row, LOD1 below, one column per vehicle;
    the upper half of the sheet from the front corner, the lower half from the rear corner.
    Saved as Logs/blender/<SHEET>_dist<metres>m.png.
    """
    import numpy as np
    scene = bpy.context.scene
    cam_obj = scene.camera
    tw, th, up = 440, 280, 2
    hfov = tw / 20.0
    scene.render.resolution_x, scene.render.resolution_y = tw, th
    all_objs = near + far
    tmp = os.path.join(PREVIEW, "_dist_tile.png")
    for dist in distances:
        horiz = math.sqrt(max(dist ** 2 - eye ** 2, 1.0))
        rows = len(azimuths) * 2
        grid = np.zeros((th * rows, tw * len(near), 4), dtype=np.float32)
        grid[..., :3] = 0.35
        grid[..., 3] = 1.0
        for ai, az in enumerate(azimuths):
            d = Vector((math.cos(math.radians(az)), math.sin(math.radians(az)), 0.0))
            for ri, objs in enumerate((near, far)):
                for k, o in enumerate(objs):
                    for a in all_objs:
                        a.hide_render = a is not o
                    base = Vector(o.location)
                    look = base + Vector((0, 0, 0.7))
                    cam_obj.location = look + d * horiz + Vector((0, 0, eye - 0.7))
                    cam_obj.rotation_euler = (look - cam_obj.location).to_track_quat("-Z", "Y").to_euler()
                    cam_obj.data.sensor_fit = "HORIZONTAL"
                    cam_obj.data.lens = cam_obj.data.sensor_width / 2 / math.tan(math.radians(hfov / 2))
                    scene.render.filepath = tmp
                    bpy.ops.render.render(write_still=True)
                    img = bpy.data.images.load(tmp)
                    px = np.array(img.pixels[:], dtype=np.float32).reshape(th, tw, 4)
                    bpy.data.images.remove(img)
                    r = ai * 2 + ri
                    y0 = (rows - 1 - r) * th
                    grid[y0:y0 + th, k * tw:(k + 1) * tw] = px
        grid = grid.repeat(up, axis=0).repeat(up, axis=1)
        h_, w_ = grid.shape[:2]
        out = bpy.data.images.new("dist", w_, h_, alpha=True)
        out.pixels = grid.ravel().tolist()
        path = os.path.join(PREVIEW, f"{SHEET}_dist{int(dist)}m.png")
        out.filepath_raw = path
        out.file_format = "PNG"
        out.save()
        bpy.data.images.remove(out)
        print("[Vehicles] Sheet:", path)
    if os.path.exists(tmp):
        os.remove(tmp)


def builds():
    """(name, builder) for every exported vehicle; builder(detail) makes the mesh."""
    out = []
    for paint in ("white", "silver", "black", "red"):
        out.append((f"Hatchback_{paint}", lambda d, p=paint, n=f"Hatchback_{paint}": hatchback(p, d, n)))
    for paint in ("white", "silver", "blue", "black"):
        out.append((f"Sedan_{paint}", lambda d, p=paint, n=f"Sedan_{paint}": sedan(p, False, d, n)))
    out.append(("Taxi_taxi", lambda d: sedan("taxi", True, d, "Taxi_taxi")))
    for paint in ("white", "beige", "red"):
        out.append((f"Van_{paint}", lambda d, p=paint, n=f"Van_{paint}": van(p, d, n)))
    for paint, cargo in (("white", "cargo_blue"), ("white", "cargo_white"), ("blue", "cargo_grey")):
        n = f"BoxTruck_{paint}_{cargo.split('_')[1]}"
        out.append((n, lambda d, p=paint, c=cargo, n=n: box_truck(p, c, d, n)))
    return out


PREVIEW_KINDS = ("Hatchback_red", "Sedan_white", "Taxi_taxi", "Van_white", "BoxTruck_white_blue")
if "--kinds" in ARGS:   # quick runs only: preview just these kinds
    PREVIEW_KINDS = tuple(ARGS[ARGS.index("--kinds") + 1].split(","))


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    palette = write_palette()
    near, far = {}, {}
    total = lod_total = 0
    for name, build in builds():
        if QUICK and name not in PREVIEW_KINDS:
            continue
        obj = build(True)
        lod = build(False)
        lod.name = name + "_LOD1"
        if QUICK:
            collapse(lod, LOD1_TRIS)
            print(f"[Vehicles] {name}: {tri_count(obj)} triangles ({obj['parts']}); LOD1 {tri_count(lod)}")
            total += tri_count(obj)
            lod_total += tri_count(lod)
        else:
            total += export(obj)
            # The wheeled version for moving vehicles: body plus one mesh per axle (vehicle_wheels.py, wheel contract).
            vehicle_wheels.split_file(os.path.join(OUT, obj.name + ".fbx"), os.path.join(OUT, "Wheeled"), obj.name)
            lod_total += export_lod1(lod, name, keep=name in PREVIEW_KINDS)
        if name in PREVIEW_KINDS:
            near[name], far[name] = obj, lod
        else:
            bpy.data.objects.remove(obj)
    print(f"[Vehicles] Built {total} triangles near, LOD1 {lod_total} (out: {OUT}).")
    contact_sheets([("", [near[k] for k in PREVIEW_KINDS], VIEWS),
                    ("lod1_", [far[k] for k in PREVIEW_KINDS], ("above9m", "above9m_rear", "front3q", "rear3q", "rearclose"))], palette)
    if not ONLY_VIEWS or "dist" in ONLY_VIEWS:
        distance_sheets([near[k] for k in PREVIEW_KINDS], [far[k] for k in PREVIEW_KINDS])


main()
