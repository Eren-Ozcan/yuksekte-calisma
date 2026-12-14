using UnityEngine;

/// <summary>Fall variants compared by the prototype (DESIGN 6.3, 13.4). The view is never rotated in any of them.</summary>
public enum FallVariant
{
    /// <summary>Short real fall (drop = g t^2 / 2), hard cut to black at `cut`.</summary>
    A,
    /// <summary>Black 80 ms after `kick`, sound only.</summary>
    B,
    /// <summary>The plank tips, the view sinks slowly and fades to black.</summary>
    C,
    /// <summary>
    /// The world vanishes at `kick`: the same drop as A through a dark grey void with only rain streaks rushing
    /// upward, hard cut at `cut` (user decision 2026-12-08).
    /// </summary>
    Void,
}

/// <summary>
/// Vertigo variants compared as videos (package 8, user's choice pending). All of them run on the same trigger and
/// ramps (DESIGN 12.6); the camera's field of view and the view itself never change in any of them (DESIGN 12.2).
/// </summary>
public enum VertigoVariant
{
    /// <summary>Everything below the slab plane stretches downward (1.0 to 1.6): the reference.</summary>
    Stretch,
    /// <summary>Everything below the slab translates down rigidly (9 m reads as 14 m); columns spanning it lengthen.</summary>
    Drop,
    /// <summary>
    /// Geometry dolly zoom: the street drops and widens about the trainee so its angular size stays the same; the
    /// depth grows (felt in stereo), the walls between slide toward it.
    /// </summary>
    DollyZoom,
    // 3 was BlurSway (peripheral blur, double image, swaying street): removed as a comfort risk (user decision
    // 2026-12-09). None keeps its value so saved settings still read the same.
    /// <summary>No vertigo effect.</summary>
    None = 4,
    /// <summary>
    /// Nothing moves: from `step_on` the surroundings sink into a near-black fog that slowly closes in around the
    /// plank, the gap and the street below, and breathes with the heartbeat (user request 2026-12-10, after the
    /// deforming variants showed their seams and got worse when looking around). Fixed to the world and driven by the
    /// timeline, so it looks the same wherever the trainee looks.
    /// </summary>
    DarkFog = 5,
}

/// <summary>How the film treats what the voice asks the trainee to do (docs/INTERACTION_PLAN.md, build contract slice 1).</summary>
public enum InteractionModel
{
    /// <summary>
    /// The voice waits at the end of a line for its action, a few seconds at most; then the film does it itself
    /// (user decision 2026-12-13). Nothing waits from `one_more` on.
    /// Slice 2: the voice waits until the action is done (waitForever), and this is walk mode: the trainee walks for
    /// real and by thumbstick inside transparent walls; nothing carries them (part B).
    /// </summary>
    VoiceWaits,
    /// <summary>
    /// The film as it was before the guided actions: nothing waits, the glide comes on the `step_on` cue. The way back
    /// if waiting feels wrong on the headset, and what the older tests run under.
    /// </summary>
    FixedFilm,
}

/// <summary>
/// Every tunable number of the prototype in one place (BUILD_BRIEF: "Numbers are starting values").
/// Names follow docs/DESIGN.md; the section is given in each header.
/// </summary>
[CreateAssetMenu(menuName = "Working at Height/Prototype Settings", fileName = "PrototypeSettings")]
public class PrototypeSettings : ScriptableObject
{
    /// <summary>The next vertigo variant in the comparison cycle (desktop V key, the trainer's switch); wraps round.</summary>
    public static VertigoVariant NextVertigo(VertigoVariant current)
    {
        var all = (VertigoVariant[])System.Enum.GetValues(typeof(VertigoVariant));
        int i = System.Array.IndexOf(all, current);
        return all[(i + 1) % all.Length];
    }

    [Header("Scene layout (DESIGN 5)")]
    [Tooltip("Height of the slab top above the street, metres.")]
    public float slabHeight = 9f;
    [Tooltip("Gap between the two slabs along the play axis, metres.")]
    public float gapWidth = 6f;
    [Tooltip("Distance from the start spot to the slab edge, metres.")]
    public float startToEdge = 0.6f;
    public float plankLength = 7.2f;
    public float plankWidth = 0.4f;
    public float plankThickness = 0.08f;

