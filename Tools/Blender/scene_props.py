# Builds the small scene props of the Working at Height scene in Blender, from code, and exports them as FBX for Unity:
# site props on the slab (rebar starters, torn plastic sheet, helmet, mixer, wheelbarrow, hand tools, bucket, safety
# net, hazard tape), the Istanbul seagull (flying with separate wings, and standing) and the bedroom props (chair with
# work clothes and helmet, bedside alarm clock, wristwatch).
# Run: blender -b --factory-startup --python Tools/Blender/scene_props.py -- <project root> [--out <dir>] [--sheet <p>]
# Output: <out>/<Prop>.fbx and ScenePropsPalette.png (default out: Logs/blender/props_staging), and contact sheets
# Logs/blender/<sheet>_<group>.png (default sheet prefix: props_v1).
#
# Same scheme as site_props.py and vehicles.py: one mesh per prop (or a small hierarchy where Unity must move a part),
# one shared palette material; faces are coloured by pointing their UVs at the centre of an 8 px palette cell; palette
# alpha is smoothness. Units are metres, front is -Y in Blender (+Z in Unity), origin as listed per prop.
#
# Cloth-like strips (plastic sheet, safety net, hazard tape loose end) carry a vertex colour attribute "Wind": red is 0
# at the fixed edge or pivot and 1 at the free end, for a vertex-shader sway in Unity. Strips are two-sided by
# geometry (a back face on separate vertices), so they work with back-face culling on.
#
# Looks follow C:\Projects\turkey-street-references\construction-site (FACTS.md): rusty starter bars 0.7-1.2 m in
# clusters with orange mushroom caps, red-white "ikaz seridi" about 7.5 cm wide strung between stakes, a green safety
# net, a single-wheel steel wheelbarrow with dried concrete, a small orange site mixer. Generic shapes, no brands.
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0] if ARGS and not ARGS[0].startswith("--") else os.getcwd()
OUT = os.path.join(ROOT, "Logs", "blender", "props_staging")
SHEET = "props_v3"
if "--out" in ARGS:
    OUT = ARGS[ARGS.index("--out") + 1]
if "--sheet" in ARGS:
    SHEET = ARGS[ARGS.index("--sheet") + 1]
# --groups site,seagull,bedroom: which preview sheets to render (all props are always built and exported)
GROUPS = ARGS[ARGS.index("--groups") + 1].split(",") if "--groups" in ARGS else ["site", "seagull", "bedroom"]
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)

CELL = 8
COLS, ROWS = 8, 5
PALETTE = {
    "rust": ((0.30, 0.15, 0.09), 0.30),
    "rust_wet": ((0.42, 0.20, 0.09), 0.50),
    "cap_orange": ((0.92, 0.38, 0.05), 0.55),
    "cap_yellow": ((0.93, 0.74, 0.08), 0.55),
    "poly": ((0.70, 0.73, 0.71), 0.75),          # milky polyethylene; Unity may make it a little transparent
    "helmet_white": ((0.86, 0.86, 0.83), 0.60),
    "dark_plastic": ((0.09, 0.09, 0.10), 0.35),
    "mixer_orange": ((0.80, 0.32, 0.06), 0.40),
    "crust": ((0.55, 0.54, 0.50), 0.12),         # dried concrete and mortar
    "steel_dark": ((0.17, 0.17, 0.18), 0.40),
    "galvanised": ((0.52, 0.54, 0.55), 0.50),
    "tyre": ((0.05, 0.05, 0.05), 0.30),
    "wood": ((0.52, 0.39, 0.25), 0.20),
    "rubber": ((0.035, 0.035, 0.04), 0.50),
    "tape_red": ((0.75, 0.05, 0.04), 0.60),
    "tape_white": ((0.88, 0.88, 0.86), 0.60),
    "net_green": ((0.10, 0.32, 0.16), 0.20),
    "rope": ((0.66, 0.60, 0.46), 0.10),
    "gull_white": ((0.92, 0.92, 0.90), 0.20),
    "gull_grey": ((0.56, 0.59, 0.63), 0.20),
    "gull_black": ((0.05, 0.05, 0.06), 0.25),
    "beak_yellow": ((0.94, 0.76, 0.12), 0.45),
    "beak_red": ((0.80, 0.12, 0.07), 0.45),
    "eye": ((0.02, 0.02, 0.02), 0.85),
    "jacket": ((0.11, 0.15, 0.25), 0.10),        # navy work jacket
    "trousers": ((0.20, 0.20, 0.22), 0.10),
    "reflective": ((0.74, 0.75, 0.73), 0.55),
    "chair_wood": ((0.40, 0.26, 0.15), 0.35),
    "display": ((0.02, 0.025, 0.03), 0.85),
    "watch_steel": ((0.68, 0.69, 0.71), 0.75),
    "strap": ((0.08, 0.07, 0.065), 0.30),
    "frame": ((0.33, 0.34, 0.35), 0.30),
    "rust_dark": ((0.17, 0.09, 0.06), 0.30),
    "tarp_blue": ((0.10, 0.27, 0.56), 0.45),    # polyethylene "branda", wet
    "concrete": ((0.42, 0.42, 0.40), 0.15),
    # The work clothes on the bedroom chair (2026-12-24): the jacket the trainee wears in the dream (gloves_v8.py), a
    # step lighter, since the room is dim and the clothes must read from the bed.
    "work_jacket": ((0.33, 0.345, 0.29), 0.08),
    "work_jacket_dark": ((0.23, 0.24, 0.205), 0.08),
    "work_hivis": ((0.66, 0.70, 0.22), 0.15),
    "work_reflective": ((0.66, 0.67, 0.66), 0.35),
    "work_trousers": ((0.20, 0.24, 0.34), 0.08),
}
NAMES = list(PALETTE.keys())
assert len(NAMES) <= COLS * ROWS


def cell_uv(name):
    i = NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


def write_palette():
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("ScenePropsPalette", w, h, alpha=True)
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
    img.filepath_raw = os.path.join(OUT, "ScenePropsPalette.png")
    img.file_format = "PNG"
    img.save()
    return img


def rot(axis, deg):
    return Matrix.Rotation(math.radians(deg), 4, axis)


