# Builds the street vehicles of the Working at Height scene in Blender, from code, and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/vehicles.py -- <project root>
# Output: Assets/Models/Vehicles/<model>_<colour>.fbx, LOD1/<model>_<colour>.fbx, VehiclePalette.png, and a preview
# render in Logs/blender/.
#
# Car bodies are lofted from cross-sections along the side outline, smoothed by one subdivision level, with the wheel
# arches cut by booleans. The greenhouse is cut by planes wherever a colour changes (side glass following the roof
# line, black B-pillars and window seals, windscreen and rear window with a dark frit border), so glass edges are
# straight lines instead of face-centre staircases. Lights, grilles, plates and shut lines are thin shells projected
# onto the curved panels by ray casts ("decals" and "strips"); light clusters wrap round the corners. Wheels have a
# sidewall, a tread, a rim lip and five spokes over a dark dish. The far version (LOD1) is built from a variant without
# the small details and then collapsed, so its budget goes to the silhouette.
# Older versions: Tools/Blender/previous/vehicles_v1.py (extruded silhouettes), vehicles_v2.py (lofted body, box
# lights).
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

ROOT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.getcwd()
OUT = os.path.join(ROOT, "Assets", "Models", "Vehicles")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)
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
    "glass": ((0.085, 0.10, 0.12), 0.95),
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
        """An axis box, optionally turned about Z (yaw) and then tilted about X (pitch), around its centre."""
        sx, sy, sz = (s / 2 for s in size)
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


def car_body(b, s):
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
        """Half width seen from above: corners round in towards both bumpers."""
        s_ = max(0.0, (abs(x) - (L / 2 - 0.8)) / 0.8)
        return (W / 2 + grow) * (1.0 - 0.12 * s_ * s_)

    loops = []
    for x in xs:
        zt = zt_of(x)
        zb = min(bottom(x), zt - 0.1)
        w = plan(x)
        zbelt = min(belt, zt - 0.05)
        g = smoothstep(belt - 0.02, belt + 0.2, zt)   # 0 over the bonnet and boot, 1 along the cabin
        h = zbelt - zb
        half = [(0.0, zb), (w * 0.86, zb), (w * 1.0, zb + h * 0.4), (w * 0.985, zbelt)]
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
    dec.ratio = s.get("body_ratio", BODY_RATIO)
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
    for kk in (k, k - 0.055):
        cut(b, (kk, 0, 0), (1, 0, 0), front)
        cut(b, (-kk, 0, 0), (1, 0, 0), front)
    cut(b, (0, -ws_top, 0), (0, 1, 0), front)
    cut(b, (0, -(ws_top + 0.06), 0), (0, 1, 0), front)
    cut(b, (0, 0, seal + 0.05), (0, 0, 1), front)
    # Rear window (tailgate glass, sedan backlight or the van's rear-door glass), same frame.
    for kk in (kr, kr - 0.05):
        cut(b, (kk, 0, 0), (1, 0, 0), rear)
        cut(b, (-kk, 0, 0), (1, 0, 0), rear)
    cut(b, (0, -rw_top_x, 0), (0, 1, 0), rear)
    cut(b, (0, -(rw_top_x - 0.05), 0), (0, 1, 0), rear)
    cut(b, (0, 0, rw_bot), (0, 0, 1), rear)
    cut(b, (0, 0, rw_bot + 0.045), (0, 0, 1), rear)
    if rw_top_z < 9:
        cut(b, (0, 0, rw_top_z), (0, 0, 1), rear)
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
            frame = abs(c.x) > k - 0.055 or fx < ws_top + 0.06 or z < seal + 0.05
            f[b.part] = NAMES.index("trim" if frame else "glass")
            continue
        if abs(c.x) < kr and rw_bot < z < rw_top_z and fx < rw_top_x and nrm.y > -0.1:
            frame = abs(c.x) > kr - 0.05 or fx > rw_top_x - 0.05 or z < rw_bot + 0.045 or z > rw_top_z - 0.045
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
            if (fx > wb / 2 and c.z < zf) or (fx < -wb / 2 and c.z < zr):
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


