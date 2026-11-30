# Generic compact sedan, v9: the v8 sedan with a modernised body form (Working at Height, Quest 2).
# v7 and v8 (Tools/Blender/vehicles_v7.py, vehicles_v8.py) stay as they were. v9 takes the style options S7, S8, S9
# and S3 of docs/references/vehicle_reference_gap_2026-12-18.md section 4.1 (user decision 2026-12-18, "modernleştir":
# the silhouette may leave the PROPORTIONS.md targets). No external asset is used: only the measurements in that doc.
# Run (headless only):
#   blender -b --factory-startup --python Tools/Blender/vehicles_v9.py -- "<project root>" [--no-arches] [--debug-maps]
#       [--cache-maps] [--use-cache] [--geo-only]
#   --no-arches   skip the arch cut, wheels and lips (geometry debugging)
#   --debug-maps  also write the raw 2048 bake passes (debug_*.png) and the UV triangles (debug_uv.json)
#   --cache-maps  save the bake passes to Logs/blender/v9/cache/ (float16 .npy)
#   --use-cache   load them instead of baking (only valid while the geometry, UVs and decals are unchanged): the
#                 composite (reflection term, glass, grime) then iterates in seconds
#   --geo-only    no bake: Logs/blender/v9/geo/ gets the near mesh and the LOD1 in flat palette colours per part (red
#                 paint) plus palette.png, for form iteration in seconds
# Hard caps (the run stops if exceeded): near <= 4,000 triangles (taxi + 12 for the sign), LOD1 <= 600.
#
# v9 changes against v8 (form; v8's textures, reflection term, glass, front band, rims and grime carry over):
# - S9 wheels to the corners: wheelbase 2.70 (v8 2.64), overhangs 0.85 / 0.95 (0.88 / 0.98); length 4.50, width
#   1.78 (2.00 with mirrors) and roof 1.48 kept. Wheels.json axles move to y -1.40 / +1.30 (v8 -1.37 / +1.27).
# - S7 wedge: belt +0.135 m from the cowl to the C-pillar (v8 +0.088), deck and tail rows raised with it; the
#   shoulder crease rises faster than the belt (0.155 m below it over the front wheel, 0.115 m at the tail lamp:
#   crease_drop()); the concave lower-door line rises 0.09 m from the front to the rear axle (a rising sill crease).
# - S8 cab forward: cowl at 1.20 m from the nose (0.35 m behind the front axle; v8 1.30 / 0.42), windscreen base
#   curved in plan (centre 0.07 m ahead of the corners: warp_s(), also the bonnet's rear edge, its shut line and the
#   cowl strip), screen top at 2.10, rake ~24 degrees (v8 27); rear-window top 3.16 and deck 3.98: a long, fast rear
#   window (~19 degrees) and a short deck. Glass in plan ~0.38 L (v8 0.34).
# - Rounded body: roof edge half-width 0.555 (roof panel ~0.62 of the body width; v8 0.67), roof crown 0.08 m in
#   section (v8 0.034) and arched in side view (1.432 / 1.48 / 1.448); more crown on the bonnet; the plan tapers to the
#   nose and tail with 0.34 m corners (v8 0.30) and a rear bow of 0.07; greenhouse part borders under 30 degrees share
#   normals (soft roof edge); more tumblehome (side glass leans ~33 degrees).
# - S3 nose: lamp band leans ~20 degrees (v8 ~33), plan bow 0.12 (v8 0.08), sharp bonnet leading edge.
# - Wheels: tyre outer diameter 0.632 kept (rolling radius unchanged), 17" rim (0.216 m; v8 0.203) with a ~0.10 m
#   sidewall, arch gap 0.030 (v8 0.040).
# - Fixes: dents in the bonnet near the nose are reduced but still visible in close-ups (the wing tops dropped at the
#   corners and the bonnet creases ran on into the nose tip: flatter fascia arch, lower wing tops at the base station,
#   creases fade out within the first corner columns; a shading pocket beside each lamp remains); the tail lamp is one clean band
#   on the rear face with its inner edge on a column (v8 had a stair-step notch); the rim lip ring follows the mesh's 18
#   sides (v8 drew a circle across them: ragged).
# - LOD1: carries every form change (same loft); the near atlas islands follow the LOD1 faces (LOD_CODE: near faces
#   under a LOD region of the same part are projected on that region's plane), so LOD faces map onto their own parts,
#   tail lamps included (v8: 18.8 % of the LOD body off its near texels, lamps only via a flat fallback texel); a LOD
#   face whose own island would put over 15 % of it on texels of another part than its own falls back to v8's vote / flat texel. The tail
#   gets a column at the lamps' inner edge; the nose keeps 5 of the near nose stations (v8 6) and the wheels 8 sides (10).
# - Baked reflection: half of v8's R on paint and glass (see PAINT_R): Unity's vehicle shader now adds its own sky
#   cubemap with Fresnel (WAH_VEHICLE_REFLECTION). The glass is therefore darker in the albedo than the gap doc's
#   0.10-0.16 target (windscreen median ~0.08 linear); the runtime term makes up the rest.
# Output, in Logs/blender/v9/, for white, silver, black, blue, red and taxi (only the taxi keeps the roof sign):
#   Sedan_v9_<colour>.fbx       near mesh (taxi +12 triangles for the sign)
#   LOD1/Sedan_v9_<colour>.fbx  far mesh, <= 600 triangles, same UV layout: near and far share one material
#   Sedan_v9_<colour>.png       1024 x 1024 RGBA texture, A = smoothness (one per colour, used by both meshes)
#   Wheeled/<asset name>.fbx + Wheeled/Wheels.json  the near mesh split into a body and one mesh per axle, for moving
#                               cars (vehicle_wheels.py; already under the Unity asset names Sedan_<colour> and Taxi_taxi)
#
# v8 changes against v7 (gap doc section 7; still in v9 unless changed above):
# - Fake reflections baked into the albedo (the vehicle shader is Blinn-Phong without environment reflections, the
#   scene has no skybox or reflection probe). Two extra passes are baked on the mesh itself: the shading normal and the
#   object position. composite() adds R x env(n) x AO: env is an overcast city seen in the surface, dark street and
#   buildings below a horizon at n.z ~ 0.12 and a sky rising to the zenith above it, so the shoulder crease carries a
#   horizon line and raked glass is lighter than side glass. A soft highlight along the centreline of the roof, bonnet
#   and deck (the roof is too flat for the normal term) falls to -12 % at the panel edges. R per paint (dark paints more).
# - Glass: windscreen and rear window 0.10-0.16 linear, lighter towards the roof header; side glass ~0.045; interior seen
#   through them x 0.6 (v7: 0.3). A 70 mm black frit band round the windscreen and rear window and a 0.11 m black cowl
#   strip at the windscreen base, drawn in composite() from the position pass (decals on glass are overwritten there).
# - Front face as one graphic: the headlamps and the grille are one continuous dark band (about 1.5 m x 0.12 m, the
#   fascia's crease-to-shoulder-top segment) at the bonnet edge, the lamps' outer ends sweep back along the wing top;
#   one bright projector spot per lamp, amber under 10 %; a black lower intake 1.16 m x 0.20 m with fog lamp bezels at
#   its ends; the plate sits on the bumper face between them. Fascia rows re-timed so the band stands and the bonnet
#   edge is a sharp line.
# - Tail: lamps wrap round the corner onto the side (from the rear base station), a black lower band (~0.14 m) with
#   two reflectors, a small deck-lip kick.
# - Wheels: darker rim (0.33), five spoke gaps covering ~47 % of the disc, a dark lip ring; wheel texels are lit only
#   by terms that depend on the radius (the AO is averaged round the axle), so the wheels can spin (WheelSpin, 5 spokes).
# - Lower-body grime: the lower body and the arch surrounds mix towards warm dust, the top stays almost clean.
# - LOD1 rows on the tail and nose follow the new part outlines; a LOD face spread over several atlas islands takes its
#   flat texel from its own part (v7 took the most common colour and lost the tail lamps).
# - Colours: headlamp one projector spot at 0.42 in a dark bezel (v7 two discs at 0.80), amber a small sliver at the
#   outer end, no chrome grille strip; tail lamp base a smoked 0.11 red (v7 0.22, the red paint itself); wheel wells
#   0.014; taxi yellow (0.93, 0.68, 0.04) with a light top face on the roof sign.
# FBX: one mesh, one material, custom normals (Weighted Normal modifier evaluated on export), one UV map.
#
# Method (see C:\Projects\turkey-street-references\vehicles\TECHNIQUES.md, option A1):
# - The body is a grid of rows x columns. A row is a longitudinal line with a fixed meaning (rocker, sill crease,
#   body side, shoulder crease, belt / bonnet edge / deck edge, glass top, roof edge, roof crown, centre). A column is
#   a station along the length; the stations sit on the PROPORTIONS.md station chain (bonnet edge 0.25, cowl 1.30,
#   screen top 2.14, rear-window top 3.24, deck start 3.95, deck end 4.40 m from the nose).
# - Each station's half-section comes from smooth side-view and plan-view curves (monotone cubic through key
#   values), so every character line is one edge loop. Tumblehome: the belt sits 5.5 cm inboard of the body side and
#   the side glass leans in to a 1.20 m roof.
# - Nose and tail: the side rows keep their heights through the corners; the corners round in plan only, the bonnet
#   and deck rows come down a little, and the fascia is a bowed surface closed on the centreline (no flat end cap).
# - The greenhouse is coloured per band: windscreen, side glass (B-pillar, door / quarter-glass divider and a thin
#   surround in black plastic), a fixed quarter glass, the C-pillar in paint, rear window. The greenhouse rows of the
#   rear columns sit at their own stations, so the rear edges of the door glass and quarter glass lean forward.
#   Extra rows give a black belt moulding under the glass and a black surround along the A-pillar edge and roof.
# - Bonnet and deck rows lie on a crowned panel to a smooth centreline curve; two shallow sharp creases on the
#   bonnet diverge back to the A-pillar bases. Lamp, intake and plate areas are clean faces; quads on their edges
#   are split on the diagonal so the outlines slant (detail comes from the baked texture in stage 4).
# - Wheels: 205/55 R16 profile of rings (hub cap, recessed flat dish, rim lip, sidewall bulge, rounded shoulder,
#   tread), 18 sides. Arch lips: a separate rounded strip 12 mm proud round each arch. Mirrors: housings mounted on
#   the sail at the A-pillar base, black base, rounded outer end (width with mirrors 2.00 m). Taxi roof sign: a box.
# - Wheel arches are cut by an exact boolean with cylinders; the cutter's faces become the dark arch liners.
#   Floor faces pointing down are deleted after the cut (never seen).
# - Shading: character rows, part boundaries and arch lips are marked sharp, then a Weighted Normal modifier
#   (keep sharp) writes custom normals: flat-ish panels with crisp creases instead of averaged "soap" normals.
# - One mesh, one material, one texture per colour (stage 4):
#   * UVs: each face is projected on its dominant axis in true metres (uniform texel density), with density classes
#     (tops, pillars, lamps, plates, rims higher; underside and tyres lower); islands split where the projection or
#     the class changes, then packed into one square (margin 0.5 %). Tyre treads, sidewalls, arch liners and arch
#     lips unwrap as strips round the axle. Body sides ~150 texels per metre at 1024.
#   * A hidden source (never exported) is baked onto the near mesh with Cycles "selected to active": a copy of the
#     body without its glass, decals laid a few mm proud by ray casting (panel lines, handles, lamp graphics, grille,
#     fog lamps, plates, rim spokes, sign text) and a simple cabin seen through the glass. Emission materials switch
#     values per pass; the passes are linear (paint multiplier, other colour, paint mask, other smoothness), so
#     anti-aliased edge texels stay consistent. Surface passes use short rays (10 mm cage, 30 mm) so a texel only
#     sees its own surface; the cabin pass looks through the glass with long rays. A glass-flag pass and AO (ground
#     plane, 0.8 m; a second AO without the taxi sign) are baked on the mesh. Baked at 2048, box-filtered to 1024,
#     16 px dilation. Wheel part boundaries and the tail lamp outline are split edges (the bake cage follows averaged
#     vertex normals, which leaned rays across those borders).
#   * Each colour is a numpy composite of those passes: colour = paint x multiplier + other, glass texels =
#     mix(interior x 0.30, glass tint, 0.5), all x (0.15 + 0.85 AO); alpha = smoothness (paint 0.85, black 0.88).
# - LOD1 (far, from ~12.5 m, <= 600 triangles): a coarse rebuild of the same loft (nose: six of the near nose
#   stations; tail: three; the section stations at the bonnet base, cowl, screen top, B-pillar, roof density break,
#   quarter glass end, rear-window top, deck, tail; rows: rocker, shoulder crease, belt, glass top, roof edge, centre,
#   plus on the nose the intake, bumper face and both headlamp edges, so lamp faces follow the near lamp outline), arches cut by a
#   10-sided boolean at the near lips' outer edge, coplanar faces of one part merged; the near mirrors decimated;
#   10-sided wheels (rim disc, sidewall ring, tread round the bottom). UVs land on the near atlas: per island the
#   packed UV is an exact affine map of the unpacked projection, so a LOD face takes the island under most of it and
#   that map; a face spread over several islands gets one flat, typical texel (bumper reads as paint, lamp band as
#   lamp). A texture check prints how much of the LOD body lands off its near texels.
# Units are metres; front is -Y, up is +Z; origin on the ground under the middle of the car.
import math
import os
import sys

import bmesh
import bpy
import mathutils
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import vehicle_wheels  # noqa: E402  (Tools/Blender/vehicle_wheels.py: splits the wheels off for WheelSpin)

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0] if ARGS and not ARGS[0].startswith("--") else os.getcwd()
OUT = os.path.join(ROOT, "Logs", "blender", "v9")
NO_ARCHES = "--no-arches" in ARGS
os.makedirs(OUT, exist_ok=True)

# ---- Palette: 8 x 4 cells of 8 px; RGB = colour, A = smoothness (cells copied from vehicles.py v6) ----
CELL = 8
COLS, ROWS = 8, 4
PALETTE = {
    # paints (row 0)
    "white": ((0.86, 0.87, 0.87), 0.78),
    "silver": ((0.55, 0.57, 0.59), 0.80),
    "black": ((0.05, 0.05, 0.06), 0.82),
    "blue": ((0.08, 0.16, 0.36), 0.80),
    "red": ((0.52, 0.06, 0.05), 0.80),
    "grey": ((0.30, 0.31, 0.32), 0.80),
    "beige": ((0.70, 0.64, 0.52), 0.75),
    "taxi": ((0.93, 0.68, 0.04), 0.78),       # v8: a little deeper, survives the baked reflection (gap doc 4.2)
    # fixed parts (row 1)
    "glass": ((0.10, 0.115, 0.13), 0.88),      # v7: a little lighter, so black pillars read against it
    "tyre": ((0.035, 0.035, 0.035), 0.20),
    "rim": ((0.55, 0.56, 0.58), 0.70),
    "plastic": ((0.03, 0.03, 0.032), 0.35),    # v7: darker than v6 (pillars, window surround, intake)
    "trim": ((0.02, 0.02, 0.022), 0.60),
    "underside": ((0.025, 0.025, 0.025), 0.10),
    "sidewall": ((0.065, 0.065, 0.065), 0.25),
    "rim_dark": ((0.09, 0.09, 0.10), 0.40),
    # row 2: temporary lamp / plate areas (flat shapes; lamp detail comes later)
    "headlamp": ((0.62, 0.63, 0.65), 0.92),
    "taillight": ((0.55, 0.03, 0.03), 0.90),
    "plate": ((0.93, 0.93, 0.92), 0.40),
}
NAMES = list(PALETTE.keys())
PARTS = ["paint", "glass", "trim", "underside", "tyre", "sidewall", "rim", "plastic", "floor", "headlamp", "taillight",
         "plate", "sign"]


def write_palette(path):
    w, h = COLS * CELL, ROWS * CELL
    img = bpy.data.images.new("VehiclePalette_v9", w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for i, name in enumerate(NAMES):
        (r, g, b), a = PALETTE[name]
        cx, cy = i % COLS, i // COLS
        for y in range(CELL):
            for x in range(CELL):
                yy = (ROWS - 1 - cy) * CELL + y  # Blender images start at the bottom row
                k = (yy * w + cx * CELL + x) * 4
                px[k:k + 4] = [r, g, b, a]
    img.pixels = px
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()


def cell_uv(name):
    i = NAMES.index(name)
    cx, cy = i % COLS, i // COLS
    return ((cx + 0.5) / COLS, 1.0 - (cy + 0.5) / ROWS)


# ---- Smooth curves: monotone cubic (PCHIP) through (s, value) keys; flat outside the key range ----
class Curve:
    def __init__(self, keys):
        self.x = [k[0] for k in keys]
        self.y = [k[1] for k in keys]
        n = len(keys)
        h = [self.x[i + 1] - self.x[i] for i in range(n - 1)]
        d = [(self.y[i + 1] - self.y[i]) / h[i] for i in range(n - 1)]
        m = [0.0] * n
        m[0], m[-1] = d[0], d[-1]
        for i in range(1, n - 1):
            if d[i - 1] * d[i] <= 0:
                m[i] = 0.0
            else:
                w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
                m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])
        self.h, self.m = h, m

    def __call__(self, s):
        x, y = self.x, self.y
        if s <= x[0]:
            return y[0]
        if s >= x[-1]:
            return y[-1]
        i = max(j for j in range(len(x) - 1) if x[j] <= s)
        h = self.h[i]
        t = (s - x[i]) / h
        h00, h10 = 2 * t ** 3 - 3 * t ** 2 + 1, t ** 3 - 2 * t ** 2 + t
        h01, h11 = -2 * t ** 3 + 3 * t ** 2, t ** 3 - t ** 2
        return h00 * y[i] + h10 * h * self.m[i] + h01 * y[i + 1] + h11 * h * self.m[i + 1]


def lerp(a, b, t):
    return a + (b - a) * t


def lerp2(p, q, t):
    return (lerp(p[0], q[0], t), lerp(p[1], q[1], t))


# ---- Targets (PROPORTIONS.md section 3); s = metres from the nose, y = s - L/2 ----
L = 4.50
WB = 2.70                      # v9 (S9): wheels to the corners (v8 2.64)
FRONT_OH = 0.85                # v9: v8 0.88; rear overhang 0.95 (v8 0.98)
S_AXLE_F, S_AXLE_R = FRONT_OH, FRONT_OH + WB
WHEEL_Z = 0.305
TYRE_R = 0.316                 # outer diameter 0.632 kept (rolling radius and WheelSpin data stay valid)
TYRE_W = 0.205
RIM_R = 0.216                  # v9: 17" rim, low sidewall (205/50 R17 look; v8 16", 0.203)
TRACK = 1.54
ARCH_GAP = 0.030               # v9: the tyre fills the arch (v8 0.040)
ARCH_R = TYRE_R + ARCH_GAP

