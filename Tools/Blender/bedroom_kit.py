# Builds the bedroom kit of the Working at Height film (the room the trainee wakes up in) in Blender, from code, and
# exports it as FBX for Unity: double bed with a thick draped duvet, nightstand, two-door wardrobe, interior door and its
# frame, window frame with an inside sill, two curtain panels and their rod, a rug, a pair of house slippers, a small
# framed picture and a ceiling lamp.
# Run: blender -b --factory-startup --python Tools/Blender/bedroom_kit.py -- <project root> [--sheet <prefix>]
#      [--only <name,...>]
# Output: Logs/blender/bedroom_staging/<Item>.fbx and BedroomPalette.png, preview renders Logs/blender/<sheet>_*.png
# (default prefix: bedroom_v4), and Rug.png (the rug has its own texture).
#
# Same scheme as scene_props.py, whose Builder and cloth helpers this script reuses: one mesh per item (a small
# hierarchy only where Unity needs a separate part), one shared palette material, faces coloured by pointing their UVs
# at the centre of an 8 px palette cell, palette alpha is smoothness. Units are metres; in Blender the front of an item
# is -Y and up is +Z; the FBX export turns that into Unity's +Z front and +Y up, and Blender +X becomes Unity -X.
# The curtains come from a headless cloth simulation, reduced afterwards, and carry the vertex colour "Wind" (red 0
# at the rail, 1 at the hem) for a subtle vertex-shader sway. The duvet is shaped directly (a draped, folded surface
# given a 6 cm rounded shell), which keeps its edges smooth. The rug is the one item with its own texture (Rug.png).
# Look: an ordinary warm Turkish apartment bedroom; matte materials, nothing shiny. Generic shapes, no brands.
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import scene_props as sp  # noqa: E402
from scene_props import Builder, cloth_grid, cloth_into, decimate_to, push_out, rot, shot, simulate, tri_count  # noqa: E402

ARGS = sp.ARGS
ROOT = sp.ROOT
OUT = os.path.join(ROOT, "Logs", "blender", "bedroom_staging")
SHEET = ARGS[ARGS.index("--sheet") + 1] if "--sheet" in ARGS else "bedroom_v4"
ONLY = ARGS[ARGS.index("--only") + 1].split(",") if "--only" in ARGS else None
PREVIEW = os.path.join(ROOT, "Logs", "blender")
os.makedirs(OUT, exist_ok=True)

CELL = 8
COLS, ROWS = 8, 4
PALETTE = {
    "walnut": ((0.36, 0.22, 0.13), 0.30),        # bed, nightstand
    "walnut_dark": ((0.24, 0.15, 0.09), 0.30),   # panel shadows, plinths
    "oak_light": ((0.66, 0.50, 0.33), 0.30),     # wardrobe laminate
    "oak_door": ((0.62, 0.46, 0.30), 0.30),      # interior door and frame laminate
    "metal_brushed": ((0.55, 0.53, 0.50), 0.40),  # handles, hinges, curtain rail
    "metal_dark": ((0.20, 0.19, 0.18), 0.35),    # keyholes, lamp cord
    "mattress": ((0.82, 0.80, 0.74), 0.08),
    "sheet": ((0.84, 0.81, 0.74), 0.06),         # fitted sheet, cream
    "pillow": ((0.86, 0.83, 0.76), 0.06),
    "duvet": ((0.70, 0.52, 0.42), 0.06),         # dusty terracotta duvet cover
    "curtain": ((0.78, 0.69, 0.54), 0.05),       # warm beige
    "pvc_white": ((0.88, 0.88, 0.85), 0.35),
    "seal": ((0.10, 0.10, 0.10), 0.30),
    "marble": ((0.78, 0.75, 0.70), 0.40),        # inside window sill
    "rug_red": ((0.45, 0.13, 0.10), 0.05),
    "rug_border": ((0.70, 0.55, 0.36), 0.05),
    "rug_dark": ((0.16, 0.10, 0.10), 0.05),
    "rug_blue": ((0.16, 0.22, 0.36), 0.05),
    "slipper": ((0.33, 0.26, 0.30), 0.05),       # worn felt, grey-plum
    "sole": ((0.12, 0.11, 0.10), 0.20),
    "frame_wood": ((0.27, 0.18, 0.11), 0.25),
    "art_sky": ((0.62, 0.70, 0.74), 0.10),
    "art_sea": ((0.20, 0.36, 0.48), 0.10),
    "art_land": ((0.52, 0.45, 0.30), 0.10),
    "shade": ((0.88, 0.82, 0.68), 0.05),         # fabric lamp shade
    "ceiling_white": ((0.90, 0.89, 0.86), 0.10),
    "bulb": ((0.98, 0.95, 0.85), 0.50),
    # Added in v2; kept last so the cells of the earlier entries do not move.
    "insole": ((0.58, 0.52, 0.50), 0.05),        # lighter felt insole
}
NAMES = list(PALETTE.keys())
assert len(NAMES) <= COLS * ROWS
# The shared Builder and cloth helpers look these up in scene_props at call time.
sp.PALETTE, sp.NAMES, sp.COLS, sp.ROWS, sp.OUT = PALETTE, NAMES, COLS, ROWS, OUT


def write_palette():
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("BedroomPalette", w, h, alpha=True)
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
    img.filepath_raw = os.path.join(OUT, "BedroomPalette.png")
    img.file_format = "PNG"
    img.save()
    return img


def delete_verts(b, pred, since=frozenset()):
    """Delete builder vertices (from mark `since`) whose position satisfies pred."""
    vs = [v for v in b.since(since) if pred(v.co)]
    bmesh.ops.delete(b.bm, geom=vs, context="VERTS")


def solidify_since(b, mark, thickness):
    """Give the faces built since mark a thickness (open shells such as a slipper upper or a lamp shade)."""
    vs = set(b.since(mark))
    faces = [f for f in b.bm.faces if all(v in vs for v in f.verts)]
    bmesh.ops.solidify(b.bm, geom=faces, thickness=thickness)


# ---------------------------------------------------------------- bed

BED_W, BED_L = 1.60, 2.00      # mattress
MAT_TOP = 0.55
MAT_BOTTOM = 0.30
FRAME_W, FRAME_L = 1.70, 2.10  # outer frame, headboard included
RAIL_TOP = 0.30

def pillow(b, centre, size, part="pillow", dent=0.0, rz=0.0, seed=0):
    """A soft pillow: a squared-off ellipsoid, thinner at the edges; dent pushes the top centre down (slept on)."""
    rng = random.Random(seed)
    a, bb, c = size[0] / 2, size[1] / 2, size[2] / 2
    m = b.mark()
    bmesh.ops.create_uvsphere(b.bm, u_segments=16, v_segments=10, radius=1.0)
    for v in b.since(m):
        sx, sy, sz = v.co
        x = a * math.copysign(abs(sx) ** 0.55, sx)
        y = bb * math.copysign(abs(sy) ** 0.55, sy)
        edge = max(abs(sx), abs(sy))
        z = c * sz * (1.0 - 0.55 * edge ** 3)
        if sz > 0 and dent:
            z -= dent * math.exp(-((x / a) ** 2 * 2.2 + (y / bb) ** 2 * 2.8))
        z += rng.uniform(-0.003, 0.003)
        v.co = Vector((x, y, z))
    vs = set(b.since(m))
    for f in b.bm.faces:
        if f.verts[0] in vs:
            f[b.part] = NAMES.index(part)
            f[b.fixed] = 0
    b.transform(m, Matrix.Translation(centre) @ rot("Z", rz))


def bed_frame(b):
    """
    Walnut bed frame 1.70 x 2.10: four legs, side rails and a foot rail with their tops at 0.30 (the mattress sits on
    slats at the rail top), and a panelled headboard 1.065 high. Front (foot) is -Y.
    """
    hw, hl = FRAME_W / 2, FRAME_L / 2
    for x in (-hw + 0.02, hw - 0.02):
        b.box((x, -0.02, RAIL_TOP - 0.08), (0.04, FRAME_L - 0.08, 0.16), "walnut", bevel=0.004)
    b.box((0, -hl + 0.025, RAIL_TOP - 0.10), (FRAME_W, 0.05, 0.20), "walnut", bevel=0.005)
    for x in (-hw + 0.03, hw - 0.03):
        b.box((x, -hl + 0.03, 0.07), (0.06, 0.06, 0.14), "walnut_dark")
    b.box((0, 0, MAT_BOTTOM - 0.005), (BED_W, BED_L, 0.01), "walnut_dark")          # slats seen as a board
    # Headboard: posts, a top cap and two recessed panels between rails.
    yh = hl - 0.025
    for x in (-hw + 0.03, hw - 0.03):
        b.box((x, yh, 0.53), (0.06, 0.05, 1.06), "walnut", bevel=0.004)
    b.box((0, yh, 1.045), (FRAME_W + 0.03, 0.065, 0.04), "walnut", bevel=0.006)
    b.box((0, yh, 0.975), (FRAME_W - 0.12, 0.05, 0.10), "walnut", bevel=0.003)
    b.box((0, yh, 0.40), (FRAME_W - 0.12, 0.05, 0.16), "walnut", bevel=0.003)
    b.box((0, yh, 0.70), (0.05, 0.05, 0.44), "walnut", bevel=0.003)
    for x in (-0.40, 0.40):
        b.box((x, yh + 0.008, 0.70), (0.74, 0.03, 0.44), "walnut_dark")