    [Header("Film mode glides (DESIGN 11.4, 12.4)")]
    [Tooltip("s target of the first glide (after step_on), metres past the edge.")]
    public float glide1Target = 0.5f;
    [Tooltip("s target of the second glide (after one_more).")]
    public float glide2Target = 1.5f;
    [Tooltip("Constant glide speed, m/s.")]
    public float glideSpeed = 0.4f;
    [Tooltip("Longest ease at start and end of a motion, seconds (DESIGN 12.4: no longer than 0.2 s).")]
    public float motionEase = 0.2f;

    [Header("Walk mode forced advance (DESIGN 11.5, 12.4)")]
    public float forcedAdvanceSpeed = 0.4f;
    public float forcedAdvanceMaxSpeed = 0.8f;

    [Header("Comfort vignette (DESIGN 12.4)")]
    [Tooltip("Vertical field of view of the open area while moving, degrees (about 60 % of the view).")]
    public float vignetteFovMoving = 85f;
    [Tooltip("Vertical field of view when not moving; large enough to be invisible.")]
    public float vignetteFovIdle = 150f;
    public float vignetteFalloffDegrees = 35f;
    [Tooltip("Seconds for the vignette to open again after the motion.")]
    public float vignetteTransition = 1f;
    [Tooltip("Seconds for the vignette to close when a motion starts. Short: the glides reach full speed in 0.2 s and the fall lasts 0.9 s, so a 1 s close left most of the motion unprotected.")]
    public float vignetteCloseTime = 0.2f;

    [Header("Street below (DESIGN 13.3)")]
    public float carIntervalMin = 6f;
    public float carIntervalMax = 10f;
    public float carSpeedMin = 6f;
    public float carSpeedMax = 12f;

    [Header("Film mode timing (DESIGN 11.4)")]
    [Tooltip("Seconds after `step_on` before the first glide starts.")]
    public float glide1Delay = 1.5f;
    [Tooltip("Seconds after `one_more` before the second glide starts.")]
    public float glide2Delay = 1.0f;
    [Tooltip("Horizontal head distance from the start position that dims the view with \"Yerinde kal\", metres.")]
    public float leaveSpotDistance = 0.5f;
    [Tooltip("Seconds for the leave-spot dimming to close or open.")]
    public float leaveSpotDimTime = 0.5f;

    [Header("Interaction (docs/INTERACTION_PLAN.md)")]
    [Tooltip("VoiceWaits: the voice waits at the end of a line for its action, then the film does it. FixedFilm: the film as it was, nothing waits.")]
    public InteractionModel interaction = InteractionModel.VoiceWaits;
    [Tooltip("VoiceWaits: seconds after the step onto the plank (done or assisted) before the scene carries the trainee on.")]
    public float stepGlideDelay = 0.4f;
    [Tooltip("VoiceWaits (slice 2, user decision 2026-12-13): the voice waits at the end of a line until the action is done; " +
             "no limit, the film never does it itself. `one_more` never waits (2026-12-22). False: slice 1, limits and assist.")]
    public bool waitForever = true;
    [Tooltip("Seconds into one wait before the hint (text and arrow) shows; it stays until the action is done.")]
    public float hintDelay = 6f;
    [Tooltip("Hint panel (slice 3, W1.1): distance along the head's forward, metres, and how far below the gaze line its " +
             "centre sits (along the panel's own down). [test]")]
    public float hintDistance = 1.5f;
    public float hintBelowGaze = 0.12f;
    [Tooltip("Seconds the hint panel takes to come most of the way after the head's yaw and pitch (smoothed, no head lock). [test]")]
    public float hintFollowLag = 0.35f;
    [Tooltip("The hint panel's pitch follows the head's pitch clamped to this range, degrees (up positive): looking far " +
             "down at the plank or up at the factory leaves it at the edge of the view, not in the floor or the sky. [test]")]
    public float hintPitchMin = -55f;
    public float hintPitchMax = 35f;
    [Tooltip("Hint arrow (slice 3, W1.2): its length, metres. [test]")]
    public float hintArrowLength = 0.3f;
    [Tooltip("A target within this angle of the gaze: the arrow sits under the text and points at it in 3D, degrees. [test]")]
    public float hintArrowNearAngle = 25f;
    [Tooltip("A target further off: the arrow sits on a circle of this angle round the gaze centre, on the target's side, " +
             "and points along the target's direction on the view plane, degrees. [test]")]
    public float hintArrowEdgeAngle = 20f;
    [Tooltip("Off-view arrow: how far it may tilt out of the view plane towards the target's depth, degrees (more and it " +
             "is seen end-on and stops reading as a direction). [test]")]
    public float hintArrowMaxTilt = 30f;
    [Tooltip("Off-view arrow: a target within this angle of straight behind has no usable side of its own on the view " +
             "plane; the arrow shows the side the trainee has turned less since the hint showed (as for `alone`), degrees. " +
             "Small: a target a few degrees off straight behind keeps its own side. [test]")]
    public float hintBehindCone = 2f;
    [Tooltip("Trainer escape: both index triggers held this long during a wait complete the action (as assisted), seconds.")]
    public float trainerEscapeHold = 2f;