S_BONNET = 0.25                # bonnet front edge on the centreline (fascia table below)
S_COWL = 1.20                  # v9 (S8): cowl forward (v8 1.30), 0.35 m behind the front axle
S_SCREEN = 2.10                # v9: windscreen top (v8 2.14): a faster screen
S_B0, S_B1 = 2.32, 2.39        # B-pillar, 7 cm
S_RTOP = 3.16                  # v9: rear-window top (v8 3.24): a long, fast rear window
S_DECK = 3.98                  # v9: a short deck (v8 3.95)
S_DECK_END = 4.44              # deck lip on the centreline (fascia table below); the corners sit further forward
# Rear daylight opening at the belt: rear door glass, a black divider, a fixed quarter glass, a black surround line,
# then the C-pillar (about 0.22 m wide at the belt, up to the rear window's base corner at S_DECK).
S_RDOOR_END, S_DIVIDER_END, S_QUARTER_END, S_SURROUND_END = 3.28, 3.34, 3.74, 3.755
COWL_BOW = 0.07                # v9 (S8): the windscreen base centre sits this far ahead of its corners (plan curve)

# v9: the plan tapers a little towards the nose and the tail (v8 nearly parallel sides).
HW = Curve([(0.45, 0.862), (0.70, 0.882), (1.2, 0.890), (3.5, 0.890), (3.95, 0.880), (4.10, 0.868)])
ZROCK = Curve([(0.45, 0.215), (0.70, 0.205), (1.20, 0.195), (3.40, 0.195), (3.95, 0.21), (4.10, 0.225)])
# v9 (S7): belt wedge, +0.135 m from the cowl to the C-pillar (v8 +0.088), roof kept at 1.48 m.
ZBELT = Curve([(0.25, 0.805), (0.45, 0.843), (0.70, 0.905), (1.20, 1.000), (1.55, 1.016), (2.40, 1.048), (3.30, 1.092),
               (3.65, 1.115), (3.98, 1.135), (4.40, 1.128)])      # belt / bonnet edge / deck edge


def crease_drop(s):
    """v9 (S7): the shoulder crease sits 0.155 m below the belt over the front wheel and 0.115 m at the tail lamp, so
    it rises faster than the belt (a 'dart' from the front arch to the tail lamp; v8 a constant 0.14)."""
    return lerp(0.155, 0.115, smooth01((s - 0.9) / 3.1))


def shtop_rise(s):
    return 0.6 * crease_drop(s)          # shoulder top above the crease (v8 0.085 = 0.61 x 0.14)


SHTOP_IN = 0.031         # ... and this far inboard: the upper side leans in ~20 degrees
UPPER_IN = 0.022         # the side below the crease leans out up to it
# Bonnet centreline, continued forward to the bonnet front edge on the centreline (fascia table: 0.25 m, 0.805 m).
# v9: more crown (centre ~0.045 m above the shut line at the cowl; v8 ~0.03).
ZBONNET = Curve([(0.25, 0.805), (0.33, 0.857), (0.45, 0.900), (0.70, 0.958), (0.95, 0.997), (1.20, 1.024)])
# v9: the roof arches in side view (1.432 at the screen header, 1.48 peak, 1.448 at the rear-window top) and in section.
ZROOF = Curve([(2.10, 1.432), (2.40, 1.468), (2.70, 1.480), (2.95, 1.473), (3.16, 1.448)])  # roof centreline
XROOF = Curve([(2.10, 0.535), (2.55, 0.556), (2.95, 0.552), (3.16, 0.535)])   # roof edge half-width (0.62 of body)
ZDECK = Curve([(3.98, 1.160), (4.22, 1.154), (4.44, 1.164)])                  # deck centreline; the lip kicks up
BELT_IN = 0.085          # tumblehome: belt inboard of the body side
ROOF_DROP = 0.080        # roof crown: centre above the roof edge (v8 0.034)
MOLD_W = 0.020           # black belt moulding under the side glass
SURR_W = 0.022           # black window surround along the glass top and the A-pillar edge

# Row indices of the half-section, bottom (centre of the floor) to top (centre of the roof).
(R_FLOOR, R_FLOOR_EDGE, R_ROCKER, R_SILL, R_CONCAVE, R_LOWER, R_UPPER, R_CREASE, R_SHTOP, R_BELT, R_MOLD,
 R_GLASS_TOP, R_SURR, R_ROOF_EDGE, R_CROWN, R_TOP) = range(16)
NROW = 16


def crown(xa, za, zc, x):
    """Height of a crowned panel (bonnet, roof, deck) at half-width x, edge (xa, za), centre height zc."""
    u = min(1.0, x / xa) if xa > 1e-6 else 0.0
    return zc - (zc - za) * u * u


def smooth01(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3 - 2 * t)


def flare(s):
    """1 around the wheels (the lower body comes out to cover the tyre: arch flare), 0 between and beyond them."""
    d = min(abs(s - S_AXLE_F), abs(s - S_AXLE_R))
    return smooth01((0.60 - d) / (0.60 - 0.40))


def body_rows(s):
    """The rows below the greenhouse: floor to belt. Points (x, z).
    Side section: tucked rocker, sill crease, a concave lower-door line, the side leaning out up to the shoulder
    crease (widest point), the upper side leaning in ~20 degrees to the shoulder top, then rolling in to the belt."""
    hw, zr = HW(s), ZROCK(s)
    zb = ZBELT(s)
    zc = zb - crease_drop(s)
    f = flare(s)
    # v9 (S7): the concave lower-door line (a sharp row) rises towards the tail: a rising lower sill crease.
    z4 = zr + lerp(0.20, 0.29, smooth01((s - S_AXLE_F) / (S_AXLE_R - S_AXLE_F)))
    return [
        (0.0, zr - 0.035),                                   # floor centre
        (hw - 0.120, zr),                                    # floor edge
        (hw - lerp(0.070, 0.014, f), zr + 0.030),            # rocker lip
        (hw - lerp(0.036, 0.010, f), zr + 0.130),            # sill crease
        (hw - lerp(0.036, 0.012, f), z4),                    # concave lower-door line
        (hw - lerp(0.024, 0.010, f), lerp(z4, zc, 0.40)),    # lower body
        (hw - lerp(UPPER_IN, 0.010, f), lerp(z4, zc, 0.75)),                 # upper side
        (hw, zc),                                            # shoulder crease, widest
        (hw - SHTOP_IN, zc + shtop_rise(s)),                 # shoulder top
        (hw - BELT_IN, zb),                                  # belt / bonnet edge / deck edge
    ]


def toward(p, q, d):
    """Point d along p -> q (at most 40 % of the way)."""
    dx, dz = q[0] - p[0], q[1] - p[1]
    n = math.hypot(dx, dz)
    if n < 1e-6:
        return p
    d = min(d, 0.4 * n)
    return (p[0] + dx / n * d, p[1] + dz / n * d)


def glass_rows(belt, g, a, zc, crease_x=None, ridge=0.0, panel=False):
    """Belt moulding, glass top, surround, roof edge, crown and centre rows. On the bonnet and deck (panel) the
    moulding, glass top and surround rows sit on the belt row (they collapse when the mesh is welded)."""
    xc = crease_x if crease_x is not None else a[0] * 0.55
    cr = (xc, crown(a[0], a[1], zc, xc) + ridge)
    if panel:
        return [belt, belt, belt, a, cr, (0.0, zc)]
    return [toward(belt, g, MOLD_W), g, toward(g, a, SURR_W), a, cr, (0.0, zc)]


def bonnet_a(s, belt):
    t = smooth01((s - 0.45) / (S_COWL - 0.45))
    return (belt[0] - 0.09, belt[1] - lerp(0.006, 0.020, t))   # shut line just below the wing top


def bonnet_crease_x(s):
    return lerp(0.36, 0.56, smooth01((s - 0.45) / (S_COWL - 0.45)))   # two creases, diverging back to the A-pillar bases


def bonnet_top(s, belt):
    return glass_rows(belt, belt, bonnet_a(s, belt), ZBONNET(s), bonnet_crease_x(s), ridge=0.012, panel=True)


def roof_g_a(s):
    zc = ZROOF(s)
    a = (XROOF(s), zc - ROOF_DROP)
    return (a[0] + 0.018, a[1] - 0.018), a, zc


def deck_a(belt):
    return (belt[0] - 0.08, belt[1] - 0.012)


def section(s):
    """Half-section at station s: NROW points (x, z), x >= 0."""
    rows = body_rows(s)
    belt = rows[R_BELT]
    if s <= S_COWL:
        top = bonnet_top(s, belt)
    elif s < S_SCREEN:
        # Windscreen: the roof edge row runs straight from the windscreen base corner to the roof (pillar edge), the
        # glass-top row runs from the belt corner at the cowl up the A-pillar; between them the A-pillar.
        t = (s - S_COWL) / (S_SCREEN - S_COWL)
        b0 = body_rows(S_COWL)[R_BELT]
        a0 = bonnet_a(S_COWL, b0)
        g1, a1, zc1 = roof_g_a(S_SCREEN)
        g, a = lerp2(b0, g1, t), lerp2(a0, a1, t)
        zc = lerp(ZBONNET(S_COWL), zc1, t) + 0.012 * math.sin(math.pi * t)
        top = glass_rows(belt, g, a, zc)
    elif s <= S_RTOP:
        g, a, zc = roof_g_a(s)
        top = glass_rows(belt, g, a, zc)
    elif s < S_DECK:
        t = (s - S_RTOP) / (S_DECK - S_RTOP)
        g0, a0, zc0 = roof_g_a(S_RTOP)
        b1 = body_rows(S_DECK)[R_BELT]
        g, a = lerp2(g0, b1, t), lerp2(a0, deck_a(b1), t)
        zc = lerp(zc0, ZDECK(S_DECK), t) + 0.015 * math.sin(math.pi * t)
        top = glass_rows(belt, g, a, zc)
    else:
        top = glass_rows(belt, belt, deck_a(belt), ZDECK(s), panel=True)
    return rows + top


# ---- Nose and tail ----
# Every body row runs from its point on the base section round a plan corner (radius 0.30 m) and across a bowed
# fascia to its own point on the centreline, given in the fascia tables as (s, z). The bonnet / deck rows lie on a
# crowned panel between the belt row and a smooth centreline curve (ZBONNET / ZDECK), so they never pile up.
# Front, top to bottom: bonnet front edge, a headlamp band sloping back, the bumper line (most forward), the bumper
# face, and the lower bumper tucking under (undercut ~17 cm). Rear: deck lip overhanging a boot lid that leans forward
# at the top, the boot lid lower edge, a plate recess, the bumper line (most rearward), the lower bumper tucking under.
# v8 front, top to bottom: the bonnet nose (shoulder top -> belt, nearly flat, sharp front edge at the shoulder-top
# row), the lamp-and-grille band (crease -> shoulder top, ~0.12 m, leaning back ~30 degrees), a short bumper face
# with the plate (upper -> lower), the black lower intake (lower -> sill, ~0.20 m), the lower lip.
# v9 (S3): the lamp band (crease -> shoulder top) leans back ~20 degrees (v8 ~33), the plan bow is 0.12 (v8 0.08).
FRONT_END = dict(base=0.45, bow=0.12, radius=0.34, centre=ZBONNET, fascia={
    R_FLOOR_EDGE: (0.170, 0.235), R_ROCKER: (0.120, 0.262), R_SILL: (0.062, 0.300), R_CONCAVE: (0.020, 0.405),
    R_LOWER: (0.000, 0.505), R_UPPER: (0.024, 0.630), R_CREASE: (0.058, 0.668), R_SHTOP: (0.102, 0.790),
    R_BELT: (S_BONNET, 0.808)})
# v9 (S7): the deck rows rise with the belt (+0.035 to +0.05).
REAR_END = dict(base=4.10, bow=0.07, radius=0.34, centre=ZDECK, fascia={
    R_FLOOR_EDGE: (4.330, 0.280), R_ROCKER: (4.390, 0.300), R_SILL: (4.455, 0.345), R_CONCAVE: (4.492, 0.440),
    R_LOWER: (4.500, 0.565), R_UPPER: (4.470, 0.735), R_CREASE: (4.462, 0.878), R_SHTOP: (4.428, 1.072),
    R_BELT: (S_DECK_END, 1.164)})
# Fascia arch seen from the front / rear: the centre of these rows sits this much higher than the corners.
# v9: a flatter arch on the bonnet rows (v8 0.024 / 0.030 dropped the wing tops at the corners: dents near the nose).
FRONT_END["arch"] = {R_UPPER: 0.012, R_CREASE: 0.016, R_SHTOP: 0.012, R_BELT: 0.010}
REAR_END["arch"] = {R_UPPER: 0.006, R_CREASE: 0.008, R_SHTOP: 0.010, R_BELT: 0.012}
# Columns from the base section to the centreline: plan-corner angles, then fascia fractions.
END_STEPS = [("c", 18), ("c", 36), ("c", 52), ("c", 66), ("c", 79), ("c", 90), ("f", 0.15), ("f", 0.30),
             ("f", 0.45), ("f", 0.60), ("f", 0.75), ("f", 0.88), ("f", 1.0)]


def end_points(end, step):
    base_s = end["base"]
    base = section(base_s)
    pts = [None] * NROW
    for r in range(R_FLOOR_EDGE, R_BELT + 1):
        xs, zs = base[r]
        sf, zf = end["fascia"][r]
        amp = end["arch"].get(r, 0.0)
        rx = min(end["radius"], xs - 0.02)
        xc = xs - rx
        s_corner = sf + (end["bow"] if sf < base_s else -end["bow"])   # fascia corners sit behind the centre
        kind, val = step
        if kind == "c":
            th = math.radians(val)
            x = xc + rx * math.cos(th)
            s = base_s + (s_corner - base_s) * math.sin(th)
            z = lerp(zs, zf - amp, smooth01(val / 90.0))
        else:
            x = xc * (1.0 - val)
            s = sf + (s_corner - sf) * (1.0 - val) ** 2
            z = zf - amp * (1.0 - val) ** 2
        pts[r] = (x, s, z)
    x1, s1, z1 = pts[R_FLOOR_EDGE]
    pts[R_FLOOR] = (0.0, s1, z1 - 0.035)
    # Bonnet / deck rows: across the panel at the belt row's station, on a crown from the belt row to the centreline
    # curve; the base section's own deviations from that crown (shut line, creases) fade out towards the front.
    xb0, zb0 = base[R_BELT]
    xb, sb, zb = pts[R_BELT]
    w = xb / xb0
    zc0 = end["centre"](base_s)
    ctr = end["centre"]
    # Bonnet: this column's rows run from its edge point back to the centreline at s_c (the tip at the last column), so the
    # panel's centreline keeps proper stations instead of a fan of slivers at the tip. Heights: a smooth field from the
    # centreline curve to the edge point (no crumple); the base section's shut line and creases fade out forwards.
    s_c = lerp(end["fascia"][R_BELT][0], base_s, w)
    for r in range(R_MOLD, NROW):
        xr, zr = base[r]
        f = xr / xb0
        dev = zr - crown(xb0, zb0, zc0, xr)
        if end is FRONT_END:
            s = lerp(s_c, sb, f)
            # v9: the base section's shut line and creases fade out within the first corner columns (v8 faded them
            # with w all the way to the tip: their ridges converged on the nose and left dents beside the lamps).
            pts[r] = (xr * w, s, ctr(s) - (ctr(sb) - zb) * f * f + dev * smooth01((w - 0.80) / 0.20))
        else:                              # deck: rows across the panel at the belt row's station
            pts[r] = (xr * w, sb, crown(xb, zb, ctr(sb), xr * w) + dev * w)
    return pts


COWL_XE = None                 # half-width of the windscreen base corner (set lazily: the bonnet shut line at the cowl)


def cowl_bow(x):
    """v9 (S8): how far the windscreen base (and the bonnet's rear edge) sits ahead of S_COWL at half-width x."""
    global COWL_XE
    if COWL_XE is None:
        COWL_XE = bonnet_a(S_COWL, body_rows(S_COWL)[R_BELT])[0]
    u = min(1.0, abs(x) / COWL_XE)
    return COWL_BOW * (1.0 - u * u)


def cowl_weight(s):
    """1 at the cowl, fading to 0 0.30 m ahead of it and at the windscreen top (a monotone warp: slope < 0.25)."""
    if s <= S_COWL:
        return max(0.0, 1.0 - (S_COWL - s) / 0.30)
    return max(0.0, 1.0 - (s - S_COWL) / (S_SCREEN - S_COWL))


def warp_s(x, s):
    return s - cowl_bow(x) * cowl_weight(s)


def mid_points(s_low, s_up):
    """A station; the body rows (up to the belt moulding) may sit at a different station from the greenhouse rows,
    so the daylight opening's rear edge can lean. v9: the panel and glass rows near the cowl are moved forward by the
    plan curve of the windscreen base (heights unchanged)."""
    low, up = section(s_low), section(s_up)
    return ([(x, s_low, z) for x, z in low[:R_MOLD + 1]] +
            [(x, warp_s(x, s_up), z) for x, z in up[R_MOLD + 1:]])


LAMP_TAIL_S = 0.56            # the headlamp's tail runs back to this station along the wing top
MID_S = [FRONT_END["base"], 0.56, 0.70, S_AXLE_F, 1.00, 1.10, S_COWL, 1.50, 1.80, S_SCREEN, S_B0, S_B1, 2.65]
# Rear greenhouse columns as (body station, greenhouse station).
# The greenhouse rows lean forward against the body rows: the rear door glass and the quarter glass have slanted rear
# edges, the opening's top rear corner sits at SU_DLO_END, and the C-pillar keeps ~8 cm of width up at the roof.
SU_DLO_END = 3.03
REAR_GH = [(2.96, 2.87), (3.10, 2.91), (S_RDOOR_END, 2.94), (S_DIVIDER_END, 2.96), (3.48, 2.98), (3.61, 3.00),
           (S_QUARTER_END, 3.02), (S_SURROUND_END, SU_DLO_END), (3.82, S_RTOP), (3.90, 3.57), (S_DECK, S_DECK),
           (REAR_END["base"], REAR_END["base"])]


def all_columns():
    cols = []
    for k, st in enumerate(reversed(END_STEPS)):
        cols.append(dict(pts=end_points(FRONT_END, st), tag="front", p=phase(st)))
    for s in MID_S:
        cols.append(dict(pts=mid_points(s, s), tag="mid", sl=s, su=s))
    for sl, su in REAR_GH:
        cols.append(dict(pts=mid_points(sl, su), tag="mid", sl=sl, su=su))
    for st in END_STEPS:
        cols.append(dict(pts=end_points(REAR_END, st), tag="rear", p=phase(st)))
    return cols


def phase(step):
    kind, val = step
    return val / 90.0 if kind == "c" else 1.0 + val


# ---- Face colouring per band (between two columns) and segment (between two rows) ----
def mid_part(seg, sl, su):
    """sl, su: band centre station of the body rows and of the greenhouse rows."""
    if seg == R_BELT:                       # belt moulding under the daylight opening
        return "plastic" if S_COWL < sl < S_SURROUND_END else "paint"
    if seg == R_MOLD:                       # side glass
        if S_COWL < sl < S_B0 or S_B1 < sl < S_RDOOR_END or S_DIVIDER_END < sl < S_QUARTER_END:
            return "glass"
        if S_B0 < sl < S_B1 or S_RDOOR_END < sl < S_DIVIDER_END or S_QUARTER_END < sl < S_SURROUND_END:
            return "plastic"                # B-pillar, door / quarter divider, surround along the opening's rear edge
        return "paint"                      # C-pillar
    if seg == R_GLASS_TOP:                  # surround along the A-pillar edge and the roof
        return "plastic" if S_COWL < su < SU_DLO_END else "paint"
    if seg >= R_ROOF_EDGE:                  # roof edge -> centre: windscreen, roof, rear window
        if S_COWL < su < S_SCREEN or S_RTOP < su < S_DECK:
            return "glass"
    return "paint"


