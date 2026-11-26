# Builds the trainee's upper-body kit for build contract slice 3 (W2.1) in Blender, from code, and exports it as FBX
# into a staging folder (the Unity agent copies it into Assets later):
#   Glove_Right.fbx, Glove_Left.fbx  work gloves closed round a Touch controller grip; the left one carries the empty
#                                    WatchMount on the back of the wrist
#   Wristwatch_Worn.fbx              the bedside watch's case and face on a closed strap round the left glove's cuff
#   UpperArm.fbx, Forearm.fbx        work-jacket sleeves, unit length along +y like Leg.fbx (Unity stretches them)
#   Torso_v4.fbx                     boots.py's torso v3 with a shoulder yoke and a closed collar on top
#   GlovesPalette.png                the gloves' palette texture (alpha = smoothness, as ScenePropsPalette)
# and renders previews into Logs/blender/slice3/.
# Run: blender -b --factory-startup --python Tools/Blender/gloves.py -- <project root> [--tag v1] [--no-preview]
# --tag v8 or later runs gloves_v8.py instead (slice 4 kit: subdivided glove, rolled sleeve hem, Torso_v5, one shared
# palette; exports to Logs/blender/slice4/staging). --staging <dir> writes the v7 export elsewhere (reproducibility).
#
# Axes. Everything is authored in Unity axes and converted once (u2b): the FBX export below (forward -Z, up Y, baked)
# plus Unity's import, which mirrors x, give Unity (x, y, z) = Blender (-x, z, -y) (bedroom_kit.py, SiteSceneTests).
#   Gloves: origin at the wrist joint, +z to the fingers, +y out of the back of the hand: the hand frame of
#     ControllerHands (GloveRotation = LookRotation(Forward, -PalmNormal)). Right glove: the thumb at -x, the little
#     finger at +x; the left glove is its mirror (thumb +x, little finger -x). The fist is closed round a 35 mm grip
#     whose axis runs through (x, -0.040, 0.066 - 0.22 x); its two open ends are closed by dark discs (no controller is
#     drawn). One material slot, "GlovesPalette" (GlovesPalette.png, 8 px cells, alpha = smoothness).
#   SleeveEnd (both gloves): at (0, 0, -0.078), identity rotation: where the jacket sleeve's hem sits on the cuff, behind
#     the watch strap. The arm should reach this point, not the wrist joint (see Forearm).
#   WatchMount (left glove only): at (0, 0.022, -0.035), the spot Wristwatch.PoseOnWrist uses (0.035 back from the
#     wrist, 0.022 out of the back), turned so its axes are the watch model's: +x to the fingers (glove +z), +y out of
#     the face (glove +y), +z to the little finger (glove -x). Unity local rotation Euler(0, -90, 0).
#   Wristwatch_Worn: the same frame as Wristwatch.fbx (Wristwatch.cs: +x to the fingers, +y out of the face, +z to the
#     little finger) with the origin on the strap's inner face under the case, so it sits on WatchMount with an
#     identity local pose. Child "Face" (26 x 16 mm quad facing +y, 14 mm above the origin) as on the bedside watch;
#     the digits are added by Unity as today. ScenePropsPalette cells, the same material as the bedside watch.
#   Sleeves: origin at the proximal joint, +y along the segment to y = 1; x and z in metres (nominal lengths below).
#     UpperArm: shoulder (0) to elbow (1), 0.30 m. Forearm: elbow (0) to the hem (1), 0.192 m: the hem is at y = 1 and
#     goes on the glove's SleeveEnd, 0.078 m behind the wrist joint along the glove (the spec's 0.27 m forearm to the
#     wrist less 0.078), 24 mm behind the watch case so a bent wrist does not hide the face. Aimed at the wrist joint instead, a bent wrist (15-55 degrees in the previews) pushed the long
#     cuff out through the sleeve's side. Each joint end is a rounded cap reaching past the joint, so a bent elbow or a
#     turned shoulder shows no gap. The hem is gathered round the cuff and lined inside down to a dark cap past the cuff's
#     end. Slots: 0 "Jacket", 1 "JacketInside" (the lining; any very dark material). The cross-section is round, so the
#     roll FromToRotation leaves does not matter (the creases favour -z, the inside of the elbow).
#   Torso_v4: origin and scale convention of Torso.fbx unchanged (origin at the hip joints' height, front +z in Unity,
#     FeetStandIn stretches it in y with TorsoTop 0.50 and TorsoClearance 0.30), one slot "Jacket". The rings up to 0.45
#     are v3's; above them the yoke rises to the shoulders and the collar is closed by a low dome. At the reference
#     trainee (level eye 1.65 m, hips 0.9075 m, torso scale 0.885) the shoulder line (mesh y 0.636) is 0.18 m under the
#     eyes. Empties ShoulderL / ShoulderR mark the shoulder joints at (-+0.19, 0.636, 0.055) in mesh space (Unity axes),
#     so they follow the stretch. Recommended (one line in FeetStandIn.PoseLegs): stretch the torso from the level eye
#     height (levelEyeHeight) instead of the current one, so a nod does not pull the shoulders and the arms down by up to
#     0.19 m; the collar then stays behind and above the eyes when looking down (previews *_legacy_torso_scale show
#     today's behaviour).
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import scene_props as sp  # noqa: E402  (safe to import: its main() runs only as a script)
import fbx_inspect  # noqa: E402

ARGS = sp.ARGS
ROOT = sp.ROOT
STAGING = os.path.join(ROOT, "Logs", "blender", "slice3", "staging")
if "--staging" in ARGS:     # e.g. to rebuild v7 elsewhere and compare it with the staged files
    STAGING = ARGS[ARGS.index("--staging") + 1]
PREVIEW = os.path.join(ROOT, "Logs", "blender", "slice3")
TAG = ARGS[ARGS.index("--tag") + 1] if "--tag" in ARGS else "v1"
NO_PREVIEW = "--no-preview" in ARGS
BOOTS = os.path.join(ROOT, "Assets", "Models", "Boots")   # read only: the current boots, legs and hips
os.makedirs(STAGING, exist_ok=True)
os.makedirs(PREVIEW, exist_ok=True)
sp.OUT = STAGING

PROPS = (sp.PALETTE, sp.NAMES, sp.COLS, sp.ROWS)
CELL = 8
GLOVE_COLS, GLOVE_ROWS = 4, 3
GLOVE_PALETTE = {
    "glove": ((0.36, 0.35, 0.31), 0.45),      # wet dirty grey: the Unity glove colour today
    "palm": ((0.27, 0.26, 0.23), 0.55),       # reinforced palm and finger fronts, darker and wetter
    "pad": ((0.13, 0.13, 0.13), 0.35),        # rubber knuckle pads
    "seam": ((0.18, 0.17, 0.15), 0.30),       # stitched seams
    "knit": ((0.31, 0.31, 0.29), 0.25),       # knit cuff
    "binding": ((0.16, 0.16, 0.15), 0.30),    # cuff edge binding
    "inside": ((0.04, 0.04, 0.04), 0.0),      # the dark inside of the cuff
    "mud": ((0.25, 0.21, 0.16), 0.50),        # wet site dirt
    "fist": ((0.10, 0.095, 0.085), 0.30),     # the shadowed inside of the closed fist
}
GLOVE_NAMES = list(GLOVE_PALETTE.keys())


def use_palette(kind):
    """scene_props' Builder looks the palette up in its module at call time (as bedroom_kit.py does)."""
    if kind == "gloves":
        sp.PALETTE, sp.NAMES, sp.COLS, sp.ROWS = GLOVE_PALETTE, GLOVE_NAMES, GLOVE_COLS, GLOVE_ROWS
    else:
        sp.PALETTE, sp.NAMES, sp.COLS, sp.ROWS = PROPS


# ---------------------------------------------------------------- axes

C_B2U = Matrix(((-1, 0, 0), (0, 0, 1), (0, -1, 0)))   # Blender -> Unity (a mirror)
C_U2B = C_B2U.transposed()


def u2b(p):
    return Vector((-p[0], -p[2], p[1]))


def b2u(v):
    return Vector((-v[0], v[2], -v[1]))


