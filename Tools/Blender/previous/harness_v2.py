# Builds the fall-arrest harness of the Working at Height film and the pallet stack it lies on, in Blender, from code,
# and exports them as FBX for Unity.
# Run: blender -b --factory-startup --python Tools/Blender/harness.py -- <project root> [--sheet <prefix>] [--quick]
# Output: Logs/blender/harness_staging/Harness.fbx, PalletStack.fbx (six euro pallets, the harness at hip height as in
# DESIGN section 5), HarnessAtlas.png; preview renders Logs/blender/<sheet>_*.png
# (default prefix harness_v1). --quick renders only, no FBX.
#
# The harness lies where it was dropped: a loose heap of webbing on the top pallet. It is a full-body harness: two
# shoulder straps from a dorsal D-ring on a black back plate, a back strap down to the sub-pelvic strap, a chest strap
# with a two-part buckle, a waist belt with a frame buckle, two leg loops with two-part buckles and adjusters on the
# shoulder straps. No lanyard (DESIGN: the dangling lanyard was dropped by the user).
#
# Webbing is a ribbon 45 mm wide and 2.5 mm thick (top, bottom and both edges) laid along authored paths. The heap is
# stacked with a height field: straps are dropped one after the other, each station rests on what lies under it (straps
# already dropped, or the strap's own earlier part where a loop crosses itself), and slopes are limited so a strap
# drapes over a crossing instead of stepping. Hardware sits on its strap and later straps lie over it.
#
# One material, one texture: HarnessAtlas.png (512 x 512). Alpha is smoothness, as in the palette kits.
#   u 0.00-0.25  webbing, repeating along v (0.5 m of webbing per texture height): yellow with black edge stripes, twill
#                ribs, grime, mud, oil stains, cement specks
#   u 0.25-0.50  the same webbing with zigzag stitching (the sewn ends next to buckles and the D-ring)
#   u 0.50-0.875 wet pallet wood, three board variants 64 px wide, a 1.2 m board along the full height
#   u 0.875-1.0  small cells (32 px): steel, dark and worn steel, rust, black plastic, end grain, yarn
# Units are metres; front is -Y in Blender, which the FBX export turns into Unity +Z. Origins: harness at the bottom
# centre of the heap, pallet stacks on the ground at their centre. Generic shapes, no brands.
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0] if ARGS and not ARGS[0].startswith("--") else os.getcwd()
OUT = os.path.join(ROOT, "Logs", "blender", "harness_staging")
PREVIEW = os.path.join(ROOT, "Logs", "blender")
SHEET = ARGS[ARGS.index("--sheet") + 1] if "--sheet" in ARGS else "harness_v2"
QUICK = "--quick" in ARGS
os.makedirs(OUT, exist_ok=True)

TEX = 512
WEB_W, WEB_T = 0.045, 0.003          # webbing width and thickness
WEB_LEN = 0.5                          # metres of webbing per texture height
U_PLAIN = (3 / TEX, 125 / TEX)         # webbing columns, a few pixels inside so mipmaps do not bleed
U_STITCH = (131 / TEX, 253 / TEX)
WOOD_X0, WOOD_STRIP = 256, 64          # three 64 px board strips from x 256
CELL_X0, CELL = 448, 32                # small cells: two columns of 32 px from x 448
CELLS = {
    # name: (sRGB colour, smoothness, grime amount)
    "steel": ((0.40, 0.40, 0.39), 0.40, 0.45),
    "steel_dark": ((0.24, 0.24, 0.25), 0.35, 0.35),
    "steel_worn": ((0.47, 0.46, 0.43), 0.42, 0.4),
    "rust": ((0.36, 0.19, 0.10), 0.15, 0.2),
    "plastic": ((0.05, 0.05, 0.055), 0.35, 0.3),
    "endgrain": ((0.19, 0.13, 0.08), 0.35, 0.2),
    "yarn": ((0.55, 0.43, 0.17), 0.08, 0.5),
    "web_end": ((0.46, 0.37, 0.16), 0.10, 0.5),
}
CELL_NAMES = list(CELLS)


