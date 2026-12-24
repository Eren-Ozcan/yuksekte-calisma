# After writing the bed, run prop_pillow.py (the trainee's pillow stands behind his back).
# Builds the trainee's partner for the bedroom wake-up (DESIGN 6.4, 14 `wake`): a woman of about 35 in loungewear,
# sitting up in her half of the bed with her legs stretched out under the duvet (v3), turned to the trainee and
# looking at his lower face and chest (v2: not his eyes). One static, posed mesh; it stays in place until the end of the film, so it can be lit like the
# rest of the room. Preview only: the FBX goes to a staging folder, not into Assets.
# Run: blender -b --factory-startup --python Tools/Blender/partner_mpfb.py -- <project root> [--stage all|build,preview,compare]
# Output (v2, 2026-12-23): Logs/blender/wife/v2/staging/Partner_SittingOnBed.fbx, PartnerAtlas.png, Partner.json,
# partner_build.blend; previews Logs/blender/wife/v2/*.png. The v1 output (Logs/blender/wife/*.png and staging/) is kept;
# --stage compare renders v1 and v2 side by side (wife_legs_before_after.png).
#
# v2 (user review of the v1 preview, 2026-12-23): slimmer legs (MakeHuman thigh, knee and calf girth targets) and
# trousers pulled in towards the skin in the rest pose so they no longer balloon; the legs are solved against the real
# bed surface (hip to toe, the mesh itself, not the bone line), so they lie on the thrown-back duvet instead of in it,
# and what little is left under the surface is pressed flat onto it; the seat moved a little away from the roll; the
# gaze is lowered from his eyes to his chin and upper chest; the near arm bends at the elbow, the far elbow no longer
# wings out.
#
# v3 (user review of the v2 preview, 2026-12-23, "the legs are still bad; put them under the duvet"): her legs lie
# straight under the duvet. The duvet is not part of her: the script builds a bed variant, Bed_Double_Partner, with
# bedroom_kit.py's own code (same mesh family, same BedroomPalette cell, so no seam or colour jump with the rest of the
# duvet), without the thrown-back corner, its head edge pulled down to her lap (rising beside her right hip), and a soft
# hump raised over her posed legs. What lies under it is cut from her mesh; the sweater's hem is 14 cm longer and the
# trouser strip left between hem and duvet takes the sweater's texels; the hands rest on the duvet. Output in
# Logs/blender/wife/v3/ (staging: Partner_SittingOnBed.fbx, Bed_Double_Partner.fbx, PartnerAtlas.png, Partner.json);
# --stage compare renders v2 and v3 side by side (wife_v2_v3.png). In Unity Bed_Double_Partner replaces the Bed_Double
# kit piece at the same transform with the same material, and she goes under it at local 0.
#
# v4 (lead review of v3, 2026-12-23): she sits more upright, leaning a little back (RECLINE), shoulders let down and
# back, the torso turned less (TORSO_TURN) and the head the rest of the way; the left hand rests in her lap close to
# her body and the right on the duvet over her right hip, each elbow at about 95-100 degrees with the upper arm hanging
# along her side (the hand's place is solved for that reach). The duvet's lap edge on her half is a thinner (4.5 cm),
# rounded hem with a fold line, and the duvet is tucked over her right hip and flank (no bare sweater hip down to the
# sheet). Anything of her left inside the duvet's shell is lifted onto it; skin poking through the sweater at her waist
# and trouser faces above the sheet take the sweater's texels. Output in Logs/blender/wife/v4/; --stage compare
# renders v3 and v4 side by side (wife_v3_v4.png).
#
# Made like people_mpfb.py (whose helpers are copied here, that script runs its main() on import): a MakeHuman body from
# MPFB (CC0 assets) with clothes, hair, eyes and eyebrows, posed with the game-engine rig, frozen into one static mesh
# with one material. Unlike the street people (seen from 10 m and more) she is seen from about 0.9 m, so she keeps more
# triangles (about 9k), her own 2048 atlas gives the skin a 1024 cell, and the eyebrows are kept: their card's empty
# texels take the skin colour, so the opaque material shows soft brows, not a dark band.
#
# Frame: she is built in the Bed_Double model's own Blender frame (+X her half, +Y the headboard, origin on the floor at
# the middle of the bed's footprint), exported with the kit's axis settings. In Unity she goes under the Bed's transform
# at local position 0, rotation 0: her seat, her hands and her gaze then match the bed and the trainee's head.
import json
import math
import os
import random
import sys

import addon_utils
import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ROOT = ARGS[0] if ARGS and not ARGS[0].startswith("--") else os.getcwd()
STAGE = ARGS[ARGS.index("--stage") + 1] if "--stage" in ARGS else "all"
STAGES = ("build", "preview", "compare") if STAGE == "all" else tuple(STAGE.split(","))
OUT = os.path.join(ROOT, "Logs", "blender", "wife", "v4")
STAGING = os.path.join(OUT, "staging")
V1_STAGING = os.path.join(ROOT, "Logs", "blender", "wife", "staging")   # the v1 build
V2_STAGING = os.path.join(ROOT, "Logs", "blender", "wife", "v2", "staging")   # the v2 build
V3_STAGING = os.path.join(ROOT, "Logs", "blender", "wife", "v3", "staging")   # the v3 build, for the before/after
BED_NAME = "Bed_Double_Partner"     # v3: the bed with the duvet over her legs (replaces Bed_Double in the bedroom)
BEDROOM = os.path.join(ROOT, "Assets", "Models", "Bedroom")
PROPS = os.path.join(ROOT, "Assets", "Models", "Props")
os.makedirs(STAGING, exist_ok=True)

NAME = "Partner_SittingOnBed"
BLEND = os.path.join(STAGING, "partner_build.blend")
ATLAS_PATH = os.path.join(STAGING, "PartnerAtlas.png")
TRI_TARGET = 8600

# ---------------------------------------------------------------- the layout, in the bed's Blender frame
# From SiteGreyboxBuilder.BuildBedroom: the trainee's head sits 0.15 m in front of the pillow top (TraineePillow, bed
# local Unity (0.40, 0.682, -0.73)) at the mattress top (0.55) + bedHeadAboveMattress (0.75). Unity x = -Blender x,
# Unity z = -Blender y.
EYE = Vector((-0.40, 0.58, 1.30))
MATTRESS_TOP = 0.55
# Today's voice point (FilmAudio.PlaceVoice LeftOfBed: bedSpot + (-1, 0.65, 0.2)), for the report.
VOICE_TODAY = Vector((0.60, 0.38, 1.20))
# Her pelvis on the bed plan, and the point on the trainee she turns her hips to (his chest); her head turns on to his
# eyes. Her legs fold to her left (towards the foot of the bed), over the duvet's thrown-back roll.
# v2: the seat moved 7 cm further from the roll (v1 (0.54, 0.25) put her near thigh 14 cm into the roll's flank). The
# bare sheet on her half is the triangle x + y > 0.55 (the roll's crest runs along x + y = 0.47 at 0.70-0.73 m).
# v3 (user, 2026-12-23: "the legs still look bad, put them under the duvet"): she sits up in bed like the trainee,
# a little in front of her pillow (it starts at y 0.50), hips turned 15 degrees towards the middle of the bed.
PELVIS_XY = Vector((0.40, 0.38))
LEG_DIR = Vector((-0.26, -0.97)).normalized()
HIPS_FACE = PELVIS_XY + LEG_DIR
KNEE_LIFT_V3 = 0.075               # knee centre over the mattress, legs stretched
KNEE_RAISE = 0.03                  # the right knee a little raised (a relaxed sit)
TORSO_TURN = 0.14                  # share of the remaining turn to the trainee taken by each of the three spine bones
EDGE_GAP = 0.02                    # the duvet's lap edge this far in front of her belly
SWEATER_LONGER = 0.14              # v3: the sweater's hem this much lower (covers the waistband when she sits)
SWEATER_BAND = 0.22                # over this band above the hem
WAISTBAND_ABOVE = 0.02             # trouser faces above this height over the seat and not under the duvet: sweater texels
HUMP_TOP = 0.14                    # the duvet is shaped by her below this height over the seat (thighs, not hips)
CUT_BACK = 0.06                    # her mesh is cut where it lies under the duvet this far behind the lap edge
DUVET_CLEAR = 0.02                 # air between her and the underside of the duvet
DUVET_SLOPE = 0.55                 # how steeply the duvet falls off her legs to the mattress (rise over run)
DUVET_GRID = 0.07                  # duvet grid on her half (the kit's is 0.09)
WAIST_NOTCH = "right"              # the edge rises past her right hip only (a notch round both read as a wall)
EDGE_SIDE = 0.47                   # the duvet's head edge beside her hips (the kit's is 0.44; her pillow starts at 0.50)
NOTCH_GAP = -0.01                   # the notch round her waist is this much wider than her waist each side
NOTCH_TUCK = 0.0                   # v4: the duvet comes this far over her right hip (tucked round it, not beside it)
TUCK_TOP = 0.24                    # v4: and up her right flank to this height over the seat
NOTCH_SOFT = 0.07                  # how wide the notch's sides rise
RECLINE = (-5.0, -4.0, -2.0)          # v4: degrees back per spine bone (v3: -2, -2, 0, read as hunched forward)
HAND_L_LATERAL, HAND_L_REACH = -0.07, 0.76    # v4: left hand in her lap, close to her body (elbow about 100 degrees)
HAND_R_LATERAL, HAND_R_REACH = 0.17, 0.80    # v4: right hand on her right thigh beside the hip
HAND_EDGE_IN = 0.0                 # v4: the wrist at least this far in front of the duvet's lap edge
HEM_HALF = 0.0225                  # v4: half thickness of the duvet at her lap edge (4.5 cm; the kit's shell is 6 cm)
HEM_FOLD = 0.007                   # v4: the folded-over hem's step on top, a few cm in from the edge
HAND_R_OUT, HAND_R_FWD = 0.13, 0.25   # right hand on the duvet on her right thigh, towards the trainee
HAND_L_FWD, HAND_L_OUT = 0.27, -0.03  # left hand on her lap, on her left thigh
SEAT_SINK = 0.01                    # how far her weight presses into the mattress (pressed flat onto it at the end)
# Gaze (v2): the head aims at a point this far below the trainee's eye (his chin and upper chest), not at his eyes:
# the rig has no eye bones, so the face's aim is the gaze. 12 s of a level eye-lock read as a stare.
GAZE_DROP = 0.25
HAND_ON_PILLOW = (0.63, 0.64)       # bed plan point for her right hand (top of her pillow, beside her)
# Legs (v2): MakeHuman girth targets for slimmer thighs, knees and calves (the body itself stays as approved).
LEG_TARGETS = {"measure-thigh-circ-decr": 0.5, "measure-knee-circ-decr": 0.45, "measure-calf-circ-decr": 0.4}
# Trousers pulled in towards the skin in the rest pose: the wool pants stood 2-3 cm off the leg (up to 5 cm at the shin).
TIGHT_KEEP = 0.008     # gap kept to the skin
TIGHT_SLACK = 0.2      # share of the extra gap that stays (a little looseness)
TIGHT_MAX = 0.016      # largest gap after pulling in
# Contact with the bed (v2): the legs are raised until no more than ALLOW_SINK of the mesh lies under the bed surface;
# the rest is pressed onto the surface, leaving at most PRESS_KEEP under it (reads as resting on soft fabric).
ALLOW_SINK = 0.015
PRESS_KEEP = 0.004

# name, phenotype, skin, hair, clothes, eyes, tints of the clothes (by clothes name)
PHENO = dict(gender=0.0, age=0.575, muscle=0.45, weight=0.52, height=0.56, proportions=0.55, cupsize=0.35)
# MPFB face units (FACS-like expression targets), weights: a soft smile with softened brows and eyes. Calm and warm
# (pillar 3), not a grin: she is relieved he is awake and amused that he overslept.
EXPRESSION = {"mouth-corner-puller": 0.38, "eyebrows-left-inner-up": 0.25, "eyebrows-right-inner-up": 0.25,
              "eye-left-slit": 0.24, "eye-right-slit": 0.24}   # v2: lids a touch lower with the lowered gaze
SKIN = "young_caucasian_female"
HAIR = "ponytail01"
CLOTHES = ["toigo_fisherman_sweater", "toigo_wool_pants"]
EYES = "brown"
EYEBROWS = "eyebrow001"
TINTS = {"fisherman_sweater": (0.47, 0.55, 0.62), "wool_pants": (0.36, 0.33, 0.37)}

ATLAS = 2048
PAD = 8


def lin(c):
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def enable_mpfb():
    addon_utils.enable("bl_ext.user_default.mpfb", default_set=True)


# ---------------------------------------------------------------- building and posing (after people_mpfb.py)

