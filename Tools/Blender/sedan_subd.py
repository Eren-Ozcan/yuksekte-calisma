# sedan_subd.py - v10 high-poly sedan body (phase 1: shape review only).
#
# A clean quad cage with Mirror + Subdivision Surface modifiers, rebuilt from scratch on every run, so it is
# reproducible headless:
#   blender -b --factory-startup --python Tools/Blender/sedan_subd.py -- [--render] [--out Logs/blender/v10]
# In a live Blender: exec(open(path).read()) then call build() / render_review().
#
# Units are metres; front (nose) is -Y, up is +Z; origin on the ground under the middle of the car (same convention
# as vehicles_v9.py). Only the right half (+X) of the body cage is modelled; the Mirror modifier makes the left half.
#
# Cage topology ("box" layout, as game cars are usually built):
#   - TOP GRID: columns run along the car (bonnet leading edge -> deck lip), rows run across from the shoulder edge
#     (r0) to the centre line (r6). The greenhouse is part of this grid: in the cabin columns rows r1..r3 climb from
#     the belt to the roof rail, so the side glass, A/C pillars, windscreen and backlight follow cage edges.
#   - BAND: a strip that runs round the car in plan (nose centre -> side -> tail centre) and hangs from the top
#     grid's outer boundary down to the sill. Its upper rows carry the shoulder crease, the lamps and the grille band;
#     the wheel arches are notches cut into its lower rows, re-mapped onto circles and given an inward lip.
# Lamps, grille, intake and glass are inset regions of the same cage, so their outlines stay crisp under subdivision;
# glass is then split into its own object.

import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector

# ---------------------------------------------------------------- targets
LENGTH = 4.50
HALF_W = 0.89            # body half width (1.78 m)
ROOF_Z = 1.48
YA_F, YA_R = -1.40, 1.30  # axle positions (wheelbase 2.70, front overhang 0.85, rear 0.95)
TYRE_R = 0.316           # 205/50 R17 -> 0.632 m outer diameter
RIM_R = 0.216
TRACK = 1.54
ARCH_R = 0.352           # wheel-arch opening radius in the cage (lip rolls it in ~5 mm)
ARCH_ZC = TYRE_R

# ---------------------------------------------------------------- top grid columns
# (y at the side rows, y at the centre line, centre-line z, kind, data)
#   panel data: (crown, r0 half width)
#   gh data: ((x2, z2), (x3, z3), belt override or None)
COLS = [
    (-1.960, -2.100, 0.772, "panel", (0.040, 0.825)),   # 0 bonnet leading edge
    (-1.820, -1.920, 0.835, "panel", (0.040, 0.835)),   # 1 front arch, front
    (-1.610, -1.740, 0.880, "panel", (0.038, 0.838)),   # 2
    (-1.400, -1.550, 0.913, "panel", (0.034, 0.840)),   # 3 front axle
    (-1.190, -1.380, 0.938, "panel", (0.030, 0.840)),   # 4
    (-1.060, -1.190, 0.962, "gh", ((0.790, 0.962), (0.732, 0.950), None)),   # 5 A-pillar base / windscreen base
    (-0.620, -0.680, 1.222, "gh", ((0.748, 1.178), (0.692, 1.192), None)),   # 6 windscreen middle
    (-0.240, -0.230, 1.444, "gh", ((0.672, 1.388), (0.580, 1.422), None)),   # 7 header
    (0.040, 0.040, 1.470, "gh", ((0.666, 1.412), (0.572, 1.440), None)),     # 8 B-pillar front
    (0.160, 0.160, 1.478, "gh", ((0.666, 1.418), (0.571, 1.445), None)),     # 9 B-pillar rear
    (0.450, 0.450, 1.475, "gh", ((0.670, 1.414), (0.574, 1.440), None)),     # 10
    (0.720, 0.760, 1.440, "gh", ((0.682, 1.390), (0.576, 1.412), None)),     # 11 roof rear / backlight top
    (0.880, 0.980, 1.360, "gh", ((0.720, 1.338), (0.604, 1.350), None)),     # 12 rear arch, front
    (1.090, 1.190, 1.262, "gh", ((0.766, 1.222), (0.645, 1.250), None)),     # 13
    (1.300, 1.400, 1.172, "gh", ((0.788, 1.120), (0.690, 1.162), None)),     # 14 rear axle, DLO tip
    (1.510, 1.580, 1.090, "gh", ((0.746, 1.080), (0.686, 1.088), 1.030)),    # 15 backlight base
    (1.720, 1.780, 1.096, "panel", (0.040, 0.838)),     # 16 rear arch, back
    (1.920, 1.980, 1.098, "panel", (0.042, 0.828)),     # 17 deck
    (2.060, 2.160, 1.108, "panel", (0.044, 0.805)),     # 18 deck lip (rear edge)
]
NC = len(COLS)
NR = 7   # top rows r0 (shoulder edge) .. r6 (centre line)
PANEL_X = [1.0, None, None, None, 0.46, 0.24, 0.0]   # r1..r3 are offsets from r0 (below)
PANEL_DX = [0.0, 0.060, 0.130, 0.230]


def belt(y):
    t = min(max((y + 1.06) / 2.36, 0.0), 1.0)
    return 0.905 + 0.100 * t ** 1.15


def top_points(c):
    ys, yc, zc, kind, data = COLS[c]
    pts = []
    if kind == "panel":
        crown, w0 = data
        xs = [w0 - PANEL_DX[0], w0 - PANEL_DX[1], w0 - PANEL_DX[2], w0 - PANEL_DX[3], 0.46, 0.24, 0.0]
        for i, x in enumerate(xs):
            f = (x / w0) ** 2
            z = zc - crown * f
            y = yc + (ys - yc) * f
            pts.append((x, y, z))
    else:
        (x2, z2), (x3, z3), b0 = data
        b = belt(ys) if b0 is None else b0
        y3 = ys + (yc - ys) * 0.35
        pts.append((0.832, ys, b))
        pts.append((0.788, ys, b + 0.025))
        pts.append((x2, ys, z2))
        pts.append((x3, y3, z3))
        for x in (0.46 * x3 / 0.62, 0.24 * x3 / 0.62, 0.0):
            f = (x / x3) ** 2
            pts.append((x, yc + (y3 - yc) * f, zc + (z3 - zc) * f))
    return pts