def cell_rect(name):
    i = CELL_NAMES.index(name)
    cx, cy = CELL_X0 + (i % 2) * CELL, (i // 2) * CELL
    return cx, cy


def cell_uv(name, jitter=(0.0, 0.0)):
    """UV inside a cell: the centre, moved by jitter (-1..1) up to 10 px so a part shows the cell's grime."""
    cx, cy = cell_rect(name)
    return ((cx + CELL / 2 + jitter[0] * 10) / TEX, (cy + CELL / 2 + jitter[1] * 10) / TEX)


# ---------------------------------------------------------------- texture
def pnoise(h, w, sy, sx, seed, power=2.2):
    """Tileable noise (both axes) from a random spectrum; sy, sx are feature counts across the image. 0..1."""
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * h / sy
    fx = np.fft.fftfreq(w)[None, :] * w / sx
    amp = 1.0 / (1.0 + fx ** 2 + fy ** 2) ** (power / 2)
    amp[0, 0] = 0
    spec = amp * (rng.normal(size=(h, w)) + 1j * rng.normal(size=(h, w)))
    n = np.real(np.fft.ifft2(spec))
    n = (n - n.min()) / (n.max() - n.min())
    return n


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def webbing_tex(seed, stitched):
    """128 x 512 webbing, rows = v (along the strap), columns = u (across). Returns rgb (h, w, 3), alpha (h, w)."""
    h, w = TEX, 128
    y, x = np.mgrid[0:h, 0:w].astype(np.float64)
    u = (x + 0.5) / w
    # Dirty ochre rather than new safety yellow: the colour is already faded and greyed.
    base = np.array([0.74, 0.56, 0.16])
    rgb = np.ones((h, w, 3)) * base
    # Thin woven edge stripes inside the webbing (the outer 5 % stays yellow, so there is no dark rim).
    rag = pnoise(h, w, 64, 4, seed + 1) * 0.012
    edge = ((u > 0.055) & (u < 0.095 + rag)) | ((u < 0.945) & (u > 0.905 - rag))
    rgb[edge] = (0.20, 0.18, 0.14)
    # Twill: ribs across the strap and a fine diagonal.
    rib = 0.92 + 0.08 * np.sin(2 * np.pi * y / 3.0)
    diag = 0.96 + 0.04 * np.sin(2 * np.pi * (x * 0.9 + y) / 4.0)
    rgb *= (rib * diag)[..., None]
    alpha = np.full((h, w), 0.12)
    edge_w = np.minimum(u, 1 - u)
    # Worn, sun-faded stretches: paler and greyer.
    fade = smoothstep(0.45, 0.75, pnoise(h, w, 3, 1.5, seed + 10))
    lum = rgb.mean(axis=2, keepdims=True)
    rgb = rgb * (1 - 0.55 * fade[..., None]) + (lum * 0.95 + 0.06) * (0.55 * fade[..., None])
    # Ground-in grime everywhere, worse in broad patches and at the edges.
    g = pnoise(h, w, 6, 2, seed + 2)
    g2 = pnoise(h, w, 24, 6, seed + 3)
    grime = np.clip(0.55 + 0.45 * g + 0.25 * g2 - edge_w * 0.4, 0, 1)
    dirt_col = np.array([0.30, 0.26, 0.19])
    rgb = rgb * (1 - 0.55 * grime[..., None]) + dirt_col * (0.38 * grime[..., None])
    # Grey cement dust caked into the weave.
    cd = pnoise(h, w, 5, 2, seed + 11) * 0.7 + pnoise(h, w, 40, 10, seed + 12) * 0.3
    dust = smoothstep(0.58, 0.75, cd) * 0.6
    rgb = rgb * (1 - dust[..., None]) + np.array([0.47, 0.46, 0.43]) * dust[..., None]
    alpha = alpha * (1 - dust) + 0.04 * dust
    # Brown mud smears.
    m = pnoise(h, w, 5, 2, seed + 4) * 0.8 + pnoise(h, w, 30, 8, seed + 5) * 0.2
    mud = smoothstep(0.56, 0.72, m) * 0.85
    rgb = rgb * (1 - mud[..., None]) + np.array([0.33, 0.25, 0.15]) * mud[..., None]
    alpha = alpha * (1 - mud) + 0.10 * mud
    # Oil and grease: large dark stains with a soaked core and a soft rim, slightly shiny.
    o = pnoise(h, w, 4, 2, seed + 6) * 0.85 + pnoise(h, w, 24, 6, seed + 7) * 0.15
    oil = smoothstep(0.58, 0.76, o)
    rgb = rgb * (1 - oil[..., None] * 0.88) + np.array([0.07, 0.055, 0.035]) * (oil[..., None] * 0.88)
    alpha = alpha * (1 - oil) + 0.55 * oil
    # Cement specks.
    rng = np.random.default_rng(seed + 8)
    for _ in range(40):
        cy_, cx_, r = rng.uniform(0, h), rng.uniform(0, w), rng.uniform(0.6, 1.8)
        d = np.sqrt(np.minimum(abs(y - cy_), h - abs(y - cy_)) ** 2 + (x - cx_) ** 2 * 0.15)
        k = d < r
        rgb[k] = rgb[k] * 0.4 + np.array([0.52, 0.51, 0.48]) * 0.6
        alpha[k] = 0.05
    # Fuzz: loose fibres lighten the surface a little in streaks along the strap.
    fz = pnoise(h, w, 2, 40, seed + 9)
    rgb *= (0.94 + 0.12 * fz)[..., None]
    if stitched:
        # Two zigzag seams and two straight seams in dark thread, as at every sewn end.
        thread = np.array([0.12, 0.11, 0.10])
        period = 36.0
        for lo, hi in ((0.18, 0.48), (0.52, 0.82)):
            phase = (y % period) / period
            tri = np.abs(2 * phase - 1)               # 0..1..0 along each period
            ux = lo + (hi - lo) * tri
            line = np.abs(u - ux) * w < 1.3
            dash = (y % 5) < 3.5
            rgb[line & dash] = thread
            alpha[line & dash] = 0.2
        for us in (0.15, 0.85):
            line = (np.abs(u - us) * w < 1.0) & ((y % 6) < 4)
            rgb[line] = thread
    return np.clip(rgb, 0, 1), alpha


def wood_tex(seed, wetness):
    """64 x 512 board strip (rows along the board): weathered, wet pine with grain, knots and nails."""
    h, w = TEX, WOOD_STRIP
    y, x = np.mgrid[0:h, 0:w].astype(np.float64)
    grain = pnoise(h, w, 3, 24, seed, power=1.6)
    fine = pnoise(h, w, 8, 40, seed + 1, power=1.2)
    base = np.array([0.40, 0.31, 0.21]) * (1 - wetness * 0.35)
    grey = np.array([0.42, 0.40, 0.36])
    weather = pnoise(h, w, 4, 3, seed + 2)
    rgb = base * (0.78 + 0.32 * grain[..., None] + 0.10 * fine[..., None])
    rgb = rgb * (1 - 0.35 * weather[..., None]) + grey * (0.35 * weather[..., None]) * (1 - wetness * 0.5)
    wet = smoothstep(0.35, 0.75, pnoise(h, w, 3, 2, seed + 3)) * wetness
    rgb *= (1 - 0.40 * wet)[..., None]
    alpha = 0.18 + 0.35 * wet
    rng = np.random.default_rng(seed + 4)
    for _ in range(2):
        ky, kx = rng.uniform(40, h - 40), rng.uniform(12, w - 12)
        d = np.sqrt(((y - ky) / 9) ** 2 + ((x - kx) / 5) ** 2)
        rgb *= (1 - 0.55 * np.exp(-d ** 2))[..., None]
    # Mud and concrete dust towards the ends.
    ends = np.minimum(y, h - y) / h
    dust = smoothstep(0.12, 0.0, ends) * pnoise(h, w, 10, 4, seed + 5)
    rgb = rgb * (1 - 0.4 * dust[..., None]) + np.array([0.45, 0.43, 0.40]) * (0.4 * dust[..., None])
    # Nail heads over the blocks (both ends and the middle).
    for vy in (0.045, 0.5, 0.955):
        for ux in (0.25, 0.5, 0.75):
            d = np.sqrt((y - vy * h) ** 2 + (x - ux * w) ** 2)
            k = d < 2.2
            rgb[k] = (0.16, 0.15, 0.14)
            alpha[k] = 0.4
    return np.clip(rgb, 0, 1), alpha


def cell_tex(name):
    (r, g, b), sm, grime = CELLS[name]
    n = pnoise(CELL, CELL, 3, 3, hash(name) % 1000)
    rgb = np.ones((CELL, CELL, 3)) * np.array([r, g, b])
    rgb *= (1 - grime * n)[..., None]
    alpha = np.full((CELL, CELL), sm) * (1 - 0.5 * grime * n)
    if name.startswith("steel"):
        rng = np.random.default_rng(len(name))
        for _ in range(2):
            yy, xx = rng.integers(2, CELL - 2, 2)
            rgb[max(0, yy - 1):yy + 1, max(0, xx - 1):xx + 2] = (0.33, 0.18, 0.09)
    return rgb, alpha


def write_atlas():
    rgb = np.zeros((TEX, TEX, 3))
    alpha = np.zeros((TEX, TEX))
    c, a = webbing_tex(11, False)
    rgb[:, 0:128], alpha[:, 0:128] = c, a
    c, a = webbing_tex(11, True)      # same dirt as the plain column, so a sewn section joins without a seam
    rgb[:, 128:256], alpha[:, 128:256] = c, a
    for k, wet in enumerate((0.45, 0.8, 1.0)):
        c, a = wood_tex(40 + k * 7, wet)
        x0 = WOOD_X0 + k * WOOD_STRIP
        rgb[:, x0:x0 + WOOD_STRIP], alpha[:, x0:x0 + WOOD_STRIP] = c, a
    for name in CELL_NAMES:
        cx, cy = cell_rect(name)
        c, a = cell_tex(name)
        rgb[cy:cy + CELL, cx:cx + CELL], alpha[cy:cy + CELL, cx:cx + CELL] = c, a
    # Rows here run with v (row 0 = v 0, the bottom of the image in Blender's pixel order).
    img = bpy.data.images.new("HarnessAtlas", TEX, TEX, alpha=True)
    px = np.concatenate([rgb, alpha[..., None]], axis=2).astype(np.float32)
    img.pixels = px.ravel()
    img.filepath_raw = os.path.join(OUT, "HarnessAtlas.png")
    img.file_format = "PNG"
    img.save()
    return img


# ---------------------------------------------------------------- mesh builder with per-corner UVs
class Mesh:
    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def face(self, verts, uvs, normal=None):
        """A face; if normal is given the winding is flipped where needed so the face points that way."""
        if normal is not None:
            a, b, c = (v.co for v in verts[:3])
            if (b - a).cross(c - a).dot(Vector(normal)) < 0:
                verts, uvs = list(reversed(verts)), list(reversed(uvs))
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv
        return f

    def v(self, co):
        return self.bm.verts.new(co)

    def to_object(self, name, sharp=40.0):
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for p in mesh.polygons:
            p.use_smooth = True
        mesh.set_sharp_from_angle(angle=math.radians(sharp))
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def box_uv(m, centre, size, yaw, uv_fn):
    """A box; uv_fn(face_axis, corner_local) -> uv for each corner (face_axis: 0 x, 1 y, 2 z, sign in ±)."""
    c = Vector(centre)
    R = Matrix.Rotation(yaw, 3, "Z")
    hs = Vector(size) / 2
    corners = {}
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                loc = Vector((sx * hs.x, sy * hs.y, sz * hs.z))
                corners[(sx, sy, sz)] = (m.v(c + R @ loc), loc)
    for axis in range(3):
        for sgn in (-1, 1):
            o = [i for i in range(3) if i != axis]
            quad = []
            for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                key = [0, 0, 0]
                key[axis], key[o[0]], key[o[1]] = sgn, a, b
                quad.append(corners[tuple(key)])
            n = Vector((0, 0, 0))
            n[axis] = sgn
            m.face([q[0] for q in quad], [uv_fn(axis, sgn, q[1]) for q in quad], R @ n)


# ---------------------------------------------------------------- pallets
PAL_L, PAL_W, PAL_H = 1.2, 0.8, 0.144


def euro_pallet(m, z0, dx, dy, yaw, rng):
    """EUR pallet 1200 x 800 x 144: three bottom boards and five top boards along the length, three cross boards,
    nine blocks. Boards use one of the three wood strips; their end grain is the end-grain cell."""
    def board(cx, cy, cz, sx, sy, sz, along):
        strip = rng.randrange(3)
        flip = rng.random() < 0.5
        u0 = (WOOD_X0 + strip * WOOD_STRIP + 3) / TEX
        u1 = (WOOD_X0 + strip * WOOD_STRIP + WOOD_STRIP - 3) / TEX
        length = (sx, sy, sz)[along]
        v_off = rng.uniform(0, max(0.0, 1 - length / PAL_L))
        jit = (rng.uniform(-1, 1), rng.uniform(-1, 1))

        def uv(axis, sgn, loc):
            if axis == along:
                return cell_uv("endgrain", jit)
            hs = (sx / 2, sy / 2, sz / 2)
            t = (loc[along] / hs[along] + 1) / 2                  # 0..1 along the board
            other = [i for i in range(3) if i not in (axis, along)][0]
            s = (loc[other] / hs[other] + 1) / 2                  # 0..1 across this face
            if flip:
                t = 1 - t
            return (u0 + (u1 - u0) * s, v_off + t * length / PAL_L)
        R = Matrix.Rotation(yaw, 3, "Z")
        box_uv(m, Vector((dx, dy, 0)) + R @ Vector((cx, cy, cz)), (sx, sy, sz), yaw, uv)

    hx, hy = PAL_L / 2, PAL_W / 2
    ys = (-hy + 0.0725, 0.0, hy - 0.0725)
    for y in ys:                                      # bottom boards (100 mm wide in the middle, 145 at the sides)
        board(0, y, z0 + 0.011, PAL_L, 0.145 if y else 0.10, 0.022, 0)
    for y in ys:                                      # blocks
        for x in (-hx + 0.0725, 0.0, hx - 0.0725):
            board(x, y, z0 + 0.022 + 0.039, 0.145, 0.10 if y else 0.145, 0.078, 2)
    for x in (-hx + 0.0725, 0.0, hx - 0.0725):        # cross boards
        board(x, 0, z0 + 0.100 + 0.011, 0.145, PAL_W, 0.022, 1)
    widths = (0.145, 0.10, 0.145, 0.10, 0.145)
    gap = (PAL_W - sum(widths)) / 4
    y = -hy
    for wdt in widths:                                # top boards
        board(0, y + wdt / 2, z0 + 0.122 + 0.011, PAL_L, wdt, 0.022, 0)
        y += wdt + gap


def pallet_stack(name, count, seed):
    m = Mesh()
    rng = random.Random(seed)
    z = 0.0
    for i in range(count):
        # The top pallet is square to the origin, so the harness's draped straps meet its front edge exactly.
        top = i == count - 1
        dx, dy = (0.0, 0.0) if top else (rng.uniform(-0.015, 0.015), rng.uniform(-0.012, 0.012))
        yaw = 0.0 if top else math.radians(rng.uniform(-1.2, 1.2))
        euro_pallet(m, z, dx, dy, yaw, rng)
        z += PAL_H
    obj = m.to_object(name, sharp=30)
    obj["top"] = z
    return obj


# ---------------------------------------------------------------- webbing heap
def catmull(points, sub=12):
    pts = [Vector(p) for p in points]
    out = []
    for i in range(len(pts) - 1):
        p0, p1, p2 = pts[max(i - 1, 0)], pts[i], pts[i + 1]
        p3 = pts[min(i + 2, len(pts) - 1)]
        for k in range(sub):
            t = k / sub
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                              (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    out.append(pts[-1])
    return out


def resample(dense, ds):
    """Points every ds along a dense polyline; each with its fraction (0..1) of the dense index for attributes."""
    cum = [0.0]
    for a, b in zip(dense, dense[1:]):
        cum.append(cum[-1] + (b - a).length)
    total = cum[-1]
    n = max(2, int(total / ds) + 1)
    out = []
    j = 0
    for i in range(n):
        s = total * i / (n - 1)
        while j < len(cum) - 2 and cum[j + 1] < s:
            j += 1
        t = (s - cum[j]) / max(1e-9, cum[j + 1] - cum[j])
        out.append((dense[j].lerp(dense[j + 1], t), (j + t) / (len(dense) - 1), s))
    return out


class Heap:
    """Height field over the pallet top (3 mm cells) that straps and hardware are dropped onto."""
    def __init__(self, size=0.9, cell=0.003):
        self.n = int(size / cell)
        self.cell, self.half = cell, size / 2
        self.h = np.zeros((self.n, self.n))

    def idx(self, x, y):
        i = int((x + self.half) / self.cell)
        j = int((y + self.half) / self.cell)
        return min(max(i, 0), self.n - 1), min(max(j, 0), self.n - 1)

    def get(self, pts, grid=None):
        g = self.h if grid is None else grid
        return max(g[self.idx(p.x, p.y)] for p in pts)

    def put(self, pts, z, grid=None):
        g = self.h if grid is None else grid
        for p in pts:
            k = self.idx(p.x, p.y)
            g[k] = max(g[k], z)


class Strap:
    def __init__(self, name, ctrl, rolls=None, stitch=(), fray=(False, False), voff=0.0, ds=0.025):
        """ctrl: [(x, y)] control points; rolls: degrees per control point (0 = flat); stitch: [(s0, s1)] in metres
        (negative from the end) where the strap is sewn; fray: which ends are frayed."""
        self.name, self.ctrl = name, ctrl
        self.rolls = rolls or [0.0] * len(ctrl)
        self.stitch, self.fray, self.voff, self.ds = stitch, fray, voff, ds
        self.st = []          # stations: (centre, T, N, B, s)


# The pallet's front edge in harness space: straps that run past it fold over a rounded corner and hang down the face.
PALLET_EDGE = -0.30
EDGE_RC = 0.012                                   # corner radius the strap follows
EDGE_OFF = WEB_T / 2 + 0.003                      # strap centre clear of the pallet face
EDGE_Y = PALLET_EDGE + EDGE_RC - EDGE_OFF         # where the fold starts


def frame_at(c, T, up=Vector((0, 0, 1))):
    N = (up - T * up.dot(T)).normalized()
    return N, T.cross(N).normalized()


def footprint(c, B, hw, along=None):
    pts = [c + B * (hw * k / 3) for k in range(-3, 4)]
    if along is not None:
        pts += [p + along for p in pts] + [p - along for p in pts]
    return pts


def drape(p, z_edge, d):
    """Position and surface normal of a strap point d metres past the fold line: round the corner, then down the
    pallet face, bellying out a little as it hangs (the stack's lower pallets are not flush)."""
    arc = EDGE_RC * math.pi / 2
    if d < arc:
        a = d / EDGE_RC
        return (Vector((p.x, EDGE_Y - EDGE_RC * math.sin(a), z_edge - EDGE_RC + EDGE_RC * math.cos(a))),
                Vector((0, -math.sin(a), math.cos(a))))
    d2 = d - arc
    belly = 0.022 * min(1.0, d2 / 0.12) + 0.004 * math.sin(min(d2, 0.3) / 0.3 * math.pi)
    return Vector((p.x, EDGE_Y - EDGE_RC - belly, z_edge - EDGE_RC - d2)), Vector((0, -1, 0))


def lay_strap(heap, strap):
    dense = catmull([Vector((x, y, 0)) for x, y in strap.ctrl])
    rdense = catmull([Vector((r, 0, 0)) for r in strap.rolls])
    samples = resample(dense, strap.ds)
    n = len(samples)
    rolls = [math.radians(rdense[min(len(rdense) - 1, int(f * (len(rdense) - 1)))].x) for _, f, _ in samples]
    own = np.zeros_like(heap.h)
    delay = max(3, int(0.10 / strap.ds))
    zs, frames = [], []
    for i, (p, f, s) in enumerate(samples):
        T = (samples[min(i + 1, n - 1)][0] - samples[max(i - 1, 0)][0]).normalized()
        N, B = frame_at(p, T)
        r = rolls[i]
        N = Matrix.Rotation(r, 3, T) @ N
        B = T.cross(N).normalized()
        if i >= delay:
            q, Tq, Bq, zq, rq = frames[i - delay]
            if q.y >= EDGE_Y:
                heap.put(footprint(q, Bq, WEB_W / 2 * abs(math.cos(rq)) + 0.002),
                         zq + WEB_T / 2 + WEB_W / 2 * abs(math.sin(rq)), own)
        hw = WEB_W / 2 * abs(math.cos(r)) + 0.002
        fp = [q for q in footprint(p, B, hw) if q.y >= EDGE_Y] or [Vector((p.x, EDGE_Y, 0))]
        base = max(heap.get(fp), heap.get(fp, own))
        z = base + WEB_T / 2 + WEB_W / 2 * abs(math.sin(r))
        zs.append(z)
        frames.append((p, T, B, z, r))
    # A strap cannot drop steeper than about 35 degrees on the pallet top, so it bridges over what it crosses.
    slope = 0.7 * strap.ds
    for i in range(1, n):
        zs[i] = max(zs[i], zs[i - 1] - slope)
    for i in range(n - 2, -1, -1):
        zs[i] = max(zs[i], zs[i + 1] - slope)
    strap.st = []
    z_edge = None
    for i, (p, T, B, _, r) in enumerate(frames):
        if p.y >= EDGE_Y:
            c, up = Vector((p.x, p.y, zs[i])), Vector((0, 0, 1))
            z_edge = zs[i]
        else:
            if z_edge is None:
                z_edge = WEB_T / 2
            c, up = drape(p, z_edge, EDGE_Y - p.y)
        strap.st.append([c, T, None, None, samples[i][2], r, up])
    # Frames from the final centres (tangents now include the drape and the fold over the edge).
    for i, st in enumerate(strap.st):
        T = (strap.st[min(i + 1, n - 1)][0] - strap.st[max(i - 1, 0)][0]).normalized()
        N, B = frame_at(st[0], T, st[6])
        N = Matrix.Rotation(st[5], 3, T) @ N
        st[1], st[2], st[3] = T, N, T.cross(N).normalized()
    for i, st in enumerate(strap.st):
        if st[6].z < 0.99:
            continue
        along = st[1] * strap.ds * 0.5
        heap.put(footprint(st[0], st[3], WEB_W / 2 * abs(math.cos(st[5])) + 0.002, along),
                 st[0].z + WEB_T / 2 + WEB_W / 2 * abs(math.sin(st[5])))


def length(strap):
    return strap.st[-1][4]


def build_strap(m, strap, rng):
    total = length(strap)
    zones = [(a if a >= 0 else total + a, b if b >= 0 else total + b) for a, b in strap.stitch]
    rows = []
    for c, T, N, B, s, _, _ in strap.st:
        hw, ht = WEB_W / 2, WEB_T / 2
        rows.append([m.v(c - B * hw + N * ht), m.v(c + B * hw + N * ht), m.v(c + B * hw - N * ht),
                     m.v(c - B * hw - N * ht)])
    ue = (U_PLAIN[0], U_PLAIN[0] + 2 / TEX)              # the yellow selvedge outside the stripe, for the sides
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        s0, s1 = strap.st[i][4], strap.st[i + 1][4]
        sm = (s0 + s1) / 2
        u0, u1 = U_STITCH if any(z0 <= sm <= z1 for z0, z1 in zones) else U_PLAIN
        v0, v1 = strap.voff + s0 / WEB_LEN, strap.voff + s1 / WEB_LEN
        N = strap.st[i][2]
        B = strap.st[i][3]
        m.face([a[0], a[1], b[1], b[0]], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], N)
        m.face([a[3], a[2], b[2], b[3]], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], -N)
        m.face([a[1], a[2], b[2], b[1]], [(ue[0], v0), (ue[1], v0), (ue[1], v1), (ue[0], v1)], B)
        m.face([a[0], a[3], b[3], b[0]], [(ue[0], v0), (ue[1], v0), (ue[1], v1), (ue[0], v1)], -B)
    for end, ring in ((0, rows[0]), (1, rows[-1])):
        st = strap.st[0 if end == 0 else -1]
        out = -st[1] if end == 0 else st[1]
        m.face(ring, [cell_uv("web_end")] * 4, out)
        if strap.fray[end]:
            fray(m, st, out, rng)