    [Header("Harness: take it, look at it, put it back (build contract slice 3, W3)")]
    [Tooltip("`harness` is done once the harness has been held this long while the head looks within harnessLookAngle " +
             "of it, seconds (contract: 1.5 s). [test]")]
    public float harnessLookHold = 1.5f;
    [Tooltip("Looking at the held harness: the head's forward within this angle of its centre, degrees (contract: 30). [test]")]
    public float harnessLookAngle = 30f;
    [Tooltip("Take: the glove's or the hand's palm centre within this distance of the harness (the nearest point of its " +
             "own mesh box, turned with it), metres (contract 0.15; 0.2 since harness v3, 2026-12-17: a run took 19 s). [test]")]
    public float harnessReach = 0.2f;
    [Tooltip("Take with an input already held when the hand comes into reach (a grip squeezed on the way): it takes once " +
             "the hand has stayed in reach this long with that input still down, seconds. A fresh press takes at once. [test]")]
    public float harnessArriveHold = 0.3f;
    [Tooltip("Take with a tracked hand: index pinch strength over this (contract: 0.8). [test]")]
    public float harnessPinch = 0.8f;
    [Tooltip("A tracked hand lets go when its index pinch strength falls under this, so a pinch that wavers round 0.8 " +
             "does not drop the harness. [test]")]
    public float harnessPinchRelease = 0.5f;
    [Tooltip("Put back: let go with the harness's pivot within this distance of the pallet top (the nearest point of the " +
             "stack's top face), it settles back to its place there, metres (contract: 0.4). [test]")]
    public float harnessReturnDistance = 0.4f;
    [Tooltip("Put back: the settle to its pose on the pallets takes this long, seconds (contract: 0.3). [test]")]
    public float harnessSettleTime = 0.3f;
    [Tooltip("Let go over the gap it falls to the street and is hidden this long after it was let go, seconds (contract: 2). [test]")]
    public float harnessGoneAfter = 2f;
    [Tooltip("Held (harness v3): it hangs from the hand upright, its back turned towards the trainee and then this far " +
             "round about the vertical, so it reads as a 3D object, degrees. [test]")]
    public float harnessHeldTurn = 35f;
    [Tooltip("Held (harness v3), with the head known: its lower end leans this far towards the body's middle (about the " +
             "eye-to-palm heading, round the grip), so at a natural hold it hangs beside the forearm instead of behind it " +
             "from the eye (2026-12-22), degrees. 0: straight down. [test]")]
    public float harnessHeldLean = 20f;
    [Tooltip("Strap swing: velocity kept per second (damping, exponential); lower settles faster. [test]")]
    public float harnessStrapDamping = 5f;
    [Tooltip("Strap swing: pull of each strap point back to its hanging shape, per second. [test]")]
    public float harnessStrapStiffness = 2.5f;
    [Tooltip("Strap swing: each strap segment bends at most this far from the one above it, degrees (no folding, no flip). [test]")]
    public float harnessStrapBend = 40f;

