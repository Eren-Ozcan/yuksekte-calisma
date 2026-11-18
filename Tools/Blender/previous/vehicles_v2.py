# Builds the street vehicles of the Working at Height scene in Blender, from code, and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/vehicles.py -- <project root>
# Output: Assets/Models/Vehicles/<model>_<colour>.fbx, VehiclePalette.png, and preview renders in Logs/blender/.
#
# Car bodies are lofted from cross-sections along the side outline, smoothed by one subdivision level, with the wheel
# arches cut by booleans; lights, plates and handles are seated on the curved panels by ray casts. The previous
# extruded-silhouette version is kept in Tools/Blender/previous/vehicles_v1.py.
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
    "glass": ((0.06, 0.08, 0.10), 0.95),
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


# ---- Mesh building with bmesh; each face carries a part name in a string layer ----
class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")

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

    def box(self, center, size, part, bevel=0.0, yaw=0.0, pitch=0.0):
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
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=2, affect="EDGES", profile=0.5)
        return made

    def cylinder_x(self, center, radius, width, part, sides=16, cap_part=None):
        """Cylinder along X (a wheel)."""
        cx, cy, cz = center
        ring_l, ring_r = [], []
        for i in range(sides):
            a = 2 * math.pi * i / sides
            y, z = cy + radius * math.cos(a), cz + radius * math.sin(a)
            ring_l.append(self.bm.verts.new((cx - width / 2, y, z)))
            ring_r.append(self.bm.verts.new((cx + width / 2, y, z)))
        for i in range(sides):
            j = (i + 1) % sides
            f = self.bm.faces.new([ring_l[i], ring_l[j], ring_r[j], ring_r[i]])
            f[self.part] = NAMES.index(part)
        for ring, rev in ((ring_l, True), (ring_r, False)):
            f = self.bm.faces.new(list(reversed(ring)) if rev else ring)
            f[self.part] = NAMES.index(cap_part or part)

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
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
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
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


NAMES.insert(0, "paint")  # placeholder part, replaced by the colour at export
PALETTE_NAMES = NAMES[1:]


def cell_uv(name):
    i = PALETTE_NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


def arch(points, xc, zc, r, steps=7, front_to_rear=True):
    """Append a wheel arch (half circle above the wheel centre) to a bottom edge walked front to rear."""
    for i in range(steps + 1):
        a = math.pi * i / steps
        x = xc + r * math.cos(a) if front_to_rear else xc - r * math.cos(a)
        points.append((x, zc + r * math.sin(a)))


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


def car_body(b, L, W, profile_top, belt, wheelbase, wheel_r, windows, seams=(), ground=0.17, tumble=0.84,
             rear_glass=True):
    """
    A lofted body: cross-sections along the car (rounded sills, the widest point low on the doors, a shoulder at the
    belt line and a greenhouse that leans in towards the roof) following the side outline, smoothed by one level of
    subdivision, with the wheel arches cut out by booleans. Panels curve the way a real car's do instead of being an
    extruded silhouette.
    profile_top: (x, z) points from the front bumper over the roof to the rear bumper (x forward, metres).
    windows: side window spans as (x_front, x_rear) in the same x; between them stay painted pillars.
    seams: x positions of door shut lines below the belt.
    """
    xmin, xmax = min(p[0] for p in profile_top), max(p[0] for p in profile_top)
    end_z = {xmin: min(p[1] for p in profile_top if abs(p[0] - xmin) < 0.05),
             xmax: min(p[1] for p in profile_top if abs(p[0] - xmax) < 0.05)}
    centres = (-wheelbase / 2, wheelbase / 2)
    arch_r = wheel_r + 0.06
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
    dec.ratio = BODY_RATIO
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
    roof = max(v.co.z for v in b.bm.verts)
    # Cut the body where windows, pillars and door lines change colour. Flat cuts add no shading.
    def cut(co, no):
        geom = list({x for f in b.bm.faces if f[b.part] == NAMES.index("paint") for x in list(f.verts) + list(f.edges) + [f]})
        bmesh.ops.bisect_plane(b.bm, geom=geom, plane_co=co, plane_no=no)
    cut((0, 0, belt + 0.02), (0, 0, 1))
    cut((0, 0, roof - 0.06), (0, 0, 1))
    for x0, x1 in windows:
        cut((0, -x0, 0), (0, 1, 0))
        cut((0, -x1, 0), (0, 1, 0))
    # Door shut lines (seams) are not cut any more: at street distance they do not read, and each one split every
    # loop of the body.
    # Windscreen and rear window edges: the pillars are what stays outside these two planes.
    k = W / 2 * tumble - 0.13
    # The windscreen ends where the roof starts; the rear window starts where the roof ends.
    roof_xs = [x / 100 for x in range(int(xmin * 100), int(xmax * 100)) if envelope(profile_top, x / 100) >= top - 0.06]
    roof_front, roof_rear = (max(roof_xs), min(roof_xs)) if roof_xs else (0.3, -0.3)
    cut((k, 0, 0), (1, 0, 0))
    cut((-k, 0, 0), (1, 0, 0))
    # Colour by region.
    for f in b.bm.faces:
        if f[b.part] != NAMES.index("paint"):
            continue
        c, nrm = f.calc_center_median(), f.normal
        fx = -c.y
        in_house = belt + 0.02 < c.z < roof - 0.06 and envelope(profile_top, min(xmax, max(xmin, fx))) > belt + 0.12
        in_arch = any(math.hypot(fx - xc, c.z - zc) < arch_r + 0.005 for xc in centres)
        if in_arch or nrm.z < -0.5 or c.z < ground + 0.03:
            f[b.part] = NAMES.index("underside")
        elif in_house and abs(nrm.x) > 0.45 and any(x1 < fx < x0 for x0, x1 in windows):
            f[b.part] = NAMES.index("glass")
        elif in_house and abs(c.x) < k and (fx > roof_front or (rear_glass and fx < roof_rear)):
            f[b.part] = NAMES.index("glass")  # windscreen and rear window