def unity_matrix(x, y, z, t, scale=(1.0, 1.0, 1.0)):
    """A Blender object matrix from a Unity pose: local axes x, y, z (Unity vectors), position t, local scale."""
    m = Matrix((Vector(x) * scale[0], Vector(y) * scale[1], Vector(z) * scale[2])).transposed()
    mb = (C_U2B @ m @ C_B2U).to_4x4()
    mb.translation = u2b(t)
    return mb


def look_rotation(forward, up):
    """Unity's Quaternion.LookRotation as axes (x, y, z)."""
    z = Vector(forward).normalized()
    x = Vector(up).cross(z).normalized()
    return x, z.cross(x), z


def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def srgb(c):
    """Unity colours are sRGB; Blender's shader inputs are linear."""
    return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)


# ---------------------------------------------------------------- builder helpers (Unity axes)

def loft(b, rings, part_fn, cap0=None, cap1=None, wrap=False):
    """Quads between rings of Unity points (a ring of one point is a pole). part_fn(gap, side) names the palette cell.
    wrap closes the loft back onto its first ring (a loop such as a strap)."""
    vr = [[b.bm.verts.new(u2b(p)) for p in ring] for ring in rings]
    seq = vr + ([vr[0]] if wrap else [])
    for i in range(len(seq) - 1):
        r0, r1 = seq[i], seq[i + 1]
        if len(r0) == 1 or len(r1) == 1:
            ring, pole = (r1, r0[0]) if len(r0) == 1 else (r0, r1[0])
            n = len(ring)
            for j in range(n):
                k = (j + 1) % n
                b.face([ring[j], ring[k], pole], part_fn(i, j))
            continue
        n = len(r0)
        for j in range(n):
            k = (j + 1) % n
            b.face([r0[j], r0[k], r1[k], r1[j]], part_fn(i, j))
    if cap0:
        b.face(list(reversed(vr[0])), cap0)
    if cap1:
        b.face(vr[-1], cap1)
    return vr