    [Header("Walk mode (build contract slice 2, part B; DESIGN 11.5) [test]")]
    [Tooltip("Left thumbstick walking speed at full tilt on the slab, and once the head is past the slab edge (s > 0), m/s.")]
    public float walkSpeedSlab = 0.6f;
    public float walkSpeedPlank = 0.35f;
    [Tooltip("Left thumbstick (walk) dead zone, 0-1; also the snap turn's. The smooth turn has its own, turnDeadZone.")]
    public float stickDeadZone = 0.2f;
    [Tooltip("Seconds the stick walk takes to reach full speed or to stop (DESIGN 12.4: no ease longer than 0.2 s).")]
    public float walkEase = 0.15f;
    [Tooltip("Right thumbstick: snap turn angle, degrees; a flick past `snapTurnFlick` turns once, the stick re-arms below `snapTurnRearm`.")]
    public float snapTurnAngle = 30f;
    public float snapTurnFlick = 0.7f;
    public float snapTurnRearm = 0.3f;
    [Tooltip("Right thumbstick turns smoothly and continuously, like moving a mouse (build contract slice 3, W1.3; user " +
             "decision 2026-12-16). False: the snap turn of slice 2 (snapTurnAngle per flick).")]
    public bool smoothTurn = true;
    [Tooltip("Smooth turn rate at full deflection of the right stick, degrees per second. [test]")]
    public float smoothTurnSpeed = 90f;
    [Tooltip("Right thumbstick dead zone of the smooth turn, 0-1: no turn inside it (the walk keeps stickDeadZone). [test]")]
    public float turnDeadZone = 0.15f;
    [Tooltip("Smooth turn response past the dead zone: rate = smoothTurnSpeed * amount^turnCurve, amount 0-1 from the dead " +
             "zone to full deflection. 1 is linear; a little above 1 keeps small deflections gentle. [test]")]
    public float turnCurve = 1.2f;
    [Tooltip("Seconds the smooth turn rate takes from rest to full rate (and back), so the start and stop do not jerk. [test]")]
    public float turnEase = 0.1f;
    [Tooltip("Forward limit of s from the start, from the `step_on` cue and from the `one_more` cue, metres (user " +
             "feedback 2026-12-23: 2.0 and 3.5, were 1.0 and 2.0; the gap is gapWidth, 6 m).")]
    public float walkForwardStart = 0.1f;
    public float walkForwardStepOn = 2.0f;
    public float walkForwardOneMore = 3.5f;
    [Tooltip("Backward limit of s, and the backward limit once `one_more` is done (nobody falls from the slab), metres.")]
    public float walkBackward = -1.5f;
    public float walkBackwardAfterOneMore = 0.6f;
    [Tooltip("Sideways limit |d| on the slab, and over the plank once s > walkNarrowFrom, metres (plank: 0.45 since the " +
             "user feedback 2026-12-23, was 0.35).")]
    public float walkSideSlab = 0.75f;
    public float walkSidePlank = 0.45f;
    public float walkNarrowFrom = 0.15f;
    [Tooltip("Transparent walls at the active limits over the plank (none on the slab since 2026-12-23): height above the " +
             "slab, metres; distance at which a wall starts to show (0.10 since the user feedback 2026-12-23, was 0.25).")]
    public float wallHeight = 2.5f;
    public float wallShowDistance = 0.10f;
    [Tooltip("Wall opacity with the head at the wall, and past it (reached over wallPastRamp metres past the wall).")]
    [Range(0f, 1f)] public float wallOpacityAt = 0.5f;
    [Range(0f, 1f)] public float wallOpacityPast = 0.8f;
    public float wallPastRamp = 0.1f;

    [Header("Early fall (build contract slice 3, W4; VISION \"Early fall\")")]
    [Tooltip("Walk mode (VoiceWaits), before `kick`: the head further than this from the plank's rest line (|d|), over the " +
             "gap, for earlyFallDwell makes the trainee fall at once, metres (contract: 0.55 since 2026-12-23, was 0.45; 0.10 m past the plank's side " +
             "wall at walkSidePlank). Where the stick alone reaches further sideways (the slab part's corner over the gap, " +
             "s up to walkNarrowFrom plus the same 0.10 m), the threshold is that reach plus the same margin, so the stick can " +
             "never bring it (FilmDirector.EarlyFallSideAt). [test]")]
    public float earlyFallSide = 0.55f;
    [Tooltip("Early fall: the head must stay past earlyFallSide this long without a break, seconds (contract: 0.6). A lean " +
             "out to look down that comes back sooner is not a fall. [test]")]
    public float earlyFallDwell = 0.6f;
    [Tooltip("Early fall: over the gap means s past this (the slab edge is s = 0) and before gapWidth, metres (contract: 0.05). [test]")]
    public float earlyFallFromS = 0.05f;
    [Tooltip("Early fall: black (with the fall rush) for this long before the optional narrator line and the jump to the " +
             "`black` cue, seconds (contract: 2). [test]")]
    public float earlyFallBlack = 2f;

