using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Grey-box boots drawn under the head on the surface the trainee stands on (DESIGN 6.1, 12.5),
/// so that looking down shows feet on the plank. The body hangs under the neck pivot, not under the eyes, and faces
/// its own way: nodding or turning the head does not slide it (headset-free review 2026-12-13).
/// While the scene carries the trainee (a glide), the boots take careful single steps (6.1; user feedback 2026-12-10:
/// the old swinging walk cycle looked like an animation): a boot stays planted on the plank while the body passes
/// over it, then the trailing boot lifts (heel first), swings past the other and sets down heel first; one boot moves
/// at a time, with a short pause between steps. When the carrying stops, both boots come to stand under the body. Each boot stands on the surface under its own toe and heel (the slab or the plank's top).
/// Optional trouser legs ("LegLeft", "LegRight": a unit-length mesh along +y from the hem) run from each boot to a
/// hip joint under the body, and "Hips" sits on top; hip height follows the eye height (user feedback 2026-12-08:
/// the legs should show).
/// <see cref="Tremble"/> (DESIGN 14: sway) makes the boots and trouser legs tremble; only this stand-in shakes, the view,
/// the rig and the horizon never move (12.8).
///
/// Slice 3 (W2, docs/INTERACTION_PLAN.md): the torso is Torso_v5 (v8 kit: a jacket body with collar, same frame as v4) and is stretched from
/// the level eye height, so the shoulders stay put when the head nods (supervisor decision B); its shoulder points
/// (<see cref="ShoulderPoint"/>) carry the arms (<see cref="ArmRig"/>, posed at the end of each frame). In walk mode
/// (`VoiceWaits`, with the settings wired) the boots are planted in the world and step by the support distance
/// (<see cref="WalkSteps"/>, W2.4): real walking, the stick walk and turning in place all make steps; a lean that stays
/// inside the support distance does not. `FixedFilm` keeps the glide steps along the carry line (<see cref="StepFeet"/>).
/// </summary>
public class FeetStandIn : MonoBehaviour
{
    [SerializeField] Transform head;
    [Tooltip("The rig root: the feet stand on the rig's floor plane, which is the surface under the trainee.")]
    [SerializeField] Transform rig;
    [Tooltip("The seated lift raises the rig, not the floor: the feet subtract it so they stay on the surface (DESIGN 12.5).")]
    [SerializeField] RigPlacement placement;
    [Tooltip("How far behind the eyes the feet sit with the head held level, metres (the eyes are in front of the body's centre).")]
    [SerializeField] float backOffset = 0.12f;
    [Tooltip("Height of the walking surface above the rig floor, e.g. the plank thickness.")]
    public float surfaceOffset = 0f;
    [Tooltip("The plank: over its footprint the boots stand on its top face (it lies on the slab, so its top is the " +
             "plank thickness above the rig floor) and follow its sway and kick. Audit 2026-12-09: boots sank 8 cm.")]
    [SerializeField] Transform plank;
    Bounds plankBounds;
    bool hasPlankBounds;
    [Tooltip("How far past the body a boot sets down, metres, and how high it lifts. Small: boots set far ahead of the " +
             "hips made the legs slant and, looking down, the trainee seemed to lie rather than stand (user, 2026-12-10).")]
    [SerializeField] float stepAhead = 0.06f;
    [SerializeField] float footLift = 0.06f;
    [Tooltip("Seconds a step takes, and the least pause between two steps.")]
    [SerializeField] float stepTime = 0.55f;
    [SerializeField] float stepPause = 0.2f;
    [Tooltip("Full tremble: boot shake, metres, and its rate, shakes per second (DESIGN 14: sway).")]
    [SerializeField] float trembleAmplitude = 0.006f;
    [SerializeField] float trembleRate = 9f;
    [Tooltip("Walk mode (VoiceWaits) and its step numbers (slice 3, W2.4). Without it the glide steps of FixedFilm.")]
    [SerializeField] PrototypeSettings settings;
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    [Tooltip("The torso's and the sleeves' material awake in the bedroom: the jacket's palette in pyjama cloth.")]
    [SerializeField] Material pyjamas;
    [SerializeField] Material pyjamaTrousers;
    /// <summary>The head (the eye camera) the body stands under.</summary>
    public Transform Head => head;

    [Tooltip("How far the head turns before the body turns with it, degrees. The body used to face wherever the head " +
             "looked, so looking to the side turned the boots across the plank (user, 2026-12-10).")]
    [SerializeField] float headTurn = 50f;
    [Tooltip("How fast the body turns back to face along the scene (the plank, the bed) once the head lets it, degrees " +
             "per second. Without it a glance over the shoulder left the boots across the plank for the rest of the film.")]
    [SerializeField] float turnBack = 60f;
    Vector3 bodyForward, sceneForward;
    Quaternion lastRigRotation = Quaternion.identity;
    // Walk mode: the placement's re-placement count and turn shift seen last frame (a stick turn is not a re-placement).
    int lastPlacements;
    Vector3 lastTurnShift;
    // The way the scene carries the trainee (world, and in the body's own axes): planted boots stay on that line.
    Vector3 carry = Vector3.forward, carryLocal = Vector3.forward;
    bool initialized;

    const float HemHeight = 0.13f;     // trouser hem above the sole bottom (Tools/Blender/boots.py LEG_BOTTOM)
    const float HemBack = 0.09f;       // hem centre behind the boot centre
    const float HipJointX = 0.10f;
    const float HipJointBack = 0.02f;  // hip joints behind the root (the root is 0.12 m behind the eyes)
    const float HipsBack = 0.04f;
    /// <summary>Sideways margin of the plank footprint: half the stance plus half a boot.</summary>
    public const float FootprintMargin = 0.15f;
    // The standing height eases between the plank's top and the floor over these bands (metres) at the footprint's
    // side and across the plank's end, so a lean or a sway never pops the body by the plank's thickness.
    const float EdgeBand = 0.10f, EndBand = 0.08f;

    Transform left, right, legLeft, legRight, hips, torso;
    Vector3 leftRest, rightRest;
    Quaternion leftRestRotation, rightRestRotation;
    Vector3 lastRigPosition;
    float walkWeight;
    // Distance carried so far, and each boot's planted spot on that same line (0 left, 1 right).
    float travelled;
    readonly float[] footAt = new float[2];
    // The boot in the air (-1: none), its start and target spots and its progress 0..1.
    int stepping = -1;
    float stepFrom, stepTo, stepProgress, sinceStep = 10f;
    const float BootHalfLength = 0.13f;

    /// <summary>Trembling legs, 0 still to 1 full (set by the film from `sway` to `kick`).</summary>
    public float Tremble { get; set; }
    float trembleClock;

    bool hidden;
    /// <summary>
    /// Hides the boots, legs and torso (from the kick to the black: user feedback 2026-12-10, the upright legs falling
    /// under the view looked wrong). The pose keeps running, so they come back in place.
    /// </summary>
    public bool Hidden
    {
        get => hidden;
        set
        {
            hidden = value;
            ShowParts();
        }
    }