def decal(b, surf, anchor, d, U, V, corners, part, nu=2, nv=1, lift=0.008, wall=0.0):
    """
    A thin shell on the body: the quad corners (u, v) in the plane through anchor spanned by U and V are sampled on a
    nu x nv grid, each sample is projected along d onto the surface and lifted along the surface normal.
    wall > 0 adds an edge down into the body (lights and plates read as separate parts at an angle).
    """
    d = Vector(d).normalized()
    anchor = Vector(anchor)
    lift *= LIFT["scale"]
    grid = []
    nsum = Vector((0, 0, 0))
    (u0, v0), (u1, v1), (u2, v2), (u3, v3) = corners
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            p_, q_ = i / nu, j / nv
            u = (1 - p_) * (1 - q_) * u0 + p_ * (1 - q_) * u1 + p_ * q_ * u2 + (1 - p_) * q_ * u3
            v = (1 - p_) * (1 - q_) * v0 + p_ * (1 - q_) * v1 + p_ * q_ * v2 + (1 - p_) * q_ * v3
            h = surf.hit(anchor + U * u + V * v - d * 0.8, d, 3.0)
            if h is None:
                row.append(None)
                continue
            p, n = h
            nsum += n
            row.append((b.bm.verts.new(p + n * lift), p, n))
        grid.append(row)
    if nsum.length == 0:
        return
    facing = nsum.normalized()
    for j in range(nv):
        for i in range(nu):
            q = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
            if all(q):
                b.face([e[0] for e in q], part, facing)
    if wall > 0:
        ring = [grid[0][i] for i in range(nu + 1)] + [grid[j][nu] for j in range(1, nv + 1)] + \
               [grid[nv][i] for i in range(nu - 1, -1, -1)] + [grid[j][0] for j in range(nv - 1, 0, -1)]
        ring = [e for e in ring if e]
        centre = sum((e[1] for e in ring), Vector()) / len(ring)
        base = [b.bm.verts.new(e[1] - e[2] * wall) for e in ring]
        for a in range(len(ring)):
            c_ = (a + 1) % len(ring)
            out = ((ring[a][1] + ring[c_][1]) / 2 - centre)
            b.face([ring[a][0], ring[c_][0], base[c_], base[a]], part, out)


def strip(b, surf, rays, width, part="trim", lift=0.008):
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
        q = p + n * lift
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


def end_decal(b, surf, x, z, front, side, corners, part, yaw=0.0, nu=2, nv=1, lift=0.008, wall=0.0):
    # Outlines are given with u outwards, so one outline serves both sides (end_frame flips U on the left).
    anchor, d, U, V = end_frame(surf, x, z, front, yaw, side)
    decal(b, surf, anchor, d, U, V, corners, part, nu, nv, lift, wall)


def side_decal(b, surf, fx, z, side, corners, part, lift=0.008, nu=1, nv=1):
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


def cluster(b, surf, anchor, d, U, V, corners, layers, nu, nv, wall=0.0):
    """
    A light cluster: one grid of surface hits over the housing outline, and every layer (part, quad in normalised
    (s, t), lift) built on that same piecewise-bilinear surface. Layers with more lift stay above the ones below at
    any curvature, so lenses never sink into their housing. The first layer gets the wall down into the body.
    """
    d = Vector(d).normalized()
    anchor = Vector(anchor)
    (u0, v0), (u1, v1), (u2, v2), (u3, v3) = corners

    def uv(s_, t_):
        u = (1 - s_) * (1 - t_) * u0 + s_ * (1 - t_) * u1 + s_ * t_ * u2 + (1 - s_) * t_ * u3
        v = (1 - s_) * (1 - t_) * v0 + s_ * (1 - t_) * v1 + s_ * t_ * v2 + (1 - s_) * t_ * v3
        return u, v

    hits = []
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            u, v = uv(i / nu, j / nv)
            row.append(surf.hit(anchor + U * u + V * v - d * 0.8, d, 3.0))
        hits.append(row)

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
        return p, n

    for li, (part, quad, lift) in enumerate(layers):
        (s0, t0), (s1, t1), (s2, t2), (s3, t3) = quad
        span_s = max(abs(s1 - s0), abs(s2 - s3))
        span_t = max(abs(t3 - t0), abs(t2 - t1))
        lnu, lnv = max(1, round(nu * span_s)), max(1, round(nv * span_t))
        grid = []
        for j in range(lnv + 1):
            row = []
            for i in range(lnu + 1):
                p_, q_ = i / lnu, j / lnv
                s_ = (1 - p_) * (1 - q_) * s0 + p_ * (1 - q_) * s1 + p_ * q_ * s2 + (1 - p_) * q_ * s3
                t_ = (1 - p_) * (1 - q_) * t0 + p_ * (1 - q_) * t1 + p_ * q_ * t2 + (1 - p_) * q_ * t3
                h = at(s_, t_)
                row.append((b.bm.verts.new(h[0] + h[1] * lift * LIFT["scale"]), h[0], h[1]) if h else None)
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
        if li == 0 and wall > 0:
            ring = [grid[0][i] for i in range(lnu + 1)] + [grid[j][lnu] for j in range(1, lnv + 1)] +                    [grid[lnv][i] for i in range(lnu - 1, -1, -1)] + [grid[j][0] for j in range(lnv - 1, 0, -1)]
            ring = [e for e in ring if e]
            centre = sum((e[1] for e in ring), Vector()) / len(ring)
            base = [b.bm.verts.new(e[1] - e[2] * wall) for e in ring]
            for a in range(len(ring)):
                c_ = (a + 1) % len(ring)
                b.face([ring[a][0], ring[c_][0], base[c_], base[a]], part,
                       (ring[a][1] + ring[c_][1]) / 2 - centre)