def ubox(b, centre, size, part, axes=None, bevel=0.0, segments=1):
    """A box in Unity axes: centre, full size along its own axes (default the frame's), optional bevel."""
    ax = axes or (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
    c = Vector(centre)
    v = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                p = c + ax[0] * (sx * size[0] / 2) + ax[1] * (sy * size[1] / 2) + ax[2] * (sz * size[2] / 2)
                v.append(b.bm.verts.new(u2b(p)))
    quads = ([v[0], v[2], v[6], v[4]], [v[1], v[5], v[7], v[3]], [v[0], v[4], v[5], v[1]],
             [v[2], v[3], v[7], v[6]], [v[0], v[1], v[3], v[2]], [v[4], v[6], v[7], v[5]])
    faces = [b.face(q, part) for q in quads]
    if bevel > 0:
        edges = list({e for f in faces if f for e in f.edges})
        bmesh.ops.bevel(b.bm, geom=edges, offset=bevel, segments=segments, affect="EDGES", profile=0.5)


def frame_ring(centre, dorsal, side, rx, ry, angles, push=None):
    """Points round a centre: angle 0 along dorsal, 90 along side; rx across, ry along dorsal; push(i, a) adds metres."""
    pts = []
    for i, a in enumerate(angles):
        t = math.radians(a)
        extra = push(i, a) if push else 0.0
        pts.append(centre + dorsal * (math.cos(t) * (ry + extra)) + side * (math.sin(t) * (rx + extra)))
    return pts


# ---------------------------------------------------------------- gloves

GRIP_R = 0.0175                                  # Touch grip, about 35 mm across
GRIP_DIR = Vector((1.0, 0.0, -0.22)).normalized()  # thumb end (-x) a little ahead of the little-finger end


def grip_centre(x):
    """Right glove: the grip's axis passes through these points (on the palm side, under the proximal phalanges)."""
    return Vector((x, -0.040, 0.066 - 0.22 * x))


HAND = [(-0.010, 0.028, 0.019, 0.000), (0.010, 0.037, 0.022, 0.000), (0.035, 0.045, 0.023, -0.002),
        (0.060, 0.048, 0.021, -0.003), (0.080, 0.047, 0.018, -0.004), (0.092, 0.042, 0.013, -0.007)]
HAND_ANG = [0, 30, 60, 86, 94, 120, 150, 180, 210, 240, 266, 274, 300, 330]
# (name, knuckle (MCP) point, length, radius, how far ahead of the grip it curls: the index rests on the trigger)
FINGERS = [("index", (-0.030, 0.003, 0.089), 0.088, 0.0098, 0.010),
           ("middle", (-0.010, 0.004, 0.092), 0.100, 0.0100, 0.0),
           ("ring", (0.010, 0.003, 0.088), 0.095, 0.0096, 0.0),
           ("little", (0.029, 0.000, 0.080), 0.077, 0.0086, 0.0)]
FINGER_ANG = [0, 40, 70, 85, 95, 125, 155, 180, 205, 235, 265, 275, 290, 320]
FINGER_SEAMS, FINGER_PALM, FINGER_PAD = (3, 10), range(4, 10), (13, 0)
# Thumb: base in the ball of the thumb, then along the thumb side of the curled index finger, the tip resting against
# its middle segment, a little above it (where the controller's face is).
THUMB = [(-0.028, -0.010, 0.014), (-0.047, -0.017, 0.046), (-0.054, -0.026, 0.078), (-0.050, -0.036, 0.101)]
# Cuff: (z, half width, half thickness, part of the band towards the next station). Plain ellipses so the watch strap
# can follow them; knit bands are ribbed (every other vertex 3.8 % in), the rib tops are the ellipse.
CUFF = [(0.006, 0.040, 0.027, "binding"), (-0.004, 0.039, 0.0265, "knit"), (-0.012, 0.0325, 0.0225, "knit"),
        (-0.020, 0.031, 0.0215, "knit"), (-0.050, 0.031, 0.0215, "knit"), (-0.076, 0.032, 0.022, "knit"),
        (-0.093, 0.0330, 0.0228, "knit"), (-0.096, 0.0335, 0.0233, "binding"), (-0.105, 0.0330, 0.0228, None)]
CUFF_SIDES = 20
WATCH_Z = -0.035        # Wristwatch.backFromWrist
STRAP_CLEARANCE = 0.0005
CUFF_B_AT_WATCH = 0.0215
CUFF_A_AT_WATCH = 0.031
WATCH_MOUNT = (0.0, CUFF_B_AT_WATCH + STRAP_CLEARANCE, WATCH_Z)   # (0, 0.022, -0.035) = PoseOnWrist's spot
# Where the jacket sleeve's hem sits on the cuff: behind the watch case, over the cuff's last 2.7 cm. The arm reaches
# this point (the forearm's y = 1), so the sleeve stays centred on the cuff however the wrist bends.
SLEEVE_END = (0.0, 0.0, -0.078)


def hand_body(b, rnd):
    rings = []
    for z, hx, hy, cy in HAND:
        ring = []
        for a in HAND_ANG:
            t = math.radians(a)
            s_, c_ = math.sin(t), math.cos(t)
            k = 0.35
            x = math.copysign(abs(s_) ** (1 - k), s_) * hx
            y = cy + math.copysign(abs(c_) ** (1 - k), c_) * hy
            if 0.0 <= z <= 0.04 and 200 <= a <= 260:      # the thumb's ball on the palm side
                x -= 0.004
                y -= 0.002
            ring.append(Vector((x, y, z)))
        rings.append(ring)

    def part(i, j):
        if j in (3, 10):
            return "seam"
        if 4 <= j <= 9:
            return "mud" if rnd.random() < 0.18 else "palm"
        return "glove"
    loft(b, rings, part, cap0="glove", cap1="glove")


def finger_joints(mcp, length, r, ahead):
    """Knuckle, middle joint, end joint and tip of a finger curled round the grip, in the plane x = const."""
    m = Vector(mcp)
    c = grip_centre(m.x) + Vector((0.0, 0.0, ahead))
    rel_y, rel_z = m.y - c.y, m.z - c.z
    phi0 = math.atan2(rel_z, rel_y)          # from +y (the back) towards +z (the fingers)
    d0 = math.hypot(rel_y, rel_z)
    rw = GRIP_R + r + 0.0012
    marks = (0.44 * length, 0.75 * length, length)
    pts, s, prev, phi = [m], 0.0, m, phi0
    while len(pts) < 4 and phi < phi0 + math.radians(330):
        phi += math.radians(0.5)
        d = rw + (d0 - rw) * (1.0 - smooth(phi0, phi0 + math.radians(75), phi))
        p = Vector((m.x, c.y + d * math.cos(phi), c.z + d * math.sin(phi)))
        s += (p - prev).length
        prev = p
        if s >= marks[len(pts) - 1]:
            pts.append(p)
    return pts


def away_from_grip(p, t):
    """The finger's back: away from the grip's axis, square to the finger."""
    c = grip_centre(p.x)
    a = p - c
    a -= GRIP_DIR * a.dot(GRIP_DIR)
    a -= t * a.dot(t)
    return a.normalized()


def finger(b, mcp, length, r, ahead, rnd):
    m, p1, p2, tip = finger_joints(mcp, length, r, ahead)
    t1, t2, t3 = (p1 - m).normalized(), (p2 - p1).normalized(), (tip - p2).normalized()
    # (centre, tangent, radius scale, dorsal push, segment): buried base, knuckle, proximal, middle joint, middle,
    # end joint, distal, tip rounding.
    stations = [(m - t1 * 0.012, t1, 1.0, 0.0), (m, t1, 1.10, 0.0), ((m + p1) / 2, t1, 1.0, 0.0016),
                (p1, (t1 + t2).normalized(), 1.06, 0.0), ((p1 + p2) / 2, t2, 0.96, 0.0),
                (p2, (t2 + t3).normalized(), 0.98, 0.0), (tip - t3 * 0.55 * r, t3, 0.92, 0.0),
                (tip - t3 * 0.10 * r, t3, 0.68, 0.0)]
    rings = []
    for c, t, k, pad in stations:
        dorsal = away_from_grip(c, t)
        side = t.cross(dorsal).normalized()
        rings.append(frame_ring(c, dorsal, side, r * k * 1.06, r * k * 0.94, FINGER_ANG,
                                push=(lambda i, a, pad=pad: pad if (a <= 40 or a >= 320) else 0.0)))
    rings.append([tip + t3 * 0.28 * r])

    def part(i, j):
        if j in FINGER_SEAMS:
            return "seam"
        if j in FINGER_PALM:                  # palm side
            return "mud" if (i >= 5 and rnd.random() < 0.5) else "palm"
        if i == 1 and j in FINGER_PAD:        # the rubber pad over the proximal phalanx
            return "pad"
        return "glove"
    loft(b, rings, part, cap0="glove")


def thumb(b, rnd):
    base, k1, k2, tip = (Vector(p) for p in THUMB)
    t1, t2, t3 = (k1 - base).normalized(), (k2 - k1).normalized(), (tip - k2).normalized()
    stations = [(base, t1, 0.0165), ((base + k1) / 2, t1, 0.0140), (k1, (t1 + t2).normalized(), 0.0128),
                ((k1 + k2) / 2, t2, 0.0119), (k2, (t2 + t3).normalized(), 0.0118), (tip - t3 * 0.006, t3, 0.0108),
                (tip - t3 * 0.001, t3, 0.0078)]
    rings = []
    for c, t, r in stations:
        up = Vector((-1.0, 0.8, 0.0))           # the thumb's nail side: outwards and up, away from the fingers
        dorsal = (up - t * up.dot(t)).normalized()
        side = t.cross(dorsal).normalized()
        rings.append(frame_ring(c, dorsal, side, r * 1.05, r * 0.92, FINGER_ANG))
    rings.append([tip + t3 * 0.003])

    def part(i, j):
        if j in FINGER_SEAMS:
            return "seam"
        if j in FINGER_PALM:
            return "mud" if (i >= 4 and rnd.random() < 0.5) else "palm"
        return "glove"
    loft(b, rings, part, cap0="glove")


def pads(b):
    # Rubber pad across the knuckles (following the knuckle line, lower towards the little finger) and a smaller one
    # over the back of the hand.
    yaw = math.radians(8.7)
    ax = (Vector((math.cos(yaw), 0.0, -math.sin(yaw))), Vector((0.0, 1.0, 0.0)), Vector((math.sin(yaw), 0.0, math.cos(yaw))))
    ubox(b, (0.001, 0.0142, 0.079), (0.072, 0.0085, 0.017), "pad", axes=ax, bevel=0.0034, segments=2)
    ubox(b, (0.0, 0.0188, 0.046), (0.054, 0.0072, 0.024), "pad", bevel=0.0030, segments=2)
    # A seam strip from the cuff to the back pad.
    ubox(b, (0.0, 0.0225, 0.017), (0.003, 0.003, 0.032), "seam")


def cuff(b):
    rings = []
    for z, a, hb, part in CUFF:
        ribbed = part == "knit"
        ring = []
        for j in range(CUFF_SIDES):
            t = 2.0 * math.pi * j / CUFF_SIDES
            f = 0.962 if (ribbed and j % 2) else 1.0
            ring.append(Vector((math.sin(t) * a * f, math.cos(t) * hb * f, z)))
        rings.append(ring)
    # Rolled rear edge into a dark inside, and a cap inside the front edge (over the hand's wrist end).
    z_end, a_end, b_end = CUFF[-1][0], CUFF[-1][1], CUFF[-1][2]
    inner = []
    for dz, k in ((0.0, 0.90), (0.012, 0.87)):
        inner.append([Vector((math.sin(2 * math.pi * j / CUFF_SIDES) * a_end * k,
                              math.cos(2 * math.pi * j / CUFF_SIDES) * b_end * k, z_end + dz)) for j in range(CUFF_SIDES)])
    # Front: a short inner wall from the front edge down to a cap over the hand's wrist end; one closed shell.
    front = [[Vector((math.sin(2 * math.pi * j / CUFF_SIDES) * 0.036, math.cos(2 * math.pi * j / CUFF_SIDES) * 0.024, z))
              for j in range(CUFF_SIDES)] for z in (-0.002, 0.006)]
    parts = ["glove", "binding"] + [c[3] for c in CUFF[:-1]] + ["binding", "inside"]
    loft(b, front + rings + inner, lambda i, j: parts[i], cap0="glove", cap1="inside")


def fist_caps(b):
    """Dark discs closing the tunnel the controller grip leaves through the fist (no controller is drawn)."""
    for x, r in ((0.027, 0.0165), (-0.028, 0.0165)):
        c = grip_centre(x)
        u = Vector((0.0, 1.0, 0.0))
        w = GRIP_DIR.cross(u).normalized()
        rings = []
        for off in (-0.001, 0.001):
            rings.append([c + GRIP_DIR * off + (u * math.cos(2 * math.pi * k / 10) + w * math.sin(2 * math.pi * k / 10)) * r
                          for k in range(10)])
        loft(b, rings, lambda i, j: "fist", cap0="fist", cap1="fist")


def glove_right():
    use_palette("gloves")
    rnd = random.Random(7)
    b = sp.Builder()
    hand_body(b, rnd)
    for _, mcp, length, r, ahead in FINGERS:
        finger(b, mcp, length, r, ahead, rnd)
    thumb(b, rnd)
    pads(b)
    cuff(b)
    fist_caps(b)
    obj = b.to_object("Glove_Right", smooth_angle=65)
    obj.data.materials.append(glove_material())
    return obj


def mirror_glove(src, name):
    """The left glove: the right one mirrored across its x = 0 plane (Unity x is Blender -x, so Blender x)."""
    mesh = src.data.copy()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for v in bm.verts:
        v.co.x = -v.co.x
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    mesh.set_sharp_from_angle(angle=math.radians(65))
    mesh.name = name
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def add_sleeve_end(glove):
    e = bpy.data.objects.new("SleeveEnd", None)
    e.empty_display_size = 0.02
    bpy.context.scene.collection.objects.link(e)
    e.parent = glove
    e.matrix_parent_inverse = Matrix.Identity(4)
    e.matrix_basis = unity_matrix((1, 0, 0), (0, 1, 0), (0, 0, 1), SLEEVE_END)
    return e


def add_watch_mount(glove):
    mount = bpy.data.objects.new("WatchMount", None)
    mount.empty_display_size = 0.02
    mount.empty_display_type = "ARROWS"
    bpy.context.scene.collection.objects.link(mount)
    mount.parent = glove
    mount.matrix_parent_inverse = Matrix.Identity(4)
    # Watch axes on the left glove: +x = glove +z (fingers), +y = glove +y (back), +z = glove -x (little finger).
    mount.matrix_basis = unity_matrix((0, 0, 1), (0, 1, 0), (-1, 0, 0), WATCH_MOUNT)
    return mount


# ---------------------------------------------------------------- worn watch

def wristwatch_worn():
    """Built in the bedside watch's Blender frame (scene_props.wristwatch: face +Z, the strap round Blender Y, which
    is Unity -z, the fingers Blender -x) with the ScenePropsPalette cells, so the same props material serves both."""
    use_palette("props")
    b = sp.Builder()
    a_in = CUFF_A_AT_WATCH + STRAP_CLEARANCE      # the strap's inner face: the cuff's rib tops plus clearance
    b_in = CUFF_B_AT_WATCH + STRAP_CLEARANCE
    th, w, n = 0.0025, 0.011, 36
    rings = []
    for k in range(n):
        t = 2.0 * math.pi * k / n
        s_, c_ = math.sin(t), math.cos(t)
        yo, zo = (a_in + th) * s_, -b_in + (b_in + th) * c_
        yi, zi = a_in * s_, -b_in + b_in * c_
        # loft() takes Unity points: Blender (x, y, z) is Unity (-x, z, -y).
        rings.append([Vector(b2u((x, y, z))) for x, y, z in ((-w, yo, zo), (w, yo, zo), (w, yi, zi), (-w, yi, zi))])
    loft(b, rings, lambda i, j: "strap", wrap=True)
    b.box((0, 0, 0.0015 + 0.0055), (0.038, 0.044, 0.011), "watch_steel", bevel=0.004, segments=2)
    b.box((0, 0, 0.013), (0.030, 0.034, 0.001), "display")
    b.box((0.021, -0.008, 0.007), (0.004, 0.005, 0.004), "watch_steel")
    for s in (-1, 1):                                   # lugs down to the strap at the case's ends
        b.box((0, s * 0.0225, 0.0005), (0.020, 0.006, 0.008), "watch_steel")
    z_bottom = -b_in - (b_in + th)
    b.box((0, 0, z_bottom - 0.0012), (0.026, 0.014, 0.003), "watch_steel")   # buckle under the wrist
    b.box((0, 0.012, z_bottom - 0.0008), (0.024, 0.005, 0.0035), "strap")     # keeper
    body = b.to_object("Wristwatch_Worn", smooth_angle=50)
    sp.face_quad("Face", (0, 0, 0.0140), 0.026, 0.016, "+Z", parent=body)
    return body


# ---------------------------------------------------------------- sleeves and torso

def plain_material(name, colour, rough):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except (AttributeError, TypeError):
        pass
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*colour, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    m.use_backface_culling = True
    return m


JACKET = None
JACKET_INSIDE = None


def jacket_materials():
    global JACKET, JACKET_INSIDE
    if JACKET is None:
        JACKET = plain_material("Jacket", srgb((0.2, 0.21, 0.18)), 0.95)          # Unity Jacket, smoothness 0.05
        JACKET_INSIDE = plain_material("JacketInside", srgb((0.05, 0.05, 0.05)), 1.0)
    return JACKET, JACKET_INSIDE


def mesh_object(name, bm, mats, smooth_angle=60, subdivide=0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    for m in mats:
        obj.data.materials.append(m)
    if subdivide:
        mod = obj.modifiers.new("Subdivision", "SUBSURF")
        mod.levels = mod.render_levels = subdivide
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in obj.data.polygons:
        p.use_smooth = True
    obj.data.set_sharp_from_angle(angle=math.radians(smooth_angle))
    return obj


def sleeve(name, profile, length, fold, sides=16):
    """A sleeve along +y from a profile [(y metres, radius metres, material of the band after it)]; radius 0 is a
    pole. fold(y, theta) adds metres to the radius; theta from +z (the elbow's point) towards +x. y is divided by the
    nominal length so the joint-to-joint span is 0..1."""
    bm = bmesh.new()
    rings = []
    for y, r, _ in profile:
        if r <= 0:
            rings.append([bm.verts.new(u2b((0.0, y / length, 0.0)))])
            continue
        ring = []
        for j in range(sides):
            t = 2.0 * math.pi * j / sides
            rr = r + fold(y, t)
            ring.append(bm.verts.new(u2b((math.sin(t) * rr, y / length, math.cos(t) * rr))))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1, mat = rings[i], rings[i + 1], profile[i][2]
        if len(r0) == 1 or len(r1) == 1:
            ring, pole = (r1, r0[0]) if len(r0) == 1 else (r0, r1[0])
            for j in range(sides):
                bm.faces.new((ring[j], ring[(j + 1) % sides], pole)).material_index = mat
            continue
        for j in range(sides):
            k = (j + 1) % sides
            bm.faces.new((r0[j], r0[k], r1[k], r1[j])).material_index = mat
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1]).material_index = profile[-1][2]
    return mesh_object(name, bm, list(jacket_materials()), smooth_angle=70)


