# The trainee's upper-body kit, v8 (headset feedback 2026-12-16, slice 4): run through gloves.py with --tag v8.
#   blender -b --factory-startup --python Tools/Blender/gloves.py -- <project root> --tag v8 [--no-preview]
#           [--parts glove,watch,sleeves,torso] [--staging <dir>] [--previews quick|all]
# Exports into Logs/blender/slice4/staging/, previews into Logs/blender/slice4/hands/.
#
# What changed against v7 (gloves.py, --tag v7, unchanged and still reproducible):
#   Gloves      one welded cage (palm, four fingers of three segments, a thumb with its own base, the cuff) smoothed by a
#               Catmull-Clark level, so the shading is smooth and the finger roots, webs and knuckles are continuous;
#               palette regions follow the cage's edge loops (palm patch with an inset seam band, raised knuckle pads,
#               knit rib stripes on the cuff, leather fingertips). The fist is empty round the controller's grip
#               (no v7 black discs, no stub). The cuff reaches 4 cm past SleeveEnd into the sleeve and tapers there to a
#               rounded end, so a bent wrist does not push it out through the sleeve's side.
#   Sleeves     rounder, a soft elbow, a rolled hem whose inside closes in jacket cloth a little way in (the v7 lining
#               cap rendered black in Unity and read as a hollow tube), a hi-vis band on each segment.
#   Torso_v5    a body in a work jacket seen from above: chest and belly volume, sloping shoulders, a collar ring, a
#               front zip, chest and hip pockets, two hi-vis bands. Same origin, stretch and shoulder empties as v4.
#   Texture     one palette for the whole kit, GlovesPalette.png (8 px cells, alpha = smoothness, as before), with the
#               jacket cells added: gloves, sleeves and torso all use one material slot "GlovesPalette".
#
# Frames that Unity reads as constants are kept: SleeveEnd (0, 0, -0.078) on both gloves (ControllerHands.SleeveEndBack),
# WatchMount (0, 0.022, -0.035), Euler (0, -90, 0) on the left glove (ControllerHands.WatchMountPosition/Euler; the cuff
# is the same ellipse under the strap, so Wristwatch_Worn is v7's), ShoulderL/R (-+0.19, 0.636, 0.055) on the torso
# (FeetStandIn.ShoulderMesh), the torso's origin at the hips and its line y 0.50 (FeetStandIn.TorsoTop), the sleeve
# lengths 0.30 m and 0.192 m (ArmRig). Axes as gloves.py: authored in Unity axes, u2b() once, the same FBX settings.
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

import gloves as g          # the v7 module: helpers, materials, watch, export, preview tools (its main() does not run)
import scene_props as sp
import fbx_inspect

ARGS = sp.ARGS
ROOT = sp.ROOT
TAG = g.TAG
STAGING = os.path.join(ROOT, "Logs", "blender", "slice4", "staging")
if "--staging" in ARGS:
    STAGING = ARGS[ARGS.index("--staging") + 1]
PREVIEW = os.path.join(ROOT, "Logs", "blender", "slice4", "hands")
V7_STAGING = os.path.join(ROOT, "Logs", "blender", "slice3", "staging")
PARTS = ARGS[ARGS.index("--parts") + 1].split(",") if "--parts" in ARGS else ["glove", "watch", "sleeves", "torso"]
PREVIEWS = ARGS[ARGS.index("--previews") + 1] if "--previews" in ARGS else "all"
NO_PREVIEW = "--no-preview" in ARGS
# --open-key adds the relaxed open hand as a shape key "Open" on both gloves (the basis stays the closed fist) and, with
# previews on, renders the open-hand previews instead of the kit's. --preview-dir <dir> moves the previews and reports.
OPEN_KEY = "--open-key" in ARGS
if "--preview-dir" in ARGS:
    PREVIEW = ARGS[ARGS.index("--preview-dir") + 1]
os.makedirs(STAGING, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)
# The v7 helpers write where these point.
g.STAGING = STAGING
g.PREVIEW = PREVIEW
sp.OUT = STAGING

u2b, b2u, smooth, srgb = g.u2b, g.b2u, g.smooth, g.srgb

# ---------------------------------------------------------------- palette (one for the kit)

CELL = 8
KIT_COLS, KIT_ROWS = 4, 6
KIT_PALETTE = {
    # glove
    "glove": ((0.36, 0.35, 0.31), 0.45),      # back of the hand: wet dirty grey synthetic, the Unity glove colour
    "palm": ((0.25, 0.235, 0.205), 0.55),     # reinforced palm patch and finger fronts, darker and wetter
    "seam": ((0.14, 0.135, 0.12), 0.30),      # the stitched border of the palm patch
    "pad": ((0.12, 0.12, 0.125), 0.40),       # rubber knuckle pads
    "knit": ((0.30, 0.30, 0.285), 0.20),      # knit cuff, rib tops
    "knit2": ((0.262, 0.262, 0.25), 0.15),   # knit cuff, between the ribs
    "binding": ((0.15, 0.15, 0.14), 0.30),    # cuff edge binding
    "grip": ((0.05, 0.05, 0.055), 0.45),      # the controller grip in the fist
    # jacket (the Unity Jacket colour, smoothness 0.05)
    "jacket": ((0.20, 0.21, 0.18), 0.05),
    "jacket_dark": ((0.145, 0.153, 0.13), 0.05),   # pocket flaps' shadow side, collar, panel seams
    "lining": ((0.10, 0.10, 0.095), 0.02),         # the inside of the rolled hem and the collar
    "zip": ((0.055, 0.055, 0.055), 0.40),          # zip tape and teeth
    "metal": ((0.55, 0.56, 0.57), 0.70),           # zip pull, poppers
    "hivis": ((0.36, 0.38, 0.16), 0.15),           # fluorescent yellow tape edges, toned down for the film (Unity lit)
    "reflective": ((0.34, 0.35, 0.34), 0.35),      # retro-reflective silver tape, toned down
    "inside": ((0.04, 0.04, 0.04), 0.0),           # hidden ends
}
KIT_NAMES = list(KIT_PALETTE.keys())
assert len(KIT_NAMES) <= KIT_COLS * KIT_ROWS


def use_kit_palette():
    sp.PALETTE, sp.NAMES, sp.COLS, sp.ROWS = KIT_PALETTE, KIT_NAMES, KIT_COLS, KIT_ROWS


_KIT_MAT = {}


def kit_material():
    if "kit" not in _KIT_MAT:
        img = g.palette_image(KIT_PALETTE, KIT_NAMES, KIT_COLS, KIT_ROWS, "GlovesPalette",
                              os.path.join(STAGING, "GlovesPalette.png"))
        paint_folds(img)
        _KIT_MAT["kit"] = g.palette_material("GlovesPalette", img)
    return _KIT_MAT["kit"]


# The palette's empty last row is one long ramp of the jacket's colour, from the bottom of a crease to its crest: the
# sleeves' vertices look up their crease depth there (2026-12-24), so the cloth shows folds in the flat rain light too.
assert len(KIT_NAMES) <= KIT_COLS * (KIT_ROWS - 1)
FOLD_BASE = 0.6            # where on the ramp the plain jacket colour is


def fold_colour(s):
    k = 0.45 + 0.55 * s / FOLD_BASE if s < FOLD_BASE else 1.0 + 0.35 * (s - FOLD_BASE) / (1.0 - FOLD_BASE)
    return tuple(c * k for c in KIT_PALETTE["jacket"][0])


def paint_folds(img):
    w, h = KIT_COLS * CELL, KIT_ROWS * CELL
    px = list(img.pixels)
    for x in range(w):
        r, gr, b = fold_colour(x / (w - 1))
        for y in range(CELL):                       # Blender's first pixel row is the bottom one: the last palette row
            px[(y * w + x) * 4:(y * w + x) * 4 + 4] = [r, gr, b, KIT_PALETTE["jacket"][1]]
    img.pixels = px
    img.save()


def fold_uv(s):
    w = KIT_COLS * CELL
    return ((0.5 + min(1.0, max(0.0, s)) * (w - 1)) / w, 0.5 / KIT_ROWS)


def cell_uv(name):
    i = KIT_NAMES.index(name)
    cx, cy = i % KIT_COLS, i // KIT_COLS
    return (cx + 0.5) / KIT_COLS, 1.0 - (cy + 0.5) / KIT_ROWS


# ---------------------------------------------------------------- cage helpers

class Cage:
    """A bmesh of quads in Unity axes with a palette part per face, smoothed later by a subdivision level."""

    def __init__(self):
        self.bm = bmesh.new()
        self.part = self.bm.faces.layers.int.new("part")

    def v(self, p):
        return self.bm.verts.new(u2b(p))

    def face(self, verts, part):
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f[self.part] = KIT_NAMES.index(part)
        return f

    def band(self, r0, r1, part_fn):
        n = len(r0)
        for j in range(n):
            k = (j + 1) % n
            self.face([r0[j], r0[k], r1[k], r1[j]], part_fn(j))

    def cap(self, ring, part, centre=None):
        """Closes a ring with a fan round a new centre vertex (Unity point)."""
        c = self.v(centre) if centre is not None else self.bm.verts.new(sum((v.co for v in ring), Vector()) / len(ring))
        for j in range(len(ring)):
            self.face([ring[j], ring[(j + 1) % len(ring)], c], part)


def subdivided(name, cage, levels=1, smooth_angle=50.0):
    """Applies Catmull-Clark to the cage; returns a bmesh of the result (Blender axes) with the 'part' layer."""
    bmesh.ops.recalc_face_normals(cage.bm, faces=cage.bm.faces[:])
    mesh = bpy.data.meshes.new(name + "_cage")
    cage.bm.to_mesh(mesh)
    cage.bm.free()
    obj = bpy.data.objects.new(name + "_cage", mesh)
    bpy.context.scene.collection.objects.link(obj)
    if levels:
        mod = obj.modifiers.new("Subdivision", "SUBSURF")
        mod.levels = mod.render_levels = levels
        mod.boundary_smooth = "PRESERVE_CORNERS"
    dg = bpy.context.evaluated_depsgraph_get()
    res = bpy.data.meshes.new_from_object(obj.evaluated_get(dg))
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    bm = bmesh.new()
    bm.from_mesh(res)
    bpy.data.meshes.remove(res)
    return bm


def finish(name, bm, smooth_angle=50.0):
    """UVs from the parts (cell centres), smooth shading with sharp edges past smooth_angle, one palette slot."""
    part = bm.faces.layers.int.get("part")
    uv = bm.loops.layers.uv.new("UVMap")
    shade = bm.verts.layers.float.get("shade")
    for f in bm.faces:
        cell = cell_uv(KIT_NAMES[f[part]])
        ramp = shade is not None and KIT_NAMES[f[part]] == "jacket"
        for loop in f.loops:
            loop[uv].uv = fold_uv(loop.vert[shade]) if ramp else cell
    if shade is not None:
        bm.verts.layers.float.remove(shade)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if "part" in mesh.attributes:
        mesh.attributes.remove(mesh.attributes["part"])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    for p in mesh.polygons:
        p.use_smooth = True
    mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
    mesh.materials.append(kit_material())
    return obj


def set_part(bm, faces, name):
    part = bm.faces.layers.int.get("part")
    for f in faces:
        f[part] = KIT_NAMES.index(name)


def part_of(bm, f):
    return KIT_NAMES[f[bm.faces.layers.int.get("part")]]


def b_pos(v):
    """A bmesh vertex's position in Unity axes."""
    return b2u(v.co)


# ---------------------------------------------------------------- glove (right; the left is its mirror)

GRIP_R = g.GRIP_R                     # Touch grip, 35 mm across
GRIP_DIR = g.GRIP_DIR
grip_centre = g.grip_centre
SLEEVE_END = g.SLEEVE_END             # (0, 0, -0.078), kept
WATCH_MOUNT = g.WATCH_MOUNT           # (0, 0.022, -0.035), kept
CUFF_A, CUFF_B = g.CUFF_A_AT_WATCH, g.CUFF_B_AT_WATCH   # the cuff's ellipse under the strap (0.031 x 0.0215), kept
CUFF_END = SLEEVE_END[2] - 0.048      # the cap centre; the smoothed cuff reaches ~4.3 cm into the sleeve (past the 4 cm hem slide)

# (name, knuckle (MCP) centre, length, radius, how far ahead of the grip it curls: the index rests on the trigger)
FINGERS = [("index", (-0.0305, 0.004, 0.0885), 0.090, 0.0099, 0.009),
           ("middle", (-0.0102, 0.005, 0.0925), 0.101, 0.0102, 0.0),
           ("ring", (0.0102, 0.004, 0.0895), 0.095, 0.0098, 0.0),
           ("little", (0.0300, 0.001, 0.0810), 0.077, 0.0088, 0.0)]