def fray(m, st, out, rng):
    """Frayed end: loose yarn ends sticking out of the cut, thin two-sided triangles."""
    c, T, N, B = st[0], st[1], st[2], st[3]
    for k in range(14):
        x = rng.uniform(-0.47, 0.47) * WEB_W
        base = c + B * x + out * 0.0005
        ln = rng.uniform(0.003, 0.012)
        d = (out + B * rng.uniform(-0.6, 0.6) + N * rng.uniform(-0.5, 0.2)).normalized()
        tip = base + d * ln - N * (ln * 0.3)
        w = rng.uniform(0.0006, 0.0012)
        p0, p1 = base - B * w, base + B * w
        part = "yarn"
        uv = cell_uv(part, (rng.uniform(-1, 1), rng.uniform(-1, 1)))
        v0, v1, v2 = m.v(p0), m.v(p1), m.v(tip)
        m.face([v0, v1, v2], [uv] * 3, N)
        v0, v1, v2 = m.v(p0 - N * 0.0003), m.v(p1 - N * 0.0003), m.v(tip - N * 0.0003)
        m.face([v0, v2, v1], [uv] * 3, -N)


def station_at(strap, s):
    best = min(strap.st, key=lambda st: abs(st[4] - s))
    return best


def tube_loop(m, path, r, sides, part, closed=True, jitter_seed=0):
    """A ring or bar of round wire along path (list of Vectors)."""
    rng = random.Random(jitter_seed)
    n = len(path)
    rings = []
    prev = None
    for i, p in enumerate(path):
        a, b = path[(i - 1) % n] if closed or i > 0 else p, path[(i + 1) % n] if closed or i < n - 1 else p
        d = (b - a).normalized()
        if prev is None:
            ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            u = d.cross(ref).normalized()
        else:
            u = (prev - d * prev.dot(d)).normalized()
        prev = u
        w = d.cross(u)
        rings.append([m.v(p + (u * math.cos(2 * math.pi * k / sides) + w * math.sin(2 * math.pi * k / sides)) * r)
                      for k in range(sides)])
    segs = n if closed else n - 1
    for i in range(segs):
        ra, rb = rings[i], rings[(i + 1) % n]
        jit = (rng.uniform(-1, 1), rng.uniform(-1, 1))
        for k in range(sides):
            j = (k + 1) % sides
            mid = (ra[k].co + rb[j].co) / 2 - path[i]
            m.face([ra[k], ra[j], rb[j], rb[k]], [cell_uv(part, jit)] * 4, mid)
    if not closed:
        m.face(rings[0], [cell_uv(part)] * sides, -(path[1] - path[0]))
        m.face(rings[-1], [cell_uv(part)] * sides, path[-1] - path[-2])