UPPER_LEN = 0.30            # shoulder to elbow (ArmRig, [test])
FORE_LEN = 0.192            # elbow to the glove's SleeveEnd: the spec's 0.27 to the wrist less SLEEVE_END's 0.078


def upper_arm():
    prof = [(-0.050, 0, 0), (-0.046, 0.021, 0), (-0.038, 0.034, 0), (-0.026, 0.044, 0), (-0.012, 0.050, 0),
            (0.0, 0.052, 0), (0.03, 0.0515, 0), (0.07, 0.050, 0), (0.12, 0.049, 0), (0.17, 0.048, 0),
            (0.215, 0.0475, 0), (0.232, 0.0479, 0), (0.245, 0.048, 0), (0.265, 0.0468, 0), (0.285, 0.0472, 0), (0.30, 0.047, 0),
            (0.315, 0.0455, 0), (0.330, 0.040, 0), (0.342, 0.030, 0), (0.350, 0.017, 0), (0.354, 0, 0)]

    def fold(y, t):
        crook = max(0.0, -math.cos(t))                      # the inside of the elbow (-z)
        f = 0.0
        if 0.0 < y < 0.30:
            f += 0.0010 * math.sin(3 * t + y * 23.0) * smooth(0.0, 0.05, y)     # soft lengthwise creases
        if 0.23 < y < 0.30:
            f += 0.0028 * crook * math.sin((y - 0.23) / 0.07 * math.pi * 2.0)   # bunching at the elbow
        return f
    return sleeve("UpperArm", prof, UPPER_LEN, fold)


def forearm():
    """Elbow (y 0) to the hem (y 1) on the glove's SleeveEnd; the hem is gathered round the glove cuff and lined
    inside down to a dark cap past the cuff's end."""
    h = FORE_LEN
    prof = [(-0.044, 0, 0), (-0.040, 0.021, 0), (-0.032, 0.033, 0), (-0.020, 0.041, 0), (-0.008, 0.0448, 0),
            (0.0, 0.0455, 0), (0.04, 0.0458, 0), (0.08, 0.046, 0), (0.12, 0.0465, 0), (h - 0.055, 0.0472, 0),
            (h - 0.040, 0.0484, 0), (h - 0.030, 0.0470, 0), (h - 0.020, 0.0480, 0), (h - 0.010, 0.0463, 0),
            (h - 0.004, 0.0450, 0),
            (h, 0.0446, 0), (h + 0.0015, 0.0425, 1), (h, 0.0392, 1), (h - 0.010, 0.0370, 1), (h - 0.032, 0.0364, 1)]

    def fold(y, t):
        crook = max(0.0, -math.cos(t))
        f = 0.0
        if 0.0 < y < 0.15:
            f += 0.0010 * math.sin(3 * t + 1.3 + y * 19.0) * smooth(0.0, 0.05, y)
        if y < 0.05:
            f += 0.0020 * crook * math.sin(y / 0.05 * math.pi)
        if h - 0.065 < y < h - 0.003:
            f += 0.0018 * math.sin(4 * t + 0.6 + y * 40.0) * smooth(h - 0.065, h - 0.045, y)   # bunched over the cuff
        return f
    return sleeve("Forearm", prof, FORE_LEN, fold)