# The canonical cage ring (side, dorsal) of a finger: 0 top-left (thumb side), 1 top, 2 top-right, 3 right, 4 bottom-right,
# 5 bottom, 6 bottom-left, 7 left.
RING8 = [(-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0)]
CORNER = 0.78
CAGE_GROW = 1.13                      # Catmull-Clark pulls an 8-vertex ring in: the cage is drawn this much fatter
# Palm stations: (z, half width, top, bottom, thenar: extra on the thumb side of the palm face)
PALM = [(0.000, 0.0335, 0.0205, -0.0205, 0.0), (0.014, 0.0385, 0.0235, -0.0245, 0.004),
        (0.037, 0.0435, 0.0250, -0.0250, 0.006), (0.057, 0.0458, 0.0245, -0.0230, 0.002),
        (0.071, 0.0468, 0.0238, -0.0215, 0.0)]
# Cuff stations behind the palm: (z, half width, half thickness, part of the band towards the next station)
CUFF = [(-0.006, 0.0345, 0.0240, "binding"), (-0.035, CUFF_A, CUFF_B, "knit"),
        (SLEEVE_END[2], 0.0313, 0.0218, "knit"), (-0.107, 0.0268, 0.0191, "knit")]   # LOD: no ring at -0.110
# Thumb: the path from its base on the palm (the cage loop's centre is prepended) to the tip, with radii.
THUMB = [((-0.050, -0.015, 0.049), 0.0126), ((-0.055, -0.021, 0.068), 0.0116),
         ((-0.053, -0.032, 0.095), 0.0104), ((-0.050, -0.035, 0.102), 0.0088)]

# The relaxed open hand (shape key "Open", --open-key): the same cage, only the fingers and the thumb move; the palm,
# its pads and the cuff stay where they are. Per finger, in FINGERS' order: the splay (degrees about the hand's y, + to
# the little finger) and the flexion at the knuckle, the middle joint and the end joint (degrees towards the palm, each
# added to the one before). The phalanges keep the closed pose's lengths (0.45 / 0.30 / 0.25 of the finger).
OPEN_FINGERS = [(-7.0, (10.0, 18.0, 10.0)),
                (-1.5, (12.0, 22.0, 12.0)),
                (4.0, (14.0, 25.0, 13.0)),
                (11.0, (16.0, 28.0, 14.0))]
# Thumb: the direction of each segment from the base loop's centre (Unity axes, normalised), the lengths kept from THUMB:
# out to the side and a little to the palm, slightly bent.
OPEN_THUMB_DIRS = [(-0.55, -0.25, 0.80), (-0.58, -0.36, 0.73), (-0.40, -0.45, 0.80), (-0.25, -0.55, 0.80)]


def finger_joints(mcp, length, r, ahead):
    """Knuckle, middle joint, end joint and tip of a finger curled round the grip, in the plane x = const (v7)."""
    m = Vector(mcp)
    c = grip_centre(m.x) + Vector((0.0, 0.0, ahead))
    rel_y, rel_z = m.y - c.y, m.z - c.z
    phi0 = math.atan2(rel_z, rel_y)
    d0 = math.hypot(rel_y, rel_z)
    rw = GRIP_R + r + 0.0010
    marks = (0.45 * length, 0.75 * length, length)
    pts, s, prev, phi = [m], 0.0, m, phi0
    while len(pts) < 4 and phi < phi0 + math.radians(330):
        phi += math.radians(0.5)
        d = rw + (d0 - rw) * (1.0 - smooth(phi0, phi0 + math.radians(70), phi))
        p = Vector((m.x, c.y + d * math.cos(phi), c.z + d * math.sin(phi)))
        s += (p - prev).length
        prev = p
        if s >= marks[len(pts) - 1]:
            pts.append(p)
    return pts


def finger_frame(c, t):
    """Dorsal (away from the grip, square to the finger) and side (+x) at a point of a finger."""
    a = c - grip_centre(c.x)
    a -= GRIP_DIR * a.dot(GRIP_DIR)
    a -= t * a.dot(t)
    dorsal = a.normalized()
    side = t.cross(dorsal).normalized()
    if side.x < 0:
        side = -side
    return dorsal, side


def ring_points(c, dorsal, side, hx, hy, bulge_top=0.0):
    pts = []
    for j, (sx, dy) in enumerate(RING8):
        k = CORNER if (sx and dy) else 1.0
        extra = bulge_top if dy > 0 else 0.0
        pts.append(c + side * (sx * k * hx) + dorsal * (dy * k * (hy + extra)))
    return pts


def open_finger_joints(mcp, length, splay, flex):
    """Knuckle, middle joint, end joint and tip of a relaxed open finger, in the plane of its splay; and its side axis."""
    m = Vector(mcp)
    ps = math.radians(splay)
    side = Vector((math.cos(ps), 0.0, -math.sin(ps)))
    pts, theta = [m], 0.0
    for seg, bend in zip((0.45, 0.30, 0.25), flex):
        theta += math.radians(bend)
        t = Vector((math.sin(ps) * math.cos(theta), -math.sin(theta), math.cos(ps) * math.cos(theta)))
        pts.append(pts[-1] + t * (seg * length))
    return pts, side


def finger_stations(mcp, length, r, ahead, open_spec=None):
    """(centre, tangent, half width, half height, dorsal bulge, segment, dorsal, side) along a finger, from the knuckle:
    curled round the grip, or relaxed and open with open_spec = (splay, flexions). The rings are the same in both poses,
    so ring vertex j sits at the same place on the finger (dorsal = the back of the finger, side = towards +x)."""
    if open_spec is None:
        m, p1, p2, tip = finger_joints(mcp, length, r, ahead)
        frame = finger_frame
    else:
        (m, p1, p2, tip), side_axis = open_finger_joints(mcp, length, *open_spec)

        def frame(c, t, s=side_axis):
            return t.cross(s).normalized(), s      # dorsal: square to the finger, away from the palm
    t1, t2, t3 = (p1 - m).normalized(), (p2 - p1).normalized(), (tip - p2).normalized()
    j1, j2 = (t1 + t2).normalized(), (t2 + t3).normalized()
    R = r * CAGE_GROW
    st = [
        (m, t1, R * 1.00, R * 1.00, 0.0, "root"),
        (m + (p1 - m) * 0.50, t1, R * 1.00, R * 0.98, 0.0010, "prox"),
        (p1, j1, R * 1.03, R * 1.00, 0.0016, "pip"),
        (p2, j2, R * 0.96, R * 0.93, 0.0008, "dip"),       # LOD: no mid / dist stations (one band per phalanx)
        (tip - t3 * (0.45 * r), t3, R * 0.80, R * 0.76, 0.0, "tip"),
    ]
    return [s_ + frame(s_[0], s_[1]) for s_ in st], tip + t3 * 0.25 * r, t3


def glove_cage(pose="closed"):
    """The glove's cage, the fist closed round the grip or (pose "open") the relaxed open hand: the same vertices and
    faces in the same order either way, only the fingers' and the thumb's points move."""
    use_kit_palette()
    cg = Cage()
    # --- finger roots: each finger's first ring, the shared corners averaged between neighbours
    stations = [finger_stations(mcp, length, r, ahead, OPEN_FINGERS[k] if pose == "open" else None)
                for k, (_, mcp, length, r, ahead) in enumerate(FINGERS)]
    roots = []
    for st, _, _ in stations:
        c, t, hx, hy, bulge, _, dorsal, side = st[0]
        # The root ring spans half the gap to the neighbours sideways.
        roots.append(ring_points(c, dorsal, side, 0.0105 * CAGE_GROW, hy, 0.0))
    top, bot, mid = [None] * 9, [None] * 9, [None] * 9
    for k, rp in enumerate(roots):
        cols = (2 * k, 2 * k + 1, 2 * k + 2)
        for col, (ti, bi) in zip(cols, ((0, 6), (1, 5), (2, 4))):
            for arr, idx in ((top, ti), (bot, bi)):
                arr[col] = rp[idx] if arr[col] is None else (arr[col] + rp[idx]) / 2
        for col, idx in ((2 * k, 7), (2 * k + 2, 3)):
            mid[col] = rp[idx] if mid[col] is None else (mid[col] + rp[idx]) / 2
    # The palm's end ring (20 points: top 0..8 with x, right side, bottom 8..0, left side) and the inner mid points.
    end_pts = top + [mid[8]] + list(reversed(bot)) + [mid[0]]
    end_ring = [cg.v(p) for p in end_pts]
    inner_mid = {c: cg.v(mid[c]) for c in (2, 4, 6)}

    def palm_ring(z, hx, yt, yb, thenar):
        pts = []
        for col in range(9):                         # top row
            x = -hx + 2 * hx * col / 8
            f = 1.0 - 0.25 * (abs(col - 4) / 4) ** 3
            pts.append(Vector((x * 0.97, yt * f, z)))
        pts.append(Vector((hx * 1.04, (yt + yb) * 0.5, z)))
        for col in range(8, -1, -1):                 # bottom row
            x = -hx + 2 * hx * col / 8
            f = 1.0 - 0.25 * (abs(col - 4) / 4) ** 3
            th = thenar * max(0.0, 1.0 - col / 4.0)  # the ball of the thumb, on the palm face
            pts.append(Vector((x * 0.97 - th * 0.6, yb * f - th, z)))
        pts.append(Vector((-hx * 1.04 - thenar * 0.8, (yt + yb) * 0.5 - thenar * 0.5, z)))
        return pts

    palm_rings = [[cg.v(p) for p in palm_ring(*st)] for st in PALM]
    zone = cg.bm.faces.layers.int.new("zone")

    # Palm faces: top columns 0..7 the back, the sides split, the bottom the palm patch.
    def palm_part(j, last=False):
        if j <= 7:
            return "pad" if last and 1 <= j <= 6 else "glove"
        if j == 8 or j == 19:
            return "glove"
        return "palm"

    # Thumb base: the four faces between palm stations 1-3 on the thumb side (columns 17-18 and 18-19) stay open.
    thumb_faces = {(1, 17), (1, 18), (2, 17), (2, 18)}
    rings = palm_rings + [end_ring]
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for j in range(20):
            if (i, j) in thumb_faces:
                continue
            k = (j + 1) % 20
            f = cg.face([r0[j], r0[k], r1[k], r1[j]], palm_part(j, last=(i == len(rings) - 2)))
            if f is not None:
                f[zone] = 1                          # the palm body (its patch gets the seam band)
    loop = [palm_rings[1][17], palm_rings[1][18], palm_rings[1][19], palm_rings[2][19], palm_rings[3][19],
            palm_rings[3][18], palm_rings[3][17], palm_rings[2][17]]
    cg.bm.verts.remove(palm_rings[2][18])

    # --- fingers, welded onto the end ring
    for k, (st, tip_p, tip_t) in enumerate(stations):
        root = [end_ring[2 * k], end_ring[2 * k + 1], end_ring[2 * k + 2],
                end_ring[9] if k == 3 else inner_mid[2 * k + 2],
                end_ring[18 - (2 * k + 2)], end_ring[18 - (2 * k + 1)], end_ring[18 - 2 * k],
                end_ring[19] if k == 0 else inner_mid[2 * k]]
        prev = root
        for i, (c, t, hx, hy, bulge, seg, dorsal, side) in enumerate(st[1:], start=1):
            ring = [cg.v(p) for p in ring_points(c, dorsal, side, hx, hy, bulge)]

            def fpart(j, seg=seg):
                if j in (0, 1) or j == 7:
                    if seg == "pip" and j in (0, 1):
                        return "pad"
                    return "glove"
                if j == 2:
                    return "glove"
                return "palm"
            cg.band(prev, ring, fpart)
            prev = ring
        # Fingertip: a smaller ring then a fan, leather all round the tip.
        c, t, hx, hy, _, _, dorsal, side = st[-1]
        tip_ring = [cg.v(p) for p in ring_points(tip_p - tip_t * 0.0035, dorsal, side, hx * 0.62, hy * 0.6)]
        cg.band(prev, tip_ring, lambda j: "palm" if j >= 3 else "glove")
        cg.cap(tip_ring, "palm", centre=tip_p)

    # --- thumb, welded onto the palm's open loop
    loop_pts = [b_pos(v) for v in loop]
    c0 = sum(loop_pts, Vector()) / 8
    path = [c0] + [Vector(p) for p, _ in THUMB]
    if pose == "open":       # the same segment lengths, turned out to the side
        lengths = [(b_ - a_).length for a_, b_ in zip(path, path[1:])]
        path = [c0]
        for d_, l_ in zip(OPEN_THUMB_DIRS, lengths):
            path.append(path[-1] + Vector(d_).normalized() * l_)
    radii = [None] + [r for _, r in THUMB]
    t0 = (path[1] - path[0]).normalized()
    # The root loop's own frame: dorsal towards loop vertex 3 (the palm's side), the angles of its vertices kept.
    d0 = loop_pts[3] - c0
    d0 = (d0 - t0 * d0.dot(t0)).normalized()
    s0 = t0.cross(d0)
    angles = [math.atan2((p - c0).dot(s0), (p - c0).dot(d0)) for p in loop_pts]
    prev, d, tprev = loop, d0, t0
    for i in range(1, len(path)):
        t = ((path[min(i + 1, len(path) - 1)] - path[i - 1])).normalized()
        d = (d - t * d.dot(t)).normalized()        # parallel transport of the dorsal direction
        s = t.cross(d)
        r = radii[i] * CAGE_GROW
        ring = []
        for a in angles:
            ca, sa = math.cos(a), math.sin(a)
            ring.append(cg.v(path[i] + d * (ca * r * 0.92) + s * (sa * r * 1.05)))

        def tpart(j, i=i):
            return "glove" if j in (1, 2, 3, 4) else "palm"
        cg.band(prev, ring, tpart)
        prev = ring
    tip_t = (path[-1] - path[-2]).normalized()
    cg.cap(prev, "palm", centre=path[-1] + tip_t * 0.006)

    # --- cuff behind the palm: plain ellipses at the same 20 angles as the palm rings, then a rounded closed end
    def ellipse(z, a, b, n=20):
        step = 360.0 / n
        return [Vector((a * math.sin(math.radians(-72 + step * j)), b * math.cos(math.radians(-72 + step * j)), z))
                for j in range(n)]
    prev = palm_rings[0]
    prev_part = "binding"
    for z, a, b, part in CUFF:
        # LOD: past SleeveEnd (inside the sleeve) the cuff has 10 points round instead of 20, joined by 5-sided faces.
        n = 10 if z < SLEEVE_END[2] - 0.004 else 20
        ring = [cg.v(p) for p in ellipse(z, a, b, n)]
        if len(ring) == len(prev):
            cg.band(ring, prev, lambda j, p=prev_part: p)
        else:
            for j in range(10):
                cg.face([ring[j], ring[(j + 1) % 10], prev[(2 * j + 2) % 20], prev[2 * j + 1], prev[2 * j]], prev_part)
        prev, prev_part = ring, part
    cg.cap(prev, "knit", centre=(0.0, 0.0, CUFF_END))
    return cg