def human():
    from bl_ext.user_default.mpfb.services.humanservice import HumanService
    info = HumanService._create_default_human_info_dict()
    info["phenotype"].update(PHENO)
    info["phenotype"]["race"] = {"caucasian": 0.8, "asian": 0.1, "african": 0.1}
    info["name"] = "Partner"
    info["rig"] = "game_engine"
    info["proxy"] = "female1605.proxy"
    info["eyes"] = "low-poly.mhclo"
    info["eyebrows"] = EYEBROWS + ".mhclo"
    info["hair"] = HAIR + ".mhclo"
    info["clothes"] = [c + ".mhclo" for c in CLOTHES]
    info["skin_mhmat"] = SKIN + ".mhmat"
    info["skin_material_type"] = "MAKESKIN"
    info["eyes_material_type"] = "MAKESKIN"
    info["eyes_material_settings"] = {}
    settings = HumanService.get_default_deserialization_settings()
    settings["subdiv_levels"] = 0
    settings["override_rig"] = "PRESET"
    settings["override_skin_model"] = "PRESET"
    basemesh = HumanService.deserialize_from_dict(info, settings)
    from bl_ext.user_default.mpfb.services.targetservice import TargetService
    units = os.path.join(os.path.dirname(sys.modules["bl_ext.user_default.mpfb"].__file__), "data", "targets",
                         "expression", "units", "caucasian")
    for unit, weight in EXPRESSION.items():
        TargetService.load_target(basemesh, os.path.join(units, unit + ".target.gz"), weight=weight)
    legs = os.path.normpath(os.path.join(units, "..", "..", "..", "legs"))
    for target, weight in LEG_TARGETS.items():
        TargetService.load_target(basemesh, os.path.join(legs, target + ".target.gz"), weight=weight)
    HumanService.refit(basemesh)   # proxy, clothes, eyes, brows and rig follow the face
    arm = basemesh.parent if basemesh.parent and basemesh.parent.type == "ARMATURE" else None
    if arm is None:
        arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    return basemesh, arm


def upd():
    bpy.context.view_layer.update()


def turn(arm, bone, q):
    """Rotates a pose bone (and so its children) about its head by a world-space rotation (armature at the origin)."""
    upd()
    pb = arm.pose.bones[bone]
    head = pb.head.copy()
    pb.matrix = Matrix.Translation(head) @ q.to_matrix().to_4x4() @ Matrix.Translation(-head) @ pb.matrix
    upd()


def aim(arm, bone, direction):
    upd()
    pb = arm.pose.bones[bone]
    cur = (pb.tail - pb.head).normalized()
    turn(arm, bone, cur.rotation_difference(Vector(direction).normalized()))


def two_bone(arm, upper, lower, target, pole):
    """Points upper and lower so the lower bone's tail reaches target (or as near as the lengths allow), the joint
    bending towards pole. All in armature space."""
    upd()
    a = arm.pose.bones[upper]
    b = arm.pose.bones[lower]
    la = (a.tail - a.head).length
    lb = (b.tail - b.head).length
    root = a.head.copy()
    t = Vector(target)
    d = t - root
    dist = min(max(d.length, abs(la - lb) + 1e-4), la + lb - 1e-4)
    axis = d.normalized()
    # Distance along the axis to the joint, and its height off the axis.
    x = (la * la - lb * lb + dist * dist) / (2 * dist)
    h = math.sqrt(max(la * la - x * x, 0.0))
    p = Vector(pole) - root
    side = (p - axis * p.dot(axis))
    side = side.normalized() if side.length > 1e-6 else Vector((0, 0, 1))
    joint = root + axis * x + side * h
    aim(arm, upper, joint - root)
    aim(arm, lower, root + axis * dist - arm.pose.bones[lower].head)


RIM_KEEP = 0.05      # skin kept this close to a clothing border
HEAD_TILT = 7.0       # degrees about the line of sight
KNEE_LIFT = 0.055     # knee centre above the surface it rests on (half a knee in loose trousers)
ANKLE_LIFT = 0.04


def lay(arm, thigh, calf, knee, ankle):
    """A leg resting on the bed: the thigh aimed at the knee point, the shin from where the knee landed to the ankle."""
    upd()
    aim(arm, thigh, Vector(knee) - arm.pose.bones[thigh].head)
    upd()
    aim(arm, calf, Vector(ankle) - arm.pose.bones[calf].head)


def face_forward(arm, bone):
    """The direction the face (rest -Y) points after the pose, for a bone of the head chain."""
    pb = arm.pose.bones[bone]
    delta = pb.matrix.to_3x3() @ pb.bone.matrix_local.to_3x3().inverted()
    return (delta @ Vector((0, -1, 0))).normalized()


def look_at(arm, bones_weights, target):
    """Turns the head chain so the face looks at target: yaw about world Z, then pitch, shared between the bones."""
    for bone, w in bones_weights:
        upd()
        pb = arm.pose.bones[bone]
        last = bones_weights[-1][0]
        f = face_forward(arm, last)
        to = (Vector(target) - arm.pose.bones[last].head).normalized()
        yaw = math.atan2(to.y, to.x) - math.atan2(f.y, f.x)
        yaw = (yaw + math.pi) % (2 * math.pi) - math.pi
        turn(arm, bone, Matrix.Rotation(yaw * w, 3, "Z").to_quaternion())
        f = face_forward(arm, last)
        pitch = math.atan2(to.z, Vector((to.x, to.y)).length) - math.atan2(f.z, Vector((f.x, f.y)).length)
        side = Vector((f.y, -f.x, 0)).normalized()   # right of the face: a positive turn about it lifts the face
        turn(arm, bone, Matrix.Rotation(pitch * w, 3, side).to_quaternion())


def bend(arm, bone, degrees):
    """Bends a bone about its own X axis (the curl axis of MakeHuman's finger bones); missing bones are skipped."""
    if bone not in arm.pose.bones:
        return
    upd()
    pb = arm.pose.bones[bone]
    axis = pb.matrix.col[0].xyz.normalized()
    turn(arm, bone, Matrix.Rotation(math.radians(degrees * FINGER_CURL_SIGN), 3, axis).to_quaternion())


FINGER_CURL_SIGN = 1.0


def roll(arm, bone, degrees):
    """Rolls a bone about its own length (palm down / up)."""
    upd()
    pb = arm.pose.bones[bone]
    axis = (pb.tail - pb.head).normalized()
    turn(arm, bone, Matrix.Rotation(math.radians(degrees), 3, axis).to_quaternion())


# ---------------------------------------------------------------- the bed, for heights and contact

def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path, axis_forward="-Z", axis_up="Y")
    return [o for o in bpy.data.objects if o not in before]


class Bed:
    def __init__(self, objects=None, keep=False):
        objs = objects if objects is not None else import_fbx(os.path.join(BEDROOM, "Bed_Double.fbx"))
        self.objects = objs
        self.keep = keep
        verts, polys = [], []
        dg = bpy.context.evaluated_depsgraph_get()
        for o in objs:
            if o.type != "MESH":
                continue
            me = o.evaluated_get(dg).to_mesh()
            base = len(verts)
            mw = o.matrix_world
            verts += [mw @ v.co for v in me.vertices]
            polys += [[base + i for i in p.vertices] for p in me.polygons]
            o.evaluated_get(dg).to_mesh_clear()
        self.bvh = BVHTree.FromPolygons(verts, polys)

    def top(self, x, y):
        hit = self.bvh.ray_cast(Vector((x, y, 2.0)), Vector((0, 0, -1)))
        return hit[0].z if hit[0] is not None else MATTRESS_TOP

    def hide(self):
        if self.keep:
            return
        for o in self.objects:
            bpy.data.objects.remove(o, do_unlink=True)


# ---------------------------------------------------------------- the pose

def placement_matrix(z):
    f = (HIPS_FACE - PELVIS_XY).normalized()
    yaw = math.atan2(f.y, f.x) + math.pi / 2     # the figure faces -Y; turn -Y onto f
    return Matrix.Translation((PELVIS_XY.x, PELVIS_XY.y, z)) @ Matrix.Rotation(yaw, 4, "Z")


def reset_bones(arm, prefixes, side):
    """Back to the rest pose for the bones of one limb (and so their children)."""
    for pb in arm.pose.bones:
        if pb.name.endswith("_" + side) and pb.name.split("_")[0] in prefixes:
            pb.matrix_basis = Matrix.Identity(4)
    upd()


def leg_meshes(arm):
    """The meshes the bed must not cut: the visible body (proxy) and the trousers."""
    kids = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    return [o for o in kids if "1605" in o.name or "pants" in o.name.lower()]


def posed_points(meshes):
    dg = bpy.context.evaluated_depsgraph_get()
    pts = []
    for o in meshes:
        ev = o.evaluated_get(dg)
        me = ev.to_mesh()
        mw = o.matrix_world
        pts += [mw @ v.co for v in me.vertices]
        ev.to_mesh_clear()
    return pts


def leg_chain(arm, side):
    """Hip, knee, ankle and toe points of one leg (armature space)."""
    pb = arm.pose.bones
    toe = pb[f"ball_{side}"].tail if f"ball_{side}" in pb else pb[f"foot_{side}"].tail
    return [pb[f"thigh_{side}"].head.copy(), pb[f"calf_{side}"].head.copy(), pb[f"foot_{side}"].head.copy(), toe.copy()]


def chain_param(p, chain):
    """Nearest point of p on the chain: (distance, s), s = 0 at the hip, 1 at the knee, 2 at the ankle, 3 at the toe."""
    best = (1e9, 0.0)
    for i in range(3):
        a, b = chain[i], chain[i + 1]
        ab = b - a
        t = min(max((p - a).dot(ab) / max(ab.length_squared, 1e-9), 0.0), 1.0)
        d = (a + ab * t - p).length
        if d < best[0]:
            best = (d, i + t)
    return best


def leg_needs(arm, M, bed, meshes):
    """For each leg, how far its knee and its ankle must rise so no part of the leg (thigh beyond the seat, shin, foot)
    lies more than ALLOW_SINK under the bed surface. Negative: the leg floats and may come down."""
    chains = {s: [M @ p for p in leg_chain(arm, s)] for s in ("l", "r")}
    need = {s: [-1.0, -1.0] for s in ("l", "r")}
    worst = {s: 0.0 for s in ("l", "r")}
    for p in posed_points(meshes):
        w = M @ p
        dl, sl = chain_param(w, chains["l"])
        dr, sr = chain_param(w, chains["r"])
        side, d, s = ("l", dl, sl) if dl < dr else ("r", dr, sr)
        if d > 0.13 or s < 0.35:
            continue                    # not a leg, or the seat (pressed onto the mattress at the end)
        pen = (bed.top(w.x, w.y) - ALLOW_SINK) - w.z
        worst[side] = max(worst[side], pen + ALLOW_SINK)
        if s < 1.5:
            need[side][0] = max(need[side][0], pen / max(min(s, 1.0), 0.5))
        else:
            need[side][1] = max(need[side][1], pen)
    return need, worst


# ---------------------------------------------------------------- v3: the bed with the duvet over her legs

_BK = None


def bedroom_kit():
    """Tools/Blender/bedroom_kit.py as a module (it runs nothing on import): the bed and its duvet come from there."""
    global _BK
    if _BK is None:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import bedroom_kit as bk
        _BK = bk
    return _BK


def bed_builder(duvet):
    """The bed as bedroom_kit.bed_double builds it (frame, mattress, the two pillows), with the duvet given (a function
    that builds a duvet into the Builder, or None for none)."""
    bk = bedroom_kit()
    pil_y = bk.BED_L / 2 - 0.27
    b = bk.Builder()
    bk.bed_frame(b)
    bk.mattress(b)
    for c, dent, rz, seed in [((0.40, pil_y, bk.MAT_TOP + 0.06), 0.06, 3, 1),
                              ((-0.40, pil_y, bk.MAT_TOP + 0.065), 0.015, -2, 2)]:
        bk.pillow(b, c, (0.70, 0.46, 0.15), dent=dent, rz=rz, seed=seed)
    if duvet is not None:
        duvet(b)
    return b


class Hump:
    """The height the duvet's mid-surface must keep over her: a tent over her posed lower body (each point raised by the
    clearance plus half the duvet, falling off at DUVET_SLOPE), softened, sampled on a 2 cm raster of the bed plan."""

    STEP = 0.02

    def __init__(self, points, half_t):
        bk = bedroom_kit()
        pts = np.array([(p.x, p.y, p.z + DUVET_CLEAR + half_t) for p in points], np.float64)
        self.x0, self.y0 = 0.0 - 0.3, -1.3
        nx, ny = int(1.4 / self.STEP), int(2.0 / self.STEP)
        gx = self.x0 + np.arange(nx) * self.STEP
        gy = self.y0 + np.arange(ny) * self.STEP
        X, Y = np.meshgrid(gx, gy)
        H = np.full(X.shape, -1.0)
        for i in range(0, len(pts), 400):
            c = pts[i:i + 400]
            d = np.sqrt((X[..., None] - c[:, 0]) ** 2 + (Y[..., None] - c[:, 1]) ** 2)
            H = np.maximum(H, (c[:, 2] - DUVET_SLOPE * d).max(axis=-1))
        # Soften the valleys (between the legs, at the knees) without lowering the tent anywhere.
        k = np.exp(-0.5 * (np.arange(-6, 7) / 3.0) ** 2)
        k /= k.sum()
        B = H.copy()
        for axis in (0, 1):
            B = np.apply_along_axis(lambda r: np.convolve(np.pad(r, 6, mode="edge"), k, mode="valid"), axis, B)
        self.H = np.maximum(H, B)
        self.nx, self.ny = nx, ny
        self.flat = bk.ZM

    def __call__(self, x, y):
        fx, fy = (x - self.x0) / self.STEP, (y - self.y0) / self.STEP
        if not (0 <= fx < self.nx - 1 and 0 <= fy < self.ny - 1):
            return -1.0
        i, j = int(fy), int(fx)
        u, v = fx - j, fy - i
        h = self.H
        return float((h[i, j] * (1 - u) + h[i, j + 1] * u) * (1 - v) + (h[i + 1, j] * (1 - u) + h[i + 1, j + 1] * u) * v)