# Headlight layers in the housing's (s, t): black surround, reflector, two lenses, DRL strip along the bottom.
HEAD_LAYERS = [
    ("trim", FULL, 0.007),
    ("lamp_inner", ST(0.04, 0.10, 0.96, 0.90), 0.013),
    ("headlight", ST(0.08, 0.36, 0.44, 0.84), 0.019),
    ("headlight", ST(0.52, 0.38, 0.84, 0.82), 0.019),
    ("drl", ST(0.06, 0.14, 0.94, 0.28), 0.019),
]


def plate(b, surf, x, z, front, detail):
    """Turkish number plate: white, blue strip on the left with TR, characters as dark bars (34 ABC 123)."""
    w, h = 0.52, 0.11
    anchor, d, U, V = end_frame(surf, x, z, front, 0, 1)
    # u runs to the viewer's right: a viewer in front looks along +Y (right is +X), one behind along -Y (right is -X).
    U = Vector((1, 0, 0)) if front else Vector((-1, 0, 0))
    decal(b, surf, anchor, d, U, V, rect(w, h), "plate", 2, 1, lift=0.012, wall=0.014 if detail else 0.0)
    decal(b, surf, anchor, d, U, V, rect(0.045, h - 0.012, -w / 2 + 0.03), "plateblue", 1, 1, lift=0.018)
    if detail:
        u = -0.173
        for group in (2, 3, 3):
            for _ in range(group):
                decal(b, surf, anchor, d, U, V, rect(0.032, 0.05, u + 0.016), "plate_text", 1, 1, lift=0.018)
                u += 0.044
            u += 0.023