def end_part(seg, xm, sm, pm, tag):
    if tag == "front":
        if seg == R_ROCKER:
            return "plastic" if pm > 0.8 else "paint"   # only the lowest strip of the bumper is black
        # Areas only: stage 4 paints the detail (projector spot, amber, intake bars, fog lamps) inside these faces.
        if seg in (R_SILL, R_CONCAVE) and xm < 0.58:
            return "plastic"                # black lower intake, ~1.16 m x 0.20 m
        if seg == R_CREASE:
            # One continuous dark band: grille in the middle, the headlamps out to the corners and round them.
            return "plastic" if xm < 0.30 else "headlamp"
    else:
        if seg in (R_ROCKER, R_SILL):
            return "plastic" if pm > 0.5 else "paint"   # black lower band across the tail (~0.14 m)
        if seg == R_UPPER and xm < 0.26:
            return "plate"                  # plate recess under the boot lid edge
        if seg == R_CREASE and xm > 0.45 and sm > 4.10:
            # v9: one clean band on the rear face (crease -> shoulder top), its inner edge on the f 0.15 column, wrapping
            # round the corner onto the side (v8 also took the outer part of the row below and the deck lip above: a
            # stair-step notch at the lamp's lower inner corner).
            return "taillight"
    return "paint"


def segment_part(seg, band):
    if seg == R_FLOOR:
        return "floor"                      # deleted after the arch cut: never seen
    if seg == R_FLOOR_EDGE:
        return "underside"
    if band["tag"] == "mid":
        return mid_part(seg, band["sl"], band["su"])
    return end_part(seg, band["xm"], band["sm"], band["pm"], band["tag"])


def sharp_row(row, tag, sm):
    """Character lines along the length."""
    if row == R_BELT:
        return True                         # belt, bonnet edge, deck edge, bonnet leading edge, deck lip
    if tag == "mid":
        if row in (R_SILL, R_CONCAVE, R_CREASE):
            return True
        return row == R_CROWN and sm < S_COWL   # the two bonnet creases
    if tag == "front" and row == R_SHTOP:
        return True                         # bonnet nose edge over the lamp band
    return row in (R_SILL, R_LOWER, R_UPPER, R_CREASE)   # bumper edges, lamp edges, boot lid lower edge


def key(p):
    return (round(p[0], 5), round(p[1], 5), round(p[2], 5))


def build_body():
    cols = all_columns()
    grid = []                              # per column: ring of 3D points (right half bottom->top, left half back down)
    for c in cols:
        half = c["pts"]
        ring = [(x, s - L / 2, z) for x, s, z in half]
        ring += [(-x, s - L / 2, z) for x, s, z in reversed(half[1:-1])]
        grid.append(ring)
    n = len(grid[0])                       # 2 * NROW - 2

    def ring_row(i):                       # ring index -> semantic row
        return i if i < NROW else 2 * NROW - 2 - i

    bm = bmesh.new()
    sharp = set()
    verts = [[bm.verts.new(p) for p in ring] for ring in grid]
    for k in range(len(cols) - 1):
        c0, c1 = cols[k], cols[k + 1]
        tag = "mid" if c0["tag"] == c1["tag"] == "mid" else (c0["tag"] if c0["tag"] != "mid" else c1["tag"])
        band = dict(tag=tag)
        if tag == "mid":
            band["sl"], band["su"] = 0.5 * (c0["sl"] + c1["sl"]), 0.5 * (c0["su"] + c1["su"])
        else:
            band["pm"] = 0.5 * (c0.get("p", 0.0) + c1.get("p", 0.0))
        for i in range(n):
            j = (i + 1) % n
            ri, rj = ring_row(i), ring_row(j)
            seg = min(ri, rj)
            quad = [grid[k][i], grid[k][j], grid[k + 1][j], grid[k + 1][i]]
            band["xm"] = sum(abs(p[0]) for p in quad) / 4
            band["sm"] = sum(p[1] for p in quad) / 4 + L / 2
            vq = [verts[k][i], verts[k][j], verts[k + 1][j], verts[k + 1][i]]
            split = None
            if tag == "mid" and seg == R_CREASE and band["sl"] < LAMP_TAIL_S:
                # Headlamp tail sweeping back along the wing top: the upper-front triangle of this quad.
                if ri == R_CREASE:          # right half: vq = crease k, shtop k, shtop k+1, crease k+1
                    split = ((0, 1, 2), (0, 2, 3), ("headlamp", "paint"))
                else:                       # left half: vq = shtop k, crease k, crease k+1, shtop k+1
                    split = ((0, 1, 3), (1, 2, 3), ("headlamp", "paint"))
            elif tag != "mid":
                # On the nose and tail, a quad on the edge of a lamp / intake / plate area is split on the diagonal
                # that separates its parts, so those outlines slant instead of stepping from column to column.
                for a, b in (((0, 1, 2), (0, 2, 3)), ((0, 1, 3), (1, 2, 3))):
                    parts = []
                    for tri in (a, b):
                        band["xm"] = sum(abs(quad[t][0]) for t in tri) / 3
                        band["sm"] = sum(quad[t][1] for t in tri) / 3 + L / 2
                        parts.append(segment_part(seg, band))
                    if parts[0] != parts[1]:
                        split = (a, b, parts)
                        break
            if split:
                for tri, part in zip(split[:2], split[2]):
                    f = bm.faces.new([vq[t] for t in tri])
                    f.material_index = PARTS.index(part)
            else:
                band["xm"] = sum(abs(p[0]) for p in quad) / 4
                band["sm"] = sum(p[1] for p in quad) / 4 + L / 2
                f = bm.faces.new(vq)
                f.material_index = PARTS.index(segment_part(seg, band))
            ps = 0.5 * (grid[k][i][1] + grid[k + 1][i][1]) + L / 2
            if sharp_row(ri, tag, ps):
                sharp.add(frozenset((key(grid[k][i]), key(grid[k + 1][i]))))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    # Faces collapsed to lines or doubles can remain as zero-area faces; drop them.
    bad = [f for f in bm.faces if f.calc_area() < 1e-9]
    if bad:
        bmesh.ops.delete(bm, geom=bad, context="FACES")
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    nm = [e for e in bm.edges if not e.is_manifold]
    print(f"[v9] body shell: {len(bm.faces)} faces, non-manifold edges: {len(nm)}")
    return bm, sharp


def mesh_object(bm, name, parts):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in parts:
        mat = bpy.data.materials.get("part_" + p) or bpy.data.materials.new("part_" + p)
        me.materials.append(mat)
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def arch_cutter(seg=40, r=ARCH_R):
    bm = bmesh.new()
    for s_axle in (S_AXLE_F, S_AXLE_R):
        y = s_axle - L / 2
        for side in (-1, 1):
            x_in, x_out = 0.62, 1.30
            ring_in, ring_out = [], []
            for i in range(seg):
                a = 2 * math.pi * i / seg
                yy, zz = y + r * math.cos(a), WHEEL_Z + r * math.sin(a)
                ring_in.append(bm.verts.new((side * x_in, yy, zz)))
                ring_out.append(bm.verts.new((side * x_out, yy, zz)))
            for i in range(seg):
                j = (i + 1) % seg
                bm.faces.new([ring_in[i], ring_in[j], ring_out[j], ring_out[i]])
            bm.faces.new(ring_in)
            bm.faces.new(list(reversed(ring_out)))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = mesh_object(bm, "ArchCutter", ["underside"])
    return obj


def cut_arches(body, seg=40, r=ARCH_R):
    cutter = arch_cutter(seg, r)
    mod = body.modifiers.new("Arches", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    solvers = [i.identifier for i in mod.bl_rna.properties["solver"].enum_items]
    mod.solver = "EXACT" if "EXACT" in solvers else solvers[0]
    modes = [i.identifier for i in mod.bl_rna.properties["material_mode"].enum_items]
    if "TRANSFER" in modes:
        mod.material_mode = "TRANSFER"
    mod.object = cutter
    bpy.context.view_layer.objects.active = body
    body.select_set(True)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter)


# ---- Wheels: 205/55 R16 tyre with a rounded shoulder, a recessed 16" dish (flat faces for painted spokes later) ----
# Profile rings as (radius, depth inwards from the tyre's outer face, part of the band ending at this ring).
WHEEL_SIDES = 18
RIM_SPOKES = 5                 # rim rotational symmetry: WheelSpin's strobe cap (Wheels.json "spokes")
RIM_DISH_R = 0.196             # v9: 17" rim (v8 0.185 dish, 0.203 lip)
WHEEL_PROFILE = [
    (0.065, 0.020, None),          # hub cap edge (the cap is a flat disc)
    (RIM_DISH_R, 0.030, "rim"),    # dish: flat, recessed ~3 cm behind the tyre face
    (RIM_R, 0.004, "rim"),         # rim lip
    (0.266, -0.004, "sidewall"),   # sidewall bulge (v9: low profile, ~0.10 m of sidewall)
    (0.303, 0.004, "sidewall"),
    (0.316, 0.030, "tyre"),        # rounded shoulder
    (0.316, TYRE_W - 0.030, "tyre"),  # tread
]
GROUPS = ["body", "wheels", "mirrors", "lips", "sign"]


def add_wheel(bm, centre, side, grp):
    cx, cy, cz = centre
    xo = cx + side * TYRE_W / 2            # tyre outer face
    rings = []
    for r, depth, _ in WHEEL_PROFILE:
        ring = []
        for i in range(WHEEL_SIDES):
            a = 2 * math.pi * (i + 0.5) / WHEEL_SIDES
            z = max(0.0, cz + r * math.sin(a))   # flat contact patch at the ground
            ring.append(bm.verts.new((xo - side * depth, cy + r * math.cos(a), z)))
        rings.append(ring)
    made = [(bm.faces.new(rings[0]), "rim", Vector((side, 0, 0)))]   # hub cap
    for k in range(1, len(rings)):
        part = WHEEL_PROFILE[k][2]
        for i in range(WHEEL_SIDES):
            j = (i + 1) % WHEEL_SIDES
            f = bm.faces.new([rings[k - 1][i], rings[k - 1][j], rings[k][j], rings[k][i]])
            made.append((f, part, None))
    c = Vector(centre)
    for f, part, facing in made:
        f.normal_update()
        if facing is None:                 # outwards from the axle, or outwards along it on the rim faces
            fc = f.calc_center_median()
            radial = Vector((0, fc.y - c.y, fc.z - c.z))
            facing = radial + Vector((side * 0.6, 0, 0)) if part != "tyre" else radial
        if f.normal.dot(facing) < 0:
            f.normal_flip()
        f.material_index = PARTS.index(part)
        f[grp] = GROUPS.index("wheels")


# ---- Arch lips: a thin rounded flare around each arch opening, 12 mm proud of the body side ----
def side_x(s, z):
    """Body side half-width at station s and height z (interpolated over the side rows)."""
    sec = section(s)
    rows = sec[R_ROCKER:R_CREASE + 1]
    if z <= rows[0][1]:
        return rows[0][0]
    for (x0, z0), (x1, z1) in zip(rows, rows[1:]):
        if z0 <= z <= z1:
            return lerp(x0, x1, (z - z0) / (z1 - z0))
    return rows[-1][0]


def add_arch_lips(bm, grp, segs=14):
    for s_axle in (S_AXLE_F, S_AXLE_R):
        z_low = ZROCK(s_axle) + 0.035
        a0 = math.asin(max(-1.0, (z_low - WHEEL_Z) / ARCH_R))
        angles = [a0 + (math.pi - 2 * a0) * i / segs for i in range(segs + 1)]
        for side in (-1, 1):
            rows = []
            for a in angles:
                ca, sa = math.cos(a), math.sin(a)
                ring = []
                for dr, dx in ((0.0, -0.012), (0.012, 0.012), (0.040, -0.002)):   # inside, crest, blend into the side (just under it)
                    r = ARCH_R + dr
                    s, z = s_axle - r * ca, WHEEL_Z + r * sa
                    x = side_x(s, z) + dx
                    ring.append(bm.verts.new((side * x, s - L / 2, z)))
                rows.append(ring)
            for k in range(segs):
                for m in range(2):
                    f = bm.faces.new([rows[k][m], rows[k][m + 1], rows[k + 1][m + 1], rows[k + 1][m]])
                    f.normal_update()
                    if f.normal.x * side < 0:
                        f.normal_flip()
                    f.material_index = PARTS.index("paint")
                    f[grp] = GROUPS.index("lips")


# ---- Side mirrors: a housing mounted on the sail (window corner at the A-pillar base), rounded outer end ----
# Cross-section in (s, z) around the ring centre: rounded nose at the front, flat mirror face at the rear.
MIRROR_SEC = [(-0.040, 0.000), (-0.022, 0.050), (0.030, 0.052), (0.030, -0.046), (-0.022, -0.046)]
# Rings along x: (x, scale, centre s, centre z, part of the band ending at this ring).
MIRROR_RINGS = [
    (0.775, 0.85, 1.295, 1.056, None),        # root, inside the glass / sail (v9: 0.10 m forward with the cowl)
    (0.835, 0.95, 1.310, 1.062, "plastic"),   # black base on the sail
    (0.950, 1.00, 1.330, 1.070, "paint"),     # housing
    (0.988, 0.86, 1.334, 1.072, "paint"),     # rounding the outer end
]
MIRROR_TIP = (1.000, 0.55, 1.336, 1.073)


def add_mirrors(bm, grp):
    n = len(MIRROR_SEC)
    for side in (-1, 1):
        rings, centres = [], []
        for x, sc, cs, cz, _ in MIRROR_RINGS + [MIRROR_TIP + (None,)]:
            rings.append([bm.verts.new((side * x, cs + sc * ds - L / 2, cz + sc * dz)) for ds, dz in MIRROR_SEC])
            centres.append(Vector((side * x, cs - L / 2, cz)))
        made = []
        for k in range(1, len(rings)):
            part = MIRROR_RINGS[k][4] if k < len(MIRROR_RINGS) else "paint"
            for i in range(n):
                j = (i + 1) % n
                f = bm.faces.new([rings[k - 1][i], rings[k - 1][j], rings[k][j], rings[k][i]])
                # The flat rear face of the housing is the mirror glass (dark).
                p = "plastic" if (i == 2 and part == "paint") else part
                made.append((f, p, (centres[k - 1] + centres[k]) / 2))
        cap = bm.faces.new(rings[-1])
        made.append((cap, "paint", centres[-2]))
        for f, p, axis in made:
            f.normal_update()
            fc = f.calc_center_median()
            out = fc - axis
            if f is not cap:
                out.x = 0.0
            if f.normal.dot(out) < 0:
                f.normal_flip()
            f.material_index = PARTS.index(p)
            f[grp] = GROUPS.index("mirrors")


# ---- Taxi roof sign (kept only in the taxi FBX; it has its own texels in the atlas) ----
def add_taxi_sign(bm, grp):
    # Bottom 12 mm above the roof crown: clear of the roof texels' bake rays (cage 10 mm).
    lo = [(-0.25, 2.66, 1.492), (0.25, 2.66, 1.492), (0.25, 2.80, 1.492), (-0.25, 2.80, 1.492)]
    hi = [(-0.22, 2.68, 1.610), (0.22, 2.68, 1.610), (0.22, 2.78, 1.610), (-0.22, 2.78, 1.610)]
    v = [bm.verts.new((x, s - L / 2, z)) for x, s, z in lo + hi]
    centre = sum((vv.co for vv in v), Vector()) / 8
    for idx in ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        f = bm.faces.new([v[i] for i in idx])
        f.normal_update()
        if f.normal.dot(f.calc_center_median() - centre) < 0:
            f.normal_flip()
        f.material_index = PARTS.index("sign")
        f[grp] = GROUPS.index("sign")


def finish(body, sharp, paint="white"):
    bm = bmesh.new()
    bm.from_mesh(body.data)
    grp = bm.faces.layers.int.new("grp")   # 0 body, then GROUPS: for the per-part triangle report
    slot_part = []
    for m in body.data.materials:
        slot_part.append(m.name.split(".")[0].replace("part_", "") if m else "paint")
    # Map material slots (after TRANSFER) back to part names.
    for f in bm.faces:
        f.material_index = PARTS.index(slot_part[f.material_index])
    bm.normal_update()
    # The floor is never seen (the car stands on the ground); arch liners stay.
    floor = [f for f in bm.faces if PARTS[f.material_index] == "floor"]
    bmesh.ops.delete(bm, geom=floor, context="FACES")
    stray = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=stray, context="VERTS")
    # Wheels, arch lips, mirrors.
    if not NO_ARCHES:
        for s_axle in (S_AXLE_F, S_AXLE_R):
            for side in (-1, 1):
                add_wheel(bm, (side * TRACK / 2, s_axle - L / 2, WHEEL_Z), side, grp)
        add_arch_lips(bm, grp)
    add_mirrors(bm, grp)
    add_taxi_sign(bm, grp)
    bm.normal_update()
    # Arch lips: body vertices shared by paint and liner faces, against the tyre's outer face.
    lip = [abs(v.co.x) for v in bm.verts
           if {PARTS[f.material_index] for f in v.link_faces} >= {"paint", "underside"} and abs(v.co.x) > 0.75
           and v.co.z > 0.25 and min(abs(v.co.y - (S_AXLE_F - L / 2)), abs(v.co.y - (S_AXLE_R - L / 2))) < 0.40]
    if lip:
        print(f"[v9]   arch lip |x| min {min(lip):.4f} max {max(lip):.4f} vs tyre outer face {TRACK / 2 + TYRE_W / 2:.4f}")
    rims = [f.calc_center_median() for f in bm.faces if PARTS[f.material_index] == "rim" and f.calc_center_median().x > 0]
    if len(rims) == 2:
        print(f"[v9]   wheelbase measured from the rim discs: {abs(rims[1].y - rims[0].y):.3f}")
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    # Sharp: character rows, part boundaries, real corners (over 40 degrees, e.g. arch lips, wheel edges).
    n_char = 0
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) != 2:
            e.smooth = False
            continue
        fa, fb = e.link_faces
        k = frozenset((key(e.verts[0].co), key(e.verts[1].co)))
        hard = fa.material_index != fb.material_index or e.calc_face_angle(0.0) > math.radians(40)
        # v9: the greenhouse rolls over softly: roof, window surround, pillars and glass share normals across their
        # part borders (still split in colour) when they meet at under 30 degrees, so the roof edge reads rounded.
        if hard and k not in sharp and e.calc_face_angle(0.0) < math.radians(30) and min(v.co.z for v in e.verts) > 1.18 \
                and {PARTS[fa.material_index], PARTS[fb.material_index]} <= {"paint", "plastic", "glass"}:
            hard = False
        if k in sharp:
            hard = True
            n_char += 1
        e.smooth = not hard
    print(f"[v9] character-line edges marked sharp: {n_char}")
    # Wheel part boundaries are split: the bake extrudes its cage along averaged vertex normals, which leaned the rays
    # of sidewall texels next to the rim lip onto the light rim (a ragged light ring). Shading is unchanged (sharp).
    # The tail lamp outline is split for the same reason (the deck lip's texels picked up lamp red).
    wheel = GROUPS.index("wheels")
    lamp = PARTS.index("taillight")
    split = [e for e in bm.edges if len(e.link_faces) == 2
             and e.link_faces[0].material_index != e.link_faces[1].material_index
             and (all(f[grp] == wheel for f in e.link_faces) or any(f.material_index == lamp for f in e.link_faces))]
    bmesh.ops.split_edges(bm, edges=split)
    counts = {}
    for f in bm.faces:
        p = PARTS[f.material_index]
        counts[p] = counts.get(p, 0) + 1
    by_group = {}
    for f in bm.faces:
        g = GROUPS[f[grp]]
        if g == "body" and PARTS[f.material_index] == "glass":
            g = "glass"
        by_group[g] = by_group.get(g, 0) + 1
    for part in ("taillight", "headlamp", "plate"):
        vs = [v.co for f in bm.faces if PARTS[f.material_index] == part and f.verts[0].co.x > 0 for v in f.verts]
        if vs:
            lo = [min(c[i] for c in vs) for i in range(3)]
            hi = [max(c[i] for c in vs) for i in range(3)]
            print(f"[v9]   {part} (right side) x {lo[0]:.3f}..{hi[0]:.3f}, y {lo[1]:.3f}..{hi[1]:.3f}, "
                  f"z {lo[2]:.3f}..{hi[2]:.3f}")
    print("[v9]   triangles by group: " + ", ".join(f"{k} {v}" for k, v in by_group.items()))
    part_layer = bm.faces.layers.int.new("part")
    for f in bm.faces:
        f[part_layer] = f.material_index
    bm.to_mesh(body.data)
    bm.free()
    body.data.materials.clear()
    mat = bpy.data.materials.new("VehiclePalette_v9")
    body.data.materials.append(mat)
    for p in body.data.polygons:
        p.material_index = 0
    # Custom normals: weighted by face area, sharp edges kept.
    wn = body.modifiers.new("WeightedNormals", "WEIGHTED_NORMAL")
    wn.mode = "FACE_AREA_WITH_ANGLE"
    wn.weight = 50
    wn.keep_sharp = True                   # kept as a modifier: evaluated by the bake and by the FBX export
    return counts