def rounded_rect(a, b, rc, per=3):
    """Rounded rectangle path (half sizes a along x, b along y, corner radius rc) in the xy plane."""
    pts = []
    for cx, cy, a0 in ((a - rc, b - rc, 0), (-a + rc, b - rc, 90), (-a + rc, -b + rc, 180), (a - rc, -b + rc, 270)):
        for k in range(per + 1):
            t = math.radians(a0 + 90 * k / per)
            pts.append(Vector((cx + rc * math.cos(t), cy + rc * math.sin(t), 0)))
    return pts


def place(points, c, T, B, N):
    M = Matrix((T, B, N)).transposed()
    return [c + M @ p for p in points]


HW = {}            # hardware centres by seed, for the preview cameras


def buckle(m, heap, strap, s, kind, seed, part="steel"):
    """
    Hardware on a strap at arc length s: 'frame' (a rectangular wire frame round the strap with a centre bar),
    'male' (a frame with a flat tongue plate), 'adjuster' (a small frame). It sits on the strap, which runs through it.
    """
    c, T, N, B = station_at(strap, s)[:4]
    r = 0.0028 if kind != "adjuster" else 0.0022
    lift = WEB_T / 2 + r * 0.7
    c = c + N * lift
    a, b = (0.016, 0.031) if kind != "adjuster" else (0.012, 0.028)
    HW[seed] = c.copy()
    if N.z > 0.8:
        # Hardware is placed after all straps and rests on top of whatever lies under it, never inside a strap.
        c.z = max(c.z, heap.get(footprint(c, B, b, T * a)) + r * 0.9)
    tube_loop(m, place(rounded_rect(a, b, 0.006, 2), c, T, B, N), r, 5, part, True, seed)
    tube_loop(m, place([Vector((0, -b, 0)), Vector((0, b, 0))], c, T, B, N), r * 0.9, 4, part, False, seed + 1)
    if kind == "male":
        # Tongue: a flat plate reaching out of the frame along the strap.
        def uv(axis, sgn, loc):
            return cell_uv(part, (loc.x * 30, loc.y * 30))
        M = Matrix((T, B, N)).transposed()
        centre = c + T * (a + 0.016) + N * (r * 0.2)
        R3 = M
        pts = {}
        size = Vector((0.032, 0.044, 0.003))
        # Box in the strap's frame.
        hs = size / 2
        verts = {}
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    loc = Vector((sx * hs.x, sy * hs.y, sz * hs.z))
                    verts[(sx, sy, sz)] = m.v(centre + R3 @ loc)
        for axis in range(3):
            for sgn in (-1, 1):
                o = [i for i in range(3) if i != axis]
                quad = []
                for p_, q_ in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    key = [0, 0, 0]
                    key[axis], key[o[0]], key[o[1]] = sgn, p_, q_
                    quad.append(verts[tuple(key)])
                nrm = Vector((0, 0, 0))
                nrm[axis] = sgn
                m.face(quad, [cell_uv(part, (p_ * 0.5, q_ * 0.5)) for p_, q_ in ((-1, -1), (1, -1), (1, 1), (-1, 1))],
                       R3 @ nrm)
        heap.put(footprint(centre, B, 0.022, T * 0.016), centre.z + 0.002)
    heap.put(footprint(c, B, b + r, T * a), c.z + r)