def grip_stub(cg):
    """The controller's grip through the fist: a dark rounded bar, a little past the little finger and under the thumb."""
    n = 12
    u = Vector((0.0, 1.0, 0.0))
    w = GRIP_DIR.cross(u).normalized()
    rings = []
    for x, rk in ((-0.036, 0.55), (-0.033, 0.88), (-0.026, 1.0), (0.036, 1.0), (0.042, 0.85), (0.045, 0.5)):
        c = grip_centre(x)
        rings.append([cg.v(c + (u * math.cos(2 * math.pi * j / n) + w * math.sin(2 * math.pi * j / n)) * GRIP_R * 0.97 * rk)
                      for j in range(n)])
    for r0, r1 in zip(rings, rings[1:]):
        cg.band(r0, r1, lambda j: "grip")
    cg.cap(list(reversed(rings[0])), "grip", centre=grip_centre(-0.0375))
    cg.cap(rings[-1], "grip", centre=grip_centre(0.0462))


OPEN_CO = {}     # glove name -> the open hand's vertex positions (Blender axes), in the basis mesh's vertex order


def glove_right():
    cg = glove_cage()
    bm = subdivided("Glove_Right", cg, levels=1)
    detail_glove(bm)
    if OPEN_KEY:
        # The open hand: the same cage built in the open pose, smoothed and detailed the same way, so its vertices come
        # out in the same order as the fist's (checked face by face).
        bm_open = subdivided("Glove_Right_open", glove_cage("open"), levels=1)
        detail_glove(bm_open)
        same_topology(bm, bm_open)
        OPEN_CO["Glove_Right"] = [v.co.copy() for v in bm_open.verts]
        bm_open.free()
    # No grip stub in the fist (supervisor review 2026-12-16: it read as a black stick; the trainee holds a real
    # controller they cannot see). grip_stub() stays for reference.
    return finish("Glove_Right", bm, smooth_angle=62)


def same_topology(a, b):
    """Asserts two bmeshes have the same vertices and faces in the same order (each face's vertex indices)."""
    assert len(a.verts) == len(b.verts) and len(a.faces) == len(b.faces), \
        f"open pose: {len(b.verts)} vertices / {len(b.faces)} faces, closed {len(a.verts)} / {len(a.faces)}"
    for v in (a, b):
        v.verts.index_update()
        v.faces.index_update()
    for fa, fb in zip(a.faces, b.faces):
        assert [v.index for v in fa.verts] == [v.index for v in fb.verts], f"open pose: face {fa.index} differs"


def add_open_key(obj, coords):
    """Shape keys on a glove: "Basis" (the closed fist, the mesh as it is) and "Open" (the relaxed open hand)."""
    me = obj.data
    assert len(coords) == len(me.vertices), f"{obj.name}: {len(coords)} open positions for {len(me.vertices)} vertices"
    obj.shape_key_add(name="Basis", from_mix=False)
    key = obj.shape_key_add(name="Open", from_mix=False)
    for d, c in zip(key.data, coords):
        d.co = c
    key.value = 0.0
    me.shape_keys.use_relative = True
    return key


def detail_glove(bm):
    """On the smoothed glove: the cuff under the strap back on its exact ellipse, knit rib stripes, raised knuckle
    pads and the palm patch's inset seam band."""
    part = bm.faces.layers.int.get("part")
    # Cuff zone under the watch strap: back onto the ellipse (the strap's inner face is this ellipse + clearance).
    for v in bm.verts:
        p = b_pos(v)
        if -0.047 <= p.z <= -0.023:
            ang = math.atan2(p.x / CUFF_A, p.y / CUFF_B)
            q = Vector((CUFF_A * math.sin(ang), CUFF_B * math.cos(ang), p.z))
            v.co = u2b(q)
    # Knit ribs: alternate stripes round the cuff by angle (40 around after the subdivision).
    for f in bm.faces:
        if KIT_NAMES[f[part]] != "knit":
            continue
        c = b2u(f.calc_center_median())
        if c.z < SLEEVE_END[2] - 0.001:      # inside the sleeve: plain knit (also the 20-to-10 transition faces)
            f[part] = KIT_NAMES.index("knit2")
            continue
        ang = math.atan2(c.x / CUFF_A, c.y / CUFF_B)
        k = int(math.floor((math.degrees(ang) + 72.0 + 360.0) / 9.0)) % 2
        f[part] = KIT_NAMES.index("knit2" if k else "knit")
    bm.normal_update()
    # Raised pads (knuckle bar, the fingers' middle knuckles).
    pads = [f for f in bm.faces if KIT_NAMES[f[part]] == "pad"]
    res = bmesh.ops.inset_region(bm, faces=pads, thickness=0.0016, depth=0.0016, use_even_offset=True)
    set_part(bm, res["faces"], "pad")
    bm.normal_update()
    # The palm patch's border: a narrow, slightly sunk band.
    # LOD: only round the palm body's patch (the fingers' and thumb's leather fronts have no seam band).
    zone = bm.faces.layers.int.get("zone")
    palm = [f for f in bm.faces if KIT_NAMES[f[part]] == "palm" and zone is not None and f[zone] == 1]
    res = bmesh.ops.inset_region(bm, faces=palm, thickness=0.0012, depth=-0.0002, use_even_offset=True)
    set_part(bm, res["faces"], "seam")
    if zone is not None:
        bm.faces.layers.int.remove(zone)


def mirror_glove(src, name):
    obj = g.mirror_glove(src, name)
    obj.data.set_sharp_from_angle(angle=math.radians(62))
    return obj




# ---------------------------------------------------------------- sleeves

UPPER_LEN = g.UPPER_LEN     # 0.30 m, shoulder to elbow (ArmRig.armUpper), kept
FORE_LEN = g.FORE_LEN       # 0.192 m, elbow to the glove's SleeveEnd (ArmRig.armFore), kept
SLEEVE_SIDES = 20          # 14 (LOD, 2026-12-17) showed a many-sided outline this near the eye; back to 20 (2026-12-24)


def densify(profile, step=0.010):
    """Rings every `step` metres in the plain cloth, so that the creases have vertices to live on."""
    out = []
    for a, b in zip(profile, profile[1:]):
        out.append(a)
        if a[2] == "jacket" and b[1] > 0.04 and a[1] > 0.04:
            n = max(1, int(round((b[0] - a[0]) / step)))
            out += [(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n, a[2]) for i in range(1, n)]
    return out + [profile[-1]]


def creases(y, t, seed):
    """Creases of heavy work cloth, metres (at most about 4 mm in, 2 mm out): two families of slanting folds that cross,
    sharp in the valley and round on the crest, coming and going along the sleeve."""
    f = 0.0
    for turns, pitch, amp, ph in ((2, 48.0, 0.0024, 0.0), (-1, 67.0, 0.0024, 2.1), (3, -33.0, 0.0012, 4.0)):
        w = math.sin(turns * t + y * pitch + ph + seed + 0.7 * math.sin(t + seed))
        gate = 0.55 + 0.45 * math.sin(t * 1.0 + y * 31.0 + ph * 1.7 + seed)
        f += amp * gate * (0.5 - 1.5 * (1.0 - abs(w)) ** 1.3)
    return f


def tape(y0, r):
    """A 50 mm hi-vis tape band round a sleeve or the torso: 12.5 mm fluorescent, 25 mm reflective, 12.5 mm fluorescent."""
    return [(y0, r, "hivis"), (y0 + 0.0125, r, "reflective"), (y0 + 0.0375, r, "hivis"), (y0 + 0.050, r, "jacket")]


def revolve(cg, profile, length, sides, fold=None):
    """Rings round +y from a profile [(y metres, radius, part of the band after it)]; radius 0 is a pole. y is divided
    by length (the joint-to-joint span becomes 0..1). fold(y, theta) adds metres; theta from +z towards +x."""
    shade = cg.bm.verts.layers.float.new("shade")
    rings = []
    for y, r, _ in profile:
        if r <= 0:
            pole = cg.v((0.0, y / length, 0.0))
            pole[shade] = FOLD_BASE
            rings.append([pole])
            continue
        ring = []
        for j in range(sides):
            t = 2.0 * math.pi * j / sides
            rr = r + (fold(y, t) if fold else 0.0)
            vert = cg.v((math.sin(t) * rr, y / length, math.cos(t) * rr))
            vert[shade] = FOLD_BASE + (rr - r) / 0.0048        # deep creases darker, crests lighter
            ring.append(vert)
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1, part = rings[i], rings[i + 1], profile[i][2]
        if len(r0) == 1 or len(r1) == 1:
            ring, pole = (r1, r0[0]) if len(r0) == 1 else (r0, r1[0])
            for j in range(sides):
                cg.face([ring[j], ring[(j + 1) % sides], pole], part)
            continue
        cg.band(r0, r1, lambda j, p=part: p)


def upper_arm():
    """Shoulder (y 0) to elbow (y 1): a round sleeve, the shoulder end a dome that sinks into the torso's shoulder, the
    elbow end a soft round cap reaching past the joint, so a bent elbow shows no gap; a hi-vis band."""
    use_kit_palette()
    cg = Cage()
    prof = [(-0.054, 0, "jacket"), (-0.051, 0.019, "jacket"), (-0.044, 0.033, "jacket"), (-0.033, 0.043, "jacket"),
            (-0.019, 0.0495, "jacket"), (-0.005, 0.0525, "jacket"), (0.020, 0.0535, "jacket"), (0.060, 0.0525, "jacket"),
            (0.100, 0.0512, "jacket")]
    prof += tape(0.125, 0.0508)
    prof += [(0.215, 0.0490, "jacket"), (0.250, 0.0482, "jacket"), (0.280, 0.0476, "jacket"), (0.300, 0.0472, "jacket"),
             (0.316, 0.0458, "jacket"), (0.330, 0.0420, "jacket"), (0.341, 0.0345, "jacket"), (0.349, 0.0240, "jacket"),
             (0.3535, 0.0120, "jacket"), (0.355, 0, "jacket")]

    def fold(y, t):
        crook = max(0.0, -math.cos(t))                 # the inside of the elbow (-z)
        f = 0.0
        if 0.0 < y < 0.32:
            # The tape is sewn on and stiffer: the creases run on under it, much weaker.
            f += creases(y, t, 0.0) * smooth(0.0, 0.04, y) * (0.3 if 0.124 < y < 0.176 else 1.0)
        if 0.24 < y < 0.31:
            f += 0.0022 * crook * math.sin((y - 0.24) / 0.07 * math.pi * 2.0)
        return f
    revolve(cg, densify(prof), UPPER_LEN, SLEEVE_SIDES, fold)
    return finish("UpperArm", cg.bm, smooth_angle=70)