NOTCH = {"cx": 0.40, "half": 0.17}   # her waist on the bed plan (x centre, half width), set from the posed mesh


def her_edge(x, edge_y):
    """Where the duvet's head edge lies on the bed plan: as in the kit (DUV_HEAD) on the trainee's half; on hers it
    comes up past her hips at both sides (EDGE_SIDE) and down to her lap (edge_y) in a notch around her waist."""
    bk = bedroom_kit()
    side = bk.DUV_HEAD + (EDGE_SIDE - bk.DUV_HEAD) * bk.smoothstep(-0.05, 0.10, x)
    if WAIST_NOTCH == "right":
        # Only on her right (the trainee's side): the edge runs up beside her hip, then down to her lap.
        return edge_y + (side - edge_y) * bk.smoothstep(0.0, NOTCH_SOFT, (NOTCH["cx"] - NOTCH["half"] + NOTCH_TUCK) - x)
    d = abs(x - NOTCH["cx"]) - NOTCH["half"]
    return side - (side - edge_y) * (1.0 - bk.smoothstep(0.0, NOTCH_SOFT, d))


def duvet_over_her(hump, edge_y):
    """
    A duvet builder for bed_builder: bedroom_kit.duvet_into with three changes on her half (Blender +X) only. No thrown-
    back corner; the head edge comes down to her lap (the material between y = -0.30 and the edge is shortened, the foot
    and the sides hang as before); the surface rises over her legs (the hump), and where it is lifted the underside is
    built too, so the cavity under it is closed. The grid is denser on her half so the hump is smooth. Same palette cell
    ("duvet") and the same 6 cm shell and rim as the kit's duvet.
    """
    bk = bedroom_kit()
    Y0 = -0.30

    def place(x, y, ridge):
        if y > Y0:
            e = her_edge(x, edge_y)
            y = Y0 + (y - Y0) * (e - Y0) / (bk.DUV_HEAD - Y0)
        pos, _ = bk.duvet_point(x, y, ridge)     # duvet_fold is switched off while this duvet is built
        need = hump(pos.x, pos.y)
        lifted = need > pos.z + 0.004
        if lifted:
            pos.z = need
        return pos, lifted

    def build(b):
        rng = random.Random(5)
        waves = [(rng.uniform(0, 6.3), Vector((math.cos(t), math.sin(t))) * (2 * math.pi / rng.uniform(0.5, 0.8)))
                 for t in (0.35, 1.3, 2.4)]

        def ridge(x, y):
            s = sum(math.sin(k.dot(Vector((x, y))) + ph) for ph, k in waves) / 3.0
            return 0.03 * (0.5 + 0.5 * s) ** 2 * (0.55 + 0.45 * bk.smoothstep(-0.3, 0.1, x))

        def lines(lo, hi, step, extra):
            n = round((hi - lo) / step)
            out = sorted(set([round(lo + (hi - lo) * i / n, 4) for i in range(n + 1)]))
            extra = [v for v in extra if lo < v < hi]
            out = [v for v in out if v in (lo, hi) or all(abs(v - x) > step * 0.3 for x in extra)]
            return sorted(set(out + extra))

        arc_s, arc_f = bk.RHO_SIDE * math.pi / 2, bk.RHO_FOOT * math.pi / 2
        xs = lines(-bk.DUV_X, bk.DUV_X, 0.09, [s * (bk.TOP_X + arc_s * k / 4) for s in (-1, 1) for k in range(5)])
        dense = [round(0.0 + i * DUVET_GRID, 4) for i in range(int(bk.TOP_X / DUVET_GRID) + 1)]
        xs = sorted(set([x for x in xs if x <= -0.001 or x >= bk.TOP_X - 0.001] + dense))
        ys = lines(bk.DUV_FOOT, bk.DUV_HEAD, 0.09, [bk.TOP_FOOT - arc_f * k / 4 for k in range(5)])
        ys = sorted(set([y for y in ys if y < bk.TOP_FOOT + 0.02] +
                        [round(bk.TOP_FOOT + 0.02 + i * DUVET_GRID, 4)
                         for i in range(int((bk.DUV_HEAD - bk.TOP_FOOT - 0.02) / DUVET_GRID) + 1)] + [bk.DUV_HEAD]))
        bm = bmesh.new()
        grid = [[bm.verts.new((x, y, 0)) for x in xs] for y in ys]
        for i in range(len(ys) - 1):
            for j in range(len(xs) - 1):
                bm.faces.new([grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]])
        lifted, ht, fold = {}, {}, {}
        t = bk.DUVET_T / 2
        for v in bm.verts:
            gx, gy = v.co.x, v.co.y
            pos, lf = place(gx, gy, ridge)
            lifted[v] = lf
            # v4: on her half the lap edge is a thinner, rounded hem (HEM_HALF) with a fold line on top.
            her = bk.smoothstep(-0.05, 0.10, gx)
            d = (bk.DUV_HEAD - gy) * (her_edge(gx, edge_y) - Y0) / (bk.DUV_HEAD - Y0) if gy > Y0 else 1.0
            thin = her * (1.0 - bk.smoothstep(0.03, 0.14, d))
            ht[v] = t * (1.0 - thin) + HEM_HALF * thin
            fold[v] = HEM_FOLD * her * bk.smoothstep(0.015, 0.04, d) * (1.0 - bk.smoothstep(0.07, 0.10, d))
            v.co = pos
        bm.normal_update()
        top = {v: b.bm.verts.new(v.co + v.normal * (ht[v] + fold[v])) for v in bm.verts}
        bot = {v: b.bm.verts.new(v.co - v.normal * ht[v]) for v in bm.verts}
        for f in bm.faces:
            b.face([top[v] for v in f.verts], "duvet", fixed=True)
            if any(lifted[v] for v in f.verts):
                b.face([bot[v] for v in reversed(f.verts)], "duvet", fixed=True)
        out, edges = {}, []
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
        # The rim: on her half a rounded hem (a half circle in four steps), elsewhere the kit's two faces.
        arcs = {}

        def arc(v):
            if v not in arcs:
                o = out[v].normalized()
                arcs[v] = [top[v]] + [b.bm.verts.new(v.co + v.normal * ht[v] * math.cos(a) + o * ht[v] * math.sin(a) * 0.85)
                                      for a in (math.pi / 4, math.pi / 2, 3 * math.pi / 4)] + [bot[v]]
            return arcs[v]
        mid = {}
        for a_, b_ in edges:
            if (a_.co.x + b_.co.x) / 2 > -0.05:
                ra, rb = arc(a_), arc(b_)
                for k in range(4):
                    b.face([rb[k], ra[k], ra[k + 1], rb[k + 1]], "duvet", fixed=True)
                continue
            for v in (a_, b_):
                if v not in mid:
                    mid[v] = b.bm.verts.new(v.co + out[v].normalized() * t * 0.85)
            b.face([top[b_], top[a_], mid[a_], mid[b_]], "duvet", fixed=True)
            b.face([mid[b_], mid[a_], bot[a_], bot[b_]], "duvet", fixed=True)
        bm.free()
    return build