def write_fbx(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def report(obj, counts, tris):
    vs = [v.co for v in obj.data.vertices]
    lo = [min(v[i] for v in vs) for i in range(3)]
    hi = [max(v[i] for v in vs) for i in range(3)]
    print(f"[v9] {obj.name}: {tris} triangles ({', '.join(f'{k} {v}' for k, v in sorted(counts.items(), key=lambda kv: -kv[1]))})")
    print(f"[v9]   bounds x {lo[0]:.3f}..{hi[0]:.3f}, y {lo[1]:.3f}..{hi[1]:.3f}, z {lo[2]:.3f}..{hi[2]:.3f}")
    print(f"[v9]   length {hi[1] - lo[1]:.3f}, width {hi[0] - lo[0]:.3f}, height {hi[2] - lo[2]:.3f}, "
          f"wheelbase {WB:.3f}, tyre d / height {2 * TYRE_R / (hi[2] - lo[2]):.3f}")
    for s_axle in (S_AXLE_F, S_AXLE_R):
        print(f"[v9]   axle s={s_axle:.2f}: body half-width {HW(s_axle):.4f}, tyre outer face {TRACK / 2 + TYRE_W / 2:.4f}, "
              f"inset {HW(s_axle) - TRACK / 2 - TYRE_W / 2:.4f}; arch gap {ARCH_GAP:.3f}")
    a0 = section(S_COWL)[R_ROOF_EDGE]
    a1 = section(S_SCREEN - 1e-6)[R_ROOF_EDGE]
    c0, c1 = section(S_COWL)[R_TOP], section(S_SCREEN)[R_TOP]
    print(f"[v9]   windscreen rake: pillar edge {math.degrees(math.atan2(a1[1] - a0[1], S_SCREEN - S_COWL)):.1f}, "
          f"centre {math.degrees(math.atan2(c1[1] - c0[1], S_SCREEN - S_COWL)):.1f} deg")
    r0, r1 = section(S_RTOP), section(S_DECK)
    print(f"[v9]   rear window rake: pillar edge "
          f"{math.degrees(math.atan2(r0[R_ROOF_EDGE][1] - r1[R_ROOF_EDGE][1], S_DECK - S_RTOP)):.1f}, "
          f"centre {math.degrees(math.atan2(r0[R_TOP][1] - r1[R_TOP][1], S_DECK - S_RTOP)):.1f} deg")
    print(f"[v9]   C-pillar at the belt: {S_DECK - S_SURROUND_END:.3f} m (surround end to rear window base corner)")
    print(f"[v9]   roof width at the edge {2 * XROOF(2.7):.3f} ({2 * XROOF(2.7) / (hi[0] - lo[0]):.2f} of body)")


# ======================================================================================================================
# Stage 4: one 512 x 512 texture per paint colour (RGB = colour, A = smoothness), baked from a hidden detail source.
# ======================================================================================================================
TEX = 1024                                # output size
BAKE = 2 * TEX                            # baked at 2x and box-filtered down: smooth decal edges
COLOURS = ["white", "silver", "black", "blue", "red", "taxi"]
GLASS_TINT = (0.015, 0.02, 0.024)         # linear
PAINT_SMOOTH = {"black": 0.88}            # others 0.85


def srgb_to_linear(c):
    c = np.asarray(c, dtype=np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(c):
    c = np.clip(np.asarray(c, dtype=np.float32), 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


# ---- UV atlas: per-face planar projection on the dominant axis (true metres, so texel density is uniform), islands
# split where the projection or the density class changes, then packed into one square with a margin. ----
DENSITY = {"underside": 0.25, "floor": 0.25, "tyre": 0.7, "sidewall": 0.9, "rim": 1.6, "glass": 1.2, "sign": 0.8,
           "headlamp": 2.2, "taillight": 2.0, "plate": 2.0}
TOP_DENSITY = 1.2                         # bonnet, roof, deck and other faces facing up: seen most from above


def strip_code(name, c):
    """Tyre treads, sidewalls, arch liners and arch lips unwrap as strips round the axle (few long islands, packs
    well): returns their projection code (6..9), or None for a planar face (codes 0..5: axis * 2 + positive)."""
    ys = [S_AXLE_F - L / 2, S_AXLE_R - L / 2]
    ya = min(ys, key=lambda y: abs(c.y - y))
    r_c = math.hypot(c.y - ya, c.z - WHEEL_Z)
    if name == "tyre":
        return 6
    if name == "sidewall":
        return 7
    if name in ("underside", "floor") and abs(c.x) > 0.6 and abs(r_c - ARCH_R) < 0.03:
        return 8                                  # arch liners
    if name == "paint" and abs(c.x) > 0.85 and ARCH_R - 0.005 < r_c < ARCH_R + 0.035 and c.z > 0.15:
        return 9                                  # arch lip strips
    return None


STRIP_KINDS = {6: ("x", TYRE_R), 7: ("r", 0.26), 8: ("x", ARCH_R), 9: ("lip", ARCH_R + 0.02)}


def pre_coords(cos, code, k):
    """Unpacked UVs (metres x density k) of a face's corners under projection code `code`. The near atlas and the
    LOD use the same function, so the LOD maps exactly onto the near islands."""
    if code >= LOD_CODE:
        o, u, v, _ = PLANES[code]
        return [((Vector(p) - o).dot(u) * k, (Vector(p) - o).dot(v) * k) for p in cos]
    if code < 6:
        a, sg = code // 2, (1.0 if code % 2 else -1.0)
        out = []
        for x, y, z in cos:
            if a == 0:
                u, v = sg * y, z
            elif a == 1:
                u, v = -sg * x, z
            else:
                u, v = x, sg * y
            out.append((u * k, v * k))
        return out
    kind, rad = STRIP_KINDS[code]
    ys = [S_AXLE_F - L / 2, S_AXLE_R - L / 2]
    c = sum(cos, Vector()) / len(cos)
    ya = min(ys, key=lambda y: abs(c.y - y))
    th = [math.atan2(co.z - WHEEL_Z, co.y - ya) for co in cos]
    if max(th) - min(th) > math.pi:
        th = [t + 2 * math.pi if t < 0 else t for t in th]
    out = []
    for co, t in zip(cos, th):
        x, y, z = co
        r = math.hypot(y - ya, z - WHEEL_Z)
        v = abs(x) if kind == "x" else (r + abs(x) if kind == "lip" else r)
        out.append((t * rad * k, v * k))
    return out


# v9: LOD-driven islands. Every body face of the near mesh that lies under a LOD1 face of the same part (and roughly
# parallel to it) is projected onto that LOD face's plane (code LOD_CODE + LOD polygon index, basis in PLANES), at the
# LOD face's density. So each LOD face covers one near island and maps onto it with the island's own affine map: the
# LOD shows the near texels of its own part (v8 gave a LOD face spread over several islands one flat texel).
LOD_CODE = 100
PLANES = {}
LOD_HINT = {}               # LOD body polygon index -> its plane's code
LOD_PARALLEL = 0.5          # |n_near . n_lod| at least this, else the near face keeps its own axis projection


def face_density(name, n, c):
    """Texel density class of a face of part `name` with normal n and centre c."""
    a = max(range(3), key=lambda i: abs(n[i]))
    sg = 1.0 if n[a] >= 0 else -1.0
    k = DENSITY.get(name, 1.0)
    if a == 2 and sg > 0 and name in ("paint", "plastic"):
        k = TOP_DENSITY
    if a == 0 and c.z > 1.0 and name in ("paint", "plastic", "glass"):
        k = 1.5                       # greenhouse sides: pillars and thin window surrounds
    s_c = c.y + L / 2
    if name != "glass" and c.z > ZBELT(s_c) + 0.01 and (S_COWL - 0.02 < s_c < S_SCREEN + 0.05
                                                     or S_RTOP - 0.25 < s_c < S_DECK + 0.02):
        k = 2.6                       # A-pillars, C-pillars and their thin black surrounds: no sawtooth edges
    if name == "plastic" and c.y < -1.9 and c.z > 0.29:
        k = 2.0                       # grille band and lower intake: small, detailed
    if name == "paint" and a == 1 and abs(c.y) > 1.9 and 0.33 < c.z < 0.68:
        k = 1.8                       # bumper faces carrying the front plate and the fog lamps
    return k


LOD_REGION_DEG = 22.0       # LOD faces of one part and density within this of a region's seed share one plane


def lod_planes(lbody):
    """Projection planes for the LOD body polygons (PLANES): neighbouring polygons of one part and density class whose
    normals stay within LOD_REGION_DEG of the region's first (largest) polygon share one plane, so the near atlas gets
    fewer, larger islands. Returns a BVH over the polygons and per polygon (part, plane normal, density, code)."""
    PLANES.clear()
    polys = list(lbody.polygons)
    dens = [face_density(PARTS[p.material_index], Vector(p.normal), Vector(p.center)) for p in polys]
    nbr = {p.index: set() for p in polys}
    by_edge = {}
    for p in polys:
        for ek in p.edge_keys:
            by_edge.setdefault(ek, []).append(p.index)
    for fs in by_edge.values():
        for a in fs:
            nbr[a].update(b for b in fs if b != a)
    region = {}
    cos_lim = math.cos(math.radians(LOD_REGION_DEG))
    for seed in sorted(polys, key=lambda p: -p.area):
        if seed.index in region:
            continue
        rid = len(set(region.values()))
        n0 = Vector(seed.normal)
        key = (seed.material_index, round(dens[seed.index], 3))
        stack, members = [seed.index], []
        region[seed.index] = rid
        while stack:
            i = stack.pop()
            members.append(i)
            for j in nbr[i]:
                pj = polys[j]
                if j in region or (pj.material_index, round(dens[j], 3)) != key or Vector(pj.normal).dot(n0) < cos_lim:
                    continue
                region[j] = rid
                stack.append(j)
        n = sum((Vector(polys[i].normal) * polys[i].area for i in members), Vector()).normalized()
        o = sum((Vector(polys[i].center) * polys[i].area for i in members), Vector()) / sum(polys[i].area for i in members)
        u = Vector((0, 0, 1)).cross(n)
        if u.length < 0.3:                    # facing up or down: u along x, as the axis projection does
            u = Vector((1, 0, 0)) - n * n.x
        u.normalize()
        PLANES[LOD_CODE + rid] = (o, u, n.cross(u), n)
    info = []
    LOD_HINT.clear()
    for p in polys:
        code = LOD_CODE + region[p.index]
        LOD_HINT[p.index] = code
        info.append((PARTS[p.material_index], PLANES[code][3], dens[p.index], code))
    print(f"[v9] LOD planes: {len(polys)} LOD body faces in {len(PLANES)} regions")
    verts = [v.co.copy() for v in lbody.vertices]
    bvh = BVHTree.FromPolygons(verts, [list(p.vertices) for p in lbody.polygons])
    return bvh, info


def atlas_uv(obj, lbody=None):
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    grp = bm.faces.layers.int.get("grp")
    proj = bm.faces.layers.int.new("proj")        # projection code and density, kept for the LOD
    dens = bm.faces.layers.float.new("dens")
    for lay in list(bm.loops.layers.uv):
        bm.loops.layers.uv.remove(lay)
    uv = bm.loops.layers.uv.new("UVMap")
    lod_bvh, lod_info = lod_planes(lbody) if lbody is not None else (None, None)
    n_lod = 0
    for f in bm.faces:
        n = f.normal
        a = max(range(3), key=lambda i: abs(n[i]))
        sg = 1.0 if n[a] >= 0 else -1.0
        name = PARTS[f[part]]
        k = DENSITY.get(name, 1.0)
        if a == 2 and sg > 0 and name in ("paint", "plastic"):
            k = TOP_DENSITY
        c = f.calc_center_median()
        if a == 0 and c.z > 1.0 and name in ("paint", "plastic", "glass"):
            k = 1.5                       # greenhouse sides: pillars and thin window surrounds
        s_c = c.y + L / 2
        if name != "glass" and c.z > ZBELT(s_c) + 0.01 and (S_COWL - 0.02 < s_c < S_SCREEN + 0.05
                                                         or S_RTOP - 0.25 < s_c < S_DECK + 0.02):
            k = 2.6                       # A-pillars, C-pillars and their thin black surrounds: no sawtooth edges
        if name == "plastic" and c.y < -1.9 and c.z > 0.29:
            k = 2.0                       # grille band and lower intake: small, detailed
        if name == "paint" and a == 1 and abs(c.y) > 1.9 and 0.33 < c.z < 0.68:
            k = 1.8                       # bumper faces carrying the front plate and the fog lamps
        code = strip_code(name, c)
        if code is None and lod_bvh is not None and GROUPS[f[grp]] == "body" and name != "sign":
            _, _, li, _ = lod_bvh.find_nearest(c)
            lname, ln, lk, lcode = lod_info[li]
            if lname == name and abs(n.dot(ln)) >= LOD_PARALLEL:
                code, k = lcode, lk
                n_lod += 1
        if code is None:
            code = 2 * a + (1 if sg > 0 else 0)
        f[proj], f[dens] = code, k
        for lp, u in zip(f.loops, pre_coords([lp.vert.co for lp in f.loops], code, k)):
            lp[uv].uv = u
    bm.to_mesh(me)
    bm.free()
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    if lod_bvh is not None:
        print(f"[v9] atlas: {n_lod} near faces projected on their LOD1 face's plane")
    bpy.ops.uv.pack_islands(udim_source="CLOSEST_UDIM", rotate=True, rotate_method="ANY", scale=True,
                            margin_method="FRACTION", margin=0.004, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    # Texel density of the paint (sides; tops are TOP_DENSITY times this).
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    uv = bm.loops.layers.uv.active
    a3 = a2 = 0.0
    umin = vmin = 1e9
    umax = vmax = -1e9
    fill_area = 0.0
    for f in bm.faces:
        co = [lp[uv].uv for lp in f.loops]
        fill_area += sum(abs((co[i] - co[0]).cross(co[i + 1] - co[0])) / 2 for i in range(1, len(co) - 1))
        for c in co:
            umin, umax, vmin, vmax = min(umin, c.x), max(umax, c.x), min(vmin, c.y), max(vmax, c.y)
        if PARTS[f[part]] != "paint" or abs(f.normal.z) > 0.7:
            continue
        a3 += f.calc_area()
        a2 += abs((co[1] - co[0]).cross(co[2] - co[0])) / 2
    bm.free()
    tpm = math.sqrt(a2 / a3) * TEX
    print(f"[v9] atlas fill {fill_area / (max(umax, vmax) ** 2):.2f} (UV area / packed square)")
    print(f"[v9] atlas: UV bounds u {umin:.3f}..{umax:.3f}, v {vmin:.3f}..{vmax:.3f}; paint (sides) {tpm:.0f} texels/m "
          f"({1000 / tpm:.1f} mm per texel), tops {tpm * TOP_DENSITY:.0f} texels/m")
    return tpm


# ---- Hidden detail source: emission materials whose colour is switched per bake pass ----
# name: (detail colour (linear; on paint it is a multiplier of the paint colour), paint mask, smoothness, dark backfaces)
SRC_VALUES = {
    "paint": ((1.0, 1.0, 1.0), 1, 0.85, True),
    "glass": ((0.0, 0.0, 0.0), 0, 0.92, True),             # surface pass only; glass colour comes from the cabin pass
    "line_hi": ((1.0, 1.0, 1.0), 1, 0.85, False),          # faint light edge beside panel lines (adds ADD below)
    "trim": ((0.02, 0.02, 0.022), 0, 0.6, True),
    "underside": ((0.014, 0.014, 0.014), 0, 0.1, True),   # v8: wheel wells near black (v7 0.02)
    "floor": ((0.02, 0.02, 0.02), 0, 0.1, True),
    "tyre": ((0.022, 0.022, 0.022), 0, 0.08, True),
    "sidewall": ((0.045, 0.045, 0.045), 0, 0.10, True),
    "rim": ((0.33, 0.335, 0.35), 0, 0.6, True),           # v8: 0.33 (v7 0.42); the gaps and the lip ring do the rest
    "plastic": ((0.025, 0.025, 0.026), 0, 0.3, True),
    "headlamp": ((0.015, 0.015, 0.017), 0, 0.9, True),     # dark housing (exactly the lamp outline)
    "taillight": ((0.11, 0.004, 0.004), 0, 0.9, True),     # v8: smoked deep red (v7 0.22 = red paint: the lamps
                                                           # vanished on red cars, on the LOD1 above all)
    "plate": ((0.04, 0.04, 0.04), 0, 0.4, True),           # plate recess round the plate
    "sign": (tuple(float(c) for c in srgb_to_linear(PALETTE["taxi"][0])), 0, 0.8, True),
    # decals
    "line": ((0.45, 0.45, 0.45), 1, 0.85, False),          # panel lines: paint x 0.45
    "handle_line": ((0.55, 0.55, 0.55), 1, 0.85, False),
    "handle_shadow": ((0.30, 0.30, 0.30), 1, 0.85, False),
    "lamp_housing": ((0.012, 0.012, 0.014), 0, 0.9, False),
    "lamp_rim": ((0.16, 0.16, 0.17), 0, 0.8, False),       # v8: dark bezel round the projector (v7 0.45)
    "lamp_lens": ((0.42, 0.43, 0.45), 0, 0.9, False),      # v8: one bright spot at 0.42 (v7 0.80)
    "amber": ((0.85, 0.28, 0.0), 0, 0.9, False),
    "tail_smoke": ((0.07, 0.004, 0.004), 0, 0.9, False),
    "tail_band": ((0.70, 0.025, 0.02), 0, 0.9, False),
    "reverse": ((0.45, 0.45, 0.44), 0, 0.9, False),
    "chrome": ((0.60, 0.61, 0.63), 0, 0.8, False),
    "bars": ((0.075, 0.075, 0.078), 0, 0.3, False),
    "fog_ring": ((0.015, 0.015, 0.015), 0, 0.5, False),
    "fog_lens": ((0.45, 0.46, 0.48), 0, 0.9, False),
    "plate_white": ((0.78, 0.78, 0.76), 0, 0.5, False),
    "plate_blue": ((0.004, 0.02, 0.20), 0, 0.5, False),
    "plate_chars": ((0.10, 0.10, 0.10), 0, 0.5, False),
    "plate_halo": ((0.32, 0.32, 0.31), 0, 0.5, False),
    "spoke_gap": ((0.015, 0.015, 0.016), 0, 0.3, False),
    "rim_lip": ((0.03, 0.03, 0.032), 0, 0.4, False),       # v8: dark ring at the rim lip
    "hub": ((0.10, 0.10, 0.11), 0, 0.5, False),
    "sign_text": ((0.02, 0.02, 0.02), 0, 0.5, False),
    "sign_top": ((0.78, 0.74, 0.52), 0, 0.5, False),       # light top face of the taxi sign
    "reflector": ((0.25, 0.012, 0.012), 0, 0.8, False),
    # interior (seen through the glass only)
    "int_seat": ((0.30, 0.30, 0.31), 0, 0.3, False),
    "int_head": ((0.36, 0.36, 0.37), 0, 0.3, False),
    "int_dash": ((0.20, 0.20, 0.21), 0, 0.3, False),
    "int_dashtop": ((0.05, 0.05, 0.05), 0, 0.3, False),
    "int_dark": ((0.06, 0.06, 0.06), 0, 0.3, False),
    "int_shelf": ((0.14, 0.14, 0.14), 0, 0.3, False),
    "int_door": ((0.22, 0.22, 0.23), 0, 0.3, False),
    "int_wheel": ((0.03, 0.03, 0.03), 0, 0.3, False),
    "int_roof": ((0.45, 0.45, 0.44), 0, 0.3, False),
}
ADD = {"line_hi": (0.03, 0.03, 0.03)}     # added to the "other" pass: shows on dark paints, vanishes on light ones
SRC_MATS = {}


def src_material(name):
    if name in SRC_MATS:
        return SRC_MATS[name]
    mat = bpy.data.materials.new("src_" + name)
    mat.use_nodes = True
    t = mat.node_tree
    for nd in list(t.nodes):
        t.nodes.remove(nd)
    out = t.nodes.new("ShaderNodeOutputMaterial")
    em = t.nodes.new("ShaderNodeEmission")
    em.inputs["Strength"].default_value = 1.0
    if SRC_VALUES[name][3]:
        geo = t.nodes.new("ShaderNodeNewGeometry")
        dark = t.nodes.new("ShaderNodeEmission")
        dark.inputs["Color"].default_value = (0, 0, 0, 1)
        mix = t.nodes.new("ShaderNodeMixShader")
        t.links.new(geo.outputs["Backfacing"], mix.inputs[0])
        t.links.new(em.outputs[0], mix.inputs[1])
        t.links.new(dark.outputs[0], mix.inputs[2])
        t.links.new(mix.outputs[0], out.inputs["Surface"])
    else:
        t.links.new(em.outputs[0], out.inputs["Surface"])
    SRC_MATS[name] = (mat, em)
    return SRC_MATS[name]


def set_pass(kind):
    for name, (mat, em) in SRC_MATS.items():
        rgb, mask, smooth, _ = SRC_VALUES[name]
        # Passes are linear in the source values, so anti-aliased texels on edges stay consistent:
        # colour = paint * paintmul + other; smoothness = paint_smoothness * mask + othersmooth.
        v = {"paintmul": tuple(mask * c for c in rgb), "other": tuple((1 - mask) * c + d for c, d in zip(rgb, ADD.get(name, (0, 0, 0)))),
             "mask": (mask,) * 3, "othersmooth": ((1 - mask) * smooth,) * 3}[kind]
        em.inputs["Color"].default_value = (v[0], v[1], v[2], 1.0)


class MeshBuilder:
    """A bmesh whose faces carry source material names."""

    def __init__(self):
        self.bm = bmesh.new()
        self.names = []

    def mat(self, name):
        if name not in self.names:
            self.names.append(name)
        return self.names.index(name)

    def face(self, pts, name):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs)
        f.material_index = self.mat(name)
        return f

    def hexa(self, p8, name):
        """p8: 8 corners (x, s, z), index = 4 * i + 2 * j + k for x / s / z sides i, j, k."""
        vs = [self.bm.verts.new((x, s - L / 2, z)) for x, s, z in p8]
        c = sum((v.co for v in vs), Vector()) / 8
        for idx in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            f = self.bm.faces.new([vs[i] for i in idx])
            f.normal_update()
            if f.normal.dot(f.calc_center_median() - c) < 0:
                f.normal_flip()
            f.material_index = self.mat(name)

    def box(self, x0, x1, s0, s1, z0, z1, name):
        self.hexa([(x, s, z) for x in (x0, x1) for s in (s0, s1) for z in (z0, z1)], name)

    def object(self, name):
        me = bpy.data.meshes.new(name)
        for n in self.names:
            me.materials.append(src_material(n)[0])
        self.bm.to_mesh(me)
        self.bm.free()
        obj = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(obj)
        return obj


# ---- 2D helpers for decal shapes ----
def densify(pts, step, closed=False):
    out = []
    seq = pts + [pts[0]] if closed else pts
    for a, b in zip(seq, seq[1:]):
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        k = max(1, int(math.ceil(d / step)))
        out += [(a[0] + (b[0] - a[0]) * i / k, a[1] + (b[1] - a[1]) * i / k) for i in range(k)]
    if not closed:
        out.append(seq[-1])
    return out


def hull(pts):
    pts = sorted(set((round(p[0], 5), round(p[1], 5)) for p in pts))
    if len(pts) < 3:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, hi = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0:
            lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(hi) >= 2 and cross(hi[-2], hi[-1], p) <= 0:
            hi.pop()
        hi.append(p)
    return lo[:-1] + hi[:-1]


def centroid(poly):
    return (sum(p[0] for p in poly) / len(poly), sum(p[1] for p in poly) / len(poly))


def inset(poly, d):
    c = centroid(poly)
    out = []
    for p in poly:
        dx, dy = p[0] - c[0], p[1] - c[1]
        n = math.hypot(dx, dy)
        f = max(0.0, (n - d) / n) if n > 1e-9 else 0.0
        out.append((c[0] + dx * f, c[1] + dy * f))
    return out


def clip(poly, fn):
    """Keep the part of a polygon where fn(p) >= 0 (fn linear)."""
    out = []
    for i, a in enumerate(poly):
        b = poly[(i + 1) % len(poly)]
        fa, fb = fn(a), fn(b)
        if fa >= 0:
            out.append(a)
        if (fa >= 0) != (fb >= 0):
            t = fa / (fa - fb)
            out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return out


def box2(poly, u0, u1, v0, v1):
    for fn in (lambda p: p[0] - u0, lambda p: u1 - p[0], lambda p: p[1] - v0, lambda p: v1 - p[1]):
        if len(poly) < 3:
            return poly
        poly = clip(poly, fn)
    return poly


def rect(u0, u1, v0, v1):
    return [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]


def disc(cu, cv, r, n=16):
    return [(cu + r * math.cos(2 * math.pi * i / n), cv + r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def v_extent(poly, u):
    """Lowest and highest v where the vertical line at u crosses the polygon."""
    vs = []
    for i, a in enumerate(poly):
        b = poly[(i + 1) % len(poly)]
        if (a[0] - u) * (b[0] - u) <= 0 and a[0] != b[0]:
            vs.append(a[1] + (b[1] - a[1]) * (u - a[0]) / (b[0] - a[0]))
    return (min(vs), max(vs)) if vs else (None, None)


# Projection directions: 2D coordinates and where the ray starts. "x+" = the car's left side (+X), "x-" the right.
def ray_of(axis, a, b):
    if axis == "x+":
        return Vector((3.0, a - L / 2, b)), Vector((-1, 0, 0))
    if axis == "x-":
        return Vector((-3.0, a - L / 2, b)), Vector((1, 0, 0))
    if axis == "y-":
        return Vector((a, -5.0, b)), Vector((0, 1, 0))
    if axis == "y+":
        return Vector((a, 5.0, b)), Vector((0, -1, 0))
    return Vector((a, b - L / 2, 5.0)), Vector((0, 0, -1))      # "z+": (x, s) seen from above


class Decals(MeshBuilder):
    """Thin shapes laid on the body copy by ray casting along an axis, a few mm proud (layer x 2.5 mm)."""

    def __init__(self, bvh):
        super().__init__()
        self.bvh = bvh

    def place(self, axis, p, layer, ok):
        o, d = ray_of(axis, *p)
        loc, nrm, _, _ = self.bvh.ray_cast(o, d, 20.0)
        if loc is None or (ok and not ok(loc)):
            return None
        if nrm.dot(d) > 0:
            nrm = -nrm
        return loc + nrm * 0.0025 * layer

    def quads(self, rows, name, axis, layer, ok, closed=False):
        """rows: list of point lists (2D) of equal length; quads between consecutive rows."""
        pr = [[self.place(axis, p, layer, ok) for p in r] for r in rows]
        mi = self.mat(name)
        for r0, r1 in zip(pr, pr[1:]):
            n = len(r0)
            for i in range(n if closed else n - 1):
                j = (i + 1) % n
                q = [r0[i], r0[j], r1[j], r1[i]]
                if any(v is None for v in q):
                    continue
                vs = [self.bm.verts.new(v) for v in q]
                try:
                    f = self.bm.faces.new(vs)
                    f.material_index = mi
                except ValueError:
                    pass

    def fill(self, poly, name, axis, layer=1, ok=None, step=0.015):
        if len(poly) < 3:
            return
        poly = densify(poly, step, closed=True)
        c = centroid(poly)
        rows = [[(c[0] + (p[0] - c[0]) * f, c[1] + (p[1] - c[1]) * f) for p in poly] for f in (1.0, 0.75, 0.5, 0.25, 0.0)]
        self.quads(rows, name, axis, layer, ok, closed=True)

    def line(self, pts, w, axis, ok=None, closed=False):
        """Panel line: paint x 0.45, with a faint light edge on one side (reads on dark paints too)."""
        self.ribbon(pts, w, "line", axis, 2, ok, closed)
        self.ribbon(pts, 0.006, "line_hi", axis, 1, ok, closed, offset=w / 2 + 0.002)

    def ribbon(self, pts, w, name, axis, layer=1, ok=None, closed=False, step=0.015, offset=0.0):
        pts = densify(pts, step, closed)
        n = len(pts)
        left, right = [], []
        for i in range(n):
            a = pts[(i - 1) % n] if (closed or i > 0) else pts[i]
            b = pts[(i + 1) % n] if (closed or i < n - 1) else pts[i]
            tx, ty = b[0] - a[0], b[1] - a[1]
            tl = math.hypot(tx, ty) or 1.0
            nx, ny = -ty / tl, tx / tl
            c0, c1 = offset + w / 2, offset - w / 2
            left.append((pts[i][0] + nx * c0, pts[i][1] + ny * c0))
            right.append((pts[i][0] + nx * c1, pts[i][1] + ny * c1))
        self.quads([left, right], name, axis, layer, ok, closed=closed)


def part_hull(target, part, pred, proj):
    me = target.data
    pa = me.attributes["part"].data
    pts = []
    for p in me.polygons:
        if PARTS[pa[p.index].value] != part or not pred(p.center):
            continue
        for vi in p.vertices:
            pts.append(proj(me.vertices[vi].co))
    return hull(pts)


def build_decals(target, src_body):
    bm = bmesh.new()
    bm.from_mesh(src_body.data)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    D = Decals(bvh)
    W = 0.010                                     # panel line width
    for side, ax in ((1, "x+"), (-1, "x-")):
        # Door cuts: front door front edge, the shut line at the B-pillar, rear door rear edge round the arch, bottom.
        zs = lambda s: ZROCK(s) + 0.15
        D.line([(1.24, zs(1.24)), (1.22, ZBELT(1.22) - 0.006)], W, ax)
        D.line([(2.355, zs(2.355)), (2.355, ZBELT(2.355) - 0.006)], W, ax)
        r = 0.45
        a0 = math.acos((S_AXLE_R - S_RDOOR_END) / r)
        arc = [(S_AXLE_R - r * math.cos(a), WHEEL_Z + r * math.sin(a))
               for a in [a0 + (math.radians(3) - a0) * i / 8 for i in range(9)]]
        D.line([(S_RDOOR_END, ZBELT(S_RDOOR_END) - 0.006)] + arc, W, ax)
        s_end = arc[-1][0]
        D.line([(1.24 + 0.02 * k, zs(1.24 + 0.02 * k)) for k in range(int((s_end - 1.24) / 0.02) + 1)], W, ax)
        # Door handles: body colour with a dark outline and a shadow line under them.
        for s0 in (2.04, 2.98):
            zc = ZBELT(s0 + 0.07) - crease_drop(s0 + 0.07)
            D.ribbon(rect(s0, s0 + 0.14, zc - 0.045, zc - 0.018), 0.004, "handle_line", ax, closed=True)
            D.ribbon([(s0 + 0.005, zc - 0.051), (s0 + 0.135, zc - 0.051)], 0.007, "handle_shadow", ax)
        # Rims (v8): RIM_SPOKES spoke gaps covering ~47 % of the disc (inner arc +-22 deg at r 0.075, outer +-31 deg at
        # r 0.178), a dark ring at the rim lip (r 0.178-0.209: also hides the bake seam at the lip), a darker hub. All rotationally symmetric: the wheels spin.
        for sa in (S_AXLE_F, S_AXLE_R):
            ok = lambda p, sd=side: p.x * sd > TRACK / 2 - 0.05
            D.fill(disc(sa, WHEEL_Z, 0.055, 12), "hub", ax, 1, ok, step=0.02)
            # v9: the lip ring is a polygon on the mesh's own 18 sides, from just inside the dish edge to the lip
            # (v8 drew a circle across the 18-sided lip: a ragged, dashed ring).
            ang = [2 * math.pi * (i + 0.5) / WHEEL_SIDES for i in range(WHEEL_SIDES)]
            def ring(r, k=6):              # the polygon, each side cut in k (same count on both rings)
                pts = [(sa + r * math.cos(a), WHEEL_Z + r * math.sin(a)) for a in ang]
                return [lerp2(pts[i], pts[(i + 1) % len(pts)], j / k) for i in range(len(pts)) for j in range(k)]
            D.quads([ring(RIM_DISH_R - 0.004), ring(RIM_R + 0.0005)], "rim_lip", ax, 1, ok, closed=True)
            period = 360 / RIM_SPOKES
            for k in range(RIM_SPOKES):
                c = math.radians(90 + period * k + period / 2)
                inner = [(sa + 0.080 * math.cos(c + t), WHEEL_Z + 0.080 * math.sin(c + t))
                         for t in [math.radians(v) for v in (-22, -11, 0, 11, 22)]]
                outer = [(sa + 0.188 * math.cos(c + t), WHEEL_Z + 0.188 * math.sin(c + t))
                         for t in [math.radians(v) for v in (31, 15.5, 0, -15.5, -31)]]
                D.fill(inner + outer, "spoke_gap", ax, 1, ok, step=0.02)
    # Fuel flap on the right rear quarter (-X).
    D.line(rect(3.80, 3.93, 0.83, 0.94), 0.008, "x-", closed=True)
    # Bonnet outline: shut lines along the wings and across the cowl.
    xa = lambda s: HW(s) - BELT_IN - 0.09
    s_shut = S_COWL - 0.025
    for sd in (1, -1):
        D.line([(sd * (xa(0.50) + 0.02), 0.44)] + [(sd * xa(s), s) for s in (0.50, 0.70, 0.90, 1.05, s_shut)],
                 W, "z+", ok=lambda p: p.z > 0.85)
    # v9: the bonnet's rear shut line follows the plan curve of the windscreen base.
    D.line([(x, warp_s(x, s_shut)) for x in np.linspace(-xa(s_shut), xa(s_shut), 13)], W, "z+")
    # Boot lid: deck outline and its sides / lower edge on the rear face between the lamps.
    xd = lambda s: HW(s) - BELT_IN - 0.08
    sd0 = S_DECK + 0.035
    z_lid = REAR_END["fascia"][R_CREASE][1] + 0.006            # boot lid lower edge
    z_top = REAR_END["fascia"][R_SHTOP][1] + 0.07
    for sd in (1, -1):
        D.line([(sd * xd(sd0), sd0), (sd * xd(4.20), 4.20), (sd * 0.43, 4.43)], W, "z+",
                 ok=lambda p: p.z > 1.06)
        D.line([(sd * 0.41, z_lid), (sd * 0.41, z_top)], W, "y+", ok=lambda p: p.y > 1.9 and p.z < z_top - 0.005)
    D.line([(-xd(sd0), sd0), (xd(sd0), sd0)], W, "z+")
    D.line([(-0.41, z_lid), (0.41, z_lid)], W, "y+")
    # Headlamps (front, (x, z)): the lamp part is the dark smoked housing (one band with the grille); one projector spot
    # with a dark bezel in its inner half, a small amber marker near the outer end (under 10 % of the lamp).
    front = lambda p: p.y < -1.6
    H = part_hull(target, "headlamp", lambda c: c.x > 0 and c.y < -1.7, lambda v: (v.x, v.z))
    for sd in (1, -1):
        x0, x1 = min(u for u, _ in H), max(u for u, _ in H)
        u = x0 + (x1 - x0) * 0.42
        lo, hi = v_extent(H, u)
        if lo is not None:
            r = min(0.026, 0.28 * (hi - lo))
            D.fill(disc(sd * u, (lo + hi) / 2, r * 1.5), "lamp_rim", "y-", 2, front)
            D.fill(disc(sd * u, (lo + hi) / 2, r), "lamp_lens", "y-", 3, front)
        lo, hi = v_extent(H, x1 - 0.10)
        if lo is not None:                        # a small sliver at the bottom of the outer end
            am = inset(box2(H, x1 - 0.13, x1 - 0.07, -9, lo + 0.35 * (hi - lo)), 0.006)
            D.fill([(sd * u, v) for u, v in am], "amber", "y-", 2, front)
    # Tail lamps (rear, (x, z)): dark red smoked edge, red body, a brighter band, a white reverse segment inboard.
    rear = lambda p: p.y > 1.6
    T = part_hull(target, "taillight", lambda c: c.x > 0 and c.y > 1.84, lambda v: (v.x, v.z))
    if T:
        t0 = min(u for u, _ in T)
        z0, z1 = min(v for _, v in T), max(v for _, v in T)
        for sd in (1, -1):
            body = inset(T, 0.014)
            # Smoked edge ribbon; points under the overhanging deck lip would land on the lip, so they are skipped.
            D.ribbon([(sd * u, v) for u, v in inset(T, 0.009)], 0.012, "tail_smoke", "y+", 1,
                     lambda p, z1=z1: p.y > 1.6 and p.z < z1 - 0.025, closed=True)
            zb = z0 + 0.62 * (z1 - z0)
            band = box2(body, t0 + 0.10, 9, zb - 0.028, zb + 0.028)
            D.fill([(sd * u, v) for u, v in band], "tail_band", "y+", 2, rear)
            rev = box2(inset(body, 0.012), t0 + 0.02, t0 + 0.11, z0 + 0.10 * (z1 - z0), zb - 0.04)
            D.fill([(sd * u, v) for u, v in rev], "reverse", "y+", 2, rear)
    # Grille (the middle of the dark band): two faint bars, no chrome. Lower intake: bars, and at its ends black fog lamp
    # bezels (over the bars) with a lens.
    G = part_hull(target, "plastic", lambda c: c.y < -1.95 and c.z > 0.62 and abs(c.x) < 0.5, lambda v: (v.x, v.z))
    if G:
        gz0, gz1 = min(v for _, v in G), max(v for _, v in G)
        gi = inset(G, 0.02)
        for f in (0.36, 0.64):
            gz = gz0 + (gz1 - gz0) * f
            D.fill(box2(gi, -9, 9, gz - 0.006, gz + 0.006), "bars", "y-", 1, front, step=0.03)
    I = part_hull(target, "plastic", lambda c: c.y < -1.9 and 0.28 < c.z < 0.52 and abs(c.x) < 0.62, lambda v: (v.x, v.z))
    if I:
        iz0, iz1 = min(v for _, v in I), max(v for _, v in I)
        ii = inset(I, 0.018)
        z = iz0 + 0.022
        while z + 0.012 < iz1 - 0.016:
            D.fill(box2(ii, -9, 9, z, z + 0.012), "bars", "y-", 1, front, step=0.03)
            z += 0.032
        ix = max(u for u, _ in I)
        for sd in (1, -1):
            D.fill(disc(sd * (ix - 0.095), (iz0 + iz1) / 2, 0.050), "fog_ring", "y-", 2, front)
            D.fill(disc(sd * (ix - 0.095), (iz0 + iz1) / 2, 0.030), "fog_lens", "y-", 3, front)
    # Plates: white, a blue EU strip on the viewer's left, characters as a dark bar (no readable text).
    D.fill(rect(-0.26, 0.26, 0.518, 0.628), "plate_white", "y-", 1, front, step=0.03)   # on the bumper face (v8)
    D.fill(rect(-0.26, -0.222, 0.518, 0.628), "plate_blue", "y-", 2, front)
    D.fill(rect(-0.20, 0.235, 0.549, 0.597), "plate_halo", "y-", 2, front, step=0.03)
    D.fill(rect(-0.19, 0.225, 0.557, 0.589), "plate_chars", "y-", 3, front, step=0.03)
    P = part_hull(target, "plate", lambda c: c.y > 1.9, lambda v: (v.x, v.z))
    px0, px1 = min(u for u, _ in P), max(u for u, _ in P)
    pz0, pz1 = min(v for _, v in P), max(v for _, v in P)
    e = 0.012                                     # dark recess edge, even all round
    D.fill(rect(px0 + e, px1 - e, pz0 + e, pz1 - e), "plate_white", "y+", 1, rear, step=0.03)
    D.fill(rect(px1 - e - 0.04, px1 - e, pz0 + e, pz1 - e), "plate_blue", "y+", 2, rear)
    pzc = (pz0 + pz1) / 2
    D.fill(rect(-0.21, 0.19, pzc - 0.023, pzc + 0.023), "plate_halo", "y+", 2, rear, step=0.03)
    D.fill(rect(-0.20, 0.18, pzc - 0.015, pzc + 0.015), "plate_chars", "y+", 3, rear, step=0.03)
    # Rear reflectors on the black lower band.
    for sd in (1, -1):
        D.fill(rect(min(sd * 0.42, sd * 0.54), max(sd * 0.42, sd * 0.54), 0.372, 0.396), "reflector", "y+", 1, rear,
               step=0.02)
    # Taxi sign: a light top face with a dark outline (the read from the plank), text bar front and back.
    sign = lambda p: p.z > 1.47
    top = lambda p: p.z > 1.60
    D.fill(rect(-0.22, 0.22, 2.68, 2.78), "sign_text", "z+", 1, top, step=0.02)
    D.fill(rect(-0.198, 0.198, 2.70, 2.76), "sign_top", "z+", 2, top, step=0.02)
    D.fill(rect(-0.17, 0.17, 1.515, 1.565), "sign_text", "y-", 1, sign, step=0.03)
    D.fill(rect(-0.17, 0.17, 1.515, 1.565), "sign_text", "y+", 1, sign, step=0.03)
    return D.object("src_decals")


def build_interior():
    I = MeshBuilder()
    # v9: the dashboard moves forward with the cowl (0.10 m).
    I.box(-0.72, 0.72, 1.25, 3.95, 0.25, 0.30, "int_dark")              # floor
    I.box(-0.72, 0.72, 1.23, 1.65, 0.70, 0.95, "int_dash")              # dashboard
    I.box(-0.70, 0.70, 1.20, 1.52, 0.95, 0.985, "int_dashtop")          # dark top band under the windscreen
    I.box(-0.10, 0.10, 1.65, 2.55, 0.30, 0.62, "int_dark")              # centre console
    for sd in (1, -1):
        I.box(sd * 0.70, sd * 0.74, 1.30, 3.70, 0.30, 1.03, "int_door")   # door trims
        c = sd * 0.37
        I.box(c - 0.25, c + 0.25, 2.15, 2.62, 0.30, 0.58, "int_seat")     # front seat cushion
        I.hexa([(c - 0.25, 2.58, 0.55), (c - 0.25, 2.68, 1.15), (c - 0.25, 2.70, 0.55), (c - 0.25, 2.80, 1.15),
                (c + 0.25, 2.58, 0.55), (c + 0.25, 2.68, 1.15), (c + 0.25, 2.70, 0.55), (c + 0.25, 2.80, 1.15)],
               "int_seat")                                                 # backrest, leaning back
        I.box(c - 0.13, c + 0.13, 2.70, 2.80, 1.18, 1.34, "int_head")     # headrest
        I.box(c - 0.12, c + 0.12, 3.52, 3.62, 1.06, 1.20, "int_head")     # rear headrests
    I.box(-0.66, 0.66, 3.00, 3.42, 0.30, 0.60, "int_seat")                # rear bench
    I.hexa([(-0.66, 3.38, 0.58), (-0.66, 3.50, 1.06), (-0.66, 3.50, 0.58), (-0.66, 3.62, 1.06),
            (0.66, 3.38, 0.58), (0.66, 3.50, 1.06), (0.66, 3.50, 0.58), (0.66, 3.62, 1.06)], "int_seat")
    I.box(-0.70, 0.70, 3.60, 3.97, 1.07, 1.10, "int_shelf")               # parcel shelf (v9: the belt is higher)
    I.box(-0.40, 0.40, 2.25, 3.05, 1.37, 1.39, "int_roof")                # headliner, inside the (more crowned) roof
    # Steering wheel on the left (+X; Turkey drives on the right), facing the driver.
    mi = I.mat("int_wheel")
    cx, cs, cz, R, r = 0.37, 1.78, 1.00, 0.185, 0.018
    tilt = math.radians(-64)
    rows = []
    for i in range(16):
        a = 2 * math.pi * i / 16
        ring = []
        for j in range(6):
            b = 2 * math.pi * j / 6
            p = Vector(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
            p.rotate(mathutils.Euler((tilt, 0, 0)))
            ring.append(I.bm.verts.new((cx + p.x, cs - L / 2 + p.y, cz + p.z)))
        rows.append(ring)
    for i in range(16):
        for j in range(6):
            f = I.bm.faces.new([rows[i][j], rows[(i + 1) % 16][j], rows[(i + 1) % 16][(j + 1) % 6],
                                rows[i][(j + 1) % 6]])
            f.material_index = mi
    bmesh.ops.recalc_face_normals(I.bm, faces=I.bm.faces)
    return I.object("src_interior")


def build_src_body(target, keep_glass):
    """A copy of the near mesh. Without its glass, rays through the glass reach the interior (cabin pass)."""
    me = target.data.copy()
    me.name = "src_body_glass" if keep_glass else "src_body"
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    if not keep_glass:
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if PARTS[f[part]] == "glass"], context="FACES")
    names = sorted({PARTS[f[part]] for f in bm.faces})
    for f in bm.faces:
        f.material_index = names.index(PARTS[f[part]])
    me.materials.clear()                   # slots first: to_mesh clamps indices to the existing slots
    for n in names:
        me.materials.append(src_material(n)[0])
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(me.name, me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def bake_maps(target):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    world = bpy.data.worlds.new("BakeWorld")
    scene.world = world
    world.light_settings.distance = 0.8               # AO distance
    # Ground plane: occludes the lower body and the wheel wells in the AO pass.
    gm = bpy.data.meshes.new("ground")
    gm.from_pydata([(-10, -10, 0), (10, -10, 0), (10, 10, 0), (-10, 10, 0)], [], [(0, 1, 2, 3)])
    ground = bpy.data.objects.new("ground", gm)
    scene.collection.objects.link(ground)
    # Target materials: body, glass, wheels; all carry the bake image node. Passes baked on the mesh itself switch what
    # their emission shows: the flags (R glass, G wheel), the shading normal (n x 0.5 + 0.5) or the object position
    # (p / 6 + 0.5); the reflection term, glass and grime in composite() are computed from those.
    images = {k: bpy.data.images.new("bake_" + k, BAKE, BAKE, alpha=True, float_buffer=True)
              for k in ("paintmul", "other", "mask", "othersmooth", "interior", "glass", "ao", "normal", "pos")}
    for img in images.values():
        img.colorspace_settings.name = "Non-Color"
    tmats, tex_nodes, self_links = [], [], []
    for name, flag in (("Sedan_v9", (0.0, 0.0, 0.0)), ("Sedan_v9_glassflag", (1.0, 0.0, 0.0)),
                       ("Sedan_v9_wheelflag", (0.0, 1.0, 0.0))):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        t = m.node_tree
        for nd in list(t.nodes):
            t.nodes.remove(nd)
        out = t.nodes.new("ShaderNodeOutputMaterial")
        em = t.nodes.new("ShaderNodeEmission")
        em.inputs["Strength"].default_value = 1.0
        t.links.new(em.outputs[0], out.inputs["Surface"])
        rgb = t.nodes.new("ShaderNodeRGB")
        rgb.outputs[0].default_value = (flag[0], flag[1], flag[2], 1)
        geo = t.nodes.new("ShaderNodeNewGeometry")
        nmap = t.nodes.new("ShaderNodeVectorMath")
        nmap.operation = "MULTIPLY_ADD"
        t.links.new(geo.outputs["Normal"], nmap.inputs[0])
        nmap.inputs[1].default_value = (0.5, 0.5, 0.5)
        nmap.inputs[2].default_value = (0.5, 0.5, 0.5)
        tc = t.nodes.new("ShaderNodeTexCoord")
        pmap = t.nodes.new("ShaderNodeVectorMath")
        pmap.operation = "MULTIPLY_ADD"
        t.links.new(tc.outputs["Object"], pmap.inputs[0])
        pmap.inputs[1].default_value = (1 / 6, 1 / 6, 1 / 6)
        pmap.inputs[2].default_value = (0.5, 0.5, 0.5)
        self_links.append((t, em, {"glass": rgb.outputs[0], "normal": nmap.outputs["Vector"],
                                   "pos": pmap.outputs["Vector"]}))
        tn = t.nodes.new("ShaderNodeTexImage")
        t.nodes.active = tn
        tmats.append(m)
        tex_nodes.append(tn)
    me = target.data
    me.materials.clear()
    for m in tmats:
        me.materials.append(m)
    pa = me.attributes["part"].data
    ga = me.attributes["grp"].data
    for p in me.polygons:
        p.material_index = (1 if PARTS[pa[p.index].value] == "glass"
                            else 2 if GROUPS[ga[p.index].value] == "wheels" else 0)

    body_glass = build_src_body(target, True)
    body_open = build_src_body(target, False)
    decals = build_decals(target, body_glass)
    cabin = build_interior()
    src = [body_glass, body_open, decals, cabin]
    surface, through = [body_glass, decals], [body_open, cabin]

    def run(kind, s2a, ray=0.03):
        """s2a: the source objects, or None to bake the mesh itself (glass flag, AO).
        Surface passes use short rays (cage 10 mm + 20 mm): a texel can only see its own surface or a decal on it,
        never a neighbouring part or the cabin. The cabin pass looks through the open glass with long rays."""
        for tn in tex_nodes:
            tn.image = images[kind]
        if kind in ("glass", "normal", "pos"):
            for t, em, outs in self_links:
                t.links.new(outs[kind], em.inputs["Color"])
        for o in src:
            o.hide_render = not (s2a and o in s2a)
        bpy.ops.object.select_all(action="DESELECT")
        if s2a:
            for o in s2a:
                o.select_set(True)
        target.select_set(True)
        bpy.context.view_layer.objects.active = target
        if kind == "ao":
            scene.cycles.samples = 128
            bpy.ops.object.bake(type="AO", margin=16, margin_type="EXTEND", use_clear=True)
        else:
            scene.cycles.samples = 8
            bpy.ops.object.bake(type="EMIT", use_selected_to_active=bool(s2a), cage_extrusion=0.01,
                                max_ray_distance=ray, margin=16, margin_type="EXTEND", use_clear=True)
        a = np.empty(BAKE * BAKE * 4, dtype=np.float32)
        images[kind].pixels.foreach_get(a)
        return a.reshape(BAKE, BAKE, 4)

    maps = {}
    for kind in ("paintmul", "other", "mask", "othersmooth"):
        set_pass(kind)
        maps[kind] = run(kind, surface)
    set_pass("other")
    maps["interior"] = run("interior", through, ray=1.6)
    maps["glass"] = run("glass", None)
    maps["normal"] = run("normal", None)
    maps["pos"] = run("pos", None)
    maps["ao_taxi"] = run("ao", None)
    # AO without the roof sign (all other colours): bake onto a copy of the mesh without it, same UVs.
    me2 = me.copy()
    bm = bmesh.new()
    bm.from_mesh(me2)
    part = bm.faces.layers.int.get("part")
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if PARTS[f[part]] == "sign"], context="FACES")
    bm.to_mesh(me2)
    bm.free()
    nosign = bpy.data.objects.new("nosign", me2)
    scene.collection.objects.link(nosign)
    nosign.modifiers.new("wn", "WEIGHTED_NORMAL").keep_sharp = True
    target.hide_render = True
    target_full, target = target, nosign
    maps["ao"] = run("ao", None)
    target = target_full
    target.hide_render = False
    nosign.hide_render = True
    for o in src + [ground]:
        o.hide_render = True
        o.hide_set(True)
    # Back to one material for export.
    me.materials.clear()
    for p in me.polygons:
        p.material_index = 0
    return maps


# ---- Composite: light response baked into the albedo (v8) ----
INTERIOR_GAIN = 0.6                       # cabin seen through the glass (v7: 0.30)
# Reflection strength per paint. The gap doc's 0.10 for black turned the black roof charcoal in the headset view
# (stage 1); 0.06 keeps it black with a readable shape.
# v9: half of v8's R on paint and glass. Unity's vehicle shader now adds its own sky cubemap with Fresnel
# (WAH_VEHICLE_REFLECTION: paint F0 0.05, glass 0.10, grazing caps 0.25 / 0.5, lerp(colour, env, k)); the full baked
# term would stack with it.
PAINT_R = {"white": 0.015, "silver": 0.025, "black": 0.03, "blue": 0.035, "red": 0.025, "taxi": 0.02}
GLASS_R_RAKED, GLASS_R_SIDE = 0.07, 0.025  # reflection of the windscreen / rear window and of the side glass
GLASS_T_RAKED, GLASS_T_SIDE = 0.35, 0.12  # share of the cabin seen through them
HORIZON_NZ = 0.12                         # normal z of the surfaces that mirror the horizon, seen from 15-60 deg above
ENV_LOW, ENV_HORIZON, ENV_ZENITH = 0.05, 0.28, 0.62   # street, horizon (buildings), overcast zenith; linear
FRIT_W = 0.065                            # black frit band in plan (70 mm on the raked glass)
COWL_W = 0.10                             # black cowl strip at the windscreen base, in plan (0.11 m on the glass)
DUST = np.array((0.14, 0.125, 0.10), dtype=np.float32)   # warm grey street dust, linear
FRIT = 0.018                              # black frit / cowl, linear


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def env(nz):
    """Overcast street seen in a surface whose normal has this z (viewer above, 15-60 degrees down): dark street and
    building bases below the horizon, the sky above it rising to the zenith."""
    sky = ENV_HORIZON + (ENV_ZENITH - ENV_HORIZON) * smoothstep(HORIZON_NZ, 0.95, nz)
    return ENV_LOW + (sky - ENV_LOW) * smoothstep(HORIZON_NZ - 0.035, HORIZON_NZ + 0.035, nz)


def edge_table(s0, s1, n=64):
    """Half-width of the glass edge (roof edge row) along the windscreen or rear window, for np.interp."""
    ss = np.linspace(s0 + 1e-4, s1 - 1e-4, n)
    return ss, np.array([section(float(v))[R_ROOF_EDGE][0] for v in ss])


def radial_mean(values, keep, keys):
    """Mean of `values` (H x W x C) over texels with the same key (only where keep), written back there."""
    out = values.copy()
    k = keys[keep]
    uniq, inv = np.unique(k, return_inverse=True)
    cnt = np.bincount(inv).astype(np.float32)
    for c in range(values.shape[-1]):
        v = values[..., c][keep]
        out[..., c][keep] = (np.bincount(inv, weights=v) / cnt)[inv]
    return out


def composite(maps, colour):
    pm, other = maps["paintmul"][..., :3], maps["other"][..., :3]
    mask = np.clip(maps["mask"][..., :1], 0, 1)
    glass = np.clip(maps["glass"][..., :1], 0, 1)
    wheel = np.clip(maps["glass"][..., 1:2], 0, 1)
    ao = np.clip(maps["ao_taxi" if colour == "taxi" else "ao"][..., :1], 0, 1)
    n = maps["normal"][..., :3] * 2 - 1
    n = n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)
    nz = n[..., 2:3]
    pos = (maps["pos"][..., :3] - 0.5) * 6
    x, y, z = pos[..., 0:1], pos[..., 1:2], pos[..., 2:3]
    s = y + L / 2
    ax = np.abs(x)
    # Wheels turn: their texels keep only what depends on the radius. AO (baked with the ground and the arch over the
    # wheel) is averaged round the axle per (axle, side, depth, radius) bin; no sky term, no grime.
    ya = np.where(np.abs(y - (S_AXLE_F - L / 2)) < np.abs(y - (S_AXLE_R - L / 2)), S_AXLE_F - L / 2, S_AXLE_R - L / 2)
    r_ax = np.hypot(y - ya, z - WHEEL_Z)
    on_wheel = wheel[..., 0] > 0.5
    keys = ((((ya[..., 0] > 0).astype(np.int64) * 2 + (x[..., 0] > 0)) * 200 + np.clip(ax[..., 0] / 0.004, 0, 199).astype(np.int64))
            * 200 + np.clip(r_ax[..., 0] / 0.003, 0, 199).astype(np.int64))
    ao = radial_mean(ao, on_wheel, keys)
    aof = 0.15 + 0.85 * ao
    paint = srgb_to_linear(PALETTE[colour][0])
    col = paint * pm + other
    E = env(nz)
    body = (1 - glass) * (1 - wheel)                    # not glass, not wheel
    # Paint: normal term (horizon line at the shoulder crease, dark paints get shape) plus a position term along the
    # centreline of the roof, bonnet and deck (seen most from above; the roof is too flat for the normal term).
    R = PAINT_R[colour]
    up = smoothstep(0.6, 0.85, nz)
    ss = np.linspace(0, L, 200)
    hw = np.array([XROOF(v) if S_SCREEN <= v <= S_RTOP else HW(v) - BELT_IN - 0.04 for v in ss])
    u2 = np.clip(ax / np.interp(s, ss, hw), 0, 1) ** 2
    refl = R * E + R * 0.30 * (1 - u2) * up
    col = col * (1 - 0.12 * u2 * up * mask * body) + mask * body * refl
    # Glossy non-paint parts (lamp lenses) catch a little of the sky too; matte plastic does not.
    gloss = np.clip((maps["othersmooth"][..., :1] - 0.5) / 0.4, 0, 1)
    col = col + (1 - mask) * body * gloss * 0.05 * E
    col = np.where(mask > 0.5, np.minimum(col, 0.85), col)
    # Grime: the lower body and the arch surrounds mix towards dust; the top stays almost clean.
    arch = smoothstep(ARCH_R + 0.22, ARCH_R + 0.03, r_ax) * (ax > 0.5)
    wd = (0.13 * smoothstep(0.62, 0.22, z) + 0.10 * arch * smoothstep(0.80, 0.30, z) + 0.035 * up) * body
    col = col * (1 - wd) + DUST * wd
    # Glass: raked windscreen / rear window lighter (sky, graded towards the roof header), side glass dark (street).
    cab = maps["interior"][..., :3]
    # v9: the side glass leans in to n.z ~0.57 (more tumblehome), the raked glass ~0.9 or more.
    raked = smoothstep(0.70, 0.82, nz)
    front = s < 2.7
    t = np.where(front, (s - S_COWL) / (S_SCREEN - S_COWL), (S_DECK - s) / (S_DECK - S_RTOP))
    t = np.clip(t, 0, 1)
    tint = np.array(GLASS_TINT, dtype=np.float32)
    g_raked = GLASS_T_RAKED * INTERIOR_GAIN * cab + tint + GLASS_R_RAKED * E * (0.75 + 0.5 * t)
    g_side = GLASS_T_SIDE * INTERIOR_GAIN * cab + 0.8 * tint + GLASS_R_SIDE * E
    gcol = raked * g_raked + (1 - raked) * g_side
    # Frit band round the raked glass and the cowl strip at the windscreen base: inside distance d (plan, metres).
    ws, we = edge_table(S_COWL, S_SCREEN)
    rs, re = edge_table(S_RTOP, S_DECK)
    cowl_bow(0.0)                                       # sets COWL_XE
    s_base = S_COWL - COWL_BOW * (1 - np.clip(ax / COWL_XE, 0, 1) ** 2)   # v9: the curved windscreen base
    d_ws = np.minimum.reduce([s - s_base - COWL_W, S_SCREEN - FRIT_W - s, np.interp(s, ws, we) - FRIT_W - ax])
    d_rw = np.minimum.reduce([s - S_RTOP - FRIT_W, S_DECK - FRIT_W - s, np.interp(s, rs, re) - FRIT_W - ax])
    frit = np.clip(0.5 - np.where(front, d_ws, d_rw) / 0.012, 0, 1) * raked
    gcol = gcol * (1 - frit) + FRIT * frit
    col = (1 - glass) * col + glass * gcol
    col = col * aof
    ps = PAINT_SMOOTH.get(colour, 0.85)
    alpha = mask * ps + maps["othersmooth"][..., :1]
    alpha = alpha * (1 - 1.5 * wd)
    alpha = (1 - glass) * alpha + glass * (0.92 * (1 - frit) + 0.6 * frit)
    lin = np.concatenate([col, np.clip(alpha, 0, 1)], axis=-1)
    lin = lin.reshape(TEX, 2, TEX, 2, 4).mean(axis=(1, 3))        # 2x2 box filter: anti-aliased edges
    if colour in ("white", "black"):
        # Check against the gap doc's targets (albedo, linear, AO included): raked glass 0.10-0.16, side glass 0.04-0.05.
        g2 = glass[..., 0] > 0.99
        rk = g2 & (raked[..., 0] > 0.99) & (frit[..., 0] < 0.01)
        sd = g2 & (raked[..., 0] < 0.01)
        ws_m = rk & front[..., 0]
        lum = col.mean(axis=-1)

        def pct(m):
            return np.percentile(lum[m], [10, 50, 90]).round(3) if m.any() else "none"
        print(f"[v9] {colour} glass (linear): windscreen p10/50/90 {pct(ws_m)}, rear window {pct(rk & ~front[..., 0])}, "
              f"side {pct(sd)}")
    rgba = np.concatenate([linear_to_srgb(lin[..., :3]), lin[..., 3:]], axis=-1).astype(np.float32)
    name = f"Sedan_v9_{colour}"
    img = bpy.data.images.new(name, TEX, TEX, alpha=True)
    img.pixels.foreach_set(rgba.ravel())
    path = os.path.join(OUT, name + ".png")
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return path, img


def export_variant(base, colour, img):
    me = base.data.copy()
    if colour != "taxi":
        bm = bmesh.new()
        bm.from_mesh(me)
        part = bm.faces.layers.int.get("part")
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if PARTS[f[part]] == "sign"], context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(me)
        bm.free()
    mat = bpy.data.materials.new(f"Sedan_v9_{colour}")
    mat.use_nodes = True
    b = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    tn = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tn.image = img
    mat.node_tree.links.new(tn.outputs["Color"], b.inputs["Base Color"])
    me.materials.clear()
    me.materials.append(mat)
    for name in [a.name for a in me.attributes if a.name in ("part", "proj", "dens", "grp")]:
        me.attributes.remove(me.attributes[name])
    obj = bpy.data.objects.new(f"Sedan_v9_{colour}", me)
    bpy.context.scene.collection.objects.link(obj)
    for m in base.modifiers:
        if m.type == "WEIGHTED_NORMAL":
            wn = obj.modifiers.new(m.name, "WEIGHTED_NORMAL")
            wn.mode, wn.weight, wn.keep_sharp = m.mode, m.weight, m.keep_sharp
    path = os.path.join(OUT, obj.name + ".fbx")
    tris = write_fbx(obj, path)
    return obj, path, tris


# ---- LOD1: a far version on the near UV layout and texture (near and far share one material per colour) ----
# Geometry: a coarse rebuild of the same loft (a few of its stations and rows, arches cut by a 10-sided boolean),
# 10-sided wheels and decimated mirrors. UVs: the near atlas is a set of islands, each one projection (planar on an
# axis, or a strip round an axle) at one density, moved by the packer, so per island the packed UV is an exact affine
# function of the unpacked coordinates (fitted by least squares). A LOD face takes the island under most of it (found
# on the near surface) and that island's map; a face spread over several islands gets one flat, typical texel.
LOD_TRIS = 600
LOD_WHEEL_SIDES = 8          # v9: 8 (v8 10): the triangles go to the tail lamp column
LOD_MIRROR_TRIS = 6
LOD_TREAD_SIN = -0.5        # tread quads only round the bottom of the tyre: the rest is in the arch or faces away


class NearIslands:
    def __init__(self, me, select=None):
        bm = bmesh.new()
        bm.from_mesh(me)
        uvl = bm.loops.layers.uv.active
        part = bm.faces.layers.int.get("part")
        proj = bm.faces.layers.int.get("proj")
        dens = bm.faces.layers.float.get("dens")
        grp = bm.faces.layers.int.get("grp")
        faces = [f for f in bm.faces if select is None or select(PARTS[f[part]], GROUPS[f[grp]])]
        parent = {f.index: f.index for f in faces}

        def find(i):
            while parent[i] != i:
                parent[i] = parent[parent[i]]
                i = parent[i]
            return i
        for f in faces:
            for e in f.edges:
                if len(e.link_faces) != 2:
                    continue
                g = e.link_faces[0] if e.link_faces[1] == f else e.link_faces[1]
                if g.index not in parent or (f[proj], round(f[dens], 4)) != (g[proj], round(g[dens], 4)):
                    continue
                same = True
                for v in e.verts:
                    uf = next(lp[uvl].uv for lp in f.loops if lp.vert == v)
                    ug = next(lp[uvl].uv for lp in g.loops if lp.vert == v)
                    same &= (uf - ug).length < 1e-6
                if same:
                    parent[find(f.index)] = find(g.index)
        groups = {}
        for f in faces:
            groups.setdefault(find(f.index), []).append(f)
        self.islands, self.face_island, self.face_part, self.island_area = [], {}, {}, []
        self.n_own = self.n_vote = 0
        self.pmap = None                    # part per atlas texel (part_map), set by build_lod
        worst = 0.0
        for fs in groups.values():
            self.island_area.append(sum(f.calc_area() for f in fs))
            code, k = fs[0][proj], fs[0][dens]
            P, Q = [], []
            for f in fs:
                for lp, pc in zip(f.loops, pre_coords([lp.vert.co for lp in f.loops], code, k)):
                    P.append((pc[0], pc[1], 1.0))
                    Q.append(tuple(lp[uvl].uv))
            A = np.linalg.lstsq(np.array(P), np.array(Q), rcond=None)[0]
            worst = max(worst, float(np.abs(np.array(P) @ A - np.array(Q)).max()))
            for f in fs:
                self.face_island[f.index] = len(self.islands)
                self.face_part[f.index] = PARTS[f[part]]
            self.islands.append((code, k, A))
        self.fit_error_texels = worst * TEX
        # Triangles (the near mesh is triangulated) for the nearest-surface queries.
        self.index, verts, polys, self.tris = [], [], [], []
        for f in faces:
            polys.append(list(range(len(verts), len(verts) + len(f.verts))))
            verts += [v.co.copy() for v in f.verts]
            self.index.append(f.index)
            self.tris.append(([lp.vert.co.copy() for lp in f.loops], [lp[uvl].uv.copy() for lp in f.loops]))
        self.bvh = BVHTree.FromPolygons(verts, polys)
        bm.free()

    def texel_part_ok(self, uv, part):
        """The atlas texel at uv (within 2 texels) belongs to `part`."""
        px, py = int(uv[0] * TEX), int((1 - uv[1]) * TEX)
        win = self.pmap[max(0, py - 2):py + 3, max(0, px - 2):px + 3]
        return bool((win == PARTS.index(part)).any())

    def nearest(self, p):
        """(island, part, near UV) of the near surface point closest to p."""
        q, _, i, _ = self.bvh.find_nearest(p)
        co, uv = self.tris[i]
        w = mathutils.interpolate.poly_3d_calc(co, q)
        fi = self.index[i]
        return self.face_island[fi], self.face_part[fi], sum((u * t for u, t in zip(uv, w)), Vector((0.0, 0.0)))

    def face_uv(self, cos, colour=None, part=None, hint=None):
        """UVs for a LOD face. The island under most of the face gives the map; if that map puts too many points of
        the face on other texels than the near surface there (the face spans several islands), the face gets one flat
        texel instead: the most typical of its texels (medoid of `colour`), so a bumper reads as paint, not as the
        plate or the intake that happen to lie under it."""
        c = sum(cos, Vector()) / len(cos)
        n = len(cos)
        samples = [c] + [c.lerp(q, t) for q in cos for t in (0.3, 0.6, 0.9)] +                   [c.lerp(cos[i].lerp(cos[(i + 1) % n], 0.5), t) for i in range(n) for t in (0.5, 0.9)]
        hits = [self.nearest(p) for p in samples]
        votes = {}
        for isl, _, _ in hits:
            votes[isl] = votes.get(isl, 0) + 1
        isl = max(votes, key=votes.get)
        # v9: a LOD face whose near faces were projected on its own plane maps onto that island, whatever the votes
        # (the largest island with its code; chord sag would make the nearest-point test fail on curved panels).
        own = [i for i, (cd, _, _) in enumerate(self.islands) if hint is not None and cd == hint]
        if own:
            isl = max(own, key=lambda i: (votes.get(i, 0), self.island_area[i]))
            code, k, A = self.islands[isl]
            pre = pre_coords(list(cos) + samples, code, k)
            mapped = [Vector(tuple(np.array((u, v, 1.0)) @ A)) for u, v in pre]
            # Unless too much of the face lands on other parts' texels (a LOD face reaching over a near face of
            # another part, e.g. the headlamp's tail on the wing top; tested against the LOD face's own part): then the
            # vote / flat texel below is cleaner.
            ok = sum(self.texel_part_ok(m, part or h[1]) for m, h in zip(mapped[n:], hits))
            if self.pmap is None or ok >= 0.85 * len(samples):
                self.n_own += 1
                return mapped[:n]
        self.n_vote += 1
        code, k, A = self.islands[isl]
        pre = pre_coords(list(cos) + samples, code, k)
        mapped = [Vector(tuple(np.array((u, v, 1.0)) @ A)) for u, v in pre]
        good = sum((m - h[2]).length * TEX <= 3 for m, h in zip(mapped[n:], hits))
        if good >= LOD_MAJORITY * len(samples) or colour is None:
            return mapped[:n]
        # v8: among the hits on the face's own part (a lamp face shows lamp, not the paint beside it; v7 lost the tail
        # lamps on the LOD this way), else among all.
        cand = [i for i, h in enumerate(hits) if part is not None and h[1] == part] or list(range(len(hits)))
        cols = [colour(hits[i][2]) for i in cand]
        best = cand[min(range(len(cand)), key=lambda i: sum(float(np.abs(cols[i] - q).sum()) for q in cols))]
        return [hits[best][2].copy() for _ in cos]


# Coarse loft: the near loft's own sections at a few stations and rows, so the outlines that carry the look from afar
# (glass, pillars, belt, shoulder crease, rocker, the nose and tail plan) stay where the near mesh has them.
# Row slots: on the nose the side runs bumper bottom, intake, bumper face, lamp bottom (crease), lamp top (shoulder
# top), bonnet edge, so the headlamp faces follow the near lamp outline; elsewhere the extra slots repeat a row (welded away).
LOD_ROWS_NOSE = [R_FLOOR, R_ROCKER, R_SILL, R_LOWER, R_UPPER, R_CREASE, R_SHTOP, R_BELT, R_GLASS_TOP, R_ROOF_EDGE,
                 R_TOP]                    # v8: sill -> lower is the intake, crease -> shoulder top the lamp band
LOD_ROWS_TAIL = [R_FLOOR, R_ROCKER, R_CONCAVE, R_UPPER, R_CREASE, R_SHTOP, R_BELT, R_BELT, R_GLASS_TOP, R_ROOF_EDGE,
                 R_TOP]                    # v8: rocker -> concave is the black lower band, crease -> belt the lamps
LOD_ROWS = [R_FLOOR, R_ROCKER, R_ROCKER, R_ROCKER, R_CREASE, R_CREASE, R_BELT, R_BELT, R_GLASS_TOP, R_ROOF_EDGE, R_TOP]
LOD_FRONT_STEPS = [("c", 52), ("c", 90), ("f", 0.30), ("f", 0.60), ("f", 1.0)]   # near END_STEPS subset (v9: 5)
LOD_END_STEPS = [("c", 45), ("f", 0.15), ("f", 0.45), ("f", 1.0)]   # v9: f 0.15 = the tail lamps' inner edge
# (3.10, 2.91): the roof's density zone over the C-pillars starts at 2.91, so a roof face never straddles it.
LOD_MID = [(FRONT_END["base"], FRONT_END["base"]), (S_COWL, S_COWL), (S_SCREEN, S_SCREEN), (S_B0, S_B0), (S_B1, S_B1),
           (3.10, 2.91), (S_QUARTER_END, 3.02), (3.82, S_RTOP), (S_DECK, S_DECK), (REAR_END["base"], REAR_END["base"])]
LOD_ARCH_SEGS = 10
LOD_ARCH_R = ARCH_R + 0.03    # the near arch lip's outer edge: the side under the lip is dark in the texture
LOD_MAJORITY = 0.8           # share of a face's sample points its island map must place on their near texels
LOD_FLAT = 6.0               # degrees: coplanar faces of one part are merged


def build_lod_shell(part_at):
    cols = [(end_points(FRONT_END, st), LOD_ROWS_NOSE) for st in reversed(LOD_FRONT_STEPS)]
    cols += [(mid_points(sl, su), LOD_ROWS) for sl, su in LOD_MID]
    cols += [(end_points(REAR_END, st), LOD_ROWS_TAIL) for st in LOD_END_STEPS]
    bm = bmesh.new()
    grid = []
    for pts, rows in cols:
        half = [pts[r] for r in rows]
        ring = [(x, s - L / 2, z) for x, s, z in half] + [(-x, s - L / 2, z) for x, s, z in reversed(half[1:-1])]
        grid.append([bm.verts.new(p) for p in ring])
    n = len(grid[0])
    for k in range(len(grid) - 1):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new([grid[k][i], grid[k][j], grid[k + 1][j], grid[k + 1][i]])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bad = [f for f in bm.faces if f.calc_area() < 1e-9]
    if bad:
        bmesh.ops.delete(bm, geom=bad, context="FACES")
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = mesh_object(bm, "lod_shell", ["paint"])
    cut_arches(obj, LOD_ARCH_SEGS, LOD_ARCH_R)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()
    # The floor (facing the ground) is never seen.
    floor = [f for f in bm.faces if f.normal.z < -0.5 and f.calc_center_median().z < 0.3]
    bmesh.ops.delete(bm, geom=floor, context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # The boolean leaves its cut faces finely split: merge coplanar pieces back and drop straight-line vertices.
    # Faces take the part of the near surface under their centre; coplanar pieces of one part are merged (straight-
    # line vertices dropped), so the budget goes to curvature and outlines.
    for f in bm.faces:
        f.material_index = PARTS.index(part_at(f.calc_center_median()))
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(LOD_FLAT), verts=bm.verts, edges=bm.edges,
                             delimit={"MATERIAL"})
    # Quads stay whole (mapped as one, so a lamp band is not split into lamp and paint triangles); the n-gons
    # round the arches are concave and are triangulated first.
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method="BEAUTY",
                          ngon_method="BEAUTY")
    me = bpy.data.meshes.new("lod_shell")
    bm.to_mesh(me)
    bm.free()
    bpy.data.objects.remove(obj)
    return me


