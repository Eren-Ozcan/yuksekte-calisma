# Blueprint-based subdivision sedan (Toyota Corolla E210 sedan proportions), phase 1: shape only.
#
# Rebuilds everything from scratch, headless:
#   blender.exe -b --factory-startup --python Tools/Blender/sedan_blueprint.py -- [--stage fit|full] [--quick]
#
# Inputs : Logs/blender/v11/blueprint/corolla_e210_large.png (four-view blueprint, 1185 px square)
# Outputs: Logs/blender/v11/ (blueprint crops, sedan_blueprint.blend, fit_check.png, review_sheet.png, fit_report.txt)
#
# Method: one half body cage (all quads, box topology: side, front, rear, bonnet/deck, greenhouse box with
# windshield, side glass band, roof and rear glass), polar wheel-arch fans, feature rows (sill, arch lip,
# shoulder crease, belt line), Mirror + Subdivision Surface. Glass, lamps, grille, plates, shut lines are
# separate thin objects projected onto the evaluated body along the blueprint view axis.
# Axes: +X forward (nose), +Y = modelled (left) side, +Z up, ground at z = 0, origin mid-wheelbase.
# No logos, badges or lettering; plates are blank.

import bpy, bmesh, math, os, sys, time
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.geometry import delaunay_2d_cdt

REPO = r"C:/Projects/yuksekte calisma"
OUT = REPO + "/Logs/blender/v11"
BP_PATH = OUT + "/blueprint/corolla_e210_large.png"

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
STAGE = argv[argv.index("--stage") + 1] if "--stage" in argv else "full"
QUICK = "--quick" in argv

# ----------------------------------------------------------------------------------------------
# Blueprint calibration (measured on the 1185 px image, outline centres):
#   side view (nose left): nose x=99 px, tail x=709 px -> 610 px = 4.630 m -> 7.59 mm/px
#   hub dots at x=220 / 576 px -> wheelbase 356 px = 2.702 m; ground (tyre contact) y=450.5 px
#   roof 262 px -> 1.431 m (the 1.453 m point at x~-1.15 m is the shark-fin antenna)
#   front view: centre x=969 px, body sides 852/1086 px -> 1.768 m (spec 1.780), ground y=450.5
#   rear view: centre x=969.5 px; aligned on roof/body (tyres in that view are drawn ~4 px longer)
# ----------------------------------------------------------------------------------------------
S = 0.00759
VIEWS = {
    # box = crop (x0, y0, x1, y1) in px; map: image px -> (world horizontal, world z)
    "side":  dict(box=(85, 245, 725, 465), h=lambda px: (398.0 - px) * S, v=lambda py: (450.5 - py) * S),
    "front": dict(box=(820, 250, 1120, 465), h=lambda px: (px - 969.0) * S, v=lambda py: (450.5 - py) * S),
    "rear":  dict(box=(820, 625, 1120, 840), h=lambda px: -(px - 969.5) * S, v=lambda py: (826.0 - py) * S),
}

WB = 2.700            # wheelbase
XF, XR = WB / 2, -WB / 2
TYRE_R = 0.316        # 225/45 R17 outer radius (diameter 0.632)
HUB_Z = TYRE_R
TRACK_Y = 0.766       # wheel centre plane (front track ~1.53 m)
ARCH_R = 0.368        # cage arch radius (subdivided lip ends ~0.362 = blueprint arch)


# ----------------------------------------------------------------------------------------------
# small math helpers
# ----------------------------------------------------------------------------------------------
def pchip(table):
    """Monotone cubic interpolation over a list of (x, y); returns f(x) (clamped outside)."""
    t = sorted(table)
    xs = np.array([p[0] for p in t], float)
    ys = np.array([p[1] for p in t], float)
    n = len(xs)
    h = np.diff(xs)
    d = np.diff(ys) / h
    m = np.zeros(n)
    m[0], m[-1] = d[0], d[-1]
    for k in range(1, n - 1):
        if d[k - 1] * d[k] <= 0:
            m[k] = 0.0
        else:
            w1, w2 = 2 * h[k] + h[k - 1], h[k] + 2 * h[k - 1]
            m[k] = (w1 + w2) / (w1 / d[k - 1] + w2 / d[k])

    def f(x):
        if x <= xs[0]:
            return float(ys[0] + m[0] * (x - xs[0])) if False else float(ys[0])
        if x >= xs[-1]:
            return float(ys[-1])
        k = int(np.searchsorted(xs, x) - 1)
        hh = h[k]
        s = (x - xs[k]) / hh
        h00 = 2 * s ** 3 - 3 * s ** 2 + 1
        h10 = s ** 3 - 2 * s ** 2 + s
        h01 = -2 * s ** 3 + 3 * s ** 2
        h11 = s ** 3 - s ** 2
        return float(h00 * ys[k] + h10 * hh * m[k] + h01 * ys[k + 1] + h11 * hh * m[k + 1])
    return f


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def v2(x, z):
    return np.array([x, z], float)


def bezier(p0, p1, p2, p3, t):
    u = 1 - t
    return u ** 3 * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t ** 3 * p3


def polyline_at(pts, s_list):
    """Points at arc-length distances s_list along a dense polyline pts (N,2|3)."""
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    cum = np.concatenate([[0], np.cumsum(seg)])
    out = []
    for s in s_list:
        s = min(max(s, 0.0), cum[-1])
        k = min(int(np.searchsorted(cum, s) - 1), len(seg) - 1)
        k = max(k, 0)
        t = (s - cum[k]) / max(seg[k], 1e-12)
        out.append(pts[k] + (pts[k + 1] - pts[k]) * t)
    return out, cum[-1]


# ----------------------------------------------------------------------------------------------
# Design curves, metres, read off the blueprint (see calibration). x = forward.
# ----------------------------------------------------------------------------------------------
# Bottom edge of the body skin (bumper lip, sill, rear bumper) in side view.
bottom_z = pchip([(2.30, 0.212), (2.00, 0.202), (1.75, 0.192), (1.0, 0.190), (0.0, 0.193),
                  (-1.0, 0.200), (-1.75, 0.225), (-2.05, 0.236), (-2.25, 0.250), (-2.40, 0.262)])
# Shoulder character crease (side view). Front part runs along the headlamp lower edge.
crease_z = pchip([(2.20, 0.585), (2.08, 0.604), (1.90, 0.668), (1.67, 0.748), (1.30, 0.772),
                  (0.880, 0.793), (0.380, 0.842), (-0.015, 0.884), (-0.258, 0.913), (-0.774, 0.955),
                  (-1.230, 0.975), (-1.837, 0.985), (-2.10, 0.975), (-2.40, 0.968)])
crease_y = pchip([(2.2, 0.872), (1.6, 0.880), (1.0, 0.887), (0.0, 0.889), (-1.0, 0.888),
                  (-1.8, 0.884), (-2.4, 0.878)])
# Top edge of the side surface "L4": headlamp top / bonnet shut line, belt line (glass base),
# C-pillar foot, deck edge.
L4_z = pchip([(2.25, 0.690), (2.08, 0.703), (1.95, 0.726), (1.85, 0.750), (1.73, 0.778),
              (1.60, 0.809), (1.45, 0.845), (1.30, 0.882), (1.174, 0.920), (1.08, 0.936),
              (0.987, 0.943), (0.80, 0.940), (0.592, 0.938), (0.364, 0.948), (0.0, 0.968),
              (-0.395, 0.990), (-0.774, 1.006), (-1.078, 1.020), (-1.40, 1.034), (-1.70, 1.046),
              (-1.92, 1.052), (-2.10, 1.046), (-2.40, 1.036)])
L4_y = pchip([(2.25, 0.800), (1.75, 0.795), (1.50, 0.780), (1.30, 0.760), (1.08, 0.738),
              (0.95, 0.745), (0.60, 0.768), (0.20, 0.786), (-0.20, 0.791), (-0.60, 0.787),
              (-1.00, 0.776), (-1.40, 0.754), (-1.92, 0.722), (-2.15, 0.738), (-2.40, 0.748)])
# Lower-body section half-width vs height (mid car), before end shaping.
W_low = pchip([(0.17, 0.770), (0.19, 0.798), (0.205, 0.820), (0.225, 0.836), (0.26, 0.846),
               (0.32, 0.853), (0.42, 0.862), (0.56, 0.872), (0.70, 0.881), (0.85, 0.887), (1.05, 0.889)])


def taper(x):
    return 1.0 - 0.012 * (x / 2.3) ** 2


# Nose and tail centre profiles (side silhouette), x as function of z.
nose_x = pchip([(0.18, 2.255), (0.205, 2.266), (0.222, 2.276), (0.25, 2.268), (0.29, 2.256),
                (0.34, 2.266), (0.40, 2.276), (0.55, 2.276), (0.58, 2.266), (0.615, 2.240),
                (0.65, 2.228), (0.675, 2.226), (0.700, 2.207), (0.80, 2.207)])
tail_x = pchip([(0.20, -2.20), (0.245, -2.245), (0.26, -2.272), (0.29, -2.303), (0.33, -2.328),
                (0.40, -2.352), (0.50, -2.361), (0.58, -2.359), (0.62, -2.342), (0.67, -2.326),
                (0.75, -2.310), (0.90, -2.305), (1.00, -2.302), (1.04, -2.298), (1.07, -2.292)])
FRONT_A, FRONT_N = 0.56, 2.3      # plan corner depth and superellipse exponent (assumed: no top view)
REAR_A, REAR_N = 0.42, 2.8

# Centreline profiles of the top surfaces (side silhouette).
bonnet_z = pchip([(2.207, 0.700), (2.156, 0.725), (2.095, 0.761), (2.034, 0.792), (1.973, 0.817),
                  (1.913, 0.838), (1.852, 0.857), (1.791, 0.873), (1.731, 0.887), (1.670, 0.899),
                  (1.609, 0.910), (1.548, 0.921), (1.488, 0.933), (1.427, 0.944), (1.366, 0.952),
                  (1.305, 0.960), (1.245, 0.968), (1.184, 0.981)])
COWL_C = (1.184, 0.981)
WS_PROFILE = np.array([(1.184, 0.981), (1.123, 1.020), (1.063, 1.051), (1.002, 1.082), (0.941, 1.117),
                       (0.880, 1.143), (0.820, 1.172), (0.759, 1.201), (0.698, 1.228), (0.638, 1.260),
                       (0.577, 1.286), (0.516, 1.308), (0.455, 1.328), (0.395, 1.348), (0.334, 1.368),
                       (0.290, 1.380), (0.250, 1.391)])
roof_z = pchip([(0.250, 1.391), (0.152, 1.406), (0.0, 1.418), (-0.25, 1.429), (-0.65, 1.431),
                (-0.95, 1.423), (-1.08, 1.412), (-1.17, 1.396)])
RG_PROFILE = np.array([(-1.880, 1.108), (-1.852, 1.121), (-1.791, 1.150), (-1.731, 1.180),
                       (-1.670, 1.209), (-1.609, 1.234), (-1.548, 1.262), (-1.488, 1.287),
                       (-1.427, 1.309), (-1.366, 1.330), (-1.305, 1.348), (-1.245, 1.364),
                       (-1.200, 1.380), (-1.170, 1.396)])
