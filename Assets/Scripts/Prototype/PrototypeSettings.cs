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
             "no limit, the film never does it itself (`one_more` waits too). False: slice 1, limits and assist.")]
    public bool waitForever = true;
    [Tooltip("Seconds into one wait before the hint (text and arrow) shows; it stays until the action is done.")]
    public float hintDelay = 6f;
    [Tooltip("Trainer escape: both index triggers held this long during a wait complete the action (as assisted), seconds.")]
    public float trainerEscapeHold = 2f;

    [Header("Walk mode (build contract slice 2, part B; DESIGN 11.5) [test]")]
    [Tooltip("Left thumbstick walking speed at full tilt on the slab, and once the head is past the slab edge (s > 0), m/s.")]
    public float walkSpeedSlab = 0.6f;
    public float walkSpeedPlank = 0.35f;
    [Tooltip("Thumbstick dead zone (both sticks), 0-1.")]
    public float stickDeadZone = 0.2f;
    [Tooltip("Seconds the stick walk takes to reach full speed or to stop (DESIGN 12.4: no ease longer than 0.2 s).")]
    public float walkEase = 0.15f;
    [Tooltip("Right thumbstick: snap turn angle, degrees; a flick past `snapTurnFlick` turns once, the stick re-arms below `snapTurnRearm`.")]
    public float snapTurnAngle = 30f;
    public float snapTurnFlick = 0.7f;
    public float snapTurnRearm = 0.3f;
    [Tooltip("Right thumbstick turns smoothly at smoothTurnSpeed (degrees per second) instead of snapping.")]
    public bool smoothTurn = false;
    public float smoothTurnSpeed = 60f;
    [Tooltip("Forward limit of s from the start, from the `step_on` cue and from the `one_more` cue, metres.")]
    public float walkForwardStart = 0.1f;
    public float walkForwardStepOn = 1.0f;
    public float walkForwardOneMore = 2.0f;
    [Tooltip("Backward limit of s, and the backward limit once `one_more` is done (nobody falls from the slab), metres.")]
    public float walkBackward = -1.5f;
    public float walkBackwardAfterOneMore = 0.6f;
    [Tooltip("Sideways limit |d| on the slab, and over the plank once s > walkNarrowFrom, metres.")]
    public float walkSideSlab = 0.75f;
    public float walkSidePlank = 0.35f;
    public float walkNarrowFrom = 0.15f;
    [Tooltip("Transparent walls at the active limits: height above the slab, metres; distance at which a wall starts to show.")]
    public float wallHeight = 2.5f;
    public float wallShowDistance = 0.25f;
    [Tooltip("Wall opacity with the head at the wall, and past it (reached over wallPastRamp metres past the wall).")]
    [Range(0f, 1f)] public float wallOpacityAt = 0.5f;
    [Range(0f, 1f)] public float wallOpacityPast = 0.8f;
    public float wallPastRamp = 0.1f;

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