def forearm():
    """Elbow (y 0) to the hem (y 1) on the glove's SleeveEnd. The hem is a rolled cuff whose inside turns in to a lip
    just wider than the glove's cuff and closes 2.5 cm in with a cloth dome: from any side it is a sleeve end, never an
    open tube (v7's lining cap rendered black in Unity). A hi-vis band."""
    use_kit_palette()
    cg = Cage()
    h = FORE_LEN
    prof = [(-0.046, 0, "jacket"), (-0.043, 0.019, "jacket"), (-0.035, 0.032, "jacket"), (-0.023, 0.041, "jacket"),
            (-0.010, 0.0458, "jacket"), (0.0, 0.0468, "jacket"), (0.030, 0.0468, "jacket")]
    prof += tape(0.062, 0.0466)
    prof += [(0.140, 0.0464, "jacket"), (h - 0.034, 0.0466, "jacket"), (h - 0.022, 0.0478, "jacket"),
             (h - 0.012, 0.0494, "jacket"), (h - 0.004, 0.0502, "jacket"), (h + 0.0015, 0.0492, "jacket"),
             (h + 0.0045, 0.0462, "lining"), (h + 0.0040, 0.0412, "lining"), (h + 0.0010, 0.0362, "lining"),
             (h - 0.0060, 0.0346, "jacket_dark"), (h - 0.0150, 0.0336, "jacket_dark"), (h - 0.0210, 0.0290, "jacket_dark"),
             (h - 0.0245, 0.0170, "jacket_dark"), (h - 0.0255, 0, "jacket_dark")]

    def fold(y, t):
        crook = max(0.0, -math.cos(t))
        f = 0.0
        if 0.0 < y < h - 0.030:
            f += creases(y, t, 1.3) * smooth(0.0, 0.03, y) * smooth(h - 0.030, h - 0.045, y) * (0.3 if 0.061 < y < 0.113 else 1.0)
        if y < 0.045:
            f += 0.0016 * crook * math.sin(y / 0.045 * math.pi)
        if h - 0.036 < y < h - 0.006:
            f += 0.0012 * math.sin(4 * t + 0.6 + y * 40.0)          # gathered above the rolled hem
        return f
    revolve(cg, densify(prof), FORE_LEN, SLEEVE_SIDES, fold)
    return finish("Forearm", cg.bm, smooth_angle=70)


# ---------------------------------------------------------------- torso v5

SHOULDER_MESH = g.SHOULDER_MESH      # (+-0.19, 0.636, 0.055), kept (FeetStandIn.ShoulderMesh)
# Sections in Unity mesh space (origin at the hip joints' height, front +z, y stretched by FeetStandIn):
# (y, half width, front z at the sides of the chest, back z, dip: how far the front centre sinks in under the chin).
# The upper chest recedes under the chin (dip) so that no part of the jacket comes nearer than the 0.1 m near plane
# inside the view at any nod (near_plane_sweep); the shoulders stay forward round the shoulder joints.
TORSO = [(0.055, 0.170, 0.074, -0.095, 0.0), (0.090, 0.169, 0.082, -0.094, 0.0), (0.150, 0.168, 0.094, -0.094, 0.0),
         (0.230, 0.168, 0.104, -0.094, 0.0), (0.300, 0.168, 0.104, -0.095, 0.0), (0.370, 0.170, 0.099, -0.096, 0.0), (0.430, 0.176, 0.099, -0.097, 0.0),
         (0.480, 0.184, 0.096, -0.097, 0.006), (0.520, 0.193, 0.092, -0.096, 0.022), (0.555, 0.201, 0.092, -0.094, 0.046),
         (0.590, 0.206, 0.094, -0.091, 0.052), (0.620, 0.206, 0.094, -0.087, 0.046), (0.645, 0.198, 0.092, -0.082, 0.034),
         (0.668, 0.176, 0.090, -0.074, 0.018), (0.688, 0.132, 0.089, -0.064, 0.006), (0.703, 0.094, 0.090, -0.054, 0.0)]
# The collar: a stand-up band round the neck, rolled over at the top into a lining that closes with a dome inside.
COLLAR = [(0.712, 0.084, 0.091, -0.051, "jacket_dark"), (0.722, 0.082, 0.090, -0.051, "jacket"),
          (0.748, 0.080, 0.088, -0.052, "jacket"), (0.756, 0.076, 0.084, -0.048, "lining"),
          (0.752, 0.068, 0.077, -0.041, "lining"), (0.738, 0.066, 0.075, -0.039, "lining")]
COLLAR_DOME = 0.728
TORSO_BANDS = [(0.120, 0.170), (0.360, 0.410)]      # hi-vis tape round the torso
CHEST_POCKET = (0.422, 0.494, 0.040, 0.125)         # y from, y to, |x| from, |x| to
HIP_POCKET = (0.190, 0.290, 0.068, 0.148)
ZIP_X, PLACKET_X = 0.004, 0.0125
SE_EXP = 0.65                                       # superellipse exponent of the sections (rounded boxes)


def torso_params(y):
    """The section parameters at a height (linear between the table's rows)."""
    rows = TORSO
    if y <= rows[0][0]:
        return rows[0][1:]
    for a, b in zip(rows, rows[1:]):
        if y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return tuple(pa + (pb - pa) * t for pa, pb in zip(a[1:], b[1:]))
    return rows[-1][1:]


def section_point(theta, y, w, zf, zb, dip):
    """theta 0 = front centre, 90 = the right side (+x)."""
    s, c = math.sin(theta), math.cos(theta)
    x = w * math.copysign(abs(s) ** SE_EXP, s)
    zm = (zf + zb) * 0.5
    if c >= 0:
        z = zm + (zf - zm) * abs(c) ** SE_EXP
        z -= dip * math.exp(-(x / 0.075) ** 2) * min(1.0, c * 3.0)
    else:
        z = zm - (zm - zb) * abs(c) ** SE_EXP
    return Vector((x, y, z))


def torso_point(theta, y):
    return section_point(theta, y, *torso_params(y))


def theta_for_x(x, w):
    """The angle whose section point lies at x (front half)."""
    return math.copysign(math.asin(min(1.0, abs(x / w)) ** (1.0 / SE_EXP)), x)


def torso_angles(w):
    tz, tp = theta_for_x(ZIP_X, w), theta_for_x(PLACKET_X, w)
    # Front every 10 degrees; the back (never seen from the eye) every 20 (LOD).
    rest = [math.radians(a) for a in list(range(10, 100, 10)) + [110, 130, 150, 170]]
    return ([tz, tp] + rest + [math.pi] + [-a for a in reversed(rest)] + [-tp, -tz])


def torso_v5():
    use_kit_palette()
    cg = Cage()
    ys = {r[0] for r in TORSO}
    for a, b in TORSO_BANDS:
        ys |= {a, a + 0.0125, a + 0.0375, b}
    for p in (CHEST_POCKET, HIP_POCKET):
        ys |= {p[0], p[1]}
    ys = sorted(ys)
    rings, ring_ys = [], []
    for y in ys:
        w, zf, zb, dip = torso_params(y)
        rings.append([cg.v(section_point(t, y, w, zf, zb, dip)) for t in torso_angles(w)])
        ring_ys.append(y)
    n = len(rings[0])

    def band_part(y0, y1):
        ym = (y0 + y1) / 2
        for a, b in TORSO_BANDS:
            if a <= ym <= b:
                return "reflective" if a + 0.0125 <= ym <= a + 0.0375 else "hivis"
        return "jacket"

    def column_part(j, base):
        if j == n - 1:                     # between -zip and +zip (the ring closes there)
            return "zip"
        if j in (0, n - 2):               # placket either side of the zip
            return "jacket_dark"
        return base
    for i in range(len(rings) - 1):
        base = band_part(ring_ys[i], ring_ys[i + 1])
        cg.band(rings[i], rings[i + 1], lambda j, b=base: column_part(j, b))
    cg.cap(list(reversed(rings[0])), "jacket", centre=(0.0, ys[0] + 0.01, -0.01))
    # Collar rings: the same angles as the last section (zip on).
    prev = rings[-1]
    prev_part = "jacket"
    for y, w, zf, zb, part in COLLAR:
        ring = [cg.v(section_point(t, y, w, zf, zb, 0.0)) for t in torso_angles(TORSO[-1][1])]
        cg.band(prev, ring, lambda j, b=prev_part: column_part(j, b) if b == "jacket" else b)
        prev, prev_part = ring, part
    cg.cap(prev, "lining", centre=(0.0, COLLAR_DOME, 0.018))
    shell = set(cg.bm.verts)
    for sx in (-1.0, 1.0):
        pocket(cg, sx, CHEST_POCKET, flap=0.022)
        pocket(cg, sx, HIP_POCKET, flap=0.024)
    # The jacket's shell is pushed out of the near plane's way, then smoothed where it moved, a few times.
    for k in range(4):
        moved = fit_clearance(cg.bm, [v for v in cg.bm.verts if v in shell])
        if not moved or k == 3:
            break
        region = set(moved)
        for v in moved:
            for e in v.link_edges:
                region.add(e.other_vert(v))
        for _ in range(3):
            bmesh.ops.smooth_vert(cg.bm, verts=[v for v in region if v in shell], factor=0.5, use_axis_x=False,
                                  use_axis_y=True, use_axis_z=True)
    zip_pull(cg)
    obj = finish("Torso_v5", cg.bm, smooth_angle=80)
    for name, sx in (("ShoulderL", -1.0), ("ShoulderR", 1.0)):
        e = bpy.data.objects.new(name, None)
        e.empty_display_size = 0.03
        bpy.context.scene.collection.objects.link(e)
        e.parent = obj
        e.matrix_parent_inverse = Matrix.Identity(4)
        e.location = u2b((sx * SHOULDER_MESH[0], SHOULDER_MESH[1], SHOULDER_MESH[2]))
    return obj


def eye_poses(half_fov=50.0, yaws=range(-50, 51, 10), levels=(1.5, 1.65, 1.8)):
    """(level eye, eye position, forward, up, right) for both eyes over pitch 0..88 and the yaws (FeetStandIn's head
    model, the body root at the origin facing +z)."""
    out = []
    for level in levels:
        for pitch in range(0, 89, 2):
            for yaw in yaws:
                eye, fwd, up = head_pose(level, pitch, yaw)
                right = Vector((math.cos(math.radians(yaw)), 0.0, -math.sin(math.radians(yaw))))
                for ipd in (-0.032, 0.032):
                    out.append((level, eye + right * ipd, fwd, up, right))
    return out


def fit_clearance(bm, candidates, half_fov=50.0, near=0.10, margin=0.004, centre_x=0.165, yaws=range(-40, 41, 10)):
    """Pushes back (then down) every vertex of the chest, collar and neck opening (|x| < centre_x) that some head pose
    would see nearer than the near plane (+ margin): pitch 0..88, yaw -40..40, both eyes, level eyes 1.5 / 1.65 / 1.8 m
    (the torso's stretch differs). The shoulders keep their shape (the upper arm's cap covers them)."""
    import numpy as np
    t = math.tan(math.radians(half_fov))
    poses = eye_poses(half_fov, yaws=yaws)
    levels = sorted({p[0] for p in poses})
    verts = [v for v in candidates if abs(b2u(v.co).x) < centre_x and b2u(v.co).y > 0.45]
    P = np.array([tuple(b2u(v.co)) for v in verts])
    moved = np.zeros(len(verts), dtype=bool)
    for it in range(80):
        bad = np.zeros(len(verts), dtype=bool)
        for level in levels:
            hip, sc = hip_and_scale(level)
            W = np.stack([P[:, 0], hip + P[:, 1] * sc, P[:, 2] - 0.04], axis=1)
            for lv, e, f, u, r in poses:
                if lv != level:
                    continue
                d = W - np.array(e)
                depth = d @ np.array(f)
                m = (depth > 0) & (depth < near + margin) & (np.abs(d @ np.array(u)) < depth * t + margin) \
                    & (np.abs(d @ np.array(r)) < depth * t + margin)
                bad |= m
        if not bad.any():
            break
        moved |= bad
        # Back first; past the neck's line (z 0.02) down instead.
        back = bad & (P[:, 2] > -0.03)
        P[back, 2] -= 0.0015
        down = bad & ~back
        P[down, 1] -= 0.0015
    for v, p, m in zip(verts, P, moved):
        if m:
            v.co = u2b(Vector(p))
    left = [tuple(round(float(c), 3) for c in p) for p, b_ in zip(P, bad) if b_] if bad.any() else []
    print(f"[v8] clearance fit: {int(moved.sum())} vertices moved, {it} passes, still near: {left[:6]}", flush=True)
    return [v for v, m in zip(verts, moved) if m]


def surface_normal(theta, y):
    e = 1e-4
    p = torso_point(theta, y)
    dt = torso_point(theta + e, y) - torso_point(theta - e, y)
    dy = torso_point(theta, y + e) - torso_point(theta, y - e)
    n = dt.cross(dy).normalized()
    if n.dot(Vector((p.x, 0.0, p.z + 0.005))) < 0:
        n = -n
    return p, n