def mattress(b):
    b.box((0, 0, (MAT_BOTTOM + MAT_TOP) / 2), (BED_W, BED_L, MAT_TOP - MAT_BOTTOM), "sheet", bevel=0.035, segments=2)

DUVET_T = 0.06              # filled duvet thickness
DUV_X = 1.10                # duvet 220 wide (half width)
DUV_HEAD, DUV_FOOT = 0.44, -1.32   # its head edge just below the pillows; the foot hangs over the footboard
TOP_X = BED_W / 2 - 0.035   # where the flat mattress top ends (start of the 3.5 cm edge bevel)
TOP_FOOT = -BED_L / 2 + 0.035
ZM = MAT_TOP + DUVET_T / 2 + 0.003   # mid-surface of the duvet lying on the mattress
RHO_SIDE = 0.035 + DUVET_T / 2       # mid-surface radius round the mattress side edge
RHO_FOOT = 0.13                      # wider round the foot: the duvet clears the footboard
FOLD_A = Vector((0.02, DUV_HEAD))    # the thrown-back corner: fold line through this point,
FOLD_N = Vector((1.1, 0.98)).normalized()   # normal towards the folded (+X, head) corner
FOLD_R = 0.055                       # mid-surface radius of the soft roll at the fold


def smoothstep(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def drape_profile(e, rho, flare):
    """
    Cross-section of the duvet past the flat mattress top, by material distance e from where the top ends: a round
    turn of radius rho over the edge, then hanging, flaring out by flare(drop). Returns outward offset s, height z
    and the profile normal (ns, nz).
    """
    arc = rho * math.pi / 2
    if e <= arc:
        f = e / rho
        return rho * math.sin(f), ZM - rho + rho * math.cos(f), math.sin(f), math.cos(f)
    e2 = e - arc
    return rho + flare(e2), ZM - rho - e2, 1.0, 0.0


def duvet_fold(p):
    """Thrown-back corner, in the flat duvet: position on the bed plan, layer height above the lower layer, flap flag."""
    d = (p - FOLD_A).dot(FOLD_N)
    if d <= 0:
        return p, 0.0, False
    side = Vector((-FOLD_N.y, FOLD_N.x))
    q = p - FOLD_N * d
    r = FOLD_R * (1.0 + 0.18 * math.sin((q - FOLD_A).dot(side) * 3.0 + 0.5))
    # Where the fold line runs off the mattress top the roll flattens out into the hanging side.
    r *= 1.0 - 0.6 * smoothstep(TOP_X - 0.15, TOP_X + 0.15, q.x)
    if d <= math.pi * r:
        t = d / r
        return q + FOLD_N * (r * math.sin(t)), r * (1 - math.cos(t)), True
    e = d - math.pi * r
    xy = q - FOLD_N * e
    xy += side * 0.015 * math.sin(e * 7.0 + (q - FOLD_A).dot(side) * 4.0) * min(1.0, e / 0.2)
    # The free edge (the duvet's head edge) is not a straight line once thrown back.
    xy -= FOLD_N * 0.04 * math.sin((p - FOLD_A).dot(side) * 4.0 + 1.0) * min(1.0, e / 0.25)
    h = DUVET_T + 0.004 + (2 * r - DUVET_T - 0.004) * math.exp(-e / 0.07)
    return xy, h, True


def duvet_point(x, y, ridge):
    """Material point (x, y) of the flat duvet to its draped mid-surface position."""
    p, layer, flap = duvet_fold(Vector((x, y)))
    qx, qy = max(-TOP_X, min(TOP_X, p.x)), max(TOP_FOOT, p.y)
    vx, vy = p.x - qx, p.y - qy
    e = math.hypot(vx, vy)
    inside = min(TOP_X - abs(qx), qy - TOP_FOOT)
    z_r = ridge(qx, qy) * smoothstep(0.0, 0.15, inside)
    if e < 1e-7:
        return Vector((p.x, p.y, ZM + z_r + layer)), flap
    dx, dy = vx / e, vy / e
    w = math.atan2(abs(vy), abs(vx)) / (math.pi / 2)    # 0: over a side, 1: over the foot
    s1, z1, n1, m1 = drape_profile(e, RHO_SIDE, lambda h: 0.05 * smoothstep(0.06, 0.17, h))
    s2, z2, n2, m2 = drape_profile(e, RHO_FOOT, lambda h: 0.03 * smoothstep(0.0, 0.15, h))
    s, z = s1 * (1 - w) + s2 * w, z1 * (1 - w) + z2 * w
    ns, nz = n1 * (1 - w) + n2 * w, m1 * (1 - w) + m2 * w
    # Soft hanging folds: broad waves along the sides and the foot, and fuller folds where the corners gather.
    hang = smoothstep(0.08, 0.30, e)
    s += hang * (0.014 * math.sin(qy * 6.5 + 1.0) * (1 - w) + 0.014 * math.sin(qx * 7.0 + 2.0) * w)
    s += 0.035 * smoothstep(0.12, 0.40, e) * math.sin(3 * math.pi * w) * (vx != 0 and vy != 0)
    nl = math.hypot(ns, nz)
    pos = Vector((qx + dx * s, qy + dy * s, z + z_r)) + Vector((dx * ns, dy * ns, nz)) * (layer / nl)
    return pos, flap


def duvet_into(b):
    """
    Build the duvet into b: a mid-surface grid over the flat 220 x 176 duvet (denser where it turns over the mattress
    edges, and along the fold), placed by duvet_point, then a closed-looking shell DUVET_T thick with a rounded rim.
    The underside is kept only where it shows (the thrown-back flap); elsewhere it lies on the mattress or faces it.
    """
    rng = random.Random(5)
    waves = [(rng.uniform(0, 6.3), Vector((math.cos(t), math.sin(t))) * (2 * math.pi / rng.uniform(0.5, 0.8)))
             for t in (0.35, 1.3, 2.4)]

    def ridge(x, y):
        s = sum(math.sin(k.dot(Vector((x, y))) + ph) for ph, k in waves) / 3.0
        return 0.03 * (0.5 + 0.5 * s) ** 2 * (0.55 + 0.45 * smoothstep(-0.3, 0.1, x))   # flatter on the trainee's half

    def lines(lo, hi, step, extra):
        out = sorted(set([round(lo + (hi - lo) * i / round((hi - lo) / step), 4) for i in range(round((hi - lo) / step) + 1)]))
        extra = [v for v in extra if lo < v < hi]
        out = [v for v in out if v in (lo, hi) or all(abs(v - x) > step * 0.3 for x in extra)]
        return sorted(set(out + extra))

    arc_s, arc_f = RHO_SIDE * math.pi / 2, RHO_FOOT * math.pi / 2
    xs = lines(-DUV_X, DUV_X, 0.09, [s * (TOP_X + arc_s * k / 4) for s in (-1, 1) for k in range(5)])
    ys = lines(DUV_FOOT, DUV_HEAD, 0.09, [TOP_FOOT - arc_f * k / 4 for k in range(5)])
    bm = bmesh.new()
    grid = [[bm.verts.new((x, y, 0)) for x in xs] for y in ys]
    for i in range(len(ys) - 1):
        for j in range(len(xs) - 1):
            bm.faces.new([grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]])
    # Cuts parallel to the fold line so the roll and the settling flap are smooth.
    for c in [math.pi * FOLD_R * k / 6 for k in range(7)] + [math.pi * FOLD_R + 0.05, math.pi * FOLD_R + 0.12]:
        co = FOLD_A + FOLD_N * c
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=0.004,
                               plane_co=(co.x, co.y, 0), plane_no=(FOLD_N.x, FOLD_N.y, 0))
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    flap = {}
    for v in bm.verts:
        pos, fl = duvet_point(v.co.x, v.co.y, ridge)
        flap[v] = fl
        v.co = pos
    bm.normal_update()
    t = DUVET_T / 2
    top = {v: b.bm.verts.new(v.co + v.normal * t) for v in bm.verts}
    bot = {v: b.bm.verts.new(v.co - v.normal * t) for v in bm.verts}
    for f in bm.faces:
        b.face([top[v] for v in f.verts], "duvet", fixed=True)
        if any(flap[v] for v in f.verts):
            b.face([bot[v] for v in reversed(f.verts)], "duvet", fixed=True)
    # Rounded rim: a middle row pushed outwards (in the surface plane) between the two faces.
    out = {}
    edges = []
    for e in bm.edges:
        if not e.is_boundary:
            continue
        f = e.link_faces[0]
        loop = next(l for l in f.loops if l.edge == e)
        a_, b_ = loop.vert, loop.link_loop_next.vert
        edges.append((a_, b_))
        d = (b_.co - a_.co).normalized()
        for v in (a_, b_):
            out[v] = out.get(v, Vector()) + d.cross(v.normal)
    mid = {v: b.bm.verts.new(v.co + o.normalized() * t * 0.85) for v, o in out.items()}
    for a_, b_ in edges:
        b.face([top[b_], top[a_], mid[a_], mid[b_]], "duvet", fixed=True)
        b.face([mid[b_], mid[a_], bot[a_], bot[b_]], "duvet", fixed=True)
    bm.free()