def car_details(b, surf, s, detail):
    L, W = s["L"], s["W"]
    hw = W / 2 * 0.86
    wb, arch_r, zc = s["wheelbase"], s["arch_r"], s["wheel_r"]
    xf, xr = wb / 2, -wb / 2
    nu = 3 if detail else 1
    for side in (-1, 1):
        # Headlight cluster: black surround, reflector, two lenses, a DRL strip; wraps round the corner.
        anchor, d, U, V = end_frame(surf, side * (hw - s.get("head_in", 0.2)), s["z_head"], True,
                                    s.get("head_yaw", 32), side)
        cluster(b, surf, anchor, d, U, V, s["head_shape"], HEAD_LAYERS if detail else [("headlight", FULL, 0.008)],
                5 if detail else 2, 2 if detail else 1, wall=0.012 if detail else 0.0)
        # Tail cluster: black surround, red lens, bright brake band, white reverse lens, (amber indicator).
        anchor, d, U, V = end_frame(surf, side * (hw - s.get("tail_in", 0.15)), s["z_tail"], False,
                                    s.get("tail_yaw", 38), side)
        layers = [("trim", FULL, 0.007), ("taillight", ST(0.05, 0.07, 0.95, 0.93), 0.013)] + s["tail_inner"]
        cluster(b, surf, anchor, d, U, V, s["tail_shape"], layers if detail else layers[1:2],
                4 if detail else 2, 3 if detail else 1, wall=0.012 if detail else 0.0)
        if detail:
            # Rear reflectors low on the bumper corners.
            end_decal(b, surf, side * (hw - 0.05), s["z_bumper_r"] - 0.16, False, side, rect(0.10, 0.03), "taillight",
                      30, 2, 1, lift=0.008)
            # Side indicator repeater on the front wing, behind the arch.
            side_decal(b, surf, xf - arch_r - 0.12, s["belt"] - 0.16, side, rect(0.07, 0.025), "indicator")
    # Grille slot between the headlights, the lower intake and a small badge.
    gw, gh = s["grille"]
    end_decal(b, surf, 0.0, s["z_head"] + s.get("grille_dz", -0.01), True, 1,
              [(-gw / 2, -gh / 2), (gw / 2, -gh / 2), (gw / 2 + 0.03, gh / 2), (-gw / 2 - 0.03, gh / 2)],
              "trim", 0, nu, 1, lift=0.008, wall=0.015 if detail else 0.0)
    iw, ih, iz = s["intake"]
    end_decal(b, surf, 0.0, iz, True, 1, [(-iw / 2 + 0.06, -ih / 2), (iw / 2 - 0.06, -ih / 2), (iw / 2, ih / 2),
                                          (-iw / 2, ih / 2)], "trim", 0, nu, 1, lift=0.008)
    if detail:
        end_decal(b, surf, 0.0, s["z_head"] + s.get("grille_dz", -0.01), True, 1, rect(0.06, 0.035), "chrome", 0, 1, 1,
                  lift=0.014)
    plate(b, surf, 0.0, s["z_plate"], True, detail)
    plate(b, surf, 0.0, s.get("z_plate_r", s["z_plate"]), False, detail)
    if not detail:
        return
    # ---- Shut lines and seams ----
    sw = 0.012
    belt = s["belt"]
    for side in (-1, 1):
        for fx, z_low in s["doors"]:
            zs = [belt - 0.03 - 0.07 * i for i in range(30)]
            zs = [z for z in zs if z > z_low]
            strip(b, surf, [((side * 4, -fx, z), (-side, 0, 0)) for z in zs], sw)
        # Bonnet edges along the wings, from the windscreen base to the nose.
        bx = side * s.get("bonnet_x", hw - 0.08)
        x0, x1 = s["bonnet"]
        n = 8
        strip(b, surf, [((bx, -(x0 + (x1 - x0) * i / n), 4), (0, 0, -1)) for i in range(n + 1)], sw)
        if s.get("tailgate_x"):
            # Tailgate edges on the back panel, bumper seam up to the glass.
            tgx = side * s["tailgate_x"]
            z0, z1 = s["z_bumper_r"] + 0.02, s["rw"][2] - 0.01
            strip(b, surf, [((tgx, 10, z0 + (z1 - z0) * i / 5), (0, -1, 0)) for i in range(6)], sw)
        if s.get("boot"):
            x0, x1 = s["boot"]
            strip(b, surf, [((side * (hw - 0.1), -(x0 + (x1 - x0) * i / 5), 4), (0, 0, -1)) for i in range(6)], sw)
    # Front edge of the bonnet across the nose, over the headlights.
    bx = s.get("bonnet_x", hw - 0.08)
    strip(b, surf, [((x, -10, s["bonnet_front_z"]), (0, 1, 0)) for x in [bx * (i / 6 - 0.5) * 2 for i in range(7)]], sw)
    if s.get("boot"):
        x0 = s["boot"][0]
        strip(b, surf, [((x, -x0, 4), (0, 0, -1)) for x in [(hw - 0.1) * (i / 6 - 0.5) * 2 for i in range(7)]], sw)
    # Bumper seams: a level line round the nose and tail from wheel arch to wheel arch.
    for front, zb in ((True, s["z_bumper"]), (False, s["z_bumper_r"])):
        if s.get("black_bumpers"):
            break
        axle = xf if front else xr
        centre = Vector((0, -axle, zb))
        rays = []
        for i in range(25):
            a = math.radians(-95 + 190 * i / 24)
            dirn = Vector((math.sin(a), -math.cos(a) if front else math.cos(a), 0))
            rays.append((centre + dirn * 4, -dirn))
        hits = [(o, d) for o, d in rays]
        kept = []
        for o, d in hits:
            h = surf.hit(o, d)
            if not h:
                continue
            fx = -h[0].y
            dz = zb - zc
            reach = math.sqrt(max(0.0, arch_r ** 2 - dz ** 2)) + 0.03
            if abs(fx - axle) > reach and (fx > axle if front else fx < axle):
                kept.append((o, d))
        strip(b, surf, kept, sw)
    for x, z in s["handles"]:
        for side in (-1, 1):
            side_decal(b, surf, x, z, side, rect(0.17, 0.035), "chrome", lift=0.012)


def mirrors(b, surf, W, fx, z, detail):
    """Door mirrors: a black base on the door, a painted housing with the glass facing back."""
    for side in (-1, 1):
        sx = surf.side_x(-fx, z - 0.04, side)
        b.box((sx + side * 0.03, -fx, z - 0.03), (0.07, 0.1, 0.06), "trim")
        hx = sx + side * 0.08
        b.box((hx, -fx + 0.01, z), (0.13, 0.085, 0.11), "paint", bevel=0.025 if detail else 0.0, yaw=side * 0.12,
              segments=1)
        if detail:
            b.box((hx + side * 0.005, -fx + 0.055, z), (0.10, 0.012, 0.08), "glass", yaw=side * 0.12)


def wheels(b, s, detail, dual_rear=False):
    wb, r, W = s["wheelbase"], s["wheel_r"], s["W"]
    width = s.get("tyre_w", 0.205)
    for y in (-wb / 2, wb / 2):
        for side in (-1, 1):
            x = side * (W / 2 - s.get("tyre_inset", 0.03) - width / 2)
            wheel(b, (x, y, r), r, width, side, detail)
            if dual_rear and y > 0:
                wheel(b, (x - side * (width + 0.02), y, r), r, width, side, detail)