deck_z = pchip([(-1.880, 1.108), (-1.973, 1.100), (-2.034, 1.090), (-2.095, 1.079), (-2.156, 1.071),
                (-2.22, 1.067), (-2.30, 1.066)])
# Roof edge (top of the side-glass band) and the pillar crowns.
roof_edge_y = pchip([(0.36, 0.580), (0.20, 0.571), (0.0, 0.567), (-0.40, 0.564), (-0.80, 0.559),
                     (-1.00, 0.553), (-1.12, 0.547)])
roof_edge_z = pchip([(0.36, 1.372), (0.20, 1.391), (0.0, 1.401), (-0.40, 1.407), (-0.80, 1.402),
                     (-1.00, 1.393), (-1.12, 1.381)])
ROOF_EDGE_FRONT_X, ROOF_EDGE_REAR_X = 0.36, -1.12
# L4 x (station top) -> roof-edge x (pillar fans)
roof_x_of_L4 = lambda x: float(np.interp(-x, [-1.08, -0.20, 0.36, 0.82, 1.92],
                                         [-0.36, -0.02, 0.38, 0.78, 1.12]) * -1)

ARCHES = [(XF, HUB_Z), (XR, HUB_Z)]


def flare(x, z):
    """Small wheel-arch flare bulge, max at the lip, gone 7 cm out."""
    f = 0.0
    for (xc, zc) in ARCHES:
        r = math.hypot(x - xc, z - zc)
        d = r - ARCH_R
        if d < -0.02 or z < 0.17:
            continue
        f = max(f, 0.010 * (1.0 - smoothstep(0.015, 0.075, d)))
    return f


def se_v(u, n):
    u = min(max(u, 0.0), 1.0)
    return (1.0 - u ** n) ** (1.0 / n)


def end_factor(x, z):
    """Plan-view rounding of nose and tail (superellipse corners)."""
    f = 1.0
    xn = nose_x(min(z, 0.80))
    x0 = xn - FRONT_A
    if x > x0:
        f *= se_v((x - x0) / FRONT_A, FRONT_N)
    xt = tail_x(min(z, 1.07))
    x1 = xt + REAR_A
    if x < x1:
        f *= se_v((x1 - x) / REAR_A, REAR_N)
    return f


def corner_u(W, a, n):
    """Superellipse parameter u where the plan outline normal is at 45 degrees."""
    lo, hi = 1e-4, 0.9999
    for _ in range(60):
        u = 0.5 * (lo + hi)
        g = (W / a) * u ** (n - 1) * (1 - u ** n) ** ((1 - n) / n)
        if g < 1:
            lo = u
        else:
            hi = u
    return 0.5 * (lo + hi)


# ----------------------------------------------------------------------------------------------
# Side stations (front corner -> rear corner). Each: bottom point B on the skin edge with a start
# direction, x where it crosses the crease (C) and x where it meets L4 (T).
# ----------------------------------------------------------------------------------------------
def arch_base(xc, side):
    zb = bottom_z(xc + side * ARCH_R)
    dz = HUB_Z - zb
    return xc + side * math.sqrt(ARCH_R ** 2 - dz ** 2), zb


STATIONS = []   # dicts with B, n, Cx, Tx


def st_vert(bx, cx=None, tx=None):
    STATIONS.append(dict(B=v2(bx, bottom_z(bx)), n=v2(0, 1), Cx=bx if cx is None else cx,
                         Tx=bx if tx is None else tx, kind="vert"))


def st_radial(xc, deg, cx, tx):
    th = math.radians(deg)
    d = v2(math.sin(th), math.cos(th))
    STATIONS.append(dict(B=v2(xc, HUB_Z) + d * ARCH_R, n=d, Cx=cx, Tx=tx, kind="arch"))


def st_bisect(xc, side, cx, tx):
    bx, bz = arch_base(xc, side)
    STATIONS.append(dict(B=v2(bx, bz), n=v2(side, 1.0) / math.sqrt(2), Cx=cx, Tx=tx, kind="bis"))


STATIONS.append(dict(kind="corner_f"))                         # 0
st_vert(1.95, 1.955, 1.945)                                    # 1
st_vert(1.84, 1.875, 1.875)                                    # 2
st_bisect(XF, +1, 1.805, 1.805)                                # 3
for deg, cx, tx in [(90, 1.765, 1.755), (67.5, 1.70, 1.69), (45, 1.605, 1.60), (22.5, 1.485, 1.48),
                    (0, 1.35, 1.35), (-22.5, 1.22, 1.215), (-45, 1.10, 1.08), (-67.5, 1.00, 0.98),
                    (-90, 0.92, 0.88)]:
    st_radial(XF, deg, cx, tx)                                 # 4..12  (10 = A-pillar foot)
st_bisect(XF, -1, 0.835, 0.78)                                 # 13
for bx in [0.70, 0.45, 0.20, -0.05, -0.20, -0.36, -0.62]:
    st_vert(bx)                                                # 14..20
st_bisect(XR, +1, -0.84, -0.82)                                # 21
for deg, cx, tx in [(90, -0.92, -0.92), (67.5, -1.00, -1.02), (45, -1.10, -1.13), (22.5, -1.22, -1.25),
                    (0, -1.35, -1.38), (-22.5, -1.48, -1.52), (-45, -1.61, -1.66), (-67.5, -1.74, -1.80),
                    (-90, -1.86, -1.92)]:
    st_radial(XR, deg, cx, tx)                                 # 22..30 (30 = C-pillar foot)
st_bisect(XR, -1, -1.945, -1.965)                              # 31
st_vert(-1.86, -1.99, -2.01)                                   # 32
st_vert(-1.99, -2.04, -2.06)                                   # 33
STATIONS.append(dict(kind="corner_r"))                         # 34
NI = len(STATIONS) - 1
I_COWL, I_RG = 10, 30
NJ = 10
NK = 6
NW = 6
FK = [1.0, 0.93, 0.79, 0.61, 0.41, 0.205, 0.0]        # across-car column fractions (edge -> centre)
TW = [0.0, 0.035, 0.26, 0.52, 0.76, 0.925, 1.0]       # greenhouse row fractions (belt -> roof edge)


def station_rows_xz(B, n, C, T):
    """(x, z) of rows j=0..10 along one station curve."""
    L = np.linalg.norm(C - B)
    tc = v2(0.0, 1.0)
    p1 = B + n * L * 0.38
    p2 = C - tc * L * 0.30
    pts = np.array([bezier(B, p1, p2, C, t) for t in np.linspace(0, 1, 160)])
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    Ltot = float(seg.sum())
    s6 = Ltot - min(0.026, 0.22 * Ltot)
    s1 = min(0.012, 0.10 * Ltot)
    s2 = min(0.034, 0.24 * Ltot)
    s3 = min(0.068, 0.40 * Ltot)
    s4 = s3 + 0.40 * (s6 - s3)
    s5 = s3 + 0.72 * (s6 - s3)
    low, _ = polyline_at(pts, [0.0, s1, s2, s3, s4, s5, s6])
    rows = list(low) + [C]
    for t in (0.36, 0.73):
        rows.append(C + (T - C) * t)
    rows.append(T)
    return rows


def side_depth(x, z, j):
    """Half-width y at side-surface point (x, z) on row j."""
    if j <= 6:
        y = W_low(z) * taper(x) + flare(x, z)
    elif j == 7:
        y = crease_y(x)
    else:
        cy, ly = crease_y(x), L4_y(x)
        t = 0.36 if j == 8 else 0.73
        y = lerp(cy, ly, t) + (0.010 if j == 8 else 0.012)
        if j == 10:
            y = ly
    if j == 10:
        y = L4_y(x)
    return y * end_factor(x, z)


def vertical_rows(x):
    B = v2(x, bottom_z(x))
    C = v2(x, crease_z(x))
    T = v2(x, L4_z(x))
    return station_rows_xz(B, v2(0, 1), C, T)


def corner_rows(front):
    """Corner station: per row, the 45-degree point of that row's plan outline."""
    out = []
    x = 2.08 if front else -2.24
    for j in range(NJ + 1):
        xj = x
        for _ in range(4):
            z = vertical_rows(xj)[j][1]
            W = side_depth(xj if front else xj, z, j) / max(end_factor(xj, z), 1e-6)
            if front:
                a, n = FRONT_A, FRONT_N
                u = corner_u(W, a, n)
                xj = nose_x(min(z, 0.80)) - a + a * u
            else:
                a, n = REAR_A, REAR_N
                u = corner_u(W, a, n)
                xj = tail_x(min(z, 1.07)) + a - a * u
        z = vertical_rows(xj)[j][1]
        y = side_depth(xj, z, j)
        out.append((xj, y, z, W))
    return out


# ----------------------------------------------------------------------------------------------
# Cage construction
# ----------------------------------------------------------------------------------------------
class Reg:
    def __init__(self):
        self.co = []
        self.key = {}

    def add(self, key, co):
        self.key[key] = len(self.co)
        self.co.append(tuple(float(c) for c in co))
        return self.key[key]

    def alias(self, key, other):
        self.key[key] = self.key[other]

    def __getitem__(self, key):
        return self.key[key]

    def pos(self, key):
        return np.array(self.co[self.key[key]])