    [Header("Arms and walk-mode steps (build contract slice 3, W2.3, W2.4)")]
    [Tooltip("Arm (ArmRig): shoulder to elbow, metres (Tools/Blender/gloves.py UpperArm, nominal length of its unit mesh). [test]")]
    public float armUpper = 0.30f;
    [Tooltip("Arm: elbow to the glove's SleeveEnd, metres: the contract's 0.27 m to the wrist less the 0.078 m from the " +
             "wrist back to SleeveEnd (supervisor decision A, 2026-12-16; gloves.py Forearm). [test]")]
    public float armFore = 0.192f;
    [Tooltip("Arm: past its reach (after the shoulder's slide and the cuff's slide) it stretches up to this part of its length " +
             "(0.15 = 15 %); beyond the reach limit (ArmRig.ReachLimit) the sleeve ends short of the glove. The headset run of " +
             "2026-12-16 showed the hem hanging open beside the glove at 10 % and no slide. [test]")]
    public float armStretch = 0.15f;
    [Tooltip("Arm: a hand further than the arm's reach first draws the shoulder towards it by up to this much, metres (the " +
             "shoulder blade comes forward when one reaches); also how far the shoulder end gives way for a wrist past its limits. " +
             "0.09 (was 0.06, 2026-12-17): the controller pointing up at the end of the reach bent the wrist 57 degrees sideways, " +
             "47 now (geometry: the arm is straight there, so the elbow has no room). [test]")]
    public float armShoulderReach = 0.09f;
    [Tooltip("Arm: then the sleeve's hem may slide back along the glove's cuff by up to this much, metres, still over the " +
             "cuff (the glove's cuff runs on under the sleeve). [test]")]
    public float armCuffSlide = 0.04f;
    [Tooltip("Arm: the wrist's natural limits, degrees: flexion and extension (bend towards the palm or the back of the hand) " +
             "and side bend (towards the thumb or the little finger). The elbow is chosen on its circle so that the forearm " +
             "continues the hand's line within these. [test]")]
    public float armWristFlex = 60f;
    public float armWristSide = 25f;
    [Tooltip("Arm: the part of the hand's roll (about the forearm) that turns the forearm sleeve, 0-1. [test]")]
    [Range(0f, 1f)] public float armForearmTwist = 0.5f;
    [Tooltip("Arm: the way the elbow bends, in the body's axes for the right arm (x mirrored for the left): out, down and a " +
             "little back (gloves.py arm_ik). [test]")]
    public Vector3 armElbowPole = new Vector3(0.6f, -1f, -0.25f);
    [Tooltip("Walk mode (VoiceWaits): a boot steps once the body is further than this from the middle of the two boots, " +
             "any direction, metres. A lean to look down that stays inside it moves no boot (contract: about 0.2). [test]")]
    public float walkStepThreshold = 0.2f;
    [Tooltip("Walk mode: turning in place makes the boots step once the body faces this far from them, degrees (contract: about 35). [test]")]
    public float walkStepTurn = 35f;
    [Tooltip("Walk mode: seconds one step takes (heel off, swing, heel down), and the least pause between two steps; the " +
             "pause is skipped while the body is still past walkStepThreshold. [test]")]
    public float walkStepTime = 0.34f;
    public float walkStepPause = 0.1f;
    [Tooltip("Walk mode: a step lands this many seconds of the hips' motion ahead of the spot under the hips (the target " +
             "follows the hips during the swing, so this is the lead at landing), at most walkStepReach metres. The old target " +
             "added the step's own time as well and set boots about 0.3 m ahead at 0.5 m/s: the long diagonals. [test]")]
    public float walkStepLead = 0.2f;
    public float walkStepReach = 0.35f;
    [Tooltip("Walk mode: after steps, once the body stands still, a boot further than this from its spot under the body " +
             "(or turned more than 10 degrees from it) is brought there, metres. [test]")]
    public float walkStepSettle = 0.04f;
    [Tooltip("Walk mode body (headset run 2026-12-16: the body rocked side to side with the head): the hips follow the head " +
             "tightly along the way it travels and through this low-pass across it, seconds, so head sway and bob do not " +
             "rock the hips or make steps. [test]")]
    public float walkSwayFilter = 0.35f;
    [Tooltip("Walk mode body: standing, the hips stay over the boots and the torso leans towards the head for up to this " +
             "much of the head's offset from the boots, metres; past it the hips are drawn along (and the boots step). [test]")]
    public float walkLeanStand = 0.22f;
    [Tooltip("Walk mode body: the same allowance once the trainee is walking (the hips go with the head), metres. [test]")]
    public float walkLeanWalk = 0.04f;
    [Tooltip("Walk mode body: standing, the part of a lean the hips themselves go with (the rest is the torso's lean), 0-1. [test]")]
    [Range(0f, 1f)] public float walkHipFollow = 0.15f;
    [Tooltip("Walk mode body: the body (hips, torso, boots) faces at most this far from the head's heading, degrees; a " +
             "glance further turns it. [test]")]
    public float walkBodyTurnMax = 60f;
    [Tooltip("Walk mode body: a head turned further than this from the body for a while turns the body after it, degrees, " +
             "over walkBodyFollowTime seconds. A glance round does not turn the body or make steps. [test]")]
    public float walkBodyFollowFrom = 30f;
    public float walkBodyFollowTime = 0.8f;