def bed_double():
    """
    Double bed, mattress 160 x 200, walnut frame 170 x 210 with a 106 cm headboard. Two pillows; the left one (the
    partner's side, Blender +X / Unity -X) dented. A filled duvet 220 wide and 6 cm thick: thrown back diagonally from
    the partner's half in a soft roll, which shows the sheet and the dented pillow; on the trainee's half (Blender -X /
    Unity +X) it lies low. It hangs about 27 cm down the sides with soft folds at the foot corners and hangs over the
    foot rail. Origin: on the floor at the centre of the frame footprint; the foot end faces -Y (Unity +Z).
    """
    pil_y = BED_L / 2 - 0.27
    b = Builder()
    bed_frame(b)
    mattress(b)
    for c, dent, rz, seed in [((0.40, pil_y, MAT_TOP + 0.06), 0.06, 3, 1), ((-0.40, pil_y, MAT_TOP + 0.065), 0.015, -2, 2)]:
        pillow(b, c, (0.70, 0.46, 0.15), dent=dent, rz=rz, seed=seed)
    duvet_into(b)
    return b.to_object("Bed_Double", smooth_angle=60)


# ---------------------------------------------------------------- furniture

def knob(b, centre, part="metal_brushed"):
    m = b.mark()
    b.lathe([(0.008, 0.0), (0.008, 0.012), (0.016, 0.018), (0.014, 0.026), (0.0, 0.028)], part, sides=8,
            close=(True, False))
    b.transform(m, Matrix.Translation(centre) @ rot("X", 90))


def bar_handle(b, centre, length, vertical=True, part="metal_brushed"):
    """A bar handle on two stand-offs, sticking out towards -Y from the face at centre."""
    x, y, z = centre
    d = Vector((0, 0, length / 2)) if vertical else Vector((length / 2, 0, 0))
    c = Vector((x, y - 0.03, z))
    b.tube([c - d, c + d], 0.006, part, sides=6)
    for s in (-1, 1):
        p = c + d * s * 0.8
        b.tube([p, p + Vector((0, 0.03, 0))], 0.0045, part, sides=6, caps=False)


def nightstand():
    """
    Walnut nightstand 45 x 40, top at 54 cm: a drawer with a knob under the top, an open shelf below, short legs.
    Origin: on the floor at the centre of the footprint; front -Y.
    """
    b = Builder()
    w, d, h = 0.44, 0.39, 0.54
    b.box((0, 0, h - 0.0125), (w + 0.01, d + 0.01, 0.025), "walnut", bevel=0.004)
    for x in (-w / 2 + 0.009, w / 2 - 0.009):
        b.box((x, 0, 0.295), (0.018, d, 0.465), "walnut")
    b.box((0, d / 2 - 0.006, 0.295), (w - 0.036, 0.012, 0.465), "walnut_dark")
    b.box((0, 0, 0.071), (w - 0.036, d, 0.018), "walnut")
    b.box((0, 0, 0.36), (w - 0.036, d - 0.02, 0.016), "walnut")
    b.box((0, -d / 2 + 0.01, 0.435), (w - 0.044, 0.02, 0.15), "walnut", bevel=0.003)   # drawer front
    knob(b, (0, -d / 2, 0.435))
    for x in (-w / 2 + 0.03, w / 2 - 0.03):
        for y in (-d / 2 + 0.03, d / 2 - 0.03):
            b.box((x, y, 0.032), (0.035, 0.035, 0.064), "walnut_dark")
    return b.to_object("Nightstand", smooth_angle=30)


def panel_frame(b, x0, x1, z0, z1, y, rail, part, proud=0.008, side=-1):
    """Four proud rails round a panel on a face at depth y, facing -Y (side -1) or +Y (side 1)."""
    yc = y + side * proud / 2
    b.box(((x0 + x1) / 2, yc, z1 - rail / 2), (x1 - x0, proud, rail), part)
    b.box(((x0 + x1) / 2, yc, z0 + rail / 2), (x1 - x0, proud, rail), part)
    b.box((x0 + rail / 2, yc, (z0 + z1) / 2), (rail, proud, z1 - z0 - 2 * rail), part)
    b.box((x1 - rail / 2, yc, (z0 + z1) / 2), (rail, proud, z1 - z0 - 2 * rail), part)


def wardrobe():
    """
    Two-door wardrobe 140 x 60 x 200 in light oak laminate: panel doors (a tall upper and a short lower panel each),
    vertical bar handles at the meeting stiles, a recessed plinth and a small stepped top moulding.
    Origin: on the floor at the centre of the footprint; front -Y.
    """
    b = Builder()
    w, d = 1.40, 0.60
    b.box((0, 0.01, 1.015), (w - 0.02, d - 0.02, 1.85), "oak_light")
    b.box((0, 0.03, 0.045), (w - 0.06, d - 0.06, 0.09), "walnut_dark")    # plinth
    b.box((0, 0.0, 1.955), (w + 0.01, d + 0.01, 0.03), "oak_light", bevel=0.004)
    b.box((0, -0.0075, 1.985), (w, d + 0.015, 0.03), "oak_light", bevel=0.006)
    yf = -d / 2 + 0.01
    for s in (-1, 1):
        x0, x1 = (-w / 2 + 0.005, -0.0025) if s < 0 else (0.0025, w / 2 - 0.005)
        b.box(((x0 + x1) / 2, yf - 0.009, 1.015), (x1 - x0, 0.018, 1.84), "oak_light")
        panel_frame(b, x0, x1, 0.095, 1.935, yf - 0.018, 0.075, "oak_light")
        b.box(((x0 + x1) / 2, yf - 0.022, 0.62), (x1 - x0 - 0.15, 0.008, 0.06), "oak_light")
        xh = -0.05 if s < 0 else 0.05
        bar_handle(b, (xh, yf - 0.026, 1.05), 0.16)
    return b.to_object("Wardrobe_2Door", smooth_angle=30)


# ---------------------------------------------------------------- door, frame, window

DOOR_W, DOOR_H, DOOR_T = 0.84, 2.012, 0.04
OPEN_W, OPEN_H = 0.85, 2.025     # clear opening inside the lining (the wall opening is 0.90 x 2.05)
WALL_D = 0.10


def door_handle(b, x, z, side):
    """Long backplate with a keyhole and a lever pointing towards the hinge, on the face at side (-1: -Y, 1: +Y)."""
    y = side * (DOOR_T / 2 + 0.004)
    b.box((x, y, z - 0.04), (0.045, 0.008, 0.22), "metal_brushed", bevel=0.003)
    b.box((x, y + side * 0.0045, z - 0.11), (0.008, 0.002, 0.018), "metal_dark")
    p0 = Vector((x, y + side * 0.004, z))
    p1 = p0 + Vector((0, side * 0.05, 0))
    b.tube([p0, p1, p1 + Vector((-0.12, side * 0.006, 0))], 0.008, "metal_brushed", sides=6)