def wheel(b, centre, r, width, side, detail=True, spokes=5):
    """A tyre (sidewall, rounded shoulder, tread) with a rim lip, a dark dish, spokes and a hub; the outer face points
    along side. The far version has a plain tyre and a flat rim disc."""
    cx, cy, cz = centre
    sides = 16 if detail else 10
    if detail:
        rings = [(-0.5, 0.70, "sidewall"), (-0.46, 0.93, "tyre"), (-0.36, 1.0, "tyre"), (0.36, 1.0, "tyre"),
                 (0.46, 0.93, "sidewall"), (0.5, 0.70, None)]
    else:
        rings = [(-0.5, 0.68, "tyre"), (-0.42, 0.98, "tyre"), (0.42, 0.98, "tyre"), (0.5, 0.68, None)]
    out_dir = Vector((side, 0, 0))

    def ring_at(x, rad):
        return [b.bm.verts.new((x, cy + rad * math.cos(2 * math.pi * i / sides), cz + rad * math.sin(2 * math.pi * i / sides)))
                for i in range(sides)]

    # Rings run from the inner bead (towards the car's centre) to the outer bead; each band takes its first ring's part.
    vs = [ring_at(cx + side * o * width, r * k_) for o, k_, _ in rings]
    for idx, (ra, rb) in enumerate(zip(vs, vs[1:])):
        part = rings[idx][2]
        for i in range(sides):
            j = (i + 1) % sides
            f = b.bm.faces.new([ra[i], ra[j], rb[j], rb[i]])
            f[b.part] = NAMES.index(part)
    out = vs[-1]
    f = b.bm.faces.new(vs[0])
    f[b.part] = NAMES.index("underside")
    xo = cx + side * 0.5 * width
    if not detail:
        disc = ring_at(xo - side * 0.03, r * 0.6)
        for i in range(sides):
            j = (i + 1) % sides
            f = b.bm.faces.new([out[i], out[j], disc[j], disc[i]])
            f[b.part] = NAMES.index("rim")
        f = b.bm.faces.new(disc)
        f[b.part] = NAMES.index("rim")
        return
    # Rim lip just inside the sidewall, the barrel going in, then the dark dish.
    lip = ring_at(xo - side * 0.008, r * 0.66)
    barrel = ring_at(xo - side * 0.03, r * 0.61)
    dish = ring_at(xo - side * 0.075, r * 0.58)
    for ra, rb, part in ((out, lip, "rim"), (lip, barrel, "rim"), (barrel, dish, "rim_dark")):
        for i in range(sides):
            j = (i + 1) % sides
            f = b.bm.faces.new([ra[i], ra[j], rb[j], rb[i]])
            f[b.part] = NAMES.index(part)
    f = b.bm.faces.new(dish)
    f[b.part] = NAMES.index("rim_dark")
    # Spokes: tapered bars from the hub to the barrel, standing out of the dish, with side walls.
    xs_front, xs_back = xo - side * 0.022, xo - side * 0.07
    for k_ in range(spokes):
        a = 2 * math.pi * k_ / spokes + 0.3
        ca, sa = math.cos(a), math.sin(a)
        pa, pb = -sa, ca
        pts = []
        for rad, hw_ in ((r * 0.14, 0.028), (r * 0.6, 0.042)):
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
    # Hub cap.
    hub_sides = 8
    hub_f = [b.bm.verts.new((xo - side * 0.018, cy + r * 0.15 * math.cos(2 * math.pi * i / hub_sides),
                             cz + r * 0.15 * math.sin(2 * math.pi * i / hub_sides))) for i in range(hub_sides)]
    b.face(hub_f, "chrome", out_dir)


# ---- Models ----
# Spec keys: L, W (length, width), top (side outline, front bumper over the roof to the rear bumper, x forward), belt,
# wheelbase, wheel_r, arch_r, tumble, dlo (side glass: front x, rear x at the belt, rear x at the top), pillars (black
# bands between side windows), ws_top (x where windscreen meets roof), rw (rear glass: top x, top z, bottom z),
# z_head/z_tail/z_plate (light and plate heights), head_shape/tail_shape (light outlines, u outwards and v up from the
# anchor), doors (shut lines: x, lowest z), bonnet (x from windscreen base to nose), handles, mirror (x, z).

def car(name, paint, s, detail, extra=None):
    LIFT["scale"] = 1.0 if detail else 3.0
    b = Builder()
    car_body(b, s)
    body_trim(b, s)
    surf = Surface(b, s["L"], s["W"])
    car_details(b, surf, s, detail)
    mirrors(b, surf, s["W"], s["mirror"][0], s["mirror"][1], detail)
    if extra:
        extra(b, surf)
    wheels(b, s, detail)
    return b.to_object(name, paint)


HEAD_CAR = [(-0.20, -0.055), (0.15, -0.03), (0.18, 0.07), (-0.20, 0.045)]