def dring(m, heap, c, yaw, seed):
    """Dorsal D-ring on a black plastic back plate, lying tilted on the heap."""
    T = Vector((math.cos(yaw), math.sin(yaw), 0))
    B = Vector((-math.sin(yaw), math.cos(yaw), 0))
    N = Vector((0, 0, 1))
    pts = [Vector((0.0, 0.0, 0.0))]
    base = heap.get(footprint(c, B, 0.04, T * 0.04))
    # Plate: 80 x 70 x 8 mm with its D-ring slot.
    pc = Vector((c.x, c.y, base + 0.002))
    M = Matrix((T, B, N)).transposed()
    hs = Vector((0.036, 0.042, 0.002))
    verts = {}
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                k = 0.96 if sz > 0 else 1.0
                verts[(sx, sy, sz)] = m.v(pc + M @ Vector((sx * hs.x * k, sy * hs.y * k, sz * hs.z)))
    for axis in range(3):
        for sgn in (-1, 1):
            o = [i for i in range(3) if i != axis]
            quad = []
            for p_, q_ in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                key = [0, 0, 0]
                key[axis], key[o[0]], key[o[1]] = sgn, p_, q_
                quad.append(verts[tuple(key)])
            nrm = Vector((0, 0, 0))
            nrm[axis] = sgn
            m.face(quad, [cell_uv("plastic", (p_ * 0.6, q_ * 0.6))] * 4, M @ nrm)
    # The D: a straight bar across (the strap side) and a round bow, wire 9 mm, about 75 x 55 mm, tilted 20 degrees up.
    r = 0.0045
    # Path: the bow (half ellipse) and the straight back bar joined by small rounded corners, so the wire does not
    # pinch at sharp turns.
    x0, hb, rc = -0.012, 0.034, 0.008
    d = []
    for k in range(11):
        t = math.radians(-80 + 160 * k / 10)
        d.append(Vector((x0 + 0.046 * math.cos(t), hb * math.sin(t), 0)))
    for t in (60, 30):
        a = math.radians(t)
        d.append(Vector((x0 + rc * (math.cos(a) - 1), hb - rc + rc * math.sin(a), 0)))
    d += [Vector((x0 - rc, hb - rc - 0.012, 0)), Vector((x0 - rc, 0.0, 0)), Vector((x0 - rc, -hb + rc + 0.012, 0))]
    for t in (-30, -60):
        a = math.radians(t)
        d.append(Vector((x0 + rc * (math.cos(a) - 1), -hb + rc + rc * math.sin(a), 0)))
    tilt = Matrix.Rotation(math.radians(-8), 3, "Y")
    d = [tilt @ p for p in d]
    path = [pc + M @ (p + Vector((0.0, 0, 0.002 + r))) for p in d]
    tube_loop(m, path, r, 6, "steel_dark", True, seed)
    heap.put(footprint(pc, B, 0.04, T * 0.04), base + 0.02)