def door_interior():
    """
    Interior door leaf 84 x 201 x 4 in oak laminate, panelled on both faces (two panels), lever handles on long
    backplates on both faces, three hinges. Origin: the hinge axis at the bottom of the leaf (hinge edge at x = 0,
    the leaf runs to +X, centred on y = 0), so Unity can swing it about its local Y.
    """
    b = Builder()
    b.box((DOOR_W / 2, 0, DOOR_H / 2), (DOOR_W, DOOR_T, DOOR_H), "oak_door", bevel=0.003)
    for side in (-1, 1):
        y = side * DOOR_T / 2
        panel_frame(b, 0.0, DOOR_W, 0.0, DOOR_H, y, 0.11, "oak_door", proud=0.006, side=side)
        b.box((DOOR_W / 2, y + side * 0.003, 0.98), (DOOR_W - 0.2, 0.006, 0.16), "oak_door")
        door_handle(b, DOOR_W - 0.065, 1.0, side)
    for z in (0.22, 1.05, 1.80):
        b.tube([(0.0, -DOOR_T / 2 - 0.002, z - 0.06), (0.0, -DOOR_T / 2 - 0.002, z + 0.06)], 0.007,
               "metal_brushed", sides=6)
    return b.to_object("Door_Interior", smooth_angle=30)


def door_frame():
    """
    Door lining and architraves for a 90 x 205 cm wall opening in a 10 cm wall (clear opening 85 x 202.5 inside the
    2.5 cm lining): lining boards, a stop strip on the +Y side, and 7 cm architraves on both wall faces. Origin: on the
    floor at the centre of the opening, in the middle of the wall thickness (the wall faces are at y = -0.05 and +0.05).
    The leaf (Door_Interior) goes at x = -0.425, z = 0.008 with its hinge on the -X lining (Unity: local
    (+0.425, 0.008, 0)).
    """
    b = Builder()
    hw = OPEN_W / 2
    t = 0.025
    for x in (-hw - t / 2, hw + t / 2):
        b.box((x, 0, (OPEN_H + t) / 2), (t, WALL_D, OPEN_H + t), "oak_door")
    b.box((0, 0, OPEN_H + t / 2), (OPEN_W + 2 * t, WALL_D, t), "oak_door")
    s = 0.012
    for x in (-hw + s / 2, hw - s / 2):
        b.box((x, 0.026, OPEN_H / 2), (s, 0.012, OPEN_H), "oak_door")
    b.box((0, 0.026, OPEN_H - s / 2), (OPEN_W, 0.012, s), "oak_door")
    aw, at = 0.07, 0.012
    for side in (-1, 1):
        y = side * (WALL_D / 2 + at / 2)
        for x in (-hw - t - aw / 2 + 0.01, hw + t + aw / 2 - 0.01):
            b.box((x, y, (OPEN_H + t + aw - 0.01) / 2), (aw, at, OPEN_H + t + aw - 0.01), "oak_door", bevel=0.003)
        b.box((0, y, OPEN_H + t + aw / 2 - 0.01), (OPEN_W + 2 * t + 2 * aw - 0.02, at, aw), "oak_door", bevel=0.003)
    return b.to_object("DoorFrame", smooth_angle=30)


WIN_W, WIN_H = 1.60, 1.30
REVEAL = 0.02   # inner wall face to the room side of the window frame (the frame is 7 cm deep in a 10 cm wall)
MULL_X = -0.30  # the mullion: a 0.44 m opening sash on the -X side, a fixed 1.0 m pane on the +X side
SILL_IN = 0.14  # the sill reaches this far into the room from the inner wall face


def window_frame():
    """
    White PVC window for a 160 x 130 cm opening in a 10 cm wall: outer frame, an off-centre mullion (x = -0.30), a
    narrow side-hung sash with a lever handle on the -X side and a wide fixed pane on the +X side, grey seals, and a
    marble sill reaching 14 cm into the room. The glass is a child object "Glass" (two panes, full 0-1 UVs) for a
    transparent material in Unity. Origin: bottom centre of the opening, on the inner wall face; the room is -Y, the
    frame sits 2 to 9 cm into the wall; the sill top is at z = 0.
    """
    b = Builder()
    hw = WIN_W / 2
    y0, depth = REVEAL, 0.07
    yc = y0 + depth / 2
    p = 0.06
    b.box((-hw + p / 2, yc, WIN_H / 2), (p, depth, WIN_H), "pvc_white")
    b.box((hw - p / 2, yc, WIN_H / 2), (p, depth, WIN_H), "pvc_white")
    b.box((0, yc, WIN_H - p / 2), (WIN_W - 2 * p, depth, p), "pvc_white")
    b.box((0, yc, 0.02 + p / 2), (WIN_W - 2 * p, depth, p), "pvc_white")
    b.box((MULL_X, yc, WIN_H / 2), (0.07, depth, WIN_H - 2 * p), "pvc_white")
    glass = []
    for s in (-1, 1):
        x0, x1 = (-hw + p, MULL_X - 0.035) if s < 0 else (MULL_X + 0.035, hw - p)
        z0, z1 = 0.02 + p, WIN_H - p
        q = 0.065
        ys = y0 - 0.006 + depth / 2
        b.box(((x0 + x1) / 2, ys, z1 - q / 2), (x1 - x0, depth - 0.01, q), "pvc_white", bevel=0.004)
        b.box(((x0 + x1) / 2, ys, z0 + q / 2), (x1 - x0, depth - 0.01, q), "pvc_white", bevel=0.004)
        b.box((x0 + q / 2, ys, (z0 + z1) / 2), (q, depth - 0.01, z1 - z0 - 2 * q), "pvc_white", bevel=0.004)
        b.box((x1 - q / 2, ys, (z0 + z1) / 2), (q, depth - 0.01, z1 - z0 - 2 * q), "pvc_white", bevel=0.004)
        # Seal line round the glass.
        for zz in (z0 + q, z1 - q):
            b.box(((x0 + x1) / 2, ys - 0.004, zz), (x1 - x0 - 2 * q + 0.008, depth - 0.02, 0.006), "seal")
        for xx in (x0 + q, x1 - q):
            b.box((xx, ys - 0.004, (z0 + z1) / 2), (0.006, depth - 0.02, z1 - z0 - 2 * q), "seal")
        glass.append(((x0 + x1) / 2, ys, (z0 + z1) / 2, x1 - x0 - 2 * q, z1 - z0 - 2 * q))
        if s > 0:
            continue
        # Lever handle on the room side of the opening sash, next to the mullion.
        hx = x1 - q / 2
        base = Vector((hx, y0 - 0.003, WIN_H / 2 + 0.02))
        b.box(base + Vector((0, -0.006, 0)), (0.03, 0.012, 0.075), "pvc_white", bevel=0.004)
        b.tube([base + Vector((0, -0.012, 0)), base + Vector((0, -0.035, 0)), base + Vector((0, -0.04, -0.11))],
               0.008, "pvc_white", sides=6)
    # Marble sill from under the frame to 14 cm into the room, 4 cm wider than the opening on each side.
    b.box((0, (y0 - SILL_IN) / 2, -0.015), (WIN_W + 0.08, y0 + SILL_IN, 0.03), "marble", bevel=0.004)
    obj = b.to_object("WindowFrame", smooth_angle=30)
    gm = bpy.data.meshes.new("Glass")
    gv, gf, k = [], [], 0
    for (x, y, z, w, h) in glass:
        gv += [(x - w / 2, y, z - h / 2), (x + w / 2, y, z - h / 2), (x + w / 2, y, z + h / 2), (x - w / 2, y, z + h / 2)]
        gf.append((k, k + 1, k + 2, k + 3))
        k += 4
    gm.from_pydata(gv, [], gf)
    uv = gm.uv_layers.new(name="UVMap")
    for poly in gm.polygons:
        for loop, co in zip(poly.loop_indices, ((0, 0), (1, 0), (1, 1), (0, 1))):
            uv.data[loop].uv = co
    gm.update()
    go = bpy.data.objects.new("Glass", gm)
    bpy.context.scene.collection.objects.link(go)
    go.parent = obj
    return obj


# ---------------------------------------------------------------- curtains

ROD_LEN = 2.20          # 2.10 of curtain span plus the finials
CURT_H = 1.80           # fabric from 3 cm below the rod axis to the hem
CURT_TOP = -0.03
WALL_OFF = 0.07         # rod axis to the wall face; the folds stay within 0.02 to 0.12 of the wall
PLEAT_W = 0.105