def pose(arm, bed):
    """
    v3: sitting up in bed on her half like the trainee on his, back upright a little in front of her pillow, legs
    stretched forward (the right knee a little raised), under the duvet; the duvet is built over her legs here, then
    the right hand rests on it beside her hip (towards the trainee) and the left on her lap; torso turned part-way and
    the head the rest of the way to the trainee's chin and upper chest. bed: the bed without its duvet (the mattress,
    for the seat and the legs). Returns the placement, the bed object with the new duvet and the lap edge.
    """
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    upd()
    hip_l = arm.pose.bones["thigh_l"].head.copy()
    left_sign = 1.0 if hip_l.x > 0 else -1.0       # her left is +X in MakeHuman (figure faces -Y)
    hip_z = hip_l.z
    seat_z = MATTRESS_TOP - SEAT_SINK
    state = {"M": placement_matrix(seat_z + 0.10 - hip_z)}

    def on_bed(fx, fy, lift, surface=None):
        """Figure-space point (fx, fy) with its z on the surface (default the mattress) + lift."""
        M = state["M"]
        s = surface or bed
        w = M @ Vector((fx, fy, 0.0))
        return M.inverted() @ Vector((w.x, w.y, s.top(w.x, w.y) + lift))

    L = left_sign
    meshes = leg_meshes(arm)
    # Out of the way while the duvet is shaped (the rest pose's arms hang beside the hips).
    for side in ("l", "r"):
        aim(arm, f"upperarm_{side}", (L * (0.2 if side == "l" else -0.2), 0.0, 1.0))
    # Legs stretched forward, a little apart, toes up and turned out; the right knee raised a little (relaxed).
    legs = (("l", (L * 0.10, -0.42), (L * 0.14, -0.85), (L * 0.35, -0.40, 0.85), 0.0),
            ("r", (-L * 0.08, -0.40), (-L * 0.09, -0.80), (-L * 0.30, -0.45, 0.85), KNEE_RAISE))
    lifts = {"l": [0.0, 0.0], "r": [0.0, 0.0]}

    def lay_legs():
        for side, knee, ankle, foot, raise_ in legs:
            reset_bones(arm, ("thigh", "calf", "foot", "ball"), side)
            lay(arm, f"thigh_{side}", f"calf_{side}", on_bed(*knee, KNEE_LIFT_V3 + raise_ + lifts[side][0]),
                on_bed(*ankle, ANKLE_LIFT + lifts[side][1]))
            aim(arm, f"foot_{side}", foot)

    pel = Vector((PELVIS_XY.x, PELVIS_XY.y))
    for _ in range(2):
        lay_legs()
        seat = [state["M"] @ p for p in posed_points(meshes)]
        seat = [w for w in seat if (Vector((w.x, w.y)) - pel).length < 0.16]
        low = min(w.z for w in seat)
        dz = (bed.top(pel.x, pel.y) - SEAT_SINK) - low
        state["M"] = Matrix.Translation((0, 0, dz)) @ state["M"]
        print(f"[partner] seat pass: {dz * 100:.1f} cm")
    # Legs on the mattress: only raised where they would sink in (they are under the duvet, a little air is fine).
    for it in range(8):
        lay_legs()
        need, worst = leg_needs(arm, state["M"], bed, meshes)
        print(f"[partner] legs pass {it}: lifts {lifts}, deepest under the mattress (cm) "
              f"l {worst['l'] * 100:.1f} r {worst['r'] * 100:.1f}")
        done = True
        for side in ("l", "r"):
            for j in (0, 1):
                if need[side][j] > 0.002:
                    done = False
                    lifts[side][j] = min(lifts[side][j] + 0.85 * need[side][j], 0.25)
        if done:
            break
    lay_legs()
    M = state["M"]
    Mi = M.inverted()

    # Torso: upright, a touch forward, turned part-way to the trainee.
    eye_f = Mi @ EYE
    gaze_f = Mi @ (EYE - Vector((0, 0, GAZE_DROP)))
    for bone, deg in zip(("spine_01", "spine_02", "spine_03"), RECLINE):   # v4: leaning a little back to the pillow
        upd()
        pb = arm.pose.bones[bone]
        to = (eye_f - pb.head)
        f = face_forward(arm, bone)
        yaw = math.atan2(to.y, to.x) - math.atan2(f.y, f.x)
        yaw = (yaw + math.pi) % (2 * math.pi) - math.pi
        turn(arm, bone, Matrix.Rotation(yaw * TORSO_TURN, 3, "Z").to_quaternion())
        side = Vector((f.y, -f.x, 0)).normalized()
        turn(arm, bone, Matrix.Rotation(-math.radians(deg), 3, side).to_quaternion())

    upd()
    pelvis_w = M @ arm.pose.bones["pelvis"].head if "pelvis" in arm.pose.bones else M @ arm.pose.bones["spine_01"].head
    chest_w = M @ arm.pose.bones["spine_03"].tail
    back = (Vector((chest_w.x, chest_w.y)) - Vector((pelvis_w.x, pelvis_w.y))).dot(-LEG_DIR)
    print(f"[partner] torso: chest {back * 100:.1f} cm behind the pelvis (positive: leaning back), "
          f"{math.degrees(math.atan2(back, chest_w.z - pelvis_w.z)):.1f} degrees")
    # Shoulders relaxed: each clavicle a little down and back (the right, the trainee's side, more).
    chest_fwd = face_forward(arm, "spine_03")
    for side, down, backw in (("l", 0.10, 0.06), ("r", 0.16, 0.12)):
        name = f"clavicle_{side}"
        if name in arm.pose.bones:
            upd()
            pb = arm.pose.bones[name]
            cur = (pb.tail - pb.head).normalized()
            aim(arm, name, cur + Vector((0, 0, -down)) - chest_fwd.normalized() * backw)

    # The lap edge: just in front of her belly (the sweater's front between 20 and 40 cm above the seat).
    sweater = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm and "sweater" in o.name.lower()]
    seat_top = bed.top(pel.x, pel.y)
    front = [M @ p for p in posed_points(sweater)]
    front = [w for w in front if seat_top + HUMP_TOP < w.z < seat_top + 0.40 and abs(w.x - pel.x) < 0.22]
    edge_y = min(w.y for w in front) - EDGE_GAP
    waist = [w for w in [M @ p for p in posed_points(sweater)] if seat_top + HUMP_TOP - 0.02 < w.z < seat_top + 0.30
             and abs(w.x - pel.x) < 0.30 and w.y > edge_y]
    NOTCH["cx"] = (min(w.x for w in waist) + max(w.x for w in waist)) / 2
    NOTCH["half"] = (max(w.x for w in waist) - min(w.x for w in waist)) / 2 + NOTCH_GAP
    print(f"[partner] waist notch: centre x {NOTCH['cx']:.3f}, half width {NOTCH['half']:.3f}")
    # The duvet over her: shaped from everything of her below 22 cm over the seat and in front of her back.
    chains = {sd: [M @ p for p in leg_chain(arm, sd)] for sd in ("l", "r")}
    low_body = []
    for w in [M @ p for p in posed_points(meshes + sweater)]:
        dl, sl = chain_param(w, chains["l"])
        dr, sr = chain_param(w, chains["r"])
        d, sp_ = (dl, sl) if dl < dr else (dr, sr)
        if (d < 0.14 and sp_ >= 0.3) or (w.z < seat_top + HUMP_TOP and w.x > -0.15):
            low_body.append(w)     # the legs at any height; the hips and the sweater's hem below HUMP_TOP
        elif w.x < NOTCH["cx"] - NOTCH["half"] + NOTCH_TUCK + 0.03 and w.z < seat_top + TUCK_TOP and w.y < EDGE_SIDE + 0.05:
            low_body.append(w)     # v4: her right hip and flank, which the duvet now drapes over
    hump = Hump(low_body, bedroom_kit().DUVET_T / 2)
    bk = bedroom_kit()
    fold = bk.duvet_fold
    bk.duvet_fold = lambda p: (p, 0.0, False)      # no thrown-back corner
    try:
        bed_obj = bed_builder(duvet_over_her(hump, edge_y)).to_object(BED_NAME, smooth_angle=60)
    finally:
        bk.duvet_fold = fold
    duvet = Bed(objects=[bed_obj], keep=True)
    print(f"[partner] lap edge at y {edge_y:.3f}; bed with the duvet over her: {tri_count(bed_obj)} triangles")

    # Hands on the duvet, the wrist height solved against its top so the palm rests on it.
    body_only = [o for o in meshes if "1605" in o.name]

    def rest_hand(side, plan_xy, pole, direction):
        sh = arm.pose.bones[f"upperarm_{side}"].head.copy()
        lift = 0.035
        for it in range(6):
            reset_bones(arm, ("upperarm", "lowerarm", "hand"), side)
            hx, hy = plan_xy
            target = Mi @ Vector((hx, hy, duvet.top(hx, hy) + lift))
            two_bone(arm, f"upperarm_{side}", f"lowerarm_{side}", target, sh + Vector(pole))
            aim(arm, f"hand_{side}", direction)
            pb = arm.pose.bones[f"hand_{side}"]
            a_, b_ = M @ pb.head, M @ (pb.tail + (pb.tail - pb.head) * 0.8)
            low = 1.0
            for p in posed_points(body_only):
                w = M @ p
                d, _ = chain_param(w, [a_, a_.lerp(b_, 0.5), b_, b_])
                if d < 0.05:
                    low = min(low, w.z - duvet.top(w.x, w.y))
            print(f"[partner] {side} hand pass {it}: wrist {lift * 100:.1f} cm over the duvet, lowest point "
                  f"{low * 100:.1f} cm")
            if -0.006 <= low <= 0.006:
                break
            lift -= low + 0.001
        la, lb = arm.pose.bones[f"upperarm_{side}"].length, arm.pose.bones[f"lowerarm_{side}"].length
        print(f"[partner] {side} arm reach {(target - sh).length / (la + lb):.2f} of its length")

    f2 = LEG_DIR.normalized()             # her hips' facing on the bed plan
    right2 = Vector((f2.y, -f2.x))        # her right: the facing turned clockwise (towards the trainee)
    def plan_for_reach(side, lateral, want):
        """The plan point along her lap (from the pelvis forward, `lateral` to her right) whose distance from the
        shoulder is `want` of the arm's length: the elbow angle is set by want (0.78 is about 100 degrees)."""
        upd()
        sh = M @ arm.pose.bones[f"upperarm_{side}"].head
        la, lb = arm.pose.bones[f"upperarm_{side}"].length, arm.pose.bones[f"lowerarm_{side}"].length
        best = None
        for k in range(0, 52):
            fd = 0.05 + 0.01 * k
            q = pel + f2 * fd + right2 * lateral
            if q.y > her_edge(q.x, edge_y) - HAND_EDGE_IN:
                continue                      # the wrist on the hem or in front of it, the palm on the duvet
            w = Vector((q.x, q.y, duvet.top(q.x, q.y) + 0.035))
            r = (w - sh).length / (la + lb)
            if best is None or abs(r - want) < abs(best[0] - want):
                best = (r, q, fd)
        print(f"[partner] {side} shoulder at {sh.x:.2f} {sh.y:.2f} {sh.z:.2f}")
        print(f"[partner] {side} hand: {best[2]:.2f} m in front of the pelvis, {lateral:+.2f} to her right, "
              f"reach {best[0]:.2f} (wanted {want:.2f})")
        return tuple(best[1])

    def elbow_angle(side):
        upd()
        a = arm.pose.bones[f"upperarm_{side}"]
        b = arm.pose.bones[f"lowerarm_{side}"]
        return 180.0 - math.degrees((a.tail - a.head).angle(b.tail - b.head))

    # v4: the left hand loose in her lap close to her body (the torso's turn brings her left shoulder over her lap);
    # the right (the trainee's side) on the duvet over her right thigh beside her hip, the upper arm hanging along her
    # side. Neither reaches towards him.
    rest_hand("l", plan_for_reach("l", HAND_L_LATERAL, HAND_L_REACH), (L * 0.40, 0.5, -0.75), (-L * 0.65, -0.65, -0.3))
    rest_hand("r", plan_for_reach("r", HAND_R_LATERAL, HAND_R_REACH), (-L * 0.45, 0.5, -0.75), (-L * 0.05, -0.95, -0.35))
    for side in ("l", "r"):
        print(f"[partner] {side} elbow {elbow_angle(side):.0f} degrees")
    for side in ("l", "r"):
        for finger in ("index", "middle", "ring", "pinky"):
            for seg, deg in (("01", 12.0), ("02", 14.0), ("03", 10.0)):
                bend(arm, f"{finger}_{seg}_{side}", deg)
        bend(arm, f"thumb_02_{side}", 10.0)

    look_at(arm, [("neck_01", 0.45), ("head", 1.0)], gaze_f)
    upd()
    turn(arm, "head", Matrix.Rotation(math.radians(HEAD_TILT), 3, face_forward(arm, "head")).to_quaternion())
    upd()
    bpy.ops.object.mode_set(mode="OBJECT")
    upd()
    return M, bed_obj, edge_y


def tighten_trousers(arm):
    """Rest pose: pulls the trouser legs in towards the skin (TIGHT_*), blended out at the hips so the waist stays."""
    kids = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    body = next(o for o in kids if "1605" in o.name)
    pants = next(o for o in kids if "pants" in o.name.lower())
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    bvh = BVHTree.FromPolygons([body.matrix_world @ v.co for v in me.vertices], [list(p.vertices) for p in me.polygons])
    ev.to_mesh_clear()
    hip_z = (arm.matrix_world @ arm.pose.bones["thigh_l"].head).z
    full, none = hip_z - 0.10, hip_z + 0.02      # full pull below the crotch, none from just above the hip joints
    mw = pants.matrix_world
    mwi = mw.inverted()
    keys = pants.data.shape_keys.key_blocks if pants.data.shape_keys else None
    moved = 0
    for v in pants.data.vertices:
        w = mw @ v.co
        hit, n, _, d = bvh.find_nearest(w)
        if hit is None or d < 1e-5 or (w - hit).dot(n) < 0:
            continue
        f = min(max((none - w.z) / (none - full), 0.0), 1.0)
        if f <= 0:
            continue
        gap = min(TIGHT_KEEP + TIGHT_SLACK * max(d - TIGHT_KEEP, 0.0), TIGHT_MAX, d)
        target = hit + (w - hit).normalized() * gap
        new = mwi @ w.lerp(target, f)
        delta = new - v.co
        v.co = new
        if keys:
            for k in keys:
                k.data[v.index].co += delta
        moved += 1
    pants.data.update()
    print(f"[partner] trousers pulled in: {moved} vertices{' (shape keys too)' if keys else ''}")


def lengthen_sweater(arm):
    """Rest pose (v3): the sweater's hem brought SWEATER_LONGER further down over the hips, kept just outside the
    trousers, so sitting up (where the hem rides up) it still covers the waistband above the duvet."""
    kids = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    top = next(o for o in kids if "sweater" in o.name.lower())
    pants = next(o for o in kids if "pants" in o.name.lower())
    dg = bpy.context.evaluated_depsgraph_get()
    ev = pants.evaluated_get(dg)
    me = ev.to_mesh()
    bvh = BVHTree.FromPolygons([pants.matrix_world @ v.co for v in me.vertices], [list(p.vertices) for p in me.polygons])
    ev.to_mesh_clear()
    mw, mwi = top.matrix_world, top.matrix_world.inverted()
    hem = min((mw @ v.co).z for v in top.data.vertices)
    keys = top.data.shape_keys.key_blocks if top.data.shape_keys else None
    moved = 0
    pb = arm.pose.bones
    arm_segs = [(arm.matrix_world @ pb[f"{b}_{sd}"].head, arm.matrix_world @ pb[f"{b}_{sd}"].tail)
                for b in ("lowerarm", "hand") for sd in ("l", "r")]

    def near_arm(w):
        for a, b in arm_segs:
            ab = b - a
            t = min(max((w - a).dot(ab) / ab.length_squared, 0.0), 1.0)
            if (a + ab * t - w).length < 0.09:
                return True
        return False
    for v in top.data.vertices:
        w = mw @ v.co
        if near_arm(w):
            continue                       # the cuffs (the rest pose's hands hang at hip height)
        f = 1.0 - (w.z - hem) / SWEATER_BAND
        if f <= 0:
            continue
        new = w - Vector((0, 0, SWEATER_LONGER * min(f, 1.0)))
        hit, n, _, d = bvh.find_nearest(new)
        if hit is not None and ((new - hit).dot(n) < 0 or d < 0.006):
            new = hit + n * 0.006
        delta = mwi @ new - v.co
        v.co += delta
        if keys:
            for k in keys:
                k.data[v.index].co += delta
        moved += 1
    top.data.update()
    print(f"[partner] sweater hem {SWEATER_LONGER * 100:.0f} cm longer: {moved} vertices")


def hull_perimeter(pts):
    pts = sorted(set((round(x, 5), round(y, 5)) for x, y in pts))
    if len(pts) < 3:
        return 0.0

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    hull = lower[:-1] + upper[:-1]
    return sum(math.dist(hull[i], hull[(i + 1) % len(hull)]) for i in range(len(hull)))


def girths(arm):
    """Rest pose girths (cm) of her left leg, skin and trousers, at mid-thigh, knee and calf: the slimming, measured."""
    kids = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    body = next(o for o in kids if "1605" in o.name)
    pants = next(o for o in kids if "pants" in o.name.lower())
    pb = arm.pose.bones
    hip, knee, ankle = (arm.matrix_world @ pb[b].head for b in ("thigh_l", "calf_l", "foot_l"))
    levels = {"thigh": hip.lerp(knee, 0.45).z, "knee": knee.z, "calf": knee.lerp(ankle, 0.3).z}
    out = {}
    for label, ob in (("skin", body), ("trousers", pants)):
        pts = posed_points([ob])
        side = 1.0 if hip.x > 0 else -1.0
        for name, z in levels.items():
            ring = [(p.x, p.y) for p in pts if abs(p.z - z) < 0.012 and p.x * side > 0.015]
            out[f"{name}_{label}"] = round(hull_perimeter(ring) * 100, 1)
    return out


# ---------------------------------------------------------------- freezing into one mesh (after people_mpfb.py)