class Builder:
    """A bmesh with a palette part per face, a wind weight per vertex and helpers for simple solids and strips."""

    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")
        self.fixed = self.bm.faces.layers.int.new("fixed")
        self.wind = self.bm.verts.layers.float.new("wind")

    def mark(self):
        # The set of existing vertices, not a count: after a bevel or delete, bmesh reuses freed slots, so new
        # vertices are not always at the end of the sequence.
        return set(self.bm.verts)

    def since(self, mark):
        return [v for v in self.bm.verts if v not in mark]

    def transform(self, mark, matrix):
        """Move everything built since mark (geometry is built at the origin, then placed)."""
        bmesh.ops.transform(self.bm, matrix=matrix, verts=self.since(mark))

    def face(self, verts, part, fixed=False):
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f[self.part] = NAMES.index(part)
        f[self.fixed] = 1 if fixed else 0
        return f

    def box(self, center, size, part, bevel=0.0, segments=1):
        sx, sy, sz = (s / 2 for s in size)
        cx, cy, cz = center
        v = [self.bm.verts.new((cx + x * sx, cy + y * sy, cz + z * sz)) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        faces = [self.face(q, part) for q in ([v[0], v[2], v[6], v[4]], [v[1], v[5], v[7], v[3]],
                                              [v[0], v[4], v[5], v[1]], [v[2], v[3], v[7], v[6]],
                                              [v[0], v[1], v[3], v[2]], [v[4], v[6], v[7], v[5]])]
        if bevel > 0:
            edges = list({e for f in faces for e in f.edges})
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=segments, affect="EDGES", profile=0.5)
        return faces

    def tube(self, pts, radius, part, sides=6, caps=True, radii=None):
        """A tube along a polyline (bars, handles, rope); radii optionally per point."""
        pts = [Vector(p) for p in pts]
        rings = []
        prev_u = None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if prev_u is None:
                ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
                u = d.cross(ref).normalized()
            else:
                u = (prev_u - d * prev_u.dot(d)).normalized()
            prev_u = u
            w = d.cross(u)
            r = radii[i] if radii else radius
            rings.append([self.bm.verts.new(p + (u * math.cos(2 * math.pi * k / sides) + w * math.sin(2 * math.pi * k / sides)) * r)
                          for k in range(sides)])
        for ra, rb in zip(rings, rings[1:]):
            for k in range(sides):
                j = (k + 1) % sides
                self.face([ra[k], ra[j], rb[j], rb[k]], part)
        if caps:
            self.face(list(reversed(rings[0])), part)
            self.face(rings[-1], part)
        return rings

    def lathe(self, profile, part, sides=12, axis_m=None, part_fn=None, close=(True, True), squash=(1.0, 1.0)):
        """
        Revolve a profile [(radius, height), ...] about Z; part_fn(ring_index, segment_index) may override the part.
        squash scales x and y of the result (ellipses). A zero radius at an end makes a pole.
        """
        m = self.mark()
        rings = []
        for r, h in profile:
            if r < 1e-6:
                rings.append([self.bm.verts.new((0, 0, h))])
            else:
                rings.append([self.bm.verts.new((r * math.cos(2 * math.pi * k / sides) * squash[0],
                                                 r * math.sin(2 * math.pi * k / sides) * squash[1], h)) for k in range(sides)])
        for i, (ra, rb) in enumerate(zip(rings, rings[1:])):
            for k in range(sides):
                j = (k + 1) % sides
                p = part_fn(i, k) if part_fn else part
                if len(ra) == 1:
                    self.face([ra[0], rb[k], rb[j]], p)
                elif len(rb) == 1:
                    self.face([ra[k], ra[j], rb[0]], p)
                else:
                    self.face([ra[k], ra[j], rb[j], rb[k]], p)
        if close[0] and len(rings[0]) > 1:
            self.face(list(reversed(rings[0])), part)
        if close[1] and len(rings[-1]) > 1:
            self.face(rings[-1], part)
        if axis_m is not None:
            self.transform(m, axis_m)
        return rings

    def sheet(self, grid, part_fn, weights=None, back=True):
        """
        Two-sided strip from a grid of points grid[row][col]; part_fn(row, col) colours the cell. weights[row][col] is
        the wind weight. Faces keep the winding given (front: rows down, cols right, normal by the right-hand rule).
        """
        nr, nc = len(grid), len(grid[0])
        for side in ((0, 1) if back else (0,)):
            vs = []
            for i in range(nr):
                row = []
                for j in range(nc):
                    v = self.bm.verts.new(grid[i][j])
                    v[self.wind] = weights[i][j] if weights else 0.0
                    row.append(v)
                vs.append(row)
            for i in range(nr - 1):
                for j in range(nc - 1):
                    q = [vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]]
                    self.face(q if side == 0 else list(reversed(q)), part_fn(i, j), fixed=True)

    def to_object(self, name, smooth_angle=35.0):
        mesh = bpy.data.meshes.new(name)
        free = [f for f in self.bm.faces if not f[self.fixed]]
        if free:
            bmesh.ops.recalc_face_normals(self.bm, faces=free)
        uv = self.bm.loops.layers.uv.new("UVMap")
        for f in self.bm.faces:
            u, v = cell_uv(NAMES[f[self.part]])
            for loop in f.loops:
                loop[uv].uv = (u, v)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        weights = [v[self.wind] for v in self.bm.verts]
        self.bm.to_mesh(mesh)
        self.bm.free()
        if any(w > 0 for w in weights):
            attr = mesh.color_attributes.new(name="Wind", type="BYTE_COLOR", domain="POINT")
            for i, w in enumerate(weights):
                attr.data[i].color = (w, w, w, 1.0)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        for p in mesh.polygons:
            p.use_smooth = True
        mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
        return obj


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def face_quad(name, centre, w, h, normal_axis="-Y", parent=None):
    """A separate quad object (display or watch face) with full 0-1 UVs, origin at its centre, facing normal_axis."""
    mesh = bpy.data.meshes.new(name)
    if normal_axis == "-Y":
        verts = [(-w / 2, 0, -h / 2), (w / 2, 0, -h / 2), (w / 2, 0, h / 2), (-w / 2, 0, h / 2)]
    else:  # "+Z": lying face up; top edge of the text towards -Y
        verts = [(-w / 2, h / 2, 0), (w / 2, h / 2, 0), (w / 2, -h / 2, 0), (-w / 2, -h / 2, 0)]
    mesh.from_pydata(verts, [], [(0, 1, 2, 3)])
    uv = mesh.uv_layers.new(name="UVMap")
    for loop, co in zip(mesh.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        uv.data[loop.index].uv = co
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = centre
    if parent:
        obj.parent = parent
    return obj


# ---------------------------------------------------------------- site props

def rebar_starters(capped):
    """
    Column starter bars as they stick out of a cast 30 x 50 cm column: 8 bars (16 mm) at the corners and two on each
    long side, 4 cm cover, standing vertical and parallel, about 0.9 m out of the concrete (all cut to the same lap
    length); two bars have a slight even bend outwards near the top. Two tied stirrups, at 0.20 m and 0.55 m. Rust brown
    with darker tips. Capped variant: orange mushroom caps on the four corner bars. Origin: centre of the column top
    (concrete level); +Y is along the long side.
    """
    b = Builder()
    rng = random.Random(21)  # same bars in both variants; only the caps differ
    hx, hy = 0.11, 0.21
    spots = [(-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy), (-hx, -0.07), (-hx, 0.07), (hx, -0.07), (hx, 0.07)]
    bent = {1: Vector((1, 0, 0)), 5: Vector((-1, 0, 0))}
    caps = {0, 1, 2, 3} if capped else set()
    for i, (x, y) in enumerate(spots):
        h = 0.90 + rng.uniform(-0.015, 0.015)
        base = Vector((x, y, -0.02))
        if i in bent:
            # An even bend over the top 0.35 m, 3 cm out at the tip.
            pts = [base, Vector((x, y, h - 0.35)), Vector((x, y, h - 0.12)) + bent[i] * 0.012,
                   Vector((x, y, h)) + bent[i] * 0.03]
        else:
            pts = [base, Vector((x, y, h - 0.06)), Vector((x, y, h))]
        rings = b.tube(pts, 0.008, "rust", sides=5, caps=False)
        # Darker tips: the last segment (its five faces are the newest), and the end face unless a cap covers it.
        b.bm.faces.ensure_lookup_table()
        for k in range(len(b.bm.faces) - 5, len(b.bm.faces)):
            b.bm.faces[k][b.part] = NAMES.index("rust_dark")
        if i not in caps:
            b.face(rings[-1], "rust_dark")
        top = pts[-1]
        if i in caps:
            # Mushroom cap: a short stem over the bar end and a domed head 7 cm across.
            m = b.mark()
            b.lathe([(0.012, -0.02), (0.034, 0.0), (0.03, 0.013), (0.0, 0.02)], "cap_orange", sides=6,
                    close=(False, False))
            b.transform(m, Matrix.Translation(top + Vector((0, 0, 0.004))))
    # Two stirrups (8 mm) tied round the bars, each with its hooked end.
    for z in (0.20, 0.55):
        o = 0.012
        corners = [(-hx - o, -hy - o, z), (hx + o, -hy - o, z), (hx + o, hy + o, z), (-hx - o, hy + o, z),
                   (-hx - o, -hy - o, z), (-hx - o + 0.06, -hy - o + 0.05, z)]
        b.tube(corners, 0.004, "rust", sides=3, caps=False)
    return b.to_object("RebarStarters_Capped" if capped else "RebarStarters_Bare")


def column_stub():
    """A 30 x 50 cm cast concrete column stub, 0.4 m, its top at the origin (for placing the starters on)."""
    b = Builder()
    b.box((0, 0, -0.2), (0.30, 0.50, 0.40), "concrete")
    return b.to_object("ColumnStub_30x50", smooth_angle=30)


def plastic_sheet():
    """
    A torn piece of milky polyethylene snagged on a bar end: it wraps once round the bar at the pivot, then streams
    out sideways and down for about 0.9 m, ragged at the free end. 6 x 3 segments for wind. Origin: the snag point.
    """
    b = Builder()
    rng = random.Random(5)
    nl, nw = 6, 3
    length, width = 0.9, 0.32
    grid, weights = [], []
    for i in range(nl + 1):
        t = i / nl
        row, wrow = [], []
        for j in range(nw + 1):
            s = j / nw
            w = width * (1.0 - 0.35 * t)              # narrows as it tears away
            x = length * t
            y = (s - 0.5) * w * math.cos(1.1 * t) + 0.06 * math.sin(t * 6.0 + s * 2.5)
            z = (-0.45 * t * t - 0.06 * math.sin(t * 9.0 + s * 3.5) - (s - 0.5) * w * math.sin(1.1 * t)
                 + 0.03 * math.sin(s * 9.0 + t * 4.0))
            if i == 0:
                # Wrapped round the bar: a gathered edge, then it opens out.
                y *= 0.15
                z = 0.0
            elif i == 1:
                y *= 0.55
            if i == nl:
                x += rng.uniform(-0.08, 0.05)
                z += rng.uniform(-0.04, 0.04)
            row.append((x, y, z))
            wrow.append(min(1.0, t * 1.1))
        grid.append(row)
        weights.append(wrow)
    b.sheet(grid, lambda i, j: "poly", weights)
    return b.to_object("PlasticSheet_Torn", smooth_angle=80)


def helmet_shell(b, peak=True, sides=16):
    """
    Work helmet shell (27 x 21 cm, 13 cm high over the brim) as one closed revolve: inside dome, brim underside,
    brim edge, outside dome. A short peak at the front (-Y), a narrow brim round the rest. Inside: white shell with a dark
    headband. Built upright with the brim at z = 0.
    """
    ax, ay, c = 0.120, 0.098, 0.125
    phis = [90, 68, 45, 22, 0]

    def ext(t):
        front = max(0.0, -math.sin(t))
        return (0.018 + (0.06 if peak else 0.02) * front ** 3), 0.02 * front ** 2

    profile = []  # (k, z, brim)
    for phi in phis:
        k = math.cos(math.radians(phi))
        profile.append((0.93 * k, 0.93 * c * math.sin(math.radians(phi)) + 0.004, 0, "inner"))
    profile += [(1.0, -0.004, 0, "brim"), (1.0, -0.004, 1, "brim"), (1.0, 0.004, 1, "brim"), (1.0, 0.006, 0, "outer")]
    for phi in reversed(phis[:-1]):
        k = math.cos(math.radians(phi))
        profile.append((k, c * math.sin(math.radians(phi)) + 0.006, 0, "outer"))
    rings = []
    for k, z, brim, kind in profile:
        if k < 1e-6:
            rings.append([b.bm.verts.new((0, 0, z))])
            continue
        ring = []
        for n in range(sides):
            t = 2 * math.pi * n / sides
            e, droop = ext(t) if brim else (0.0, 0.0)
            ring.append(b.bm.verts.new((math.cos(t) * (ax * k + e), math.sin(t) * (ay * k + e), z - droop * brim)))
        rings.append(ring)
    for i, (ra, rb) in enumerate(zip(rings, rings[1:])):
        kind = profile[i][3]
        for n in range(sides):
            m = (n + 1) % sides
            part = "helmet_white"
            if kind == "inner" and i == len(phis) - 2:
                part = "dark_plastic"   # headband
            if len(ra) == 1:
                b.face([ra[0], rb[n], rb[m]], part)
            elif len(rb) == 1:
                b.face([ra[n], ra[m], rb[0]], part)
            else:
                b.face([ra[n], ra[m], rb[m], rb[n]], part)
    # A raised ridge along the crown (front to back).
    m0 = b.mark()
    b.tube([(0, -0.08, c * 0.62), (0, -0.04, c * 0.93), (0, 0.03, c * 0.97), (0, 0.085, c * 0.62)], 0.009,
           "helmet_white", sides=5, radii=[0.004, 0.01, 0.01, 0.004])
    b.transform(m0, Matrix.Translation((0, 0, 0.0)))


def helmet_shell_v2(b, sides=18):
    """
    Work helmet v2 (model pass 2026-12-23) for the helmet left on the slab: the trainee sees it from about 2 m, lying on
    its side with the inside turned up. Shell 21 x 26 cm (longer than wide), 13 cm high over the brim, slightly squared
    in plan; a 5 cm front peak drooping a little, a narrow brim with an upturned rain lip round the rest; a raised
    centre ridge; inside a 5 mm thick shell, a dark headband and two grey suspension straps crossing under the crown.
    Built upright with the brim at z = 0, peak at -Y.
    v1 (helmet_shell) is no longer used by the bedroom chair (2026-12-24).
    """
    A, B, C, n = 0.100, 0.128, 0.122, 2.4

    def plan(t):
        c, s = math.cos(t), math.sin(t)
        return math.copysign(abs(c) ** (2 / n), c), math.copysign(abs(s) ** (2 / n), s)

    def peak(t):
        front = max(0.0, -math.sin(t))
        return 0.014 + 0.05 * front ** 3, 0.018 * front ** 2   # brim reach, droop

    def dome_z(x, y):
        k = (abs(x / A) ** n + abs(y / B) ** n) ** (1 / n)
        return C * math.sqrt(max(0.0, 1 - min(1.0, k) ** 2)) + 0.006

    ts = [2 * math.pi * i / sides for i in range(sides)]
    rings = []

    def ring(fn):
        rings.append([b.bm.verts.new(fn(t)) for t in ts])

    for phi in (80, 60, 38, 18, 0):   # outer dome, top down
        k, z = math.cos(math.radians(phi)), C * math.sin(math.radians(phi)) + 0.006
        ring(lambda t, k=k, z=z: (A * k * plan(t)[0], B * k * plan(t)[1], z))
    ring(lambda t: (A * plan(t)[0], B * plan(t)[1], 0.0))
    for dz, dr in ((0.0, 0.0), (0.005, 0.002), (-0.004, 0.003)):   # brim edge: top, upturned rain lip, underside
        ring(lambda t, dz=dz, dr=dr: ((A + peak(t)[0] + dr) * plan(t)[0], (B + peak(t)[0] + dr) * plan(t)[1],
                                      dz - peak(t)[1]))
    ring(lambda t: ((A - 0.005) * plan(t)[0], (B - 0.005) * plan(t)[1], -0.004))
    for phi in (0, 45):   # inside, bottom up
        k, z = math.cos(math.radians(phi)), (C - 0.006) * math.sin(math.radians(phi)) + 0.002
        ring(lambda t, k=k, z=z: ((A - 0.005) * k * plan(t)[0], (B - 0.005) * k * plan(t)[1], z))
    top = b.bm.verts.new((0, 0, C + 0.006))
    inner_top = b.bm.verts.new((0, 0, C - 0.004))
    for i in range(sides):
        j = (i + 1) % sides
        b.face([top, rings[0][i], rings[0][j]], "helmet_white")
        b.face([inner_top, rings[-1][j], rings[-1][i]], "helmet_white")
    for ra, rb in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            b.face([ra[i], rb[i], rb[j], ra[j]], "helmet_white")
    # Centre ridge, front to back over the crown (4 sides, sunk half into the shell).
    pts = [(0.0, y, dome_z(0.0, y) + 0.001) for y in (-0.10, -0.05, 0.0, 0.05, 0.105)]
    b.tube(pts, 0.0055, "helmet_white", sides=4, radii=[0.003, 0.0055, 0.0055, 0.0055, 0.003])
    # Headband: a dark strip round the head inside the brim, two-sided.
    band = []
    for t in ts + ts[:1]:
        px, py = plan(t)
        band.append([((A - 0.016) * px, (B - 0.016) * py, 0.004), ((A - 0.016) * px, (B - 0.016) * py, 0.034)])
    grid = [[band[i][0] for i in range(len(band))], [band[i][1] for i in range(len(band))]]
    b.sheet(grid, lambda i, j: "dark_plastic")
    # Suspension: two straps crossing under the crown, 2 cm wide, two-sided.
    for t0 in (math.radians(45), math.radians(135)):
        d = Vector((math.cos(t0), math.sin(t0), 0))
        w = Vector((-math.sin(t0), math.cos(t0), 0)) * 0.011
        px, py = plan(t0)
        reach = math.hypot((A - 0.016) * px, (B - 0.016) * py)
        row_l, row_r = [], []
        for k in range(7):
            s_ = -1 + 2 * k / 6
            p = d * (reach * s_ * 0.98) + Vector((0, 0, 0.034 + (C - 0.034 - 0.030) * math.cos(s_ * math.pi / 2) ** 0.7))
            row_l.append(tuple(p - w))
            row_r.append(tuple(p + w))
        b.sheet([row_l, row_r], lambda i, j: "frame")


def helmet_on_side():
    """The white work helmet lying on its side on the slab, peak towards -Y. Origin: on the ground under its centre."""
    b = Builder()
    helmet_shell_v2(b)
    m = rot("Y", 78) @ rot("Z", -15)
    b.transform(set(), m)  # empty mark: move the whole shell
    ground_and_centre(b)
    return b.to_object("WorkHelmet_OnSide", smooth_angle=50)


def ground_and_centre(b):
    """Move the mesh so it rests on z = 0 with its footprint centred on the origin."""
    vs = b.bm.verts
    lo = Vector((min(v.co.x for v in vs), min(v.co.y for v in vs), min(v.co.z for v in vs)))
    hi = Vector((max(v.co.x for v in vs), max(v.co.y for v in vs), 0))
    shift = Vector((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))
    bmesh.ops.translate(b.bm, vec=shift, verts=vs[:])


def mixer():
    """
    Small site concrete mixer (about 250 l), stopped: orange drum tipped back with its mouth up, ring gear round the
    belly, yoke on two pillars, tilt hand wheel, motor box, a frame on two wheels with a front leg and tow bar. Dried
    concrete on the mouth, the lower drum and the frame. Origin: on the ground under the drum.
    """
    b = Builder()
    rng = random.Random(9)
    pivot = Vector((0, -0.05, 0.92))
    # Drum: lathe along its own axis, mouth at +h.
    drum = [(0.0, -0.40), (0.20, -0.40), (0.34, -0.20), (0.36, -0.08), (0.36, 0.06), (0.21, 0.30), (0.215, 0.33),
            (0.19, 0.335), (0.17, 0.20), (0.0, 0.18)]

    def drum_part(i, k):
        if i >= 6:
            return "crust" if i == 8 else "steel_dark"     # lip inside, then the inside of the drum
        if i == 5 and rng.random() < 0.55:
            return "crust"                                  # splashes on the top cone
        if i <= 1 and rng.random() < 0.35:
            return "crust"
        return "mixer_orange"

    axis = rot("X", 35)  # tipped back: the mouth looks up and towards +Y
    m = b.mark()
    b.lathe(drum, "mixer_orange", sides=16, part_fn=drum_part, close=(False, False))
    # Ring gear round the belly.
    b.lathe([(0.355, -0.06), (0.395, -0.06), (0.395, -0.02), (0.355, -0.02)], "steel_dark", sides=16,
            close=(False, False))
    # Blades are inside and not seen; a dark bottom bearing boss.
    b.lathe([(0.0, -0.44), (0.07, -0.44), (0.07, -0.40)], "steel_dark", sides=8, close=(False, False))
    b.transform(m, Matrix.Translation(pivot) @ axis)
    # Yoke: two pillars from the frame to the trunnions either side of the drum, a cross bar under the drum.
    for s in (-1, 1):
        b.box((s * 0.42, pivot.y, (0.42 + pivot.z) / 2), (0.06, 0.08, pivot.z - 0.42), "frame")
        b.tube([(s * 0.42, pivot.y, pivot.z), (s * 0.37, pivot.y, pivot.z)], 0.045, "steel_dark", sides=8)
    # Tilt hand wheel on the +X side.
    hw = Vector((0.50, pivot.y, pivot.z))
    rim = [hw + Vector((0, 0.17 * math.cos(a), 0.17 * math.sin(a))) for a in [2 * math.pi * k / 10 for k in range(11)]]
    b.tube(rim, 0.012, "steel_dark", sides=4, caps=False)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.4
        b.tube([hw, hw + Vector((0, 0.17 * math.cos(a), 0.17 * math.sin(a)))], 0.008, "steel_dark", sides=4)
    # Motor box behind the drum, guard over the pinion.
    b.box((0.0, 0.42, 0.62), (0.36, 0.28, 0.30), "mixer_orange", bevel=0.02)
    b.box((0.0, 0.42, 0.785), (0.30, 0.22, 0.03), "crust")
    # Frame: two rails from the axle forward to the front leg, cross members, axle, tow bar.
    for s in (-1, 1):
        b.tube([(s * 0.42, 0.45, 0.42), (s * 0.42, -0.55, 0.42)], 0.025, "frame", sides=6)
    for y in (0.45, -0.05, -0.55):
        b.tube([(-0.42, y, 0.42), (0.42, y, 0.42)], 0.022, "frame", sides=6)
    b.tube([(0, -0.55, 0.42), (0, -1.05, 0.40)], 0.03, "frame", sides=6)
    b.tube([(0, -0.55, 0.42), (0, -0.62, 0.02)], 0.025, "frame", sides=6)
    b.box((0, -0.62, 0.01), (0.12, 0.12, 0.02), "steel_dark")
    b.tube([(0, -1.05, 0.40), (0, -1.1, 0.40)], 0.045, "steel_dark", sides=8)  # hitch eye
    b.tube([(-0.52, 0.25, 0.20), (0.52, 0.25, 0.20)], 0.02, "steel_dark", sides=6)
    for s in (-1, 1):
        b.tube([(s * 0.42, 0.25, 0.42), (s * 0.48, 0.25, 0.20)], 0.022, "frame", sides=6)
        # Wheels: 12-sided tyres with an orange rim.
        m = b.mark()
        b.lathe([(0.11, -0.04), (0.19, -0.045), (0.21, -0.02), (0.21, 0.02), (0.19, 0.045), (0.11, 0.04)], "tyre",
                sides=12, close=(False, False))
        b.lathe([(0.11, 0.04), (0.10, 0.035), (0.0, 0.03)], "mixer_orange", sides=12, close=(False, False))
        b.lathe([(0.11, -0.04), (0.10, -0.035), (0.0, -0.03)], "mixer_orange", sides=12, close=(False, False))
        b.transform(m, Matrix.Translation((s * 0.56, 0.25, 0.21)) @ rot("Y", 90))
    # Splashes of dried concrete on the frame rails.
    for f in b.bm.faces:
        c = f.calc_center_median()
        if f[b.part] == NAMES.index("frame") and c.z < 0.5 and rng.random() < 0.18:
            f[b.part] = NAMES.index("crust")
    return b.to_object("ConcreteMixer_Small", smooth_angle=40)


def rounded_rect(cx, cy, hw, hl, r, z, n=3):
    """Points of a rounded rectangle (n points per corner), counter-clockwise seen from above."""
    pts = []
    for qx, qy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        ox, oy = cx + qx * (hw - r), cy + qy * (hl - r)
        for k in range(n):
            a = math.radians(a0 + 90 * k / (n - 1))
            pts.append((ox + r * math.cos(a), oy + r * math.sin(a), z))
    return pts


def wheelbarrow():
    """
    Single-wheel steel wheelbarrow: galvanised tray with a rolled rim and a sloping front, dried concrete crusted in
    the bottom and splashed up the inside, two steel tube handles with black grips (the tray sits on them), two legs,
    two front stays up to the tray lip, a 9-sided wheel on an axle through the handle ends. Origin: on the ground under
    the tray.
    """
    b = Builder()
    rng = random.Random(4)
    loops = [
        ("rim_out", rounded_rect(0, -0.06, 0.345, 0.47, 0.13, 0.64)),
        ("in_top", rounded_rect(0, -0.06, 0.32, 0.445, 0.11, 0.64)),
        ("in_mid", rounded_rect(0, 0.02, 0.25, 0.33, 0.09, 0.47)),
        ("in_bot", rounded_rect(0, 0.06, 0.18, 0.24, 0.07, 0.355)),
    ]
    outer = [rounded_rect(0, 0.06, 0.19, 0.25, 0.08, 0.34), rounded_rect(0, 0.02, 0.26, 0.34, 0.10, 0.46)]
    rings = [[b.bm.verts.new(p) for p in pts] for _, pts in loops]
    out_rings = [[b.bm.verts.new(p) for p in pts] for pts in outer]
    seq = [out_rings[0], out_rings[1]] + rings
    n = len(rings[0])
    for i, (ra, rb) in enumerate(zip(seq, seq[1:])):
        inside = i >= 3
        for k in range(n):
            j = (k + 1) % n
            part = "galvanised"
            if inside and i == 3 and rng.random() < 0.45:
                part = "crust"
            if inside and i == 4:
                part = "crust" if rng.random() < 0.8 else "galvanised"
            b.face([ra[k], ra[j], rb[j], rb[k]], part)
    b.face(list(reversed(out_rings[0])), "galvanised")
    # Dried concrete lying in the bottom.
    b.face(list(rings[-1]), "crust")
    # Every bar is placed from the joints it meets, so nothing floats: the handle rails run from just past the axle,
    # flat under the tray bottom (the tray sits on them) and up to the grips; legs, stays and grips start and end on a
    # rail's centre line or inside the part they meet; the feet stand on the ground (z = 0).
    axle_y, axle_z = -0.82, 0.19
    rail_r, rail_x = 0.016, 0.155
    tray_floor = 0.34                       # underside of the tray (out_rings[0])
    rail_z = tray_floor - 0.011             # rail top 2-5 mm into the tray bottom (it is 1.5 cm thick there)
    for s in (-1, 1):
        axle = Vector((s * 0.105, axle_y, axle_z))
        front, back = Vector((s * rail_x, -0.16, rail_z)), Vector((s * rail_x, 0.29, rail_z))
        grip0, grip1 = Vector((s * 0.29, 0.85, 0.52)), Vector((s * 0.30, 1.05, 0.55))
        tip = axle + (axle - front).normalized() * 0.03          # the rail ends 3 cm past the axle
        # The last 3 cm run along the grip's axis, inside the grip.
        rail = [tip, front, back, grip0, grip0 + (grip1 - grip0).normalized() * 0.03]
        _mitred_tube(b, rail, rail_r, "steel_dark", sides=5)
        # Grip: a sleeve over the rail end (inradius 18 mm > rail 16 mm, so the rail never shows through).
        _mitred_tube(b, [grip0, grip1], 0.021, "rubber", sides=6)

        def on_rail(y):
            pts = rail[:-1]
            for p, q in zip(pts, pts[1:]):
                if min(p.y, q.y) <= y <= max(p.y, q.y):
                    return p.lerp(q, (y - p.y) / (q.y - p.y))
            raise ValueError(y)

        # Leg and foot: both uprights end on the rail's centre line (open ends hidden inside it), the foot on the slab.
        leg_r = 0.012
        m = b.mark()
        _mitred_tube(b, [on_rail(0.20), (s * 0.20, 0.30, leg_r), (s * 0.20, 0.42, leg_r), on_rail(0.45)], leg_r,
                     "steel_dark", sides=4, caps=False)
        low = min(v.co.z for v in b.since(m))
        for v in b.since(m):
            if v.co.z < 0.05:
                v.co.z -= low
        # Front stay: from the rail near the wheel up to just under the tray's front lip, its top end buried 6 mm in
        # the tray wall (the wall is 1.6 cm thick there; inward normal of the front wall (0, 0.65, 0.76)).
        lip = Vector((s * 0.15, -0.32, 0.46)).lerp(Vector((s * 0.15, -0.53, 0.64)), 0.8)
        _mitred_tube(b, [on_rail(-0.60), lip + Vector((0, 0.65, 0.76)) * 0.006], 0.009, "steel_dark", sides=4,
                     caps=False)
    # Wheel (pneumatic tyre, steel hub) at the front: one closed revolve (hub disc, tyre, hub disc), so the normals
    # recalculation can point every face outwards; the separate open hub discs used to end up inside out.
    m = b.mark()
    b.lathe([(0.0, -0.03), (0.10, -0.04), (0.185, -0.035), (0.19, 0.0), (0.185, 0.035), (0.10, 0.04), (0.0, 0.03)],
            "tyre", sides=9, close=(False, False), part_fn=lambda i, k: "galvanised" if i in (0, 5) else "tyre")
    b.transform(m, Matrix.Translation((0, axle_y, axle_z)) @ rot("Y", 90))
    # Axle through both rail ends (1.4 cm stubs outside), and a hub sleeve with spacers from rail to rail.
    _mitred_tube(b, [(-0.135, axle_y, axle_z), (0.135, axle_y, axle_z)], 0.011, "steel_dark", sides=6)
    _mitred_tube(b, [(-0.095, axle_y, axle_z), (0.095, axle_y, axle_z)], 0.022, "galvanised", sides=6)
    return b.to_object("Wheelbarrow", smooth_angle=45)


def _mitred_tube(b, pts, radius, part, sides=6, caps=True):
    """
    Like Builder.tube, but each inner ring lies in the bisector plane of its bend and is stretched by 1 / cos(half
    angle) across it, so a bent bar keeps its full thickness at the corner instead of pinching.
    """
    pts = [Vector(p) for p in pts]
    n = len(pts)
    rings = []
    prev_u = None
    for i, p in enumerate(pts):
        bend, stretch = None, 1.0
        if 0 < i < n - 1:
            d1, d2 = (p - pts[i - 1]).normalized(), (pts[i + 1] - p).normalized()
            d = (d1 + d2).normalized()
            if (d2 - d1).length > 1e-6:
                bend, stretch = (d2 - d1).normalized(), 1.0 / max(d1.dot(d), 0.2)
        else:
            d = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        if prev_u is None:
            ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            u = d.cross(ref).normalized()
        else:
            u = (prev_u - d * prev_u.dot(d)).normalized()
        prev_u = u
        w = d.cross(u)
        ring = []
        for k in range(sides):
            o = (u * math.cos(2 * math.pi * k / sides) + w * math.sin(2 * math.pi * k / sides)) * radius
            if bend is not None:
                o += bend * o.dot(bend) * (stretch - 1.0)
            ring.append(b.bm.verts.new(p + o))
        rings.append(ring)
    for ra, rb in zip(rings, rings[1:]):
        for k in range(sides):
            j = (k + 1) % sides
            b.face([ra[k], ra[j], rb[j], rb[k]], part)
    if caps:
        b.face(list(reversed(rings[0])), part)
        b.face(rings[-1], part)
    return rings


def shovel():
    """Pointed site shovel lying on the slab, dished blade up, long wooden handle. Origin: ground, centre."""
    b = Builder()
    # Blade grid (3 x 4), pointed tip at -Y, slightly dished.
    cols = [-1, -0.5, 0, 0.5, 1]
    rows = [(0.0, 0.135), (-0.12, 0.13), (-0.22, 0.10), (-0.29, 0.0)]
    grid = []
    for y, hw in rows:
        grid.append([(c * hw, y, 0.012 + 0.03 * c * c * (1 if hw > 0 else 0)) for c in cols])
    grid[-1] = [(0, -0.30, 0.008)] * len(cols)
    # One-sided top and bottom built as a sheet (no wind).
    b.sheet(grid[:-1] + [[(c * 0.02, -0.30, 0.008) for c in cols]], lambda i, j: "steel_dark")
    # Socket and handle.
    b.tube([(0, 0.0, 0.02), (0, 0.12, 0.03)], 0.02, "steel_dark", sides=6, radii=[0.03, 0.018])
    b.tube([(0, 0.12, 0.03), (0, 1.25, 0.022)], 0.018, "wood", sides=6)
    return b.to_object("Shovel", smooth_angle=50)


def trowel():
    """Pointed mason's trowel (mala) lying flat: steel blade, bent shank, wooden handle. Origin: ground, centre."""
    b = Builder()
    blade = [[(-0.055, 0.0, 0.002), (0.0, 0.0, 0.002), (0.055, 0.0, 0.002)],
             [(-0.04, -0.09, 0.002), (0.0, -0.10, 0.002), (0.04, -0.09, 0.002)],
             [(-0.002, -0.17, 0.002), (0.0, -0.18, 0.002), (0.002, -0.17, 0.002)]]
    b.sheet(blade, lambda i, j: "galvanised")
    b.tube([(0, -0.01, 0.003), (0, 0.02, 0.05), (0, 0.045, 0.05)], 0.004, "steel_dark", sides=4)
    b.tube([(0, 0.045, 0.05), (0, 0.16, 0.055)], 0.014, "wood", sides=6)
    ground_and_centre(b)
    return b.to_object("Trowel")


def hammer():
    """Claw hammer lying on its side: steel head, wooden handle. Origin: ground, centre."""
    b = Builder()
    b.box((0, -0.13, 0.016), (0.11, 0.028, 0.03), "steel_dark")
    b.tube([(-0.055, -0.13, 0.016), (-0.07, -0.13, 0.016)], 0.014, "steel_dark", sides=6)
    b.tube([(0, -0.115, 0.016), (0, 0.17, 0.016)], 0.013, "wood", sides=6, radii=[0.012, 0.015])
    ground_and_centre(b)
    return b.to_object("Hammer")


def rubber_bucket():
    """Black rubber bucket (kova) with a wire handle, dried mortar in the bottom. Origin: ground, centre."""
    b = Builder()
    b.lathe([(0.12, 0.0), (0.155, 0.27), (0.163, 0.285), (0.15, 0.285), (0.14, 0.27), (0.11, 0.03), (0.0, 0.03)],
            "rubber", sides=14, part_fn=lambda i, k: "crust" if i == 5 else "rubber", close=(True, False))
    pts = [(0.16 * math.cos(math.radians(a)), 0, 0.25 + 0.17 * math.sin(math.radians(a))) for a in range(0, 181, 30)]
    b.tube(pts, 0.003, "galvanised", sides=4, caps=False)
    return b.to_object("RubberBucket", smooth_angle=40)


def tape_strip(b, path, width, stripe, twist=None, weights=None):
    """Red-white tape along a path of centre points; stripes alternate every `stripe` metres along it."""
    grid = []
    for k, p in enumerate(path):
        p = Vector(p)
        a = twist[k] if twist else 0.0
        off = Vector((0, math.sin(a), math.cos(a))) * width / 2
        grid.append([tuple(p + off), tuple(p - off)])
    lengths = [0.0]
    for p, q in zip(path, path[1:]):
        lengths.append(lengths[-1] + (Vector(q) - Vector(p)).length)
    b.sheet(grid, lambda i, j: "tape_red" if int(lengths[i] / stripe) % 2 == 0 else "tape_white",
            [[w, w] for w in weights] if weights else None)


def hazard_tape():
    """
    Red-white warning tape (7.5 cm) strung 3 m between two rebar stakes with orange caps, sagging a little and
    twisting. Origin: on the ground midway between the stakes; stakes at x = -1.5 and x = +1.5.
    """
    b = Builder()
    for x in (-1.5, 1.5):
        b.tube([(x, 0, 0), (x, 0, 1.0)], 0.008, "rust", sides=6)
        m = b.mark()
        b.lathe([(0.013, -0.03), (0.013, 0.0), (0.034, 0.0), (0.026, 0.018), (0.0, 0.026)], "cap_orange",
                sides=6, close=(True, False))
        b.transform(m, Matrix.Translation((x, 0, 1.004)))
    n = 30
    path = [(-1.49 + 2.98 * k / n, 0.012 * math.sin(k * 0.7), 0.92 - 0.07 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    twist = [0.35 * math.sin(k * 0.45) for k in range(n + 1)]
    tape_strip(b, path, 0.075, 0.1, twist)
    return b.to_object("HazardTape_Run", smooth_angle=60)


def hazard_tape_loose():
    """
    The torn loose end of the tape, 0.7 m, hanging from its tie and curling in the wind, 12 segments. Origin: the
    tear (top). Place it on a stake of HazardTape_Run at (+1.5, 0, 0.92) local, offset 2 cm in x.
    """
    b = Builder()
    n = 12
    path, twist, weights = [], [], []
    for k in range(n + 1):
        t = k / n
        path.append((0.10 * math.sin(t * 2.2), -0.12 * t * t, -0.68 * t))
        twist.append(1.2 * t + 0.3 * math.sin(t * 6))
        weights.append(t)
    tape_strip(b, path, 0.075, 0.1, twist, weights)
    return b.to_object("HazardTape_LooseEnd", smooth_angle=60)


# ---------------------------------------------------------------- seagull

# Gull v2 (model pass 2026-12-23): the standing gull is seen from about 1.6 m beside the plank start (must_cross), so
# the body is a smooth loft (12 sides, 19 stations) with a steep forehead, a raised head on a short neck, a deep bill
# with the red gonys spot, folded wings as separate lens-shaped panels (grey, a white trailing edge, black primaries
# crossing over the tail with white tips), round eyes, yellow legs and webbed three-toed feet. The flying gull shares
# the body (head forward, legs tucked) and has aerofoil wings bent at the wrist, with white trailing edges, black hands
# and a white mirror. Names, origins, pivots and axes are as in v1.

GULL_SIDES = 12
GULL_BILL_FROM = 14   # first station of the bill (yellow)
GULL_SECTIONS = [
    # y (front is -Y), half width, half height above / below the centre, z centre standing, z centre flying
    (0.250, 0.028, 0.004, 0.004, 0.030, 0.012),
    (0.215, 0.035, 0.008, 0.009, 0.028, 0.012),
    (0.175, 0.044, 0.017, 0.019, 0.022, 0.010),
    (0.125, 0.055, 0.032, 0.036, 0.012, 0.006),
    (0.070, 0.063, 0.046, 0.050, 0.004, 0.002),
    (0.015, 0.067, 0.054, 0.058, 0.000, 0.000),
    (-0.040, 0.067, 0.055, 0.061, 0.002, 0.001),
    (-0.090, 0.060, 0.051, 0.056, 0.010, 0.004),
    (-0.130, 0.048, 0.044, 0.044, 0.026, 0.008),
    (-0.160, 0.042, 0.038, 0.036, 0.042, 0.012),
    (-0.185, 0.037, 0.037, 0.033, 0.054, 0.016),
    (-0.210, 0.035, 0.036, 0.031, 0.061, 0.019),
    (-0.235, 0.031, 0.031, 0.027, 0.064, 0.020),
    (-0.255, 0.021, 0.022, 0.019, 0.062, 0.018),
    (-0.268, 0.0105, 0.0095, 0.0115, 0.059, 0.014),
    (-0.290, 0.0075, 0.0075, 0.0110, 0.056, 0.011),
    (-0.306, 0.0058, 0.0065, 0.0072, 0.055, 0.010),
    (-0.318, 0.0032, 0.0045, 0.0040, 0.051, 0.006),
]
GULL_TIP = (-0.325, 0.046, 0.001)   # y, z standing, z flying: the hooked bill tip


def gull_ring_point(sec, a, flying):
    """A point of a body section at angle a (0 = top, pi/2 = the bird's +x side), slightly squared off (n = 2.4)."""
    y, hw, ht, hb, zs, zf = sec
    s, c = math.sin(a), math.cos(a)
    e = 2.0 / 2.4
    x = hw * math.copysign(abs(s) ** e, s)
    z = (zs if not flying else zf) + (ht if c > 0 else hb) * math.copysign(abs(c) ** e, c)
    return Vector((x, y, z))


def gull_body(b, standing):
    """
    Lofted body, head and bill (one closed surface). White, with a grey mantle on the back (under the folded wings when
    standing), a yellow bill with the red gonys spot on the lower mandible, and round dark eyes.
    """
    flying = not standing
    n = GULL_SIDES
    rings = []
    for sec in GULL_SECTIONS:
        rings.append([b.bm.verts.new(gull_ring_point(sec, 2 * math.pi * k / n, flying)) for k in range(n)])
    tail = b.bm.verts.new((0.0, GULL_SECTIONS[0][0] + 0.004, GULL_SECTIONS[0][5 if flying else 4]))
    tip = b.bm.verts.new((0.0, GULL_TIP[0], GULL_TIP[2] if flying else GULL_TIP[1]))
    for i, (ra, rb) in enumerate(zip(rings, rings[1:])):
        y = (GULL_SECTIONS[i][0] + GULL_SECTIONS[i + 1][0]) / 2
        for k in range(n):
            j = (k + 1) % n
            a = 2 * math.pi * (k + 0.5) / n
            top = math.cos(a)
            part = "gull_white"
            if i >= GULL_BILL_FROM:
                part = "beak_red" if (i == GULL_BILL_FROM + 1 and top < -0.5) else "beak_yellow"
            elif top > 0.45 and -0.125 < y < 0.15:
                part = "gull_grey"   # mantle
            b.face([ra[k], rb[k], rb[j], ra[j]], part)
    for k in range(n):
        j = (k + 1) % n
        b.face([rings[0][j], tail, rings[0][k]], "gull_white")
        b.face([rings[-1][k], tip, rings[-1][j]], "beak_yellow")
    # Eyes: dark discs on the head sides, 1.1 cm across, 1.5 mm proud of the surface, facing out and a little forward.
    sec = GULL_SECTIONS[12]
    for s in (-1, 1):
        a = s * math.acos(0.32)
        p = gull_ring_point(sec, a, flying)
        normal = Vector((s * 0.93, -0.30, 0.20)).normalized()
        u = normal.cross(Vector((0, 0, 1))).normalized()
        v = normal.cross(u).normalized()
        centre = p + normal * 0.0015 + Vector((0, 0.003, 0))
        vs = [b.bm.verts.new(centre + (u * math.cos(2 * math.pi * k / 6) + v * math.sin(2 * math.pi * k / 6)) * 0.0055)
              for k in range(6)]
        c = b.bm.verts.new(centre + normal * 0.0008)
        for k in range(6):
            f = b.face([vs[k], vs[(k + 1) % 6], c], "eye", fixed=True)
            if f is not None:
                f.normal_update()
                if f.normal.dot(normal) < 0:
                    f.normal_flip()


def gull_folded_wing(b, side):
    """
    A folded wing on the standing gull: a lens-shaped panel over the upper side of the body from the shoulder, its
    primaries crossing over the tail to 6 cm past it. Grey with a thin white skirt along the lower rim and the white
    tertial crescent at the back, black primaries with white tips. Stations are the panel's top and bottom edge
    (x, z) for the +x side and its half thickness, read off the standing body sections.
    """
    stations = [  # y, top (x, z), bottom (x, z), half thickness, part
        (-0.060, (0.020, 0.064), (0.058, 0.022), 0.005, "gull_grey"),
        (0.000, (0.020, 0.060), (0.071, -0.012), 0.007, "gull_grey"),
        (0.060, (0.018, 0.056), (0.068, -0.008), 0.007, "gull_grey"),
        (0.110, (0.016, 0.050), (0.060, 0.004), 0.007, "tertials"),
        (0.150, (0.010, 0.046), (0.046, 0.018), 0.006, "gull_black"),
        (0.200, (0.006, 0.044), (0.034, 0.030), 0.005, "gull_black"),
        (0.250, (0.004, 0.043), (0.024, 0.036), 0.004, "gull_black"),
        (0.290, (0.003, 0.042), (0.014, 0.038), 0.003, "gull_white"),
        (0.310, (0.002, 0.041), (0.008, 0.039), 0.002, "gull_white"),
    ]
    angles = [math.radians(d) for d in (0, 70, 145, 180, 250, 310)]   # the lower rim face (145-180) is narrow
    m = len(angles)
    loops = []
    for y, (xt, zt), (xb, zb), t, part in stations:
        top, bottom = Vector((side * xt, y, zt)), Vector((side * xb, y, zb))
        d = top - bottom
        u = d.normalized()
        out = Vector((side * abs(d.z), 0, abs(d.x))).normalized()
        c = (top + bottom) / 2 + out * t * 0.6
        a = d.length / 2 + 0.003
        loops.append([b.bm.verts.new(c + u * a * math.cos(w) + out * t * math.sin(w)) for w in angles])
    shoulder = b.bm.verts.new((side * 0.034, -0.112, 0.046))
    tipv = b.bm.verts.new((side * 0.003, 0.324, 0.040))
    for k in range(m):
        j = (k + 1) % m
        b.face([shoulder, loops[0][k], loops[0][j]], "gull_grey")
        b.face([loops[-1][k], tipv, loops[-1][j]], "gull_white")
    for i, (ra, rb) in enumerate(zip(loops, loops[1:])):
        part = stations[i][4]
        for k in range(m):
            j = (k + 1) % m
            # k 0-2 face out (0 top, 2 the lower rim), k 3-5 lie against the body.
            p = part
            if part in ("gull_grey", "tertials"):
                p = "gull_white" if (k == 2 or (part == "tertials" and k == 0)) else "gull_grey"
            b.face([ra[k], rb[k], rb[j], ra[j]], p)


def gull_wing(side):
    """
    One extended wing in its own frame: the shoulder joint at the origin, span along +X for the right wing (side 1)
    and -X for the left. An aerofoil (6 points a station) bent up to the wrist and down to the tip, the hand swept
    back. Grey on top with a white trailing edge on the arm; black hand with a white mirror near the tip; white
    underneath with grey and black primaries.
    """
    b = Builder()
    stations = [  # x, leading edge y, trailing edge y, z, thickness
        (0.00, -0.060, 0.110, 0.000, 0.022),
        (0.07, -0.064, 0.112, 0.007, 0.020),
        (0.15, -0.070, 0.112, 0.015, 0.017),
        (0.23, -0.076, 0.108, 0.022, 0.014),
        (0.295, -0.080, 0.100, 0.027, 0.012),   # wrist
        (0.36, -0.071, 0.093, 0.022, 0.009),
        (0.43, -0.055, 0.087, 0.012, 0.007),
        (0.48, -0.040, 0.083, 0.004, 0.006),
        (0.545, -0.018, 0.077, -0.007, 0.005),
        (0.585, 0.000, 0.072, -0.013, 0.004),
        (0.625, 0.020, 0.066, -0.019, 0.003),
        (0.655, 0.038, 0.059, -0.023, 0.002),
    ]
    shape = [(0.0, 0.0), (0.07, 0.75), (0.28, 1.0), (0.86, 0.30), (1.0, 0.05), (0.42, -0.30)]   # chord, height
    loops = []
    for x, le, te, z, t in stations:
        c = te - le
        loops.append([b.bm.verts.new((side * x, le + f * c, z + h * t)) for f, h in shape])
    n = len(shape)
    for i, (ra, rb) in enumerate(zip(loops, loops[1:])):
        x = (stations[i][0] + stations[i + 1][0]) / 2
        hand = x > 0.47
        for k in range(n):
            j = (k + 1) % n
            upper = k <= 3
            if upper:
                if not hand:
                    part = "gull_white" if k == 3 else "gull_grey"
                else:
                    part = "gull_white" if (0.545 < x < 0.605 and k in (1, 2)) else "gull_black"
            else:
                part = "gull_white" if not hand else ("gull_grey" if x < 0.53 else "gull_black")
            q = [ra[k], ra[j], rb[j], rb[k]]
            b.face(q if side > 0 else list(reversed(q)), part)
    b.face(list(reversed(loops[0])) if side > 0 else loops[0], "gull_white")
    tipv = b.bm.verts.new((side * 0.672, 0.050, -0.026))
    for k in range(n):
        j = (k + 1) % n
        q = [loops[-1][k], loops[-1][j], tipv]
        b.face(q if side > 0 else list(reversed(q)), "gull_black")
    return b.to_object(f"Wing_{'R' if side > 0 else 'L'}", smooth_angle=70)


def gull_foot(b, x, y, z, toes_down=False, yaw=0.0, pitch=0.0):
    """A webbed foot: three toes fanned forward (-Y) from the heel at (x, y, z), webbed between, and a short hind toe."""
    heel = Vector((x, y, z))
    rot_m = Matrix.Rotation(math.radians(yaw), 3, "Z") @ Matrix.Rotation(math.radians(pitch), 3, "X")
    tips = []
    for ang, length in ((-26, 0.046), (0, 0.054), (26, 0.046)):
        d = rot_m @ Vector((math.sin(math.radians(ang)), -math.cos(math.radians(ang)), 0))
        tips.append(heel + d * length)
        b.tube([heel, heel + d * length], 0.0028, "beak_yellow", sides=3, caps=False)
    notches = [heel + ((tips[0] + tips[1]) / 2 - heel) * 0.78, heel + ((tips[1] + tips[2]) / 2 - heel) * 0.78]
    outline = [heel, tips[0], notches[0], tips[1], notches[1], tips[2]]
    for side in (0, 1):
        vs = [b.bm.verts.new(p + Vector((0, 0, 0.0008 if side == 0 else -0.0008))) for p in outline]
        for k in range(1, len(vs) - 1):
            tri = [vs[0], vs[k], vs[k + 1]]
            f = b.face(tri if side == 0 else list(reversed(tri)), "beak_yellow", fixed=True)
    hind = rot_m @ Vector((0, 1, 0.3)).normalized()
    b.tube([heel, heel + hind * 0.012], 0.0022, "beak_yellow", sides=3, caps=False)


def seagull_flying():
    """
    Flying gull (Istanbul yellow-legged gull, about 58 cm long, 1.4 m span): body with the head forward and the legs
    tucked under the tail, separate left and right wings parented to it with their origins at the shoulder joints, so
    Unity can flap them by rotating about local Y (Blender) / Z (Unity, forward axis). Origin of the body: its centre
    of mass.
    """
    b = Builder()
    gull_body(b, standing=False)
    # Tail fan, slightly spread and rounded, from under the tail end.
    tail_z = GULL_SECTIONS[1][5]
    rows = [(0.200, 0.030), (0.250, 0.046), (0.296, 0.052), (0.312, 0.034)]
    grid = [[(s * w, y, tail_z + 0.004 - 0.02 * (y - 0.2)) for s in (-1, -0.33, 0.33, 1)] for y, w in rows]
    b.sheet(grid, lambda i, j: "gull_white")
    # Legs tucked under the tail: short tarsi trailing back with the feet folded.
    for s in (-1, 1):
        top = Vector((s * 0.022, 0.085, -0.040))
        ankle = Vector((s * 0.024, 0.165, -0.026))
        b.tube([top, ankle], 0.0045, "beak_yellow", sides=4)
        gull_foot(b, ankle.x, ankle.y, ankle.z, yaw=180, pitch=-8)
    body = b.to_object("Seagull_Flying", smooth_angle=75)
    for side in (1, -1):
        w = gull_wing(side)
        w.parent = body
        w.location = (side * 0.055, -0.01, 0.03)
    return body


def seagull_standing():
    """
    Standing gull with folded wings (grey back, black primaries crossed over the tail with white tips), its head up on
    a short neck, yellow legs and webbed feet. One mesh. Origin: on the ground between the feet.
    """
    b = Builder()
    gull_body(b, standing=True)
    for s in (-1, 1):
        gull_folded_wing(b, s)
    # Body a little breast-up, as a gull stands.
    b.transform(set(), rot("X", -14))  # empty mark: tilt the whole mesh
    # Legs from the belly straight down to the ground: feathered thigh, then the bare yellow tarsus.
    belly = min(v.co.z for v in b.bm.verts if abs(v.co.y - 0.02) < 0.04)
    ground = belly - 0.084
    for s in (-1, 1):
        x = s * 0.026
        hip = Vector((x, 0.03, belly + 0.012))
        knee = Vector((x * 1.05, 0.038, belly - 0.010))
        foot = Vector((x * 1.15, 0.012, ground + 0.004))
        b.tube([hip, knee], 0.011, "gull_white", sides=5, radii=[0.012, 0.007])
        b.tube([knee, foot], 0.0045, "beak_yellow", sides=5, radii=[0.0055, 0.0042])
        gull_foot(b, foot.x, foot.y, ground + 0.002, yaw=s * 6)
    vs = b.bm.verts
    bmesh.ops.translate(b.bm, vec=(0, 0, -ground), verts=vs[:])
    return b.to_object("Seagull_Standing", smooth_angle=75)


# ---------------------------------------------------------------- cloth

def cloth_grid(name, cell, x_range, y_range, keep, part, place, pin=None, tri_keep=None):
    """
    A flat cloth grid as a Blender object, ready for simulation. (x, y) run over the ranges in steps of `cell`; keep(x, y)
    says whether the cell centred there exists; part(x, y) names its palette part (stored in the face attribute "part");
    place(x, y) gives the start position; pin(x, y) the pin weight (vertex group "pin"). With tri_keep(x, y), cells are
    split into two triangles kept by their centres, so a cut edge zigzags like a tear instead of stepping.
    """
    bm = bmesh.new()
    pl = bm.faces.layers.int.new("part")
    dl = bm.verts.layers.deform.verify()
    nx = int(round((x_range[1] - x_range[0]) / cell))
    ny = int(round((y_range[1] - y_range[0]) / cell))
    verts = {}

    def vert(i, j):
        if (i, j) not in verts:
            x, y = x_range[0] + i * cell, y_range[0] + j * cell
            v = bm.verts.new(place(x, y))
            if pin:
                v[dl][0] = pin(x, y)
            verts[(i, j)] = v
        return verts[(i, j)]

    for i in range(nx):
        for j in range(ny):
            cx, cy = x_range[0] + (i + 0.5) * cell, y_range[0] + (j + 0.5) * cell
            if not keep(cx, cy):
                continue
            if tri_keep:
                a, b_, c, d = (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)
                tris = [(a, b_, c), (a, c, d)] if (i + j) % 2 else [(a, b_, d), (b_, c, d)]
                for t in tris:
                    tx = x_range[0] + sum(q[0] for q in t) / 3 * cell
                    ty = y_range[0] + sum(q[1] for q in t) / 3 * cell
                    if tri_keep(tx, ty):
                        f = bm.faces.new([vert(*q) for q in t])
                        f[pl] = NAMES.index(part(tx, ty))
                continue
            f = bm.faces.new([vert(i, j), vert(i + 1, j), vert(i + 1, j + 1), vert(i, j + 1)])
            f[pl] = NAMES.index(part(cx, cy))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    obj.vertex_groups.new(name="pin")
    return obj


def simulate(obj, frames, colliders=(), pinned=False, mass=0.3, bending=0.5, shrink=0.0, self_collide=False,
             wind=None, friction=8.0, distance=0.004, self_distance=0.004):
    """Run a headless cloth simulation for `frames` frames, then apply the result to the mesh."""
    scene = bpy.context.scene
    for c in colliders:
        mod = c.modifiers.new("Collision", "COLLISION")
        c.collision.cloth_friction = friction
        c.collision.thickness_outer = 0.004
        c.collision.damping = 0.9
    cm = obj.modifiers.new("Cloth", "CLOTH")
    st = cm.settings
    st.quality = 10
    st.mass = mass
    st.bending_stiffness = bending
    st.tension_stiffness = 20
    st.compression_stiffness = 20
    st.air_damping = 2.0
    st.shrink_min = shrink
    if pinned:
        st.vertex_group_mass = "pin"
    co = cm.collision_settings
    co.use_collision = True
    co.distance_min = distance
    co.collision_quality = 4
    co.use_self_collision = self_collide
    co.self_distance_min = self_distance
    cm.point_cache.frame_start = 1
    cm.point_cache.frame_end = frames
    effector = None
    if wind:
        loc, rot_, strength = wind
        bpy.ops.object.effector_add(type="WIND", location=loc, rotation=rot_)
        effector = bpy.context.active_object
        effector.field.strength = strength
        effector.field.noise = 0.5
    scene.frame_start, scene.frame_end = 1, frames
    for f in range(1, frames + 1):
        scene.frame_set(f)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=cm.name)
    for c in colliders:
        c.modifiers.remove(c.modifiers["Collision"])
    if effector:
        bpy.data.objects.remove(effector)
    scene.frame_set(1)


def push_out(obj, collider, margin):
    """
    Move cloth vertices that ended up inside the collider, or closer than margin to it, out along the surface
    normal (decimation can pull a cloth vertex back through a thin rail).
    """
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get()
    tree = BVHTree.FromObject(collider, dg)
    moved = 0
    for v in obj.data.vertices:
        hit = tree.find_nearest(v.co)
        if hit[0] is None:
            continue
        p, n = hit[0], hit[1]
        d = (v.co - p).dot(n)
        if d < margin:
            v.co = p + n * margin
            moved += 1
    obj.data.update()
    print(f"[Props] {obj.name}: pushed {moved} vertices out of the chair")


def decimate_to(obj, tris):
    """Collapse the simulated cloth to about `tris` triangles (one side)."""
    n = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if n <= tris:
        return
    mod = obj.modifiers.new("Dec", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = tris / n
    mod.use_collapse_triangulate = True
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)


def cloth_into(b, obj, wind_fn=None, offset=None):
    """Copy a simulated cloth object into a builder as a two-sided surface (parts from its "part" attribute)."""
    me = obj.data
    parts = me.attributes["part"].data if "part" in me.attributes else None
    mw = obj.matrix_world.copy()
    if offset is not None:
        mw = Matrix.Translation(offset) @ mw
    co = [mw @ v.co for v in me.vertices]
    for side in (0, 1):
        vs = []
        for p in co:
            v = b.bm.verts.new(p)
            v[b.wind] = wind_fn(p) if wind_fn else 0.0
            vs.append(v)
        for poly in me.polygons:
            idx = list(poly.vertices)
            if side:
                idx.reverse()
            part = NAMES[parts[poly.index].value] if parts else "jacket"
            b.face([vs[i] for i in idx], part, fixed=True)
    bpy.data.objects.remove(obj)


def blue_tarp():
    """
    Blue polyethylene tarp ("branda", 2.4 x 1.8 m) tied with rope at three corners to bars or props: the two top
    corners and the lower left one, pulled a little forward; the lower right corner is torn off and hangs free. The
    drape (sag between the ties, folds, a wind belly) comes from a cloth simulation, then the mesh is reduced.
    Wind vertex colour: 0 at the ties, rising to 1 within 0.9 m. Origin: midway between the two top ties; the tarp
    hangs towards -Z, its front faces -Y.
    """
    rng = random.Random(8)
    W, H = 2.4, 1.8
    anchors = {(-W / 2, 0.0): Vector((-1.12, 0.0, 0.0)), (W / 2, 0.0): Vector((1.12, 0.02, -0.06)),
               (-W / 2, -H): Vector((-1.0, -0.3, -1.55))}

    def torn(x, y):
        # The lower right corner is gone along a jagged line.
        d = (x - (W / 2 - 0.55)) / 0.55 + (-(H - 0.5) - y) / 0.5
        return d > 1.0 + 0.18 * math.sin(x * 37 + y * 23)

    def near(x, y):
        for (ax, ay), a in anchors.items():
            if math.hypot(x - ax, y - ay) < 0.09:
                return a - Vector((ax, 0, ay))
        return None

    def place(x, y):
        shift = near(x, y)
        p = Vector((x, 0.0, y))
        return tuple(p + shift) if shift is not None else tuple(p)

    obj = cloth_grid("TarpSim", 0.05, (-W / 2, W / 2), (-H, 0.0), lambda x, y: True,
                     lambda x, y: "tarp_blue", place, pin=lambda x, y: 1.0 if near(x, y) is not None else 0.0,
                     tri_keep=lambda x, y: not torn(x, y))
    # Rag the tear: boundary vertices along it move onto the tear line with a few centimetres of jitter.
    nrm = Vector((1 / 0.55, -1 / 0.5)).normalized()
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for v in bm.verts:
        x, y = v.co.x, v.co.z
        if not v.is_boundary or x > W / 2 - 0.01 or y < -H + 0.01 or x < W / 2 - 0.62 or y > -(H - 0.56):
            continue
        d = (x - (W / 2 - 0.55)) / 0.55 + (-(H - 0.5) - y) / 0.5
        step = (1.0 - d) / ((1 / 0.55) * nrm.x + (1 / 0.5) * -nrm.y) + rng.uniform(-0.02, 0.02)
        v.co.x += nrm.x * step
        v.co.z += nrm.y * step
    bm.to_mesh(obj.data)
    bm.free()
    simulate(obj, 90, pinned=True, mass=0.25, bending=2.0, shrink=-0.08,
             wind=((0, 2.0, -0.9), (math.radians(90), 0, 0), 25.0))
    decimate_to(obj, 120)
    b = Builder()
    pts = list(anchors.values())
    cloth_into(b, obj, wind_fn=lambda p: min(1.0, min((p - a).length for a in pts) / 0.9))
    # Rope from each tie to its bar or prop, about 15 cm out.
    for a, d in zip(pts, (Vector((-0.12, 0.02, 0.1)), Vector((0.14, 0.0, 0.08)), Vector((-0.1, -0.12, -0.08)))):
        b.tube([a, a + d * 0.5 + Vector((0, 0, -0.02)), a + d], 0.005, "rope", sides=4, caps=False)
    return b.to_object("BlueTarp_Tied", smooth_angle=70)


# ---------------------------------------------------------------- bedroom

def chair_mesh(b, sh=0.46, sd=0.40, sw=0.42, bevel=0.0):
    """Plain wooden kitchen chair: four square legs (the back ones run up into the backrest), seat, side and front
    stretchers, a top rail and a middle rail. Front is -Y."""
    def bar(centre, size):
        b.box(centre, size, "chair_wood", bevel=bevel)
    for x in (-sw / 2 + 0.02, sw / 2 - 0.02):
        bar((x, -sd / 2 + 0.02, sh / 2 - 0.0125), (0.035, 0.035, sh - 0.025))
        bar((x, sd / 2 - 0.02, 0.45), (0.035, 0.035, 0.90))
        bar((x, 0, 0.16), (0.02, sd - 0.04, 0.025))
    bar((0, 0, sh - 0.0125), (sw, sd, 0.025))
    bar((0, -sd / 2 + 0.02, 0.16), (sw - 0.04, 0.02, 0.025))
    bar((0, sd / 2 - 0.02, 0.855), (sw - 0.02, 0.03, 0.08))
    bar((0, sd / 2 - 0.02, 0.64), (sw - 0.04, 0.022, 0.05))


def chair_with_clothes():
    """
    Plain wooden kitchen chair (seat at 46 cm) with the work jacket of the dream hung over the backrest (shoulders on the
    top rail, open at the front, collar standing, sleeves down the sides, hi-vis tape round the body and the sleeves),
    work trousers folded once lengthwise and laid over the seat's front edge, and the white work helmet on them.
    Jacket and trousers are cloth simulations against the chair. Front is -Y. Origin: on the floor under the seat.
    v2 (2026-12-24): v1 was reduced to 340 + 200 triangles in near-black cloth and read as a flat black cut-out.
    """
    sh, sd = 0.46, 0.40
    cb = Builder()
    chair_mesh(cb)
    collider = cb.to_object("ChairCollider")
    fb = Builder()
    fb.box((0, 0, -0.01), (3, 3, 0.02), "wood")
    floor = fb.to_object("FloorCollider")
    yb = sd / 2 - 0.02
    cell = 0.025

    # Jacket laid flat (0.5 wide; front 0.40 and back 0.625 from the shoulder line; sleeves 0.55 long, 0.15 wide), then
    # dropped onto the backrest with the shoulder line over the top rail.
    def jkeep(x, y):
        if abs(x) <= 0.25:
            # Open at the front (zip undone): the two fronts part from the collar down.
            return y > -0.05 or abs(x) > cell
        return abs(x) <= 0.80 and -0.075 <= y <= 0.075

    def band(d):
        """5 cm tape: a 2.5 cm reflective stripe with a hi-vis stripe either side."""
        if 0.0 <= d < cell or 2 * cell <= d < 3 * cell:
            return "work_hivis"
        return "work_reflective" if cell <= d < 2 * cell else None

    def jpart(x, y):
        if abs(x) > 0.25:
            return band(abs(x) - 0.60) or ("work_jacket_dark" if abs(x) > 0.775 else "work_jacket")
        if y > 0.60 or y < -0.375:
            return "work_jacket_dark"
        return band(y - 0.40) or band(-y - 0.225) or "work_jacket"

    # Hung a little off-centre and turned, with one side dropped first, so it does not settle symmetrically.
    turn = math.radians(5)

    def jplace(x, y):
        xr, yr = x * math.cos(turn) - y * math.sin(turn), x * math.sin(turn) + y * math.cos(turn)
        return (xr + 0.012, yb + yr, 0.93 + 0.05 * max(0.0, -x) + 0.01 * math.sin(x * 11 + y * 7))

    jacket = cloth_grid("JacketSim", cell, (-0.80, 0.80), (-0.40, 0.625), jkeep, jpart, jplace)
    simulate(jacket, 150, colliders=(collider, floor), mass=0.4, bending=0.6, self_collide=True)
    push_out(jacket, collider, 0.012)
    top = max((jacket.matrix_world @ v.co).z for v in jacket.data.vertices if abs(v.co.x) < 0.06)

    # Trousers folded once across the waist and laid over the seat: the seat part (pinned flat) and two legs, 18 cm at
    # the thigh narrowing to 15 cm at the hem, hanging over the front edge.
    def tpin(x, y):
        return 1.0 if y > -0.11 else 0.0

    def tkeep(x, y):
        # The legs part from 2 cm past the seat edge (tplace narrows them: cut to a slant, the grid left stepped edges).
        return y > -0.22 or abs(x) > 0.0125

    def tplace(x, y):
        # On the seat: the fold at the back rolled up into a soft 2 cm hump, and a pressed crease ridge down the
        # middle of each leg. Over the edge the legs start a little splayed so their ends hang apart.
        z = sh + 0.012
        z += 0.02 * max(0.0, min(1.0, (y - 0.02) / 0.06))
        z += 0.007 * max(0.0, 1.0 - abs(abs(x) - 0.10) / 0.025)
        t = max(0.0, (-0.22 - y) / 0.58)
        if y < -0.215 and abs(x) > 0.001:
            x = math.copysign(0.10 + 0.045 * t + (abs(x) - 0.10) * (1.0 - 0.2 * t), x)
        return (x - 0.02, y, z)

    trousers = cloth_grid("TrousersSim", 0.0125, (-0.19, 0.19), (-0.60, 0.10), tkeep,
                          lambda x, y: "work_trousers", tplace, pin=tpin)
    simulate(trousers, 110, colliders=(collider, floor), pinned=True, mass=0.4, bending=0.4)
    decimate_to(trousers, 900)
    push_out(trousers, collider, 0.006)
    b = Builder()
    chair_mesh(b, bevel=0.004)
    cloth_into(b, jacket)
    cloth_into(b, trousers)
    # The collar: a stand-up band round the neck opening, open at the front, leaning out a little at the top.
    grid = []
    for h, k in ((-0.030, 0.98), (0.000, 0.94), (0.026, 1.0)):
        row = []
        for i in range(13):
            t = math.radians(-60 + i * 25)        # from the front right round the back to the front left
            back = max(0.0, math.sin(t))
            row.append((0.012 + 0.078 * k * math.cos(t), yb + 0.050 * k * math.sin(t), top + h * (0.6 + 0.4 * back)))
        grid.append(row)
    b.sheet(grid, lambda i, j: "work_jacket_dark" if i == 0 else "work_jacket")
    # Helmet on the folded trousers, peak forward and a little turned.
    m = b.mark()
    helmet_shell_v2(b)
    b.transform(m, Matrix.Translation((0.0, -0.01, sh + 0.034)) @ rot("Z", 20) @ rot("X", -5))
    for o in (collider, floor):
        bpy.data.objects.remove(o)
    return b.to_object("BedroomChair_WithClothes", smooth_angle=60)


def alarm_clock():
    """
    Bedside digital alarm clock: black plastic body 15 x 7 x 8.5 cm with rounded edges, two buttons on top, and a
    separate child quad "Display" (11 x 4.5 cm, facing -Y, 1.5 mm in front of the face) for the 07:47 text in Unity.
    Origin: bottom centre.
    """
    b = Builder()
    b.box((0, 0, 0.0425), (0.15, 0.07, 0.085), "dark_plastic", bevel=0.012, segments=2)
    for x in (-0.03, 0.03):
        b.box((x, 0.005, 0.087), (0.03, 0.015, 0.006), "frame")
    # Darker bezel round the display.
    b.box((0, -0.0353, 0.047), (0.122, 0.002, 0.056), "display")
    body = b.to_object("AlarmClock")
    face_quad("Display", (0, -0.0368, 0.047), 0.11, 0.045, "-Y", parent=body)
    return body


def wristwatch():
    """
    Digital wristwatch lying face up on the bedside table: steel case 38 x 44 x 12 mm, black resin strap 22 mm wide
    curving down to the table on both sides (closed length fits an adult wrist of about 18 cm), and a separate child
    quad "Face" (26 x 16 mm, facing +Z, 0.5 mm above the glass) for the 07:47 text in Unity. Origin: bottom centre.
    """
    b = Builder()
    b.box((0, 0, 0.012), (0.038, 0.044, 0.012), "watch_steel", bevel=0.004, segments=2)
    b.box((0, 0, 0.0185), (0.030, 0.034, 0.001), "display")
    for x in (0.021,):
        b.box((x, -0.008, 0.012), (0.004, 0.005, 0.004), "watch_steel")
    for s in (-1, 1):
        pts = []
        for k in range(7):
            t = k / 6
            a = t * math.pi * 0.62
            y = s * (0.022 + 0.045 * math.sin(a))
            z = 0.012 - 0.012 * (1 - math.cos(a)) + 0.002
            pts.append((y, max(0.0015, z)))
        pts.append((s * 0.09, 0.0015))
        grid = [[(-0.011, y, z + 0.002), (0.011, y, z + 0.002)] for y, z in pts]
        if s < 0:
            grid = [row[::-1] for row in grid]
        b.sheet(grid, lambda i, j: "strap")
    body = b.to_object("Wristwatch", smooth_angle=50)
    face_quad("Face", (0, 0, 0.0195), 0.026, 0.016, "+Z", parent=body)
    return body


# ---------------------------------------------------------------- export and preview

def export(obj):
    objs = [obj] + list(obj.children)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE", colors_type="LINEAR",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(tri_count(o) for o in objs)
    kids = ", ".join(f"{c.name} {tri_count(c)}" for c in obj.children)
    print(f"[Props] {obj.name}: {tris} triangles{' (' + kids + ')' if kids else ''} -> {path}")
    return tris


def preview_material(palette_img):
    mat = bpy.data.materials.new("PropsPreview")
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = palette_img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    face = bpy.data.materials.new("FacePreview")
    face.use_nodes = True
    face.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.1, 0.5, 0.2, 1)
    face.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = (0.1, 0.9, 0.3, 1)
    face.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 1.0
    return mat, face


def stage(floor):
    scene = bpy.context.scene
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=200)
    gm = bpy.data.meshes.new("Ground")
    gb.to_mesh(gm)
    gb.free()
    g = bpy.data.objects.new("Ground", gm)
    scene.collection.objects.link(g)
    m = bpy.data.materials.new("Floor")
    m.use_nodes = True
    col, rough = ((0.12, 0.12, 0.118, 1), 0.3) if floor == "wet_concrete" else ((0.36, 0.25, 0.16, 1), 0.5)
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = col
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = rough
    g.data.materials.append(m)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 1.6
    sun.angle = math.radians(25)
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(45), 0, math.radians(35))
    scene.collection.objects.link(so)
    world = bpy.data.worlds.new("Overcast")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.58, 0.62, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.3
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 16
    return co, g