def decimate_mesh(me, tris):
    """Collapse-decimate a mesh to at most `tris` triangles (the most it can keep within that)."""
    obj = bpy.data.objects.new("dec_tmp", me)
    bpy.context.scene.collection.objects.link(obj)
    dec = obj.modifiers.new("dec", "DECIMATE")
    dec.use_collapse_triangulate = True
    best, lo, hi = None, 0.0, 1.0
    for _ in range(16):                     # bisect the ratio for the largest result within the budget
        dec.ratio = (lo + hi) / 2
        res = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        n = sum(len(p.vertices) - 2 for p in res.polygons)
        if n <= tris and (best is None or n > best[1]):
            if best is not None:
                bpy.data.meshes.remove(best[0])
            best = (res, n)
        else:
            bpy.data.meshes.remove(res)
        if n == tris:
            break
        lo, hi = (dec.ratio, hi) if n < tris else (lo, dec.ratio)
    bpy.data.objects.remove(obj)
    return best[0] if best else None


def sub_mesh(me, pred):
    """Copy of the faces of `me` whose (part, group) satisfy pred, attributes kept."""
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    grp = bm.faces.layers.int.get("grp")
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not pred(PARTS[f[part]], GROUPS[f[grp]])], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)   # wheel edges were split for the bake
    out = bpy.data.meshes.new("sub")
    bm.to_mesh(out)
    bm.free()
    return out