def curtain_panel(name, width, seed):
    """
    One beige curtain panel `width` wide and 1.80 tall, with soft vertical pleats of uneven width and depth (deepening a
    little and drifting sideways towards the hem, which stays level), hanging from rings on the rod. The pleats start
    as a gather and settle in a short cloth simulation pinned at the rings. The whole fold depth stays within 0.10 (0.13
    with the rings). Wind vertex colour: 0 at the rings, 1 at the hem.
    Origin: on the rod axis above the middle of the panel (the rod is not part of it); the wall is 0.07 behind (+Y),
    the room is -Y; the fabric runs from z = -0.03 to z = -1.83.
    """
    rng = random.Random(seed)
    n = max(4, round(width / PLEAT_W))
    widths = [rng.uniform(0.8, 1.2) for _ in range(n)]
    edges = [0.0]
    for w_ in widths:
        edges.append(edges[-1] + w_ / sum(widths) * width)
    amps = [rng.uniform(0.022, 0.034) for _ in range(n)]
    drift = [rng.uniform(-0.025, 0.025) for _ in range(n + 1)]

    def place(x, y):
        u = x + width / 2
        k = max(0, min(n - 1, next((i for i in range(n) if u < edges[i + 1]), n - 1)))
        f = (u - edges[k]) / (edges[k + 1] - edges[k])
        h = -y / CURT_H
        depth = amps[k] * (1.0 + 0.45 * h)
        yy = depth * math.sin(2 * math.pi * f)
        dx = (drift[k] * (1 - f) + drift[k + 1] * f) * h ** 1.5 + x * 0.05 * h
        return (x + dx, yy, y + CURT_TOP)

    obj = cloth_grid(name + "Sim", 0.0125, (-width / 2, width / 2), (-CURT_H, 0.0), lambda x, y: True,
                     lambda x, y: "curtain", place, pin=lambda x, y: 1.0 if y > -0.001 else 0.0)
    simulate(obj, 40, pinned=True, mass=0.3, bending=4.0, wind=((0, -1.5, -1.0), (math.radians(-90), 0, 0), 4.0))
    decimate_to(obj, int(760 * width))
    b = Builder()
    cloth_into(b, obj, wind_fn=lambda p: max(0.0, min(1.0, (CURT_TOP - p.z) / CURT_H)))
    # Rings round the rod at the pleat edges.
    for e in edges:
        x = e - width / 2
        pts = [(x, 0.019 * math.cos(2 * math.pi * i / 8), -0.004 + 0.019 * math.sin(2 * math.pi * i / 8))
               for i in range(9)]
        b.tube(pts, 0.003, "metal_brushed", sides=3, caps=False)
    return b.to_object(name, smooth_angle=60)


def curtain_rod():
    """
    Curtain rod 2.20 long with finials, on two wall brackets. Origin: the middle of the rod axis; the wall face is
    0.07 behind it (+Y), the room is -Y. The curtain panels' origins lie on this axis.
    """
    b = Builder()
    hl = ROD_LEN / 2 - 0.045
    b.tube([(-hl, 0, 0), (hl, 0, 0)], 0.011, "metal_brushed", sides=8)
    for s in (-1, 1):
        m = b.mark()
        b.lathe([(0.012, 0.0), (0.02, 0.015), (0.016, 0.035), (0.0, 0.045)], "metal_brushed", sides=8,
                close=(True, False))
        b.transform(m, Matrix.Translation((s * hl, 0, 0)) @ rot("Y", 90 * s))
        x = s * (hl - 0.10)
        b.tube([(x, 0, 0), (x, WALL_OFF * 0.5, 0.0), (x, WALL_OFF, 0.0)], 0.008, "metal_brushed", sides=6)
        b.box((x, WALL_OFF - 0.004, 0.0), (0.05, 0.008, 0.07), "metal_brushed", bevel=0.003)
    return b.to_object("CurtainRod", smooth_angle=60)


# ---------------------------------------------------------------- rug, slippers, picture, lamp

RUG_HX, RUG_HY = 0.70, 1.00     # rug 140 x 200
RUG_TEX_W, RUG_TEX_H, RUG_TEX_ROWS = 512, 1024, 992   # the rug face uses rows 0..991; two swatches sit above it
RUG_V = RUG_TEX_ROWS / RUG_TEX_H
RUG_SWATCH_CREAM = (0.25, (RUG_TEX_ROWS + RUG_TEX_H) / 2 / RUG_TEX_H)   # fringe (centre of the strip above the face)
RUG_SWATCH_BACK = (0.75, RUG_SWATCH_CREAM[1])                               # underside and cut edge