    Transform bed;
    readonly Dictionary<Renderer, Material> workClothes = new Dictionary<Renderer, Material>();
    /// <summary>
    /// Awake in the bedroom (user feedback 2026-12-24: the work clothes stayed on after waking): the torso and the sleeves
    /// in pyjama cloth, no boots, and the legs along the mattress under the duvet from <paramref name="spot"/> (its position on
    /// the mattress top under the head, +z to the foot of the bed). Null: the work clothes, standing. Set by the film.
    /// </summary>
    public void SitInBed(Transform spot)
    {
        // The skinned legs copy the straight legs' material when they are built: built first, in the work trousers.
        Init();
        BuildKnees();
        bed = spot;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            Material worn = r.name.StartsWith("Leg") ? pyjamaTrousers : pyjamas;
            if (worn == null || IsStandingPart(r)) continue;
            if (!workClothes.ContainsKey(r)) workClothes[r] = r.sharedMaterial;
            r.sharedMaterial = InBed ? worn : workClothes[r];
        }
        ShowParts();
    }

    /// <summary>Sitting in the bed, in pyjamas (<see cref="SitInBed"/>).</summary>
    public bool InBed => bed != null;

    /// <summary>The parts that do not show in bed: the boots, and the trouser seat with its belt.</summary>
    static bool IsStandingPart(Renderer r) => r.name.StartsWith("Boot") || r.name == "Hips";

    void ShowParts()
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !hidden && !(InBed && IsStandingPart(r));
    }

    /// <summary>0 standing, 1 stepping.</summary>
    public float WalkWeight => walkWeight;
    public Transform LeftBoot => left;
    public Transform RightBoot => right;

    void Awake() => Init();

    void Init()
    {
        // Once, as soon as the rig is known: where the rig stands and the way the scene faces.
        if (!initialized && rig != null)
        {
            initialized = true;
            lastRigPosition = rig.position;
            lastRigRotation = rig.rotation;
            // The body starts facing the way the scene faces (along the plank), whichever way the head looks.
            sceneForward = bodyForward = Vector3.ProjectOnPlane(rig.forward, Vector3.up).normalized;
        }
        // The parts are looked up until they are there (a body can be given its boots after it is created).
        if (left != null) return;
        left = transform.Find("BootLeft");
        right = transform.Find("BootRight");
        legLeft = transform.Find("LegLeft");
        legRight = transform.Find("LegRight");
        hips = transform.Find("Hips");
        torso = transform.Find("Torso");
        if (left != null) { leftRest = left.localPosition; leftRestRotation = left.localRotation; }
        if (right != null) { rightRest = right.localPosition; rightRestRotation = right.localRotation; }
    }

    void LateUpdate() => Follow(Time.deltaTime);

    ArmRig arms;
    bool armsLooked;

    /// <summary>Eyes above and ahead of the neck pivot, metres (the head model of the Oculus SDK).</summary>
    public const float NeckToEyeUp = 0.075f, NeckToEyeForward = 0.0805f;

    /// <summary>One frame: places the body under the head and poses boots and legs. Public for tests.</summary>
    public void Follow(float dt)
    {
        Init();
        Vector3 heading = HeadYawForward(head.forward, head.up);
        // The rig turns when the scene is placed anew around the head (RigPlacement, in the black). The head then
        // faces along the plank or the bed, and so does the body: a facing kept from before the turn left the boots up
        // to 50 degrees across the plank for the whole run.
        // In walk mode the right thumbstick also turns the rig (slice 2 B1): that is the trainee turning, so the body and
        // the way it settles back to turn with it.
        if (rig.rotation != lastRigRotation)
        {
            bool stickTurn = placement != null && placement.Placements == lastPlacements;
            if (stickTurn)
            {
                Quaternion turn = rig.rotation * Quaternion.Inverse(lastRigRotation);
                bodyForward = Flat(turn * bodyForward, heading);
                sceneForward = Flat(turn * sceneForward, heading);
                // Walk mode: the filtered body points turn with the trainee about the head (the boots stay planted).
                Vector3 pivot = head.position;
                bodyPoint = pivot + turn * (bodyPoint - pivot);
                hipPoint = pivot + turn * (hipPoint - pivot);
                lastNeckPoint = pivot + turn * (lastNeckPoint - pivot);
                travelVelocity = turn * travelVelocity;
                quickVelocity = turn * quickVelocity;
            }
            else sceneForward = bodyForward = heading;
            lastRigRotation = rig.rotation;
        }
        if (placement != null) lastPlacements = placement.Placements;
        bool walkMode = WalkMode;
        Vector3 facing = walkMode ? WalkFacing(heading, dt) : BodyForward(heading, dt);

        // Under the neck, a little behind it along the body's own facing. Placed behind the eyes along the head's
        // facing, the whole body slid forward by a hand's width on every nod and sideways with every turn of the head.
        Vector3 neck = head.position - head.forward * NeckToEyeForward - head.up * NeckToEyeUp;
        Vector3 position = neck - facing * (backOffset - NeckToEyeForward);
        float floor = rig.position.y + surfaceOffset - (placement != null ? placement.Lift : 0f);
        // From the kick on (any drop) the boots go down with the rig from the first frame.
        bool falling = placement != null && placement.Drop > 0f;
        // Walk mode: the hips are not bolted under the neck (headset run 2026-12-16: every sway of the head rocked the
        // whole body and set the boots stepping one way then the other). They follow a filtered body point and stay over
        // the boots while the trainee stands, the torso leaning to the head (WalkHips).
        bool reseat = false;
        if (walkMode)
        {
            // The level eye's height (the neck's: a nod is left out) carries the gait's bob.
            TrackBob(neck.y + NeckToEyeUp, dt);
            reseat = WalkReseat(position, falling, dt);
            if (reseat && !falling)
            {
                // Seated anew (start, re-placement, a jump): the body faces the head's way.
                bodyForward = sceneForward = heading;
                facing = heading;
                position = neck - facing * (backOffset - NeckToEyeForward);
            }
            position = WalkHips(position, reseat, dt);
        }
        position.y = falling ? floor : SurfaceY(plank, PlankBounds(), position, floor);
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));

        // Horizontal rig speed: the scene's carrying moves the rig forward (the fall's slip is unseen: the body is hidden).
        // In walk mode the left thumbstick moves it too, and the boots step with it; a turn of the right stick swings the
        // rig root round the head without moving the trainee, so that part is left out.
        Vector3 delta = rig.position - lastRigPosition;
        lastRigPosition = rig.position;
        if (placement != null)
        {
            delta -= placement.TurnShift - lastTurnShift;
            lastTurnShift = placement.TurnShift;
        }
        delta.y = 0f;
        float speed = dt > 0f ? delta.magnitude / dt : 0f;
        if (speed > 0.05f && speed < 3f) carry = delta.normalized;
        carryLocal = transform.InverseTransformDirection(carry);
        if (walkMode) WalkSteps(position, facing, floor, falling, reseat, dt);
        else
        {
            planted = false;
            StepFeet(speed, dt);
            if (!falling) { StandOnSurface(left, position.y, floor); StandOnSurface(right, position.y, floor); }
        }
        ApplyTremble(dt);
        // Hips from the neck's height (the eye height of a level head): a nod lowers the eyes by 15 cm, not the hips.
        PoseLegs(neck.y + NeckToEyeUp - position.y, head.position.y - position.y);
        // The torso leans from the hips to the neck (a lean of the head is a lean of the body, not a slide of the hips).
        LeanTorso(neck, walkMode ? heading : Vector3.zero);
        // The arms last, from this frame's shoulders (slice 3, W2.3).
        if (!armsLooked) { arms = GetComponent<ArmRig>(); armsLooked = true; }
        if (arms != null) arms.Pose(this);
    }

    // ---- Walk mode steps (slice 3, W2.4) ----

    /// <summary>Walk mode: the settings say VoiceWaits. Then the boots are planted in the world and step by support distance.</summary>
    public bool WalkMode => settings != null && settings.interaction == InteractionModel.VoiceWaits;

    // Each boot's planted spot in the world (x, z; y is the surface under it) and its yaw, degrees (0 left, 1 right).
    readonly Vector3[] plantedAt = new Vector3[2];
    readonly float[] plantedYaw = new float[2];
    bool planted;
    int walkPlacements = -1;
    // The boot in the air (-1: none), its start and end spots and yaws, its progress 0..1, and the time since a step ended.
    int walkStepping = -1, lastStepped = 1;
    // The step in the air is a settle step: it aims at SettleCentre, without the lead.
    bool walkSettling;
    Vector3 walkFrom, walkTo;
    float walkFromYaw, walkToYaw, walkProgress, walkSince = 10f;
    // Steps were taken and both boots are not yet back under the body: once it stands still they are brought there.
    bool settlePending;
    // The middle of the boots' rest spots under the body last frame, its smoothed speed, and how long it has stood still.
    Vector3 lastStance, stanceVelocity;
    float stillFor, bodyStillFor;

    // Walk-mode step geometry and filtering (not tuning values, so not in the settings): the body counts as standing below
    // StillSpeed (m/s) held for StillTime (s), its speed smoothed over SpeedSmoothing (s); a move faster than JumpSpeed
    // (m/s) is a jump of the rig (re-placement, fall), not walking; a boot is "turned off" its spot past SettleYaw
    // (degrees); YawWeight (metres per degree) adds a boot's turn to its distance when choosing which boot steps, and two
    // boots within EvenMargin (m) count as even; a body moving within ~45 degrees of square to its facing walks sideways.
    const float StillSpeed = 0.05f, StillTime = 0.15f, SpeedSmoothing = 0.15f, JumpSpeed = 3f, SettleYaw = 10f;
    const float YawWeight = 0.003f, EvenMargin = 0.05f, SidewaysDot = 0.7f;

    static float Yaw(Vector3 flat) => Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;

    // ---- Walk mode body: hips, facing, torso lean (headset run 2026-12-16) ----

    // The filtered body point (under the neck, head sway taken out), the hips, the raw point under the neck last frame,
    // its travel velocity (smoothed) and how much the trainee is walking (0 standing, 1 walking).
    Vector3 bodyPoint, swayPoint, hipPoint, lastNeckPoint, travelVelocity, quickVelocity, lastHeading;
    const float QuickSmoothing = 0.12f;
    float walking, headSteady, headRate;
    // The head holds its heading below SteadyRate (degrees per second); after SteadyAfter seconds the body's dead zone
    // starts to shrink, gone after twice that, and the follow speeds up to SettledTime (s). Walking within WalkAlign degrees of the heading turns the body to the way
    // it goes over AlignTime seconds.
    // The body point counts as walking away from the boots past WalkFrom metres from their middle.
    const float WalkFrom = 0.22f;
    const float SteadyRate = 10f, SteadyAfter = 0.8f, SettledTime = 0.35f, WalkAlign = 40f, AlignTime = 0.3f, AlignSpeed = 0.2f;
    const float FastTurnFrom = 120f, FastTurnFull = 200f, FastTurnMax = 40f;
    // The chest turns TwistPart of the head's turn off the body, at most TwistMax degrees (the thoracic spine's twist).
    const float TwistPart = 0.5f, TwistMax = 30f;
    // Travel faster than this (m/s) counts as travel for the filter's along/across split; the travel velocity is smoothed
    // over TravelSmoothing (s); along the travel the body point follows within AlongTime (s), standing within StandTime;
    // the hips are eased over HipTime (s). The torso leans at most MaxLean degrees: a person looking down bends mostly
    // the neck (35 looked hunched over in the probe, 2026-12-17); the rest of the way to the head is the unseen neck.
    const float TravelSpeed = 0.08f, TravelSmoothing = 0.5f, AlongTime = 0.05f, StandTime = 0.15f, HipTime = 0.08f, MaxLean = 13f;
    // Once walking, it keeps walking while the body point travels faster than WalkKeepFrom (fully at WalkKeepFull), m/s.
    // The hips stand at most HipAhead (m) ahead of the point under the neck along the body's facing.
    const float WalkKeepFrom = 0.06f, WalkKeepFull = 0.15f, HipAhead = 0.03f, HipCatchUp = 0.5f, HipReach = 0.31f, HipReachSwing = 0.32f;

    /// <summary>The hips' point on the ground plane this frame (walk mode), world. Public for tests.</summary>
    public Vector3 HipPoint => hipPoint;
    /// <summary>The filtered body point (walk mode), world. Public for tests.</summary>
    public Vector3 BodyPoint => bodyPoint;

    /// <summary>
    /// Walk mode: the body seats anew (both boots under it, the filters reset) at the start, after a re-placement, a jump
    /// of the rig (faster than JumpSpeed: re-placement, the fall) and while falling.
    /// </summary>
    bool WalkReseat(Vector3 neckPoint, bool falling, float dt)
    {
        bool replaced = placement != null && placement.Placements != walkPlacements;
        if (placement != null) walkPlacements = placement.Placements;
        Vector3 flat = new Vector3(neckPoint.x, 0f, neckPoint.z);
        bool jump = planted && dt > 0f && (flat - lastNeckPoint).magnitude / dt >= JumpSpeed;
        return !planted || replaced || jump || falling;
    }

    static float Ease(float dt, float time) => time <= 0f ? 1f : 1f - Mathf.Exp(-dt / time);

    /// <summary>
    /// Walk mode hips (headset verdict 2026-12-16): from the point under the neck, (1) a body point that follows it tightly
    /// along the way it travels and through walkSwayFilter across it, so head sway and bob are taken out; (2) the hips:
    /// standing they stay over the boots, going with only walkHipFollow of the body point's offset from them while the
    /// torso leans the rest, up to walkLeanStand; past that, and once walking (the allowance shrinks to walkLeanWalk),
    /// they are drawn along behind the body point. The boots step for the hips, so a lean or a sway makes no step.
    /// </summary>
    Vector3 WalkHips(Vector3 neckPoint, bool reseat, float dt)
    {
        var c = settings;
        Vector3 raw = new Vector3(neckPoint.x, 0f, neckPoint.z);
        if (reseat || dt <= 0f || left == null || right == null)
        {
            bodyPoint = swayPoint = hipPoint = lastNeckPoint = raw;
            travelVelocity = quickVelocity = Vector3.zero;
            walking = 0f;
            return new Vector3(raw.x, neckPoint.y, raw.z);
        }
        travelVelocity = Vector3.Lerp(travelVelocity, (raw - lastNeckPoint) / dt, Ease(dt, TravelSmoothing));
        // The same over a short time, to notice setting off at once.
        quickVelocity = Vector3.Lerp(quickVelocity, (raw - lastNeckPoint) / dt, Ease(dt, QuickSmoothing));
        lastNeckPoint = raw;
        float speed = travelVelocity.magnitude;
        // Two stages of the same filter (a second-order low-pass across the travel): a 0.9 Hz sway of 3 cm comes through
        // as about 6 mm.
        swayPoint = Follow(swayPoint, raw, speed, dt);
        bodyPoint = Follow(bodyPoint, swayPoint, speed, dt);

        Vector3 feetMiddle = (left.position + right.position) * 0.5f;
        feetMiddle.y = 0f;
        Vector3 d = bodyPoint - feetMiddle;
        float offset = d.magnitude;
        // Walking: travelling, and further from the boots than a sway or a lean to look down goes (the headset run swayed
        // the head 0.18 m to each side at about 0.4 Hz, as fast as a slow walk: speed alone cannot tell them apart).
        float target = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.25f, speed)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkFrom, WalkFrom + 0.1f, offset));
        // Setting off forward (the way the body faces) counts sooner, past a lean's reach (0.15 m): waiting for the full
        // gate held the hips back until the head was 0.4 m ahead, and the first step left the other boot 0.35 m behind.
        // Backwards as well (user verdict 2026-12-20: stepping back, the hips stayed over the boots 0.2 m ahead of the neck
        // and the jacket filled the view; a sway goes across the facing, so it still never counts).
        Vector3 facingNow = new Vector3(bodyForward.x, 0f, bodyForward.z);
        float quick = quickVelocity.magnitude;
        float wayAngle = facingNow.sqrMagnitude > 1e-6f && quick > 1e-4f ? Vector3.Angle(quickVelocity, facingNow) : 90f;
        if (quick > AlignSpeed && (wayAngle < WalkAlign || wayAngle > 180f - WalkAlign))
            target = Mathf.Max(target, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.155f, 0.185f, offset)));
        // Once walking, the trainee walks on while the body point travels: in a steady gait the boots keep up with the hips,
        // so the offset gate read 0 and the hips trailed the neck by 0.2 m (probe legs0), the boots with them.
        if (walking > 0.5f) target = Mathf.Max(target, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkKeepFrom, WalkKeepFull, speed)));
        walking = Mathf.MoveTowards(walking, target, dt / 0.2f);
        float allowance = Mathf.Lerp(c.walkLeanStand, c.walkLeanWalk, walking);
        float k = Mathf.Clamp01(c.walkHipFollow);
        Vector3 hipTarget = offset * (1f - k) <= allowance || offset < 1e-5f ? feetMiddle + d * k : bodyPoint - d / offset * allowance;
        // Walking, the hips hang walkLeanWalk behind the body point along the travel, not along the line from the boots'
        // middle: in a steady gait that middle is near the body point and the line swings to the side with every step
        // (the hips swayed 3 cm: Slice3BodyTests straight walk).
        // Walking forward or back only (ForwardPart): a side-step keeps the rule above, or its hips surge with the head and
        // stop dead when it stops, before the trailing boot steps (Slice3BodyTests side-step and sideways walk).
        float forward = ForwardPart(speed);
        if (walking > 0f && forward > 0f)
            hipTarget = Vector3.Lerp(hipTarget, bodyPoint - travelVelocity / speed * c.walkLeanWalk, walking * forward);
        // Walking, the filters' lag along the travel is made up (the hips are not dragged behind the head), from the quick
        // velocity walking forward or back: the slow one carried the hips on past a stop. Sideways from the slow one, as
        // before (from the quick one a side-step's hips stopped dead before the trailing boot stepped).
        hipTarget += Vector3.Lerp(travelVelocity, quickVelocity, forward) * (2f * AlongTime + HipTime) * walking;
        // The hips never burst ahead faster than the trainee travels (a lean turning into a walk eased them in at 0.8 m/s).
        Vector3 hipStep = (hipTarget - hipPoint) * Ease(dt, HipTime);
        // Walking they may close up on the body point HipCatchUp faster along the travel (at 0.08 m/s they took 2.5 s to
        // come back from 0.27 m behind the neck after setting off: probe legs1); across it as before (no hip sway).
        float limit = (speed * 1.1f + 0.08f) * dt;
        if (speed > 1e-4f && walking > 0f)
        {
            Vector3 way = travelVelocity / speed;
            float along = Vector3.Dot(hipStep, way);
            Vector3 sideways = Vector3.ClampMagnitude(hipStep - way * along, limit);
            float extra = HipCatchUp * walking * forward * dt;
            hipPoint += Vector3.ClampMagnitude(sideways + way * Mathf.Clamp(along, -limit, limit + extra), limit + extra);
        }
        else hipPoint += Vector3.ClampMagnitude(hipStep, limit);
        // Never ahead of the point under the neck by more than HipAhead along the body's facing (user verdict 2026-12-20:
        // the jacket came in front of the eyes): a person leans forward to look down, the hips back, not the other way.
        // Stepping back, stopping with the boots ahead or a crouch over them, the hips held over the boots up to 0.2 m
        // ahead of the neck and the torso stood in the view (probe legs0: backward, recorded 23 s). Over the limit the
        // hips go with the neck and the boots step after them.
        Vector3 bodyWay = bodyForward;
        bodyWay.y = 0f;
        if (bodyWay.sqrMagnitude > 1e-6f)
        {
            bodyWay.Normalize();
            float ahead = Vector3.Dot(hipPoint - raw, bodyWay);
            if (ahead > HipAhead) hipPoint -= bodyWay * (ahead - HipAhead);
        }
        // A planted boot is never further than HipReach from the hips (on the ground): setting off, the hips catching up ran
        // 0.43 m past the boot still planted while the first one swung (a long diagonal; Slice4GaitTests).
        if (!reseat && planted)
        {
            for (int foot = 0; foot < 2; foot++)
            {
                // The boot in the air too, where it was drawn last frame, with a little more room: its swing starts
                // slowly (smoothstep) while the hips go on.
                Vector3 at = walkStepping == foot ? (foot == 0 ? left : right).position : plantedAt[foot];
                float reach = walkStepping == foot ? HipReachSwing : HipReach;
                Vector3 fromBoot = hipPoint - new Vector3(at.x, 0f, at.z);
                fromBoot.y = 0f;
                if (fromBoot.magnitude > reach) hipPoint = new Vector3(at.x, hipPoint.y, at.z) + fromBoot.normalized * reach;
            }
        }
        // The hips stay between the boots: on one foot MidlineGap inside the planted boot, on both at least 0.02 m inside a
        // boot (a boot within CrossedGap steps out, CrossedFoot). Hurrying sideways while the other boot swung, they passed over the
        // planted one and the legs crossed (side-step, 2026-12-17).
        Vector3 across = Vector3.Cross(Vector3.up, bodyForward);
        if (!reseat && planted && across.sqrMagnitude > 1e-6f
            && (walkStepping >= 0 || Vector3.Dot(plantedAt[1] - plantedAt[0], across) > 0f))
        {
            across.Normalize();
            for (int foot = 0; foot < 2; foot++)
            {
                if (walkStepping == foot) continue;
                float gap = walkStepping >= 0 ? MidlineGap : 0.02f;
                float bootX = Vector3.Dot(plantedAt[foot] - hipPoint, across);
                if (foot == 0 && bootX > -gap) hipPoint += across * (bootX + gap);
                else if (foot == 1 && bootX < gap) hipPoint -= across * (gap - bootX);
            }
        }
        return new Vector3(hipPoint.x, neckPoint.y, hipPoint.z);
    }

    /// <summary>One stage of the body point's filter: tight along the travel, walkSwayFilter across it, StandTime standing.</summary>
    Vector3 Follow(Vector3 point, Vector3 goal, float speed, float dt)
    {
        Vector3 e = goal - point;
        if (speed <= TravelSpeed) return point + e * Ease(dt, StandTime);
        Vector3 way = travelVelocity / speed;
        Vector3 along = way * Vector3.Dot(e, way);
        return point + along * Ease(dt, AlongTime) + (e - along) * Ease(dt, settings.walkSwayFilter);
    }

    /// <summary>
    /// Walk mode facing: the body keeps its way while the head looks round; a head more than walkBodyTurnMax away turns it
    /// at once, and one held more than walkBodyFollowFrom away turns it after over walkBodyFollowTime. A glance makes no
    /// rocking of the hips and no steps. Stick turns turn it with the rig (in Follow).
    /// </summary>
    Vector3 WalkFacing(Vector3 heading, float dt)
    {
        var c = settings;
        if (bodyForward.sqrMagnitude < 0.5f || !planted) bodyForward = heading;
        // How long the head has held its heading (turning slower than SteadyRate): a head that settles on a new heading
        // brings the body round to face it fully (the dead zone shrinks), a glance that comes back does not.
        float rate = dt > 0f && lastHeading.sqrMagnitude > 0.5f ? Mathf.Abs(Vector3.SignedAngle(lastHeading, heading, Vector3.up)) / dt : 0f;
        lastHeading = heading;
        // Smoothed over 0.2 s: a one-frame jitter of the heading is not a turn.
        headRate = Mathf.Lerp(headRate, rate, Ease(dt, 0.2f));
        headSteady = headRate < SteadyRate ? headSteady + dt : 0f;
        float toHead = Vector3.SignedAngle(bodyForward, heading, Vector3.up);
        // A fast turn of the head (faster than a glance, FastTurnFrom to FastTurnFull degrees per second) is the trainee
        // turning: the body keeps within FastTurnMax of it (user verdict 2026-12-20: in a 180-degree turn the body hung
        // 60 degrees behind and the jacket's shoulder came in front of the eyes; in a fast turn the head leads the trunk by
        // less than that). A glance (the headset run's glances: under 40 degrees per second) keeps the full allowance.
        float fast = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FastTurnFrom, FastTurnFull, headRate));
        float turn = 0f, most = Mathf.Lerp(Mathf.Max(1f, c.walkBodyTurnMax), Mathf.Min(FastTurnMax, Mathf.Max(1f, c.walkBodyTurnMax)), fast);
        float settled = Mathf.Clamp01((headSteady - SteadyAfter) / SteadyAfter);
        float from = Mathf.Clamp(c.walkBodyFollowFrom, 0f, most) * (1f - settled);
        float followTime = Mathf.Lerp(c.walkBodyFollowTime, SettledTime, settled);
        if (Mathf.Abs(toHead) > most) turn = toHead - Mathf.Sign(toHead) * most;
        else if (Mathf.Abs(toHead) > from) turn = (toHead - Mathf.Sign(toHead) * from) * Ease(dt, followTime);
        // Walking forward (within WalkAlign degrees of the head's heading, faster than AlignSpeed) the body faces the way
        // it goes. Not gated on `walking`: in a steady gait the boots keep the body point near them, so that read 0 at
        // 0.5 m/s and a trainee who turned the head and walked off kept the body at the clamp for 4 s (headset run, wall
        // 150-155 s). A sway goes across the heading, so it never counts.
        float speed = travelVelocity.magnitude;
        if (speed > AlignSpeed)
        {
            Vector3 way = travelVelocity / speed;
            if (Vector3.Angle(way, heading) < WalkAlign)
                turn += (Vector3.SignedAngle(bodyForward, way, Vector3.up) - turn) * Ease(dt, AlignTime);
        }
        bodyForward = Quaternion.AngleAxis(turn, Vector3.up) * bodyForward;
        bodyForward.y = 0f;
        bodyForward.Normalize();
        sceneForward = bodyForward;
        return bodyForward;
    }

    /// <summary>
    /// Leans the torso from the hips to the neck: in the upright pose the neck sits a little ahead of the torso's base, so
    /// only a change of that (a lean of the head) tilts it, at most MaxLean degrees; the stretch keeps its top the same
    /// distance under the neck along the lean. A nod (the head turning about the neck) changes nothing.
    /// </summary>
    void LeanTorso(Vector3 neck, Vector3 heading)
    {
        if (torso == null) return;
        // Walk mode: the shoulders turn part of the way with the head (the chest twists over the hips): with the body up to
        // 60 degrees behind a fast turn, the near shoulder and the jacket came in front of the eyes (user verdict
        // 2026-12-20, probe turn180).
        Quaternion twist = Quaternion.identity;
        if (heading.sqrMagnitude > 0.5f)
        {
            float off = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), heading, Vector3.up);
            twist = Quaternion.AngleAxis(Mathf.Clamp(TwistPart * off, -TwistMax, TwistMax), Vector3.up);
        }
        Vector3 local = transform.InverseTransformPoint(neck);
        Vector3 basePoint = torso.localPosition;
        Vector3 rest = new Vector3(0f, local.y - basePoint.y, backOffset - NeckToEyeForward - basePoint.z);
        Vector3 now = local - basePoint;
        if (rest.y < 0.05f || now.y < 0.05f) { torso.localRotation = twist; return; }
        Quaternion tilt = Quaternion.FromToRotation(rest.normalized, now.normalized);
        float angle = Quaternion.Angle(Quaternion.identity, tilt);
        if (angle > MaxLean) tilt = Quaternion.Slerp(Quaternion.identity, tilt, MaxLean / angle);
        torso.localRotation = tilt * twist;
        // The same vertical stretch as upright (PoseLegs), measured along the lean.
        float upright = now.magnitude * rest.normalized.y;
        float eye = basePoint.y + upright + NeckToEyeUp;
        poseTorsoScale = TorsoScale(eye, basePoint.y);
        torso.localScale = new Vector3(1f, poseTorsoScale, 1f);
    }

    /// <summary>A boot's spot under the body (its rest spot turned with the body), on the ground plane.</summary>
    Vector3 RestSpot(int foot, Vector3 root, Quaternion body)
    {
        Vector3 rest = foot == 0 ? leftRest : rightRest;
        Vector3 p = root + body * new Vector3(rest.x, 0f, rest.z);
        p.y = 0f;
        return p;
    }

    /// <summary>Both boots planted under the body, facing its way: at the start, after a re-placement or a jump, in the fall.</summary>
    void Seat(Vector3 root, Quaternion body, float bodyYaw)
    {
        for (int i = 0; i < 2; i++)
        {
            plantedAt[i] = RestSpot(i, root, body);
            plantedYaw[i] = bodyYaw;
        }
        walkStepping = -1;
        settlePending = false;
        stanceVelocity = Vector3.zero;
        stillFor = 0f;
        planted = true;
    }

    float StanceYaw()
    {
        Vector3 a = Quaternion.Euler(0f, plantedYaw[0], 0f) * Vector3.forward, b = Quaternion.Euler(0f, plantedYaw[1], 0f) * Vector3.forward;
        return Yaw(a + b);
    }

    void BeginWalkStep(int foot, Vector3 to, float toYaw, bool settling = false)
    {
        walkStepping = foot;
        walkSettling = settling;
        walkFrom = plantedAt[foot];
        walkFromYaw = plantedYaw[foot];
        walkTo = to;
        walkToYaw = toYaw;
        walkProgress = 0f;
        lastStepped = foot;
        walkGaitStep = false;
        walkSwingTime = settings != null ? settings.walkStepTime : 0.34f;
        sinceLift = 0f;
    }

    /// <summary>
    /// Walk mode steps (W2.4): a boot stays planted where it is in the world while the body moves on. When the body (the
    /// middle of the boots' rest spots under it) is further than walkStepThreshold from the middle of the two boots, any
    /// direction, the boot further from its spot steps there (heel off, swing, heel down), landing a little ahead of the
    /// body's motion; while still past it the next step follows without a pause. When the body faces more than
    /// walkStepTurn degrees away from the boots (turning in place, stick or real) a boot steps round under it. After steps,
    /// once the body stands still, both boots are brought under it. A lean that stays inside the support distance moves
    /// no boot. Boots stand on the surface under each of them; from the kick they go down with the rig.
    /// </summary>
    void WalkSteps(Vector3 root, Vector3 facing, float floor, bool falling, bool reseat, float dt)
    {
        if (left == null || right == null) return;
        var c = settings;
        Quaternion body = Quaternion.LookRotation(facing, Vector3.up);
        float bodyYaw = Yaw(facing);
        Vector3 stance = (RestSpot(0, root, body) + RestSpot(1, root, body)) * 0.5f;
        Vector3 velocity = dt > 0f ? (stance - lastStance) / dt : Vector3.zero;
        lastStance = stance;
        if (reseat) Seat(root, body, bodyYaw);
        else
        {
            stanceVelocity = Vector3.Lerp(stanceVelocity, velocity, 1f - Mathf.Exp(-dt / SpeedSmoothing));
            stillFor = stanceVelocity.magnitude < StillSpeed ? stillFor + dt : 0f;
            // The body point too (the hips hold over the boots through a sway, so they alone look still).
            // The head's quick velocity as well: the slow one passes under StillSpeed for about StillTime at each end of a
            // 0.18 m sway at 0.4 Hz, and settle steps left over from a side-step went on into the sway (Slice3BodyTests).
            bodyStillFor = travelVelocity.magnitude < StillSpeed && quickVelocity.magnitude < StillSpeed ? bodyStillFor + dt : 0f;
        }
        walkSince += dt;
        // How fast the body turns (a stick or head turn), smoothed: the boots pivot along with it and land a little ahead.
        if (dt > 0f && !reseat) bodyYawRate = Mathf.Lerp(bodyYawRate, Mathf.DeltaAngle(lastBodyYaw, bodyYaw) / dt, 1f - Mathf.Exp(-dt / SpeedSmoothing));
        else bodyYawRate = 0f;
        lastBodyYaw = bodyYaw;
        float yawLead = Mathf.Clamp(bodyYawRate * TurnLead, -MaxYawLead, MaxYawLead);
        // The swing re-aims at the spot under the hips every frame, so the lead is only what is left at landing: the old
        // target added the step's own time too and set the boot about 0.3 m ahead of the hips at 0.5 m/s.
        Vector3 lead = Vector3.ClampMagnitude(stanceVelocity * c.walkStepLead, c.walkStepReach);
        lead.y = 0f;
        // The gait (user verdict 2026-12-20: too many steps, the boots catching up from behind): while the hips travel the
        // boots step to the trainee's own rhythm, one step per bob of the head when one is found (each landing at the bob's
        // low point, the heel strike), else at the cadence of a person walking at that speed; each lands half a stride
        // ahead of where the hips will be.
        sinceLift += dt;
        float stanceSpeed = new Vector3(stanceVelocity.x, 0f, stanceVelocity.z).magnitude;
        // A gait is walking forward or back (within 45 degrees of the facing); a side-step keeps the threshold steps (a
        // slow gait swing let the hips pass the leading boot: Slice3BodyTests side-step).
        Vector3 facingFlat = new Vector3(facing.x, 0f, facing.z).normalized;
        bool gaitWalking = stanceSpeed > WalkingSpeed
                           && Mathf.Abs(Vector3.Dot(new Vector3(stanceVelocity.x, 0f, stanceVelocity.z) / stanceSpeed, facingFlat)) > GaitAlign;
        // The trainee's own walking velocity (the body point's, not the hips': the hips catch up after setting off, and
        // stepping for their 0.9 m/s made a first step of 0.8 m: probe legs2), and its rate of change: a gait slowing to a
        // stop lands its last steps short.
        gaitVelocity = GaitVelocity(facing);
        float gaitSpeed = gaitVelocity.magnitude;
        if (dt > 0f && !reseat) gaitAccel = Mathf.Lerp(gaitAccel, (gaitSpeed - lastGaitSpeed) / dt, 1f - Mathf.Exp(-dt / SpeedSmoothing));
        else gaitAccel = 0f;
        lastGaitSpeed = gaitSpeed;
        float period = StepPeriod(gaitWalking ? gaitSpeed : stanceSpeed);
        float swing = SwingTime(period);

        if (walkStepping >= 0)
        {
            // The boot in the air aims at its spot under the body as it is now (and the body's heading now): fixed at
            // lift-off, a held smooth turn left it about 40 degrees behind on landing, already past walkStepTurn.
            float remaining = (1f - walkProgress) * walkSwingTime;
            walkTo = walkSettling ? Land(walkStepping, SettleCentre(root, body), body, Vector3.zero)
                   : walkGaitStep ? GaitTarget(walkStepping, root, body, facing, remaining, period) : Land(walkStepping, root, body, lead);
            walkToYaw = bodyYaw + yawLead;
            walkProgress += dt / Mathf.Max(0.05f, walkSwingTime);
            if (walkProgress >= 1f)
            {
                plantedAt[walkStepping] = walkTo;
                plantedYaw[walkStepping] = walkToYaw;
                walkStepping = -1;
                walkSince = 0f;
            }
        }
        if (walkStepping < 0 && !falling)
        {
            Vector3 middle = (plantedAt[0] + plantedAt[1]) * 0.5f;
            // Past: the middle of the boots, or one boot, further than the threshold from where it stands under the hips
            // (a boot left behind by walking steps before the leg reaches a long diagonal).
            // Walking, a boot is left behind as far as a real stride leaves it before it lifts on the beat (at heel strike
            // the back boot is half a step behind the hips and goes on falling back until it lifts): the threshold alone
            // fired just after each landing and set the boots shuffling at their swing rate.
            float offLimit = gaitWalking ? Mathf.Clamp(GaitReach * gaitSpeed * period, c.walkStepThreshold, GaitMaxReach) : c.walkStepThreshold;
            bool past = (stance - middle).magnitude > c.walkStepThreshold
                        || Mathf.Max(OffSpot(0, root, body), OffSpot(1, root, body)) > offLimit;
            bool turned = Mathf.Abs(Mathf.DeltaAngle(StanceYaw(), bodyYaw)) > c.walkStepTurn
                          // Turning steadily, a boot TurnStepOff degrees behind steps at once (a held stick turn left the
                          // boots up to 59 degrees behind the body).
                          || (Mathf.Abs(bodyYawRate) > TurningRate && YawOff(root, body, bodyYaw) > TurnStepOff);
            // Walking: the next boot lifts on the gait's beat (it replaces the old rule, a boot half the threshold off its
            // spot lifting as soon as the other was down: about three steps a second at 0.5 m/s against the head's 1.8).
            bool due = false;
            // The first step from standing is a quick one (the trainee sets off; no gait to keep time with yet).
            float swingFor = gaitWalking && sinceLift < 1.5f * period ? swing : c.walkStepTime;
            if (gaitWalking && walkSince >= MinStance)
            {
                if (BobLocked)
                {
                    // Lift so as to land on the next bob low point that is still far enough off for a swing.
                    float strike = NextStrike(gaitClock + MinSwingPart * swing);
                    if (strike - gaitClock <= swing + 0.5f * dt) { due = true; swingFor = Mathf.Max(MinSwingPart * swing, strike - gaitClock); }
                }
                else if (sinceLift >= period) due = true;
            }
            // Moving sideways (no gait), as before: the next boot lifts as soon as the other is down once it is half the
            // threshold off its spot (one boot waiting out the whole threshold while the other swung left it 0.4 m behind).
            bool trailing = due || (!gaitWalking && stanceSpeed > WalkingSpeed
                                    && Mathf.Max(OffSpot(0, root, body), OffSpot(1, root, body)) > 0.5f * c.walkStepThreshold);
            // A planted boot that ended up on the wrong side of the hips' midline (a turn, a side lean) steps out.
            // Moving sideways a boot steps out sooner (it lifts before the hips reach it); standing, only a boot past
            // the midline (the hips stop 0.02 m inside a boot, WalkHips, so a sway makes no steps).
            bool sidewaysTravel = Mathf.Abs(Vector3.Dot(stanceVelocity, body * Vector3.right)) > WalkingSpeed;
            int crossed = CrossedFoot(root, body, sidewaysTravel ? CrossedGap : 0.01f);
            if (past || trailing || crossed >= 0 || (turned && walkSince >= c.walkStepPause))
            {
                float Off(int i) => (plantedAt[i] - (RestSpot(i, root, body) + lead)).magnitude
                                    + YawWeight * Mathf.Abs(Mathf.DeltaAngle(plantedYaw[i], bodyYaw));
                float off0 = Off(0), off1 = Off(1);
                int foot;
                Vector3 acrossBody = body * Vector3.right;
                float sidewaysNow = stanceVelocity.magnitude > StillSpeed ? Vector3.Dot(stanceVelocity.normalized, acrossBody) : 0f;
                int leadSide = sidewaysNow > SidewaysDot ? 1 : sidewaysNow < -SidewaysDot ? 0 : -1;
                if (leadSide >= 0)
                {
                    // A side-step: the boot further behind along the motion steps; even, the boot on the side of the
                    // motion leads and the other is brought after it (the trailing boot first let the hips pass over
                    // the leading one: the legs crossed).
                    Vector3 toward = acrossBody * (leadSide == 1 ? 1f : -1f);
                    float ahead0 = Vector3.Dot(plantedAt[0] - RestSpot(0, root, body), toward);
                    float ahead1 = Vector3.Dot(plantedAt[1] - RestSpot(1, root, body), toward);
                    foot = Mathf.Abs(ahead0 - ahead1) < EvenMargin ? leadSide : ahead0 < ahead1 ? 0 : 1;
                }
                else if (Mathf.Abs(off0 - off1) > EvenMargin) foot = off0 > off1 ? 0 : 1;
                else
                {
                    // Even: sideways the boot on the side of the motion leads; else the one that did not step last.
                    Vector3 across = body * Vector3.right;
                    float sideways = stanceVelocity.sqrMagnitude > 1e-4f ? Vector3.Dot(stanceVelocity.normalized, across) : 0f;
                    foot = Mathf.Abs(sideways) > SidewaysDot ? (sideways > 0f ? 1 : 0) : 1 - lastStepped;
                }
                // Turning fast (a stick or head turn), the boot further round behind the body pivots: chosen by distance the
                // same boot stepped twice running while the other stayed 90 degrees behind.
                if (Mathf.Abs(bodyYawRate) > TurningRate && travelVelocity.magnitude < AlignSpeed)
                {
                    float yaw0 = Mathf.Abs(Mathf.DeltaAngle(plantedYaw[0], bodyYaw)), yaw1 = Mathf.Abs(Mathf.DeltaAngle(plantedYaw[1], bodyYaw));
                    foot = Mathf.Abs(yaw0 - yaw1) < 5f ? 1 - lastStepped : yaw0 > yaw1 ? 0 : 1;
                }
                if (crossed >= 0) foot = crossed;
                BeginWalkStep(foot, Land(foot, root, body, lead), bodyYaw);
                walkGaitStep = gaitWalking;
                walkSwingTime = swingFor;
                settlePending = true;
            }
            else if (walkSince >= c.walkStepPause && Mathf.Abs(bodyYawRate) <= TurningRate
                     && ((settlePending && stillFor >= StillTime && bodyStillFor >= StillTime)
                         // A turn that is over: the hips still drift as the body swings round behind the head.
                         || (YawOff(root, body, bodyYaw) > SettleYaw + 4f && BodyCaughtUp(body) && stanceVelocity.magnitude < WalkingSpeed)))
            {
                Vector3 under = SettleCentre(root, body);
                // Measured to where the boot would land (kept on its side and on the plank), so a spot it cannot reach
                // does not keep it stepping.
                float Away(int i) => (plantedAt[i] - Land(i, under, body, Vector3.zero)).magnitude;
                // The boot further off its spot, its turn counted too (by distance alone the same boot kept settling
                // while the other stayed 38 degrees behind a body still turning).
                float Off(int i) => Away(i) + YawWeight * Mathf.Abs(Mathf.DeltaAngle(plantedYaw[i], bodyYaw));
                int far = Off(0) >= Off(1) ? 0 : 1;
                int other = 1 - far;
                bool farOff = Away(far) > c.walkStepSettle || Mathf.Abs(Mathf.DeltaAngle(plantedYaw[far], bodyYaw)) > SettleYaw;
                bool otherOff = Away(other) > c.walkStepSettle || Mathf.Abs(Mathf.DeltaAngle(plantedYaw[other], bodyYaw)) > SettleYaw;
                if (farOff) BeginWalkStep(far, Land(far, under, body, Vector3.zero), bodyYaw, true);
                else if (otherOff) BeginWalkStep(other, Land(other, under, body, Vector3.zero), bodyYaw, true);
                else settlePending = false;
            }
        }
        walkWeight = Mathf.MoveTowards(walkWeight, stanceVelocity.magnitude > StillSpeed || walkStepping >= 0 ? 1f : 0f, dt * 5f);

        PlaceWalking(left, leftRest, leftRestRotation, 0, floor, falling);
        PlaceWalking(right, rightRest, rightRestRotation, 1, floor, falling);
    }

    // Hips faster than WalkingSpeed (m/s) are walking: boots lift in turn without waiting out the threshold.
    const float WalkingSpeed = 0.15f;

    // ---- The gait: the trainee's own steps (user headset verdict 2026-12-20) ----

    // The step in the air is a gait step (lands half a stride ahead), and how long its swing takes, seconds; seconds since
    // the last lift; the walk-mode clock, seconds.
    bool walkGaitStep;
    float walkSwingTime = 0.34f, sinceLift = 10f, gaitClock, gaitAccel, lastGaitSpeed;
    Vector3 gaitVelocity;
    // The bob: the level eye's slow height, the tracker's direction, its running extreme and when, the last high, the last
    // low's time, the step period from the lows, and how many steady periods in a row.
    float bobSlow, bobExtreme, bobExtremeAt, bobLastMax, bobLastMin = -10f, bobPeriod = 0.6f;
    bool bobStarted, bobRising;
    int bobRun;

    // Stride model when no bob is found: a step of StepBase + StepPerSpeed x speed metres (clamped to StepMin..StepMax),
    // about 1.4 steps a second at 0.5 m/s (Hirasaki et al. 1999: the head's vertical rhythm is about 1.4 Hz at 0.6 m/s),
    // the period clamped to PeriodMin..PeriodMax seconds. A swing takes SwingPart of the period (about 0.8 of a step in a
    // real gait), within SwingMin..SwingMax seconds; a boot stays down at least
    // MinStance seconds; a bob-timed swing is cut to no less than MinSwingPart of the usual one.
    const float StepBase = 0.2f, StepPerSpeed = 0.3f, StepMin = 0.25f, StepMax = 0.6f, PeriodMin = 0.45f, PeriodMax = 1.4f;
    const float SwingPart = 0.8f, SwingMin = 0.3f, SwingMax = 0.6f, MinStance = 0.04f, MinSwingPart = 0.6f;
    // Walking, a planted boot steps early (off the beat) only once it is GaitReach steps from its spot under the hips.
    const float GaitReach = 0.9f, GaitAlign = 0.7071f;

    /// <summary>How much the travel goes along the body's facing (forward or back): 1 along it, 0 from 45 degrees off.</summary>
    float ForwardPart(float speed)
    {
        if (speed <= TravelSpeed) return 0f;
        float along = Mathf.Abs(Vector3.Dot(travelVelocity / speed, new Vector3(bodyForward.x, 0f, bodyForward.z).normalized));
        return Mathf.InverseLerp(GaitAlign, 0.92f, along);
    }
    // A gait step lands at most GaitMaxReach (m) ahead of or behind the hips along the body's facing, and a planted boot
    // steps off the beat at the latest that far off its spot (a boot that far back and 0.11 m out is 0.29 m from the hips).
    const float GaitMaxReach = 0.27f;

    /// <summary>
    /// The trainee's walking velocity on the ground: along the body's facing from the body point's quick velocity (the
    /// head's sway is across it), across it from the slower travel velocity (so the sway does not swing the landings).
    /// </summary>
    Vector3 GaitVelocity(Vector3 facing)
    {
        Vector3 way = new Vector3(facing.x, 0f, facing.z).normalized;
        Vector3 quick = new Vector3(quickVelocity.x, 0f, quickVelocity.z), slow = new Vector3(travelVelocity.x, 0f, travelVelocity.z);
        return way * Vector3.Dot(quick, way) + (slow - way * Vector3.Dot(slow, way));
    }

    /// <summary>
    /// Where a gait step lands: from where the hips are going (the body point less the walking lean, walkLeanWalk, its
    /// filter lag made up), the lead added (GaitLead), kept on its side and on the plank (Land), and at most GaitMaxReach
    /// from the hips along the facing (setting off, the hips are still catching up).
    /// </summary>
    Vector3 GaitTarget(int foot, Vector3 root, Quaternion body, Vector3 facing, float remaining, float period)
    {
        Vector3 way = new Vector3(facing.x, 0f, facing.z).normalized;
        float along = Vector3.Dot(gaitVelocity, way);
        Vector3 anchor = walking > 0.5f
            ? bodyPoint + way * (along * 2f * AlongTime - Mathf.Sign(along) * settings.walkLeanWalk)
            : new Vector3(root.x, 0f, root.z);
        Vector3 hips = new Vector3(root.x, 0f, root.z);
        // Only along the facing: the sides are kept from the hips (a side-step's body point is out to the side, and from
        // it the trailing boot crossed the hips' midline: Slice3BodyTests turn and side-step).
        Vector3 ahead = way * Vector3.Dot(new Vector3(anchor.x, 0f, anchor.z) - hips, way);
        Vector3 p = Land(foot, root, body, GaitLead(facing, remaining, period) + ahead);
        float off = Vector3.Dot(p - hips, way);
        float capped = Mathf.Clamp(off, -GaitMaxReach, GaitMaxReach);
        return p + way * (capped - off);
    }
    // Bob tracking: the slow height is followed over BobSlowTime (s); a turn of the height by BobHysteresis (m) marks a
    // high or a low; a low counts as a step when its depth (from the last high) is BobMinDepth..BobMaxDepth metres (a real
    // gait bobs 2-4 cm; a crouch is deeper and slower), BobMinPeriod..BobMaxPeriod seconds after the last low, and the
    // body point travels faster than BobTravel (m/s). Two periods in a row within BobJitter of each other lock the gait
    // to the bob; it unlocks after BobLose periods without a low. The low comes at the heel strike: the body's centre of
    // mass is lowest in double support, just after heel contact (inverted-pendulum gait).
    const float BobSlowTime = 0.4f, BobHysteresis = 0.003f, BobMinDepth = 0.008f, BobMaxDepth = 0.07f;
    const float BobMinPeriod = 0.3f, BobMaxPeriod = 1.1f, BobTravel = 0.12f, BobJitter = 0.35f, BobLose = 1.6f;

    /// <summary>The gait is timed by the head's bob (two steady step periods in a row). Public for tests and the probe.</summary>
    public bool BobLocked => bobRun >= 2;
    /// <summary>The step period from the bob, seconds (meaningful while <see cref="BobLocked"/>).</summary>
    public float BobPeriod => bobPeriod;
    /// <summary>The walk-mode clock, seconds (the bob lows are on it).</summary>
    public float GaitClock => gaitClock;
    /// <summary>The last bob low counted as a step, on the gait clock.</summary>
    public float LastBobLow => bobLastMin;

    /// <summary>Seconds a step takes at this speed: the bob's period while locked, else the stride model's.</summary>
    float StepPeriod(float speed)
    {
        if (BobLocked) return bobPeriod;
        float step = Mathf.Clamp(StepBase + StepPerSpeed * speed, StepMin, StepMax);
        return Mathf.Clamp(step / Mathf.Max(0.05f, speed), PeriodMin, PeriodMax);
    }

    static float SwingTime(float period) => Mathf.Clamp(SwingPart * period, SwingMin, SwingMax);

    /// <summary>The first predicted bob low at or after time t (gait clock).</summary>
    float NextStrike(float t)
    {
        float k = Mathf.Max(1f, Mathf.Ceil((t - bobLastMin) / Mathf.Max(0.1f, bobPeriod)));
        return bobLastMin + k * bobPeriod;
    }

    /// <summary>
    /// A gait step's lead: along the body's facing, the hips' travel until landing plus half a stride (at heel strike the
    /// front foot is half a step ahead of the body's centre, the back one half a step behind); across it, the travel until
    /// landing plus walkStepLead's lead, as before. At most walkStepReach.
    /// </summary>
    Vector3 GaitLead(Vector3 facing, float remaining, float period)
    {
        Vector3 v = gaitVelocity;
        float speed = v.magnitude;
        // The speed at landing, from the speed's trend: slowing down, the hips go less far and the last step is short (a
        // stop's last step landed 0.12 m ahead of the hips and needed two settle steps: probe legs1).
        float landing = Mathf.Clamp(speed + gaitAccel * remaining, 0f, speed);
        float scale = speed > 1e-4f ? landing / speed : 0f;
        Vector3 way = new Vector3(facing.x, 0f, facing.z).normalized;
        Vector3 along = way * Vector3.Dot(v, way);
        // Travel until landing at the mean of now and landing speed, then half a stride at the landing speed.
        // Across the facing from the hips' own velocity, as before: the body point's carries the head's sway (3 cm at 0.9 Hz
        // swung the landings 4 cm and the hips with them).
        Vector3 hipsVelocity = new Vector3(stanceVelocity.x, 0f, stanceVelocity.z);
        Vector3 acrossHips = hipsVelocity - way * Vector3.Dot(hipsVelocity, way);
        Vector3 lead = along * ((1f + scale) * 0.5f * remaining + scale * 0.5f * period) + acrossHips * (remaining + settings.walkStepLead);
        return Vector3.ClampMagnitude(lead, settings.walkStepReach);
    }

    /// <summary>
    /// Follows the level eye's height for the gait's bob: lows and highs by a small hysteresis about its slow height, each
    /// low a step when deep enough, in the step range of periods, and the body point travelling. Frame-rate independent.
    /// </summary>
    void TrackBob(float y, float dt)
    {
        gaitClock += dt;
        if (!bobStarted)
        {
            bobStarted = true;
            bobSlow = y;
            bobExtreme = 0f;
            bobExtremeAt = gaitClock;
            return;
        }
        bobSlow = Mathf.Lerp(bobSlow, y, Ease(dt, BobSlowTime));
        float b = y - bobSlow;
        if (bobRising)
        {
            if (b > bobExtreme) { bobExtreme = b; bobExtremeAt = gaitClock; }
            else if (b < bobExtreme - BobHysteresis) { bobLastMax = bobExtreme; bobRising = false; bobExtreme = b; bobExtremeAt = gaitClock; }
        }
        else
        {
            if (b < bobExtreme) { bobExtreme = b; bobExtremeAt = gaitClock; }
            else if (b > bobExtreme + BobHysteresis)
            {
                BobLow(bobExtremeAt, bobLastMax - bobExtreme);
                bobRising = true;
                bobExtreme = b;
                bobExtremeAt = gaitClock;
            }
        }
        if (bobRun > 0 && gaitClock - bobLastMin > BobLose * bobPeriod) bobRun = 0;
    }

    void BobLow(float at, float depth)
    {
        float interval = at - bobLastMin;
        bool step = travelVelocity.magnitude > BobTravel && depth >= BobMinDepth && depth <= BobMaxDepth
                    && interval >= BobMinPeriod && interval <= BobMaxPeriod;
        if (!step) bobRun = 0;
        else if (bobRun > 0 && Mathf.Abs(interval - bobPeriod) <= BobJitter * bobPeriod)
        {
            bobPeriod = Mathf.Lerp(bobPeriod, interval, 0.5f);
            bobRun++;
        }
        else
        {
            bobPeriod = interval;
            bobRun = 1;
        }
        bobLastMin = at;
    }

    /// <summary>The planted boot that stands on the wrong side of the hips' midline (more crossed first), or -1.</summary>
    int CrossedFoot(Vector3 root, Quaternion body, float gap)
    {
        Vector3 flatRoot = new Vector3(root.x, 0f, root.z);
        Quaternion toBody = Quaternion.Inverse(body);
        float l = (toBody * (plantedAt[0] - flatRoot)).x, r = (toBody * (plantedAt[1] - flatRoot)).x;
        float overL = l + gap, overR = gap - r;
        if (overL <= 0f && overR <= 0f) return -1;
        return overL >= overR ? 0 : 1;
    }

    /// <summary>The larger turn of a planted boot from the body's heading, degrees (a body still turning after the last
    /// settle step brings the boots round once more).</summary>
    float YawOff(Vector3 root, Quaternion body, float bodyYaw) =>
        Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(plantedYaw[0], bodyYaw)), Mathf.Abs(Mathf.DeltaAngle(plantedYaw[1], bodyYaw)));

    /// <summary>
    /// The head has held its heading past SteadyAfter and the body has turned to within SettleYaw of it: a turn that is
    /// over, so the boots come round to it. A glance swept to and fro never gets here (the body does not catch up).
    /// </summary>
    bool BodyCaughtUp(Quaternion body) =>
        headSteady > SteadyAfter && lastHeading.sqrMagnitude > 0.5f
        && Vector3.Angle(Vector3.ProjectOnPlane(body * Vector3.forward, Vector3.up), lastHeading) < SettleYaw;

    /// <summary>
    /// Where settle steps aim: under the body point, not under the hips. The hips hold over the boots (WalkHips), so
    /// measured from them the boots were always nearly home: a stance left off-centre by a side-step never came back, and
    /// after a walk the hips rested 7 cm ahead of the body (a back lean). Settle steps only follow real steps, and wait
    /// for the body point to be still, so a lean to look down is not chased.
    /// </summary>
    Vector3 SettleCentre(Vector3 root, Quaternion body) => new Vector3(bodyPoint.x, root.y, bodyPoint.z);

    // Turning faster than TurningRate (deg/s) a boot TurnStepOff degrees off the body steps; a landing boot leads the
    // turn by its rate times TurnLead (s), at most MaxYawLead degrees.
    const float TurningRate = 30f, TurnStepOff = 6f, TurnLead = 0.45f, MaxYawLead = 40f;
    float lastBodyYaw, bodyYawRate;

    float OffSpot(int foot, Vector3 root, Quaternion body) => (plantedAt[foot] - RestSpot(foot, root, body)).magnitude;

    // A landing boot keeps to its own side of the body: at least MidlineGap from the hips' midline and StanceGap from the
    // other boot, in the body's axes, so the legs never cross (headset run 2026-12-16). BootHalfWidth keeps a boot on the
    // plank's top while the hips are over the plank.
    const float MidlineGap = 0.05f, StanceGap = 0.14f, BootHalfWidth = 0.055f;
    // Moving sideways, a planted boot nearer the midline than CrossedGap (or past it) counts as crossed and steps out.
    const float CrossedGap = 0.04f;

    /// <summary>
    /// Where a stepping boot lands: its spot under the hips plus the lead, kept on its own side of the body and of the
    /// other boot, and on the plank's top while the hips are over the plank.
    /// </summary>
    Vector3 Land(int foot, Vector3 root, Quaternion body, Vector3 lead)
    {
        Vector3 p = RestSpot(foot, root, body) + lead;
        Vector3 flatRoot = new Vector3(root.x, 0f, root.z);
        Quaternion toBody = Quaternion.Inverse(body);
        Vector3 local = toBody * (p - flatRoot);
        Vector3 other = toBody * (plantedAt[1 - foot] - flatRoot);
        float side = foot == 0 ? -1f : 1f;
        local.x = side * Mathf.Max(side * local.x, MidlineGap, side * other.x + StanceGap);
        p = flatRoot + body * local;
        p.y = 0f;
        return OnPlankTop(p, flatRoot);
    }

    /// <summary>A boot spot pulled onto the plank's top (sideways) while the hips are over the plank. Public for tests.</summary>
    Vector3 OnPlankTop(Vector3 p, Vector3 hips)
    {
        if (plank == null) return p;
        Bounds b = PlankBounds();
        Vector3 scale = plank.lossyScale;
        float sx = Mathf.Max(1e-4f, Mathf.Abs(scale.x));
        Vector3 localHips = plank.InverseTransformPoint(new Vector3(hips.x, plank.position.y, hips.z));
        Vector3 local = plank.InverseTransformPoint(new Vector3(p.x, plank.position.y, p.z));
        float halfWidth = b.extents.x;
        bool hipsOver = Mathf.Abs(localHips.x - b.center.x) <= halfWidth + BootHalfWidth / sx
                        && localHips.z > b.min.z && localHips.z < b.max.z;
        bool bootAlong = local.z > b.min.z - 0.05f / Mathf.Max(1e-4f, Mathf.Abs(scale.z)) && local.z < b.max.z;
        if (!hipsOver || !bootAlong) return p;
        float limit = Mathf.Max(0f, halfWidth - BootHalfWidth / sx);
        local.x = Mathf.Clamp(local.x, b.center.x - limit, b.center.x + limit);
        Vector3 world = plank.TransformPoint(local);
        return new Vector3(world.x, 0f, world.z);
    }

    void PlaceWalking(Transform boot, Vector3 rest, Quaternion restRotation, int foot, float floor, bool falling)
    {
        Vector3 at = plantedAt[foot];
        float yaw = plantedYaw[foot], lift = 0f, pitch = 0f;
        if (walkStepping == foot)
        {
            float u = Mathf.Clamp01(walkProgress);
            float k = u * u * (3f - 2f * u);
            at = Vector3.Lerp(walkFrom, walkTo, k);
            yaw = Mathf.LerpAngle(walkFromYaw, walkToYaw, k);
            lift = Mathf.Sin(Mathf.PI * u) * footLift;
            // Heel up as it leaves (toe down), heel first as it lands (toe up), as the glide steps.
            pitch = 30f * Mathf.Sin(Mathf.PI * u) * (1f - 2f * u);
        }
        at.y = floor;
        float ground = falling ? floor : SurfaceY(plank, PlankBounds(), at, floor);
        boot.position = new Vector3(at.x, ground + rest.y + lift, at.z);
        boot.rotation = Quaternion.Euler(0f, yaw, 0f) * restRotation * Quaternion.Euler(pitch, 0f, 0f);
    }

    /// <summary>
    /// The head's facing on the ground plane, steady at any pitch: square to the head's right-hand direction, which
    /// stays level while the head looks up or down. Taken from the forward vector it flipped when looking straight
    /// down (user, 2026-12-11: the body swung round), and patched with the up vector it jumped by twice the head's
    /// tilt each time a tilted head crossed the horizon (review 2026-12-13). Public for tests.
    /// </summary>
    public static Vector3 HeadYawForward(Vector3 headForward, Vector3 headUp)
    {
        Vector3 right = Vector3.Cross(headUp, headForward);
        right.y = 0f;
        // Only a head lying on its side (ear to the ground) has no level right-hand direction.
        if (right.sqrMagnitude < 1e-6f)
        {
            Vector3 flat = Vector3.ProjectOnPlane(headForward, Vector3.up);
            return flat.sqrMagnitude < 1e-6f ? Vector3.forward : flat.normalized;
        }
        return Vector3.Cross(right, Vector3.up).normalized;
    }

    static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : fallback;
    }

    /// <summary>
    /// The body's facing: it keeps its direction while the head looks around and turns only as far as needed to keep
    /// the head within <see cref="headTurn"/> degrees of it. Public for tests.
    /// </summary>
    public Vector3 BodyForward(Vector3 headForward) => BodyForward(headForward, 0f);

    /// <param name="dt">Frame time: when the head allows it, the body turns back to face along the scene at
    /// <see cref="turnBack"/> degrees per second.</param>
    public Vector3 BodyForward(Vector3 headForward, float dt)
    {
        if (bodyForward.sqrMagnitude < 0.5f) bodyForward = headForward;
        if (sceneForward.sqrMagnitude < 0.5f) sceneForward = bodyForward;
        float toHead = Vector3.SignedAngle(bodyForward, headForward, Vector3.up);
        float turn;
        if (Mathf.Abs(toHead) > headTurn) turn = toHead - Mathf.Sign(toHead) * headTurn;
        else
        {
            // Back towards the scene's axis, never so far that the head ends up past its limit.
            float toScene = Vector3.SignedAngle(bodyForward, sceneForward, Vector3.up);
            turn = Mathf.Clamp(Mathf.MoveTowards(0f, toScene, turnBack * dt), toHead - headTurn, toHead + headTurn);
        }
        bodyForward = Quaternion.AngleAxis(turn, Vector3.up) * bodyForward;
        bodyForward.y = 0f;
        bodyForward.Normalize();
        return bodyForward;
    }

    /// <summary>
    /// Adds the tremble to both boots after the step pose (the legs follow the boots in <see cref="PoseLegs"/>, so the
    /// trouser legs shake from the hem while the hips stay). Public for tests.
    /// </summary>
    public void ApplyTremble(float dt)
    {
        Init();
        if (left == null || right == null) return;
        trembleClock += dt;
        if (Tremble <= 0f) return;
        left.localPosition += TrembleOffset(trembleClock, Tremble * trembleAmplitude, trembleRate, 0);
        right.localPosition += TrembleOffset(trembleClock, Tremble * trembleAmplitude, trembleRate, 1);
    }

    /// <summary>
    /// Shake of one boot at time t: mostly sideways, a little forward and a slight heel lift (never into the plank).
    /// Smooth noise, each boot on its own track. Bounded by the amplitude.
    /// </summary>
    public static Vector3 TrembleOffset(float t, float amplitude, float rate, int boot)
    {
        if (amplitude <= 0f) return Vector3.zero;
        float k = t * rate;
        float seed = 17.3f * (boot + 1);
        float x = Mathf.Clamp(Mathf.PerlinNoise(k, seed) * 2f - 1f, -1f, 1f);
        float z = Mathf.Clamp(Mathf.PerlinNoise(seed, k * 0.8f) * 2f - 1f, -1f, 1f);
        float y = Mathf.PerlinNoise(k * 1.3f, seed + 5f);
        return new Vector3(x * amplitude, Mathf.Clamp01(y) * amplitude * 0.5f, z * amplitude * 0.5f);
    }

    /// <summary>
    /// Stands a boot on the surface under its own centre (it is placed for the root's surface). The higher of toe and
    /// heel was used before: at the start spot, which is the plank's near end, the toes reach 3 cm over the plank and
    /// both boots hovered at the plank's height over the concrete for the first 50 seconds (review 2026-12-13).
    /// </summary>
    void StandOnSurface(Transform boot, float rootY, float floor)
    {
        if (boot == null || plank == null) return;
        float ground = SurfaceY(plank, PlankBounds(), boot.position, floor);
        // Boot positions are set fresh each frame in StepFeet, relative to the root's surface.
        boot.position += Vector3.up * (ground - rootY);
    }

    Bounds PlankBounds()
    {
        if (!hasPlankBounds && plank != null)
        {
            // The plank's own box: the bending mesh's bounds are widened for culling and made the footprint 0.3 m wider.
            var motion = plank.GetComponent<PlankMotion>();
            var filter = plank.GetComponent<MeshFilter>();
            plankBounds = motion != null ? motion.RestBounds
                : filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            hasPlankBounds = true;
        }
        return plankBounds;
    }

    /// <summary>
    /// Height the boots stand at, at world point p: the plank's top face where p lies over the plank (local mesh
    /// bounds, widened by <see cref="FootprintMargin"/> for the boots' stance, since the root follows the head and a lean
    /// should not pop the boots off), also when the plank dips below the floor; the floor elsewhere, with a short ease
    /// between the two at the footprint's side and across the plank's end. Public for tests.
    /// </summary>
    public static float SurfaceY(Transform plank, Bounds localBounds, Vector3 p, float floor)
    {
        if (plank == null) return floor;
        Vector3 local = plank.InverseTransformPoint(p);
        Vector3 c = localBounds.center, e = localBounds.extents;
        Vector3 scale = plank.lossyScale;
        // Metres past the footprint's side and past the plank's end (negative: inside).
        float beside = (Mathf.Abs(local.x - c.x) - e.x) * Mathf.Abs(scale.x) - FootprintMargin;
        float beyond = (Mathf.Abs(local.z - c.z) - e.z) * Mathf.Abs(scale.z);
        if (beside >= EdgeBand || beyond >= EndBand / 2f) return floor;
        var motion = plank.GetComponent<PlankMotion>();
        float top = motion != null ? motion.TopAt(p) : plank.TransformPoint(new Vector3(local.x, localBounds.max.y, local.z)).y;
        // Only within a step of the floor (the plank's dip and sway included): a rig far below is falling.
        if (Mathf.Abs(top - floor) >= 0.3f) return floor;
        float on = (1f - Mathf.SmoothStep(0f, 1f, beside / EdgeBand)) * (1f - Mathf.SmoothStep(0f, 1f, beyond / EndBand + 0.5f));
        return Mathf.Lerp(floor, top, on);
    }

    /// <summary>
    /// Height over the hip joints, at scale 1, that the stretch keeps TorsoClearance under the eyes (Tools/Blender/boots.py
    /// torso v3's top). Torso_v4 and v5 keep it: the collar rises above it, behind the eyes.
    /// </summary>
    public const float TorsoTop = 0.50f;
    /// <summary>
    /// The shoulder joints in Torso_v5's mesh space (as v4's) (its empties ShoulderR at (+0.19, 0.636, 0.055), ShoulderL mirrored;
    /// Tools/Blender/gloves.py, read from the FBX), so they follow the torso's stretch and turn with the body. Only the
    /// mesh is loaded in the scene, so the empties live here. At the reference trainee (level eye 1.65 m) 0.18 m under the eyes.
    /// </summary>
    public static readonly Vector3 ShoulderMesh = new Vector3(0.19f, 0.636f, 0.055f);
    float poseHipY = 0.9f, poseTorsoScale = 0.885f;

    /// <summary>The shoulder joint on this side, world (from the torso, or where it would be without one). Public for tests.</summary>
    public Vector3 ShoulderPoint(bool right)
    {
        Init();
        Vector3 mesh = new Vector3(right ? ShoulderMesh.x : -ShoulderMesh.x, ShoulderMesh.y, ShoulderMesh.z);
        if (torso != null) return torso.TransformPoint(mesh);
        return transform.TransformPoint(new Vector3(mesh.x, poseHipY + mesh.y * poseTorsoScale, -HipsBack + mesh.z));
    }
    /// <summary>The torso's top stays this far under the eyes (the near clip and the chin).</summary>
    public const float TorsoClearance = 0.30f;   // 0.22 hid the boots on the plank behind the chest

    /// <summary>
    /// Vertical scale of the torso for an eye height and hip height. It goes down to a flat 0.15 for a trainee who
    /// crouches: at the old floor of 0.5 the jacket's top came to 8 cm under the eyes and, in a squat, above them
    /// (review 2026-12-13). Public for tests.
    /// </summary>
    public static float TorsoScale(float eyeHeight, float hipY) =>
        Mathf.Clamp((eyeHeight - TorsoClearance - hipY) / TorsoTop, 0.15f, 1.15f);

    /// <summary>Hip height for an eye height above the walking surface, metres (the hips go down with a crouch). Public for tests.</summary>
    public static float HipHeight(float eyeHeight) => Mathf.Clamp(eyeHeight * 0.55f, 0.35f, 1.0f);

    /// <summary>Stretches each leg from its boot's hem to its hip joint, and places the hips. Public for tests.</summary>
    public void PoseLegs(float eyeHeight) => PoseLegs(eyeHeight, eyeHeight);

    /// <param name="levelEyeHeight">Eye height with the head held level (from the neck): sets the hips and the torso's
    /// stretch, so a nod sinks neither the hips nor the shoulders.</param>
    /// <param name="eyeHeight">Where the eyes are now. Not used since slice 3 (supervisor decision B, 2026-12-16): the torso
    /// was stretched from it, so a nod pulled the shoulders and the arms down by up to 0.19 m; Torso_v4's closed collar
    /// stays behind and above the eyes of a nodding head (gloves.py previews *_level).</param>
    public void PoseLegs(float levelEyeHeight, float eyeHeight)
    {
        Init();
        // In bed the seat is on the mattress, whatever the trainee's height.
        float hipY = InBed ? bed.position.y - transform.position.y : HipHeight(levelEyeHeight);
        poseHipY = hipY;
        // Crouching lowers the level eye too, so the torso still stays 0.30 m under it down to a 0.6 m crouch.
        poseTorsoScale = TorsoScale(levelEyeHeight, hipY);
        if (hips != null) hips.localPosition = new Vector3(0f, hipY, -HipsBack);
        if (torso != null)
        {
            // The jacket stands on the hips and is stretched so its top stays TorsoClearance under the level eyes.
            torso.localPosition = new Vector3(0f, hipY, -HipsBack);
            torso.localScale = new Vector3(1f, poseTorsoScale, 1f);
        }
        PoseLeg(0, legLeft, left, leftRest, leftRestRotation, -1f, hipY);
        PoseLeg(1, legRight, right, rightRest, rightRestRotation, 1f, hipY);
    }

    // The knees (user headset verdict 2026-12-20: stick legs): each leg skinned to a thigh and a shin (LegKnee), built on
    // first use when the leg has a mesh; and each knee's bend last frame, degrees.
    readonly LegKnee[] knees = new LegKnee[2];
    bool kneesBuilt;
    readonly float[] kneeBend = new float[2];

    /// <summary>A knee's bend last frame, degrees (0 straight; 0 too without knee bones). Public for tests.</summary>
    public float KneeBend(int foot) => kneeBend[foot];
    /// <summary>The skinned leg of this foot (0 left, 1 right), or null (no leg mesh). Public for tests.</summary>
    public LegKnee Knee(int foot)
    {
        Init();
        if (legLeft != null || legRight != null) BuildKnees();
        return knees[foot];
    }

    void BuildKnees()
    {
        if (kneesBuilt || (legLeft == null && legRight == null)) return;
        kneesBuilt = true;
        knees[0] = LegKnee.Build(legLeft, transform, "LegLeft");
        knees[1] = LegKnee.Build(legRight, transform, "LegRight");
    }

    void PoseLeg(int foot, Transform leg, Transform boot, Vector3 bootRest, Quaternion restRotation, float side, float hipY)
    {
        if (leg == null || boot == null) return;
        BuildKnees();
        if (InBed)
        {
            LieLeg(foot, side);
            return;
        }
        // The hem sits behind the boot's centre along the boot's own heading: in walk mode a boot planted before a turn
        // keeps its yaw while the body turns (slice 3, W2.4). The step's heel pitch is left out (it is about the boot's
        // own x axis, so it does not change the heading on the ground); the glide steps have no yaw, as before.
        Vector3 rest = Vector3.ProjectOnPlane(restRotation * Vector3.forward, Vector3.up);
        Vector3 now = Vector3.ProjectOnPlane(boot.localRotation * Vector3.forward, Vector3.up);
        float yaw = rest.sqrMagnitude > 1e-6f && now.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(rest, now, Vector3.up) : 0f;
        Vector3 bottom = boot.localPosition + Quaternion.AngleAxis(yaw, Vector3.up) * new Vector3(0f, HemHeight, -HemBack);
        Vector3 top = new Vector3(side * HipJointX, hipY, -HipJointBack);
        Vector3 d = top - bottom;
        leg.localPosition = bottom;
        leg.localRotation = Quaternion.FromToRotation(Vector3.up, d);
        leg.localScale = new Vector3(1f, d.magnitude, 1f);

        // The knee: thigh and shin from the standing leg (the hem over the boot's rest spot, on the root's surface, to the
        // hip joint), a little longer so the knee is softly bent standing; bent forward along the boot's heading.
        Vector3 restHem = new Vector3(bootRest.x, bootRest.y + HemHeight, bootRest.z - HemBack);
        float total = (top - restHem).magnitude * LegKnee.RestSlack;
        float thigh = total * (1f - LegKnee.KneeAt), shin = total * LegKnee.KneeAt;
        Vector3 heading = Quaternion.AngleAxis(yaw, Vector3.up) * (rest.sqrMagnitude > 1e-6f ? rest.normalized : Vector3.forward);
        Vector3 knee = LegKnee.SolveKnee(top, bottom, heading, thigh, shin, out _);
        kneeBend[foot] = Vector3.Angle(knee - bottom, top - knee);
        var skinned = knees[foot];
        if (skinned != null)
            skinned.Pose(transform.TransformPoint(bottom), transform.TransformPoint(knee), transform.TransformPoint(top), transform.TransformDirection(heading));
    }

    /// <summary>
    /// A leg in bed: along the bed from the hip, half sunk into the mattress so it stays under the 6 cm duvet, whichever
    /// way the head and the chest turn.
    /// </summary>
    void LieLeg(int foot, float side)
    {
        Vector3 along = Flat(bed.forward, Vector3.forward);
        Vector3 across = Vector3.Cross(Vector3.up, along);
        Vector3 hip = transform.position + across * (side * HipJointX) - along * HipJointBack;
        hip.y = bed.position.y - 0.015f;
        Vector3 knee = hip + along * 0.42f + Vector3.down * 0.02f;
        Vector3 hem = knee + along * 0.38f + Vector3.down * 0.05f;
        kneeBend[foot] = Vector3.Angle(hem - knee, knee - hip);
        if (knees[foot] != null) knees[foot].Pose(hem, knee, hip, Vector3.up);
    }

    /// <summary>
    /// Advances the steps for the given carrying speed (m/s): planted boots stay on their spot while the body moves
    /// on, and one boot at a time steps past the other. Public for tests.
    /// </summary>
    public void StepFeet(float speed, float dt)
    {
        Init();
        if (left == null || right == null) return;
        bool carried = speed > 0.05f && speed < 3f;
        if (speed >= 3f)
        {
            // A jump of the rig (a scene change, the fall): no steps, the boots come with it.
            travelled = 0f;
            footAt[0] = footAt[1] = 0f;
            stepping = -1;
        }
        if (carried) travelled += speed * dt;
        walkWeight = Mathf.MoveTowards(walkWeight, carried || stepping >= 0 ? 1f : 0f, dt * 5f);
        sinceStep += dt;

        if (stepping >= 0)
        {
            stepProgress += dt / Mathf.Max(0.05f, stepTime);
            if (stepProgress >= 1f)
            {
                footAt[stepping] = stepTo;
                stepping = -1;
                sinceStep = 0f;
            }
        }
        if (stepping < 0 && sinceStep >= stepPause)
        {
            int back = footAt[0] <= footAt[1] ? 0 : 1;
            int front = 1 - back;
            if (carried && travelled - footAt[back] > stepAhead)
            {
                // Past the other boot, to a little ahead of where the body will be when it lands.
                Begin(back, Mathf.Max(footAt[front] + 0.1f, travelled + speed * stepTime + stepAhead));
            }
            else if (!carried && sinceStep >= stepPause + 0.15f)
            {
                // Stopped: both boots come to stand under the body, the one furthest off first (the trailing boot is
                // brought up, a boot left ahead steps back), so the legs stand upright under the hips.
                int far = Mathf.Abs(footAt[0] - travelled) >= Mathf.Abs(footAt[1] - travelled) ? 0 : 1;
                if (Mathf.Abs(footAt[far] - travelled) > 0.03f) Begin(far, travelled);
            }
        }

        Place(left, leftRest, leftRestRotation, 0);
        Place(right, rightRest, rightRestRotation, 1);
    }

    void Begin(int foot, float to)
    {
        stepping = foot;
        stepFrom = footAt[foot];
        stepTo = to;
        stepProgress = 0f;
    }

    void Place(Transform boot, Vector3 rest, Quaternion restRotation, int foot)
    {
        float at = footAt[foot];
        float lift = 0f, pitch = 0f;
        if (stepping == foot)
        {
            float u = Mathf.Clamp01(stepProgress);
            at = Mathf.Lerp(stepFrom, stepTo, u * u * (3f - 2f * u));
            lift = Mathf.Sin(Mathf.PI * u) * footLift;
            // Heel up as it leaves (toe down), heel first as it lands (toe up).
            pitch = 30f * Mathf.Sin(Mathf.PI * u) * (1f - 2f * u);
        }
        // Along the way the scene carries the trainee, not along the body's facing: with the body turned a little, a
        // planted boot slid across the plank.
        boot.localPosition = rest + carryLocal * (at - travelled) + new Vector3(0f, lift, 0f);
        boot.localRotation = restRotation * Quaternion.Euler(pitch, 0f, 0f);
    }

    /// <summary>The boot in the air: 0 left, 1 right, -1 none.</summary>
    public int SteppingFoot => WalkMode ? walkStepping : stepping;
}