def diffuse_image(mat):
    if mat is None or not mat.use_nodes:
        return None
    imgs = [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image is not None]
    for im in imgs:
        p = (im.filepath or im.name).lower()
        if "diff" in p or "_eye" in p or "eyebrow" in p:
            return im
    for im in imgs:
        p = (im.filepath or im.name).lower()
        if not any(k in p for k in ("normal", "norm", "_ao", "-ao", "bump", "rough", "spec", "metal")):
            return im
    return None


def freeze(arm, skip=("tongue", "teeth", "eyelashes")):
    dg = bpy.context.evaluated_depsgraph_get()
    parts = []
    children = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    has_proxy = any("proxy" in o.name.lower() or "1605" in o.name for o in children)
    for o in children:
        low = o.name.lower()
        if any(s in low for s in skip):
            continue
        if has_proxy and low.endswith(".body"):
            continue
        ev = o.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
        if len(me.polygons) == 0:
            continue
        mats = [s.material for s in o.material_slots]
        ob = bpy.data.objects.new("part_" + o.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.matrix_world = o.matrix_world.copy()
        me.materials.clear()
        for m in mats:
            me.materials.append(m)
        ob["kind"] = kind_of(low)
        parts.append(ob)
        print(f"[partner] part {o.name}: {len(me.polygons)} faces, materials {[m.name if m else None for m in mats]}")
    return parts


def hide_covered_skin(parts, under="body", over=("top", "pants")):
    """Deletes body faces that lie under the clothes: posed and decimated, they poke through the knit. v3 also uses it
    for the trousers under the (lengthened) sweater: under="pants", over=("top",)."""
    clothes = [p for p in parts if p["kind"] in over]
    body = next((p for p in parts if p["kind"] == under), None)
    if body is None or not clothes:
        return
    verts, polys = [], []
    for c in clothes:
        base = len(verts)
        verts += [c.matrix_world @ v.co for v in c.data.vertices]
        polys += [[base + i for i in f.vertices] for f in c.data.polygons]
    bvh = BVHTree.FromPolygons(verts, polys)
    # Openings (collar, cuffs, hems, waist): skin within a few cm of a clothing border stays, so no gap shows there.
    from mathutils.kdtree import KDTree
    rims = []
    for c in clothes:
        bm = bmesh.new()
        bm.from_mesh(c.data)
        rims += [c.matrix_world @ v.co for e in bm.edges if e.is_boundary for v in e.verts]
        bm.free()
    kd = KDTree(max(1, len(rims)))
    for i, r in enumerate(rims):
        kd.insert(r, i)
    kd.balance()
    mw = body.matrix_world
    covered = set()
    for v in body.data.vertices:
        w = mw @ v.co
        if rims and kd.find(w)[2] < RIM_KEEP:
            continue
        hit, normal, _, dist = bvh.find_nearest(w, 0.06)
        if hit is not None and (dist < 0.012 or (w - hit).dot(normal) < 0.0):
            covered.add(v.index)
    bm = bmesh.new()
    bm.from_mesh(body.data)
    gone = [f for f in bm.faces if all(v.index in covered for v in f.verts)]
    bmesh.ops.delete(bm, geom=gone, context="FACES")
    bm.to_mesh(body.data)
    bm.free()
    print(f"[partner] {under} under the {'/'.join(over)}: {len(gone)} faces removed")


def kind_of(name):
    if "low-poly" in name or "high-poly" in name:
        return "eye"
    for k in ("eyebrow", "eye", "hair", "ponytail", "bob", "sweater", "pants", "shirt", "top"):
        if k in name:
            return {"ponytail": "hair", "bob": "hair", "shirt": "top", "sweater": "top", "pants": "pants"}.get(k, k)
    return "body"


def image_pixels(im):
    w, h = im.size
    px = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
    rgb = px[..., :3]
    rgb = np.where(rgb <= 0.04045, rgb / 12.92, np.power((rgb + 0.055) / 1.055, 2.4))
    return rgb, px[..., 3]


def find_ao(image):
    p = bpy.path.abspath(image.filepath)
    if "_diffuse" not in p:
        return None
    ao_path = p.replace("_diffuse", "_ao")
    if not os.path.exists(ao_path):
        return None
    ao = bpy.data.images.load(ao_path)
    ao.colorspace_settings.name = "Non-Color"
    w, h = ao.size
    px = np.array(ao.pixels[:], dtype=np.float32).reshape(h, w, 4)[..., 0]
    iw, ih = image.size
    if (w, h) != (iw, ih):
        ys = (np.arange(ih) + 0.5) / ih * h
        xs = (np.arange(iw) + 0.5) / iw * w
        px = px[ys.astype(int)][:, xs.astype(int)]
    return px


def resample(rgb, inner):
    h, w = rgb.shape[:2]
    ys = (np.arange(inner) + 0.5) / inner * h
    xs = (np.arange(inner) + 0.5) / inner * w
    if w <= inner * 2:
        return rgb[np.clip(ys.astype(int), 0, h - 1)][:, np.clip(xs.astype(int), 0, w - 1)]
    # Shrinking a lot: box-average a 3 x 3 neighbourhood to avoid aliasing.
    step = max(1, int(w / inner / 2))
    acc = 0
    for dy in (-step, 0, step):
        for dx in (-step, 0, step):
            acc = acc + rgb[np.clip((ys + dy).astype(int), 0, h - 1)][:, np.clip((xs + dx).astype(int), 0, w - 1)]
    return acc / 9.0


class Atlas:
    """Square cells of different sizes in one ATLAS texture (shelf packing, largest first); alpha is smoothness."""

    SIZES = {"body": 1024, "top": 512, "pants": 512, "hair": 512, "eye": 256, "eyebrow": 256}
    SMOOTH = {"body": 0.32, "top": 0.10, "pants": 0.12, "hair": 0.28, "eye": 0.75, "eyebrow": 0.2}

    def __init__(self):
        self.cells = {}      # key -> index
        self.sources = []    # (key, kind, image or colour)

    def cell_for(self, key, kind, source):
        if key not in self.cells:
            self.cells[key] = len(self.sources)
            self.sources.append((key, kind, source))
        return self.cells[key]

    def layout(self):
        order = sorted(range(len(self.sources)), key=lambda i: -self.SIZES.get(self.sources[i][1], 256))
        self.rects = [None] * len(self.sources)
        x = y = shelf = 0
        for i in order:
            s = self.SIZES.get(self.sources[i][1], 256)
            if x + s > ATLAS:
                x, y = 0, y + shelf
                shelf = 0
            self.rects[i] = (x, y, s)
            x += s
            shelf = max(shelf, s)
        assert y + shelf <= ATLAS, "atlas overflow"

    def rect(self, i):
        x, y, s = self.rects[i]
        return (x + PAD) / ATLAS, (y + PAD) / ATLAS, (x + s - PAD) / ATLAS, (y + s - PAD) / ATLAS

    def write(self, path, skin_mean):
        out = np.zeros((ATLAS, ATLAS, 4), np.float32)
        for i, (key, kind, source) in enumerate(self.sources):
            x, y, s = self.rects[i]
            inner = s - 2 * PAD
            if isinstance(source, tuple) and isinstance(source[0], bpy.types.Image):
                im, tint = source
            elif isinstance(source, bpy.types.Image):
                im, tint = source, None
            else:
                im, tint = None, None
            if im is not None:
                rgb, a = image_pixels(im)
                if tint is not None:
                    lum = rgb @ np.array([0.2126, 0.7152, 0.0722], np.float32)
                    mask = a >= 0.5
                    mean = float(lum[mask].mean()) if mask.any() else float(lum.mean())
                    rgb = np.clip(lum / max(mean, 1e-4), 0, 2.5)[..., None] * np.array(lin(tint), np.float32)
                if kind == "eyebrow":
                    # Brow hairs over the skin colour: the opaque card reads as soft brows on the skin.
                    rgb = rgb * a[..., None] + np.array(skin_mean, np.float32) * (1 - a[..., None])
                elif (a < 0.5).any() and (a >= 0.5).any():
                    mean = rgb[a >= 0.5].mean(axis=0)
                    rgb = np.where((a < 0.5)[..., None], mean, rgb)
                ao = find_ao(im)
                if ao is not None:
                    rgb = rgb * (0.35 + 0.65 * ao[..., None])
                cell = resample(rgb, inner)
            else:
                cell = np.ones((inner, inner, 3), np.float32) * np.array(lin(source), np.float32)
            cell = np.pad(cell, ((PAD, PAD), (PAD, PAD), (0, 0)), mode="edge")
            out[y:y + s, x:x + s, :3] = cell
            out[y:y + s, x:x + s, 3] = self.SMOOTH.get(kind, 0.12)
        rgb = np.clip(out[..., :3], 0, 1)
        out[..., :3] = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.power(rgb, 1 / 2.4) - 0.055)
        img = bpy.data.images.new("PartnerAtlas", ATLAS, ATLAS, alpha=True, float_buffer=False)
        img.colorspace_settings.name = "sRGB"
        img.pixels.foreach_set(out.ravel())
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        return img


def register(parts, atlas):
    plan = []
    skin_mean = None
    for ob in parts:
        slots = []
        kind = ob["kind"]
        for m in ob.data.materials:
            im = diffuse_image(m)
            if im is None:
                colour = (0.5, 0.5, 0.5)
                if m is not None and m.use_nodes:
                    for n in m.node_tree.nodes:
                        if n.type == "BSDF_PRINCIPLED":
                            c = n.inputs["Base Color"].default_value
                            colour = tuple(float(v) ** (1 / 2.2) for v in c[:3])
                print(f"[partner] {ob.name}: material {m.name if m else None} has no texture, flat {colour}")
                slots.append(atlas.cell_for("colour:" + ",".join(f"{c:.3f}" for c in colour), kind, colour))
                continue
            key = bpy.path.abspath(im.filepath) or im.name
            tint = next((t for k, t in TINTS.items() if k in key.replace("\\", "/").lower()), None)
            print(f"[partner] {ob.name}: {os.path.basename(key)}{' tinted' if tint else ''}")
            if kind == "body" and skin_mean is None:
                rgb, a = image_pixels(im)
                skin_mean = tuple(float(v) for v in rgb[a > 0.5].mean(axis=0))
            slots.append(atlas.cell_for(key + ("|tint" if tint else ""), kind, (im, tint) if tint else im))
        plan.append(slots)
    return plan, skin_mean or (0.55, 0.38, 0.30)