HATCH = dict(
    L=4.05, W=1.74, belt=1.0, wheelbase=2.58, wheel_r=0.31, arch_r=0.35, tumble=0.84,
    top=[(2.03, 0.32), (2.04, 0.58), (2.0, 0.72), (1.86, 0.84), (1.45, 0.91), (0.98, 0.97), (0.62, 1.22),
         (0.28, 1.42), (-0.4, 1.47), (-1.25, 1.45), (-1.78, 1.36), (-1.93, 1.18), (-1.99, 0.96), (-2.02, 0.62),
         (-2.0, 0.32)],
    dlo=(0.86, -1.42, -1.30), pillars=[(0.03, -0.08), (-0.92, -1.0)], ws_top=0.34, rw=(-1.75, 99, 1.02),
    rear_narrow=0.06,
    z_head=0.76, z_tail=0.98, z_plate=0.48, z_plate_r=0.50, z_bumper=0.66, z_bumper_r=0.64, bonnet_front_z=0.84,
    head_shape=HEAD_CAR,
    tail_shape=[(-0.09, -0.12), (0.09, -0.10), (0.09, 0.15), (-0.07, 0.15)], tail_in=0.06, tail_yaw=45,
    tail_inner=[("brakelight", ST(0.14, 0.56, 0.86, 0.86), 0.019), ("reverse", ST(0.14, 0.14, 0.55, 0.40), 0.019)],
    grille=(0.62, 0.07), intake=(0.95, 0.13, 0.36),
    doors=[(0.90, 0.24), (0.0, 0.24), (-0.94, 0.27)], bonnet=(0.98, 1.95), tailgate_x=0.56,
    handles=[(0.70, 0.89), (-0.22, 0.89)], mirror=(0.82, 1.04), cladding=True,
)

SEDAN = dict(
    L=4.55, W=1.77, belt=1.0, wheelbase=2.65, wheel_r=0.31, arch_r=0.35, tumble=0.84,
    top=[(2.27, 0.32), (2.28, 0.58), (2.22, 0.72), (2.06, 0.84), (1.55, 0.92), (1.08, 0.98), (0.68, 1.22),
         (0.32, 1.43), (-0.45, 1.46), (-1.0, 1.40), (-1.48, 1.10), (-1.62, 1.04), (-2.18, 1.02), (-2.27, 0.92),
         (-2.29, 0.6), (-2.26, 0.32)],
    dlo=(0.92, -1.28, -0.98), pillars=[(0.06, -0.06)], ws_top=0.38, rw=(-1.02, 99, 1.12),
    z_head=0.77, z_tail=0.92, z_plate=0.48, z_plate_r=0.62, z_bumper=0.67, z_bumper_r=0.74, bonnet_front_z=0.85,
    head_shape=HEAD_CAR,
    tail_shape=[(-0.22, -0.05), (0.10, -0.065), (0.115, 0.06), (-0.22, 0.05)], tail_in=0.16, tail_yaw=30,
    tail_inner=[("brakelight", ST(0.36, 0.40, 0.92, 0.80), 0.019), ("reverse", ST(0.07, 0.22, 0.28, 0.80), 0.019)],
    grille=(0.62, 0.07), intake=(0.95, 0.13, 0.36),
    doors=[(0.98, 0.24), (0.04, 0.24), (-1.0, 0.27)], bonnet=(1.08, 2.18), boot=(-1.58, -2.2),
    handles=[(0.78, 0.89), (-0.18, 0.89)], mirror=(0.9, 1.04),
)