def build_cage():
    R = Reg()
    corner_f = corner_rows(True)
    corner_r = corner_rows(False)
    # --- side surface
    for i, st in enumerate(STATIONS):
        if st["kind"] == "corner_f":
            for j, (x, y, z, W) in enumerate(corner_f):
                R.add(("S", i, j), (x, y, z))
            continue
        if st["kind"] == "corner_r":
            for j, (x, y, z, W) in enumerate(corner_r):
                R.add(("S", i, j), (x, y, z))
            continue
        C = v2(st["Cx"], crease_z(st["Cx"]))
        T = v2(st["Tx"], L4_z(st["Tx"]))
        rows = station_rows_xz(st["B"], st["n"], C, T)
        for j, p in enumerate(rows):
            x, z = float(p[0]), float(p[1])
            R.add(("S", i, j), (x, side_depth(x, z, j), z))

    # --- front and rear faces: rows keep the corner height; plan = superellipse of that row
    for front, corner, tag, i_c in ((True, corner_f, "F", 0), (False, corner_r, "R", NI)):
        for j in range(NJ + 1):
            xc, yc, zc, W = corner[j]
            for k in range(1, NK + 1):
                y = yc * FK[k]
                if front:
                    v = min(y / W, 1.0)
                    u = (1 - v ** FRONT_N) ** (1 / FRONT_N)
                    x = nose_x(min(zc, 0.80)) - FRONT_A + FRONT_A * u
                    zz = zc
                    if j == NJ:
                        zz = zc + (0.700 - zc) * (1 - FK[k] ** 2)
                else:
                    v = min(y / W, 1.0)
                    u = (1 - v ** REAR_N) ** (1 / REAR_N)
                    x = tail_x(min(zc, 1.07)) + REAR_A - REAR_A * u
                    zz = zc
                    if j == NJ:
                        zz = zc + (1.066 - zc) * (1 - FK[k] ** 2)
                        x = tail_x(min(zz, 1.07)) + REAR_A - REAR_A * u
                if k == NK:
                    y = 0.0
                R.add((tag, k, j), (x, y, zz))
            R.alias((tag, 0, j), ("S", i_c, j))

    # --- top grid aliases
    for i in range(NI + 1):
        R.alias(("T", i, 0), ("S", i, NJ))
    for k in range(1, NK + 1):
        R.alias(("T", 0, k), ("F", k, NJ))
        R.alias(("T", NI, k), ("R", k, NJ))

    # --- greenhouse side band
    def roof_edge_pt(i):
        x = R.pos(("S", i, NJ))[0]
        rx = roof_x_of_L4(x)
        rx = min(max(rx, ROOF_EDGE_REAR_X), ROOF_EDGE_FRONT_X)
        return np.array([rx, roof_edge_y(rx), roof_edge_z(rx)])

    for i in range(I_COWL, I_RG + 1):
        R.alias(("G", i, 0), ("S", i, NJ))
        P0 = R.pos(("S", i, NJ))
        P6 = roof_edge_pt(i)
        if i == I_COWL:
            P6 = np.array([ROOF_EDGE_FRONT_X, roof_edge_y(ROOF_EDGE_FRONT_X), roof_edge_z(ROOF_EDGE_FRONT_X)])
        if i == I_RG:
            P6 = np.array([ROOF_EDGE_REAR_X, roof_edge_y(ROOF_EDGE_REAR_X), roof_edge_z(ROOF_EDGE_REAR_X)])
        d = P6 - P0
        nyz = np.array([0.0, d[2], -d[1]])
        nyz /= np.linalg.norm(nyz)
        bow = 0.016 if i in (I_COWL, I_RG) else 0.011
        for w in range(1, NW + 1):
            t = TW[w]
            p = P0 + d * t + nyz * bow * math.sin(math.pi * t)
            R.add(("G", i, w), p)

    # --- windshield (A-pillar crown -> centre)
    ws_pts = []
    dense = np.array([WS_PROFILE[0] + (WS_PROFILE[-1] - WS_PROFILE[0]) * 0])  # placeholder
    prof = WS_PROFILE
    seg = np.linalg.norm(np.diff(prof, axis=0), axis=1)
    Ltot = seg.sum()
    cen, _ = polyline_at(prof, [t * Ltot for t in TW])
    for w in range(NW + 1):
        R.alias(("W", 0, w), ("G", I_COWL, w))
        A = R.pos(("G", I_COWL, w))
        cx, cz = cen[w]
        for k in range(1, NK + 1):
            f = FK[k]
            x = cx + (A[0] - cx) * f ** 2
            z = cz + (A[2] - cz) * f ** 2.2
            y = A[1] * f
            R.add(("W", k, w), (x, y, z))
    for k in range(1, NK + 1):
        R.alias(("T", I_COWL, k), ("W", k, 0))

    # --- rear glass (C-pillar crown -> centre)
    prof = RG_PROFILE
    seg = np.linalg.norm(np.diff(prof, axis=0), axis=1)
    Ltot = seg.sum()
    cen, _ = polyline_at(prof, [t * Ltot for t in TW])
    for w in range(NW + 1):
        R.alias(("B", 0, w), ("G", I_RG, w))
        A = R.pos(("G", I_RG, w))
        cx, cz = cen[w]
        for k in range(1, NK + 1):
            f = FK[k]
            x = cx + (A[0] - cx) * f ** 2
            z = cz + (A[2] - cz) * f ** 2.2
            y = A[1] * f
            R.add(("B", k, w), (x, y, z))
    for k in range(1, NK + 1):
        R.alias(("T", I_RG, k), ("B", k, 0))

    # --- roof
    for i in range(I_COWL, I_RG + 1):
        R.alias(("O", i, 0), ("G", i, NW))
    for k in range(1, NK + 1):
        R.alias(("O", I_COWL, k), ("W", k, NW))
        R.alias(("O", I_RG, k), ("B", k, NW))
    xe_f = R.pos(("G", I_COWL, NW))[0]
    xe_r = R.pos(("G", I_RG, NW))[0]
    for i in range(I_COWL + 1, I_RG):
        E = R.pos(("G", i, NW))
        tx = (E[0] - xe_f) / (xe_r - xe_f)
        xc = lerp(0.250, -1.170, tx)
        zc = roof_z(xc)
        for k in range(1, NK + 1):
            f = FK[k]
            x = xc + (E[0] - xc) * f ** 2
            z = zc - (zc - E[2]) * f ** 2.6
            R.add(("O", i, k), (x, E[1] * f, z))

    # --- bonnet and deck
    xs_f0 = R.pos(("S", 0, NJ))[0]
    xs_fc = R.pos(("S", I_COWL, NJ))[0]
    xs_r0 = R.pos(("S", I_RG, NJ))[0]
    xs_rc = R.pos(("S", NI, NJ))[0]
    for i in list(range(1, I_COWL)) + list(range(I_RG + 1, NI)):
        P = R.pos(("S", i, NJ))
        if i < I_COWL:
            tx = (P[0] - xs_f0) / (xs_fc - xs_f0)
            xc = lerp(2.207, COWL_C[0], tx)
            zc = bonnet_z(xc)
            pz = 2.6
        else:
            tx = (P[0] - xs_r0) / (xs_rc - xs_r0)
            xc = lerp(-1.880, -2.298, tx)
            zc = deck_z(xc)
            pz = 2.4
        for k in range(1, NK + 1):
            f = FK[k]
            x = xc + (P[0] - xc) * f ** 2
            z = zc - (zc - P[2]) * f ** pz
            R.add(("T", i, k), (x, P[1] * f, z))

    # --- faces
    faces, tags = [], []

    def quad(a, b, c, d, tag):
        faces.append((R[a], R[b], R[c], R[d]))
        tags.append(tag)

    for i in range(NI):
        for j in range(NJ):
            quad(("S", i, j), ("S", i + 1, j), ("S", i + 1, j + 1), ("S", i, j + 1), "side")
    for tag in ("F", "R"):
        for k in range(NK):
            for j in range(NJ):
                quad((tag, k, j), (tag, k, j + 1), (tag, k + 1, j + 1), (tag, k + 1, j), "front" if tag == "F" else "rear")
    for i in range(NI):
        if I_COWL <= i < I_RG:
            continue
        for k in range(NK):
            quad(("T", i, k), ("T", i, k + 1), ("T", i + 1, k + 1), ("T", i + 1, k), "top")
    for i in range(I_COWL, I_RG):
        for w in range(NW):
            quad(("G", i, w), ("G", i + 1, w), ("G", i + 1, w + 1), ("G", i, w + 1), "glassband")
        for k in range(NK):
            quad(("O", i, k), ("O", i, k + 1), ("O", i + 1, k + 1), ("O", i + 1, k), "roof")
    for tag in ("W", "B"):
        for k in range(NK):
            for w in range(NW):
                quad((tag, k, w), (tag, k + 1, w), (tag, k + 1, w + 1), (tag, k, w + 1), "ws" if tag == "W" else "rg")

    # --- crease edges (pairs of keys)
    creases = []
    for i in range(I_COWL, I_RG):
        creases.append((("S", i, NJ), ("S", i + 1, NJ), 0.85))             # belt line (glass base)
    for k in range(NK):
        creases.append((("W", k, 0), ("W", k + 1, 0), 0.9))                # cowl
        creases.append((("B", k, 0), ("B", k + 1, 0), 0.9))                # rear-glass base
    for i in range(NI):
        creases.append((("S", i, 7), ("S", i + 1, 7), 0.55))               # shoulder crease
    for k in range(NK):
        creases.append((("F", k, 7), ("F", k + 1, 7), 0.35))
        creases.append((("R", k, 7), ("R", k + 1, 7), 0.35))
        creases.append((("R", k, 4), ("R", k + 1, 4), 0.7))                 # rear bumper top edge
    for i in range(32, NI):
        creases.append((("S", i, 4), ("S", i + 1, 4), 0.7 * (i - 31) / 3))
    crease_idx = [(R[a], R[b], w) for a, b, w in creases]

    # bottom boundary loop (side j0 + front/rear row 0), ordered for the flange
    bottom = [R[("S", i, 0)] for i in range(NI + 1)]
    front_bottom = [R[("F", k, 0)] for k in range(NK + 1)]
    rear_bottom = [R[("R", k, 0)] for k in range(NK + 1)]
    return R, faces, tags, crease_idx, (bottom, front_bottom, rear_bottom)


def make_body_object(name="Body"):
    R, faces, tags, creases, bottoms = build_cage()
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    verts = [bm.verts.new(c) for c in R.co]
    bm.verts.ensure_lookup_table()
    tag_layer = bm.faces.layers.int.new("zone")
    zone_ids = {"side": 0, "front": 1, "rear": 2, "top": 3, "glassband": 4, "roof": 5, "ws": 6, "rg": 7}
    for f, t in zip(faces, tags):
        try:
            face = bm.faces.new([verts[i] for i in f])
            face[tag_layer] = zone_ids[t]
        except ValueError as e:
            print("FACE FAIL", f, t, e)
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    # make sure normals point outward (side faces should face +y)
    side_faces = [f for f in bm.faces if f[tag_layer] == 0]
    avg = sum((f.normal for f in side_faces), Vector()) / len(side_faces)
    if avg.y < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.normal_update()

    # flange along the open bottom edge (arch lips, sill, bumper lips)
    loop = bottoms[0]
    fb = bottoms[1]
    rb = bottoms[2]
    chain = list(reversed(fb[1:])) + loop + rb[1:]  # front centre -> side -> rear centre
    bm.verts.ensure_lookup_table()
    v_chain = [bm.verts[i] for i in chain]
    inward = []
    for v in v_chain:
        n = Vector((v.normal.x, v.normal.y, 0.0))
        if n.length < 1e-6:
            n = Vector((0, 1, 0))
        n.normalize()
        inward.append(-n)
    # centre verts: force pure x direction so the mirror stays clean
    rings = [v_chain]
    for off, dz in ((0.007, 0.0), (0.055, 0.0)):
        ring = []
        for v, d in zip(v_chain, inward):
            co = v.co + d * off
            if abs(v.co.y) < 1e-6:
                co.y = 0.0
            ring.append(bm.verts.new(co))
        rings.append(ring)
    for a, b in zip(rings[:-1], rings[1:]):
        for m in range(len(v_chain) - 1):
            try:
                face = bm.faces.new((a[m], a[m + 1], b[m + 1], b[m]))
                face[tag_layer] = 8
            except ValueError:
                pass
    bm.normal_update()
    # orient flange faces consistently with neighbours
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    side_faces = [f for f in bm.faces if f[tag_layer] == 0]
    avg = sum((f.normal for f in side_faces), Vector()) / len(side_faces)
    if avg.y < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])

    # creases
    cl = bm.edges.layers.float.get("crease_edge") or bm.edges.layers.float.new("crease_edge")
    bm.verts.ensure_lookup_table()
    for a, b, w in creases:
        e = bm.edges.get((bm.verts[a], bm.verts[b]))
        if e:
            e[cl] = w
    for m in range(len(v_chain) - 1):
        e = bm.edges.get((v_chain[m], v_chain[m + 1]))
        if e:
            e[cl] = 0.75
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    mm = ob.modifiers.new("Mirror", "MIRROR")
    mm.use_axis = (False, True, False)
    mm.use_clip = True
    mm.use_mirror_merge = True
    mm.merge_threshold = 1e-4
    sd = ob.modifiers.new("Subdivision", "SUBSURF")
    sd.levels = 2
    sd.render_levels = 3
    sd.quality = 3
    sd.use_creases = True
    return ob, len(me.vertices), len(me.polygons)