# ---------------------------------------------------------------- band rows
NB = 8   # band rows R0 (= top grid boundary) .. R7 (bottom edge)
SIDE_X = [None, 0.864, 0.870, 0.874, 0.870, 0.851, 0.826, 0.788]
SIDE_Z = [None, None, 0.786, 0.636, 0.492, 0.360, 0.262, 0.196]   # R1 follows the shoulder edge
FRONT_Y = [None, -2.150, -2.198, -2.236, -2.264, -2.258, -2.212, -2.124]
FRONT_Z = [None, 0.740, 0.628, 0.555, 0.465, 0.360, 0.285, 0.240]
FRONT_SX = [1.0, 1.0, 1.020, 1.035, 1.040, 1.035, 1.010, 0.980]
BOW_F = 0.26
# per (band row, top row of the front column) tweaks: lamp inner end slanted, lamp bottom sweeping up to the corner,
# lower grille a trapezoid (narrow top, wide bottom)
FRONT_DX = {(2, 4): 0.020, (3, 3): -0.025, (5, 3): 0.025, (4, 2): 0.010, (5, 2): 0.020}
FRONT_DZ = {(2, 4): 0.025, (2, 3): 0.010, (2, 1): -0.012, (2, 0): -0.020}
REAR_Y = [None, 2.180, 2.212, 2.246, 2.256, 2.248, 2.208, 2.124]
REAR_Z = [None, 1.062, 0.952, 0.852, 0.700, 0.500, 0.360, 0.270]
REAR_SX = [1.0, 1.0, 1.015, 1.030, 1.035, 1.030, 1.010, 0.980]
BOW_R = 0.20
REAR_DX = {(2, 4): 0.030, (3, 3): 0.045, (3, 4): 0.020}
REAR_DZ = {}


def side_taper(y):
    # plan: sides bow in a little towards the nose and the tail
    t = abs(y) / 2.25
    return 1.0 - 0.050 * max(0.0, (t - 0.50) / 0.50) ** 2


def side_row(y, tz, i):
    tp = side_taper(y)
    x = SIDE_X[i] * tp
    if i == 1:
        # character line: rises from the front wing to the tail lamp, independent of the shoulder edge
        z = min(tz - 0.035, 0.790 + 0.195 * (y + 1.82) / 3.77)
    elif i == 2:
        z = SIDE_Z[2] + 0.08 * max(0.0, min(1.0, (y - 1.72) / 0.40))   # rises into the tail lamp
    elif i == 4:
        z = 0.452 + 0.085 * min(1.0, max(0.0, (y + 1.0) / 2.0))        # lower door sculpt line, rising
    else:
        z = SIDE_Z[i]
    return (x, y, z)