VAN = dict(
    L=4.40, W=1.83, belt=1.08, wheelbase=2.75, wheel_r=0.32, arch_r=0.36, tumble=0.95,
    top=[(2.20, 0.34), (2.21, 0.62), (2.15, 0.80), (1.95, 0.95), (1.45, 1.05), (1.15, 1.25), (0.80, 1.78),
         (0.55, 1.84), (-2.05, 1.85), (-2.18, 1.80), (-2.21, 1.4), (-2.22, 0.34)],
    dlo=(1.06, -0.85, -0.85), pillars=[(0.26, 0.10)], ws_top=0.82, rw=(-2.02, 1.74, 1.30), pillar_in=0.13,
    rear_narrow=0.14,
    z_head=0.88, z_tail=1.12, z_plate=0.50, z_plate_r=0.56, z_bumper=0.62, z_bumper_r=0.66, bonnet_front_z=0.97,
    head_shape=[(-0.17, -0.06), (0.15, -0.05), (0.16, 0.085), (-0.17, 0.06)], head_in=0.2, head_yaw=30,
    tail_shape=[(-0.07, -0.20), (0.07, -0.20), (0.07, 0.20), (-0.07, 0.20)], tail_in=0.04, tail_yaw=60,
    tail_inner=[("brakelight", ST(0.12, 0.68, 0.88, 0.92), 0.019), ("indicator", ST(0.12, 0.40, 0.88, 0.62), 0.019),
                ("reverse", ST(0.12, 0.10, 0.88, 0.34), 0.019)],
    grille=(0.75, 0.10), grille_dz=0.0, intake=(1.0, 0.12, 0.38),
    doors=[(1.08, 0.24), (0.18, 0.24), (-0.95, 0.27)], bonnet=(1.18, 2.1), bonnet_x=0.72,
    handles=[(0.82, 0.97), (0.0, 0.97)], mirror=(1.0, 1.17), black_bumpers=True, bumper=(0.64, 0.64),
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
    return car(name or f"Van_{paint}", paint, VAN, detail, extras)


def box_truck(paint, cargo, detail=True, name=None):
    """Light box truck (Turkish city delivery truck): tilt cab, ladder chassis, box body, dual rear wheels."""
    LIFT["scale"] = 1.0 if detail else 3.0
    b = Builder()
    W = 2.05
    front = -3.3  # cab front at y = -3.3 (front is -Y)
    profile = [(3.3, 0.55), (3.32, 1.25), (3.22, 2.20), (3.05, 2.35), (1.55, 2.35), (1.55, 0.55)]
    faces, verts = b.extrude_profile(profile, W, "paint")
    edges = list({e for f in faces for e in f.edges})
    bmesh.ops.bevel(b.bm, geom=edges, offset=0.06, segments=2, affect="EDGES", profile=0.6, clamp_overlap=True)
    # Cut the cab where the glass starts and ends, then colour by region (the side was one n-gon before).
    cut(b, (0, 0, 1.30), (0, 0, 1))
    cut(b, (0, 0, 2.18), (0, 0, 1))
    cut(b, (0, 0, 1.36), (0, 0, 1))
    for xx in (W / 2 - 0.13, -(W / 2 - 0.13)):
        cut(b, (xx, 0, 0), (1, 0, 0))
    for yy in (-3.12, -2.25, -2.18):
        cut(b, (0, yy, 0), (0, 1, 0))
    b.bm.normal_update()
    for f in b.bm.faces:
        if f[b.part] != NAMES.index("paint"):
            continue
        c, n = f.calc_center_median(), f.normal
        if 1.30 < c.z < 2.18 and n.y < -0.6 and abs(c.x) < W / 2 - 0.13:
            f[b.part] = NAMES.index("glass")
        elif 1.36 < c.z < 2.18 and abs(n.x) > 0.7 and -3.12 < c.y < -2.25:
            f[b.part] = NAMES.index("glass")
        elif 1.30 < c.z < 2.18 and abs(n.x) > 0.7 and -2.25 < c.y < -2.18:
            f[b.part] = NAMES.index("trim")
        elif c.z < 0.62:
            f[b.part] = NAMES.index("plastic")
    surf = Surface(b, 6.6, W)
    # Bumper, grille, lights.
    b.box((0.0, front - 0.05, 0.72), (W - 0.02, 0.16, 0.30), "plastic", bevel=0.02 if detail else 0.0)
    for side in (-1, 1):
        x = side * (W / 2 - 0.27)
        b.box((x, front - 0.12, 0.76), (0.34, 0.03, 0.15), "trim")
        b.box((x, front - 0.135, 0.76), (0.30, 0.02, 0.11), "headlight")
        b.box((side * (W / 2 - 0.08), front - 0.13, 0.76), (0.07, 0.02, 0.10), "indicator")
        b.box((side * (W / 2 + 0.1), -2.95, 1.75), (0.06, 0.06, 0.35), "plastic")  # mirror arm
        b.box((side * (W / 2 + 0.16), -2.95, 1.62), (0.05, 0.14, 0.32), "plastic", bevel=0.01 if detail else 0.0)
        if detail:
            side_decal(b, surf, 3.08, 1.0, side, rect(0.05, 0.03), "indicator")
            strip(b, surf, [((side * 4, yy, 1.28), (-side, 0, 0)) for yy in (-3.2, -2.9, -2.6, -2.3, -1.75)], 0.012)
            strip(b, surf, [((side * 4, -2.2, 0.66 + 0.1 * i), (-side, 0, 0)) for i in range(7)], 0.012)
    end_decal(b, surf, 0.0, 1.08, True, 1, rect(1.3, 0.26), "trim", 0, 3, 1, lift=0.008, wall=0.015 if detail else 0.0)
    if detail:
        for i in range(3):
            end_decal(b, surf, 0.0, 1.0 + 0.08 * i, True, 1, rect(1.2, 0.02), "plastic", 0, 2, 1, lift=0.012)
    b.box((0.0, front - 0.14, 0.62), (0.52, 0.02, 0.11), "plate")
    b.box((-0.235, front - 0.152, 0.62), (0.045, 0.01, 0.10), "plateblue")
    if detail:
        for cx, cw in ((-0.14, 0.075), (0.0, 0.13), (0.16, 0.13)):
            b.box((cx, front - 0.152, 0.62), (cw, 0.01, 0.055), "plate_text")
    # Chassis rails and the cargo box behind the cab.
    for side in (-1, 1):
        b.box((side * 0.42, 1.0, 0.62), (0.12, 5.2, 0.2), "chassis")
    box_len = 4.6
    b.box((0.0, -1.45 + box_len / 2 + 0.1, 0.78 + 1.25), (2.25, box_len, 2.5), cargo, bevel=0.03)
    # Rear doors outline, lights, under-run bar, plate.
    yb = -1.45 + box_len + 0.1
    b.box((0.0, yb + 0.005, 2.03), (0.03, 0.02, 2.3), "chassis")
    for side in (-1, 1):
        b.box((side * 0.85, yb - 0.4, 0.62), (0.3, 0.1, 0.14), "taillight")
        b.box((side * 1.05, yb + 0.005, 2.03), (0.04, 0.02, 2.3), "chassis")
        # Side guard between the axles.
        b.box((side * 0.98, -0.35, 0.55), (0.04, 3.2, 0.06), "chassis")
    b.box((0.0, yb - 0.3, 0.45), (2.0, 0.1, 0.12), "chassis")
    b.box((0.0, yb - 0.24, 0.62), (0.52, 0.02, 0.11), "plate")
    b.box((0.235, yb - 0.228, 0.62), (0.045, 0.01, 0.10), "plateblue")
    # Wheels: front single, rear dual.
    r = 0.42
    for y, dual in ((-2.45, False), (1.75, True)):
        for side in (-1, 1):
            x = side * (W / 2 - 0.2)
            wheel(b, (x, y, r), r, 0.24, side, detail)
            if dual:
                wheel(b, (x - side * 0.26, y, r), r, 0.24, side, False)
    return b.to_object(name or f"BoxTruck_{paint}_{cargo.split('_')[1]}", paint)


BODY_RATIO = 0.4
LOD1_TRIS = 420    # far version (D-009 budget); built from the low-detail variant, then collapsed


def collapse(obj, target):
    """Collapse decimation to about target triangles, never across a palette part boundary (UV delimit)."""
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if tris <= target:
        return
    mod = obj.modifiers.new("Decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = target / tris
    mod.delimit = {"UV"}
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)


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


def export_lod1(lod, name):
    """The far version (parked rows, side streets, the main road): the low-detail build collapsed to about LOD1_TRIS
    triangles, never across a palette part boundary (UV delimit). Written to Vehicles/LOD1/<name>.fbx."""
    collapse(lod, LOD1_TRIS)
    folder = os.path.join(OUT, "LOD1")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, name + ".fbx")
    tris = write_fbx(lod, path)
    print(f"[Vehicles] {name} LOD1: {tris} triangles -> {path}")
    bpy.data.objects.remove(lod)
    return tris