def harness(seed=5):
    """
    The harness as a worker tosses it on the pallet, seen in harness space (x right, y away from the front edge of
    the pallet, which is at y = PALLET_EDGE). The back lies flat and on top: the two shoulder straps cross at the
    dorsal D-ring plate in an X, the upper arms run over the shoulders and come back down the sides as the front
    straps, each with half of the open chest strap. The waist belt, the sub-pelvic strap and the leg loops are bunched
    to the right; the belt's tail and the left front strap with its leg buckle hang over the edge.
    """
    rng = random.Random(seed)
    heap = Heap(size=1.1)
    m = Mesh()
    HW.clear()
    # Drop order: first at the bottom of the heap.
    belt = Strap("belt", [(-0.12, -0.03), (0.0, -0.05), (0.12, -0.03), (0.22, 0.02), (0.33, 0.05), (0.42, 0.0),
                          (0.44, -0.09), (0.40, -0.16), (0.33, -0.20), (0.31, -0.27), (0.32, -0.36), (0.33, -0.46),
                          (0.335, -0.56)],
                 rolls=[0, 0, 0, 0, 0, 40, 90, 40, 0, 0, 0, 0, 0], stitch=((0.0, 0.06),), fray=(False, True),
                 voff=0.1)
    belt_l = Strap("belt_l", [(-0.12, -0.03), (-0.21, -0.07), (-0.30, -0.05), (-0.36, -0.09), (-0.38, -0.17)],
                   stitch=((0.0, 0.06), (-0.07, 0.0)), voff=0.33)
    subpelvic = Strap("subpelvic", [(-0.15, -0.10), (-0.07, -0.15), (0.02, -0.16), (0.09, -0.14), (0.15, -0.10)],
                      stitch=((0.0, 0.06), (-0.06, 0.0)), voff=0.83)
    leg_l = Strap("leg_l", [(-0.15, -0.10), (-0.12, -0.19), (-0.04, -0.24), (0.06, -0.25), (0.15, -0.22),
                            (0.22, -0.17), (0.26, -0.09), (0.22, -0.03), (0.15, -0.06), (0.17, -0.14), (0.25, -0.20),
                            (0.31, -0.16)],
                  rolls=[0, 0, 40, 85, 40, 0, 30, 70, 30, 0, 0, 0], stitch=((0.0, 0.07), (-0.07, 0.0)), voff=0.37)
    leg_r = Strap("leg_r", [(0.15, -0.10), (0.21, -0.12), (0.29, -0.08), (0.34, -0.01), (0.32, 0.06), (0.25, 0.07),
                            (0.22, 0.0), (0.27, -0.06), (0.36, -0.10), (0.40, -0.17), (0.37, -0.24)],
                  rolls=[0, 0, 0, 30, 80, 30, 0, 0, 0, 0, 0], stitch=((0.0, 0.07),), fray=(False, True), voff=0.61)
    sh_a = Strap("shoulder_a", [(-0.15, -0.10), (-0.075, 0.01), (0.0, 0.12), (0.07, 0.23), (0.13, 0.32),
                                (0.19, 0.37), (0.25, 0.33), (0.27, 0.23), (0.265, 0.13), (0.25, 0.04)],
                 rolls=[0, 0, 0, 0, 0, 20, 30, 10, 0, 0], stitch=((0.0, 0.07), (-0.06, 0.0)), voff=0.48)
    sh_b = Strap("shoulder_b", [(0.15, -0.10), (0.075, 0.01), (0.0, 0.12), (-0.07, 0.23), (-0.14, 0.31),
                                (-0.20, 0.36), (-0.26, 0.31), (-0.285, 0.20), (-0.28, 0.08), (-0.26, -0.04),
                                (-0.24, -0.16), (-0.225, -0.26), (-0.215, -0.34), (-0.21, -0.44), (-0.205, -0.52)],
                 rolls=[0, 0, 0, 0, 0, -20, -30, -10, 0, 60, 120, 180, 180, 180, 180],
                 stitch=((0.0, 0.07), (-0.07, 0.0)), voff=0.71)
    chest_l = Strap("chest_l", [(-0.283, 0.16), (-0.33, 0.15), (-0.38, 0.17), (-0.41, 0.13)],
                    stitch=((0.0, 0.05),), fray=(False, True), voff=0.92)
    chest_r = Strap("chest_r", [(0.268, 0.17), (0.32, 0.20), (0.37, 0.18), (0.39, 0.12)],
                    stitch=((0.0, 0.05), (-0.06, 0.0)), voff=0.02)
    straps = [belt, belt_l, subpelvic, leg_l, leg_r, sh_a, sh_b, chest_l, chest_r]
    for st in straps:
        lay_strap(heap, st)
    # The D-ring plate covers the crossing; hardware goes on last, on top of its strap.
    dring(m, heap, Vector((0.0, 0.12, 0)), math.radians(90), 19)
    buckle(m, heap, belt, 0.36, "frame", 10, "steel_worn")
    buckle(m, heap, belt_l, length(belt_l) - 0.035, "male", 11)
    buckle(m, heap, leg_l, length(leg_l) - 0.035, "male", 12)
    buckle(m, heap, leg_r, length(leg_r) - 0.06, "frame", 13)
    buckle(m, heap, sh_a, length(sh_a) - 0.16, "adjuster", 14, "steel_dark")
    buckle(m, heap, sh_b, 0.80, "adjuster", 15, "steel_dark")
    buckle(m, heap, sh_b, length(sh_b) - 0.035, "male", 16)
    buckle(m, heap, chest_l, length(chest_l) - 0.035, "male", 17)
    buckle(m, heap, chest_r, length(chest_r) - 0.04, "frame", 18)
    for st in straps:
        build_strap(m, st, rng)
    # Origin: on the pallet top (z = 0) at the D-ring's x; the pallet's front edge is y = PALLET_EDGE.
    return m.to_object("Harness", sharp=50)