V3_SECTIONS = [(0.12, 0.160, 0.068, 0.012), (0.155, 0.162, 0.066, 0.016), (0.22, 0.164, 0.065, 0.018),
               (0.29, 0.166, 0.065, 0.021), (0.37, 0.168, 0.065, 0.027), (0.45, 0.168, 0.062, 0.036)]
# Blender axes as boots.py (front -y): (height, half width, half depth, centre y). Upper chest, shoulder line, the
# slope up to the collar, the collar's base and top edge, then the collar's inside down to a dark cap.
YOKE_SECTIONS = [(0.52, 0.178, 0.064, 0.018), (0.585, 0.192, 0.062, -0.012), (0.636, 0.198, 0.058, -0.038),
                 (0.668, 0.180, 0.056, -0.046), (0.692, 0.128, 0.055, -0.052), (0.708, 0.084, 0.056, -0.055),
                 (0.722, 0.077, 0.054, -0.057)]
# The collar closed by a low dome (a zipped-up collar seen from above), in the jacket's own material: an open collar
# showed as a dark hole under the eyes when looking straight down.
COLLAR_TOP = [(0.729, 0.065, 0.045, -0.057), (0.736, 0.042, 0.030, -0.057)]
SHOULDER_MESH = (0.19, 0.636, 0.055)   # Unity mesh space: (+-x, y, z); the right shoulder is +x