def preview(objects, palette_img):
    """A quick Eevee render of all vehicles in a row, with the palette as the material, for a visual check."""
    scene = bpy.context.scene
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
    x = 0.0
    for o in objects:
        o.data.materials.append(mat)
        o.location = (x, 0, 0)
        o.rotation_euler = (0, 0, math.radians(-35))
        x += 3.2
    ground = bpy.data.meshes.new("Ground")
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=60)
    gb.to_mesh(ground)
    gb.free()
    g = bpy.data.objects.new("Ground", ground)
    scene.collection.objects.link(g)
    gm = bpy.data.materials.new("Asphalt")
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.08, 0.08, 0.085, 1)
    gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.35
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
    cam.lens = 35
    cam_obj = bpy.data.objects.new("Cam", cam)
    centre = Vector(((x - 3.2) / 2, 0, 0.8))
    cam_obj.location = centre + Vector((0, -16, 5.5))
    cam_obj.rotation_euler = (Vector((0, 0, 0)) + (centre - cam_obj.location)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1800, 700
    scene.render.filepath = os.path.join(PREVIEW, "vehicles_preview.png")
    bpy.ops.render.render(write_still=True)
    print("[Vehicles] Preview:", scene.render.filepath)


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


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    made = []
    total = 0
    lod_total = 0
    for name, build in builds():
        obj = build(True)
        total += export(obj)
        made.append(obj)
        lod = build(False)
        lod.name = name + "_LOD1"
        lod_total += export_lod1(lod, name)
    print(f"[Vehicles] Exported {len(made)} vehicles, {total} triangles in all; LOD1 {lod_total}.")
    # Preview one of each kind.
    keep = ("Hatchback_red", "Sedan_white", "Taxi_taxi", "Van_white", "BoxTruck_white_blue")
    kinds = [o for o in made if o.name in keep]
    for o in made:
        if o.name not in keep:
            bpy.data.objects.remove(o)
    preview(kinds, palette)


main()
