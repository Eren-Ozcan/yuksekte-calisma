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
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !value;
        }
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
            }
            else sceneForward = bodyForward = heading;
            lastRigRotation = rig.rotation;
        }
        if (placement != null) lastPlacements = placement.Placements;
        Vector3 facing = BodyForward(heading, dt);

        // Under the neck, a little behind it along the body's own facing. Placed behind the eyes along the head's
        // facing, the whole body slid forward by a hand's width on every nod and sideways with every turn of the head.
        Vector3 neck = head.position - head.forward * NeckToEyeForward - head.up * NeckToEyeUp;
        Vector3 position = neck - facing * (backOffset - NeckToEyeForward);
        float floor = rig.position.y + surfaceOffset - (placement != null ? placement.Lift : 0f);
        // From the kick on (any drop) the boots go down with the rig from the first frame.
        bool falling = placement != null && placement.Drop > 0f;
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
        StepFeet(speed, dt);
        if (!falling) { StandOnSurface(left, position.y, floor); StandOnSurface(right, position.y, floor); }
        ApplyTremble(dt);
        // Hips from the neck's height (the eye height of a level head): a nod lowers the eyes by 15 cm, not the hips.
        PoseLegs(neck.y + NeckToEyeUp - position.y, head.position.y - position.y);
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

    /// <summary>Height of the torso mesh's top over the hip joints at scale 1 (Tools/Blender/boots.py).</summary>
    public const float TorsoTop = 0.50f;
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

    /// <param name="levelEyeHeight">Eye height with the head held level (from the neck): sets the hips, so a nod does not sink them.</param>
    /// <param name="eyeHeight">Where the eyes are now: the torso's top stays under them.</param>
    public void PoseLegs(float levelEyeHeight, float eyeHeight)
    {
        Init();
        float hipY = HipHeight(levelEyeHeight);
        eyeHeight = Mathf.Min(eyeHeight, levelEyeHeight);
        if (hips != null) hips.localPosition = new Vector3(0f, hipY, -HipsBack);
        if (torso != null)
        {
            // The jacket stands on the hips and is stretched so its top stays TorsoClearance under the eyes.
            torso.localPosition = new Vector3(0f, hipY, -HipsBack);
            torso.localScale = new Vector3(1f, TorsoScale(eyeHeight, hipY), 1f);
        }
        PoseLeg(legLeft, left, -1f, hipY);
        PoseLeg(legRight, right, 1f, hipY);
    }

    static void PoseLeg(Transform leg, Transform boot, float side, float hipY)
    {
        if (leg == null || boot == null) return;
        Vector3 bottom = boot.localPosition + new Vector3(0f, HemHeight, -HemBack);
        Vector3 top = new Vector3(side * HipJointX, hipY, -HipJointBack);
        Vector3 d = top - bottom;
        leg.localPosition = bottom;
        leg.localRotation = Quaternion.FromToRotation(Vector3.up, d);
        leg.localScale = new Vector3(1f, d.magnitude, 1f);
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
    public int SteppingFoot => stepping;
}