    [Header("Fall (DESIGN 6.3, 13.4)")]
    public FallVariant fallVariant = FallVariant.A;
    public float gravity = 9.8f;
    [Tooltip("Variant B: seconds from `kick` to black.")]
    public float variantBBlackDelay = 0.08f;
    [Tooltip("Variant Void: the colour of the empty space the trainee falls through.")]
    public Color voidColour = new Color(0.1f, 0.1f, 0.11f);
    [Tooltip("Variant C: how far the view sinks, metres, and over how many seconds.")]
    public float variantCSink = 0.6f;
    public float variantCSinkTime = 2f;
    [Tooltip("Variant C: the fade to black takes the last this-many seconds of the sink.")]
    public float variantCFadeTime = 1f;
    [Tooltip("Variant C: how far the plank tips, degrees, and over how many seconds.")]
    public float variantCPlankTip = 25f;
    public float variantCPlankTipTime = 1.5f;

    [Header("Wake-up and end (DESIGN 4, 13.5)")]
    [Tooltip("Seconds after `wake` before the fade-in starts (after \"uyan\").")]
    public float wakeFadeDelay = 0.4f;
    [Tooltip("The eyes-opening fade-in, seconds: the bedroom and the intro use the same curve (DESIGN 13.5, 14: intro).")]
    public float wakeFadeTime = 1.2f;
    [Tooltip("Seconds the end holds before fading out, then the fade.")]
    public float endHold = 3f;
    public float endFade = 1f;
    [Tooltip("Seconds the \"Gözlüğü çıkarabilirsin\" text stays before Idle.")]
    public float endTextTime = 5f;

    [Header("Plank events (DESIGN 13.3)")]
    public float stepOnDip = 0.015f;
    public float oneMoreDip = 0.03f;
    public float dipTime = 0.25f;
    public float driftAmount = 0.01f;
    public float driftTime = 0.6f;
    public float slipAmount = 0.03f;
    public float slipTime = 0.12f;
    public float slipSettle = 0.4f;
    [Tooltip("Sideways offset left after the slip settles, metres.")]
    public float slipResidual = 0.008f;
    public float swaySideFrom = 0.01f;
    public float swaySideTo = 0.05f;
    [Tooltip("Sway rate, cycles per second.")]
    public float swayRateFrom = 0.8f;
    public float swayRateTo = 1.3f;
    [Tooltip("Rock about the plank's long axis, degrees.")]
    public float rockFrom = 1f;
    public float rockTo = 4f;
    public float joltSide = 0.08f;
    public float joltDown = 0.04f;
    public float joltTime = 0.1f;
    [Tooltip("Kick: the plank snaps sideways and rocks, throwing the trainee off, then holds. It never falls (user decision 2026-12-07).")]
    public float kickSide = 0.12f;
    public float kickRock = 6f;
    public float kickTime = 0.1f;

    [Header("Scripted events (DESIGN 13.2, 13.3)")]
    [Tooltip("Seconds after the head crosses the slab edge before grit rolls off the edge.")]
    public float gritDelay = 2f;
    [Tooltip("Seconds after `nobody` when the truck is under the plank (it starts earlier, on its way in along the streets).")]
    public float truckUnderPlank = 8f;
    [Tooltip("Seconds after `nobody`: gust, pedestrian under the plank.")]
    public float gustDelay = 7f;
    public float pedestrianDelay = 12f;
    [Tooltip("Lightning flash strength (added brightness) and the double flash gap, seconds.")]
    public float lightningStrength = 1.2f;
    public float doubleFlashGap = 0.25f;