def patch(cg, xs, ys, off, part, wall_part, bottom_off=-0.002, round_top=0.0):
    """A slab on the torso's front over a grid of x (metres, mapped to angles per height) and heights: its top offset by
    off along the surface normal (round_top lifts the middle a little more), side walls down into the surface."""
    grid, base = [], []
    for y in ys:
        w = torso_params(y)[0]
        row, brow = [], []
        for i, x in enumerate(xs):
            p, nrm = surface_normal(theta_for_x(x, w), y)
            u = abs(2.0 * i / (len(xs) - 1) - 1.0)
            row.append(cg.v(p + nrm * (off + round_top * (1.0 - u * u))))
            brow.append(cg.v(p + nrm * bottom_off))
        grid.append(row)
        base.append(brow)
    for r in range(len(ys) - 1):
        for c in range(len(xs) - 1):
            cg.face([grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]], part)
    # Walls round the border, rounded: a chamfer ring 2 mm out at 60 % height, then a sloped skirt to the surface
    # 4.5 mm out (soft-shaded edges instead of a sharp slab).
    border = ([(0, c) for c in range(len(xs))] + [(r, len(xs) - 1) for r in range(1, len(ys))]
              + [(len(ys) - 1, c) for c in range(len(xs) - 2, -1, -1)] + [(r, 0) for r in range(len(ys) - 2, 0, -1)])
    xsign = 1.0 if xs[-1] > xs[0] else -1.0
    mid, low = {}, {}
    for r, c in border:
        dx = (-xsign if c == 0 else xsign if c == len(xs) - 1 else 0.0)
        dy = (-1.0 if r == 0 else 1.0 if r == len(ys) - 1 else 0.0)
        for store, out, h in ((mid, 0.002, off * 0.6), (low, 0.0045, bottom_off)):
            y = ys[r] + dy * out
            pt, nrm = surface_normal(theta_for_x(xs[c] + dx * out, torso_params(y)[0]), y)
            store[(r, c)] = cg.v(pt + nrm * h)
    for v in [v for row in base for v in row]:
        if not v.link_faces:
            cg.bm.verts.remove(v)
    for (r0, c0), (r1, c1) in zip(border, border[1:] + border[:1]):
        cg.face([grid[r0][c0], mid[(r0, c0)], mid[(r1, c1)], grid[r1][c1]], part)
        cg.face([mid[(r0, c0)], low[(r0, c0)], low[(r1, c1)], mid[(r1, c1)]], wall_part)


def pocket(cg, sx, spec, flap):
    y0, y1, x0, x1 = spec
    xs = [sx * (x0 + (x1 - x0) * k / 4) for k in range(5)]
    if sx < 0:
        xs = list(reversed(xs))
    body_top = y1 - flap * 0.55
    patch(cg, xs, [y0, (y0 + body_top) / 2, body_top], 0.0035, "jacket", "jacket_dark", round_top=0.002)
    # The flap: wider by 4 mm each side, over the pocket's top, its lower edge proud of the pocket.
    xf = [xs[0] - 0.004] + xs[1:-1] + [xs[-1] + 0.004]
    patch(cg, xf, [y1 - flap, y1 - flap * 0.5, y1], 0.0065, "jacket", "jacket_dark", round_top=0.0015)


def zip_pull(cg):
    y = 0.738
    p = section_point(0.0, y, *COLLAR[2][1:4], 0.0)
    nrm = Vector((0.0, 0.0, 1.0))
    g.ubox(cg_builder_shim(cg), p + nrm * 0.004 + Vector((0, -0.009, 0)), (0.009, 0.018, 0.003), "metal",
           axes=(Vector((1, 0, 0)), Vector((0, 1, 0)), nrm))


class cg_builder_shim:
    """Lets gloves.ubox (which takes a scene_props Builder) draw into a Cage."""

    def __init__(self, cg):
        self.cg = cg
        self.bm = cg.bm

    def face(self, verts, part):
        return self.cg.face(verts, part)


# ---------------------------------------------------------------- export and checks

def export(root):
    path = g.export(root)
    return path