def lod_wheel(bm, centre, side, NI):
    """10-sided wheel: flat rim disc, sidewall ring and the tread round the bottom (the rest is in the arch)."""
    cx, cy, cz = centre
    xo = cx + side * TYRE_W / 2
    n = LOD_WHEEL_SIDES
    ang = [2 * math.pi * (i + 0.5) / n for i in range(n)]

    def ring(r, depth):
        return [Vector((xo - side * depth, cy + r * math.cos(a), max(0.0, cz + r * math.sin(a)))) for a in ang]
    rim, outer, inner = ring(RIM_R, 0.010), ring(TYRE_R, 0.030), ring(TYRE_R, TYRE_W - 0.030)
    faces = [(rim, "rim", Vector((side, 0, 0)))]
    for i in range(n):
        j = (i + 1) % n
        mid = 0.5 * (ang[i] + ang[j]) if j else 0.5 * (ang[i] + ang[j] + 2 * math.pi)
        radial = Vector((0, math.cos(mid), math.sin(mid)))
        faces.append(([rim[i], rim[j], outer[j], outer[i]], "sidewall", radial + Vector((side * 0.6, 0, 0))))
        if math.sin(mid) < LOD_TREAD_SIN:
            faces.append(([outer[i], outer[j], inner[j], inner[i]], "tyre", radial))
    uvl = bm.loops.layers.uv.active
    for pts, part, facing in faces:
        f = bm.faces.new([bm.verts.new(p) for p in pts])
        f.normal_update()
        if f.normal.dot(facing) < 0:
            f.normal_flip()
        cos = [lp.vert.co for lp in f.loops]
        for lp, u in zip(f.loops, NI[part].face_uv(cos)):
            lp[uvl].uv = u