# ---------------------------------------------------------------- build helpers
def ensure_material(name, color, rough=0.4, metal=0.0, coat=0.0, alpha=1.0, emit=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    for key in ("Coat Weight", "Clearcoat"):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = coat
            break
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        try:
            m.surface_render_method = "BLENDED"
        except Exception:
            pass
    m.diffuse_color = (*color, 1.0)
    return m


def materials():
    return {
        "paint": ensure_material("v10_paint", (0.55, 0.035, 0.03), rough=0.28, coat=1.0),
        "black": ensure_material("v10_black_gloss", (0.012, 0.012, 0.013), rough=0.25),
        "plastic": ensure_material("v10_black_plastic", (0.025, 0.025, 0.027), rough=0.65),
        "glass": ensure_material("v10_glass", (0.012, 0.014, 0.018), rough=0.03),
        "lamp": ensure_material("v10_lamp_lens", (0.05, 0.055, 0.065), rough=0.06),
        "lampcore": ensure_material("v10_lamp_core", (0.80, 0.82, 0.85), rough=0.18, metal=1.0),
        "tail": ensure_material("v10_tail_lens", (0.20, 0.008, 0.008), rough=0.08),
        "tailcore": ensure_material("v10_tail_core", (0.75, 0.03, 0.025), rough=0.20),
        "tyre": ensure_material("v10_tyre", (0.012, 0.012, 0.012), rough=0.9),
        "rim": ensure_material("v10_rim", (0.62, 0.63, 0.65), rough=0.30, metal=1.0),
        "well": ensure_material("v10_wheel_well", (0.01, 0.01, 0.01), rough=0.9),
        "shut": ensure_material("v10_shut_line", (0.04, 0.005, 0.005), rough=0.8),
    }


MAT_ORDER = ["paint", "black", "plastic", "glass", "lamp", "tail", "well", "lampcore", "tailcore"]


def build_body():
    bm = bmesh.new()
    crease = bm.edges.layers.float.get("crease_edge") or bm.edges.layers.float.new("crease_edge")

    # top grid vertices
    T = [[bm.verts.new(p) for p in top_points(c)] for c in range(NC)]

    # band columns: (top vertex, kind, param)
    bcols = []
    for r in range(NR - 1, -1, -1):              # nose centre -> front corner
        bcols.append((T[0][r], "front" if r > 0 else "fcorner", r))
    for c in range(1, NC - 1):                   # side
        bcols.append((T[c][0], "side", c))
    for r in range(0, NR):                       # rear corner -> tail centre
        bcols.append((T[NC - 1][r], "rcorner" if r == 0 else "rear", r))

    B = []   # B[k][i] band vertex (i = 0 is the top grid vertex)
    for tv, kind, p in bcols:
        x0, y0, z0 = tv.co
        col = [tv]
        for i in range(1, NB):
            if kind == "side":
                co = side_row(COLS[p][0], z0, i)
            elif kind in ("front", "fcorner"):
                u = x0 / 0.825
                fx = x0 * FRONT_SX[i]
                fy = FRONT_Y[i] + BOW_F * u * u
                fz = FRONT_Z[i] + FRONT_DZ.get((i, p), 0.0)
                fx += FRONT_DX.get((i, p), 0.0)
                if kind == "fcorner":
                    sx, sy, sz = side_row(COLS[1][0], T[1][0].co.z, i)
                    fx = 0.5 * (fx + sx)
                    fy = fy + 0.07
                    fz = 0.5 * (fz + sz)
                co = (fx, fy, fz)
            else:
                u = x0 / 0.805
                fx = x0 * REAR_SX[i]
                fy = REAR_Y[i] - BOW_R * u * u
                fz = REAR_Z[i] + REAR_DZ.get((i, p), 0.0)
                fx += REAR_DX.get((i, p), 0.0)
                if kind == "rcorner":
                    sx, sy, sz = side_row(COLS[NC - 2][0], T[NC - 2][0].co.z, i)
                    fx = 0.5 * (fx + sx)
                    fy = fy - 0.06
                    fz = 0.5 * (fz + sz)
                co = (fx, fy, fz)
            col.append(bm.verts.new(co))
        B.append(col)
    NK = len(B)
    side_k = {c: NR - 1 + c for c in range(0, NC)}   # band column index of top column c's shoulder vertex

    # faces
    tags = {}

    def quad(a, b, c, d, tag):
        f = bm.faces.new((a, b, c, d))
        tags[f] = tag
        return f

    for c in range(NC - 1):
        for r in range(NR - 1):
            quad(T[c][r], T[c + 1][r], T[c + 1][r + 1], T[c][r + 1], ("top", c, r))
    arch_cols = {}
    for ya in (YA_F, YA_R):
        cs = [c for c in range(NC) if abs(COLS[c][0] - ya) < 0.45]
        arch_cols[ya] = (min(cs), max(cs))
    skip = set()
    for ya, (ca, cb) in arch_cols.items():
        for c in range(ca, cb):
            for i in range(3, NB - 1):
                skip.add((side_k[c], i))
    for k in range(NK - 1):
        for i in range(NB - 1):
            if (k, i) in skip:
                continue
            quad(B[k][i], B[k][i + 1], B[k + 1][i + 1], B[k + 1][i], ("band", k, i))

    # ---- wheel arches: map the notch boundary onto a circle, ring the row above, roll a lip inward
    rings = []
    for ya, (ca, cb) in arch_cols.items():
        ka, kb = side_k[ca], side_k[cb]
        bnd = [B[ka][i] for i in range(NB - 1, 2, -1)]
        bnd += [B[k][3] for k in range(ka + 1, kb)]
        bnd += [B[kb][i] for i in range(3, NB)]
        alpha = math.asin((ARCH_ZC - SIDE_Z[NB - 1]) / ARCH_R)
        n = len(bnd) - 1
        angs = [math.pi + alpha - j * (math.pi + 2 * alpha) / n for j in range(n + 1)]
        for v, a in zip(bnd, angs):
            x = v.co.x + 0.022
            v.co = (x, ya + ARCH_R * math.cos(a), ARCH_ZC + ARCH_R * math.sin(a))
        # the row above becomes a concentric flare ring
        top_ring = [B[k][2] for k in range(ka, kb + 1)]
        top_angs = [angs[4]] + angs[5:5 + (kb - ka - 1)] + [angs[4 + (kb - ka)]]
        for v, a in zip(top_ring, top_angs):
            rr = ARCH_R + 0.115
            v.co = (v.co.x + 0.016, ya + rr * math.cos(a), ARCH_ZC + rr * math.sin(a))
        rings.append((ya, bnd))

    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    # lip: extrude the arch boundary inward twice
    for ya, bnd in rings:
        edges = [bm.edges.get((bnd[j], bnd[j + 1])) for j in range(len(bnd) - 1)]
        prev = bnd
        for dx, dr in ((-0.016, 0.010), (-0.220, 0.030)):
            res = bmesh.ops.extrude_edge_only(bm, edges=edges)
            newv = [e for e in res["geom"] if isinstance(e, bmesh.types.BMVert)]
            newe = [e for e in res["geom"] if isinstance(e, bmesh.types.BMEdge)]
            # map new verts to their source by proximity
            for v in newv:
                d = Vector((0, v.co.y - ya, v.co.z - ARCH_ZC))
                d.x = 0
                if d.length > 1e-6:
                    d.normalize()
                v.co = (v.co.x + dx, v.co.y + d.y * dr, max(SIDE_Z[NB - 1], v.co.z + d.z * dr))
            for f in res["geom"]:
                if isinstance(f, bmesh.types.BMFace):
                    tags[f] = ("well",)
            edges = [e for e in newe if all(vv in newv for vv in e.verts)]

    # creases: shoulder crease (band row 1 along the side), deck lip, bonnet leading edge
    def crease_path(verts, w):
        for a, b in zip(verts, verts[1:]):
            e = bm.edges.get((a, b))
            if e:
                e[crease] = max(e[crease], w)

    crease_path([B[k][1] for k in range(side_k[1], side_k[NC - 2] + 1)], 0.6)
    crease_path([T[c][1] for c in range(5, 15)], 0.8)          # belt (glass base)
    crease_path([T[c][2] for c in range(5, 15)], 0.8)          # roof rail (glass top)
    crease_path([B[k][4] for k in range(side_k[5], side_k[12] + 1)], 0.6)
    rear_k = list(range(side_k[NC - 1], len(B)))
    crease_path([B[k][3] for k in rear_k], 0.5)                 # rear bumper shelf
    crease_path([T[NC - 1][r] for r in range(NR)], 0.35)
    crease_path([T[0][r] for r in range(NR)], 0.2)
    crease_path([T[5][r] for r in range(2, NR)], 0.6)     # cowl
    crease_path([T[7][r] for r in range(3, NR)], 0.35)    # header
    crease_path([T[11][r] for r in range(3, NR)], 0.35)   # backlight top
    crease_path([T[15][r] for r in range(3, NR)], 0.5)    # backlight base

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    # make sure normals point outward: the roof centre face must face +Z
    f_roof = next(f for f, t in tags.items() if t[0] == "top" and t[1] == 9 and t[2] == 5)
    if f_roof.normal.z < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])

    regions = assign_regions(bm, tags, B, T, side_k)
    return bm, regions