    [Header("Intro (DESIGN 14: intro)")]
    [Tooltip("Seconds after `intro` before the distant lightning flash inside the fog.")]
    public float introFlashDelay = 2.4f;
    [Tooltip("Distant flash: how much of a near flash reaches the surfaces (the fog glows at full strength).")]
    public float introFlashSurface = 0.12f;
    [Tooltip("Seconds from the distant flash to its thunder hook (DESIGN 14: 1-2 s).")]
    public float introThunderDelay = 1.6f;
    [Tooltip("Seconds from the `plank` double flash to its thunder hook (DESIGN 13.2).")]
    public float plankThunderDelay = 2.0f;   // 47.5 s: into the pause after "tek sey bir kalas" (was mid-line at 1.8)
    [Tooltip("Lightning: brightness added to the fog colour (and the eye camera's background) at the flash peak.")]
    public float lightningFogGlow = 0.35f;

    [Header("Voices fog (DESIGN 14: voices, one_more)")]
    [Tooltip("Seconds after `voices` before the fog starts to close in, then how long it takes.")]
    public float voicesFogDelay = 0.8f;
    public float voicesFogCloseTime = 3f;
    [Tooltip("Closed-in linear fog, metres: the plank, the gap and the street below stay; the city and the OSB fade out.")]
    public float voicesFogStart = 7f;
    public float voicesFogEnd = 24f;
    [Tooltip("Seconds for the fog to open again at `one_more`.")]
    public float oneMoreFogOpenTime = 2.5f;

    [Header("Dark fog (vertigo variant DarkFog)")]
    [Tooltip("Linear fog when fully dark, metres from the eye: the street right below (about 10.7 m) stays readable.")]
    public float darkFogStart = 8f;
    public float darkFogEnd = 21f;
    [Tooltip("Fog and sky colour when fully dark.")]
    public Color darkFogColour = new Color(0.025f, 0.026f, 0.03f);
    [Tooltip("From `step_on` it reaches darkFogBase over this many seconds; from `sway` to `jolt` it goes on to full.")]
    public float darkFogRampTime = 25f;
    [Range(0f, 1f)] public float darkFogBase = 0.75f;
    [Tooltip("On each heartbeat the fog closes in by this part of its distances, then eases back.")]
    [Range(0f, 0.5f)] public float darkFogPulse = 0.08f;
    [Tooltip("Heartbeat pulse: seconds to close in, then the time constant of easing back.")]
    public float darkFogPulseAttack = 0.12f;
    public float darkFogPulseRelease = 0.45f;

    [Header("Trembling legs and rumble (DESIGN 14: sway, 12.8)")]
    [Tooltip("Leg tremble from `sway` to `jolt`, 0 to 1 of the full tremble; held until `kick`.")]
    public float trembleFrom = 0.3f;
    public float trembleTo = 1f;
    [Tooltip("Controller rumble amplitude (0-1) from `sway` to `jolt`, held until `kick`; only while a controller is held.")]
    public float swayRumbleFrom = 0.06f;
    public float swayRumbleTo = 0.2f;
    [Tooltip("Rumble frequency (OVRInput: 0-1; above 0.5 is the thin 320 Hz buzz on Touch controllers).")]
    public float rumbleFrequency = 1f;
    [Tooltip("Short pulse at the foot slip (DESIGN 13.3), amplitude and seconds.")]
    public float slipPulseAmplitude = 0.6f;
    public float slipPulseTime = 0.12f;

    [Header("Heartbeat hook (DESIGN 14: step_on..cut, wake) [test]")]
    [Tooltip("Beats per minute on the plank before the sway, at `jolt` (reached through the sway), and in the bedroom.")]
    public float heartRatePlank = 72f;
    public float heartRateJolt = 132f;
    public float heartRateBedroom = 58f;

    [Header("Seagull (DESIGN 14: must_cross)")]
    [Tooltip("Seconds after `must_cross` before the gull on the slab edge takes off.")]
    public float seagullDelay = 1.2f;

    [Header("Sound hooks (DESIGN 14)")]
    [Tooltip("Seconds after `nobody` for the sigh \"Ya, işte böyle\" (71.4 s): rain and wind dip.")]
    public float sighDelay = 15.5f;
    [Tooltip("Seconds after `wake` for the slippers walking away; the hallway light comes up with them.")]
    public float slippersDelay = 4.6f;   // 118.2 s: after "gec kaldin. Hadi" (was under it at 3.6)