# ---------------------------------------------------------------- export and preview
def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    vs = [v.co for v in obj.data.vertices]
    lo = [min(v[i] for v in vs) for i in range(3)]
    hi = [max(v[i] for v in vs) for i in range(3)]
    print(f"[Harness] {obj.name}: {tri_count(obj)} triangles -> {path}")
    print(f"[Harness]   bounds x {lo[0]:.3f}..{hi[0]:.3f}, y {lo[1]:.3f}..{hi[1]:.3f}, z {lo[2]:.3f}..{hi[2]:.3f}")


def material(img):
    mat = bpy.data.materials.new("HarnessPreview")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Linear"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


def stage():
    scene = bpy.context.scene
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=50)
    gm = bpy.data.meshes.new("Slab")
    gb.to_mesh(gm)
    gb.free()
    g = bpy.data.objects.new("Slab", gm)
    scene.collection.objects.link(g)
    sm = bpy.data.materials.new("WetConcrete")
    sm.use_nodes = True
    sm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.11, 0.11, 0.105, 1)
    sm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.3
    g.data.materials.append(sm)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 1.2
    sun.angle = math.radians(30)
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(40), 0, math.radians(-30))
    scene.collection.objects.link(so)
    world = bpy.data.worlds.new("Overcast")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.50, 0.53, 0.57, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.3
    scene.world = world
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 32
    scene.view_settings.view_transform = "Standard"
    return co