# ----------------------------------------------------------------------------------------------
# Projected details: outlines drawn in a blueprint view plane, triangulated, ray-cast onto the
# evaluated body and lifted off it by a few millimetres.
# ----------------------------------------------------------------------------------------------
def resample_loop(pts, step):
    pts = [np.array(p, float) for p in pts]
    out = []
    n = len(pts)
    for k in range(n):
        a, b = pts[k], pts[(k + 1) % n]
        m = max(1, int(math.ceil(np.linalg.norm(b - a) / step)))
        for t in range(m):
            out.append(a + (b - a) * t / m)
    return out


def chaikin(pts, it=2, closed=True):
    p = [np.array(q, float) for q in pts]
    for _ in range(it):
        q = []
        n = len(p)
        rng = range(n) if closed else range(n - 1)
        if not closed:
            q.append(p[0])
        for k in rng:
            a, b = p[k], p[(k + 1) % n]
            q.append(0.75 * a + 0.25 * b)
            q.append(0.25 * a + 0.75 * b)
        if not closed:
            q.append(p[-1])
        p = q
    return p


def poly_area(pts):
    a = 0.0
    for k in range(len(pts)):
        x0, y0 = pts[k]
        x1, y1 = pts[(k + 1) % len(pts)]
        a += x0 * y1 - x1 * y0
    return 0.5 * a


def point_in_poly(p, poly):
    x, y = p
    inside = False
    n = len(poly)
    for k in range(n):
        x0, y0 = poly[k]
        x1, y1 = poly[(k + 1) % n]
        if (y0 > y) != (y1 > y):
            xi = x0 + (y - y0) * (x1 - x0) / (y1 - y0)
            if xi > x:
                inside = not inside
    return inside


def offset_poly(pts, d):
    """Miter offset of a closed polygon (d > 0 grows it), miters capped."""
    P = [np.array(p, float) for p in pts]
    if poly_area(P) < 0:
        P = P[::-1]
    n = len(P)
    out = []
    for k in range(n):
        a, b, c = P[k - 1], P[k], P[(k + 1) % n]
        e1 = b - a
        e2 = c - b
        n1 = np.array([e1[1], -e1[0]]) / max(np.linalg.norm(e1), 1e-9)
        n2 = np.array([e2[1], -e2[0]]) / max(np.linalg.norm(e2), 1e-9)
        m = n1 + n2
        ml = np.linalg.norm(m)
        if ml < 1e-6:
            m = n1
        else:
            m = m / ml
        s = 1.0 / max(np.dot(m, n1), 0.35)
        out.append(b + m * d * s)
    return out


def clip_poly_x(poly, xmin=-1e9, xmax=1e9):
    def clip(pts, keep, inter):
        out = []
        n = len(pts)
        for k in range(n):
            a, b = pts[k], pts[(k + 1) % n]
            ka, kb = keep(a), keep(b)
            if ka:
                out.append(a)
            if ka != kb:
                out.append(inter(a, b))
        return out

    def ix(xc):
        return lambda a, b: a + (b - a) * ((xc - a[0]) / (b[0] - a[0]))
    p = [np.array(q, float) for q in poly]
    p = clip(p, lambda q: q[0] >= xmin, ix(xmin))
    p = clip(p, lambda q: q[0] <= xmax, ix(xmax))
    return p


def strip_poly(line, width):
    """Closed outline of a polyline strip of given width."""
    L = [np.array(p, float) for p in line]
    left, right = [], []
    for k in range(len(L)):
        a = L[max(k - 1, 0)]
        b = L[min(k + 1, len(L) - 1)]
        t = b - a
        t /= max(np.linalg.norm(t), 1e-9)
        nrm = np.array([-t[1], t[0]])
        left.append(L[k] + nrm * width / 2)
        right.append(L[k] - nrm * width / 2)
    return left + right[::-1]


class Projector:
    def __init__(self, body):
        dg = bpy.context.evaluated_depsgraph_get()
        sd = body.modifiers["Subdivision"]
        old = sd.levels
        sd.levels = sd.render_levels
        dg.update()
        ev = body.evaluated_get(dg)
        me = ev.to_mesh()
        self.verts = [v.co.copy() for v in me.vertices]
        self.polys = [tuple(p.vertices) for p in me.polygons]
        self.zone = None
        ev.to_mesh_clear()
        self.bvh = BVHTree.FromPolygons(self.verts, self.polys)
        sd.levels = old

    def cast(self, origin, direction):
        loc, nrm, idx, dist = self.bvh.ray_cast(Vector(origin), Vector(direction), 20.0)
        return loc, nrm


VIEW_RAY = {
    # outline coords (a, b) -> ray origin and direction
    "side": lambda a, b: ((a, 3.0, b), (0, -1, 0)),
    "front": lambda a, b: ((5.0, a, b), (-1, 0, 0)),
    "rear": lambda a, b: ((-5.0, a, b), (1, 0, 0)),
    "top": lambda a, b: ((a, b, 4.0), (0, 0, -1)),
}


def project_patch(proj, name, outline, view, offset, mat, mirror=False, step=0.012, smooth_it=0,
                  thickness=0.0):
    poly = chaikin(outline, smooth_it) if smooth_it else [np.array(p, float) for p in outline]
    if poly_area(poly) < 0:
        poly = poly[::-1]
    loop = resample_loop(poly, step)
    xs = [p[0] for p in loop]
    ys = [p[1] for p in loop]
    pts = [Vector((float(p[0]), float(p[1]))) for p in loop]
    nb = len(pts)
    g = step * 1.6
    for gx in np.arange(min(xs) + g / 2, max(xs), g):
        for gy in np.arange(min(ys) + g / 2, max(ys), g):
            if point_in_poly((gx, gy), loop):
                # keep away from the boundary to avoid slivers
                dmin = min(math.hypot(gx - q[0], gy - q[1]) for q in loop[::3])
                if dmin > step * 0.7:
                    pts.append(Vector((float(gx), float(gy))))
    res = delaunay_2d_cdt(pts, [], [list(range(nb))], 1, 1e-6)
    vco, _, faces = res[0], res[1], res[2]
    bm = bmesh.new()
    bv = []
    ok = []
    for p in vco:
        o, d = VIEW_RAY[view](p.x, p.y)
        loc, nrm = proj.cast(o, d)
        if loc is None:
            bv.append(bm.verts.new((0, 0, 0)))
            ok.append(False)
            continue
        if nrm.dot(Vector(d)) > 0:
            nrm = -nrm
        bv.append(bm.verts.new(loc + nrm * offset))
        ok.append(True)
    for f in faces:
        if all(ok[i] for i in f) and len(set(f)) >= 3:
            try:
                bm.faces.new([bv[i] for i in f])
            except ValueError:
                pass
    for v, k in zip(bv, ok):
        if not k:
            bm.verts.remove(v)
    bm.normal_update()
    # outward normals: compare with ray direction
    o, d = VIEW_RAY[view](0, 0)
    for f in bm.faces:
        if f.normal.dot(Vector(d)) > 0:
            f.normal_flip()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if thickness:
        so = ob.modifiers.new("Solidify", "SOLIDIFY")
        so.thickness = thickness
        so.offset = -1
    if mirror:
        mm = ob.modifiers.new("Mirror", "MIRROR")
        mm.use_axis = (False, True, False)
    return ob


def rrect(x0, x1, y0, y1, r, n=4):
    """Rounded rectangle outline."""
    pts = []
    for (cx, cy, a0) in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180), (x1 - r, y0 + r, 270)):
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


DLO = [(0.987, 0.950), (0.80, 0.940), (0.592, 0.934), (0.364, 0.947), (0.0, 0.968), (-0.395, 0.990),
       (-0.774, 1.006), (-1.078, 1.021), (-1.25, 1.045), (-1.404, 1.089), (-1.351, 1.127), (-1.230, 1.203),
       (-1.078, 1.279), (-0.926, 1.309), (-0.774, 1.326), (-0.546, 1.352), (-0.167, 1.350), (0.137, 1.336),
       (0.364, 1.292), (0.516, 1.233), (0.668, 1.142), (0.820, 1.062)]