def build_lod(base, lbody, textures=()):
    """Body: the coarse loft; mirrors: the near mirrors decimated; wheels: rebuilt with 10 sides. Every face is
    mapped onto the near islands (textures: near variants for picking flat texels). Returns the LOD mesh without the
    sign, and the sign mesh (copied with its UVs) for the taxi."""
    me = base.data
    NI_body = NearIslands(me, lambda p, g: g == "body" and p != "sign")
    NI_mirror = NearIslands(me, lambda p, g: g == "mirrors")
    NI = {p: NearIslands(me, lambda q, g, p=p: q == p and g == "wheels") for p in ("tyre", "sidewall", "rim")}
    print(f"[v9] LOD: {len(NI_body.islands)} body islands, affine fit error {NI_body.fit_error_texels:.3f} texels")
    NI_body.pmap = part_map(me)
    sign = sub_mesh(me, lambda p, g: p == "sign")
    n_sign = len(sign.polygons)
    wheel_tris = 0
    for i in range(LOD_WHEEL_SIDES):
        mid = 2 * math.pi * (i + 1) / LOD_WHEEL_SIDES
        wheel_tris += 2 + (2 if math.sin(mid) < LOD_TREAD_SIN else 0)
    wheel_tris = 4 * (wheel_tris + LOD_WHEEL_SIDES - 2)
    body_tris = LOD_TRIS - n_sign - wheel_tris - 2 * LOD_MIRROR_TRIS

    n_body = sum(len(p.vertices) - 2 for p in lbody.polygons)
    print(f"[v9] LOD: coarse loft {n_body} triangles (budget {body_tris})")
    if n_body > body_tris:
        raise RuntimeError(f"LOD body over budget: {n_body} > {body_tris}")
    mirrors = sub_mesh(me, lambda p, g: g == "mirrors")
    lmir = decimate_mesh(mirrors, 2 * LOD_MIRROR_TRIS)

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    # Texel colour on every given variant (white and black tell paint, plate, plastic and lamps apart).
    def colour(uv):
        out = []
        for t in textures:
            h, w = t.shape[:2]
            out.append(t[min(h - 1, max(0, int(uv.y * h))), min(w - 1, max(0, int(uv.x * w))), :3])
        return np.concatenate(out)
    for src_me, ni in ((lbody, NI_body), (lmir, NI_mirror)):
        for poly in src_me.polygons:
            cos = [src_me.vertices[i].co.copy() for i in poly.vertices]
            f = bm.faces.new([bm.verts.new(c) for c in cos])
            part = PARTS[poly.material_index] if src_me is lbody else None
            hint = LOD_HINT[poly.index] if src_me is lbody else None
            for lp, u in zip(f.loops, ni.face_uv(cos, colour if textures else None, part, hint)):
                lp[uvl].uv = u
    for s_axle in (S_AXLE_F, S_AXLE_R):
        for side in (-1, 1):
            lod_wheel(bm, (side * TRACK / 2, s_axle - L / 2, WHEEL_Z), side, NI)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.normal_update()
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0.0) < math.radians(40)
    lme = bpy.data.meshes.new("Sedan_v9_LOD1")
    bm.to_mesh(lme)
    bm.free()
    print(f"[v9] LOD: {NI_body.n_own} body faces mapped on their own island, {NI_body.n_vote} by vote")
    lod_texture_check(lme, NI_body, me)
    return lme, sign