def check_exports(paths):
    ok = True
    info = {os.path.basename(p): fbx_inspect.inspect(p) for p in paths.values()}
    lines = []
    for f, models in info.items():
        for name, i in models.items():
            lines.append(f"{f}: {name} ({i['type']}) parent={i['parent']} pos={i['position']} x={i['x']} y={i['y']} "
                         f"z={i['z']}" + (f" bounds={i['bounds']}" if "bounds" in i else ""))
    close = g.close
    if "Glove_Left.fbx" in info:
        left, right = info["Glove_Left.fbx"], info["Glove_Right.fbx"]
        m = left["WatchMount"]
        for k, v in dict(position=WATCH_MOUNT, x=(0, 0, 1), y=(0, 1, 0), z=(-1, 0, 0)).items():
            good = close(m[k], v)
            ok &= good
            lines.append(f"{'ok' if good else 'FAIL'} WatchMount {k} = {m[k]} (want {v})")
        for side, models in (("Right", right), ("Left", left)):
            e = models["SleeveEnd"]
            good = close(e["position"], SLEEVE_END) and e["parent"] == f"Glove_{side}"
            ok &= good
            lines.append(f"{'ok' if good else 'FAIL'} Glove_{side} SleeveEnd at {e['position']}")
            b = models[f"Glove_{side}"]["bounds"]
            lines.append(f"   Glove_{side} bounds {b}")
    if "Torso_v5.fbx" in info:
        t = info["Torso_v5.fbx"]
        for name, sx in (("ShoulderL", -1), ("ShoulderR", 1)):
            want = (sx * SHOULDER_MESH[0], SHOULDER_MESH[1], SHOULDER_MESH[2])
            good = close(t[name]["position"], want)
            ok &= good
            lines.append(f"{'ok' if good else 'FAIL'} {name} at {t[name]['position']}")
    if "Wristwatch_Worn.fbx" in info:
        w = info["Wristwatch_Worn.fbx"]
        good = close(w["Face"]["position"], (0.0, 0.014, 0.0)) and close(w["Face"]["y"], (0, 1, 0))
        ok &= good
        lines.append(f"{'ok' if good else 'FAIL'} Wristwatch_Worn Face at {w['Face']['position']}")
    text = "\n".join(lines)
    print(text, flush=True)
    with open(os.path.join(PREVIEW, f"{TAG}_fbx_check.txt"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(text + "\n")
    return ok


def cuff_fit(glove):
    """The glove cuff's half width and half thickness at the watch (the strap's inner face sits on them)."""
    pts = [b2u(v.co) for v in glove.data.vertices]
    ring = [p for p in pts if abs(p.z - WATCH_MOUNT[2]) < 0.004]
    return max(abs(p.x) for p in ring), max(p.y for p in ring), min(p.y for p in ring)


# ---------------------------------------------------------------- near-plane sweep (torso)

def head_pose(level_eye, pitch, yaw):
    """FeetStandIn's head model, the body root at the origin facing +z: the level eye 0.12 m ahead of the root."""
    neck = Vector((0.0, level_eye - 0.075, 0.12 - 0.0805))
    p, yw = math.radians(pitch), math.radians(yaw)
    fwd = Vector((math.sin(yw) * math.cos(p), -math.sin(p), math.cos(yw) * math.cos(p)))
    up = Vector((math.sin(yw) * math.sin(p), math.cos(p), math.cos(yw) * math.sin(p)))
    eye = neck + up * 0.075 + fwd * 0.0805
    return eye, fwd, up


def hip_and_scale(level_eye):
    hip = min(max(level_eye * 0.55, 0.35), 1.0)
    s = min(max((level_eye - 0.30 - hip) / 0.50, 0.15), 1.15)
    return hip, s


def near_plane_sweep(obj, label, half_fov=50.0, near=0.10, yaws=range(-50, 51, 10)):
    """Every vertex and face centre of the torso, posed as FeetStandIn does for level eyes of 1.5, 1.65 and 1.8 m, seen
    from both eyes (+-32 mm) at pitch 0..88 and the given yaws: counts the samples inside the view nearer than the near
    plane (they would be cut open)."""
    import numpy as np
    me = obj.data
    pts = [b2u(v.co) for v in me.vertices] + [b2u(p.center) for p in me.polygons]
    P = np.array([(p.x, p.y, p.z) for p in pts])
    t = math.tan(math.radians(half_fov))
    lines, worst_all = [], 0
    for level in (1.5, 1.65, 1.8):
        hip, s = hip_and_scale(level)
        W = np.stack([P[:, 0], hip + P[:, 1] * s, P[:, 2] - 0.04], axis=1)
        bad = []
        for pitch in range(0, 89, 2):
            for yaw in yaws:
                eye, fwd, up = head_pose(level, pitch, yaw)
                right = Vector((math.cos(math.radians(yaw)), 0.0, -math.sin(math.radians(yaw))))   # Unity axes
                for ipd in (-0.032, 0.032):
                    e = np.array(eye + right * ipd)
                    d = W - e
                    depth = d @ np.array(fwd)
                    vert = d @ np.array(up)
                    hor = d @ np.array(right)
                    m = (depth > 0) & (depth < near) & (np.abs(vert) < depth * t) & (np.abs(hor) < depth * t)
                    if m.any():
                        k = int(np.argmin(np.where(m, depth, 9)))
                        bad.append((pitch, yaw, ipd, int(m.sum()), tuple(round(float(c), 3) for c in P[k])))
        worst_all += len(bad)
        by_yaw = {}
        for pitch, yaw, ipd, cnt, pt in bad:
            by_yaw.setdefault(yaw, []).append(pitch)
        detail = ", ".join(f"yaw {y}: pitch {min(v)}-{max(v)}" for y, v in sorted(by_yaw.items()))
        worst = max(bad, key=lambda b_: b_[3]) if bad else None
        lines.append(f"{label} level eye {level}: hip {hip:.3f}, torso scale {s:.3f}: {len(bad)} of "
                     f"{45 * len(list(yaws)) * 2} eye poses cut" + ("" if not bad else f" ({detail}); worst {worst}"))
    text = f"[v8] near-plane sweep ({label}, half FOV {half_fov}, near {near}, yaw {min(yaws)}..{max(yaws)}):\n  " + "\n  ".join(lines)
    print(text, flush=True)
    return worst_all, text


# ---------------------------------------------------------------- previews

class Stage:
    """The preview scene: kits imported from the staged FBX files, as Unity will load them, and visibility groups."""

    def __init__(self):
        for o in list(bpy.data.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        self.cam = g.setup_render()
        self.everything = []
        self.leather = g.plain_material("P_Leather", srgb((0.46, 0.36, 0.25)), 0.88)
        self.rubber = g.plain_material("P_Rubber", srgb((0.04, 0.04, 0.04)), 0.9)
        self.cloth = g.plain_material("P_Trousers", srgb((0.1, 0.11, 0.15)), 0.95)
        self.boot_mats = {"Leather": self.leather, "Rubber": self.rubber, "Cloth": self.cloth}

    def track(self, root):
        for o in [root] + list(root.children_recursive):
            self.everything.append(o)
        return root

    def show(self, roots):
        keep = set()
        for r in roots:
            keep.add(r)
            keep.update(r.children_recursive)
        for o in self.everything:
            o.hide_render = o not in keep

    def load(self, path, mats):
        root, objs = g.import_fbx(path)
        for o in objs.values():
            if o.type == "MESH":
                g.assign(o, mats)
                if o.name.startswith("Face"):
                    o.data.materials.clear()
                    o.data.materials.append(g.face_material())
        return self.track(root), objs

    def copy(self, obj):
        c = obj.copy()
        bpy.context.scene.collection.objects.link(c)
        return self.track(c)

    def shot(self, name, loc, look, **kw):
        path = os.path.join(PREVIEW, name)
        g.shot(self.cam, loc, look, path, **kw)
        return path


def load_kit(stage, folder, version):
    """One kit (v7 or v8): gloves (watch on the left mount), sleeves for both arms, torso."""
    if version == 7:
        img = bpy.data.images.load(os.path.join(folder, "GlovesPalette.png"))
        glove_mat = g.palette_material("GlovesPalette_v7", img)
        jacket = g.plain_material("Jacket_unity", srgb((0.2, 0.21, 0.18)), 0.95)
        inside = g.plain_material("JacketInside_unity", srgb((0.03, 0.03, 0.028)), 0.98)
        mats = {"GlovesPalette": glove_mat, "ScenePropsPalette": g.props_material(), "Jacket": jacket,
                "JacketInside": inside}
        torso_name = "Torso_v4"
    else:
        mats = {"GlovesPalette": kit_material(), "ScenePropsPalette": g.props_material()}
        torso_name = "Torso_v5"
    kit = {}
    kit["right"], _ = stage.load(os.path.join(folder, "Glove_Right.fbx"), mats)
    kit["left"], left_objs = stage.load(os.path.join(folder, "Glove_Left.fbx"), mats)
    kit["watch"], _ = stage.load(os.path.join(folder, "Wristwatch_Worn.fbx"), mats)
    mount = next(o for o in left_objs.values() if o.name.startswith("WatchMount"))
    kit["watch"].parent = mount
    kit["watch"].matrix_parent_inverse = Matrix.Identity(4)
    kit["watch"].matrix_basis = Matrix.Identity(4)
    kit["upper_r"], _ = stage.load(os.path.join(folder, "UpperArm.fbx"), mats)
    kit["fore_r"], _ = stage.load(os.path.join(folder, "Forearm.fbx"), mats)
    kit["upper_l"] = stage.copy(kit["upper_r"])
    kit["fore_l"] = stage.copy(kit["fore_r"])
    kit["torso"], _ = stage.load(os.path.join(folder, torso_name + ".fbx"), mats)
    kit["version"] = version
    return kit


def kit_roots(kit, torso=True, arms=True):
    r = [kit["right"], kit["left"]]
    if arms:
        r += [kit["upper_r"], kit["fore_r"], kit["upper_l"], kit["fore_l"]]
    if torso:
        r.append(kit["torso"])
    return r


def load_body(stage):
    body = {}
    for name in ("Boot_Left", "Boot_Right", "Leg", "Hips"):
        root, _ = g.import_fbx(os.path.join(g.BOOTS, name + ".fbx"))
        g.assign(root, stage.boot_mats)
        body[name] = stage.track(root)
    body["Leg_R"] = stage.copy(body["Leg"])
    return body


def anchor_pose(level_eye, side, ahead=0.35, below=0.45, out=0.20, pitch_down=25.0, yaw_in=8.0, roll=0.0):
    """A Touch controller anchor held ahead of the body (side +1 right, -1 left): position from the level eye, its +z
    pitched down and turned in."""
    ap = Vector((side * out, level_eye - below, 0.12 + ahead))
    p, y = math.radians(pitch_down), math.radians(yaw_in)
    az = Vector((-side * math.sin(y) * math.cos(p), -math.sin(p), math.cos(y) * math.cos(p)))
    ax, ay, az = g.look_rotation(az, (0, 1, 0))
    if roll:
        rm = Matrix.Rotation(math.radians(roll) * side, 3, az)
        ax, ay = rm @ ax, rm @ ay
    return ax, ay, az, ap


WRIST_OFFSET = Vector((0.02, -0.015, -0.08))     # ControllerHands.wristOffset (right; x mirrored left)


def glove_on_anchor(anchor, side):
    """ControllerHands.FrameOnAnchor + GloveRotation, gripRotation 0: the glove's axes and wrist on an anchor."""
    ax, ay, az, ap = anchor
    wrist = ap + ax * (WRIST_OFFSET.x * side) + ay * WRIST_OFFSET.y + az * WRIST_OFFSET.z
    if side > 0:
        return -ay, ax, az, wrist           # right: little finger down (-anchor y), back of the hand to anchor +x
    return ay, -ax, az, wrist               # left: thumb up, back of the hand to anchor -x


ARM = dict(upper=UPPER_LEN, fore=FORE_LEN, stretch=0.15, shoulder_reach=0.06, cuff_slide=0.04, wrist_flex=60.0,
           wrist_side=25.0, forearm_twist=0.5)      # PrototypeSettings arm defaults (ArmRig.SolveHand, 2026-12-16)


def reach_limit():
    """ArmRig.ReachLimit: shoulder to SleeveEnd within which the sleeve still meets the glove."""
    return (ARM["upper"] + ARM["fore"]) * (1 + ARM["stretch"]) + ARM["shoulder_reach"] + ARM["cuff_slide"]


def arm_solve(shoulder, sleeve_end, glove_axes, pole, last_angle=0.0):
    """ArmRig.SolveHand (2026-12-16): the shoulder comes forward, the hem slides back along the cuff, the bones stretch;
    in reach the elbow is chosen on its circle so the forearm continues the glove's line. glove_axes = (x, y, z) of the
    glove. Returns (root, elbow, end, hem slide)."""
    gx, gy, gz = glove_axes
    upper, fore = ARM["upper"], ARM["fore"]
    reach, stretch = upper + fore, ARM["stretch"]
    to_hand = sleeve_end - shoulder
    distance = to_hand.length
    dirv = to_hand / distance if distance > 1e-5 else Vector((0, -1, 0))
    root = shoulder + dirv * min(max(distance - reach, 0.0), ARM["shoulder_reach"])
    hem = sleeve_end.copy()
    slide = 0.0
    most = reach * (1 + stretch)
    from_root = sleeve_end - root
    if from_root.length > reach and ARM["cuff_slide"] > 0:
        b = gz.dot(from_root)
        disc = b * b - (from_root.length_squared - reach * reach)
        k = b - math.sqrt(disc) if disc >= 0 else b
        slide = min(max(k, 0.0), ARM["cuff_slide"])
        hem = sleeve_end - gz * slide
    d = hem - root
    length = d.length
    axis = d / length if length > 1e-5 else dirv
    if length >= most:
        to_end = sleeve_end - root
        if to_end.length_squared > 1e-10:
            axis = to_end.normalized()
        return root, root + axis * upper * (1 + stretch), root + axis * most, slide
    scale = max(1.0, length / reach)
    u, f = upper * scale, fore * scale
    least = abs(u - f) + 1e-4
    if length < least:
        length, hem = least, root + axis * least
    x = (u * u - f * f + length * length) / (2 * length)
    h = math.sqrt(max(u * u - x * x, 0.0))
    centre = root + axis * x
    b1 = pole - axis * pole.dot(axis)
    b1.normalize()
    b2 = axis.cross(b1)             # the same formula as Unity's Vector3.Cross on Unity-axis numbers
    if h < 1e-4:
        return root, centre, hem, slide
    flex_max, side_max = math.radians(ARM["wrist_flex"]), math.radians(ARM["wrist_side"])

    def local(v):
        return Vector((v.dot(gx), v.dot(gy), v.dot(gz)))

    def wrap(a):
        return (a + math.pi) % (2 * math.pi) - math.pi

    def cost(a):
        e = centre + (b1 * math.cos(a) + b2 * math.sin(a)) * h
        l = local((hem - e).normalized())
        flex, side = math.atan2(l.y, l.z), math.atan2(l.x, l.z)
        of, os_ = max(0.0, abs(flex) - flex_max), max(0.0, abs(side) - side_max)
        off, jump = wrap(a), wrap(a - last_angle)
        raised = max(0.0, e.y - root.y + 0.05)
        return 12 * (of * of + os_ * os_) + 0.5 * (flex * flex + 2 * side * side) + 0.35 * off * off + 0.1 * jump * jump \
            + 60 * raised * raised
    n = 36
    best, best_cost = 0.0, float("inf")
    for i in range(n):
        a = (i - n // 2) * (2 * math.pi / n)
        c = cost(a)
        if c < best_cost:
            best, best_cost = a, c
    step = math.pi / n
    for _ in range(4):
        lo, hi = cost(best - step), cost(best + step)
        if lo < best_cost and lo <= hi:
            best_cost, best = lo, best - step
        elif hi < best_cost:
            best_cost, best = hi, best + step
        step *= 0.5
    elbow = centre + (b1 * math.cos(best) + b2 * math.sin(best)) * h
    bent = local((hem - elbow).normalized())
    flex_now, side_now = math.atan2(bent.y, bent.z), math.atan2(bent.x, bent.z)
    if abs(flex_now) <= flex_max and abs(side_now) <= side_max:
        return root, elbow, hem, slide
    flex_at = min(max(flex_now, -flex_max), flex_max)
    side_at = min(max(side_now, -side_max), side_max)
    lv = Vector((math.tan(side_at), math.tan(flex_at), 1.0)).normalized()
    along = gx * lv.x + gy * lv.y + gz * lv.z
    ideal = hem - along * f
    to_ideal = ideal - root
    if to_ideal.length_squared < 1e-8:
        return root, elbow, hem, slide
    moved_root = ideal - to_ideal.normalized() * u
    budget = max(0.0, ARM["shoulder_reach"] - (root - shoulder).length)
    move = (moved_root - root).length
    t = 1.0 if move <= budget else budget / move
    if t <= 0:
        return root, elbow, hem, slide
    elbow_at = elbow.lerp(ideal, t)
    from_elbow = root - elbow_at
    if from_elbow.length_squared > 1e-8:
        root = elbow_at + from_elbow.normalized() * u
    return root, elbow_at, hem, slide


def place_arm_segment(obj, a, b, pole):
    """ArmRig.PlaceSegment: +y along the segment (scaled to its length), +z turned to the pole."""
    d = b - a
    y = d.normalized()
    z = (pole - y * pole.dot(y)).normalized()
    x = y.cross(z)          # Unity LookRotation(z, y): x = y x z (left-handed axes)
    g.place(obj, x, y, z, a, (1.0, d.length, 1.0))


def pose_rig(kit, body, level_eye, anchors, log=None):
    """FeetStandIn (level-eye stretch) and ArmRig for a body facing +z with its root at the origin."""
    hip, s = hip_and_scale(level_eye)
    ident = ((1, 0, 0), (0, 1, 0), (0, 0, 1))
    g.place(kit["torso"], *ident, (0.0, hip, -0.04), (1.0, s, 1.0))
    if body:
        g.place(body["Hips"], *ident, (0.0, hip, -0.04))
        for side, boot, leg in ((-1, body["Boot_Left"], body["Leg"]), (1, body["Boot_Right"], body["Leg_R"])):
            bp = Vector((side * 0.11, 0.0, 0.02))
            g.place(boot, *ident, bp)
            g.place_segment(leg, bp + Vector((0.0, 0.13, -0.09)), (side * 0.10, hip, -0.02))
    info = {}
    for side in (1, -1):
        gx, gy, gz, wrist = glove_on_anchor(anchors[side], side)
        g.place(kit["right" if side > 0 else "left"], gx, gy, gz, wrist)
        shoulder = Vector((side * SHOULDER_MESH[0], hip + SHOULDER_MESH[1] * s, -0.04 + SHOULDER_MESH[2]))
        target = wrist - gz * (-SLEEVE_END[2])
        pole = Vector((0.6 * side, -1.0, -0.25))
        root, elbow, end, slide = arm_solve(shoulder, target, (gx, gy, gz), pole)
        up_o, fo_o = (kit["upper_r"], kit["fore_r"]) if side > 0 else (kit["upper_l"], kit["fore_l"])
        place_arm_segment(up_o, root, elbow, pole)
        # The forearm rolls with half the hand's roll (ArmRig.LateUpdate).
        axis = end - elbow
        bend_dir = pole - axis.normalized() * pole.dot(axis.normalized())
        if axis.length > 1e-4 and bend_dir.length > 1e-4:
            an = axis.normalized()

            def signed(a_, b_):
                a_, b_ = (a_ - an * a_.dot(an)).normalized(), (b_ - an * b_.dot(an)).normalized()
                return math.atan2(a_.cross(b_).dot(an), a_.dot(b_))      # Unity SignedAngle, same numbers
            outward = Vector((side, 0.0, 0.0))
            roll = (signed(bend_dir, gy) - signed(bend_dir, outward) + math.pi) % (2 * math.pi) - math.pi
            bend_dir = Matrix.Rotation(ARM["forearm_twist"] * roll, 3, an) @ bend_dir
        place_arm_segment(fo_o, elbow, end, bend_dir)
        lv = (end - elbow).normalized()
        lv = Vector((lv.dot(gx), lv.dot(gy), lv.dot(gz)))
        flex, sideb = math.degrees(math.atan2(lv.y, lv.z)), math.degrees(math.atan2(lv.x, lv.z))
        gap = (target - end).length
        info[side] = (flex, gap)
        if log is not None:
            log.append(f"side {side}: shoulder to SleeveEnd {(target - shoulder).length:.3f} m "
                       f"({(target - shoulder).length / reach_limit() * 100:.0f} % of ReachLimit {reach_limit():.3f}), "
                       f"shoulder drawn {(root - shoulder).length * 100:.1f} cm, hem slid {slide * 100:.1f} cm, "
                       f"wrist flex {flex:.0f} / side {sideb:.0f} deg, sleeve end short by {max(0.0, gap - slide) * 100:.1f} cm")
    return info


def side_by_side(paths, out):
    import numpy as np
    imgs = [bpy.data.images.load(p) for p in paths]
    arrs = []
    for im in imgs:
        a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], 4)
        arrs.append(a)
    h = min(a.shape[0] for a in arrs)
    sep = np.ones((h, 6, 4), dtype=np.float32)
    parts = []
    for i, a in enumerate(arrs):
        if i:
            parts.append(sep)
        parts.append(a[:h])
    full = np.concatenate(parts, axis=1)
    img = bpy.data.images.new(os.path.basename(out), full.shape[1], full.shape[0], alpha=True)
    img.pixels = full.ravel().tolist()
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    for im in imgs:
        bpy.data.images.remove(im)
    bpy.data.images.remove(img)
    print("[v8] Side by side:", out, flush=True)
    return out


def previews(log):
    st = Stage()
    v8 = load_kit(st, STAGING, 8)
    have_v7 = os.path.exists(os.path.join(V7_STAGING, "Torso_v4.fbx"))
    v7 = load_kit(st, V7_STAGING, 7) if have_v7 else None
    body = load_body(st)
    site = g.build_site()
    st.everything.extend(site)
    backdrop = bpy.data.objects.new("Backdrop", bpy.data.meshes.new("Backdrop"))
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=4)
    gb.to_mesh(backdrop.data)
    gb.free()
    backdrop.data.materials.append(g.plain_material("P_Backdrop", (0.18, 0.18, 0.19), 0.8))
    bpy.context.scene.collection.objects.link(backdrop)
    st.everything.append(backdrop)
    ident = ((1, 0, 0), (0, 1, 0), (0, 0, 1))
    T = TAG

    # --- 1. each glove alone (the far kits parked out of the way)
    for k in ([v7] if v7 else []) + [v8]:
        for name in ("torso", "upper_r", "fore_r", "upper_l", "fore_l"):
            g.place(k[name], *ident, (5.0, 0.0, 5.0))
    g.place(v8["right"], *ident, (0, 0, 0))
    g.place(v8["left"], *ident, (0.30, 0, 0))
    backdrop.location = (0, 0, -0.09)
    st.show([v8["right"], backdrop])
    c = (0.0, -0.012, 0.035)
    for name, loc, up in (("34", (-0.20, 0.17, 0.26), (0, 1, 0)), ("front", (-0.02, 0.03, 0.33), (0, 1, 0)),
                          ("side_thumb", (-0.30, 0.0, 0.03), (0, 1, 0)), ("side_little", (0.30, 0.02, 0.03), (0, 1, 0)),
                          ("palm", (0.05, -0.27, 0.10), (0, 0, 1)), ("back", (0.04, 0.30, -0.02), (0, 0, 1))):
        st.shot(f"{T}_glove_right_{name}.png", loc, c, lens=55, up_u=up, res=(900, 760))
    st.show([v8["left"], v8["watch"], backdrop])
    c = (0.30, -0.008, 0.02)
    st.shot(f"{T}_glove_left_34.png", (0.50, 0.17, 0.26), c, lens=55, res=(900, 760))
    st.shot(f"{T}_glove_left_back_watch.png", (0.27, 0.27, -0.10), (0.30, 0.0, -0.01), lens=55, up_u=(0, 0, 1),
            res=(900, 760))
    st.shot(f"{T}_glove_left_palm.png", (0.25, -0.27, 0.10), c, lens=55, up_u=(0, 0, 1), res=(900, 760))
    if v7:
        # v7 next to v8, same camera (3/4 from above the back of the hand)
        g.place(v7["right"], *ident, (0, 0, 0))
        g.place(v8["right"], *ident, (0, 0, 0))
        a = None
        for k in (v7, v8):
            st.show([k["right"], backdrop])
            p = st.shot(f"_tmp_glove_v{k['version']}.png", (-0.20, 0.17, 0.26), (0.0, -0.012, 0.035), lens=55,
                        res=(800, 700))
            a = [p] if a is None else a + [p]
        side_by_side(a, os.path.join(PREVIEW, f"{T}_compare_glove_v7_v8.png"))
        g.place(v7["right"], *ident, (5.0, 0.0, 5.0))

    # --- 2. both gloves on controller stand-ins, at the ControllerHands pose (wrist offset, grip rotation 0)
    stand = g.build_controller_standins()
    st.everything.extend(stand)
    anchors = {}
    for side, root in ((1, v8["right"]), (-1, v8["left"])):
        ap = Vector((side * 0.11, 0.0, 0.0))
        az = Vector((0.0, -math.sin(math.radians(20)), math.cos(math.radians(20))))
        ax_, ay_, az_ = g.look_rotation(az, (0, 1, 0))
        anchors[side] = (ax_, ay_, az_, ap)
        g.place(root, *glove_on_anchor(anchors[side], side))
    for o in stand:
        side = 1 if o.name.endswith("R") else -1
        gl = v8["right"] if side == 1 else v8["left"]
        if o.name.startswith("Anchor"):
            ax_, ay_, az_, ap = anchors[side]
            g.place(o, ax_, ay_, az_, ap)
        else:
            o.matrix_world = gl.matrix_world @ o.matrix_basis
    backdrop.location = (0, 0, -0.25)
    st.show([v8["right"], v8["left"], v8["watch"], backdrop] + stand)
    st.shot(f"{T}_gloves_controller.png", (0.0, 0.32, -0.42), (0.0, -0.03, 0.0), lens=40, res=(1000, 800))
    st.shot(f"{T}_gloves_controller_side.png", (0.42, 0.06, -0.02), (0.0, -0.03, -0.02), lens=40, res=(1000, 800))
    st.shot(f"{T}_gloves_controller_front.png", (0.05, 0.10, 0.45), (0.0, -0.03, 0.0), lens=40, res=(1000, 800))
    for o in stand:
        o.hide_render = True
    backdrop.hide_render = True

    # --- 3. first person: v7 next to v8 at pitch 0 / 45 / 70 / 88, 90 degree field, near clip 0.1
    level = 1.65
    hands = {s: anchor_pose(level, s) for s in (1, -1)}
    common = list(body.values()) + site
    for pitch in (0, 45, 70, 88):
        shots = []
        for k in ([v7] if v7 else []) + [v8]:
            lines = []
            pose_rig(k, body, level, hands, lines)
            other = v8 if k is v7 else v7
            if other:
                for name in ("right", "left", "torso", "upper_r", "fore_r", "upper_l", "fore_l"):
                    g.place(other[name], *ident, (5.0, -5.0, 5.0))
            st.show(kit_roots(k) + [k["watch"]] + common)
            eye, fwd, up = head_pose(level, pitch, 0.0)
            shots.append(st.shot(f"{T}_eye_pitch{pitch:02d}_v{k['version']}.png", eye, eye + fwd, fov=90, up_u=up,
                                 res=(900, 900), clip=0.1))
            if pitch == 0:
                log.append(f"first person v{k['version']}: " + "; ".join(lines))
        if len(shots) == 2:
            side_by_side(shots, os.path.join(PREVIEW, f"{T}_compare_eye_pitch{pitch:02d}_v7_v8.png"))
    if v7:
        for name in ("right", "left", "torso", "upper_r", "fore_r", "upper_l", "fore_l"):
            g.place(v7[name], *ident, (5.0, -5.0, 5.0))
    # The right and left hands from the eye with a narrow lens: about the headset's 20 px per degree.
    pose_rig(v8, body, level, hands)
    st.show(kit_roots(v8) + [v8["watch"]] + common)
    eye, fwd, up = head_pose(level, 45, 0.0)
    for side, nm in ((1, "right"), (-1, "left")):
        gx, gy, gz, wrist = glove_on_anchor(hands[side], side)
        st.shot(f"{T}_eye_hand_{nm}_headset_res.png", eye, wrist + gz * 0.03, fov=40, res=(900, 900), clip=0.1)
    if v7:
        pose_rig(v7, body, level, hands)
        for name in ("right", "left", "torso", "upper_r", "fore_r", "upper_l", "fore_l"):
            g.place(v8[name], *ident, (5.0, -5.0, 5.0))
        st.show(kit_roots(v7) + [v7["watch"]] + common)
        gx, gy, gz, wrist = glove_on_anchor(hands[1], 1)
        p7 = st.shot(f"_tmp_hand_v7.png", eye, wrist + gz * 0.03, fov=40, res=(900, 900), clip=0.1)
        for name in ("right", "left", "torso", "upper_r", "fore_r", "upper_l", "fore_l"):
            g.place(v7[name], *ident, (5.0, -5.0, 5.0))
        side_by_side([p7, os.path.join(PREVIEW, f"{T}_eye_hand_right_headset_res.png")],
                     os.path.join(PREVIEW, f"{T}_compare_eye_hand_right_v7_v8.png"))
    # Looking down with the head turned 50 degrees (the body has not turned yet).
    pose_rig(v8, body, level, hands)
    st.show(kit_roots(v8) + [v8["watch"]] + common)
    for pitch, yaw in ((88, 50), (70, -40)):
        eye, fwd, up = head_pose(level, pitch, yaw)
        st.shot(f"{T}_eye_pitch{pitch}_yaw{yaw}.png", eye, eye + fwd, fov=90, up_u=up, res=(900, 900), clip=0.1)

    # --- 4. the arm chain, straight and bent, and the worst cases at the sleeve's hem
    cases = [
        ("bent", {s: anchor_pose(level, s, ahead=0.22, below=0.50, out=0.17) for s in (1, -1)}),
        ("straight", {s: anchor_pose(level, s, ahead=0.50, below=0.30, out=0.22, pitch_down=5) for s in (1, -1)}),
        ("hand_up38", {s: anchor_pose(level, s, ahead=0.30, below=0.42, out=0.20, pitch_down=-38, yaw_in=30) for s in (1, -1)}),
        ("hand_up65", {s: anchor_pose(level, s, ahead=0.28, below=0.40, out=0.22, pitch_down=-65, yaw_in=35) for s in (1, -1)}),
        ("full_reach", {s: anchor_pose(level, s, ahead=0.69, below=0.27, out=0.24, pitch_down=5) for s in (1, -1)}),
        ("beyond_reach", {s: anchor_pose(level, s, ahead=0.84, below=0.27, out=0.24, pitch_down=5) for s in (1, -1)}),
    ]
    for name, anc in cases:
        lines = []
        pose_rig(v8, body, level, anc, lines)
        log.append(f"arm case {name}: " + "; ".join(lines))
        st.show(kit_roots(v8) + [v8["watch"]] + common)
        st.shot(f"{T}_arm_{name}_side.png", (1.25, 1.40, 0.30), (0.05, 1.25, 0.22), lens=40, res=(1000, 800))
        st.shot(f"{T}_arm_{name}_front34.png", (0.95, 1.55, 1.15), (0.05, 1.25, 0.20), lens=40, res=(1000, 800))
        eye, fwd, up = head_pose(level, 45, 0.0)
        look_at = (anc[1][3] + Vector((0.0, 0.0, -0.10)))
        st.shot(f"{T}_arm_{name}_eye.png", eye, look_at, fov=90, res=(900, 900), clip=0.1)
    # Close looks at the right hem from the eye: at full reach (the hem slid 4 cm back along the cuff) and beyond it
    # (the sleeve stops short); and the shoulder drawn 6 cm forward, seen from above and behind.
    for name, anc in (cases[-2], cases[-1]):
        pose_rig(v8, body, level, anc)
        gx, gy, gz, wrist = glove_on_anchor(anc[1], 1)
        eye, fwd, up = head_pose(level, 30, 0.0)
        st.shot(f"{T}_arm_{name}_hem_close.png", eye, wrist - gz * 0.11, fov=35, res=(900, 900), clip=0.1)
    pose_rig(v8, body, level, cases[-2][1])
    st.shot(f"{T}_arm_full_reach_joins.png", (0.62, 1.78, -0.05), (0.21, 1.42, 0.12), lens=32, res=(1000, 1000))

    # --- 5. the whole body from outside
    pose_rig(v8, body, level, hands)
    st.show(kit_roots(v8) + [v8["watch"]] + list(body.values()))
    st.shot(f"{T}_body_front34.png", (1.15, 1.45, 1.05), (0.0, 1.10, 0.05), lens=35, res=(1000, 1000))
    st.shot(f"{T}_body_side.png", (1.45, 1.25, 0.05), (0.0, 1.05, 0.05), lens=35, res=(1000, 1000))
    st.shot(f"{T}_body_back34.png", (-0.6, 1.75, -0.95), (0.0, 1.30, 0.05), lens=35, res=(1000, 1000))
    st.shot(f"{T}_arm_joins.png", (0.62, 1.78, -0.05), (0.21, 1.42, 0.12), lens=32, res=(1000, 1000))
    st.shot(f"{T}_torso_top.png", (0.0, 2.3, 0.10), (0.0, 1.2, 0.08), lens=40, up_u=(0, 0, 1), res=(1000, 1000))
    for f in os.listdir(PREVIEW):
        if f.startswith("_tmp_"):
            os.remove(os.path.join(PREVIEW, f))


# ---------------------------------------------------------------- open hand (shape key "Open"): checks and previews

ASSETS_HANDS = os.path.join(ROOT, "Assets", "Models", "Hands")      # read only: today's gloves, to check the basis
V8_STAGING = os.path.join(ROOT, "Logs", "blender", "slice4", "staging")   # read only: the v8 watch, sleeves, torso


def fix_imported_key(obj):
    """Blender's FBX importer (5.3, bake_space_transform) converts the mesh from the file's Y-up axes but adds the shape
    key's deltas unconverted. The file itself is consistent (vertices and deltas both in the file's axes, which Unity
    reads), so here the imported key is put right: a delta read as (x, y, z) is really (x, -z, y) in Blender axes."""
    keys = obj.data.shape_keys.key_blocks
    basis = keys["Basis"]
    for name in [k.name for k in keys if k.name != "Basis"]:
        for kd, bd in zip(keys[name].data, basis.data):
            d = kd.co - bd.co
            kd.co = bd.co + Vector((d.x, -d.z, d.y))


def check_open_key(paths, log):
    """Reads the exported gloves back: the key "Open" is there with one position per vertex, it matches what was built,
    and the basis is today's glove (Assets/Models/Hands) vertex for vertex."""
    ok = True
    for name in ("Glove_Right", "Glove_Left"):
        root, objs = g.import_fbx(paths[name])
        me = root.data
        keys = me.shape_keys.key_blocks if me.shape_keys else []
        names = [k.name for k in keys]
        want = OPEN_CO["Glove_Right"] if name == "Glove_Right" else \
            [Vector((-c.x, c.y, c.z)) for c in OPEN_CO["Glove_Right"]]
        line = f"{name}.fbx re-imported: {len(me.vertices)} vertices, {g.tri_count(root)} triangles, keys {names}"
        good = "Open" in names and len(keys["Open"].data) == len(me.vertices) == len(want)
        if good:
            fix_imported_key(root)
            d_open = max((k.co - w).length for k, w in zip(keys["Open"].data, want))
            moved = max((k.co - v.co).length for k, v in zip(keys["Open"].data, me.vertices))
            good &= d_open < 1e-4
            line += f"; Open vs built max {d_open * 1000:.3f} mm, furthest vertex move {moved * 1000:.1f} mm"
        today = os.path.join(ASSETS_HANDS, name + ".fbx")
        if os.path.exists(today):
            t_root, t_objs = g.import_fbx(today)
            tv = t_root.data.vertices
            if len(tv) == len(me.vertices):
                d = max((a.co - b.co).length for a, b in zip(tv, me.vertices))
                same = d < 1e-5
                line += f"; basis vs Assets max {d * 1000:.4f} mm ({'same' if same else 'DIFFERS'})"
            else:
                same = False
                line += f"; basis vs Assets: vertex count {len(me.vertices)} vs {len(tv)} (DIFFERS)"
            good &= same
            for o in t_objs.values():
                bpy.data.objects.remove(o, do_unlink=True)
        line = ("ok " if good else "FAIL ") + line
        ok &= good
        log.append(line)
        print("[v8]", line, flush=True)
        for o in objs.values():
            bpy.data.objects.remove(o, do_unlink=True)
    return ok


def set_open(obj, w):
    obj.data.shape_keys.key_blocks["Open"].value = w


def open_previews(log):
    """Closed against open (right glove), the blend at 0.25 / 0.5 / 0.75, the open hands on controller stand-ins and from
    the trainee's eye; every image from the re-imported FBX files, the hand opened by the key's value."""
    st = Stage()
    mats = {"GlovesPalette": kit_material(), "ScenePropsPalette": g.props_material()}
    right, _ = st.load(os.path.join(STAGING, "Glove_Right.fbx"), mats)
    left, left_objs = st.load(os.path.join(STAGING, "Glove_Left.fbx"), mats)
    gloves = (right, left)
    for o in gloves:
        fix_imported_key(o)
    kit = {"right": right, "left": left}
    kit["watch"], _ = st.load(os.path.join(V8_STAGING, "Wristwatch_Worn.fbx"), mats)
    mount = next(o for o in left_objs.values() if o.name.startswith("WatchMount"))
    kit["watch"].parent = mount
    kit["watch"].matrix_parent_inverse = Matrix.Identity(4)
    kit["watch"].matrix_basis = Matrix.Identity(4)
    kit["upper_r"], _ = st.load(os.path.join(V8_STAGING, "UpperArm.fbx"), mats)
    kit["fore_r"], _ = st.load(os.path.join(V8_STAGING, "Forearm.fbx"), mats)
    kit["upper_l"] = st.copy(kit["upper_r"])
    kit["fore_l"] = st.copy(kit["fore_r"])
    kit["torso"], _ = st.load(os.path.join(V8_STAGING, "Torso_v5.fbx"), mats)
    backdrop = bpy.data.objects.new("Backdrop", bpy.data.meshes.new("Backdrop"))
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=4)
    gb.to_mesh(backdrop.data)
    gb.free()
    backdrop.data.materials.append(g.plain_material("P_Backdrop", (0.18, 0.18, 0.19), 0.8))
    bpy.context.scene.collection.objects.link(backdrop)
    st.everything.append(backdrop)
    ident = ((1, 0, 0), (0, 1, 0), (0, 0, 1))
    for name in ("torso", "upper_r", "fore_r", "upper_l", "fore_l"):
        g.place(kit[name], *ident, (5.0, 0.0, 5.0))

    def opened(w):
        for o in gloves:
            set_open(o, w)

    # --- 1. the right glove alone: closed | open, and the blend
    g.place(right, *ident, (0, 0, 0))
    g.place(left, *ident, (0.40, 0, 0))
    backdrop.location = (0, 0, -0.11)
    st.show([right, backdrop])
    c = (0.0, -0.010, 0.060)
    views = (("back", (0.03, 0.34, 0.03), (0, 0, 1)), ("palm", (0.03, -0.34, 0.07), (0, 0, 1)),
             ("side_thumb", (-0.34, 0.0, 0.06), (0, 1, 0)), ("side_little", (0.34, 0.02, 0.06), (0, 1, 0)),
             ("34", (-0.22, 0.19, 0.30), (0, 1, 0)), ("front", (-0.03, 0.04, 0.38), (0, 1, 0)))
    for name, loc, up in views:
        shots = []
        for w, label in ((0.0, "closed"), (1.0, "open")):
            opened(w)
            shots.append(st.shot(f"right_{name}_{label}.png", loc, c, lens=55, up_u=up, res=(760, 700)))
        side_by_side(shots, os.path.join(PREVIEW, f"compare_right_{name}.png"))
    for name, loc, up in (views[2], views[4], views[0]):
        shots = []
        for w in (0.0, 0.25, 0.5, 0.75, 1.0):
            opened(w)
            shots.append(st.shot(f"right_{name}_w{int(w * 100):03d}.png", loc, c, lens=55, up_u=up, res=(560, 520)))
        side_by_side(shots, os.path.join(PREVIEW, f"blend_right_{name}.png"))
    opened(0.5)
    st.shot("right_34_half.png", views[4][1], c, lens=55, res=(900, 800))
    # Both open gloves, backs up, side by side (the left one is the mirror).
    opened(1.0)
    st.show([right, left, kit["watch"], backdrop])
    st.shot("both_open_backs.png", (0.20, 0.85, 0.05), (0.20, 0.0, 0.05), lens=50, up_u=(0, 0, 1), res=(1000, 760))

    # --- 2. on the controller stand-ins at the ControllerHands pose: where the open fingers leave the (unseen) controller
    stand = g.build_controller_standins()
    st.everything.extend(stand)
    anchors = {}
    for side, root in ((1, right), (-1, left)):
        ap = Vector((side * 0.11, 0.0, 0.0))
        az = Vector((0.0, -math.sin(math.radians(20)), math.cos(math.radians(20))))
        ax_, ay_, az_ = g.look_rotation(az, (0, 1, 0))
        anchors[side] = (ax_, ay_, az_, ap)
        g.place(root, *glove_on_anchor(anchors[side], side))
    for o in stand:
        side = 1 if o.name.endswith("R") else -1
        gl = right if side == 1 else left
        if o.name.startswith("Anchor"):
            o.hide_render = True
        else:
            o.matrix_world = gl.matrix_world @ o.matrix_basis
    stand = [o for o in stand if not o.name.startswith("Anchor")]
    backdrop.location = (0, 0, -0.25)
    st.show([right, left, kit["watch"], backdrop] + stand)
    for w, label in ((1.0, "open"), (0.0, "closed")):
        opened(w)
        st.shot(f"controller_{label}_top.png", (0.0, 0.32, -0.42), (0.0, -0.03, 0.0), lens=40, res=(1000, 800))
        st.shot(f"controller_{label}_side.png", (0.42, 0.06, -0.02), (0.0, -0.03, -0.02), lens=40, res=(1000, 800))
    for o in stand:
        o.hide_render = True

    # --- 3. from the trainee's eye: hands held ahead at waist-chest height, the head pitched down 35 degrees
    body = load_body(st)
    site = g.build_site()
    st.everything.extend(site)
    backdrop.hide_render = True
    level = 1.65
    hands = {s_: anchor_pose(level, s_) for s_ in (1, -1)}
    pose_rig(kit, body, level, hands)
    st.show(kit_roots(kit) + [kit["watch"]] + list(body.values()) + site)
    for pitch in (35, 50):
        eye, fwd, up = head_pose(level, pitch, 0.0)
        shots = []
        for w, label in ((0.0, "closed"), (1.0, "open")):
            opened(w)
            shots.append(st.shot(f"eye_pitch{pitch}_{label}.png", eye, eye + fwd, fov=90, up_u=up, res=(900, 900),
                                 clip=0.1))
        side_by_side(shots, os.path.join(PREVIEW, f"compare_eye_pitch{pitch}.png"))
    # The right and left hands from the eye with a narrow lens (about the headset's 20 px per degree).
    opened(1.0)
    eye, fwd, up = head_pose(level, 35, 0.0)
    for side, nm in ((1, "right"), (-1, "left")):
        gx, gy, gz, wrist = glove_on_anchor(hands[side], side)
        st.shot(f"eye_hand_{nm}_open_close.png", eye, wrist + gz * 0.06, fov=40, res=(900, 900), clip=0.1)
    opened(0.5)
    gx, gy, gz, wrist = glove_on_anchor(hands[1], 1)
    st.shot("eye_hand_right_half_close.png", eye, wrist + gz * 0.06, fov=40, res=(900, 900), clip=0.1)