def build_details(body, mats):
    proj = Projector(body)
    obs = []
    P = lambda *a, **k: obs.append(project_patch(proj, *a, **k))
    # --- side glass: black surround (whole daylight opening incl. B-pillar), then three panes
    P("DLO_Surround", offset_poly(DLO, 0.010), "side", 0.0025, mats["gloss_black"], mirror=True, smooth_it=1)
    panes = [("Glass_FrontDoor", -0.172, 2.0), ("Glass_RearDoor", -0.915, -0.352), ("Glass_Quarter", -2.0, -0.930)]
    for nm, a, b in panes:
        poly = clip_poly_x(DLO, a, b)
        poly = offset_poly(poly, -0.009)
        P(nm, poly, "side", 0.0045, mats["glass"], mirror=True, smooth_it=1)
    # --- windshield and rear glass
    ws = [(-0.700, 0.995), (0.700, 0.995), (0.662, 1.10), (0.605, 1.22), (0.548, 1.318), (0.50, 1.338),
          (-0.50, 1.338), (-0.548, 1.318), (-0.605, 1.22), (-0.662, 1.10)]
    P("Windshield_Surround", offset_poly(ws, 0.014), "front", 0.0025, mats["gloss_black"], smooth_it=1)
    P("Windshield", ws, "front", 0.0045, mats["glass"], smooth_it=1)
    rg = [(-0.630, 1.122), (0.630, 1.122), (0.600, 1.22), (0.565, 1.32), (0.53, 1.352), (-0.53, 1.352),
          (-0.565, 1.32), (-0.600, 1.22)]
    P("RearGlass_Surround", offset_poly(rg, 0.012), "rear", 0.0025, mats["gloss_black"], smooth_it=1)
    P("RearGlass", rg, "rear", 0.0045, mats["glass"], smooth_it=1)
    # --- headlamps: front piece + side piece (between the crease row and the bonnet shut line)
    hl = [(0.467, 0.706), (0.60, 0.737), (0.770, 0.768), (0.778, 0.73), (0.752, 0.66), (0.70, 0.598),
          (0.64, 0.558), (0.58, 0.598), (0.52, 0.630), (0.467, 0.650)]
    P("Headlamp_Front", hl, "front", 0.004, mats["lamp_clear"], mirror=True, smooth_it=1, step=0.008)
    xs = np.linspace(2.06, 1.68, 12)
    side_hl = [(x, L4_z(x) - 0.010) for x in xs] + [(x, crease_z(x) + 0.006) for x in xs[::-1]]
    P("Headlamp_Side", side_hl, "side", 0.004, mats["lamp_clear"], mirror=True, smooth_it=1, step=0.008)
    led = strip_poly(chaikin([(0.485, 0.693), (0.60, 0.721), (0.755, 0.752)], 2, False), 0.008)
    P("LED_Front", led, "front", 0.006, mats["lamp_led"], mirror=True, step=0.004)
    xs2 = np.linspace(2.04, 1.72, 9)
    P("LED_Side", strip_poly([(x, L4_z(x) - 0.020) for x in xs2], 0.007), "side", 0.006, mats["lamp_led"],
      mirror=True, step=0.004)
    # --- grille, intakes, lip
    P("Grille_UpperSlot", [(-0.295, 0.668), (0.295, 0.668), (0.27, 0.622), (-0.27, 0.622)], "front", 0.003,
      mats["gloss_black"], smooth_it=1)
    grille = [(-0.37, 0.575), (0.37, 0.575), (0.455, 0.43), (0.49, 0.31), (0.465, 0.258), (-0.465, 0.258),
              (-0.49, 0.31), (-0.455, 0.43)]
    P("Grille_Lower", grille, "front", 0.003, mats["black"], smooth_it=1)
    P("Intake_Corner", [(0.53, 0.468), (0.785, 0.468), (0.80, 0.30), (0.775, 0.252), (0.58, 0.252), (0.535, 0.30)],
      "front", 0.003, mats["black"], mirror=True, smooth_it=1)
    P("Front_Lip", [(-0.74, 0.236), (0.74, 0.236), (0.74, 0.214), (-0.74, 0.214)], "front", 0.003, mats["black"])
    P("Plate_Front", rrect(-0.26, 0.26, 0.31, 0.42, 0.01), "front", 0.008, mats["plate"])
    # --- rear: tail lamps (rear + side piece), bar, plate, diffuser, reflectors
    tl = [(0.376, 0.945), (0.55, 0.955), (0.70, 0.966), (0.765, 0.955), (0.778, 0.90), (0.745, 0.842),
          (0.66, 0.816), (0.58, 0.842), (0.50, 0.872), (0.376, 0.902)]
    P("TailLamp_Rear", tl, "rear", 0.004, mats["lamp_red"], mirror=True, smooth_it=1, step=0.008)
    side_tl = [(-1.784, 0.832), (-1.86, 0.950), (-2.0, 0.956), (-2.20, 0.950), (-2.26, 0.94), (-2.26, 0.858),
               (-2.10, 0.853), (-1.95, 0.849)]
    P("TailLamp_Side", side_tl, "side", 0.004, mats["lamp_red"], mirror=True, smooth_it=1, step=0.008)
    glow = strip_poly(chaikin([(0.40, 0.928), (0.60, 0.940), (0.735, 0.946), (0.755, 0.905), (0.73, 0.86)], 2,
                              False), 0.008)
    P("TailGlow_Rear", glow, "rear", 0.006, mats["lamp_red_glow"], mirror=True, step=0.004)
    P("TailGlow_Side", strip_poly([(-1.87, 0.936), (-2.05, 0.940), (-2.24, 0.934)], 0.008), "side", 0.006,
      mats["lamp_red_glow"], mirror=True, step=0.004)
    P("Rear_Bar", [(-0.38, 0.915), (0.38, 0.915), (0.38, 0.904), (-0.38, 0.904)], "rear", 0.004, mats["lamp_red"])
    P("Plate_Rear_Recess", rrect(-0.37, 0.37, 0.64, 0.86, 0.04), "rear", 0.0025, mats["black"])
    P("Plate_Rear", rrect(-0.26, 0.26, 0.665, 0.775, 0.01), "rear", 0.006, mats["plate"])
    P("Diffuser", [(-0.62, 0.37), (0.62, 0.37), (0.70, 0.30), (0.72, 0.262), (-0.72, 0.262), (-0.70, 0.30)],
      "rear", 0.003, mats["black"], smooth_it=1)
    P("Reflector", rrect(0.770, 0.792, 0.33, 0.50, 0.008), "rear", 0.004, mats["lamp_red"], mirror=True)
    # --- shut lines and small parts on the side
    lines = [
        [(0.925, 0.945), (0.890, 0.80), (0.882, 0.40), (0.872, 0.300), (0.84, 0.272), (0.0, 0.272)],
        [(-0.198, 0.975), (-0.212, 0.85), (-0.222, 0.40), (-0.226, 0.272)],
        [(-1.26, 1.035), (-1.232, 0.915), (-1.08, 0.66), (-0.948, 0.42), (-0.932, 0.290), (-0.90, 0.272), (0.0, 0.272)],
        [(1.665, 0.748), (1.61, 0.700), (1.565, 0.668)],
        [(-1.79, 0.832), (-1.70, 0.74), (-1.655, 0.700)],
    ]
    rear_lines = [[(-0.52, 0.880), (-0.52, 0.665), (-0.495, 0.636), (0.495, 0.636), (0.52, 0.665), (0.52, 0.880)]]
    for k, ln in enumerate(rear_lines):
        P(f"ShutLine_Rear{k}", strip_poly(chaikin(ln, 2, False), 0.004), "rear", 0.0012, mats["shut"], step=0.004)
    for k, ln in enumerate(lines):
        P(f"ShutLine_{k}", strip_poly(chaikin(ln, 2, False), 0.004), "side", 0.0012, mats["shut"], mirror=True,
          step=0.004)
    fuel = rrect(-1.556, -1.366, 0.853, 1.010, 0.02)
    h = len(fuel) // 2
    for k, part in enumerate((fuel[:h + 1], fuel[h:] + [fuel[0]])):
        P(f"FuelDoor_{k}", strip_poly(part, 0.004), "side", 0.0012, mats["shut"], mirror=True, step=0.004)
    P("Handle_Front", rrect(-0.140, 0.0, 0.812, 0.842, 0.014), "side", 0.007, mats["paint"], mirror=True,
      step=0.006)
    P("Handle_Rear", rrect(-1.100, -0.960, 0.866, 0.896, 0.014), "side", 0.007, mats["paint"], mirror=True,
      step=0.006)
    return obs