def assign_regions(bm, tags, B, T, side_k):
    """Return {region name: [faces]} picked by cage position."""
    reg = {k: [] for k in ("windscreen", "backlight", "dlo", "headlamp", "grille", "intake", "tail", "plate",
                           "well", "rear_black", "rocker", "bpillar", "fog", "garnish", "diffuser")}
    nf = NR   # number of front band columns (centre .. corner) = NR
    # front band column indices: 0 (centre) .. NR-1 (corner). front x of column k = T[0][NR-1-k].x
    for f, t in tags.items():
        if t[0] == "well":
            reg["well"].append(f)
        elif t[0] == "top":
            _, c, r = t
            if c in (5, 6) and r >= 3:
                reg["windscreen"].append(f)
            elif c in (11, 12, 13, 14) and r >= 3:
                reg["backlight"].append(f)
            elif 5 <= c <= 13 and r == 1:
                reg["dlo"].append(f)
                if c == 8:
                    reg["bpillar"].append(f)
        elif t[0] == "band":
            _, k, i = t
            fx = None
            if i == 6 and (k < NR or k >= side_k[NC - 1]):
                reg["rocker"].append(f)
            if k < nf:   # front face spans (k, k+1)
                if i == 1:
                    (reg["grille"] if k < 2 else reg["headlamp"]).append(f)
                elif i in (3, 4) and k < 3:
                    reg["intake"].append(f)
                elif i in (3, 4) and k == 3:
                    reg["fog"].append(f)
            elif k == nf and i == 1:
                reg["headlamp"].append(f)      # lamp tail sweeps one more span back over the wing
            k_rear0 = side_k[NC - 1]
            if k >= k_rear0:   # rear face spans
                kk = len(B) - 2 - k   # 0 = span at tail centre
                if (i == 1 and kk >= 1) or (i == 2 and kk >= 3):
                    reg["tail"].append(f)
                elif i == 1:
                    reg["garnish"].append(f)
                elif i == 2 and kk == 0:
                    reg["plate"].append(f)
                elif i == 5 and kk <= 3:
                    reg["diffuser"].append(f)
            elif k == k_rear0 - 1 and i in (1, 2):
                reg["tail"].append(f)
    return reg


def inset(bm, faces, thick, depth, support=0.006):
    if not faces:
        return []
    bmesh.ops.inset_region(bm, faces=faces, thickness=thick, depth=depth, use_even_offset=True,
                           use_boundary=False)
    # second, flat inset = support loop so the region keeps its outline under subdivision
    bmesh.ops.inset_region(bm, faces=faces, thickness=support, depth=0.0, use_even_offset=True,
                           use_boundary=False)
    return faces   # the inner faces keep their identity


def make_object(name, bm, mats, mirror=True, levels=2, render_levels=3):
    if mirror:
        for v in bm.verts:        # keep the mirror seam exact (insets can push centre vertices across x = 0)
            if abs(v.co.x) < 0.004:
                v.co.x = 0.0
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    for m in mats:
        me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if mirror:
        md = ob.modifiers.new("Mirror", "MIRROR")
        md.use_axis[0] = True
        md.use_clip = True
        md.use_mirror_merge = True
        md.merge_threshold = 0.001
    sd = ob.modifiers.new("Subsurf", "SUBSURF")
    sd.levels = levels
    sd.render_levels = render_levels
    return ob


def build(mats=None):
    mats = mats or materials()
    bm, reg = build_body()
    idx = {n: i for i, n in enumerate(MAT_ORDER)}
    # insets (inner faces keep identity -> material)
    inset(bm, reg["windscreen"], 0.012, -0.006)
    inset(bm, reg["backlight"], 0.012, -0.006)
    inset(bm, reg["dlo"], 0.010, -0.008)
    inset(bm, reg["headlamp"] + reg["grille"], 0.006, -0.008, support=0.004)
    inset(bm, reg["intake"], 0.012, -0.025)
    inset(bm, reg["fog"], 0.010, -0.012)
    inset(bm, reg["tail"] + reg["garnish"], 0.010, -0.006)
    inset(bm, reg["diffuser"], 0.010, -0.010)
    inset(bm, reg["plate"], 0.010, -0.006)
    for f in bm.faces:
        f.material_index = idx["paint"]
    for f in reg["windscreen"] + reg["backlight"] + reg["dlo"]:
        f.material_index = idx["glass"]
    for f in reg["headlamp"]:
        f.material_index = idx["lamp"]
    for f in reg["tail"]:
        f.material_index = idx["tail"]
    # lamp cores: a second, inner inset shows a bright reflector inside a dark lens ring
    inset(bm, reg["headlamp"], 0.012, -0.004, support=0.003)
    inset(bm, reg["tail"], 0.012, -0.003, support=0.003)
    for f in reg["headlamp"]:
        f.material_index = idx["lampcore"]
    for f in reg["tail"]:
        f.material_index = idx["tailcore"]
    for f in reg["bpillar"]:
        f.material_index = idx["black"]
    for f in reg["grille"] + reg["intake"] + reg["fog"] + reg["garnish"] + reg["diffuser"] + reg["plate"]:
        f.material_index = idx["black"]
    for f in reg["rear_black"] + reg["rocker"]:
        f.material_index = idx["plastic"]
    for f in reg["well"]:
        f.material_index = idx["well"]
    body = make_object("v10_body", bm, [mats[n] for n in MAT_ORDER])
    bm.free()
    build_glass(body, idx["glass"], mats)
    return body