def part_map(me):
    """Part index per atlas texel of the near mesh (255 = between islands), TEX x TEX, row 0 at v = 1."""
    out = np.full((TEX, TEX), 255, dtype=np.uint8)
    uvl = me.uv_layers.active.data
    pa = me.attributes["part"].data
    for poly in me.polygons:
        pts = [(uvl[li].uv.x * TEX, (1 - uvl[li].uv.y) * TEX) for li in poly.loop_indices]
        for i in range(1, len(pts) - 1):            # fan of triangles, texel centres inside each
            (x0, y0), (x1, y1), (x2, y2) = pts[0], pts[i], pts[i + 1]
            d = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
            if abs(d) < 1e-12:
                continue
            xa, xb = int(max(0, math.floor(min(x0, x1, x2)))), int(min(TEX - 1, math.ceil(max(x0, x1, x2))))
            ya, yb = int(max(0, math.floor(min(y0, y1, y2)))), int(min(TEX - 1, math.ceil(max(y0, y1, y2))))
            gx, gy = np.meshgrid(np.arange(xa, xb + 1) + 0.5, np.arange(ya, yb + 1) + 0.5)
            l0 = ((y1 - y2) * (gx - x2) + (x2 - x1) * (gy - y2)) / d
            l1 = ((y2 - y0) * (gx - x2) + (x0 - x2) * (gy - y2)) / d
            inside = (l0 >= 0) & (l1 >= 0) & (l0 + l1 <= 1)
            out[ya:yb + 1, xa:xb + 1][inside] = pa[poly.index].value
    return out


def lod_texture_check(lme, NI, near_me=None):
    """Texels a LOD body face shows vs the near surface under it. (1) v8 metric: share of the body area whose UV lands
    more than 3 texels from where the near mesh has it. (2) v9 metric: share of the area whose texel (within 2 texels)
    belongs to another part than the near surface under that point ("off part"), or to no island ("gutter", filled by
    the bake's edge extension with the colour of the nearest island)."""
    pmap = part_map(near_me) if near_me is not None else None
    off = gut = 0.0
    by_part2 = {}
    bad = total = 0.0
    uvl = lme.uv_layers.active.data
    by_part = {}
    for poly in lme.polygons:
        cos = [lme.vertices[i].co for i in poly.vertices]
        uvs = [uvl[li].uv for li in poly.loop_indices]
        c = sum(cos, Vector()) / 3
        if (c.y - (S_AXLE_F - L / 2)) ** 2 + (c.z - WHEEL_Z) ** 2 < TYRE_R ** 2 and abs(c.x) > 0.7:
            continue                                   # wheels
        if (c.y - (S_AXLE_R - L / 2)) ** 2 + (c.z - WHEEL_Z) ** 2 < TYRE_R ** 2 and abs(c.x) > 0.7:
            continue
        area = poly.area / 10
        for a, b in ((1, 1), (4, 1), (1, 4), (2, 2), (6, 2), (2, 6), (3, 3), (5, 3), (3, 5), (8, 1)):
            w = (a / 10, b / 10, 1 - a / 10 - b / 10)
            p = cos[0] * w[0] + cos[1] * w[1] + cos[2] * w[2]
            u = uvs[0] * w[0] + uvs[1] * w[1] + uvs[2] * w[2]
            _, part, un = NI.nearest(p)
            miss = (Vector(u) - un).length * TEX > 3
            bad += area * miss
            total += area
            if pmap is not None:
                px, py = int(u[0] * TEX), int((1 - u[1]) * TEX)
                win = pmap[max(0, py - 2):py + 3, max(0, px - 2):px + 3]
                if not (win == PARTS.index(part)).any():
                    g = bool((win == 255).all())
                    gut += area * g
                    off += area * (not g)
                    t2 = by_part2.setdefault(part, [0.0, 0.0])
                    t2[0] += area * (not g)
                t2 = by_part2.setdefault(part, [0.0, 0.0])
                t2[1] += area
            t = by_part.setdefault(part, [0.0, 0.0])
            t[0] += area * miss
            t[1] += area
    worst = ", ".join(f"{p} {100 * b / a:.0f}%" for p, (b, a) in sorted(by_part.items(), key=lambda x: -x[1][0])[:6])
    print(f"[v9] LOD texture check: {100 * bad / total:.1f}% of the body area off its near texels ({worst})")
    if pmap is not None:
        w2 = ", ".join(f"{p} {100 * b / a:.0f}%" for p, (b, a) in sorted(by_part2.items(), key=lambda x: -x[1][0])[:6])
        print(f"[v9] LOD part check: {100 * off / total:.1f}% of the body area shows another part's texels, "
              f"{100 * gut / total:.1f}% falls between islands ({w2})")


def export_lod(lme, sign, colour, mat):
    me = lme.copy()
    if colour == "taxi":
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.from_mesh(sign)
        bm.to_mesh(me)
        bm.free()
    me.materials.clear()
    me.materials.append(mat)
    for p in me.polygons:
        p.material_index = 0
    for name in [a.name for a in me.attributes if a.name in ("part", "proj", "dens", "grp")]:
        me.attributes.remove(me.attributes[name])
    obj = bpy.data.objects.new(f"Sedan_v9_{colour}_LOD1", me)
    bpy.context.scene.collection.objects.link(obj)
    wn = obj.modifiers.new("WeightedNormals", "WEIGHTED_NORMAL")
    wn.mode, wn.weight, wn.keep_sharp = "FACE_AREA_WITH_ANGLE", 50, True
    folder = os.path.join(OUT, "LOD1")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, f"Sedan_v9_{colour}.fbx")
    tris = write_fbx(obj, path)
    return path, tris


# ---- v9: geometry-only preview (no bake): flat palette colours per part, seconds instead of minutes ----
NEAR_TRIS = 4000             # hard cap (taxi + 12 for the sign); the whole site has ~3.6k triangles of headroom
GEO_PALETTE = {"paint": "red", "glass": "glass", "trim": "trim", "underside": "underside", "tyre": "tyre",
               "sidewall": "sidewall", "rim": "rim", "plastic": "plastic", "floor": "underside",
               "headlamp": "headlamp", "taillight": "taillight", "plate": "plate", "sign": "taxi"}


def part_lookup(me, select):
    """p -> part name of the nearest face of `me` (faces whose (part, group) satisfy select)."""
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    grp = bm.faces.layers.int.get("grp")
    faces = [f for f in bm.faces if select(PARTS[f[part]], GROUPS[f[grp]])]
    verts, polys, names = [], [], []
    for f in faces:
        polys.append(list(range(len(verts), len(verts) + len(f.verts))))
        verts += [v.co.copy() for v in f.verts]
        names.append(PARTS[f[part]])
    bm.free()
    bvh = BVHTree.FromPolygons(verts, polys)
    return lambda p: names[bvh.find_nearest(p)[2]]


class PaletteUV:
    def __init__(self, part):
        self.uv = Vector(cell_uv(GEO_PALETTE[part]))

    def face_uv(self, cos, *args):
        return [self.uv.copy() for _ in cos]


def geo_preview(body):
    folder = os.path.join(OUT, "geo")
    os.makedirs(folder, exist_ok=True)
    pal = os.path.join(folder, "palette.png")
    write_palette(pal)
    me = body.data.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    part = bm.faces.layers.int.get("part")
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if PARTS[f[part]] == "sign"], context="FACES")
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        c = Vector(cell_uv(GEO_PALETTE[PARTS[f[part]]]))
        for lp in f.loops:
            lp[uv].uv = c
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new("Sedan_v9_geo", me)
    bpy.context.scene.collection.objects.link(obj)
    for m in body.modifiers:
        if m.type == "WEIGHTED_NORMAL":
            wn = obj.modifiers.new(m.name, "WEIGHTED_NORMAL")
            wn.mode, wn.weight, wn.keep_sharp = m.mode, m.weight, m.keep_sharp
    tris = write_fbx(obj, os.path.join(folder, "Sedan_v9_geo.fbx"))
    print(f"[v9] geo near: {tris} triangles (cap {NEAR_TRIS})")
    # LOD shell with the same part lookup as the real LOD.
    part_at = part_lookup(body.data, lambda p, g: g == "body" and p != "sign")
    lbody = build_lod_shell(part_at)
    mirrors = sub_mesh(body.data, lambda p, g: g == "mirrors")
    lmir = decimate_mesh(mirrors, 2 * LOD_MIRROR_TRIS)
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    for src_me, fixed in ((lbody, None), (lmir, "paint")):
        for poly in src_me.polygons:
            f = bm.faces.new([bm.verts.new(src_me.vertices[i].co.copy()) for i in poly.vertices])
            c = Vector(cell_uv(GEO_PALETTE[fixed or PARTS[poly.material_index]]))
            for lp in f.loops:
                lp[uvl].uv = c
    NI = {p: PaletteUV(p) for p in ("tyre", "sidewall", "rim")}
    for s_axle in (S_AXLE_F, S_AXLE_R):
        for side in (-1, 1):
            lod_wheel(bm, (side * TRACK / 2, s_axle - L / 2, WHEEL_Z), side, NI)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    lme = bpy.data.meshes.new("Sedan_v9_geo_LOD1")
    bm.to_mesh(lme)
    bm.free()
    lobj = bpy.data.objects.new("Sedan_v9_geo_LOD1", lme)
    bpy.context.scene.collection.objects.link(lobj)
    ltris = write_fbx(lobj, os.path.join(folder, "Sedan_v9_geo_LOD1.fbx"))
    print(f"[v9] geo LOD1: {ltris} triangles (cap {LOD_TRIS}); body shell {sum(len(p.vertices) - 2 for p in lbody.polygons)}")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bm, sharp = build_body()
    body = mesh_object(bm, "Sedan_v9", PARTS)
    if not NO_ARCHES:
        cut_arches(body)
    counts = finish(body, sharp)
    report(body, counts, sum(len(p.vertices) - 2 for p in body.data.polygons))
    if "--geo-only" in ARGS:
        geo_preview(body)
        return
    # v9: the LOD1 body shell first; the near atlas islands follow its faces (see LOD_CODE).
    lbody = build_lod_shell(part_lookup(body.data, lambda p, g: g == "body" and p != "sign"))
    atlas_uv(body, lbody)
    cache = os.path.join(OUT, "cache")
    if "--use-cache" in ARGS:
        maps = {f[:-4]: np.load(os.path.join(cache, f)).astype(np.float32) for f in os.listdir(cache) if f.endswith(".npy")}
        body.data.materials.clear()
        print(f"[v9] bake passes loaded from {cache}: {sorted(maps)}")
    else:
        maps = bake_maps(body)
    if "--cache-maps" in ARGS:
        os.makedirs(cache, exist_ok=True)
        for k, a in maps.items():
            np.save(os.path.join(cache, k + ".npy"), a.astype(np.float16))
    if "--debug-maps" in ARGS:
        for k, a in maps.items():
            img = bpy.data.images.new("dbg_" + k, a.shape[1], a.shape[0], alpha=True)
            img.pixels.foreach_set(np.concatenate([linear_to_srgb(a[..., :3]), np.ones_like(a[..., :1])], -1).ravel())
            img.filepath_raw = os.path.join(OUT, "debug_" + k + ".png")
            img.file_format = "PNG"
            img.save()
    if "--debug-maps" in ARGS:
        # UV triangles with their parts, for an overlap check outside Blender.
        import json
        me = body.data
        uvl = me.uv_layers.active.data
        pa = me.attributes["part"].data
        tris = []
        for poly in me.polygons:
            uvs = [tuple(uvl[li].uv) for li in poly.loop_indices]
            for i in range(1, len(uvs) - 1):
                tris.append([PARTS[pa[poly.index].value], uvs[0], uvs[i], uvs[i + 1]])
        with open(os.path.join(OUT, "debug_uv.json"), "w") as fh:
            json.dump(tris, fh)
    images = {colour: composite(maps, colour) for colour in COLOURS}
    textures = []
    for colour in ("white", "black"):
        img = images[colour][1]
        textures.append(np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4))
    lme, sign = build_lod(body, lbody, textures)
    exported = []
    for colour in COLOURS:
        png, img = images[colour]
        obj, path, tris = export_variant(body, colour, img)
        exported.append((obj, path, tris, png))
        print(f"[v9] wrote {path} ({tris} triangles) and {png}")
        # The wheeled version for moving cars: body plus one mesh per axle (vehicle_wheels.py, wheel contract there).
        # Written under the Unity asset name (Assets/Models/Vehicles/Wheeled/Sedan_<colour>.fbx, Taxi_taxi.fbx).
        asset = "Taxi_taxi" if colour == "taxi" else f"Sedan_{colour}"
        rec = vehicle_wheels.split_file(path, os.path.join(OUT, "Wheeled"), asset, spokes=RIM_SPOKES)
        print(f"[v9] wheeled {asset}: {len(rec['axles']) if rec else 0} axles, "
              f"round-trip mismatch {rec.get('roundTripMismatch') if rec else 'n/a'}")
        lpath, ltris = export_lod(lme, sign, colour, obj.data.materials[0])
        print(f"[v9] wrote {lpath} ({ltris} triangles)")
        if ltris > LOD_TRIS:
            raise RuntimeError(f"LOD1 over budget: {lpath} {ltris} > {LOD_TRIS}")
    for obj, path, tris, png in exported:
        cap = NEAR_TRIS + (12 if "taxi" in path else 0)
        if tris > cap:
            raise RuntimeError(f"near mesh over budget: {path} {tris} > {cap}")
    # Check that custom normals and UVs survive the FBX round trip.
    for obj, path, tris, png in (exported[0], exported[-1]):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=path)
        for o in [o for o in bpy.data.objects if o not in before and o.type == "MESH"]:
            print(f"[v9] re-import {os.path.basename(path)}: has_custom_normals={o.data.has_custom_normals}, "
                  f"uv layers={len(o.data.uv_layers)}, tris={sum(len(p.vertices) - 2 for p in o.data.polygons)}")

main()