def build_mirrors(mats):
    """Door mirror: subdivided box head on a short arm (left; mirrored copy on the right)."""
    bm = bmesh.new()
    # head cage: 4 x 3 x 3 lattice
    xs = [0.60, 0.66, 0.74, 0.80]
    ys = [0.86, 0.955, 1.045]
    zs = [0.918, 0.990, 1.062]
    grid = {}
    for i, x in enumerate(xs):
        for j, y in enumerate(ys):
            for k, z in enumerate(zs):
                # taper: front (x high) narrower and lower, outer end rounder
                xx = x - 0.03 * (y - 0.86) / 0.175
                zz = z - 0.012 * (i / 3.0)
                grid[(i, j, k)] = (xx, y, zz)
    me = bpy.data.meshes.new("MirrorHead")
    verts, faces, index = [], [], {}

    def vid(key):
        if key not in index:
            index[key] = len(verts)
            verts.append(grid[key])
        return index[key]
    ni, nj, nk = len(xs), len(ys), len(zs)
    for i in range(ni - 1):
        for j in range(nj - 1):
            for k in (0, nk - 1):
                q = [vid((i, j, k)), vid((i + 1, j, k)), vid((i + 1, j + 1, k)), vid((i, j + 1, k))]
                faces.append(q if k else q[::-1])
    for i in range(ni - 1):
        for k in range(nk - 1):
            for j in (0, nj - 1):
                q = [vid((i, j, k)), vid((i, j, k + 1)), vid((i + 1, j, k + 1)), vid((i + 1, j, k))]
                faces.append(q if j else q[::-1])
    for j in range(nj - 1):
        for k in range(nk - 1):
            for i in (0, ni - 1):
                q = [vid((i, j, k)), vid((i, j + 1, k)), vid((i, j + 1, k + 1)), vid((i, j, k + 1))]
                faces.append(q if i else q[::-1])
    me.from_pydata(verts, [], faces)
    me.validate()
    bm2 = bmesh.new()
    bm2.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm2, faces=bm2.faces[:])
    bm2.to_mesh(me)
    bm2.free()
    for p in me.polygons:
        p.use_smooth = True
    me.materials.append(mats["paint"])
    me.materials.append(mats["gloss_black"])
    # rear face (mirror glass side, -x) gets the black material
    for p in me.polygons:
        if p.normal.x < -0.7:
            p.material_index = 1
    # arm
    arm = bpy.data.meshes.new("MirrorArm")
    av = [(0.86, 0.74, 0.925), (0.76, 0.74, 0.925), (0.76, 0.74, 0.965), (0.86, 0.74, 0.955),
          (0.80, 0.88, 0.945), (0.68, 0.88, 0.945), (0.68, 0.88, 0.985), (0.80, 0.88, 0.980)]
    arm.from_pydata(av, [], [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)])
    arm.materials.append(mats["gloss_black"])
    # shark-fin antenna on the roof centre (blueprint: x -1.06..-1.20, top 1.453 m)
    fin = bpy.data.meshes.new("Antenna")
    zr = roof_z(-1.10) - 0.004
    fv = [(-1.04, -0.03, zr), (-1.21, -0.035, zr), (-1.21, 0.035, zr), (-1.04, 0.03, zr),
          (-1.13, -0.012, 1.452), (-1.19, -0.014, 1.455), (-1.19, 0.014, 1.455), (-1.13, 0.012, 1.452)]
    fin.from_pydata(fv, [], [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    fin.materials.append(mats["gloss_black"])
    fo = bpy.data.objects.new("Antenna", fin)
    bpy.context.scene.collection.objects.link(fo)
    sdf = fo.modifiers.new("Subdivision", "SUBSURF")
    sdf.levels = 2
    sdf.render_levels = 2
    obs = [fo]
    for side in (1, -1):
        for m_, nm in ((me, "Mirror_Head"), (arm, "Mirror_Arm")):
            ob = bpy.data.objects.new(nm + ("_L" if side > 0 else "_R"), m_)
            if side < 0:
                ob.scale = (1, -1, 1)
            bpy.context.scene.collection.objects.link(ob)
            if m_ is me:
                sd = ob.modifiers.new("Subdivision", "SUBSURF")
                sd.levels = 2
                sd.render_levels = 3
            else:
                bv = ob.modifiers.new("Bevel", "BEVEL")
                bv.width = 0.008
                bv.segments = 3
            obs.append(ob)
    return obs


# ----------------------------------------------------------------------------------------------
# Wheels
# ----------------------------------------------------------------------------------------------
def lathe(profile, segs, name):
    """profile: list of (r, y) around the Y axis -> closed-loop mesh rings."""
    bm = bmesh.new()
    rings = []
    for s in range(segs):
        a = 2 * math.pi * s / segs
        ca, sa = math.cos(a), math.sin(a)
        rings.append([bm.verts.new((r * ca, y, r * sa)) for (r, y) in profile])
    for s in range(segs):
        r0, r1 = rings[s], rings[(s + 1) % segs]
        for m in range(len(profile) - 1):
            bm.faces.new((r0[m], r0[m + 1], r1[m + 1], r1[m]))
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    return me


def tyre_mesh():
    R0, W = TYRE_R, 0.236
    rim_r = 17 * 0.0254 / 2 + 0.012
    prof = []
    # inner bead -> inner sidewall -> tread -> outer sidewall -> outer bead (y outward = +)
    for t in np.linspace(0, 1, 7):
        prof.append((lerp(rim_r, R0 - 0.035, t ** 0.9), -W / 2 + 0.006 * math.sin(math.pi * t) - 0.004 * t))
    for t in np.linspace(0, 1, 9)[1:-1]:
        a = lerp(-0.5 * math.pi, 0.5 * math.pi, t)
        prof.append((R0 - 0.035 + 0.035 * math.cos(a) ** 0.35, (W / 2 - 0.004) * math.sin(a)))
    for t in np.linspace(0, 1, 7):
        prof.append((lerp(R0 - 0.035, rim_r, t ** 1.1), W / 2 - 0.004 * (1 - t) + 0.006 * math.sin(math.pi * t)))
    return lathe(prof, 72, "Tyre")


def rim_mesh():
    """Rim barrel + lip + 10 twin-spoke face (multi-spoke alloy like the blueprint), facing +y."""
    rr = 17 * 0.0254 / 2
    bm = bmesh.new()
    segs = 80
    prof = [(rr - 0.010, -0.10), (rr, -0.095), (rr, 0.070), (rr + 0.006, 0.092), (rr - 0.004, 0.100),
            (rr - 0.020, 0.094)]
    me_b = lathe(prof, segs, "RimBarrel")
    bm.from_mesh(me_b)
    bpy.data.meshes.remove(me_b)
    # hub disc
    hub = [(0.0, 0.085), (0.045, 0.085), (0.060, 0.080), (0.075, 0.070)]
    me_h = lathe(hub, 40, "Hub")
    bm.from_mesh(me_h)
    bpy.data.meshes.remove(me_h)
    # spokes: 10 pairs; each spoke a tapered extruded quad strip from hub to rim
    for p in range(10):
        base = 2 * math.pi * p / 10
        for side in (-1, 1):
            a0 = base + side * 0.055
            a1 = base + side * 0.20
            w0, w1 = 0.018, 0.012
            pts = []
            for (r, a, w, y) in ((0.065, a0, w0, 0.080), (rr - 0.012, a1, w1, 0.074)):
                ca, sa = math.cos(a), math.sin(a)
                tx, tz = -sa, ca
                pts.append(((r * ca - tx * w, y, r * sa - tz * w), (r * ca + tx * w, y, r * sa + tz * w)))
            (a_, b_), (c_, d_) = pts
            vs = [bm.verts.new(c) for c in (a_, b_, d_, c_)]
            back = [bm.verts.new((c[0], c[1] - 0.030, c[2])) for c in (a_, b_, d_, c_)]
            bm.faces.new(vs)
            for m in range(4):
                bm.faces.new((vs[m], back[m], back[(m + 1) % 4], vs[(m + 1) % 4]))
    bm.normal_update()
    me = bpy.data.meshes.new("Rim")
    bm.to_mesh(me)
    bm.free()
    return me


def build_liners(mats):
    """Black wheel-well tubs and an underbody tray so nothing is see-through."""
    obs = []
    for xc in (XF, XR):
        bm = bmesh.new()
        segs = 28
        r = ARCH_R + 0.03
        ys = (0.42, 0.90)
        rings = []
        for s in range(segs + 1):
            a = math.radians(-100 + 200 * s / segs)
            x, z = xc + r * math.sin(a), HUB_Z + r * math.cos(a)
            z = max(z, 0.16)
            rings.append([bm.verts.new((x, y, z)) for y in ys])
        for s in range(segs):
            bm.faces.new((rings[s][0], rings[s + 1][0], rings[s + 1][1], rings[s][1]))
        # inner wall
        cap = [rings[s][0] for s in range(segs + 1)]
        c = bm.verts.new((xc, ys[0], 0.16))
        for s in range(segs):
            bm.faces.new((c, cap[s + 1], cap[s]))
        me = bpy.data.meshes.new("WheelWell")
        bm.to_mesh(me)
        bm.free()
        me.materials.append(mats["black"])
        for side in (1, -1):
            ob = bpy.data.objects.new("WheelWell", me)
            if side < 0:
                ob.scale = (1, -1, 1)
            bpy.context.scene.collection.objects.link(ob)
            obs.append(ob)
    me = bpy.data.meshes.new("Underbody")
    xs = np.linspace(tail_x(0.26) + 0.08, nose_x(0.26) - 0.08, 60)
    half = [(float(x), max(0.05, W_low(0.21) * end_factor(x, 0.26) - 0.07)) for x in xs]
    vs = [(x, y, 0.205) for x, y in half] + [(x, -y, 0.205) for x, y in half[::-1]]
    me.from_pydata(vs, [], [list(range(len(vs)))])
    me.materials.append(mats["black"])
    ob = bpy.data.objects.new("Underbody", me)
    bpy.context.scene.collection.objects.link(ob)
    obs.append(ob)
    return obs


def build_wheels(mats):
    tyre = tyre_mesh()
    rim = rim_mesh()
    tyre.materials.append(mats["rubber"])
    rim.materials.append(mats["alloy"])
    disc = lathe([(0.0, 0.040), (17 * 0.0254 / 2 - 0.004, 0.040)], 48, "WheelInner")
    disc.materials.append(mats["brake"])
    obs = []
    for (x, side, tag) in ((XF, 1, "FL"), (XR, 1, "RL"), (XF, -1, "FR"), (XR, -1, "RR")):
        for me, nm in ((tyre, "Tyre"), (rim, "Rim"), (disc, "Inner")):
            ob = bpy.data.objects.new(f"Wheel_{tag}_{nm}", me)
            ob.location = (x, side * TRACK_Y, HUB_Z)
            if side < 0:
                ob.rotation_euler = (0, 0, math.pi)
            bpy.context.scene.collection.objects.link(ob)
            obs.append(ob)
    return obs


# ----------------------------------------------------------------------------------------------
# Materials, world, lights
# ----------------------------------------------------------------------------------------------
def principled(name, color, rough=0.5, metal=0.0, coat=0.0, coat_rough=0.03, emission=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if coat:
        b.inputs["Coat Weight"].default_value = coat
        b.inputs["Coat Roughness"].default_value = coat_rough
    if emission:
        b.inputs["Emission Color"].default_value = (*emission[0], 1)
        b.inputs["Emission Strength"].default_value = emission[1]
    m.diffuse_color = (*color, 1)
    return m


def make_materials():
    return {
        "paint": principled("Paint_Red", (0.42, 0.025, 0.03), rough=0.32, metal=0.15, coat=1.0),
        "black": principled("Plastic_Black", (0.018, 0.018, 0.02), rough=0.55),
        "gloss_black": principled("Gloss_Black", (0.01, 0.01, 0.012), rough=0.12, coat=0.6),
        "glass": principled("Glass_Tinted", (0.012, 0.014, 0.017), rough=0.04, coat=1.0, coat_rough=0.0),
        "rubber": principled("Rubber", (0.025, 0.025, 0.025), rough=0.8),
        "alloy": principled("Alloy", (0.62, 0.63, 0.65), rough=0.28, metal=1.0),
        "chrome": principled("Chrome", (0.8, 0.8, 0.82), rough=0.08, metal=1.0),
        "lamp_clear": principled("Lamp_Housing", (0.10, 0.105, 0.11), rough=0.12, metal=0.9, coat=1.0, coat_rough=0.0),
        "lamp_led": principled("Lamp_LED", (1.0, 1.0, 1.0), rough=0.2, emission=((1.0, 0.97, 0.92), 4.0)),
        "lamp_red": principled("Lamp_Red", (0.07, 0.0, 0.004), rough=0.05, coat=1.0, coat_rough=0.0),
        "lamp_red_glow": principled("Lamp_Red_Glow", (0.6, 0.0, 0.0), rough=0.2, emission=((1.0, 0.02, 0.02), 3.0)),
        "brake": principled("Wheel_Inner", (0.035, 0.035, 0.038), rough=0.6, metal=0.3),
        "lamp_amber": principled("Lamp_Amber", (0.8, 0.35, 0.02), rough=0.1, coat=1.0),
        "shut": principled("ShutLine_Dark", (0.02, 0.012, 0.012), rough=0.6),
        "plate": principled("Plate_Blank", (0.75, 0.75, 0.74), rough=0.4),
        "ground": principled("Ground", (0.32, 0.31, 0.30), rough=0.9),
    }


def make_world(kind="sky"):
    w = bpy.data.worlds.new("SkyGradient")
    bpy.context.scene.world = w
    w.use_nodes = True
    nt = w.node_tree
    for n in list(nt.nodes):
        if n.type != "OUTPUT_WORLD":
            nt.nodes.remove(n)
    out = next(n for n in nt.nodes if n.type == "OUTPUT_WORLD")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    bg = nt.nodes.new("ShaderNodeBackground")
    mr = nt.nodes.new("ShaderNodeMapRange")       # world "Generated" z is the view direction, -1..1
    mr.inputs["From Min"].default_value = -1.0
    mr.inputs["From Max"].default_value = 1.0
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
    nt.links.new(mr.outputs["Result"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs[0], out.inputs[0])
    els = ramp.color_ramp.elements
    if kind == "sky":
        # Generated z in world is the view direction z in [-1, 1] mapped to [0, 1]
        els[0].position = 0.0
        els[0].color = (0.06, 0.055, 0.05, 1)
        els[1].position = 1.0
        els[1].color = (0.20, 0.38, 0.75, 1)
        e = els.new(0.47)
        e.color = (0.16, 0.15, 0.14, 1)
        e = els.new(0.505)
        e.color = (0.95, 0.95, 0.97, 1)
        e = els.new(0.56)
        e.color = (0.58, 0.70, 0.92, 1)
        bg.inputs["Strength"].default_value = 1.0
    else:
        # zebra: horizontal light bands for reflection-line checks
        ramp.color_ramp.interpolation = "CONSTANT"
        els[0].position = 0.0
        els[0].color = (0.02, 0.02, 0.02, 1)
        els[1].position = 1.0
        els[1].color = (0.02, 0.02, 0.02, 1)
        for k in range(29):
            p = 0.28 + k * 0.02
            e = els.new(p)
            e.color = (1, 1, 1, 1) if k % 2 == 0 else (0.02, 0.02, 0.02, 1)
        bg.inputs["Strength"].default_value = 1.2
    return w


def add_sun():
    sd = bpy.data.lights.new("Sun", "SUN")
    sd.energy = 3.2
    sd.angle = math.radians(2.0)
    so = bpy.data.objects.new("Sun", sd)
    so.rotation_euler = (math.radians(48), math.radians(8), math.radians(35))
    bpy.context.scene.collection.objects.link(so)
    return so


def add_ground(mats):
    me = bpy.data.meshes.new("Ground")
    s = 40
    me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    ob = bpy.data.objects.new("Ground", me)
    me.materials.append(mats["ground"])
    bpy.context.scene.collection.objects.link(ob)
    return ob


# ----------------------------------------------------------------------------------------------
# Image helpers (numpy <-> bpy images; Blender has no PIL)
# ----------------------------------------------------------------------------------------------
def load_rgba(path):
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    bpy.data.images.remove(img)
    return a.reshape(h, w, 4)[::-1].copy()     # top-down rows


def save_rgba(arr, path):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=2)
    img = bpy.data.images.new("tmp_save", w, h, alpha=True)
    img.pixels.foreach_set(np.ascontiguousarray(arr[::-1], np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def resize_nn(arr, f):
    return np.repeat(np.repeat(arr, f, axis=0), f, axis=1)


def resize_bilinear(arr, nh, nw):
    h, w = arr.shape[:2]
    ys = np.linspace(0, h - 1, nh)
    xs = np.linspace(0, w - 1, nw)
    y0 = np.floor(ys).astype(int)
    x0 = np.floor(xs).astype(int)
    y1 = np.minimum(y0 + 1, h - 1)
    x1 = np.minimum(x0 + 1, w - 1)
    wy = (ys - y0)[:, None, None]
    wx = (xs - x0)[None, :, None]
    a = arr[y0][:, x0]
    b = arr[y0][:, x1]
    c = arr[y1][:, x0]
    d = arr[y1][:, x1]
    return (a * (1 - wx) + b * wx) * (1 - wy) + (c * (1 - wx) + d * wx) * wy


def downsample(arr, f):
    h, w = arr.shape[:2]
    return arr[:h - h % f, :w - w % f].reshape(h // f, f, w // f, f, -1).mean(axis=(1, 3))


# ----------------------------------------------------------------------------------------------
# Blueprint crops, reference empties, silhouette masks
# ----------------------------------------------------------------------------------------------
BP = None


def blueprint():
    global BP
    if BP is None:
        BP = load_rgba(BP_PATH)
    return BP


def crop_views():
    bp = blueprint()
    for name, V in VIEWS.items():
        x0, y0, x1, y1 = V["box"]
        save_rgba(bp[y0:y1, x0:x1], f"{OUT}/blueprint/{name}.png")


def view_frame(name):
    """World-space centre (h, v) and size (w_m, h_m) of a crop."""
    x0, y0, x1, y1 = VIEWS[name]["box"]
    h0, h1 = VIEWS[name]["h"](x0), VIEWS[name]["h"](x1)
    v0, v1 = VIEWS[name]["v"](y0), VIEWS[name]["v"](y1)
    return (0.5 * (h0 + h1), 0.5 * (v0 + v1)), (abs(h1 - h0), abs(v1 - v0)), (x1 - x0, y1 - y0)


AXES = {
    # camera / image orientation: columns (right, up, toward-viewer)
    "side":  ((-1, 0, 0), (0, 0, 1), (0, 1, 0)),
    "front": ((0, 1, 0), (0, 0, 1), (1, 0, 0)),
    "rear":  ((0, -1, 0), (0, 0, 1), (-1, 0, 0)),
    "top":   ((-1, 0, 0), (0, 1, 0), (0, 0, 1)),
}


def frame_matrix(name, centre_h, centre_v, dist):
    r, u, t = (Vector(a) for a in AXES[name])
    if name == "side":
        loc = Vector((centre_h, 0, centre_v)) + t * dist
    elif name in ("front", "rear"):
        loc = Vector((0, centre_h if name == "front" else -centre_h, centre_v)) + t * dist
    else:
        loc = Vector((centre_h, centre_v, 0)) + t * dist
    m = Matrix((r, u, t)).transposed().to_4x4()
    m.translation = loc
    return m


def add_reference_empties():
    col = bpy.data.collections.new("Blueprint")
    bpy.context.scene.collection.children.link(col)
    for name in VIEWS:
        img = bpy.data.images.load(f"{OUT}/blueprint/{name}.png", check_existing=True)
        (ch, cv), (wm, hm), _ = view_frame(name)
        e = bpy.data.objects.new(f"BP_{name}", None)
        e.empty_display_type = "IMAGE"
        e.data = img
        e.empty_display_size = max(wm, hm)
        e.matrix_world = frame_matrix(name, ch, cv, -3.0)
        e.use_empty_image_alpha = True
        e.color[3] = 0.5
        col.objects.link(e)


def bp_silhouette(name):
    """Car silhouette mask of one blueprint view: flood background + white halo from the border."""
    bp = blueprint()
    x0, y0, x1, y1 = VIEWS[name]["box"]
    c = bp[y0:y1, x0:x1, :3] * 255
    # passable = background, white halo and the light half of the outline anti-aliasing;
    # the silhouette edge is then the middle of the black outline stroke
    bg = np.array([236, 233, 229])
    passable = (np.abs(c - bg).max(axis=2) < 14) | (c.min(axis=2) > 236)
    m = fill_holes(~flood_from_border(passable))
    e = m.copy()                      # peel the outer anti-alias pixel
    e[1:] &= m[:-1]
    e[:-1] &= m[1:]
    e[:, 1:] &= m[:, :-1]
    e[:, :-1] &= m[:, 1:]
    return e


def flood_from_border(passable):
    seen = np.zeros_like(passable)
    seen[0, :] = passable[0, :]
    seen[-1, :] = passable[-1, :]
    seen[:, 0] = passable[:, 0]
    seen[:, -1] = passable[:, -1]
    while True:
        g = seen.copy()
        g[1:] |= seen[:-1]
        g[:-1] |= seen[1:]
        g[:, 1:] |= seen[:, :-1]
        g[:, :-1] |= seen[:, 1:]
        g &= passable
        if (g == seen).all():
            break
        seen = g
    return seen


def fill_holes(mask):
    return ~flood_from_border(~mask)


def contour(mask):
    e = mask.copy()
    e[1:] &= mask[:-1]
    e[:-1] &= mask[1:]
    e[:, 1:] &= mask[:, :-1]
    e[:, :-1] &= mask[:, 1:]
    return mask & ~e


def contour_dist(a_pts, b_pts):
    out = np.empty(len(a_pts))
    for s in range(0, len(a_pts), 2000):
        d = np.sqrt(((a_pts[s:s + 2000, None, :] - b_pts[None, :, :]) ** 2).sum(-1))
        out[s:s + 2000] = d.min(axis=1)
    return out


# ----------------------------------------------------------------------------------------------
# Rendering
# ----------------------------------------------------------------------------------------------
def set_engine(sc, eng):
    try:
        sc.render.engine = eng
    except TypeError as e:
        print("engine", eng, "not accepted:", e)


def ortho_camera(name, view, centre, size_m, dist=12.0):
    cd = bpy.data.cameras.new(name)
    cd.type = "ORTHO"
    cd.ortho_scale = size_m
    cd.clip_end = 100
    co = bpy.data.objects.new(name, cd)
    co.matrix_world = frame_matrix(view, centre[0], centre[1], dist)
    bpy.context.scene.collection.objects.link(co)
    return co


def persp_camera(name, loc, target, lens=50):
    cd = bpy.data.cameras.new(name)
    cd.lens = lens
    cd.clip_end = 200
    co = bpy.data.objects.new(name, cd)
    co.location = loc
    d = Vector(target) - Vector(loc)
    co.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(co)
    return co


def render(cam, path, rx, ry, engine="BLENDER_EEVEE", transparent=False, samples=32):
    sc = bpy.context.scene
    sc.camera = cam
    set_engine(sc, engine)
    sc.render.resolution_x = rx
    sc.render.resolution_y = ry
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = transparent
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    if engine == "BLENDER_EEVEE":
        try:
            sc.eevee.taa_render_samples = samples
        except Exception:
            pass
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


def silhouette_render(view, objs, path, scale):
    """Flat white-on-transparent ortho render of objs, at blueprint px * scale."""
    (ch, cv), (wm, hm), (wp, hp) = view_frame(view)
    cam = ortho_camera(f"Cam_sil_{view}", view, (ch, cv), wm)
    sc = bpy.context.scene
    hidden = []
    for ob in sc.objects:
        if ob.type in ("MESH", "CURVE") and ob not in objs:
            if not ob.hide_render:
                ob.hide_render = True
                hidden.append(ob)
    set_engine(sc, "BLENDER_WORKBENCH")
    sc.display.shading.light = "FLAT"
    sc.display.shading.color_type = "SINGLE"
    sc.display.shading.single_color = (1, 1, 1)
    render(cam, path, wp * scale, hp * scale, engine="BLENDER_WORKBENCH", transparent=True)
    for ob in hidden:
        ob.hide_render = False
    bpy.data.objects.remove(cam)
    return load_rgba(path)


def shaded_ortho(view, path, scale, engine="BLENDER_WORKBENCH"):
    (ch, cv), (wm, hm), (wp, hp) = view_frame(view)
    cam = ortho_camera(f"Cam_sh_{view}", view, (ch, cv), wm)
    sc = bpy.context.scene
    if engine == "BLENDER_WORKBENCH":
        sc.display.shading.light = "STUDIO"
        sc.display.shading.color_type = "MATERIAL"
    gh = bpy.data.objects.get("Ground")
    if gh:
        gh.hide_render = True
    render(cam, path, wp * scale, hp * scale, engine=engine, transparent=True)
    if gh:
        gh.hide_render = False
    bpy.data.objects.remove(cam)
    return load_rgba(path)


def fit_check(objs, tag=""):
    """Silhouette deviation per view + overlay sheet."""
    sc_px = 3
    report = []
    panels = []
    for view in ("side", "front", "rear"):
        sil = silhouette_render(view, objs, f"{OUT}/_tmp_sil_{view}.png", sc_px)
        model_mask = fill_holes(downsample(sil[..., 3:4], sc_px)[..., 0] > 0.5)
        bp_mask = bp_silhouette(view)
        cm, cb = contour(model_mask), contour(bp_mask)
        pm = np.argwhere(cm).astype(float)
        pb = np.argwhere(cb).astype(float)
        d_bm = contour_dist(pb, pm) * S
        d_mb = contour_dist(pm, pb) * S
        dsym = np.concatenate([d_bm, d_mb])
        xor = (model_mask ^ bp_mask).sum() / max(bp_mask.sum(), 1)
        line = (f"{view:5s}: contour deviation mean {dsym.mean()*100:.1f} cm, 90% {np.percentile(dsym, 90)*100:.1f} cm,"
                f" max {dsym.max()*100:.1f} cm; area mismatch {xor*100:.1f}%")
        report.append(line)
        print(line)
        worst_b = pb[np.argsort(d_bm)[-3:]]
        worst_m = pm[np.argsort(d_mb)[-3:]]
        print("   worst bp pts (row,col)", worst_b.tolist(), " worst model pts", worst_m.tolist())
        dbg = np.zeros(model_mask.shape + (3,), np.float32)
        dbg[..., 0] = model_mask
        dbg[..., 2] = bp_mask
        save_rgba(dbg, f"{OUT}/_dbg_mask_{view}.png")
        # overlay panel: blueprint (x3) + semi-transparent shaded model + model outline in red
        x0, y0, x1, y1 = VIEWS[view]["box"]
        base = blueprint()[y0:y1, x0:x1, :3]
        base = resize_bilinear(base, (y1 - y0) * sc_px, (x1 - x0) * sc_px)
        shade = shaded_ortho(view, f"{OUT}/_tmp_sh_{view}.png", sc_px, engine="BLENDER_EEVEE")
        a = shade[..., 3:4] * 0.55
        pan = base * (1 - a) + shade[..., :3] * a
        cmb = contour(sil[..., 3] > 0.5)
        cmb = cmb | np.roll(cmb, 1, 0) | np.roll(cmb, 1, 1)
        pan[cmb] = (0.95, 0.05, 0.05)
        bcont = resize_nn(cb, sc_px)
        bcont = bcont & (np.indices(bcont.shape).sum(0) % 2 == 0)
        pan[bcont] = (0.05, 0.35, 0.95)
        panels.append(pan)
    # stack: side on top, front + rear below
    side = panels[0]
    fr = np.concatenate([panels[1], np.ones((panels[1].shape[0], 30, 3)), panels[2]], axis=1)
    W = max(side.shape[1], fr.shape[1])

    def padw(p):
        return np.concatenate([p, np.ones((p.shape[0], W - p.shape[1], 3))], axis=1)
    sheet = np.concatenate([padw(side), np.ones((30, W, 3)), padw(fr)], axis=0)
    save_rgba(sheet.astype(np.float32), f"{OUT}/fit_check{tag}.png")
    for v in ("side", "front", "rear"):
        for p in (f"{OUT}/_tmp_sil_{v}.png", f"{OUT}/_tmp_sh_{v}.png"):
            if os.path.exists(p):
                os.remove(p)
    return report


LABELS = {
    "front34": "Front 3/4", "rear34": "Rear 3/4", "side": "Side", "top": "Top", "front": "Front",
    "rear": "Rear", "above11m": "Worker view: 11 m away, 55 deg down (4th-floor plank)",
    "detail_front": "Front detail", "detail_rear": "Rear detail",
}


def add_label(cam, text, res):
    cu = bpy.data.curves.new("Label", "FONT")
    cu.body = text
    cu.size = 0.0105 * 50.0 / cam.data.lens
    ob = bpy.data.objects.new("Label_" + cam.name, cu)
    m = bpy.data.materials.get("LabelInk") or principled("LabelInk", (0.0, 0.0, 0.0), rough=1.0)
    cu.materials.append(m)
    ob.parent = cam
    half_w = 0.5 * 36.0 / cam.data.lens * 0.5
    half_h = half_w * res[1] / res[0]
    ob.location = (-half_w * 0.95, half_h * 0.80, -0.5)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    w, h = ob.dimensions.x, cu.size
    # light backing card so the label reads on glass or dark paint
    pm = bpy.data.meshes.new("LabelCard")
    x0, x1 = -0.12 * h, w + 0.12 * h
    y0, y1 = -0.35 * h, 0.95 * h
    pm.from_pydata([(x0, y0, -0.001), (x1, y0, -0.001), (x1, y1, -0.001), (x0, y1, -0.001)], [], [(0, 1, 2, 3)])
    card_m = bpy.data.materials.get("LabelCard")
    if card_m is None:
        card_m = principled("LabelCard", (1.0, 1.0, 1.0), rough=1.0, emission=((1.0, 1.0, 1.0), 0.9))
    pm.materials.append(card_m)
    card = bpy.data.objects.new("LabelCard_" + cam.name, pm)
    card.parent = ob
    bpy.context.scene.collection.objects.link(card)
    for o in (ob, card):
        for attr in ("visible_shadow", "visible_glossy", "visible_diffuse", "visible_transmission"):
            setattr(o, attr, False)
    return [ob, card]


def review_renders(tag, zebra=False, views=None, labels=False):
    sc = bpy.context.scene
    res = (800, 520)
    cams = {
        "front34": ((6.2, 4.6, 1.7), (0.15, 0, 0.62), 50),
        "rear34": ((-6.0, 4.8, 1.9), (-0.2, 0, 0.62), 50),
        "side": ((0.0, 12.4, 0.75), (0.0, 0, 0.66), 85),
        "top": ((0.0, 0.0, 13.0), (0.0, 0, 0.0), 85),
        "front": ((7.4, 0.0, 0.80), (0, 0, 0.66), 85),
        "rear": ((-7.4, 0.0, 0.85), (0, 0, 0.66), 85),
        "above11m": ((3.6, 5.2, 9.5), (0.0, 0.0, 0.5), 50),
        "detail_front": ((3.9, 2.6, 1.05), (1.55, 0.35, 0.62), 50),
        "detail_rear": ((-3.9, 2.7, 1.25), (-1.6, 0.30, 0.75), 50),
    }
    out = {}
    for nm, (loc, tgt, lens) in cams.items():
        if views and nm not in views:
            continue
        cam = persp_camera(f"Cam_{nm}", loc, tgt, lens)
        if nm == "top":
            cam.rotation_euler = (0, 0, 0)
        lab = add_label(cam, LABELS[nm], res) if labels else []
        p = f"{OUT}/_r_{tag}_{nm}.png"
        render(cam, p, *res, engine="BLENDER_EEVEE", samples=64 if not QUICK else 16)
        for o in lab:
            bpy.data.objects.remove(o)
        out[nm] = p
    return out


def make_sheet(paths, cols, out, gap=12):
    ims = [load_rgba(p)[..., :3] for p in paths]
    h = max(i.shape[0] for i in ims)
    w = max(i.shape[1] for i in ims)
    rows = []
    for r in range(0, len(ims), cols):
        row = []
        for c in range(cols):
            k = r + c
            im = ims[k] if k < len(ims) else np.ones((h, w, 3), np.float32)
            pad = np.ones((h, w, 3), np.float32)
            pad[:im.shape[0], :im.shape[1]] = im
            row.append(pad)
            if c < cols - 1:
                row.append(np.ones((h, gap, 3), np.float32))
        rows.append(np.concatenate(row, axis=1))
        rows.append(np.ones((gap, rows[-1].shape[1], 3), np.float32))
    save_rgba(np.concatenate(rows[:-1], axis=0), out)


# ----------------------------------------------------------------------------------------------
def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in sc.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"


def main():
    t0 = time.time()
    reset_scene()
    os.makedirs(OUT + "/blueprint", exist_ok=True)
    crop_views()
    add_reference_empties()
    mats = make_materials()
    body, nv, nf = make_body_object()
    body.data.materials.append(mats["paint"])
    wheels = build_wheels(mats) + build_liners(mats)
    mirrors = build_mirrors(mats)
    print(f"CAGE half: {nv} verts, {nf} faces")
    details = build_details(body, mats)
    make_world("sky")
    add_sun()
    add_ground(mats)
    if STAGE == "zebra":
        for ob in details:
            ob.hide_render = True
        bpy.data.objects["Ground"].hide_render = True
        make_world("zebra")
        b = next(n for n in mats["paint"].node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (0.05, 0.005, 0.005, 1)
        b.inputs["Roughness"].default_value = 0.02
        b.inputs["Metallic"].default_value = 0.0
        b.inputs["Coat Weight"].default_value = 0.0
        r = review_renders("zebra", views=["front34", "rear34", "side", "above11m", "front", "rear"])
        make_sheet([r[k] for k in ("front34", "rear34", "side", "above11m", "front", "rear")], 3,
                   f"{OUT}/_zebra_sheet.png")
        for p in r.values():
            os.remove(p)
        return
    rep = fit_check([body] + wheels + mirrors, tag="")
    with open(OUT + "/fit_report.txt", "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(rep) + "\n")
    # measurements of the evaluated (subdivided, mirrored) body
    dg = bpy.context.evaluated_depsgraph_get()
    sd = body.modifiers["Subdivision"]
    sd.levels = sd.render_levels
    dg.update()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.array([v.co[:] for v in me.vertices])
    nsub = len(me.polygons)
    ev.to_mesh_clear()
    sd.levels = 2
    dg.update()
    e2 = body.evaluated_get(dg)
    nsub2 = len(e2.to_mesh().polygons)
    e2.to_mesh_clear()
    # whole-car face count at viewport levels (everything that renders except ground and world)
    ntot = 0
    for ob in bpy.context.scene.objects:
        if ob.type == "MESH" and ob.name != "Ground" and not ob.hide_render:
            e3 = ob.evaluated_get(dg)
            ntot += len(e3.to_mesh().polygons)
            e3.to_mesh_clear()
    mco = []
    for ob in mirrors:
        e = ob.evaluated_get(dg)
        m2 = e.to_mesh()
        mco += [tuple(ob.matrix_world @ v.co) for v in m2.vertices]
        e.to_mesh_clear()
    mco = np.array(mco)
    dims = [
        f"cage (half, before mirror): {nv} verts, {nf} quads (incl. lip flange)",
        f"subdivided body (mirrored): level 2 {nsub2} faces, level {sd.render_levels} {nsub} faces",
        f"whole car incl. glass, details, wheels, mirrors, liners (viewport levels): {ntot} faces",
        f"body length {co[:,0].max()-co[:,0].min():.3f} m (spec 4.630), width {co[:,1].max()-co[:,1].min():.3f} m"
        f" (spec 1.780), width over mirrors {mco[:,1].max()-mco[:,1].min():.3f} m, roof height {co[:,2].max():.3f} m"
        f" (spec 1.435), wheelbase {WB:.3f} m, tyre diameter {2*TYRE_R:.3f} m",
        f"front overhang {co[:,0].max()-XF:.3f} m, rear overhang {XR-co[:,0].min():.3f} m",
    ]
    print("\n".join(dims))
    with open(OUT + "/fit_report.txt", "a", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(dims) + "\n")
    if STAGE in ("fit", "full"):
        r = review_renders("wip", labels=(STAGE == "full"))
        order = ("front34", "rear34", "side", "top", "front", "rear", "above11m", "detail_front", "detail_rear")
        make_sheet([r[k] for k in order], 3, f"{OUT}/review_sheet.png" if STAGE == "full" else f"{OUT}/_wip_sheet.png")
        for p in r.values():
            os.remove(p)
    sc = bpy.context.scene
    set_engine(sc, "BLENDER_EEVEE")
    sc.render.film_transparent = False
    sc.render.resolution_x, sc.render.resolution_y = 1600, 1040
    cam34 = bpy.data.objects.get("Cam_front34")
    if cam34:
        sc.camera = cam34
    bpy.context.preferences.filepaths.save_version = 0
    for p in ("side", "front", "rear"):
        if os.path.exists(f"{OUT}/_dbg_mask_{p}.png"):
            os.remove(f"{OUT}/_dbg_mask_{p}.png")
    bpy.ops.wm.save_as_mainfile(filepath=OUT + "/sedan_blueprint.blend")
    print("DONE in %.1fs" % (time.time() - t0))


main()