def build_glass(body, gi, mats):
    """Glass as its own object: the glass faces of the evaluated (subdivided) body, lifted 1 mm along the normals.
    Splitting the cage instead leaves open boundaries that subdivide apart (visible gaps at the B-pillar), so the
    body keeps its closed cage and its glass faces become a black backing under this skin."""
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    bg = bmesh.new()
    bg.from_mesh(me)
    ev.to_mesh_clear()
    bmesh.ops.delete(bg, geom=[f for f in bg.faces if f.material_index != gi], context="FACES")
    bg.normal_update()
    for v in bg.verts:
        v.co += v.normal * 0.001
    for f in bg.faces:
        f.material_index = 0
        f.smooth = True
    gme = bpy.data.meshes.new("v10_glass")
    bg.to_mesh(gme)
    bg.free()
    gme.materials.append(mats["glass"])
    ob = bpy.data.objects.new("v10_glass", gme)
    bpy.context.scene.collection.objects.link(ob)
    # backing under the glass skin
    for p in body.data.polygons:
        if p.material_index == gi:
            p.material_index = MAT_ORDER.index("black")
    return ob




# ---------------------------------------------------------------- wheels
def lathe(bm, profile, segs, closed=False, cx=0.0):
    """Revolve (r, x) profile points around the X axis; returns ring list."""
    rings = []
    for r, x in profile:
        ring = []
        for j in range(segs):
            t = 2 * math.pi * j / segs
            ring.append(bm.verts.new((cx + x, r * math.cos(t), r * math.sin(t))))
        rings.append(ring)
    n = len(rings)
    for i in range(n if closed else n - 1):
        a, b = rings[i], rings[(i + 1) % n]
        for j in range(segs):
            bm.faces.new((a[j], a[(j + 1) % segs], b[(j + 1) % segs], b[j]))
    return rings


TYRE_PROFILE = [(0.226, -0.088), (0.262, -0.101), (0.296, -0.099), (0.311, -0.088), (0.316, -0.060),
                (0.3175, 0.0), (0.316, 0.060), (0.311, 0.088), (0.296, 0.099), (0.262, 0.101), (0.226, 0.088),
                (0.222, 0.0)]
RIM_PROFILE = [(0.180, -0.080), (0.204, -0.084), (0.216, -0.090), (0.222, -0.086), (0.214, -0.074),
               (0.202, -0.066), (0.198, 0.040), (0.206, 0.068), (0.218, 0.080), (0.224, 0.088), (0.219, 0.094),
               (0.206, 0.093), (0.196, 0.086), (0.190, 0.076)]
HUB_PROFILE = [(0.0, 0.080), (0.028, 0.080), (0.048, 0.077), (0.068, 0.071), (0.080, 0.062), (0.084, 0.040),
               (0.084, 0.010)]
SPOKE_R = [0.066, 0.100, 0.135, 0.168, 0.196]
SPOKE_W = [0.016, 0.014, 0.0135, 0.0145, 0.018]
SPOKE_XF = [0.074, 0.076, 0.079, 0.083, 0.087]