def rug_texture():
    """
    Rug.png, 512 x 1024: an ordinary machine-made Turkish living-room rug drawn in metres over the 1.40 x 2.00 face
    (x across, y along): muted wine-red field with a small diagonal lattice and faint abrash, a lobed navy centre
    medallion with pendants, navy corner pieces, a dark border with a repeating rosette and vine, cream and red guard
    stripes. Pile noise on top. A cream swatch (fringe) and a dark swatch (underside) above the rug face.
    Alpha is smoothness (0.05), as in BedroomPalette.
    """
    import numpy as np
    w, h, hr = RUG_TEX_W, RUG_TEX_H, RUG_TEX_ROWS
    X = np.repeat(((np.arange(w) + 0.5) / w * 2 * RUG_HX - RUG_HX)[None, :], hr, 0)
    Y = np.repeat(((np.arange(hr) + 0.5) / hr * 2 * RUG_HY - RUG_HY)[:, None], w, 1)
    ax, ay = np.abs(X), np.abs(Y)
    col = {
        "red": (0.37, 0.085, 0.095), "red_dark": (0.26, 0.06, 0.07), "border": (0.15, 0.07, 0.08),
        "navy": (0.13, 0.15, 0.25), "cream": (0.74, 0.66, 0.52), "gold": (0.62, 0.47, 0.27),
        "teal": (0.19, 0.30, 0.33), "binding": (0.18, 0.06, 0.07),
    }
    img = np.zeros((hr, w, 3))

    def paint(mask, name):
        img[mask] = col[name]

    e = np.minimum(RUG_HX - ax, RUG_HY - ay)
    paint(e >= 0, "red")
    # Field lattice: small dark stars with a cream dot on a diagonal grid.
    u, v = (X + Y) / 0.10, (X - Y) / 0.10
    fu, fv = u - np.floor(u) - 0.5, v - np.floor(v) - 0.5
    star = np.abs(fu) + np.abs(fv) < 0.17
    paint(star, "red_dark")
    paint(np.hypot(fu, fv) < 0.05, "cream")
    # Corner pieces at the four field corners.
    fx, fy = RUG_HX - 0.175, RUG_HY - 0.175
    c = ((fx - ax) / 0.27) ** 1.4 + ((fy - ay) / 0.36) ** 1.4
    th = np.arctan2((fy - ay) / 0.36, (fx - ax) / 0.27)
    c = c * (1 + 0.07 * np.cos(10 * th))
    paint(c < 1.0, "cream")
    paint(c < 0.86, "navy")
    cu, cv = (X / 0.07), (Y / 0.07)
    small = (np.hypot(cu - np.round(cu), cv - np.round(cv)) < 0.16) & (c < 0.78)
    paint(small, "gold")
    # Centre medallion: lobed lozenge, navy with a cream outline, a red heart and a gold rosette; pendants above/below.
    m = (ax / 0.30) ** 1.35 + (ay / 0.47) ** 1.35
    th = np.arctan2(Y / 0.47, X / 0.30)
    m = m * (1 + 0.06 * np.cos(12 * th))
    for py in (0.56, -0.56):
        pd = ax / 0.075 + np.abs(Y - py) / 0.10
        paint(pd < 1.0, "cream")
        paint(pd < 0.8, "navy")
        paint(pd < 0.3, "gold")
    paint((ax < 0.012) & (ay > 0.44) & (ay < 0.48), "cream")
    paint(m < 1.0, "cream")
    paint(m < 0.90, "navy")
    flow = (np.hypot(cu - np.round(cu), cv - np.round(cv)) < 0.18) & (m < 0.84) & (m > 0.6)
    paint(flow, "cream")
    paint(m < 0.55, "cream")
    paint(m < 0.50, "red")
    r = np.hypot(X / 0.9, Y / 1.2)
    ang = np.arctan2(Y, X)
    paint(r < 0.085 * (0.7 + 0.3 * np.cos(8 * ang)), "gold")
    paint(r < 0.03, "navy")
    # Inner guard stripes.
    paint((e >= 0.150) & (e < 0.160), "cream")
    paint((e >= 0.160) & (e < 0.175), "red_dark")
    # Main border: dark ground, rosettes, small teal diamonds between them, a red vine.
    along = np.where(RUG_HX - ax < RUG_HY - ay, Y, X)
    across = e - 0.0925
    per = 0.115
    bu = np.mod(along, per) - per / 2
    bu2 = np.mod(along + per / 2, per) - per / 2
    band = (e >= 0.035) & (e < 0.150)
    paint(band, "border")
    vine = band & (np.abs(across - 0.028 * np.sin(along * 2 * np.pi / per)) < 0.004)
    paint(vine, "red")
    rr = np.hypot(bu, across)
    ra = np.arctan2(across, bu)
    paint(band & (rr < 0.042 * (0.72 + 0.28 * np.cos(8 * ra))), "gold")
    paint(band & (rr < 0.024), "red")
    paint(band & (rr < 0.009), "cream")
    dia = np.abs(bu2) + np.abs(across) * 1.3
    paint(band & (dia < 0.022), "teal")
    paint(band & (dia < 0.009), "cream")
    # Outer guards and binding.
    paint((e >= 0.020) & (e < 0.035), "red")
    dots = (e >= 0.020) & (e < 0.035) & (np.hypot(np.mod(along, 0.022) - 0.011, e - 0.0275) < 0.0035)
    paint(dots, "cream")
    paint((e >= 0.010) & (e < 0.020), "cream")
    paint(e < 0.010, "binding")
    # Abrash (slight colour bands along the weave) and pile noise.
    rng = np.random.default_rng(3)
    img *= (1.0 + 0.05 * np.sin(Y * 7.0 + 1.3) * np.sin(Y * 2.3))[..., None]
    img *= (1.0 + rng.normal(0, 0.035, (hr, w)))[..., None]
    img = np.clip(img, 0, 1)
    full = np.zeros((h, w, 4))
    full[..., 3] = 0.05
    full[:hr, :, :3] = img
    full[hr:, :w // 2, :3] = (0.80, 0.74, 0.62)
    full[hr:, w // 2:, :3] = (0.20, 0.11, 0.10)
    im = bpy.data.images.new("Rug", w, h, alpha=True)
    im.pixels.foreach_set(full.astype(np.float32).ravel())
    im.filepath_raw = os.path.join(OUT, "Rug.png")
    im.file_format = "PNG"
    im.save()
    return im


def rug():
    """
    Machine-made Turkish rug 140 x 200, 8 mm thick, textured by Rug.png (full 0-1 UVs over the face, its own material,
    not the palette); one corner curls up a little and the long edge next to it waves; a short cream fringe (thin
    strands, single-sided, facing up) on the two short ends. Origin: on the floor at the centre; the long side runs
    along Y.
    """
    hx, hy = RUG_HX, RUG_HY

    def lift(x, y):
        # Curl at the (+X, -Y) corner and a soft wave along the +X edge next to it.
        dc = math.hypot(hx - x, hy + y)
        z = 0.045 * max(0.0, 1.0 - dc / 0.30) ** 2
        z += 0.008 * max(0.0, (x - (hx - 0.12)) / 0.12) * max(0.0, math.sin((y + 1.0) * 7.0)) * (y < -0.2)
        return z

    def axis(h, step, fine_from):
        out = [round(-h + i * step, 4) for i in range(int(round((fine_from + h) / step)) + 1)]
        v = out[-1]
        while v < h - 1e-6:
            v = round(v + step / 2, 4)
            out.append(min(v, h))
        return out

    xs = axis(hx, 0.10, 0.40)
    ys = [-y for y in reversed(axis(hy, 0.10, 0.70))]
    verts, faces, uvs = [], [], []

    def vid(p):
        verts.append(p)
        return len(verts) - 1

    def add(f, uv, up=None):
        if up is not None:
            a, b_, c = (Vector(verts[i]) for i in f[:3])
            if (b_ - a).cross(c - a).dot(up) < 0:
                f, uv = list(reversed(f)), list(reversed(uv))
        faces.append(f)
        uvs.append(uv)

    top = [[vid((x, y, 0.008 + lift(x, y))) for x in xs] for y in ys]
    bot = [[vid((x, y, lift(x, y))) for x in xs] for y in ys]
    tuv = lambda x, y: ((x + hx) / (2 * hx), (y + hy) / (2 * hy) * RUG_V)
    for i in range(len(ys) - 1):
        for j in range(len(xs) - 1):
            q = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
            add([top[a][b_] for a, b_ in q], [tuv(xs[b_], ys[a]) for a, b_ in q])
            add([bot[a][b_] for a, b_ in reversed(q)], [RUG_SWATCH_BACK] * 4)
    ring = ([(0, j) for j in range(len(xs))] + [(i, len(xs) - 1) for i in range(1, len(ys))] +
            [(len(ys) - 1, j) for j in range(len(xs) - 2, -1, -1)] + [(i, 0) for i in range(len(ys) - 2, 0, -1)])
    for (i0, j0), (i1, j1) in zip(ring, ring[1:] + ring[:1]):
        mid = Vector(((xs[j0] + xs[j1]) / 2, (ys[i0] + ys[i1]) / 2, 0))
        add([bot[i0][j0], bot[i1][j1], top[i1][j1], top[i0][j0]], [RUG_SWATCH_BACK] * 4, up=mid)
    # Fringe: 56 strands per short end, 4.5-6 cm, lying on the floor (following the curl at the root).
    rng = random.Random(11)
    for s in (-1, 1):
        y0 = s * hy
        for k in range(56):
            x = -hx + 0.012 + k * (2 * hx - 0.024) / 55
            ln = rng.uniform(0.045, 0.06)
            dx = rng.uniform(-0.008, 0.008)
            zr = 0.004 + lift(x, y0)
            wd = 0.0045
            p = [(x - wd, y0, zr), (x + wd, y0, zr), (x + dx + wd, y0 + s * ln, 0.0015 + lift(x, y0) * 0.3),
                 (x + dx - wd, y0 + s * ln, 0.0015 + lift(x, y0) * 0.3)]
            add([vid(c) for c in p], [RUG_SWATCH_CREAM] * 4, up=Vector((0, 0, 1)))
    mesh = bpy.data.meshes.new("Rug")
    mesh.from_pydata(verts, [], faces)
    uv = mesh.uv_layers.new(name="UVMap")
    for poly, fuv in zip(mesh.polygons, uvs):
        for loop, co in zip(poly.loop_indices, fuv):
            uv.data[loop].uv = co
    mesh.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    mesh.set_sharp_from_angle(angle=math.radians(40))
    obj = bpy.data.objects.new("Rug", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def foot_outline(v):
    """Map a unit-circle lathe point to a slipper outline: 27 cm long, blunt heel 7 cm, toe 10 cm wide (toe at +Y)."""
    u, w = v.co.x, v.co.y
    r = math.hypot(u, w)
    if r < 1e-6:
        return
    cu, cw = u / r, w / r
    x = math.copysign(abs(cu) ** 0.7, cu) * r
    y = math.copysign(abs(cw) ** 0.85, cw) * r
    v.co.x = x * (0.036 + 0.014 * (y + 1.0))
    v.co.y = y * 0.135


def slipper(b, worn_seed):
    """
    One open-back house slipper (EU 42), built along +Y (toe at +Y) with its heel at y = -0.13: a rounded sole with a
    felt insole, and a soft, puffy closed-toe upper that stops at the instep, leaving the back half open.
    """
    rng = random.Random(worn_seed)
    m = b.mark()
    b.lathe([(0.0, 0.0), (0.97, 0.0), (1.0, 0.006), (1.0, 0.014), (0.97, 0.02), (0.0, 0.02)], "sole", sides=20,
            part_fn=lambda i, k: "insole" if i >= 3 else "sole")   # lighter felt insole and its rounded rim on top
    for v in b.since(m):
        foot_outline(v)
    # Upper: a puffy dome over the front of the unit foot disc, cut by a smooth curve at the instep (further forward at
    # the sides), built as a grid so the opening edge is clean.
    m2 = b.mark()
    nx, ny = 14, 7
    grid = []
    for i in range(nx + 1):
        x = -1.0 + 2.0 * i / nx
        y_top = math.sqrt(max(0.0, 1.0 - x * x))
        y_cut = min(y_top, 0.12 + 0.30 * x * x)
        col = []
        for j in range(ny + 1):
            y = y_cut + (y_top - y_cut) * (j / ny) ** 0.8
            r = min(1.0, math.hypot(x, y))
            h = (1.0 - r * r) ** 0.45
            puff = 1.0 + 0.05 * math.sin(math.pi * min(1.0, h * 1.4))
            v = b.bm.verts.new((x * puff * 1.04, y * puff * 1.04, 0.0))
            foot_outline(v)
            v.co.z = 0.018 + h * 0.056 * (1.0 - 0.08 * rng.random())
            col.append(v)
        grid.append(col)
    for i in range(nx):
        for j in range(ny):
            b.face([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], "slipper")
    bmesh.ops.remove_doubles(b.bm, verts=b.since(m2), dist=0.0005)
    solidify_since(b, m2, 0.010)
    return m


def slippers_pair():
    """
    A worn pair of house slippers, felt uppers on dark soles; the right one turned out a little and set forward.
    Origin: on the floor between them; toes towards -Y.
    """
    b = Builder()
    for s, (dx, dy, rz, seed) in ((-1, (-0.065, 0.0, 8, 1)), (1, (0.075, -0.05, -22, 2))):
        m = slipper(b, seed)
        b.transform(m, Matrix.Translation((dx, dy, 0)) @ rot("Z", 180 + rz))
    return b.to_object("Slippers_Pair", smooth_angle=75)


def framed_picture():
    """
    Small framed picture 40 x 30 cm (a simple sea and hills landscape in three colour bands). Origin: back centre,
    on the wall; front -Y.
    """
    b = Builder()
    w, h, f, d = 0.40, 0.30, 0.03, 0.025
    for z, hh in ((h / 2 - f / 2, f), (-h / 2 + f / 2, f)):
        b.box((0, -d / 2, z), (w, d, hh), "frame_wood", bevel=0.003)
    for x in (-w / 2 + f / 2, w / 2 - f / 2):
        b.box((x, -d / 2, 0), (f, d, h - 2 * f), "frame_wood", bevel=0.003)
    iw, ih = w - 2 * f, h - 2 * f
    bands = [(-ih / 2, -ih / 2 + ih * 0.28, "art_land"), (-ih / 2 + ih * 0.28, -ih / 2 + ih * 0.5, "art_sea"),
             (-ih / 2 + ih * 0.5, ih / 2, "art_sky")]
    for z0, z1, part in bands:
        vs = [b.bm.verts.new(p) for p in ((-iw / 2, -0.008, z0), (iw / 2, -0.008, z0), (iw / 2, -0.008, z1),
                                          (-iw / 2, -0.008, z1))]
        b.face(vs, part, fixed=True)
    # A low hill line on the land band.
    vs = [b.bm.verts.new(p) for p in ((-iw / 2, -0.0085, -ih / 2 + ih * 0.28), (iw * 0.1, -0.0085, -ih / 2 + ih * 0.28),
                                      (-iw * 0.15, -0.0085, -ih / 2 + ih * 0.42))]
    b.face(vs, "art_land", fixed=True)
    b.box((0, -0.003, 0), (w - 0.02, 0.006, h - 0.02), "frame_wood")
    return b.to_object("FramedPicture", smooth_angle=30)


def ceiling_lamp():
    """
    Pendant ceiling lamp: round canopy, a 45 cm cord and a 36 cm fabric drum shade with a bulb inside.
    Origin: on the ceiling at the canopy centre; it hangs towards -Z.
    """
    b = Builder()
    b.lathe([(0.0, -0.03), (0.05, -0.03), (0.055, -0.01), (0.055, 0.0)], "ceiling_white", sides=12,
            close=(False, True))
    b.tube([(0, 0, -0.03), (0, 0, -0.48)], 0.0035, "metal_dark", sides=4, caps=False)
    m = b.mark()
    b.lathe([(0.18, -0.70), (0.18, -0.48)], "shade", sides=16, close=(False, False))
    solidify_since(b, m, 0.004)
    for z in (-0.48, -0.70):
        b.tube([(0.18 * math.cos(a), 0.18 * math.sin(a), z) for a in [2 * math.pi * i / 4 for i in (0, 2)]],
               0.002, "metal_dark", sides=3, caps=False)
    b.lathe([(0.0, -0.60), (0.03, -0.575), (0.02, -0.535), (0.012, -0.51), (0.0, -0.50)], "bulb", sides=8,
            close=(False, False))
    return b.to_object("CeilingLamp", smooth_angle=40)


# ---------------------------------------------------------------- export and previews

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
    d = obj.dimensions
    print(f"[Bedroom] {obj.name}: {tris} triangles{' (' + kids + ')' if kids else ''}, "
          f"size {d.x:.3f} x {d.y:.3f} x {d.z:.3f} m -> {path}")
    return tris


def palette_material(img, name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


def plain_material(name, col, rough=0.8, alpha=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Roughness"].default_value = rough
    if alpha is not None:
        p.inputs["Alpha"].default_value = alpha
        if hasattr(m, "surface_render_method"):
            m.surface_render_method = "BLENDED"
    return m


def preview_box(name, centre, size, mat, holes=()):
    b = Builder()
    b.box(centre, size, "ceiling_white")
    o = b.to_object(name)
    o.data.materials.append(mat)
    return o


def setup_render():
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 24
    world = bpy.data.worlds.new("Morning")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.62, 0.66, 0.72, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    scene.world = world
    scene.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in
                                                            scene.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    return co


def import_prop(name, palette_path):
    """Bring one of the scene props (chair, alarm clock) from props_staging into the room preview."""
    path = os.path.join(ROOT, "Logs", "blender", "props_staging", name + ".fbx")
    if not os.path.exists(path):
        return None
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path, axis_forward="-Z", axis_up="Y")
    new = [o for o in bpy.data.objects if o not in before]
    img = bpy.data.images.load(palette_path, check_existing=True)
    mat = palette_material(img, "PropsPalettePreview")
    for o in new:
        if o.type == "MESH":
            o.data.materials.clear()
            o.data.materials.append(mat)
    root = [o for o in new if o.parent is None][0]
    return root


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    img = write_palette()
    rug_img = rug_texture()
    builders = [("Bed_Double", bed_double), ("Nightstand", nightstand), ("Wardrobe_2Door", wardrobe),
                ("Door_Interior", door_interior), ("DoorFrame", door_frame), ("WindowFrame", window_frame),
                ("CurtainPanel_Left", lambda: curtain_panel("CurtainPanel_Left", 1.05, 7)),
                ("CurtainPanel_Right", lambda: curtain_panel("CurtainPanel_Right", 0.85, 8)),
                ("CurtainRod", curtain_rod), ("Rug", rug), ("Slippers_Pair", slippers_pair),
                ("FramedPicture", framed_picture), ("CeilingLamp", ceiling_lamp)]
    items = {}
    total = 0
    for name, fn in builders:
        if ONLY and name not in ONLY:
            continue
        o = fn()
        items[name] = o
        total += export(o)
    print(f"[Bedroom] Kit: {total} triangles (out: {OUT}).")

    mat = palette_material(img, "BedroomPreview")
    glass = plain_material("GlassPreview", (0.75, 0.82, 0.88), rough=0.05, alpha=0.15)
    rug_mat = palette_material(rug_img, "RugPreview")
    rug_mat.node_tree.nodes["Image Texture"].interpolation = "Linear"
    for o in items.values():
        o.data.materials.append(rug_mat if o.name == "Rug" else mat)
        for c in o.children:
            c.data.materials.append(glass)
    cam = setup_render()
    scene = bpy.context.scene

    # Item previews on a plain floor in front of a plain wall.
    wall_mat = plain_material("WallPreview", (0.80, 0.76, 0.68))
    floor_mat = plain_material("FloorPreview", (0.42, 0.30, 0.20), rough=0.6)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 2.5
    sun.angle = math.radians(20)
    sun_o = bpy.data.objects.new("Sun", sun)
    sun_o.rotation_euler = (math.radians(50), 0, math.radians(-30))
    scene.collection.objects.link(sun_o)
    stage = [preview_box("Floor", (0, 0, -0.01), (12, 12, 0.02), floor_mat),
             preview_box("BackWall", (0, 3.0, 1.5), (12, 0.1, 3), wall_mat)]

    def show(objs):
        keep = set()
        for o in objs:
            keep |= {o} | set(o.children)
        for o in scene.objects:
            if o.type == "MESH":
                o.hide_render = o not in keep

    def at(name, loc, rz=0.0):
        o = items.get(name)
        if o:
            o.matrix_world = Matrix.Translation(loc) @ rot("Z", rz)
        return o

    def items_of(*names):
        return [items[n] for n in names if n in items]

    if not ONLY:
        at("Bed_Double", (0, 0.5, 0))
        show(items_of("Bed_Double") + stage)
        shot(cam, (2.6, -2.4, 2.0), (0, 0.4, 0.5), 32, os.path.join(PREVIEW, f"{SHEET}_bed.png"))
        shot(cam, (0.0, -0.6, 3.6), (0, 0.5, 0.5), 30, os.path.join(PREVIEW, f"{SHEET}_bed_top.png"))
        shot(cam, (-2.4, -1.8, 1.4), (0, 0.8, 0.6), 32, os.path.join(PREVIEW, f"{SHEET}_bed_trainee_side.png"))
        at("Nightstand", (-1.2, 0.5, 0))
        at("Wardrobe_2Door", (0.2, 0.5, 0))
        show(items_of("Nightstand", "Wardrobe_2Door") + stage)
        shot(cam, (-1.2, -3.2, 1.5), (-0.4, 0.5, 0.8), 32, os.path.join(PREVIEW, f"{SHEET}_furniture.png"))
        at("DoorFrame", (0, 0.5, 0))
        door = items.get("Door_Interior")
        if door:
            door.matrix_world = Matrix.Translation((-OPEN_W / 2, 0.5, 0.008)) @ rot("Z", -30)
        show(items_of("DoorFrame", "Door_Interior") + stage)
        shot(cam, (1.4, -3.0, 1.4), (0, 0.5, 1.0), 32, os.path.join(PREVIEW, f"{SHEET}_door.png"))
        # Window with its sill at 0.70 (the hems rest just on it), rod at 2.53, the curtain gap 0.25 right of the
        # window centre.
        at("WindowFrame", (0, 0.5, 0.70))
        at("CurtainPanel_Left", (-0.375, 0.5 - WALL_OFF, 2.53))
        at("CurtainPanel_Right", (0.775, 0.5 - WALL_OFF, 2.53))
        at("CurtainRod", (0.15, 0.5 - WALL_OFF, 2.53))
        show(items_of("WindowFrame", "CurtainPanel_Left", "CurtainPanel_Right", "CurtainRod") + stage)
        shot(cam, (0.9, -3.2, 1.6), (0.1, 0.5, 1.6), 32, os.path.join(PREVIEW, f"{SHEET}_window_curtains.png"))
        shot(cam, (0.7, -0.7, 1.0), (0.5, 0.45, 0.9), 30, os.path.join(PREVIEW, f"{SHEET}_curtain_close.png"))
        at("Rug", (0, 0.5, 0), 90)
        at("Slippers_Pair", (0.3, 0.1, 0.008))
        at("FramedPicture", (-0.8, 0.5, 0.75))
        at("CeilingLamp", (0.9, 0.5, 1.6))
        show(items_of("Rug", "Slippers_Pair", "FramedPicture", "CeilingLamp") + stage)
        shot(cam, (0.6, -2.2, 1.7), (0.1, 0.4, 0.4), 32, os.path.join(PREVIEW, f"{SHEET}_small.png"))
        shot(cam, (0.5, -0.35, 0.55), (0.3, 0.1, 0.03), 35, os.path.join(PREVIEW, f"{SHEET}_slippers.png"))
        show(items_of("Rug") + stage)
        shot(cam, (0.0, 0.5, 3.3), (0.0, 0.5, 0.0), 32, os.path.join(PREVIEW, f"{SHEET}_rug_top.png"))
        shot(cam, (1.75, 0.15, 0.7), (0.85, 1.0, 0.0), 30, os.path.join(PREVIEW, f"{SHEET}_rug_close.png"))

        # Assembled room (4.2 x 4.6 x 2.7, 10 cm walls): bed head to the +Y wall, window and curtains on the foot wall,
        # the door on the trainee's (-X) wall near the foot, the wardrobe on the partner's (+X) wall.
        for o in stage:
            o.hide_render = True
        RX, RY, RH = 2.1, 2.3, 2.7
        room_mat = plain_material("RoomWall", (0.80, 0.75, 0.66))
        ceil_mat = plain_material("RoomCeiling", (0.88, 0.87, 0.84))
        lam_mat = plain_material("Laminate", (0.45, 0.32, 0.21), rough=0.55)
        room = [preview_box("RFloor", (0, 0, -0.01), (2 * RX, 2 * RY, 0.02), lam_mat),
                preview_box("RCeil", (0, 0, RH + 0.01), (2 * RX, 2 * RY, 0.02), ceil_mat),
                preview_box("RHead", (0, RY + 0.05, RH / 2), (2 * RX, 0.10, RH), room_mat),
                preview_box("RRight", (RX + 0.05, 0, RH / 2), (0.10, 2 * RY, RH), room_mat)]
        wz0, wz1, ww = 0.70, 0.70 + WIN_H, WIN_W
        room += [preview_box("RFootL", (-(RX + ww / 2) / 2, -RY - 0.05, RH / 2), (RX - ww / 2, 0.10, RH), room_mat),
                 preview_box("RFootR", ((RX + ww / 2) / 2, -RY - 0.05, RH / 2), (RX - ww / 2, 0.10, RH), room_mat),
                 preview_box("RFootB", (0, -RY - 0.05, wz0 / 2), (ww, 0.10, wz0), room_mat),
                 preview_box("RFootT", (0, -RY - 0.05, (wz1 + RH) / 2), (ww, 0.10, RH - wz1), room_mat)]
        dy, dw, dh = -1.5, 0.90, 2.05
        room += [preview_box("RLeftA", (-RX - 0.05, (dy + dw / 2 + RY) / 2, RH / 2), (0.10, RY - dy - dw / 2, RH), room_mat),
                 preview_box("RLeftB", (-RX - 0.05, (dy - dw / 2 - RY) / 2, RH / 2), (0.10, RY + dy - dw / 2, RH), room_mat),
                 preview_box("RLeftT", (-RX - 0.05, dy, (dh + RH) / 2), (0.10, dw, RH - dh), room_mat)]
        bed_y = RY - FRAME_L / 2 - 0.01
        at("Bed_Double", (0, bed_y, 0))
        at("Nightstand", (-1.11, RY - 0.21, 0))
        stand2 = items["Nightstand"].copy()
        scene.collection.objects.link(stand2)
        stand2.matrix_world = Matrix.Translation((1.11, RY - 0.21, 0))
        at("Wardrobe_2Door", (RX - 0.31, -0.7, 0), -90)
        fm = Matrix.Translation((-RX - 0.05, dy, 0)) @ rot("Z", 90)
        items["DoorFrame"].matrix_world = fm
        items["Door_Interior"].matrix_world = fm @ Matrix.Translation((-OPEN_W / 2, 0, 0.008)) @ rot("Z", -30)
        at("WindowFrame", (0, -RY, wz0), 180)
        # Seen from the bed the gap is 0.25 right of the window centre (world -X here, the room looks -Y).
        at("CurtainPanel_Left", (0.375, -RY + WALL_OFF, 2.53), 180)
        at("CurtainPanel_Right", (-0.775, -RY + WALL_OFF, 2.53), 180)
        at("CurtainRod", (-0.15, -RY + WALL_OFF, 2.53), 180)
        at("Rug", (0, -0.45, 0), 90)
        at("Slippers_Pair", (-1.08, 0.75, 0.0), -70)
        at("FramedPicture", (RX, 1.0, 1.45), -90)
        at("CeilingLamp", (0, 0.0, RH))
        extra = [stand2]
        props_pal = os.path.join(ROOT, "Logs", "blender", "props_staging", "ScenePropsPalette.png")
        chair = import_prop("BedroomChair_WithClothes", props_pal)
        if chair:
            chair.matrix_world = Matrix.Translation((1.25, -1.6, 0)) @ rot("Z", 200)
            extra.append(chair)
        clock = import_prop("AlarmClock", props_pal)
        if clock:
            clock.matrix_world = Matrix.Translation((-1.08, RY - 0.25, 0.54)) @ rot("Z", 160)
            extra.append(clock)
        show(list(items.values()) + room + extra)
        sun_o.rotation_euler = (math.radians(-62), 0, math.radians(10))   # morning light in through the window
        sun.energy = 3.0
        fill = bpy.data.lights.new("Fill", "AREA")
        fill.energy = 120
        fill.size = 1.6
        fo = bpy.data.objects.new("Fill", fill)
        fo.location = (0, -0.3, RH - 0.05)
        scene.collection.objects.link(fo)
        eye = Vector((-0.40, bed_y + BED_L / 2 - 0.27, MAT_TOP + 0.75))
        shot(cam, eye, eye + Vector((0.05, -0.55, 1.0)), 18, os.path.join(PREVIEW, f"{SHEET}_room_up.png"))
        shot(cam, eye, (-0.2, -RY, 1.35), 18, os.path.join(PREVIEW, f"{SHEET}_room_ahead.png"))
        shot(cam, (0.3, -RY + 0.4, 2.1), (-0.1, 0.9, 0.5), 18, os.path.join(PREVIEW, f"{SHEET}_room_overview.png"))


if __name__ == "__main__":
    main()