def wheels(b, W, wheelbase, r, width=0.2, dual_rear=False, track_inset=0.04):
    """Tyres with rounded shoulders, a recessed alloy rim and a dark hub."""
    for y in (-wheelbase / 2, wheelbase / 2):
        for side in (-1, 1):
            x = side * (W / 2 - track_inset - width / 2 + 0.04)
            tyre(b, (x, y, r), r, width, side)
            if dual_rear and y > 0:
                tyre(b, (x - side * (width + 0.02), y, r), r, width, side)


def tyre(b, centre, r, width, side, sides=14):
    """A tyre as rings across its width: inner bead, shoulder, tread, shoulder, outer bead; the rim sits inside."""
    cx, cy, cz = centre
    rings = [(-0.5, 0.66), (-0.42, 0.97), (0.42, 0.97), (0.5, 0.66)]
    if side < 0:
        rings = [(-o, k) for o, k in reversed(rings)]
    vs = []
    for o, k in rings:
        ring = []
        for i in range(sides):
            a = 2 * math.pi * i / sides
            ring.append(b.bm.verts.new((cx + o * width, cy + r * k * math.cos(a), cz + r * k * math.sin(a))))
        vs.append(ring)
    for ra, rb in zip(vs, vs[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            f = b.bm.faces.new([ra[i], ra[j], rb[j], rb[i]])
            f[b.part] = NAMES.index("tyre")
    inner = b.bm.faces.new(list(reversed(vs[0])) if side > 0 else vs[0])
    inner[b.part] = NAMES.index("underside")
    # Outer face: rim lip ring, recessed disc, hub.
    out = vs[-1]
    xo = cx + side * 0.5 * width
    lip = [b.bm.verts.new((xo - side * 0.015, cy + r * 0.6 * math.cos(2 * math.pi * i / sides),
                           cz + r * 0.6 * math.sin(2 * math.pi * i / sides))) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        f = b.bm.faces.new([out[i], out[j], lip[j], lip[i]])
        f[b.part] = NAMES.index("rim")
    disc = [b.bm.verts.new((xo - side * 0.04, cy + r * 0.52 * math.cos(2 * math.pi * i / sides),
                            cz + r * 0.52 * math.sin(2 * math.pi * i / sides))) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        f = b.bm.faces.new([lip[i], lip[j], disc[j], disc[i]])
        f[b.part] = NAMES.index("rim")
    hub = b.bm.faces.new(disc)
    hub[b.part] = NAMES.index("rim")


class Surface:
    """Ray casts against the body built so far, so lights, plates and handles sit on the curved panels."""
    def __init__(self, b, L, W):
        b.bm.normal_update()
        self.tree = BVHTree.FromBMesh(b.bm)
        self.L, self.W = L, W

    def end_y(self, x, z, front):
        d = 1 if front else -1
        hit = self.tree.ray_cast(Vector((x, -d * 10, z)), Vector((0, d, 0)))
        return hit[0].y if hit[0] is not None else -d * self.L / 2

    def side_x(self, y, z, s):
        hit = self.tree.ray_cast(Vector((s * 5, y, z)), Vector((-s, 0, 0)))
        return hit[0].x if hit[0] is not None else s * self.W / 2

    def on_end(self, b, x, z, size, part, front, bevel=0.0, sink=0.012):
        """A box on the nose or tail, turned to follow the panel between its two ends."""
        w, d, h = size
        y0, y1 = self.end_y(x - w / 2, z, front), self.end_y(x + w / 2, z, front)
        yb, yt = self.end_y(x, z - h / 2, front), self.end_y(x, z + h / 2, front)
        yaw = math.atan2(y1 - y0, w)
        pitch = -math.atan2(yt - yb, h)   # lean back with the panel (a bonnet front, a sloping tail)
        yc = (y0 + y1 + yb + yt) / 4
        out = -1 if front else 1
        b.box((x, yc - out * (d / 2 - sink), z), (w, d, h), part, bevel=bevel, yaw=yaw, pitch=pitch)


def lights_and_plates(b, L, W, z_head, z_tail, z_plate, front_x=None, rear_x=None, handles=()):
    """Lights, plates, grille and door handles on the body's surface; the lower nose and tail turn dark plastic
    (bumper inserts)."""
    surf = Surface(b, L, W)
    hw = W / 2 * 0.86
    for side in (-1, 1):
        surf.on_end(b, side * (hw - 0.2), z_head, (0.3, 0.07, 0.12), "headlight", True, bevel=0.012)
        surf.on_end(b, side * (hw - 0.04), z_plate + 0.13, (0.07, 0.05, 0.035), "indicator", True)
        surf.on_end(b, side * (hw - 0.15), z_tail, (0.26, 0.07, 0.13), "taillight", False, bevel=0.012)
        surf.on_end(b, side * (hw - 0.25), z_plate - 0.06, (0.1, 0.04, 0.05), "plastic", True)
    for front in (True, False):
        surf.on_end(b, 0.0, z_plate, (0.52, 0.03, 0.11), "plate", front, sink=0.02)
        surf.on_end(b, -0.235, z_plate, (0.05, 0.034, 0.11), "plateblue", front, sink=0.02)
    surf.on_end(b, 0.0, z_head - 0.02, (2 * hw - 0.85, 0.05, 0.1), "plastic", True, bevel=0.01)
    surf.on_end(b, 0.0, z_head - 0.02, (0.12, 0.055, 0.05), "chrome", True)
    # Bumper inserts: the lowest band of the nose and tail, cut on a level line.
    paint = NAMES.index("paint")
    geom = list({x for f in b.bm.faces if f[b.part] == paint for x in list(f.verts) + list(f.edges) + [f]})
    bmesh.ops.bisect_plane(b.bm, geom=geom, plane_co=(0, 0, z_plate - 0.02), plane_no=(0, 0, 1))
    for f in b.bm.faces:
        if f[b.part] == NAMES.index("paint"):
            c = f.calc_center_median()
            if c.z < z_plate - 0.02 and abs(f.normal.y) > 0.5:
                f[b.part] = NAMES.index("plastic")
    for x, z in handles:
        for side in (-1, 1):
            sx = surf.side_x(-x, z, side)
            b.box((sx + side * 0.004, -x, z), (0.02, 0.16, 0.035), "chrome")


def mirrors(b, W, y, z):
    surf = Surface(b, 4.0, W)
    for side in (-1, 1):
        sx = surf.side_x(y + 0.05, z - 0.05, side)
        b.box((sx + side * 0.06, y, z), (0.12, 0.06, 0.1), "plastic", bevel=0.015)


# ---- Models ----

def hatchback(paint):
    b = Builder()
    L, W = 4.05, 1.74
    top = [(2.03, 0.32), (2.04, 0.58), (2.0, 0.72), (1.86, 0.84), (1.45, 0.91), (0.98, 0.97), (0.62, 1.22),
           (0.28, 1.42), (-0.4, 1.47), (-1.25, 1.45), (-1.78, 1.36), (-1.93, 1.18), (-1.99, 0.96), (-2.02, 0.62),
           (-2.0, 0.32)]
    car_body(b, L, W, top, belt=1.0, wheelbase=2.58, wheel_r=0.31,
             windows=[(0.82, 0.02), (-0.08, -0.95)], seams=[1.0, -0.03, -1.02])
    wheels(b, W, 2.58, 0.31)
    lights_and_plates(b, L, W, z_head=0.76, z_tail=0.98, z_plate=0.5, handles=[(0.88, 0.9), (-0.12, 0.9)])
    mirrors(b, W, -0.82, 1.03)
    return b.to_object(f"Hatchback_{paint}", paint)


def sedan(paint, taxi=False):
    b = Builder()
    L, W = 4.55, 1.77
    top = [(2.27, 0.32), (2.28, 0.58), (2.22, 0.72), (2.06, 0.84), (1.55, 0.92), (1.08, 0.98), (0.68, 1.22),
           (0.32, 1.43), (-0.45, 1.46), (-1.0, 1.40), (-1.48, 1.10), (-1.62, 1.04), (-2.18, 1.02), (-2.27, 0.92),
           (-2.29, 0.6), (-2.26, 0.32)]
    car_body(b, L, W, top, belt=1.0, wheelbase=2.65, wheel_r=0.31,
             windows=[(0.9, 0.05), (-0.05, -1.05)], seams=[1.1, 0.0, -1.1])
    wheels(b, W, 2.65, 0.31)
    lights_and_plates(b, L, W, z_head=0.77, z_tail=0.92, z_plate=0.5, handles=[(0.98, 0.9), (-0.1, 0.9)])
    mirrors(b, W, -0.9, 1.03)
    if taxi:
        # Istanbul taxi roof sign.
        b.box((0.0, 0.2, 1.55), (0.62, 0.22, 0.17), "taxisign", bevel=0.02)
        b.box((0.0, 0.2, 1.48), (0.66, 0.26, 0.05), "plastic")
    return b.to_object(f"{'Taxi' if taxi else 'Sedan'}_{paint}", paint)


def van(paint):
    b = Builder()
    L, W = 4.40, 1.83
    top = [(2.20, 0.34), (2.21, 0.62), (2.15, 0.80), (1.95, 0.95), (1.45, 1.05), (1.15, 1.25), (0.80, 1.78),
           (0.55, 1.84), (-2.05, 1.85), (-2.18, 1.80), (-2.21, 1.4), (-2.22, 0.34)]
    car_body(b, L, W, top, belt=1.08, wheelbase=2.75, wheel_r=0.32, tumble=0.95,
             windows=[(1.0, 0.25), (0.1, -0.8)], seams=[1.15, 0.15, -0.95])
    wheels(b, W, 2.75, 0.32)
    lights_and_plates(b, L, W, z_head=0.86, z_tail=1.1, z_plate=0.52, handles=[(1.05, 0.98), (0.05, 0.98)])
    mirrors(b, W, -1.0, 1.15)
    for side in (-1, 1):
        b.box((side * 0.62, -0.3, 1.88), (0.04, 2.6, 0.04), "plastic")
    return b.to_object(f"Van_{paint}", paint)


def box_truck(paint, cargo):
    """Light box truck (Turkish city delivery truck): tilt cab, ladder chassis, box body, dual rear wheels."""
    b = Builder()
    W = 2.05
    cab_len, cab_h = 1.75, 2.35
    front = -3.3  # cab front at y = -3.3 (front is -Y)
    # Cab: a box with a raked windscreen; built from a side profile.
    profile = [(3.3, 0.55), (3.32, 1.25), (3.22, 2.20), (3.05, 2.35), (1.55, 2.35), (1.55, 0.55)]
    faces, verts = b.extrude_profile(profile, W, "paint")
    edges = list({e for f in faces for e in f.edges})
    bmesh.ops.bevel(b.bm, geom=edges, offset=0.06, segments=2, affect="EDGES", profile=0.6, clamp_overlap=True)
    for f in b.bm.faces:
        if f[b.part] != NAMES.index("paint"):
            continue
        c, n = f.calc_center_median(), f.normal
        # Windscreen and side windows of the cab.
        if c.z > 1.35 and c.z < 2.28 and abs(n.z) < 0.7 and c.y < -1.75:
            f[b.part] = NAMES.index("glass")
    # Bumper, grille, lights.
    b.box((0.0, front - 0.03, 0.72), (W - 0.05, 0.14, 0.28), "plastic", bevel=0.02)
    b.box((0.0, front + 0.01, 1.05), (1.2, 0.04, 0.3), "plastic")
    for side in (-1, 1):
        b.box((side * (W / 2 - 0.25), front - 0.01, 0.95), (0.3, 0.05, 0.16), "headlight")
        b.box((side * (W / 2 + 0.1), -2.95, 1.75), (0.06, 0.06, 0.35), "plastic")  # mirror arm
        b.box((side * (W / 2 + 0.16), -2.95, 1.62), (0.05, 0.14, 0.28), "plastic")
    b.box((0.0, front - 0.1, 0.55), (0.52, 0.02, 0.11), "plate")
    b.box((-0.235, front - 0.105, 0.55), (0.05, 0.02, 0.11), "plateblue")
    # Chassis rails and the cargo box behind the cab.
    for side in (-1, 1):
        b.box((side * 0.42, 1.0, 0.62), (0.12, 5.2, 0.2), "chassis")
    box_len = 4.6
    b.box((0.0, -1.45 + box_len / 2 + 0.1, 0.78 + 1.25), (2.25, box_len, 2.5), cargo, bevel=0.03)
    # Rear doors outline and lights.
    yb = -1.45 + box_len + 0.1
    b.box((0.0, yb + 0.005, 2.03), (0.03, 0.02, 2.3), "chassis")
    for side in (-1, 1):
        b.box((side * 0.85, yb - 0.4, 0.62), (0.25, 0.1, 0.12), "taillight")
    b.box((0.0, yb - 0.3, 0.45), (2.0, 0.1, 0.12), "chassis")
    b.box((0.0, yb - 0.25, 0.55), (0.52, 0.02, 0.11), "plate")
    # Wheels: front single, rear dual.
    r = 0.42
    for y, dual in ((-2.45, False), (1.75, True)):
        for side in (-1, 1):
            x = side * (W / 2 - 0.2)
            tyre(b, (x, y, r), r, 0.24, side)
            if dual:
                tyre(b, (x - side * 0.26, y, r), r, 0.24, side)
    return b.to_object(f"BoxTruck_{paint}_{cargo.split('_')[1]}", paint)


BODY_RATIO = 0.4
FULL_TRIS = 100000  # near version: no reduction (collapsing the body merged pillars and streaked the doors)
LOD1_TRIS = 420    # far version, about what the extruded bodies had (D-009 budget)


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


def export(obj):
    collapse(obj, FULL_TRIS)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"[Vehicles] {obj.name}: {tris} triangles -> {path}")
    return tris


def export_lod1(obj):
    """A far version (parked rows, side streets, the main road): collapsed to about LOD1_TRIS triangles, never across
    a palette part boundary (UV delimit), so colours stay where they are. Written to Vehicles/LOD1/<name>.fbx."""
    lod = obj.copy()
    lod.data = obj.data.copy()
    lod.name = obj.name + "_LOD1"
    bpy.context.scene.collection.objects.link(lod)
    collapse(lod, LOD1_TRIS)
    bpy.ops.object.select_all(action="DESELECT")
    lod.select_set(True)
    bpy.context.view_layer.objects.active = lod
    folder = os.path.join(OUT, "LOD1")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in lod.data.polygons)
    print(f"[Vehicles] {obj.name} LOD1: {tris} triangles -> {path}")
    bpy.data.objects.remove(lod)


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


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    made = []
    for paint in ("white", "silver", "black", "red"):
        made.append(hatchback(paint))
    for paint in ("white", "silver", "blue", "black"):
        made.append(sedan(paint))
    made.append(sedan("taxi", taxi=True))
    for paint in ("white", "beige", "red"):
        made.append(van(paint))
    made.append(box_truck("white", "cargo_blue"))
    made.append(box_truck("white", "cargo_white"))
    made.append(box_truck("blue", "cargo_grey"))
    total = 0
    for o in made:
        total += export(o)
    print(f"[Vehicles] Exported {len(made)} vehicles, {total} triangles in all.")
    for o in made:
        export_lod1(o)
    # Preview one of each kind.
    keep = ("Hatchback_red", "Sedan_white", "Taxi_taxi", "Van_white", "BoxTruck_white_blue")
    kinds = [o for o in made if o.name in keep]
    for o in made:
        if o.name not in keep:
            bpy.data.objects.remove(o)
    preview(kinds, palette)


main()