def build_wheel_meshes():
    """Return (tyre bm, rim bm) for a wheel at the origin, outer face toward +X."""
    tb = bmesh.new()
    lathe(tb, TYRE_PROFILE, 64, closed=True)
    rb = bmesh.new()
    lathe(rb, RIM_PROFILE, 72)
    lathe(rb, HUB_PROFILE, 36)
    # brake disc / dark back plate so the wheel cannot be seen through
    lathe(rb, [(0.05, -0.030), (0.195, -0.030)], 48)
    crease = rb.edges.layers.float.get("crease_edge") or rb.edges.layers.float.new("crease_edge")
    for s in range(10):
        th0 = 2 * math.pi * (s // 2) / 5 + math.pi / 2
        sign = 1 if s % 2 else -1
        loops = []
        for i, (r, w, xf) in enumerate(zip(SPOKE_R, SPOKE_W, SPOKE_XF)):
            tr = (r - SPOKE_R[0]) / (SPOKE_R[-1] - SPOKE_R[0])
            th = th0 + sign * (0.05 + 0.15 * tr)    # double 5-spoke: pairs meet at the hub, open at the rim
            c, sn = math.cos(th), math.sin(th)
            tx, ty = -sn, c   # tangential direction in the wheel plane
            pts = []
            for (u, dx) in ((-1, 0.0), (1, 0.0), (1, -0.032), (-1, -0.032)):
                ww = w * (0.82 if dx < 0 else 1.0)
                pts.append(rb.verts.new((xf + dx, r * c + u * ww * tx, r * sn + u * ww * ty)))
            loops.append(pts)
        for a, b in zip(loops, loops[1:]):
            for j in range(4):
                f = rb.faces.new((a[j], a[(j + 1) % 4], b[(j + 1) % 4], b[j]))
        for lp in loops:
            pass
        # crease the two front long edges so the spoke face reads flat with crisp sides
        for a, b in zip(loops, loops[1:]):
            for j in (0, 1):
                e = rb.edges.get((a[j], b[j]))
                if e:
                    e[crease] = 0.8
    return tb, rb


def build_wheels(mats):
    tb, rb = build_wheel_meshes()
    out = []
    for name, bmx, mat, lv in (("tyre", tb, mats["tyre"], 2), ("rim", rb, mats["rim"], 2)):
        me = bpy.data.meshes.new("v10_" + name)
        bmx.to_mesh(me)
        me.materials.append(mat)
        if name == "rim":
            me.materials.append(mats["well"])
            # the back plate (third lathe) is dark
            for p in me.polygons:
                if abs(p.center.x + 0.030) < 0.002:
                    p.material_index = 1
        for p in me.polygons:
            p.use_smooth = True
        out.append((name, me, lv))
        bmx.free()
    hx = TRACK / 2
    objs = []
    for side, sx in (("R", 1), ("L", -1)):
        for axle, ya in (("F", YA_F), ("B", YA_R)):
            for name, me, lv in out:
                ob = bpy.data.objects.new("v10_%s_%s%s" % (name, axle, side), me)
                ob.location = (sx * hx, ya, TYRE_R)
                ob.rotation_euler = (0, 0, 0 if sx > 0 else math.pi)
                sd = ob.modifiers.new("Subsurf", "SUBSURF")
                sd.levels = lv
                sd.render_levels = lv
                bpy.context.scene.collection.objects.link(ob)
                objs.append(ob)
    return objs


def _finish(name, bm, mats, mirror=True, levels=2):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if mirror:
        md = ob.modifiers.new("Mirror", "MIRROR")
        md.use_axis[0] = True
    if levels:
        sd = ob.modifiers.new("Subsurf", "SUBSURF")
        sd.levels = levels
        sd.render_levels = levels + 1
    return ob


MIRROR_ROOT = Vector((0.822, -0.905, 1.030))


def build_mirrors(mats):
    """Door mirror: body-colour housing with a flat, crisp black glass face toward +Y, on a black base."""
    bm = bmesh.new()
    crease = bm.edges.layers.float.new("crease_edge")
    bmesh.ops.create_cube(bm, size=1.0)
    long_edges = [e for e in bm.edges if abs((e.verts[0].co - e.verts[1].co).x) > 0.5]
    bmesh.ops.subdivide_edges(bm, edges=long_edges, cuts=2, use_grid_fill=True)
    for v in bm.verts:
        x, y, z = v.co
        t = 0.5 + x                                  # 0 at the root, 1 at the tip
        zz = z * 0.110 * (1.0 - 0.20 * t)
        yy = y * 0.085 * (1.0 - 0.12 * t)
        if y < 0:
            yy -= 0.020 * (1.0 - 4.0 * z * z)        # rounded nose toward the front
        v.co = MIRROR_ROOT + Vector((0.170 * t, yy + 0.035 * t, zz - 0.008 * t))
    bm.normal_update()
    for f in bm.faces:
        if f.normal.y > 0.8:
            f.material_index = 1
            for e in f.edges:
                e[crease] = 1.0
    ob = _finish("v10_mirror", bm, [mats["paint"], mats["black"]])
    # black base (sail) on the door, under the housing root
    bm = bmesh.new()
    pts = [(0.830, -1.005, 0.945), (0.830, -0.800, 0.950), (0.820, -0.835, 1.015), (0.820, -0.965, 1.010)]
    vs = [bm.verts.new(p) for p in pts]
    vs2 = [bm.verts.new((p[0] + 0.030, p[1] + (0.02 if i in (0, 3) else -0.02), p[2] + (0.01 if i < 2 else -0.01)))
           for i, p in enumerate(pts)]
    bm.faces.new(vs2)
    for i in range(4):
        bm.faces.new((vs[i], vs[(i + 1) % 4], vs2[(i + 1) % 4], vs2[i]))
    ob2 = _finish("v10_mirror_base", bm, [mats["black"]], levels=1)
    return [ob, ob2]


def build_well_caps(mats):
    """Dark discs inside the wheel wells so the open shell cannot be seen through above the tyres."""
    bm = bmesh.new()
    for ya in (YA_F, YA_R):
        ring = [bm.verts.new((0.60, ya + 0.40 * math.cos(2 * math.pi * j / 32),
                              max(0.22, ARCH_ZC + 0.40 * math.sin(2 * math.pi * j / 32)))) for j in range(32)]
        bm.faces.new(ring)
    return _finish("v10_well_caps", bm, [mats["well"]], levels=0)


# ---------------------------------------------------------------- details: shut lines, handles
SIDE_LINES = [   # (y, z) polylines on the right side, projected onto the body along -X
    [(-0.975, 0.935), (-0.955, 0.760), (-0.912, 0.560), (-0.872, 0.300)],          # front door, front edge
    [(-0.872, 0.300), (0.0, 0.300), (0.800, 0.300)],                               # door bottoms
    [(0.085, 0.995), (0.085, 0.300)],                                              # door split at the B-pillar
    [(1.000, 1.040), (1.002, 0.800), (0.935, 0.660), (0.845, 0.520), (0.800, 0.300)],   # rear door, rear edge
]
TOP_LINES = [    # (x, y) polylines on the bonnet and deck, projected onto the body along -Z
    [(0.660, -1.990), (0.770, -1.900), (0.790, -1.600), (0.786, -1.250), (0.770, -1.085)],   # bonnet / wing seam
    [(0.770, -1.085), (0.400, -1.150), (0.0, -1.175)],                                      # bonnet rear edge
    [(0.0, 1.625), (0.400, 1.618), (0.725, 1.600)],                                         # deck lid front edge
    [(0.725, 1.600), (0.742, 1.800), (0.728, 1.980), (0.680, 2.070)],                       # deck lid side seam
]


def _resample(pts, step=0.02):
    out = []
    for a, b in zip(pts, pts[1:]):
        a, b = Vector(a), Vector(b)
        n = max(1, int((b - a).length / step))
        for j in range(n):
            out.append(a.lerp(b, j / n))
    out.append(Vector(pts[-1]))
    return out


def _strip(bm, pts2d, to3d, width):
    pts = _resample(pts2d)
    prev = None
    for j, p in enumerate(pts):
        a = pts[max(0, j - 1)]
        b = pts[min(len(pts) - 1, j + 1)]
        t = (b - a).normalized()
        nrm = Vector((-t.y, t.x)) * (width / 2)
        pair = (bm.verts.new(to3d(p + nrm)), bm.verts.new(to3d(p - nrm)))
        if prev:
            bm.faces.new((prev[0], prev[1], pair[1], pair[0]))
        prev = pair


def build_shut_lines(body, mats):
    objs = []
    for name, lines, to3d, axis in (
            ("v10_shut_side", SIDE_LINES, lambda p: (1.2, p.x, p.y), "X"),
            ("v10_shut_top", TOP_LINES, lambda p: (p.x, p.y, 2.0), "Z")):
        bm = bmesh.new()
        for ln in lines:
            _strip(bm, ln, to3d, 0.0045)
        ob = _finish(name, bm, [mats["shut"]], mirror=False, levels=0)
        sw = ob.modifiers.new("Shrinkwrap", "SHRINKWRAP")
        sw.target = body
        sw.wrap_method = "PROJECT"
        sw.use_project_x = axis == "X"
        sw.use_project_z = axis == "Z"
        sw.use_negative_direction = True
        sw.use_positive_direction = False
        sw.offset = 0.0012
        md = ob.modifiers.new("Mirror", "MIRROR")
        md.use_axis[0] = True
        objs.append(ob)
    return objs


def build_handles(mats):
    bm = bmesh.new()
    for yc, zc in ((-0.300, 0.868), (0.640, 0.900)):
        res = bmesh.ops.create_cube(bm, size=1.0)
        for v in res["verts"]:
            x, y, z = v.co
            v.co = Vector((0.874 + x * 0.022, yc + y * 0.135, zc + z * 0.026))
    return _finish("v10_handles", bm, [mats["paint"]], levels=2)


# ---------------------------------------------------------------- scene, cameras, renders
TARGET = Vector((0.0, 0.0, 0.70))


def setup_scene():
    sc = bpy.context.scene
    for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
        try:
            sc.render.engine = eng
            break
        except TypeError:
            continue
    try:
        sc.eevee.taa_render_samples = 64
    except Exception:
        pass
    sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in
        bpy.types.ColorManagedViewSettings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
    w = bpy.data.worlds.get("v10_world") or bpy.data.worlds.new("v10_world")
    sc.world = w
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    bg = nt.nodes.new("ShaderNodeBackground")
    out = nt.nodes.new("ShaderNodeOutputWorld")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs[0], out.inputs[0])
    cr = ramp.color_ramp
    cr.elements[0].position = 0.45
    cr.elements[0].color = (0.18, 0.17, 0.16, 1)
    cr.elements[1].position = 0.75
    cr.elements[1].color = (0.30, 0.48, 0.80, 1)
    e = cr.elements.new(0.52)
    e.color = (0.95, 0.95, 0.97, 1)
    bg.inputs["Strength"].default_value = 1.0
    sun = bpy.data.objects.get("v10_sun")
    if sun is None:
        ld = bpy.data.lights.new("v10_sun", "SUN")
        ld.energy = 3.5
        ld.angle = math.radians(3)
        sun = bpy.data.objects.new("v10_sun", ld)
        sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(40), math.radians(-25), math.radians(35))
    gnd = bpy.data.objects.get("v10_ground")
    if gnd is None:
        me = bpy.data.meshes.new("v10_ground")
        bm = bmesh.new()
        s = 30
        vs = [bm.verts.new(p) for p in ((-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0))]
        bm.faces.new(vs)
        bm.to_mesh(me)
        bm.free()
        me.materials.append(ensure_material("v10_ground", (0.36, 0.36, 0.37), rough=0.9))
        gnd = bpy.data.objects.new("v10_ground", me)
        sc.collection.objects.link(gnd)