def torso_v4():
    bm = bmesh.new()
    secs = V3_SECTIONS + YOKE_SECTIONS + COLLAR_TOP
    rings = []
    for h, rx, ry, dy in secs:
        ring = []
        for i in range(20):
            th = 2.0 * math.pi * i / 20
            c, s_ = math.cos(th), math.sin(th)
            k = 0.35
            ring.append(bm.verts.new((math.copysign(abs(s_) ** (1 - k), s_) * rx,
                                      dy + math.copysign(abs(c) ** (1 - k), c) * ry, h)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(20):
            k = (j + 1) % 20
            bm.faces.new((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    # One material slot, "Jacket", as Torso.fbx: SiteGreyboxBuilder's MeshPart keeps working unchanged.
    obj = mesh_object("Torso_v4", bm, [jacket_materials()[0]], smooth_angle=80, subdivide=1)
    for name, sx in (("ShoulderL", -1.0), ("ShoulderR", 1.0)):
        e = bpy.data.objects.new(name, None)
        e.empty_display_size = 0.03
        bpy.context.scene.collection.objects.link(e)
        e.parent = obj
        e.matrix_parent_inverse = Matrix.Identity(4)
        e.location = u2b((sx * SHOULDER_MESH[0], SHOULDER_MESH[1], SHOULDER_MESH[2]))
    return obj


# ---------------------------------------------------------------- palette and materials

def palette_image(palette, names, cols, rows, name, path=None):
    w, h = cols * CELL, rows * CELL
    img = bpy.data.images.new(name, w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for i, key in enumerate(names):
        (r, g, b_), a = palette[key]
        cx, cy = i % cols, i // cols
        for y in range(CELL):
            for x in range(CELL):
                yy = (rows - 1 - cy) * CELL + y
                k = (yy * w + cx * CELL + x) * 4
                px[k:k + 4] = [r, g, b_, a]
    img.pixels = px
    if path:
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
    return img


_MATS = {}


def palette_material(name, img):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except (AttributeError, TypeError):
        pass
    m.use_backface_culling = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Closest"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return m


def glove_material():
    if "gloves" not in _MATS:
        img = palette_image(GLOVE_PALETTE, GLOVE_NAMES, GLOVE_COLS, GLOVE_ROWS, "GlovesPalette",
                            os.path.join(STAGING, "GlovesPalette.png"))
        _MATS["gloves"] = palette_material("GlovesPalette", img)
    return _MATS["gloves"]


def props_material():
    if "props" not in _MATS:
        p, n, c, r = PROPS
        _MATS["props"] = palette_material("ScenePropsPalette", palette_image(p, n, c, r, "ScenePropsPalette_mem"))
    return _MATS["props"]


def face_material():
    if "face" not in _MATS:
        m = plain_material("WatchFace", (0.004, 0.006, 0.006), 0.1)
        bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Emission Color"].default_value = (0.05, 0.4, 0.15, 1)
        bsdf.inputs["Emission Strength"].default_value = 0.6
        _MATS["face"] = m
    return _MATS["face"]


# ---------------------------------------------------------------- export and checks

def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons) if obj.type == "MESH" else 0


def export(root):
    objs = [root] + list(root.children_recursive)
    for o in objs:
        assert "." not in o.name, f"unexpected object name {o.name}"
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    path = os.path.join(STAGING, root.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE", colors_type="LINEAR",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(tri_count(o) for o in objs)
    kids = ", ".join(f"{c.name} {tri_count(c)}" for c in root.children)
    print(f"[Slice3] {root.name}: {tris} triangles{' (' + kids + ')' if kids else ''} -> {path}", flush=True)
    return path


def close(a, b, tol=1e-3):
    return all(abs(x - y) <= tol for x, y in zip(a, b))


def check_exports(paths):
    """Reads the FBX files back as Unity will see them and checks the frames this kit promises."""
    ok = True
    info = {os.path.basename(p): fbx_inspect.inspect(p) for p in paths}
    lines = []
    for f, models in info.items():
        for name, i in models.items():
            lines.append(f"{f}: {name} ({i['type']}) parent={i['parent']} pos={i['position']} x={i['x']} y={i['y']} "
                         f"z={i['z']}" + (f" bounds={i['bounds']}" if "bounds" in i else ""))
    left, right = info["Glove_Left.fbx"], info["Glove_Right.fbx"]
    m = left["WatchMount"]
    want = dict(position=WATCH_MOUNT, x=(0, 0, 1), y=(0, 1, 0), z=(-1, 0, 0))
    for k, v in want.items():
        if not close(m[k], v):
            ok = False
            lines.append(f"FAIL WatchMount {k} = {m[k]}, want {v}")
    for side, models in (("Right", right), ("Left", left)):
        e = models["SleeveEnd"]
        good = close(e["position"], SLEEVE_END) and e["parent"] == f"Glove_{side}"
        ok &= good
        lines.append(f"{'ok' if good else 'FAIL'} Glove_{side} SleeveEnd at {e['position']}")
    for side, models, thumb_sign in (("Right", right, -1), ("Left", left, 1)):
        pts = models[f"Glove_{side}"]["points"]
        thumb_tip = min(pts, key=lambda p: p[0] * -thumb_sign)
        back = max(pts, key=lambda p: p[1])
        front = max(pts, key=lambda p: p[2])
        good = thumb_tip[0] * thumb_sign > 0.05 and back[1] > 0.015 and front[2] > 0.09
        ok &= good
        lines.append(f"{'ok' if good else 'FAIL'} Glove_{side}: thumb tip {tuple(round(c, 3) for c in thumb_tip)}, "
                     f"back {round(back[1], 3)}, furthest forward {round(front[2], 3)}")
    t = info["Torso_v4.fbx"]
    for name, sx in (("ShoulderL", -1), ("ShoulderR", 1)):
        want_p = (sx * SHOULDER_MESH[0], SHOULDER_MESH[1], SHOULDER_MESH[2])
        good = close(t[name]["position"], want_p)
        ok &= good
        lines.append(f"{'ok' if good else 'FAIL'} {name} at {t[name]['position']}")
    w = info["Wristwatch_Worn.fbx"]
    good = close(w["Face"]["position"], (0.0, 0.014, 0.0)) and close(w["Face"]["y"], (0, 1, 0))
    ok &= good
    lines.append(f"{'ok' if good else 'FAIL'} Wristwatch_Worn Face at {w['Face']['position']}")
    text = "\n".join(lines)
    print(text, flush=True)
    with open(os.path.join(PREVIEW, f"{TAG}_fbx_check.txt"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(text + "\n")
    return ok


# ---------------------------------------------------------------- previews

ENGINE = None


def setup_render():
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    try:
        scene.eevee.taa_render_samples = 32
    except AttributeError:
        pass
    scene.view_settings.view_transform = "AgX" if "AgX" in [v.identifier for v in
                                                            bpy.types.ColorManagedViewSettings.bl_rna.properties[
                                                                "view_transform"].enum_items] else "Filmic"
    world = bpy.data.worlds.new("Overcast")
    try:
        world.use_nodes = True
    except (AttributeError, TypeError):
        pass
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.42, 0.45, 0.50, 1.0)
    bg.inputs["Strength"].default_value = 1.0
    scene.world = world
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 1.8
    sun.angle = math.radians(30)
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(40), math.radians(10), math.radians(-30))
    scene.collection.objects.link(so)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam


def shot(cam, loc_u, look_u, path, lens=None, fov=None, up_u=(0, 1, 0), res=(1100, 900), clip=0.005):
    """Camera given in Unity axes: position, a point to look at, the up direction."""
    scene = bpy.context.scene
    # A Blender camera looks down its -Z with +Y up and +X to the right (right-handed, in Blender axes).
    fb = (u2b(look_u) - u2b(loc_u)).normalized()
    ub = u2b(up_u)
    xc = fb.cross(ub).normalized()
    zc = -fb
    yc = zc.cross(xc)
    m = Matrix((xc, yc, zc)).transposed().to_4x4()
    m.translation = u2b(loc_u)
    cam.matrix_world = m
    cam.data.clip_start = clip
    cam.data.clip_end = 200
    if fov:
        cam.data.sensor_fit = "AUTO"
        cam.data.angle = math.radians(fov)
    else:
        cam.data.lens = lens or 50
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[Slice3] Preview:", path, flush=True)


def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path, axis_forward="-Z", axis_up="Y", bake_space_transform=True)
    new = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in new if o.parent is None]
    assert len(roots) == 1, f"{path}: {len(roots)} roots"
    return roots[0], {o.name.split(".")[0]: o for o in new}


def assign(obj, mats_by_slot):
    for slot in obj.material_slots:
        key = slot.material.name.split(".")[0] if slot.material else ""
        if key in mats_by_slot:
            slot.material = mats_by_slot[key]


def place(obj, x, y, z, t, scale=(1.0, 1.0, 1.0)):
    obj.matrix_world = unity_matrix(x, y, z, t, scale)


def from_to(a, b):
    """Unity's Quaternion.FromToRotation as axes (the minimal turn taking a onto b)."""
    q = Vector(a).rotation_difference(Vector(b))
    m = q.to_matrix()
    return m.col[0], m.col[1], m.col[2]


def place_segment(obj, start_u, end_u):
    """As FeetStandIn.PoseLeg: position at start, FromToRotation(up, d), scale (1, |d|, 1)."""
    d = Vector(end_u) - Vector(start_u)
    x, y, z = from_to((0, 1, 0), d)
    place(obj, x, y, z, start_u, (1.0, d.length, 1.0))


def arm_ik(shoulder, wrist, side):
    """Two-bone arm: elbow down and out; past reach it stretches up to 10 %, beyond that it stops short."""
    s, w = Vector(shoulder), Vector(wrist)
    a, b = UPPER_LEN, FORE_LEN
    d = (w - s).length
    direction = (w - s).normalized()
    if d >= (a + b) * 1.1:
        w = s + direction * (a + b) * 1.1
        return s + direction * a * 1.1, w
    if d >= a + b:
        k = d / (a + b)
        return s + direction * a * k, w
    x = (a * a - b * b + d * d) / (2 * d)
    h = math.sqrt(max(a * a - x * x, 0.0))
    pole = Vector((0.6 * side, -1.0, -0.25))
    pole = (pole - direction * pole.dot(direction)).normalized()
    return s + direction * x + pole * h, w


def glove_pose_right(wrist, pitch_down=25.0, yaw_in=10.0, roll=20.0):
    """Axes of a right glove holding a controller ahead: fingers ahead and down, palm in, rolled palm-down a little."""
    f = Vector((-math.sin(math.radians(yaw_in)), -math.sin(math.radians(pitch_down)), 1.0)).normalized()
    little = Vector((0.0, -1.0, 0.0))
    little = (little - f * little.dot(f)).normalized()
    rot = Matrix.Rotation(math.radians(roll), 3, f)
    x = rot @ little
    y = f.cross(x)      # Unity: y = z cross x
    return x, y, f, wrist


def mirror_pose(pose):
    s = Vector((-1, 1, 1))
    x, y, z, t = pose
    m = lambda v: Vector((v[0] * s[0], v[1], v[2]))
    # S M S: mirror the axes' components and flip the x axis itself.
    return -m(x), m(y), m(z), m(t)


def previews(paths):
    # Fresh scene from the staged files, as Unity will load them.
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    cam = setup_render()
    gl_mat, pr_mat, face_mat = glove_material(), props_material(), face_material()
    jacket, inside = jacket_materials()
    leather = plain_material("P_Leather", srgb((0.46, 0.36, 0.25)), 0.88)
    rubber = plain_material("P_Rubber", srgb((0.04, 0.04, 0.04)), 0.9)
    trousers = plain_material("P_Trousers", srgb((0.1, 0.11, 0.15)), 0.95)
    slot_mats = {"GlovesPalette": gl_mat, "ScenePropsPalette": pr_mat, "Jacket": jacket, "JacketInside": inside,
                 "Leather": leather, "Rubber": rubber, "Cloth": trousers}

    def load(name):
        root, objs = import_fbx(paths[name])
        for o in objs.values():
            if o.type == "MESH":
                assign(o, slot_mats)
                if o.name.startswith("Face"):
                    o.data.materials.clear()
                    o.data.materials.append(face_mat)
        return root, objs

    def load_boots(name):
        root, objs = import_fbx(os.path.join(BOOTS, name + ".fbx"))
        assign(root, slot_mats)
        return root

    everything = []

    def show(objs):
        for o in everything:
            o.hide_render = o not in objs

    def track(root):
        for o in [root] + list(root.children_recursive):
            everything.append(o)
        return root

    # --- gloves alone
    right, _ = load("Glove_Right")
    left, left_objs = load("Glove_Left")
    watch, watch_objs = load("Wristwatch_Worn")
    mount = left_objs["WatchMount"]
    watch.parent = mount
    watch.matrix_parent_inverse = Matrix.Identity(4)
    watch.matrix_basis = Matrix.Identity(4)
    for o in (right, left, watch):
        track(o)
    ground = bpy.data.objects.new("Backdrop", bpy.data.meshes.new("Backdrop"))
    gb = bmesh.new()
    bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=4)
    gb.to_mesh(ground.data)
    gb.free()
    ground.data.materials.append(plain_material("P_Backdrop", (0.18, 0.18, 0.19), 0.8))
    bpy.context.scene.collection.objects.link(ground)
    everything.append(ground)
    ground.location = (0, 0, -0.08)
    ident = ((1, 0, 0), (0, 1, 0), (0, 0, 1))
    place(right, *ident, (0, 0, 0))
    place(left, *ident, (0.30, 0, 0))   # left glove beside it (Unity +x is to the right)
    show([right])
    c = (0.0, -0.01, 0.045)
    shot(cam, (-0.20, 0.17, 0.26), c, os.path.join(PREVIEW, f"{TAG}_glove_right_34.png"), lens=55)
    shot(cam, (0.05, -0.26, 0.12), c, os.path.join(PREVIEW, f"{TAG}_glove_right_palm.png"), lens=55,
         up_u=(0, 0, 1))
    shot(cam, (0.06, 0.28, -0.06), c, os.path.join(PREVIEW, f"{TAG}_glove_right_back.png"), lens=55,
         up_u=(0, 0, 1))
    shot(cam, (-0.03, 0.02, 0.32), c, os.path.join(PREVIEW, f"{TAG}_glove_right_front.png"), lens=55)
    show([left, watch] + list(watch.children) + [mount])
    c = (0.30, -0.005, 0.03)
    shot(cam, (0.30 + 0.20, 0.17, 0.26), c, os.path.join(PREVIEW, f"{TAG}_glove_left_34.png"), lens=55)
    shot(cam, (0.25, -0.26, 0.12), c, os.path.join(PREVIEW, f"{TAG}_glove_left_palm.png"), lens=55, up_u=(0, 0, 1))
    shot(cam, (0.30 - 0.04, 0.26, -0.10), (0.30, 0.0, 0.0), os.path.join(PREVIEW, f"{TAG}_glove_left_back_watch.png"),
         lens=55, up_u=(0, 0, 1))
    shot(cam, (0.30 + 0.17, 0.09, -0.12), (0.30, 0.0, -0.03), os.path.join(PREVIEW, f"{TAG}_watch_worn_side.png"),
         lens=70)

    # --- gloves on controller stand-ins at the assumed wrist offset (ControllerHands.wristOffset)
    stand = build_controller_standins()
    everything.extend(stand)
    wrist_offset = Vector((0.02, -0.015, -0.08))
    anchors = {}
    for side, root in ((1, right), (-1, left)):
        # Anchors 0.22 m apart, pointing ahead and a little down.
        ap = Vector((side * 0.11, 0.0, 0.0))
        az = Vector((0.0, -math.sin(math.radians(20)), math.cos(math.radians(20))))
        ax_, ay_, az_ = look_rotation(az, (0, 1, 0))
        anchors[side] = (ax_, ay_, az_, ap)
        wrist = ap + ax_ * (wrist_offset.x * side) + ay_ * wrist_offset.y + az_ * wrist_offset.z
        if side == 1:     # right: glove x = anchor -y (little finger down), y = anchor +x (back of the hand)
            place(root, -ay_, ax_, az_, wrist)
        else:             # left: glove x = anchor +y (thumb up), y = anchor -x
            place(root, ay_, -ax_, az_, wrist)
    for o in stand:
        side = 1 if o.name.endswith("R") else -1
        g = right if side == 1 else left
        if o.name.startswith("Anchor"):
            ax_, ay_, az_, ap = anchors[side]
            place(o, ax_, ay_, az_, ap)
        else:
            o.matrix_world = g.matrix_world @ o.matrix_basis
    ground.location = (0, 0, -0.25)
    show([right, left, watch] + list(watch.children) + stand)
    shot(cam, (0.0, 0.32, -0.42), (0.0, -0.03, 0.0), os.path.join(PREVIEW, f"{TAG}_gloves_controller.png"), lens=40)
    shot(cam, (0.42, 0.06, -0.02), (0.0, -0.03, -0.02), os.path.join(PREVIEW, f"{TAG}_gloves_controller_side.png"),
         lens=40)

    # --- the assembled body from the trainee's eye
    for o in stand:
        o.hide_render = True
    torso, torso_objs = load("Torso_v4")
    upper_r, _ = load("UpperArm")
    fore_r, _ = load("Forearm")
    upper_l = upper_r.copy()
    upper_l.data = upper_r.data
    fore_l = fore_r.copy()
    fore_l.data = fore_r.data
    for o in (upper_l, fore_l):
        bpy.context.scene.collection.objects.link(o)
    boot_l, boot_r = load_boots("Boot_Left"), load_boots("Boot_Right")
    leg_l = load_boots("Leg")
    leg_r = leg_l.copy()
    bpy.context.scene.collection.objects.link(leg_r)
    hips = load_boots("Hips")
    body = [torso, upper_r, fore_r, upper_l, fore_l, boot_l, boot_r, leg_l, leg_r, hips]
    for o in body:
        track(o)
    site = build_site()
    everything.extend(site)
    ground.hide_render = True

    def pose_body(pitch, mode="level", yaw=0.0, left_pose=None):
        """FeetStandIn's maths for a level eye of 1.65 m over the plank, the head pitched down by `pitch` and turned by
        `yaw` (towards +x) about the neck; the body keeps facing +z (FeetStandIn turns it only past headTurn 50).
        mode "today": the torso stretched from the current eye height, as FeetStandIn does now, shoulders on the torso.
        mode "today_fixed_shoulders": the same torso, but the arm rig's shoulders stay where the level eye puts them.
        mode "level": the torso stretched from the level eye (the neck's height), the change this kit recommends."""
        level_eye = 1.65
        neck = Vector((0.0, level_eye - 0.075, 0.12 - 0.0805))       # root at the origin, 0.12 behind the level eye
        p, yw = math.radians(pitch), math.radians(yaw)
        fwd = Vector((math.sin(yw) * math.cos(p), -math.sin(p), math.cos(yw) * math.cos(p)))
        up = Vector((math.sin(yw) * math.sin(p), math.cos(p), math.cos(yw) * math.sin(p)))
        eye = neck + up * 0.075 + fwd * 0.0805
        hip = min(max(level_eye * 0.55, 0.35), 1.0)
        eye_h = level_eye if mode == "level" else min(eye.y, level_eye)
        s = min(max((eye_h - 0.30 - hip) / 0.50, 0.15), 1.15)
        s_arms = s if mode == "today" else min(max((level_eye - 0.30 - hip) / 0.50, 0.15), 1.15)
        place(torso, *ident, (0.0, hip, -0.04), (1.0, s, 1.0))
        place(hips, *ident, (0.0, hip, -0.04))
        for side, boot, leg in ((-1, boot_l, leg_l), (1, boot_r, leg_r)):
            bp = Vector((side * 0.11, 0.0, 0.02))
            place(boot, *ident, bp)
            place_segment(leg, bp + Vector((0.0, 0.13, -0.09)), (side * 0.10, hip, -0.02))
        sh = {}
        for side, name in ((-1, "ShoulderL"), (1, "ShoulderR")):
            sh[side] = Vector((side * SHOULDER_MESH[0], hip + SHOULDER_MESH[1] * s_arms, -0.04 + SHOULDER_MESH[2]))
        level = Vector((0.0, level_eye, 0.12))
        pose_r = glove_pose_right(level + Vector((0.20, -0.45, 0.35)))
        pose_l = left_pose or mirror_pose(pose_r)
        place(right, *pose_r)
        place(left, *pose_l)
        for side, up_o, fo_o in ((1, upper_r, fore_r), (-1, upper_l, fore_l)):
            gx, gy, gz, wrist = pose_r if side == 1 else pose_l
            target = wrist + gx * SLEEVE_END[0] + gy * SLEEVE_END[1] + gz * SLEEVE_END[2]
            elbow, w = arm_ik(sh[side], target, side)
            place_segment(up_o, sh[side], elbow)
            place_segment(fo_o, elbow, w)
            bend = math.degrees((w - elbow).angle(gz))
            print(f"[Slice3] pitch {pitch} side {side}: elbow {tuple(round(v, 3) for v in elbow)}, wrist bend "
                  f"{bend:.1f} deg", flush=True)
        return eye, fwd, up, s, sh

    show(body + [right, left, watch] + list(watch.children) + site)
    # The trainee's view: 95 degree field, near clip 0.1 m as the OVRCameraRig's CenterEyeAnchor.
    views = [(pitch, mode, 0.0) for mode in ("today", "today_fixed_shoulders", "level") for pitch in (45, 70, 88)]
    views += [(88, "today", 50.0), (88, "level", 50.0)]
    for pitch, mode, yaw in views:
        eye, fwd, up, s, sh = pose_body(pitch, mode, yaw)
        print(f"[Slice3] pitch {pitch} yaw {yaw:.0f} {mode}: eye {tuple(round(v, 3) for v in eye)}, torso scale "
              f"{s:.3f}, shoulder R {tuple(round(v, 3) for v in sh[1])}", flush=True)
        name = f"{TAG}_eye_pitch{pitch}{f'_yaw{yaw:.0f}' if yaw else ''}_{mode}.png"
        shot(cam, eye, eye + fwd, os.path.join(PREVIEW, name), fov=95, up_u=up, res=(1000, 1000), clip=0.1)
    # Glancing at the watch: the left forearm raised across the body, the back of the wrist turned to the eyes.
    level = Vector((0.0, 1.65, 0.12))
    wrist_l = level + Vector((-0.10, -0.33, 0.30))
    gz = Vector((0.85, 0.15, 0.25)).normalized()
    eye_g = Vector((0.0, 1.60, 0.17))
    gy = (eye_g - wrist_l)
    gy = (gy - gz * gy.dot(gz)).normalized()
    gx = gy.cross(gz)
    eye, fwd, up, s, sh = pose_body(35, "level", left_pose=(gx, gy, gz, wrist_l))
    watch_pt = wrist_l + gy * WATCH_MOUNT[1] + gz * WATCH_MOUNT[2]
    shot(cam, eye, watch_pt, os.path.join(PREVIEW, f"{TAG}_eye_watch_glance.png"), fov=95, res=(1000, 1000), clip=0.1)
    shot(cam, eye, watch_pt, os.path.join(PREVIEW, f"{TAG}_eye_watch_glance_close.png"), fov=30, res=(1000, 1000),
         clip=0.1)
    eye, fwd, up, s, sh = pose_body(10)
    shot(cam, (1.15, 1.45, 0.95), (0.0, 1.10, 0.05), os.path.join(PREVIEW, f"{TAG}_body_front34.png"), lens=35)
    shot(cam, (1.4, 1.25, -0.25), (0.0, 1.05, 0.05), os.path.join(PREVIEW, f"{TAG}_body_side.png"), lens=35)
    shot(cam, (0.62, 1.78, -0.05), (0.21, 1.32, 0.24), os.path.join(PREVIEW, f"{TAG}_arm_joins.png"), lens=32)
    # The left wrist as the trainee sees it when glancing at the watch (narrow lens: a close look).
    shot(cam, (0.0, 1.60, 0.12), (-0.20, 1.21, 0.42), os.path.join(PREVIEW, f"{TAG}_eye_left_wrist.png"), fov=38,
         res=(1000, 1000))
    shot(cam, (-0.5, 1.75, -0.45), (0.0, 1.35, 0.05), os.path.join(PREVIEW, f"{TAG}_body_back34.png"), lens=35)


def build_controller_standins():
    """A Touch controller stand-in per hand in the glove frame (grip round the glove's grip axis, the head at its thumb
    end, the tracking ring), and an axis marker at the anchor (red x, green y, blue z)."""
    out = []
    plastic = plain_material("P_Controller", (0.02, 0.02, 0.022), 0.5)
    red = plain_material("P_Red", (0.8, 0.02, 0.02), 0.5)
    green = plain_material("P_Green", (0.02, 0.6, 0.02), 0.5)
    blue = plain_material("P_Blue", (0.02, 0.05, 0.8), 0.5)
    for side in (1, -1):
        sfx = "R" if side == 1 else "L"
        bm = bmesh.new()
        g = Vector((GRIP_DIR.x * side, GRIP_DIR.y, GRIP_DIR.z))
        cx = lambda x: Vector((x * side, grip_centre(x).y, grip_centre(x).z))
        u = Vector((0, 1, 0))
        w = g.cross(u).normalized()
        n = 16

        def ring(c, r):
            return [bm.verts.new(u2b(c + (u * math.cos(2 * math.pi * k / n) + w * math.sin(2 * math.pi * k / n)) * r))
                    for k in range(n)]
        rings = [ring(cx(0.050), GRIP_R * 0.85), ring(cx(0.046), GRIP_R), ring(cx(-0.040), GRIP_R),
                 ring(cx(-0.052) + Vector((0, 0, 0.012)), 0.026), ring(cx(-0.066) + Vector((0, 0, 0.014)), 0.026),
                 ring(cx(-0.070) + Vector((0, 0, 0.014)), 0.020)]
        for a, b_ in zip(rings, rings[1:]):
            for k in range(n):
                bm.faces.new((a[k], a[(k + 1) % n], b_[(k + 1) % n], b_[k]))
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
        obj = mesh_object("Controller" + sfx, bm, [plastic])
        out.append(obj)
        # Tracking ring: a torus round the head, tilted over the thumb.
        bm = bmesh.new()
        centre = cx(-0.062) + Vector((0, 0.012, 0.03))
        R, r, nu, nv = 0.050, 0.005, 24, 6
        axis = (g * -1 + Vector((0, 0.3, 0.4))).normalized()
        e1 = axis.cross(Vector((0, 0, 1))).normalized()
        e2 = axis.cross(e1)
        grid = []
        for i in range(nu):
            a = 2 * math.pi * i / nu
            radial = e1 * math.cos(a) + e2 * math.sin(a)
            grid.append([bm.verts.new(u2b(centre + radial * (R + r * math.cos(2 * math.pi * j / nv))
                                          + axis * r * math.sin(2 * math.pi * j / nv))) for j in range(nv)])
        for i in range(nu):
            for j in range(nv):
                a, b_ = grid[i], grid[(i + 1) % nu]
                bm.faces.new((a[j], b_[j], b_[(j + 1) % nv], a[(j + 1) % nv]))
        out.append(mesh_object("ControllerRing" + sfx, bm, [plastic]))
        for k, (axis_v, mat) in enumerate(((Vector((1, 0, 0)), red), (Vector((0, 1, 0)), green), (Vector((0, 0, 1)), blue))):
            bm = bmesh.new()
            c = axis_v * 0.02
            size = axis_v * 0.04 + Vector((0.003, 0.003, 0.003))
            v = [bm.verts.new(u2b(c + Vector((sx * size.x / 2, sy * size.y / 2, sz * size.z / 2))))
                 for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
            for q in ([0, 2, 6, 4], [1, 5, 7, 3], [0, 4, 5, 1], [2, 3, 7, 6], [0, 1, 3, 2], [4, 6, 7, 5]):
                bm.faces.new([v[i] for i in q])
            out.append(mesh_object(f"Anchor{'XYZ'[k]}{sfx}", bm, [mat]))
    # Parent-relative: the stand-ins are placed in the glove's frame (their matrix_basis is the local pose).
    for o in out:
        o.matrix_basis = Matrix.Identity(4)
    return out


def build_site():
    """The plank over the gap, the slab behind and the street far below (Unity axes; the plank top is y = 0)."""
    out = []
    wood = plain_material("P_Plank", srgb((0.33, 0.24, 0.16)), 0.35)
    concrete = plain_material("P_Concrete", srgb((0.45, 0.45, 0.43)), 0.75)
    asphalt = plain_material("P_Street", srgb((0.16, 0.16, 0.17)), 0.6)
    for name, centre, size, mat in (("Plank", (0, -0.025, 1.6), (0.40, 0.05, 4.6), wood),
                                    ("SlabNear", (0, -0.20, -1.6), (5.0, 0.30, 4.0), concrete),
                                    ("SlabFar", (0, -0.20, 6.0), (5.0, 0.30, 4.0), concrete),
                                    ("Street", (0, -14.0, 2.0), (40.0, 0.2, 40.0), asphalt)):
        bm = bmesh.new()
        c, s = Vector(centre), Vector(size)
        v = [bm.verts.new(u2b(c + Vector((sx * s.x / 2, sy * s.y / 2, sz * s.z / 2))))
             for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        for q in ([0, 2, 6, 4], [1, 5, 7, 3], [0, 4, 5, 1], [2, 3, 7, 6], [0, 1, 3, 2], [4, 6, 7, 5]):
            bm.faces.new([v[i] for i in q])
        out.append(mesh_object(name, bm, [mat]))
    return out


# ---------------------------------------------------------------- main

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    paths = {}
    right = glove_right()
    left = mirror_glove(right, "Glove_Left")
    # Object names are unique in a Blender scene: export the right glove with its SleeveEnd, rename that empty, then
    # give the left glove its own.
    end = add_sleeve_end(right)
    paths[right.name] = export(right)
    end.name = "SleeveEnd_Right_exported"
    add_watch_mount(left)
    add_sleeve_end(left)
    watch = wristwatch_worn()
    watch.data.materials.append(props_material())
    watch.children[0].data.materials.append(face_material())
    upper = upper_arm()
    fore = forearm()
    torso = torso_v4()
    for obj in (left, watch, upper, fore, torso):
        paths[obj.name] = export(obj)
    ok = check_exports(list(paths.values()))
    print(f"[Slice3] Frame checks {'passed' if ok else 'FAILED'}", flush=True)
    if not NO_PREVIEW:
        previews(paths)


def tag_version(tag):
    digits = "".join(ch for ch in tag.split("_")[0] if ch.isdigit())
    return int(digits) if digits else 0


# --tag v8 and later build the slice 4 kit (gloves_v8.py, which reuses this module's helpers); v7 and earlier build the
# slice 3 kit above, unchanged.
if __name__ == "__main__":
    if tag_version(TAG) >= 8:
        import gloves_v8  # noqa: E402
        gloves_v8.main()
    else:
        main()