def remap_uvs(parts, plan, atlas):
    for ob, slots in zip(parts, plan):
        me = ob.data
        if not me.uv_layers:
            me.uv_layers.new(name="UVMap")
        uv = me.uv_layers.active.data
        for poly in me.polygons:
            idx = slots[poly.material_index] if poly.material_index < len(slots) else slots[0]
            u0, v0, u1, v1 = atlas.rect(idx)
            src = atlas.sources[idx][2]
            flat = not (isinstance(src, bpy.types.Image) or (isinstance(src, tuple) and isinstance(src[0], bpy.types.Image)))
            for li in poly.loop_indices:
                if flat:
                    uv[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
                else:
                    u, v = uv[li].uv
                    u = min(max(u - math.floor(u) if u > 1.0001 or u < -0.0001 else u, 0.0), 1.0)
                    v = min(max(v - math.floor(v) if v > 1.0001 or v < -0.0001 else v, 0.0), 1.0)
                    uv[li].uv = (u0 + u * (u1 - u0), v0 + v * (v1 - v0))
        active = me.uv_layers.active.name
        for layer in [l for l in me.uv_layers if l.name != active]:
            me.uv_layers.remove(layer)


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def decimate(ob, target, protect):
    """Collapse-decimates to about target triangles; vertices in the 'protect' group (face, hands) are kept denser."""
    tris = tri_count(ob)
    if tris <= target:
        return
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    mod = ob.modifiers.new("Decimate", "DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.use_collapse_triangulate = True
    mod.delimit = {"UV"}
    if protect in ob.vertex_groups:
        mod.vertex_group = protect
        mod.invert_vertex_group = True
        mod.vertex_group_factor = 4.0
    lo, hi = 0.05, 1.0
    for _ in range(14):
        mod.ratio = (lo + hi) / 2
        dg = bpy.context.evaluated_depsgraph_get()
        me = ob.evaluated_get(dg).to_mesh()
        n = sum(len(p.vertices) - 2 for p in me.polygons)
        ob.evaluated_get(dg).to_mesh_clear()
        if n > target:
            hi = mod.ratio
        else:
            lo = mod.ratio
    mod.ratio = lo
    bpy.ops.object.modifier_apply(modifier=mod.name)


def protect_group(ob, arm_bones_world):
    """Weight 1 near the face and the hands, 0 elsewhere, so the decimation keeps them."""
    g = ob.vertex_groups.new(name="protect")
    head, hands = arm_bones_world
    for v in ob.data.vertices:
        p = ob.matrix_world @ v.co
        w = 0.0
        if (p - head).length < 0.16:
            w = 1.0
        elif min((p - h).length for h in hands) < 0.11:
            w = 0.8
        if w > 0:
            g.add([v.index], w, "REPLACE")


def export(ob, path):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, use_custom_props=False)
    print(f"[partner] {ob.name}: {tri_count(ob)} triangles -> {path}")


def bed_parts(bed_obj):
    """Palette part name per polygon of a kit mesh (from the UV cell its face points at)."""
    import scene_props as sp
    centres = {n: Vector(sp.cell_uv(n)) for n in sp.NAMES}
    uv = bed_obj.data.uv_layers.active.data
    parts = []
    for p in bed_obj.data.polygons:
        u = Vector(uv[p.loop_indices[0]].uv)
        parts.append(min(centres, key=lambda n: (centres[n] - u).length))
    return parts


def part_bvh(bed_obj, parts, names):
    mw = bed_obj.matrix_world
    verts = [mw @ v.co for v in bed_obj.data.vertices]
    polys = [list(p.vertices) for p, n in zip(bed_obj.data.polygons, parts) if n in names]
    return BVHTree.FromPolygons(verts, polys)


def crossings(ob, bvh):
    """Edges of ob that pass through a face of bvh: the mesh poking through it (or it through the mesh)."""
    vs = ob.data.vertices
    n = 0
    where = []
    for e in ob.data.edges:
        a, b = vs[e.vertices[0]].co, vs[e.vertices[1]].co
        d = b - a
        ln = d.length
        if ln < 1e-6:
            continue
        hit = bvh.ray_cast(a, d / ln, ln)
        if hit[0] is not None:
            n += 1
            where.append(hit[0].copy())
    return n, where


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    enable_mpfb()
    bare_obj = bed_builder(None).to_object("Bed_NoDuvet", smooth_angle=60)
    bed = Bed(objects=[bare_obj], keep=True)       # the mattress and pillows: the seat and the legs
    basemesh, arm = human()
    upd()
    proxy = next((o for o in bpy.data.objects if o.parent == arm and "1605" in o.name), basemesh)
    stand_height = max((proxy.matrix_world @ Vector(c)).z for c in proxy.bound_box)
    girth_loose = girths(arm)
    tighten_trousers(arm)
    lengthen_sweater(arm)
    girth = girths(arm)
    print(f"[partner] rest girths (cm) before pulling in {girth_loose}, after {girth}")
    M, bed_obj, edge_y = pose(arm, bed)
    head_w = M @ arm.pose.bones["head"].head
    hands_w = [M @ arm.pose.bones[b].tail for b in ("hand_l", "hand_r")]
    hand_segs = []
    for b in ("hand_l", "hand_r"):
        pb = arm.pose.bones[b]
        hand_segs.append((M @ (pb.head - (pb.tail - pb.head) * 0.3), M @ (pb.tail + (pb.tail - pb.head) * 1.2)))

    def on_hand(c):
        for a, b in hand_segs:
            ab = b - a
            t = min(max((c - a).dot(ab) / ab.length_squared, 0.0), 1.0)
            if (a + ab * t - c).length < 0.07:
                return True
        return False
    parts = freeze(arm)
    hide_covered_skin(parts)
    hide_covered_skin(parts, under="pants", over=("top",))
    for o in [o for o in bpy.data.objects if o.parent == arm] + [arm]:
        bpy.data.objects.remove(o, do_unlink=True)
    atlas = Atlas()
    plan, skin_mean = register(parts, atlas)
    atlas.layout()
    img = atlas.write(ATLAS_PATH, skin_mean)
    remap_uvs(parts, plan, atlas)
    for p in parts:
        p.matrix_world = M @ p.matrix_world
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object
    ob.name = ob.data.name = NAME
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    pel = Vector((PELVIS_XY.x, PELVIS_XY.y))
    seat_top = bed.top(pel.x, pel.y)
    seat = [v.co for v in ob.data.vertices if (Vector((v.co.x, v.co.y)) - pel).length < 0.16]
    print(f"[partner] seat check (not applied, the duvet is shaped on the posed mesh): "
          f"{((seat_top - SEAT_SINK) - min(v.z for v in seat)) * 100:.1f} cm")
    material = bpy.data.materials.new("PartnerAtlas")
    material.use_nodes = True
    tex = material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = img
    img.alpha_mode = "CHANNEL_PACKED"
    bsdf = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.7
    ob.data.materials.clear()
    ob.data.materials.append(material)
    for p in ob.data.polygons:
        p.material_index = 0
    bpy.ops.object.shade_smooth()

    # The bed's duvet, its other parts, and checks of her against them.
    bparts = bed_parts(bed_obj)
    duvet_bvh = part_bvh(bed_obj, bparts, {"duvet"})
    other_bvh = part_bvh(bed_obj, bparts, set(bparts) - {"duvet"})
    poke_full, _ = crossings(ob, duvet_bvh)
    under = []
    for v in ob.data.vertices:
        hit = duvet_bvh.ray_cast(v.co, Vector((0, 0, 1)), 1.0)
        under.append(hit[3] if hit[0] is not None else None)
    clear_under = [d for d in under if d is not None]
    print(f"[partner] before the cut: {poke_full} edges through the duvet; {len(clear_under)} vertices under it, "
          f"nearest {min(clear_under) * 100:.1f} cm below it")

    # Cut what lies under the duvet more than CUT_BACK behind its lap edge: never seen, and nothing can poke through.
    hidden = set()
    for v, d in zip(ob.data.vertices, under):
        if d is not None and v.co.y < her_edge(v.co.x, edge_y) - CUT_BACK:
            hidden.add(v.index)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    gone = [f for f in bm.faces if all(v.index in hidden for v in f.verts)]
    bmesh.ops.delete(bm, geom=gone, context="FACES")
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    print(f"[partner] cut under the duvet: {len(gone)} faces")
    raw = tri_count(ob)
    protect_group(ob, (head_w + Vector((0, 0, 0.06)), hands_w))
    decimate(ob, TRI_TARGET, "protect")
    for g in list(ob.vertex_groups):
        ob.vertex_groups.remove(g)

    # Pressing: the hands onto the duvet (soft), her seat and back of the hips onto the bare sheet.
    duvet = Bed(objects=[bed_obj], keep=True)
    pressed, press_max = 0, 0.0
    for v in ob.data.vertices:
        near_hand = on_hand(v.co)
        hit = duvet_bvh.ray_cast(v.co, Vector((0, 0, 1)), 0.2)
        if near_hand:
            t = duvet.top(v.co.x, v.co.y) + PRESS_KEEP + 0.002     # resting on the duvet, not in it
        elif hit[0] is None and abs(v.co.x) < 0.78 and -1.0 < v.co.y < 0.95:
            t = bed.top(v.co.x, v.co.y)
        else:
            continue
        if t - 0.12 < v.co.z < t - PRESS_KEEP:
            press_max = max(press_max, t - PRESS_KEEP - v.co.z)
            v.co.z = t - PRESS_KEEP
            pressed += 1
    # v4: anything of her left inside the duvet's shell (a fingertip, the edge of a palm or a cuff) onto its top.
    shell_lift, shell_max = 0, 0.0
    for v in ob.data.vertices:
        up = duvet_bvh.ray_cast(v.co, Vector((0, 0, 1)), 0.07)
        down = duvet_bvh.ray_cast(v.co, Vector((0, 0, -1)), 0.07)
        if up[0] is not None and down[0] is not None and up[1].z > 0 and up[3] + down[3] < 0.075:
            new = up[0].z + 0.002
            shell_max = max(shell_max, new - v.co.z)
            v.co.z = new
            shell_lift += 1
    ob.data.update()
    print(f"[partner] pressed onto the duvet or the sheet: {pressed} vertices, at most {press_max * 100:.1f} cm; "
          f"lifted out of the duvet's shell: {shell_lift}, at most {shell_max * 100:.1f} cm")

    # The waistband strip between the sweater's hem and the duvet's lap edge: those trouser faces take the sweater's
    # texels (each loop the UV of the nearest sweater loop), so the hem reads as running down into the duvet.
    from mathutils.kdtree import KDTree
    top_rects = [atlas.rect(i) for i, s_ in enumerate(atlas.sources) if s_[1] == "top"]
    trouser_rects = [atlas.rect(i) for i, s_ in enumerate(atlas.sources) if s_[1] == "pants"]
    uvl = ob.data.uv_layers.active.data
    inside = lambda uvv, rects: any(r[0] <= uvv[0] <= r[2] and r[1] <= uvv[1] <= r[3] for r in rects)
    top_loops = [(ob.data.vertices[ob.data.loops[li].vertex_index].co.copy(), uvl[li].uv.copy())
                 for p_ in ob.data.polygons for li in p_.loop_indices if inside(uvl[li].uv, top_rects)]
    kd = KDTree(len(top_loops))
    for i, (c, _) in enumerate(top_loops):
        kd.insert(c, i)
    kd.balance()
    retex = 0
    for p_ in ob.data.polygons:
        if not all(inside(uvl[li].uv, trouser_rects) for li in p_.loop_indices):
            continue
        c = p_.center
        if c.z < seat_top + WAISTBAND_ABOVE or duvet_bvh.ray_cast(c, Vector((0, 0, 1)), 0.3)[0] is not None \
                and c.y < her_edge(c.x, edge_y) - 0.04:
            continue
        for li in p_.loop_indices:
            _, j, _ = kd.find(ob.data.vertices[ob.data.loops[li].vertex_index].co)
            uvl[li].uv = top_loops[j][1]
        retex += 1
    # v4: skin poking through the sweater at her waist and lower back (posed and decimated) takes its texels too.
    body_rects = [atlas.rect(i) for i, s_ in enumerate(atlas.sources) if s_[1] == "body"]

    def near_hand(c, r):
        for a, b in hand_segs:
            ab = b - a
            t = min(max((c - a).dot(ab) / ab.length_squared, 0.0), 1.0)
            if (a + ab * t - c).length < r:
                return True
        return False
    skin_retex = 0
    for p_ in ob.data.polygons:
        c = p_.center
        if not (seat_top < c.z < seat_top + 0.42) or near_hand(c, 0.12):
            continue
        if not all(inside(uvl[li].uv, body_rects) for li in p_.loop_indices):
            continue
        for li in p_.loop_indices:
            _, j, _ = kd.find(ob.data.vertices[ob.data.loops[li].vertex_index].co)
            uvl[li].uv = top_loops[j][1]
        skin_retex += 1
    print(f"[partner] waistband faces given the sweater's texels: {retex}; skin through the sweater: {skin_retex}")

    # Checks after the cut.
    poke, poke_at = crossings(ob, duvet_bvh)
    poke_other, other_at = crossings(ob, other_bvh)
    # The duvet against the mattress: no duvet vertex over the flat mattress top lies under it.
    bk = bedroom_kit()
    duv_verts = {i for p, n in zip(bed_obj.data.polygons, bparts) if n == "duvet" for i in p.vertices}
    worst_mat, below_mat = 1.0, 0
    for i in duv_verts:
        c = bed_obj.data.vertices[i].co
        if abs(c.x) < bk.TOP_X - 0.02 and bk.TOP_FOOT + 0.02 < c.y < 0.48:
            m = c.z - bed.top(c.x, c.y)
            worst_mat = min(worst_mat, m)
            below_mat += m < -0.002
    # Trousers and bare leg skin seen from the trainee's eye (and with the head moved 10 cm): rays against the bed and her.
    pants_rects = [atlas.rect(i) for i, s_ in enumerate(atlas.sources) if s_[1] == "pants"]
    body_rects = [atlas.rect(i) for i, s_ in enumerate(atlas.sources) if s_[1] == "body"]
    uv = ob.data.uv_layers.active.data
    kind = {}
    for p in ob.data.polygons:
        for li in p.loop_indices:
            u, v_ = uv[li].uv
            if any(r[0] <= u <= r[2] and r[1] <= v_ <= r[3] for r in pants_rects):
                kind[ob.data.loops[li].vertex_index] = "trousers"
            elif any(r[0] <= u <= r[2] and r[1] <= v_ <= r[3] for r in body_rects):
                kind.setdefault(ob.data.loops[li].vertex_index, "skin")
    vs = ob.data.vertices
    legwear = [vs[i].co.copy() for i, k in kind.items()
               if k == "trousers" or (vs[i].co.z < seat_top + 0.12 and min((vs[i].co - h).length for h in hands_w) > 0.14)]
    allv, allp = [], []
    for o in (bed_obj, ob):
        base = len(allv)
        allv += [o.matrix_world @ v.co for v in o.data.vertices]
        allp += [[base + i for i in p.vertices] for p in o.data.polygons]
    scene_bvh = BVHTree.FromPolygons(allv, allp)
    eyes = {"eye": EYE, "left_10cm": EYE + Vector((0.10, 0, 0)), "right_10cm": EYE + Vector((-0.10, 0, 0)),
            "up_8cm": EYE + Vector((0, 0, 0.08)), "down_8cm": EYE + Vector((0, 0, -0.08)),
            "forward_10cm": EYE + Vector((0, -0.10, 0))}
    seen = {}
    seen_at = []
    for label, e in eyes.items():
        n = 0
        for c in legwear:
            d = c - e
            dist = d.length
            hit = scene_bvh.ray_cast(e, d / dist, dist + 0.02)
            if hit[0] is None or hit[3] >= dist - 0.006:
                n += 1
                if label == "eye":
                    seen_at.append(c)
        seen[label] = n
    print(f"[partner] after the cut: {poke} edges through the duvet, {poke_other} through the rest of the bed; "
          f"duvet over the mattress at least {worst_mat * 100:.1f} cm ({below_mat} under it); legwear vertices "
          f"{len(legwear)}, seen from the eye positions {seen}")
    if seen_at:
        print("[partner] legwear seen from the eye at: " + "; ".join(f"{c.x:.2f} {c.y:.2f} {c.z:.2f}" for c in seen_at[:12]))
    if poke_at:
        print("[partner] through the duvet at: " + "; ".join(f"{c.x:.2f} {c.y:.2f} {c.z:.2f}" for c in poke_at[:16]))
        print("[partner] of those on a hand: " + str(sum(on_hand(c) for c in poke_at)) + f" of {len(poke_at)}; duvet top "
              "minus z there (cm): " + ", ".join(f"{(duvet.top(c.x, c.y) - c.z) * 100:.1f}" for c in poke_at[:16]))
    if other_at:
        print("[partner] through the rest of the bed at: " + "; ".join(f"{c.x:.2f} {c.y:.2f} {c.z:.2f}" for c in other_at[:12]))
    # Her vertices inside the duvet's shell (under its top, over its underside or the mattress): what would poke.
    inside_shell, inside_max = 0, 0.0
    for v in ob.data.vertices:
        c = v.co
        up = duvet_bvh.ray_cast(c, Vector((0, 0, 1)), 0.08)
        down = duvet_bvh.ray_cast(c, Vector((0, 0, -1)), 0.08)
        if up[0] is not None and (down[0] is None or (up[3] < 0.065 and down[3] < 0.065)) and up[3] < 0.065:
            n_up = duvet_bvh.find_nearest(c)
            if n_up[0] is not None and down[0] is not None:
                inside_shell += 1
                inside_max = max(inside_max, up[3])
    print(f"[partner] vertices inside the duvet shell: {inside_shell}, deepest {inside_max * 100:.1f} cm")
    hand = {}
    for name, h in zip(("hand_l", "hand_r"), hands_w):
        near = [v.co for v in ob.data.vertices if (v.co - h).length < 0.10]
        hand[name] = round(min(c.z - duvet.top(c.x, c.y) for c in near) * 100, 1) if near else None

    verts = [v.co.copy() for v in ob.data.vertices]
    nearest = min((v - EYE).length for v in verts)
    face = [v for v in verts if (v - head_w).length < 0.2 and v.z > head_w.z]
    front = min(face, key=lambda v: (v - EYE).length)
    mouth = Vector((front.x, front.y, head_w.z + 0.035))
    orig_bed_tris = 4050
    info = {
        "name": NAME,
        "triangles": tri_count(ob),
        "triangles_after_cut_before_decimation": raw,
        "bed": BED_NAME, "bed_triangles": tri_count(bed_obj), "bed_triangles_kit": orig_bed_tris,
        "standing_height_m": round(stand_height, 3),
        "nearest_vertex_to_eye_m": round(nearest, 3),
        "lap_edge_y_bed_blender": round(edge_y, 3),
        "edges_through_duvet_before_cut": poke_full,
        "edges_through_duvet": poke,
        "vertices_inside_duvet_shell": inside_shell,
        "edges_through_rest_of_bed": poke_other,
        "nearest_vertex_under_duvet_cm": round(min(clear_under) * 100, 1) if clear_under else None,
        "duvet_over_mattress_min_cm": round(worst_mat * 100, 1),
        "duvet_vertices_under_mattress_top": below_mat,
        "legwear_vertices_seen_from_eye": seen,
        "hand_lowest_minus_duvet_cm": hand,
        "verts_pressed": pressed, "largest_press_cm": round(press_max * 100, 1),
        "rest_girth_cm_trousers_loose": girth_loose,
        "rest_girth_cm": girth,
        "gaze_target_below_eye_m": GAZE_DROP,
        "head_bed_blender": [round(c, 3) for c in head_w],
        "eye_bed_blender": list(EYE),
        "head_from_eye_m": round((head_w - EYE).length, 3),
        "head_left_of_forward_deg": round(math.degrees(math.atan2(head_w.x - EYE.x, -(head_w.y - EYE.y))), 1),
        "mouth_bed_unity": [round(-mouth.x, 3), round(mouth.z, 3), round(-mouth.y, 3)],
        "voice_offset_from_bedspot_unity": [round(-mouth.x - 0.40, 3), round(mouth.z - MATTRESS_TOP, 3), round(-mouth.y + 0.58, 3)],
        "seat_bed_unity": [round(-PELVIS_XY.x, 3), round(MATTRESS_TOP, 3), round(-PELVIS_XY.y, 3)],
        "atlas": os.path.basename(ATLAS_PATH),
        "clothes": CLOTHES, "hair": HAIR, "skin": SKIN,
    }
    print("[partner] " + json.dumps(info))
    with open(os.path.join(STAGING, "Partner.json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=2)
    export(ob, os.path.join(STAGING, NAME + ".fbx"))
    # The bed variant, exported as bedroom_kit.export does (same axes, palette UVs, smoothing).
    bpy.ops.object.select_all(action="DESELECT")
    bed_obj.select_set(True)
    bpy.context.view_layer.objects.active = bed_obj
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(STAGING, BED_NAME + ".fbx"), use_selection=True, object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="FACE", colors_type="LINEAR", use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    print(f"[partner] {BED_NAME}: {tri_count(bed_obj)} triangles -> {os.path.join(STAGING, BED_NAME + '.fbx')}")
    bpy.data.objects.remove(bare_obj, do_unlink=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)


def face_dir(ob, head):
    """Horizontal direction from her head towards the trainee's eye (she looks there)."""
    d = EYE - head
    return d.normalized()


# ---------------------------------------------------------------- previews

def palette_material(path, name, closest=True):
    img = bpy.data.images.load(path, check_existing=True)
    img.alpha_mode = "CHANNEL_PACKED"
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = True   # as in Unity: the kits and the figure are single-sided
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Closest" if closest else "Linear"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tex.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


def plain(name, col, rough=0.85, emit=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Roughness"].default_value = rough
    if emit is not None:
        p.inputs["Emission Color"].default_value = (*emit[0], 1)
        p.inputs["Emission Strength"].default_value = emit[1]
    return m


def u2b(x, y, z):
    """Unity bedroom-local position to Blender (x mirrored, z to -y)."""
    return Vector((-x, -z, y))


def place(objs, pos, yaw_unity=0.0, scale=None):
    roots = [o for o in objs if o.parent is None]
    for r in roots:
        r.matrix_world = Matrix.Translation(pos) @ Matrix.Rotation(math.radians(-yaw_unity), 4, "Z") @ r.matrix_world
        if scale is not None:
            r.scale = scale
    return objs


def kit(name, pos, yaw=0.0, mat=None, scale=None):
    objs = import_fbx(name if name.endswith(".fbx") else os.path.join(BEDROOM, name + ".fbx"))
    for o in objs:
        if o.type == "MESH":
            o.data.materials.clear()
            # Child meshes of the window frame are its glass: a dim grey-blue pane (the kit leaves the glass to Unity).
            o.data.materials.append(glass_material() if o.parent is not None else mat)
    return place(objs, pos, yaw, scale)


def glass_material():
    m = bpy.data.materials.get("GlassPreview")
    if m is None:
        m = plain("GlassPreview", lin((0.32, 0.34, 0.37)), 0.05)
    return m


def box(name, centre_u, size_u, mat):
    """A box given in Unity bedroom coordinates (centre, size)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.location = u2b(*centre_u)
    o.scale = (size_u[0], size_u[2], size_u[1])
    o.data.materials.append(mat)
    return o


BED_POS_U = (0.0, 0.0, -2.3 + 1.058 + 0.01)   # BuildBedroom: z = -d/2 - BedHeadboardZ + 0.01


def bed_fbx(staging):
    """The bed that goes with a build: v3 stages its own (the duvet over her legs), v1 and v2 use the kit's."""
    own = os.path.join(staging, BED_NAME + ".fbx")
    return own if os.path.exists(own) else os.path.join(BEDROOM, "Bed_Double.fbx")


def build_room(bed=None):
    """The bedroom as SiteGreyboxBuilder.BuildBedroom lays it out (Unity bedroom-local, origin at BedroomOrigin)."""
    pal = palette_material(os.path.join(BEDROOM, "BedroomPalette.png"), "BedroomPalette")
    rug = palette_material(os.path.join(BEDROOM, "Rug.png"), "Rug", closest=False)
    props = palette_material(os.path.join(PROPS, "ScenePropsPalette.png"), "PropsPalette")
    wall = plain("Wall", lin((0.86, 0.8, 0.7)))
    floor = plain("Floor", lin((0.5, 0.36, 0.24)), 0.6)
    hall = plain("HallWall", lin((0.88, 0.8, 0.66)))
    sky = plain("Sky", lin((0.3, 0.31, 0.33)), emit=(lin((0.2, 0.21, 0.23)), 1.0))
    w, d, h = 4.2, 4.6, 2.7
    box("Floor", (0, -0.05, 0.05), (w + 0.3, 0.1, d + 0.3), floor)
    box("Ceiling", (0, h + 0.05, 0.05), (w + 0.3, 0.1, d + 0.3), wall)
    box("WallBack", (0, h / 2, -d / 2 - 0.05), (w + 0.3, h + 0.2, 0.1), wall)
    box("WallLeft", (-w / 2 - 0.05, h / 2, 0), (0.1, h + 0.2, d + 0.3), wall)
    zlo, zhi, ylo, yhi = 0.25 - 0.8, 0.25 + 0.8, 0.9, 2.2
    box("WallRightA", (w / 2 + 0.05, h / 2, (-d / 2 + zlo) / 2), (0.1, h + 0.2, zlo + d / 2), wall)
    box("WallRightB", (w / 2 + 0.05, h / 2, (d / 2 + zhi) / 2), (0.1, h + 0.2, d / 2 - zhi), wall)
    box("WallRightC", (w / 2 + 0.05, ylo / 2, 0.25), (0.1, ylo, 1.6), wall)
    box("WallRightD", (w / 2 + 0.05, (yhi + h) / 2, 0.25), (0.1, h - yhi, 1.6), wall)
    fz = d / 2 + 0.05
    box("WallFrontL", ((-w / 2 - 1.45) / 2, h / 2, fz), (w / 2 - 1.45, h + 0.2, 0.1), wall)
    box("WallFrontR", ((w / 2 - 0.55) / 2, h / 2, fz), (w / 2 + 0.55, h + 0.2, 0.1), wall)
    box("WallFrontT", (-1.0, (h + 2.05) / 2, fz), (0.9, h - 2.05, 0.1), wall)
    hz = d / 2 + 0.1 + 0.7
    box("HallFloor", (-0.95, -0.05, hz), (2.3, 0.1, 1.4), floor)
    box("HallBack", (-0.95, h / 2, hz + 0.75), (2.3, h, 0.1), hall)
    box("HallLeft", (-2.15, h / 2, hz), (0.1, h, 1.4), hall)
    box("HallRight", (0.25, h / 2, hz), (0.1, h, 1.4), hall)
    box("HallCeil", (-0.95, h + 0.05, hz), (2.3, 0.1, 1.4), hall)
    box("Sky", (w / 2 + 0.6, 1.55, 0.25), (0.02, 3.3, 4.6), sky)

    kit(bed or bed_fbx(STAGING), u2b(*BED_POS_U), 0, pal)
    kit("Nightstand", u2b(1.15, 0, -2.09), 0, pal)
    kit("Nightstand", u2b(-1.15, 0, -2.09), 0, pal)
    kit("Wardrobe_2Door", u2b(-2.1 + 0.315, 0, 0.9), 90, pal)
    kit("Rug", u2b(0.25, 0, 0.95), 0, rug)
    kit("FramedPicture", u2b(1.0, 1.5, d / 2), 180, pal)
    kit("CeilingLamp", u2b(0, h, 0), 0, pal)
    kit("DoorFrame", u2b(-1.0, 0, d / 2 + 0.05), 180, pal)
    # The leaf: the frame's local (0.425, 0.008, 0) turned 180 degrees, ajar 30 degrees.
    kit("Door_Interior", u2b(-1.0 - 0.425, 0.008, d / 2 + 0.05), 210, pal)
    kit("WindowFrame", u2b(w / 2, 0.9, 0.25), -90, pal)
    kit("CurtainRod", u2b(w / 2 - 0.07, 2.58, 0.25), -90, pal)
    sy = min(1.0, (2.58 - 0.91) / 1.858)
    kit("CurtainPanel_Left", u2b(w / 2 - 0.07, 2.58, 0.25 + 0.1 + 0.536), -90, pal, (1, 1, sy))
    kit("CurtainPanel_Right", u2b(w / 2 - 0.07, 2.58, 0.25 - 0.1 - 0.438), -90, pal, (1, 1, sy))
    head = (0.40, 1.30, -1.812)

    def facing(px, pz):
        return math.degrees(math.atan2(head[0] - px, head[2] - pz))

    for name, pos, mat in (("BedroomChair_WithClothes", (1.45, 0, 1.6), props), ("AlarmClock", (1.12, 0.54, -2.11), props)):
        path = os.path.join(PROPS, name + ".fbx")
        if os.path.exists(path):
            objs = import_fbx(path)
            for o in objs:
                if o.type == "MESH":
                    o.data.materials.clear()
                    o.data.materials.append(mat)
            place(objs, u2b(*pos), facing(pos[0], pos[2]))


def lights():
    """Dim warm morning, soft like the baked room: a warm fill, the beam through the curtain gap, the hall lamp."""
    scene = bpy.context.scene

    def light(name, kind, pos, energy, colour, size=0.5, rot=None):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = colour
        if kind == "AREA":
            ld.size = size
        elif kind in ("POINT", "SPOT"):
            ld.shadow_soft_size = size
        o = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(o)
        o.location = pos
        if rot is not None:
            o.rotation_euler = rot
        return o

    # Unity's MorningLight casts no shadows (the lamp shade's shadow would mark the ceiling).
    light("MorningFill", "POINT", u2b(0.6, 1.7, 0.5), 55, (1.0, 0.80, 0.58), 1.2).data.use_shadow = False
    light("CeilingBounce", "AREA", u2b(0.0, 2.3, -0.2), 35, (1.0, 0.80, 0.60), 2.6)
    # The beam through the gap: a spot outside the window (SunDirection (-1, -0.6, -0.45) in Unity).
    sd = u2b(-1.0, -0.6, -0.45).normalized()
    gap = u2b(2.03, 1.6, 0.25)
    spot = light("CurtainGapSun", "SPOT", gap - sd * 1.6, 260, (1.0, 0.78, 0.5), 0.05,
                 sd.to_track_quat("-Z", "Y").to_euler())
    spot.data.spot_size = math.radians(45)
    light("HallwayLight", "POINT", u2b(-1.0, 2.35, 3.3), 120, (1.0, 0.72, 0.42), 0.3)
    world = bpy.data.worlds.new("Room")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.42, 0.33, 0.25, 1)
    bg.inputs["Strength"].default_value = 0.18
    scene.world = world


def setup_render(res=(1600, 1600)):
    scene = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 48
    if hasattr(scene.eevee, "use_raytracing"):
        scene.eevee.use_raytracing = True
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.resolution_x, scene.render.resolution_y = res
    cam = bpy.data.cameras.new("Cam")
    co = bpy.data.objects.new("Cam", cam)
    scene.collection.objects.link(co)
    scene.camera = co
    return co


def shoot(cam, loc, look, path, fov=None, lens=None, res=None):
    scene = bpy.context.scene
    if res:
        scene.render.resolution_x, scene.render.resolution_y = res
    cam.location = Vector(loc)
    cam.rotation_euler = (Vector(look) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.clip_start = 0.02
    if fov is not None:
        cam.data.sensor_fit = "HORIZONTAL"
        cam.data.lens_unit = "FOV"
        cam.data.angle = math.radians(fov)
    else:
        cam.data.lens_unit = "MILLIMETERS"
        cam.data.lens = lens
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[partner] render", path)
    return path


def import_partner(staging=None):
    staging = staging or STAGING
    objs = import_fbx(os.path.join(staging, NAME + ".fbx"))
    mat = palette_material(os.path.join(staging, "PartnerAtlas.png"), "PartnerPreview_" + os.path.basename(
        os.path.dirname(staging)), closest=False)
    for o in objs:
        if o.type == "MESH":
            o.data.materials.clear()
            o.data.materials.append(mat)
    return [o for o in objs if o.type == "MESH"][0]


def preview():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam = setup_render()
    scene = bpy.context.scene
    shots = []

    # (a) The character alone on a neutral stage, under a soft warm key: front, side and three-quarter.
    partner = import_partner()   # in the bed's frame, the bed at the origin
    stage_objs = neutral_stage()
    centre = Vector((0.42, 0.22, 0.95))
    # Her facing on the bed plan (hips towards the trainee's chest), from the v1 seat so v1 and v2 share the cameras.
    f = (HIPS_FACE - CAMERA_SEAT).normalized()
    fwd = Vector((f.x, f.y, 0))
    left = Vector((-f.y, f.x, 0))
    for label, off in (("front", fwd * 2.6 + Vector((0, 0, 0.45))), ("side", left * 2.6 + Vector((0, 0, 0.35))),
                       ("three_quarter", (fwd + left * 0.9).normalized() * 2.6 + Vector((0, 0, 0.6)))):
        shots.append(shoot(cam, centre + off, centre, os.path.join(OUT, f"wife_alone_{label}.png"), lens=55,
                           res=(1200, 1200)))
    # The face at VR distance: from the trainee's eye, narrow crop (what a 0.9 m look shows).
    head = Vector(json.load(open(os.path.join(STAGING, "Partner.json")))["head_bed_blender"])
    shots.append(shoot(cam, EYE, head + Vector((0, 0, 0.04)), os.path.join(OUT, "wife_face_from_eye.png"), lens=70,
                       res=(1200, 1200)))
    for o in [partner] + stage_objs:
        bpy.data.objects.remove(o, do_unlink=True)

    # (b) In the bedroom, from the trainee's eye, VR-like 90 degree field of view.
    build_room()
    lights()
    partner = import_partner()
    partner.matrix_world = Matrix.Translation(u2b(*BED_POS_U)) @ partner.matrix_world
    bed_off = u2b(*BED_POS_U)
    eye = EYE + bed_off
    headw = head + bed_off
    res = (1800, 1800)
    fwd_room = Vector((0, -1, 0))   # the trainee faces the foot of the bed (Unity +z)

    def dir_at(yaw_left, pitch):
        y, p = math.radians(yaw_left), math.radians(pitch)
        d = Matrix.Rotation(y, 3, "Z") @ fwd_room   # +yaw turns towards +X: the trainee's left
        return (Vector((d.x * math.cos(p), d.y * math.cos(p), math.sin(p))))

    shots.append(shoot(cam, eye, eye + dir_at(0, 22), os.path.join(OUT, "wife_room_eye_open_up.png"), fov=90, res=res))
    shots.append(shoot(cam, eye, eye + dir_at(0, -5), os.path.join(OUT, "wife_room_ahead.png"), fov=90, res=res))
    shots.append(shoot(cam, eye, eye + dir_at(35, -5), os.path.join(OUT, "wife_room_glance_left.png"), fov=90, res=res))
    shots.append(shoot(cam, eye, headw - Vector((0, 0, 0.12)), os.path.join(OUT, "wife_room_look_left.png"), fov=90,
                       res=res))
    # v2: looking down-left from the eye at her legs on the duvet's roll (where v1 sank in).
    shots.append(shoot(cam, eye, LEGS_LOOK + bed_off, os.path.join(OUT, "wife_room_look_down_left.png"), fov=90,
                       res=res))
    shots.append(shoot(cam, u2b(1.3, 1.7, 1.9), u2b(-0.2, 0.8, -1.4), os.path.join(OUT, "wife_room_overview.png"),
                       fov=80, res=(1800, 1200)))
    contact_sheet(shots, os.path.join(OUT, "wife_contact_sheet.png"))


LEGS_LOOK = Vector((0.30, 0.0, 0.70))   # bed frame: her knees on the roll
CAMERA_SEAT = Vector((0.54, 0.25))      # the v1 seat: the neutral-stage cameras are placed from it in v1 and v2


def eye_dir(yaw_left, pitch):
    """From the trainee's eye: yaw to the left (towards her) and pitch, degrees; he faces the foot of the bed."""
    y, p = math.radians(yaw_left), math.radians(pitch)
    d = Matrix.Rotation(y, 3, "Z") @ Vector((0, -1, 0))
    return Vector((d.x * math.cos(p), d.y * math.cos(p), math.sin(p)))


def neutral_stage(bed=None):
    """A dark floor, the bed (palette colours, so the duvet reads), a soft warm key and a grey world."""
    scene = bpy.context.scene
    bed_ghost = kit(bed or bed_fbx(STAGING), Vector((0, 0, 0)), 0,
                    palette_material(os.path.join(BEDROOM, "BedroomPalette.png"), "BedroomPalette"))
    stage = bpy.data.objects.new("Stage", bpy.data.meshes.new("Stage"))
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=8)
    bm.to_mesh(stage.data)
    bm.free()
    scene.collection.objects.link(stage)
    stage.data.materials.append(plain("StageMat", (0.18, 0.17, 0.16)))
    key = bpy.data.lights.new("Key", "AREA")
    key.energy = 260
    key.size = 2.0
    key.color = (1.0, 0.9, 0.8)
    ko = bpy.data.objects.new("Key", key)
    scene.collection.objects.link(ko)
    ko.location = (-0.6, -2.0, 2.6)
    ko.rotation_euler = (Vector((0.45, 0.2, 1.0)) - ko.location).to_track_quat("-Z", "Y").to_euler()
    world = bpy.data.worlds.new("Studio")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.55, 0.57, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
    scene.world = world
    return [stage, ko] + bed_ghost


def compare():
    """v1 (left) and v2 (right) from the same cameras: side and front on the neutral stage (the v1 wife_alone_* views),
    then from the trainee's eye in the room: down-left at the legs and the full look left."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam = setup_render()
    versions = (("v3", V3_STAGING), ("v4", STAGING))
    shots = {}
    centre = Vector((0.42, 0.22, 0.95))
    f = (HIPS_FACE - CAMERA_SEAT).normalized()   # the v1 cameras, the same for both
    fwd = Vector((f.x, f.y, 0))
    left = Vector((-f.y, f.x, 0))
    for tag, staging in versions:
        stage_objs = neutral_stage(bed_fbx(staging))
        partner = import_partner(staging)
        for label, off in (("side", left * 2.6 + Vector((0, 0, 0.35))), ("front", fwd * 2.6 + Vector((0, 0, 0.45)))):
            shots[(label, tag)] = shoot(cam, centre + off, centre, os.path.join(OUT, f"cmp_{label}_{tag}.png"), lens=55,
                                        res=(1000, 1000))
        bpy.data.objects.remove(partner, do_unlink=True)
        for o in stage_objs:
            bpy.data.objects.remove(o, do_unlink=True)
    bed_off = u2b(*BED_POS_U)
    eye = EYE + bed_off
    for tag, staging in versions:
        before = set(bpy.data.objects)
        build_room(bed_fbx(staging))
        lights()
        partner = import_partner(staging)
        partner.matrix_world = Matrix.Translation(bed_off) @ partner.matrix_world
        head = Vector(json.load(open(os.path.join(staging, "Partner.json")))["head_bed_blender"]) + bed_off
        shots[("down_left", tag)] = shoot(cam, eye, LEGS_LOOK + bed_off, os.path.join(OUT, f"cmp_down_left_{tag}.png"),
                                          fov=90, res=(1000, 1000))
        shots[("look_left", tag)] = shoot(cam, eye, head - Vector((0, 0, 0.12)),
                                          os.path.join(OUT, f"cmp_look_left_{tag}.png"), fov=90, res=(1000, 1000))
        shots[("glance_left", tag)] = shoot(cam, eye, eye + eye_dir(35, -5), os.path.join(OUT, f"cmp_glance_left_{tag}.png"),
                                            fov=90, res=(1000, 1000))
        shots[("eye_open_up", tag)] = shoot(cam, eye, eye + eye_dir(0, 22), os.path.join(OUT, f"cmp_eye_open_up_{tag}.png"),
                                            fov=90, res=(1000, 1000))
        for o in [o for o in bpy.data.objects if o not in before]:
            bpy.data.objects.remove(o, do_unlink=True)
    views = ("side", "front", "down_left", "look_left", "glance_left", "eye_open_up")
    order = [shots[(view, tag)] for view in views for tag in ("v3", "v4")]
    contact_sheet(order, os.path.join(OUT, "wife_v3_v4.png"), cols=2, cell=800)


def contact_sheet(paths, out, cols=3, cell=900):
    imgs = [bpy.data.images.load(p) for p in paths]
    rows = math.ceil(len(imgs) / cols)
    W, H = cols * cell, rows * cell
    sheet = np.full((H, W, 4), 1.0, np.float32)
    for i, im in enumerate(imgs):
        w, h = im.size
        px = np.array(im.pixels[:], np.float32).reshape(h, w, 4)
        s = cell / max(w, h)
        nw, nh = int(w * s), int(h * s)
        ys = (np.arange(nh) / s).astype(int).clip(0, h - 1)
        xs = (np.arange(nw) / s).astype(int).clip(0, w - 1)
        small = px[ys][:, xs]
        r, c = i // cols, i % cols
        y0 = H - (r + 1) * cell + (cell - nh) // 2
        x0 = c * cell + (cell - nw) // 2
        sheet[y0:y0 + nh, x0:x0 + nw] = small
    img = bpy.data.images.new("Sheet", W, H, alpha=True)
    img.pixels.foreach_set(sheet.ravel())
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    print("[partner] sheet", out)


if __name__ == "__main__":
    if "build" in STAGES:
        build()
    if "preview" in STAGES:
        preview()
    if "compare" in STAGES:
        compare()