    [Header("Plank creaks (placed on the narration's words, separated voice 2026-12-10)")]
    [Tooltip("Seconds after `step_on` (50.8 s) for each creak: 52.4 \"kalasin\" (weight on the plank), 53.3 \"cikiyorsun\" " +
             "(full weight), 54.7 \"cikmaman gerektigini\" (the plank settles).")]
    public float[] stepOnCreaks = { 1.6f, 2.5f, 3.9f };
    public float[] stepOnCreakVolumes = { 0.55f, 0.85f, 0.5f };
    [Tooltip("Seconds after `slippery` (76.3 s) for the foot slip (plank jolt, boot squeak, creak, haptic): 79.9 s " +
             "\"ayakkabinin alti kayiyor\".")]
    public float slipDelay = 3.6f;
    [Tooltip("Seconds after `one_more` (97.6 s) for each creak: 98.4 \"atiyorsun\" (the step lands), 99.8 " +
             "\"durduramiyorsun\" (still moving), 101.2 (the glide stops).")]
    public float[] oneMoreCreaks = { 0.8f, 2.2f, 3.6f };
    public float[] oneMoreCreakVolumes = { 0.85f, 0.6f, 0.7f };

    [Header("Bedroom light (DESIGN 14: wake, nightmare)")]
    [Tooltip("Seconds for the morning light through the curtain gap to come up at `nightmare`.")]
    public float morningLightFadeTime = 3f;
    [Tooltip("Seconds for the hallway light through the door left ajar to come up.")]
    public float hallwayLightFadeTime = 1.5f;

    [Header("Vertigo effect (DESIGN 12.6)")]
    [Tooltip("Which vertigo effect runs (package 8 comparison videos; desktop preview: V cycles). Stretch is the reference.")]
    public VertigoVariant vertigoVariant = VertigoVariant.DarkFog;   // user choice 2026-12-10: the only effect kept
    [Tooltip("Full stretch of everything below the slab (1.6: 9 m reads as about 14 m).")]
    public float vertigoMaxScale = 1.6f;
    [Tooltip("Scales the stretch: 0 turns the effect off, 1 is full.")]
    [Range(0f, 1f)] public float vertigoStrength = 1f;
    public float vertigoRampUp = 2.5f;
    public float vertigoRampDown = 4f;
    [Tooltip("Stretch area around the plank's centre: full stretch within the inner radius, none beyond the outer, metres. Keeps the surrounding buildings from visibly growing and shrinking.")]
    public float vertigoAreaInner = 8f;
    public float vertigoAreaOuter = 25f;
    [Tooltip("Gaze below the horizon that starts the stretch, and the gaze that releases it, degrees.")]
    public float vertigoLookDown = 45f;
    public float vertigoLookUp = 30f;
    [Tooltip("Drop and dolly zoom: how far the street goes down at full effect, metres (5: 9 m reads as about 14 m).")]
    public float vertigoDrop = 5f;
    [Tooltip("The trainee counts as on the plank past this s, metres.")]
    public float onPlankS = 0.15f;

    [Header("Session (DESIGN 4, 11.7, 12.5)")]
    [Tooltip("Seconds the trainee stands or sits still before the run starts.")]
    public float idleStillTime = 3f;
    [Tooltip("Head speed below which the trainee counts as still, m/s, and turn rate, deg/s.")]
    public float stillSpeed = 0.15f;
    public float stillTurnRate = 25f;
    [Tooltip("Below this head height the film-mode trainee is seated and gets a lift to standing eye height.")]
    public float seatedHeadHeight = 1.35f;
    public float standingEyeHeight = 1.65f;
    [Tooltip("Headset off for longer than this returns to Idle instead of resuming, seconds.")]
    public float pauseResumeWindow = 60f;
    [Tooltip("Fade back in when a paused run resumes, seconds (DESIGN 11.7).")]
    public float resumeFadeTime = 1f;
    [Tooltip("Mattress top below the head in bed (DESIGN 12.7), metres: sitting up against the pillow and the headboard.")]
    public float bedHeadAboveMattress = 0.75f;

    [Header("Prototype step 2 debug sequence")]
    [Tooltip("Seconds after start before the first glide when nobody presses a button.")]
    public float debugFirstGlideDelay = 8f;
    [Tooltip("Seconds after the first glide ends before the second glide.")]
    public float debugSecondGlideDelay = 8f;
    [Tooltip("Seconds on the plank before the demo resets to the start spot.")]
    public float debugResetDelay = 30f;
}