def shot(cam, loc, look, lens, path, res=(1800, 1000)):
    scene = bpy.context.scene
    cam.location = Vector(loc)
    cam.rotation_euler = (Vector(look) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    cam.data.clip_start = 0.02
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[Props] Sheet:", path)


def chair_only():
    """--only chair: the palette and the bedroom chair alone, with preview shots; the other props stay as they are."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    chair = chair_with_clothes()
    export(chair)
    mat, _ = preview_material(palette)
    chair.data.materials.append(mat)
    cam, _ = stage("wood")
    for tag, at in (("front", (0.9, -1.25, 1.2)), ("bed", (-0.6, -2.6, 1.3)), ("back", (-0.9, 1.3, 1.3)), ("left", (-1.5, -0.1, 1.0))):
        shot(cam, at, (0.0, 0.0, 0.55), 40, os.path.join(PREVIEW, f"{SHEET}_chair_{tag}.png"), res=(900, 900))


def main():
    if "--only" in ARGS and ARGS[ARGS.index("--only") + 1] == "chair":
        chair_only()
        return
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette = write_palette()
    site = [rebar_starters(True), rebar_starters(False), column_stub(), plastic_sheet(), helmet_on_side(), mixer(),
            wheelbarrow(), shovel(), trowel(), hammer(), rubber_bucket(), blue_tarp(), hazard_tape(),
            hazard_tape_loose()]
    gulls = [seagull_flying(), seagull_standing()]
    bedroom = [chair_with_clothes(), alarm_clock(), wristwatch()]
    total = 0
    for o in site + gulls + bedroom:
        total += export(o)
    print(f"[Props] All props: {total} triangles (out: {OUT}).")

    mat, face_mat = preview_material(palette)
    for o in site + gulls + bedroom:
        for c in [o] + list(o.children):
            c.data.materials.append(face_mat if c.name.startswith(("Display", "Face")) else mat)
    cam, ground = stage("wet_concrete")
    by = {o.name: o for o in site + gulls + bedroom}
    extra = []

    def place(name, x, y, z=0.0, rz=0.0):
        o = by[name]
        o.location = (x, y, z)
        o.rotation_euler = (0, 0, math.radians(rz))

    def show(objs):
        for o in site + gulls + bedroom + extra:
            for c in [o] + list(o.children):
                c.hide_render = o not in objs

    def stub_at(x, y, rz):
        # Preview copies of the column stub, standing 0.4 m on the slab; the starters go on top.
        o = by["ColumnStub_30x50"].copy()
        bpy.context.scene.collection.objects.link(o)
        o.location = (x, y, 0.4)
        o.rotation_euler = (0, 0, math.radians(rz))
        extra.append(o)
        return o

    def prop_post(x, y, top):
        # Preview stand-in for a steel prop the tarp is tied to (not exported).
        pb = Builder()
        pb.tube([(x, y, 0), (x, y, top)], 0.03, "galvanised", sides=8)
        o = pb.to_object("PropPreview")
        o.data.materials.append(mat)
        extra.append(o)
        return o

    if "site" in GROUPS:
        place("RebarStarters_Capped", -1.4, 0.0, 0.4, 30)
        place("RebarStarters_Bare", -0.2, 0.0, 0.4, 30)
        place("ColumnStub_30x50", 9, 9, 0)
        stub_at(-1.4, 0.0, 30)
        stub_at(-0.2, 0.0, 30)
        place("BlueTarp_Tied", 2.0, 1.2, 2.3, 0)
        posts = [prop_post(2.0 - 1.24, 1.22, 2.42), prop_post(2.0 + 1.26, 1.22, 2.3), prop_post(2.0 - 1.1, 1.08, 0.8)]
        place("Wheelbarrow", 0.9, -1.2, 0, 30)
        show([by["RebarStarters_Capped"], by["RebarStarters_Bare"], by["BlueTarp_Tied"], by["Wheelbarrow"]]
             + extra)
        shot(cam, (0.4, -6.8, 2.6), (0.4, 0.2, 0.9), 30, os.path.join(PREVIEW, f"{SHEET}_site.png"))
        shot(cam, (-0.8, -2.6, 1.62), (-0.8, 0.0, 0.7), 32, os.path.join(PREVIEW, f"{SHEET}_site_trainee.png"))
        shot(cam, (-0.8, -2.7, 1.55), (-0.8, 0.0, 0.8), 35, os.path.join(PREVIEW, f"{SHEET}_rebar_close.png"))
        shot(cam, (2.6, -2.6, 1.6), (2.0, 1.2, 1.4), 30, os.path.join(PREVIEW, f"{SHEET}_tarp.png"))
        shot(cam, (1.9, -2.6, 1.3), (0.9, -1.2, 0.4), 35, os.path.join(PREVIEW, f"{SHEET}_wheelbarrow.png"))

    if "seagull" in GROUPS:
        place("Seagull_Flying", 0.0, 0.0, 0.9, -30)
        by["Seagull_Flying"].children[0].rotation_euler = (0, math.radians(-12), 0)
        by["Seagull_Flying"].children[1].rotation_euler = (0, math.radians(12), 0)
        place("Seagull_Standing", 0.75, 0.2, 0.0, -40)
        show(gulls)
        shot(cam, (0.9, -1.9, 1.15), (0.35, 0.1, 0.55), 35, os.path.join(PREVIEW, f"{SHEET}_seagull.png"))
        shot(cam, (0.3, -0.5, 3.2), (0.0, 0.0, 0.9), 35, os.path.join(PREVIEW, f"{SHEET}_seagull_above.png"))

    if "bedroom" in GROUPS:
        wood = bpy.data.materials.new("Wood")
        wood.use_nodes = True
        wood.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.36, 0.25, 0.16, 1)
        ground.data.materials[0] = wood
        nb = Builder()
        nb.box((0.75, 0.1, 0.25), (0.45, 0.38, 0.5), "chair_wood")
        stand = nb.to_object("Nightstand_preview")
        stand.data.materials.append(mat)
        extra.append(stand)
        place("BedroomChair_WithClothes", 0.0, 0.0, 0.0, 15)
        place("AlarmClock", 0.70, 0.08, 0.5, -10)
        place("Wristwatch", 0.86, -0.02, 0.5, 30)
        show(bedroom + [stand])
        shot(cam, (0.6, -2.2, 1.5), (0.35, 0.0, 0.55), 35, os.path.join(PREVIEW, f"{SHEET}_bedroom.png"))
        show([by["BedroomChair_WithClothes"]])
        shot(cam, (0.9, -1.25, 1.2), (0.0, 0.0, 0.6), 35, os.path.join(PREVIEW, f"{SHEET}_chair_close.png"))
        shot(cam, (-0.9, 1.3, 1.3), (0.0, 0.0, 0.6), 35, os.path.join(PREVIEW, f"{SHEET}_chair_back.png"))
        shot(cam, (-1.5, -0.1, 1.0), (0.0, 0.05, 0.6), 35, os.path.join(PREVIEW, f"{SHEET}_chair_left.png"))
        shot(cam, (1.5, 0.3, 1.0), (0.0, 0.05, 0.6), 35, os.path.join(PREVIEW, f"{SHEET}_chair_right.png"))


if __name__ == "__main__":  # bedroom_kit.py imports the builders without running this
    main()