def make_cam(name, eye, target=TARGET, ortho=None, lens=50):
    cd = bpy.data.cameras.get(name) or bpy.data.cameras.new(name)
    ob = bpy.data.objects.get(name)
    if ob is None:
        ob = bpy.data.objects.new(name, cd)
        bpy.context.scene.collection.objects.link(ob)
    ob.location = eye
    d = Vector(target) - Vector(eye)
    ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    if ortho:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho
    else:
        cd.type = "PERSP"
        cd.lens = lens
    cd.clip_end = 200
    return ob


def top_cam():
    ob = make_cam("v10_cam_top", (0, 0, 14), (0, 0.0001, 0), ortho=4.9)
    ob.rotation_euler = (0.0, 0.0, math.pi / 2)   # nose left, as in the side view
    return ob


def zebra_material():
    m = bpy.data.materials.get("v10_zebra") or bpy.data.materials.new("v10_zebra")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    mul = nt.nodes.new("ShaderNodeMath"); mul.operation = "MULTIPLY"; mul.inputs[1].default_value = 22.0
    sn = nt.nodes.new("ShaderNodeMath"); sn.operation = "SINE"
    gt = nt.nodes.new("ShaderNodeMath"); gt.operation = "GREATER_THAN"; gt.inputs[1].default_value = 0.0
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(tc.outputs["Reflection"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], mul.inputs[0])
    nt.links.new(mul.outputs[0], sn.inputs[0])
    nt.links.new(sn.outputs[0], gt.inputs[0])
    nt.links.new(gt.outputs[0], em.inputs["Color"])
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    return m


def plank_eye(dist=11.0, down=55.0, heading=(0.55, -0.83)):
    h = Vector((heading[0], heading[1], 0)).normalized()
    a = math.radians(down)
    return TARGET + h * dist * math.cos(a) + Vector((0, 0, dist * math.sin(a)))


VIEWS = [
    ("front34", lambda: make_cam("v10_cam_front34", (4.3, -5.6, 1.55), lens=50)),
    ("rear34", lambda: make_cam("v10_cam_rear34", (4.1, 5.7, 1.95), lens=50)),
    ("side", lambda: make_cam("v10_cam_side", (12, 0, 0.74), (0, 0, 0.74), ortho=4.9)),
    ("top", lambda: top_cam()),
    ("front", lambda: make_cam("v10_cam_front", (0, -12, 0.74), (0, 0, 0.74), ortho=2.9)),
    ("rear", lambda: make_cam("v10_cam_rear", (0, 12, 0.74), (0, 0, 0.74), ortho=2.9)),
    ("plank", lambda: make_cam("v10_cam_plank", plank_eye(), lens=50)),
    # cameras roughly matching the reference screenshots (kiri_1_front34, kiri_3_rear34, kiri_4_steep)
    ("ref_front34", lambda: make_cam("v10_cam_ref_front34", TARGET + Vector((0.62, -0.70, 0.62)).normalized() * 9.0,
                                     lens=50)),
    ("ref_rear34", lambda: make_cam("v10_cam_ref_rear34", TARGET + Vector((-0.30, 0.80, 0.85)).normalized() * 9.6,
                                    lens=50)),
    ("ref_steep", lambda: make_cam("v10_cam_ref_steep", TARGET + Vector((-0.25, 0.55, 1.40)).normalized() * 10.5,
                                   lens=50)),
]
REVIEW = ["front34", "rear34", "side", "top", "front", "rear", "plank"]
REF_VIEWS = ["ref_front34", "ref_rear34", "ref_steep"]