def shot(cam, loc, look, lens, name, res=(1600, 1000)):
    scene = bpy.context.scene
    cam.location = Vector(loc)
    cam.rotation_euler = (Vector(look) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    cam.data.clip_start = 0.01
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = os.path.join(PREVIEW, f"{SHEET}_{name}.png")
    bpy.ops.render.render(write_still=True)
    print("[Harness] Sheet:", scene.render.filepath)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    img = write_atlas()
    mat = material(img)
    stack = pallet_stack("PalletStack", 6, 3)
    h = harness()
    for o in (stack, h):
        o.data.materials.append(mat)
    if not QUICK:
        for o in (h, stack):
            export(o)
    else:
        for o in (h, stack):
            print(f"[Harness] {o.name}: {tri_count(o)} triangles")
    # Preview, laid out as at the start spot: the player stands at the origin facing +Y (the slab edge), eye 1.65 m.
    # The six-pallet stack is to the right, its long side towards the player; the harness lies on it 0.9 m to the right
    # and 0.25 m ahead, with its draped straps hanging down the side that faces the player.
    top = stack["top"]
    yaw = math.radians(-90)                          # stack and harness local -Y (front edge) to world -X
    stack.location = (1.0, 0.25, 0)
    stack.rotation_euler = (0, 0, yaw)
    h.location = (0.9, 0.25, top)                    # harness local (0, -0.10) on the stack = world (0.9, 0.25)
    h.rotation_euler = (0, 0, yaw)
    if "--norender" in ARGS:
        return
    cam = stage()
    bpy.context.view_layer.update()
    hw = h.matrix_world
    hc = hw @ Vector((0.05, 0.03, 0.02))
    side = Vector((-0.9, -0.25, 0)).normalized()     # from the harness towards the player
    shot(cam, hc + side * 0.75 + Vector((0, -0.45, 0.5)), hc, 35, "3q")
    # Standing eye height 1.65 m, 0.8 m from the harness, on the player's side.
    shot(cam, Vector((hc.x + side.x * 0.8, hc.y + side.y * 0.8, 1.65)), hc, 28, "top")
    dpos = hw @ Vector((0.0, 0.12, 0.02))
    shot(cam, dpos + side * 0.22 + Vector((0, -0.08, 0.22)), dpos, 50, "close_dring")
    bpos = h.matrix_world @ HW[16]                   # the leg buckle hanging over the edge, and the fold
    shot(cam, bpos + side * 0.50 + Vector((0.0, -0.15, 0.30)), bpos + Vector((0, 0, 0.10)), 40, "close_buckle")
    cpos = h.matrix_world @ HW[17]                   # open chest buckle and the front strap's adjuster
    shot(cam, cpos + side * 0.25 + Vector((0.0, 0.0, 0.25)), cpos, 45, "close_chest")
    shot(cam, Vector((-1.2, -1.9, 1.6)), Vector((1.0, 0.9, 0.5)), 35, "stacks")
    # The test: the start view. Eye 1.65 m at the origin, head turned to the harness, looking 35 degrees down,
    # 90 degrees horizontal field of view (about a Quest eye).
    head = math.atan2(hc.x, hc.y)
    look = Vector((math.sin(head) * math.cos(math.radians(35)), math.cos(head) * math.cos(math.radians(35)),
                   -math.sin(math.radians(35))))
    eye = Vector((0, 0, 1.65))
    shot(cam, eye, eye + look, 18, "start", res=(1600, 1200))


if "--nomain" not in ARGS:
    main()