# ---------------------------------------------------------------- main

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    paths, log = {}, []
    if "glove" in PARTS:
        right = glove_right()
        left = mirror_glove(right, "Glove_Left")
        if OPEN_KEY:
            # After the mirror (its bmesh round trip would not mirror a key): the left key is the right one mirrored
            # across x = 0 (Blender x, as mirror_glove does), in the same vertex order.
            add_open_key(right, OPEN_CO["Glove_Right"])
            add_open_key(left, [Vector((-c.x, c.y, c.z)) for c in OPEN_CO["Glove_Right"]])
            log.append(f"open key: {len(right.data.vertices)} vertices, {g.tri_count(right)} triangles per glove "
                       f"(basis and Open share them)")
        a, b_top, b_bot = cuff_fit(right)
        log.append(f"cuff at the watch: half width {a:.4f}, top {b_top:.4f}, bottom {b_bot:.4f} (strap inner face "
                   f"{CUFF_A:.4f} x {CUFF_B:.4f})")
        end = g.add_sleeve_end(right)
        paths["Glove_Right"] = export(right)
        end.name = "SleeveEnd_Right_exported"
        g.add_watch_mount(left)
        g.add_sleeve_end(left)
        paths["Glove_Left"] = export(left)
    if "watch" in PARTS:
        watch = g.wristwatch_worn()
        watch.data.materials.append(g.props_material())
        watch.children[0].data.materials.append(g.face_material())
        paths["Wristwatch_Worn"] = export(watch)
    if "sleeves" in PARTS:
        paths["UpperArm"] = export(upper_arm())
        paths["Forearm"] = export(forearm())
    sweep_text = ""
    if "torso" in PARTS:
        torso = torso_v5()
        paths["Torso_v5"] = export(torso)
        n90, t90 = near_plane_sweep(torso, "Torso_v5", half_fov=45.0)
        n100, t100 = near_plane_sweep(torso, "Torso_v5", half_fov=50.0)
        n60, t60 = near_plane_sweep(torso, "Torso_v5", half_fov=50.0, yaws=range(-60, 61, 10))
        sweep_text = "\n".join((t90, t100, t60))
        v4 = os.path.join(V7_STAGING, "Torso_v4.fbx")
        if os.path.exists(v4):
            root, _ = g.import_fbx(v4)
            _, t4 = near_plane_sweep(root, "Torso_v4 (v7)", half_fov=50.0)
            sweep_text += "\n" + t4
            bpy.data.objects.remove(root, do_unlink=True)
    kit_material()
    ok = check_exports(paths) if paths else True
    print(f"[v8] Frame checks {'passed' if ok else 'FAILED'}", flush=True)
    if OPEN_KEY and "glove" in PARTS:
        ok &= check_open_key(paths, log)
        print(f"[v8] Open key checks {'passed' if ok else 'FAILED'}", flush=True)
        if not NO_PREVIEW:
            open_previews(log)
    elif not NO_PREVIEW and PREVIEWS == "all":
        previews(log)
    elif not NO_PREVIEW and "glove" in PARTS:
        quick_glove_shots()
    text = "\n".join(log) + "\n" + sweep_text
    with open(os.path.join(PREVIEW, f"{TAG}_report.txt"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(text + "\n")


def quick_glove_shots():
    st = Stage()
    mats = {"GlovesPalette": kit_material()}
    right, _ = st.load(os.path.join(STAGING, "Glove_Right.fbx"), mats)
    g.place(right, (1, 0, 0), (0, 1, 0), (0, 0, 1), (0, 0, 0))
    c = (0.0, -0.012, 0.035)
    for name, loc, up in (("34", (-0.20, 0.17, 0.26), (0, 1, 0)), ("front", (-0.02, 0.03, 0.33), (0, 1, 0)),
                          ("side_thumb", (-0.30, 0.0, 0.03), (0, 1, 0)), ("palm", (0.05, -0.27, 0.10), (0, 0, 1))):
        st.shot(f"{TAG}_glove_right_{name}.png", loc, c, lens=55, up_u=up, res=(900, 760))