def render_view(name, path, res=(1200, 750), samples=48):
    sc = bpy.context.scene
    cam = dict(VIEWS)[name]()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    try:
        sc.eevee.taa_render_samples = samples
    except Exception:
        pass
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.film_transparent = True
    gnd = bpy.data.objects.get("v10_ground")
    if gnd:
        gnd.hide_render = name in ("side", "front", "rear", "top")
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


def render_set(prefix, views, res=(1000, 620), samples=16, zebra=False, cols=2):
    vl = bpy.context.view_layer
    vl.material_override = zebra_material() if zebra else None
    paths = []
    try:
        for v in views:
            paths.append(render_view(v, prefix + v + ".png", res=res, samples=samples))
    finally:
        vl.material_override = None
    try:
        from PIL import Image
        ims = [Image.open(p).convert("RGB") for p in paths]
        w, h = ims[0].size
        rows = (len(ims) + cols - 1) // cols
        sheet = Image.new("RGB", (w * cols, h * rows), (40, 40, 40))
        for i, im in enumerate(ims):
            sheet.paste(im, ((i % cols) * w, (i // cols) * h))
        sheet.save(prefix + "sheet.png")
    except ImportError:
        pass
    return paths


def build_all(details=True):
    mats = materials()
    for ob in list(bpy.data.objects):
        if ob.name.startswith("v10_") and ob.type == "MESH" and ob.name != "v10_ground":
            bpy.data.objects.remove(ob, do_unlink=True)
    setup_scene()
    body = build(mats)
    build_wheels(mats)
    build_well_caps(mats)
    if details:
        build_mirrors(mats)
        build_shut_lines(body, mats)
        build_handles(mats)
    return body


def measure():
    """Dimensions of the evaluated (subdivided) car, for the report."""
    dg = bpy.context.evaluated_depsgraph_get()
    out = {}
    body = bpy.data.objects["v10_body"]
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    vs = [body.matrix_world @ v.co for v in me.vertices]
    out["body_length"] = max(v.y for v in vs) - min(v.y for v in vs)
    out["body_width"] = max(v.x for v in vs) - min(v.x for v in vs)
    out["body_top_z"] = max(v.z for v in vs)
    out["body_bottom_z"] = min(v.z for v in vs)
    ev.to_mesh_clear()
    body = bpy.data.objects["v10_glass"]
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    gi = 0
    def glass_z(y0, xmin):
        zs = [v.co.z for p in me.polygons if p.material_index == gi and abs(p.center.y - y0) < 0.04
              and p.center.x > xmin for v in (me.vertices[i] for i in p.vertices)]
        return (min(zs), max(zs)) if zs else None
    out["side_glass_z_at_0.45"] = glass_z(0.45, 0.5)
    out["side_glass_z_at_-0.45"] = glass_z(-0.45, 0.6)
    # windscreen rake on the centre line
    cz = sorted((p.center.y, p.center.z) for p in me.polygons
                if p.material_index == gi and abs(p.center.x) < 0.03 and p.center.y < 0)
    if cz:
        (y0, z0), (y1, z1) = cz[0], cz[-1]
        out["windscreen_rake_deg"] = math.degrees(math.atan2(z1 - z0, y1 - y0))
    ev.to_mesh_clear()
    xs = []
    for ob in bpy.data.objects:
        if ob.type == "MESH" and ob.name.startswith(("v10_mirror", "v10_body")):
            e = ob.evaluated_get(dg)
            m2 = e.to_mesh()
            xs += [(ob.matrix_world @ v.co).x for v in m2.vertices]
            e.to_mesh_clear()
    out["width_incl_mirrors"] = max(xs) - min(xs)
    out["wheelbase"] = YA_R - YA_F
    out["front_overhang"] = YA_F - (-out["body_length"] / 2)
    out["tyre_diameter"] = 2 * TYRE_R
    out["track"] = TRACK
    out["belt_rise_A_to_C"] = belt(COLS[14][0]) - belt(COLS[5][0])
    return out


def render_review(out_dir, res=(1200, 750), samples=64):
    rd = os.path.join(out_dir, "renders")
    os.makedirs(rd, exist_ok=True)
    for v in REVIEW + REF_VIEWS:
        render_view(v, os.path.join(rd, v + ".png"), res=res, samples=samples)
    vl = bpy.context.view_layer
    vl.material_override = zebra_material()
    try:
        for v in ("front34", "rear34"):
            render_view(v, os.path.join(rd, "zebra_" + v + ".png"), res=res, samples=samples)
    finally:
        vl.material_override = None


def counts():
    dg = bpy.context.evaluated_depsgraph_get()
    out = {}
    out["v10_glass_faces_static"] = len(bpy.data.objects["v10_glass"].data.polygons)
    for name in ("v10_body",):
        ob = bpy.data.objects[name]
        out[name + "_cage_half_faces"] = len(ob.data.polygons)
        sd = ob.modifiers["Subsurf"]
        for lv in (2, 3):
            sd.levels = lv
            dg.update()
            me = ob.evaluated_get(dg).to_mesh()
            out["%s_subd%d_faces" % (name, lv)] = len(me.polygons)
            ob.evaluated_get(dg).to_mesh_clear()
        sd.levels = 2
    return out


def main(argv):
    import json
    out_dir = argv[argv.index("--out") + 1] if "--out" in argv else os.path.join(os.getcwd(), "Logs", "blender", "v10")
    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.wm.read_homefile(use_empty=True)
    build_all(details="--no-details" not in argv)
    info = measure()
    info.update(counts())
    print("V10_MEASURE", json.dumps(info, indent=1, default=str))
    with open(os.path.join(out_dir, "measure.json"), "w") as fh:
        json.dump(info, fh, indent=1, default=str)
    if "--render" in argv:
        render_review(out_dir)
    sc = bpy.context.scene
    sc.camera = dict(VIEWS)["front34"]()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, "sedan_subd.blend"))


if __name__ == "__main__" and "--" in sys.argv:
    main(sys.argv[sys.argv.index("--") + 1:])
