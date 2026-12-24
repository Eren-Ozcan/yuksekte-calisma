using System;
using UnityEngine;

/// <summary>
/// The harness on the pallets, to take, look at and put back (docs/INTERACTION_PLAN.md, build contract slice 3, W3;
/// harness v3 of 2026-12-17). No physics engine: taking, following, settling and the fall are written out here, like the
/// rest of the film.
///
/// Two models (harness v3): the resting heap (<see cref="Target"/>, a plain mesh lying on the pallets, a child of the
/// stack) and the held harness (<see cref="HeldModel"/>, a skinned mesh hanging from its dorsal D-ring, with a
/// `GripPoint` at the ring and strap bone chains under `Root`). Only one is shown at a time. Without a held model (test
/// stand-ins) the resting model itself is carried with the offset it had when taken, as before v3.
///
/// - Take: a hand trigger or an index trigger goes down on a controller whose glove palm is within harnessReach
///   (0.2 m) of the harness, or a tracked hand's index pinch passes harnessPinch (0.8) that close. An input already down
///   when the hand comes into reach also takes it once the hand has stayed in reach harnessArriveHold (0.3 s) with that
///   input still down (a grip squeezed on the way); after the harness slipped from or was dropped by a hand, that hand's
///   input must come up first. The distance is to the nearest point of the shown model's own mesh box (local bounds,
///   turned with it; the skinned mesh's bind-pose box for the held one). The hands are the guided actions' (<see
///   cref="GuidedActions.TryGetHand"/>: test override, tracked hand, then the glove on a held controller). The other hand
///   can take it over the same way.
/// - Only while the film allows it (<see cref="Allowed"/>: a VoiceWaits run; never in FixedFilm, Idle or a pause) and
///   only in its window on the clock, from the `harness` cue until `nobody`. The clock stands at 41.1 s while the voice
///   waits for it, inside the window, and everything here runs on frame time, so it works during that wait.
/// - Held (v3): the resting heap is hidden and the held harness shown with its GripPoint at the palm centre (not below
///   the surface under it), upright: its back faces the eye (the head's heading to the palm; the hand's fingers when
///   there is no head or the palm is right under it), pitch and roll of the hand do not tilt it, turned harnessHeldTurn
///   (35 degrees) round so it reads as a 3D object, and with the head known its lower end leans harnessHeldLean (20
///   degrees) towards the body's middle. With the yaw from the fingers and straight down, a natural hold showed it
///   edge-on behind the forearm (2026-12-22). Within 0.25 m of the surface under
///   it, it tips over to lie the way the heap lies (flat 0.03 m over it), so taking it off the heap starts flat. The strap chains swing
///   (<see cref="HarnessStraps"/>) and rest on the pallets, plank or slab rather than sink into them. It goes when the
///   input that took it is let go.
/// - Let go with its grip point (v3; the pivot before) within harnessReturnDistance (0.4 m) of the pallet top: it settles
///   over harnessSettleTime (0.3 s) until its GripPoint lies where the heap's does, flat as the heap, its straps on the
///   pallets, then the heap is shown in its place. Anywhere else it falls straight down (gravity, from rest), turning to
///   lie flat, until its GripPoint is at the heap's grip height over the surface under it; there the heap is shown with
///   its GripPoint at that spot (its pose on the pallets turned only about the vertical): on the pallet stack's top, the
///   plank's top (<see cref="PlankMotion.TopAt"/>, followed while it lies there), the slab (the start spot's height), or
///   over the gap the street (slabHeight lower), where it is hidden harnessGoneAfter (2 s) after it was let go.
/// - Still held when the clock reaches `must_cross`: it slips from the hand and falls the same way. It can be taken
///   again with a fresh press until `nobody`; still held then (the window's end) it drops the same way.
/// - <see cref="ResetHarness"/> (Idle, restart): the heap back on the pallets, shown; the held model hidden.
/// The harness lightning at `harness` lights it wherever it is: the flash is a global shader value (_LightningFlash).
/// Tests drive it without a headset: <see cref="HandOverride"/>, <see cref="InputOverride"/> and <see cref="Step"/>.
/// </summary>
public class HarnessGrab : MonoBehaviour
{
    public enum Pose { Resting, Held, Settling, Falling, Lying, Gone }

    /// <summary>What one hand presses this frame: the controller's hand and index triggers, a tracked hand's pinch.</summary>
    public struct GrabInput
    {
        public bool handTrigger;
        public bool indexTrigger;
        public float pinch;
        /// <summary>The hand is not tracked this frame, so its pinch is not known.</summary>
        public bool lost;

        public GrabInput(bool handTrigger, bool indexTrigger, float pinch = 0f)
        {
            this.handTrigger = handTrigger;
            this.indexTrigger = indexTrigger;
            this.pinch = pinch;
            lost = false;
        }
    }

    [SerializeField] PrototypeSettings settings;
    [SerializeField] CueTimeline timeline;
    [Tooltip("The resting harness (the heap), a child of its pallet stack (its pose there at the first frame is the rest pose).")]
    [SerializeField] Transform harness;
    [Tooltip("The held harness (v3): a skinned model hanging from its GripPoint, strap chains under its Root. Hidden until taken.")]
    [SerializeField] Transform heldModel;
    [Tooltip("Where the hands are: the guided actions' hands (tracked hand, else the glove on a held controller).")]
    [SerializeField] GuidedActions actions;
    [Tooltip("The tracked hands, for the index pinch.")]
    [SerializeField] OVRHand rightHand;
    [SerializeField] OVRHand leftHand;
    [Tooltip("The start spot: its height is the slab top and its forward runs along the plank towards the gap.")]
    [SerializeField] Transform startSpot;
    [Tooltip("The plank: the harness lies on its top where it falls onto it.")]
    [SerializeField] PlankMotion plank;

    // Input bits per hand.
    const int HandBit = 1, IndexBit = 2, PinchBit = 4;
    const float Slack = 1e-4f;
    /// <summary>The held harness's grip stays this far above the surface under the hand, metres.</summary>
    const float GripClearance = 0.03f;
    /// <summary>Under this height of the grip over the surface below it the held harness starts to lie down, metres.</summary>
    const float LowHang = 0.25f;
    /// <summary>The grip moving further than this in one frame is a jump of the hand, not a motion, metres.</summary>
    const float JumpDistance = 0.4f;
    /// <summary>
    /// The held harness turning further than this in one frame is a snap (tracking), not a motion of the wrist (1,440
    /// degrees a second at 72 fps): the straps are carried round with it instead of whipped. Degrees.
    /// </summary>
    const float TurnJump = 20f;
    /// <summary>After it comes to rest (put back, the held harness lying), the straps keep moving this long, seconds.</summary>
    const float StrapsAfterRest = 2f;
    /// <summary>While the film lays it down and it lies there, a strap point moves at most this fast (beyond being carried), m/s.</summary>
    const float LaidDownStrapSpeed = 1.5f;
    /// <summary>
    /// Taken up again from lying (folded on the pallets, the plank or the slab), a strap point moves at most this fast
    /// while the straps unfold and hang down (they swung down at up to 3 m/s: "too fast", user 2026-12-22), m/s.
    /// </summary>
    const float PickupStrapSpeed = 0.9f;
    /// <summary>
    /// ...until every strap point is within PickupHungDistance of where it hangs at rest (at most PickupSlowMax), then
    /// the limit eases off over PickupEaseOut. A fixed 0.8 s let a strap still lying out sideways drop at 2.8 m/s.
    /// </summary>
    const float PickupHungDistance = 0.08f;
    const float PickupSlowMax = 2f;
    /// <summary>
    /// Taken up again from lying, it rises from lying to upright at most this fast (share of the full tip per second):
    /// lifted through LowHang it tipped up in about 4 frames and whipped the strap tips at 3 m/s (2026-12-22).
    /// </summary>
    const float PickupTiltRate = 1.5f;
    const float PickupEaseOut = 0.6f;
    /// <summary>The palm nearer than this to straight under the eye (horizontally): the yaw comes from the fingers, metres.</summary>
    const float FacingMinReach = 0.12f;
    /// <summary>The straps' half thickness: how far above a surface their bone points stay, metres.</summary>
    public const float StrapRadius = 0.012f;
    /// <summary>A strap point in the pallets goes out through the top unless a side is nearer by more than this, metres.</summary>
    const float TopBias = 0.02f;

    bool initialized;
    Vector3 restLocalPosition;
    Quaternion restLocalRotation = Quaternion.identity;
    Bounds localBounds;
    bool hasStack;
    Bounds stackBounds;
    Renderer[] renderers = new Renderer[0];
    bool[] rendererShown = new bool[0];

    // Harness v3: the held model, its grip and the heap's grip (each in its own model's frame), the strap chains.
    Renderer[] heldRenderers = new Renderer[0];
    Bounds heldBounds;
    Transform heldGrip;
    Vector3 heldGripPosition;
    Quaternion heldGripRotation = Quaternion.identity;
    Vector3 restGripPosition;
    Quaternion restGripRotation = Quaternion.identity;
    HarnessStraps straps;
    bool swapped;
    Vector3 heldForward = Vector3.forward;
    Transform head;
    float pickupClock = float.PositiveInfinity;
    /// <summary>When the straps had hung down after a take from lying (pickupClock time), or infinity while they unfold.</summary>
    float pickupHungAt = float.PositiveInfinity;
    /// <summary>How far the held harness lies down now (0 upright, 1 lying as the heap), eased while picking up.</summary>
    float heldLie;

    readonly int[] previous = new int[2];
    readonly int[] now = new int[2];
    readonly bool[] pinchOn = new bool[2];
    readonly float[] arriveClock = new float[2];
    readonly bool[] mustLift = new bool[2];
    int holder = -1;
    int holdMask;
    Vector3 offsetPosition;
    Quaternion offsetRotation = Quaternion.identity;

    float settleClock;
    /// <summary>The held harness's upright pose in the hand last placed (its heading, for a fall).</summary>
    Quaternion heldUpright = Quaternion.identity;
    /// <summary>The held harness's pose in the hand before the inward lean (its heading and turn); for tests.</summary>
    public Quaternion HeldUpright => heldUpright;
    float restClock;
    Vector3 settleFrom;
    /// <summary>The straps were laid in their folded shape by the put back (cleared when the harness is taken again).</summary>
    bool strapsLaid;
    Quaternion settleFromRotation;

    float fallSpeed, fallClock, fallDuration, targetY;
    Quaternion fallFromRotation, flatRotation;
    bool onPlank;
    bool toStreet;
    float goneClock;
    // The clock at the last step, to see it pass `must_cross` (the slip) without the film's cue.
    float lastClock = float.NaN;

    public enum Surface { Slab, Stack, Plank, Street }

    public PrototypeSettings Settings { get => settings; set => settings = value; }
    public CueTimeline Timeline { get => timeline; set => timeline = value; }
    /// <summary>The resting harness (the heap on the pallets; without a held model, also the one carried).</summary>
    public Transform Target { get => harness; set { harness = value; initialized = false; } }
    /// <summary>The held harness (v3), or null: then the resting model is carried.</summary>
    public Transform HeldModel { get => heldModel; set { heldModel = value; initialized = false; } }
    public GuidedActions Actions { get => actions; set => actions = value; }
    /// <summary>The trainee's head (the eye): the held harness turns its back to it. The guided actions' head unless set (tests).</summary>
    public Transform Head { get => head != null ? head : actions != null ? actions.Head : null; set => head = value; }
    public Transform StartSpot { get => startSpot; set => startSpot = value; }
    public PlankMotion Plank { get => plank; set => plank = value; }

    /// <summary>
    /// The film allows taking it in this run: set by <see cref="FilmDirector"/> at the start of a VoiceWaits run, cleared
    /// at Idle. Never in FixedFilm ("FixedFilm stays as it is").
    /// </summary>
    public bool Allowed { get; set; }

    /// <summary>Test and preview hook: replaces the hand on a side (argument: true for the right hand).</summary>
    public Func<bool, (bool present, HandFrame frame)> HandOverride { get; set; }
    /// <summary>Test and preview hook: replaces the triggers and the pinch read on a side (argument: true for the right hand).</summary>
    public Func<bool, GrabInput> InputOverride { get; set; }

    public Pose Current { get; private set; } = Pose.Resting;
    public bool Held => Current == Pose.Held;
    /// <summary>Fallen into the street and hidden: nothing left to take until the next run.</summary>
    public bool Gone => Current == Pose.Gone;
    /// <summary>The hand that holds it: true right, false left; only while <see cref="Held"/>.</summary>
    public bool HeldInRight => holder == 1;
    /// <summary>Where the last fall ends or ended.</summary>
    public Surface LandsOn { get; private set; } = Surface.Slab;
    /// <summary>The held model is the one shown (held, settling, falling, or put back and lying there; v3).</summary>
    public bool HeldShown { get { Init(); return swapped; } }
    /// <summary>The held harness's strap chains (v3), or null.</summary>
    public HarnessStraps Straps { get { Init(); return straps; } }

    /// <summary>The middle of the shown model's own mesh box, in the world: what the gaze and the hint arrow aim at.</summary>
    public Vector3 Centre
    {
        get
        {
            Init();
            if (swapped) return heldModel.TransformPoint(heldBounds.center);
            return harness != null ? harness.TransformPoint(localBounds.center) : transform.position;
        }
    }

    /// <summary>
    /// The shown model's grip in the world: the held harness's GripPoint, the heap's GripPoint, or (no held model) the
    /// carried model's pivot. Put back is measured from here.
    /// </summary>
    public Vector3 GripPosition
    {
        get
        {
            Init();
            if (swapped) return heldGrip.position;
            if (harness == null) return transform.position;
            return heldModel != null ? harness.TransformPoint(restGripPosition) : harness.position;
        }
    }

    /// <summary>
    /// How far off a gaze the harness is, degrees: off its centre; while the held harness is shown, off the nearest of
    /// six points on its hanging line, from the grip (in the hand) down to the bottom of its box (harness v3: the centre
    /// hangs about 0.37 m under the hand, so a look at the hand and the top of the harness counts too).
    /// </summary>
    public float LookAngle(Vector3 eye, Vector3 forward)
    {
        Init();
        if (!swapped) return Vector3.Angle(forward, Centre - eye);
        Vector3 top = heldGripPosition, bottom = new Vector3(heldBounds.center.x, heldBounds.min.y, heldBounds.center.z);
        float best = 180f;
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = heldModel.TransformPoint(Vector3.Lerp(top, bottom, i / 5f));
            best = Mathf.Min(best, Vector3.Angle(forward, p - eye));
        }
        return best;
    }

    /// <summary>Its pose on the pallets, in the world.</summary>
    public Vector3 RestPosition
    {
        get
        {
            Init();
            var parent = harness != null ? harness.parent : null;
            return parent != null ? parent.TransformPoint(restLocalPosition) : restLocalPosition;
        }
    }

    public Quaternion RestRotation
    {
        get
        {
            Init();
            var parent = harness != null ? harness.parent : null;
            return parent != null ? parent.rotation * restLocalRotation : restLocalRotation;
        }
    }

    /// <summary>The heap's GripPoint at its pose on the pallets, in the world (the pivot without a held model).</summary>
    public Vector3 RestGripPosition => RestPosition + RestRotation * (heldModel != null ? restGripPosition : Vector3.zero);

    /// <summary>Inside its window on the clock: from the `harness` cue until `nobody` (the clock holding at 41.1 s included).</summary>
    public bool InWindow
    {
        get
        {
            if (timeline == null || !timeline.Running) return false;
            float opens = timeline.TimeOf("harness");
            if (float.IsNaN(opens)) return false;
            float ends = timeline.TimeOf("nobody");
            return timeline.Time >= opens - Slack && (float.IsNaN(ends) || timeline.Time < ends - Slack);
        }
    }

    /// <summary>It can be taken now: allowed in this run, inside the window, not paused, not gone.</summary>
    public bool CanTake => Allowed && InWindow && !timeline.Paused && Current != Pose.Gone;

    static PrototypeSettings defaults;
    PrototypeSettings Cfg
    {
        get
        {
            if (settings != null) return settings;
            if (actions != null && actions.Settings != null) return actions.Settings;
            if (defaults == null)
            {
                defaults = ScriptableObject.CreateInstance<PrototypeSettings>();
                defaults.hideFlags = HideFlags.HideAndDontSave;
            }
            return defaults;
        }
    }

    void Awake() => Init();

    /// <summary>The rest pose, the models' own mesh boxes and the pallet stack's, read once (lazily, as PlankMotion does).</summary>
    void Init()
    {
        if (initialized || harness == null) return;
        initialized = true;
        restLocalPosition = harness.localPosition;
        restLocalRotation = harness.localRotation;
        localBounds = MeshBox(harness, harness, null, out _);
        renderers = harness.GetComponentsInChildren<Renderer>(true);
        rendererShown = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++) rendererShown[i] = renderers[i].enabled;
        var stack = harness.parent;
        if (stack != null) stackBounds = MeshBox(stack, stack, harness, out hasStack);

        swapped = false;
        straps = null;
        heldRenderers = new Renderer[0];
        restGripPosition = Vector3.zero;
        restGripRotation = Quaternion.identity;
        if (heldModel == null) return;
        var restGrip = FindDeep(harness, "GripPoint");
        if (restGrip != null)
        {
            restGripPosition = harness.InverseTransformPoint(restGrip.position);
            restGripRotation = Quaternion.Inverse(harness.rotation) * restGrip.rotation;
        }
        heldGrip = FindDeep(heldModel, "GripPoint");
        if (heldGrip == null) heldGrip = heldModel;
        heldGripPosition = heldModel.InverseTransformPoint(heldGrip.position);
        heldGripRotation = Quaternion.Inverse(heldModel.rotation) * heldGrip.rotation;
        heldBounds = MeshBox(heldModel, heldModel, null, out _);
        heldRenderers = heldModel.GetComponentsInChildren<Renderer>(true);
        var root = FindDeep(heldModel, "Root");
        if (root != null)
        {
            straps = new HarnessStraps(heldModel, root, heldModel.GetComponentInChildren<SkinnedMeshRenderer>(true));
            straps.Collide = CollideStrap;
        }
        SetHeldShown(false);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root)
        {
            var found = FindDeep(c, name);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>
    /// The box round every mesh under root (but not under skip), in space's local frame: plain meshes and skinned ones
    /// (their bind-pose mesh, in the renderer's own frame).
    /// </summary>
    static Bounds MeshBox(Transform root, Transform space, Transform skip, out bool found)
    {
        found = false;
        var box = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (skip != null && r.transform.IsChildOf(skip)) continue;
            Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                : r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (mesh == null) continue;
            var b = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = space.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (!found) { box = new Bounds(p, Vector3.zero); found = true; }
                else box.Encapsulate(p);
            }
        }
        return box;
    }

    /// <summary>Distance from a world point to the nearest point of the shown model's own mesh box, metres.</summary>
    public float DistanceTo(Vector3 point)
    {
        Init();
        if (harness == null) return float.PositiveInfinity;
        Transform space = swapped ? heldModel : harness;
        Bounds box = swapped ? heldBounds : localBounds;
        Vector3 nearest = space.TransformPoint(box.ClosestPoint(space.InverseTransformPoint(point)));
        return Vector3.Distance(nearest, point);
    }

    /// <summary>Back on the pallets and shown, nothing held (Idle, restart). Call while the view is black.</summary>
    public void ResetHarness()
    {
        Init();
        holder = -1;
        holdMask = 0;
        previous[0] = previous[1] = 0;
        pinchOn[0] = pinchOn[1] = false;
        arriveClock[0] = arriveClock[1] = 0f;
        mustLift[0] = mustLift[1] = false;
        goneClock = 0f;
        toStreet = false;
        onPlank = false;
        lastClock = float.NaN;
        pickupClock = float.PositiveInfinity;
        Current = Pose.Resting;
        if (harness == null) return;
        harness.localPosition = restLocalPosition;
        harness.localRotation = restLocalRotation;
        swapped = false;
        strapsLaid = false;
        SetHeldShown(false);
        SetShown(true);
    }

    /// <summary>`must_cross`: a harness still in the hand slips from it and falls.</summary>
    public void Slip()
    {
        if (Held) Drop();
    }

    void Update() => Step(Time.deltaTime);

    /// <summary>One frame: read the hands, take, follow, let go, settle or fall. Public so tests drive it without frames.</summary>
    public void Step(float dt)
    {
        Init();
        if (harness == null || (timeline != null && timeline.Paused)) return;
        var c = Cfg;
        for (int side = 0; side < 2; side++)
        {
            now[side] = ReadInput(side == 1, c, dt);
            if (now[side] == 0) mustLift[side] = false;
        }

        // `must_cross`: the film calls Slip on the cue; the clock passing it here does the same without a film.
        float clock = timeline != null && timeline.Running ? timeline.Time : float.NaN;
        float mustCross = timeline != null ? timeline.TimeOf("must_cross") : float.NaN;
        if (Held && !float.IsNaN(mustCross) && !float.IsNaN(clock) && clock >= mustCross - Slack
            && (float.IsNaN(lastClock) || lastClock < mustCross - Slack || lastClock > clock)) Drop();
        lastClock = clock;
        if (Held && !InWindow) Drop();
        if (Held && (now[holder] & holdMask) == 0) Release(c);

        if (CanTake)
        {
            // The right hand first when both go down in the same frame.
            for (int side = 1; side >= 0; side--)
            {
                if (Held && holder == side) { arriveClock[side] = 0f; continue; }
                HandFrame frame = default;
                bool inReach = now[side] != 0 && TryHand(side == 1, out frame) && DistanceTo(frame.PalmCentre) <= c.harnessReach + Slack;
                if (!inReach) { arriveClock[side] = 0f; continue; }
                int down = now[side] & ~previous[side];
                if (down != 0)
                {
                    Take(side, down, frame);
                    break;
                }
                // Already down when the hand came into reach: takes after harnessArriveHold in reach; only off the
                // pallets or the ground (taking it over from the other hand needs a fresh press).
                if (mustLift[side] || Held) continue;
                arriveClock[side] += dt;
                if (arriveClock[side] >= c.harnessArriveHold - Slack)
                {
                    Take(side, now[side], frame);
                    break;
                }
            }
        }
        else arriveClock[0] = arriveClock[1] = 0f;
        previous[0] = now[0];
        previous[1] = now[1];

        switch (Current)
        {
            case Pose.Held: Follow(dt, c); break;
            case Pose.Settling: Settle(dt, c); break;
            case Pose.Resting:
                // The held harness put back: its straps finish folding (StrapLayTime), then nothing moves.
                if (swapped && strapsLaid && layClock < StrapLayTime) LayStraps(dt);
                if (swapped && !strapsLaid && restClock < StrapsAfterRest)
                {
                    restClock += dt;
                    TickStraps(dt, c);
                }
                break;
            case Pose.Falling: Fall(dt, c); break;
            case Pose.Lying:
                if (onPlank && plank != null)
                {
                    Vector3 p = harness.position;
                    harness.position = new Vector3(p.x, plank.TopAt(p), p.z);
                    if (swapped)
                    {
                        // The held harness rides the plank's top too, its straps carried with it.
                        Vector3 g = heldGrip.position;
                        Vector3 fromPosition = heldModel.position;
                        Quaternion fromRotation = heldModel.rotation;
                        SetHeldGrip(new Vector3(g.x, plank.TopAt(g) + restGripPosition.y, g.z), heldModel.rotation);
                        if ((heldModel.position - fromPosition).sqrMagnitude > 1e-12f) straps?.Carry(fromPosition, fromRotation);
                    }
                }
                // The held harness fallen there: its straps finish settling, then stop.
                if (swapped && restClock < StrapsAfterRest)
                {
                    restClock += dt;
                    TickStraps(dt, c);
                }
                break;
        }
        if (toStreet && Current != Pose.Gone && Current != Pose.Held)
        {
            goneClock += dt;
            if (goneClock >= c.harnessGoneAfter - Slack)
            {
                Current = Pose.Gone;
                SetShown(false);
                SetHeldShown(false);
                swapped = false;
            }
        }
    }

    /// <summary>A pinch lives on this long after its hand is lost to tracking, seconds.</summary>
    public const float LostHandGrace = 0.5f;
    readonly float[] lostFor = new float[2];

    int ReadInput(bool right, PrototypeSettings c, float dt)
    {
        GrabInput input;
        if (InputOverride != null) input = InputOverride(right);
        else
        {
            var hand = right ? rightHand : leftHand;
            float pinch = hand != null && hand.IsTracked ? hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) : 0f;
            input = new GrabInput(false, false, pinch) { lost = hand != null && !hand.IsTracked };
            if (OVRManager.instance != null)
            {
                // Touch controllers only: with hand tracking OVRInput maps a pinch to buttons (as TrainerControls notes).
                const OVRInput.Controller touch = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;
                input.handTrigger = OVRInput.Get(right ? OVRInput.RawButton.RHandTrigger : OVRInput.RawButton.LHandTrigger, touch);
                input.indexTrigger = OVRInput.Get(right ? OVRInput.RawButton.RIndexTrigger : OVRInput.RawButton.LIndexTrigger, touch);
            }
        }
        int side = right ? 1 : 0;
        lostFor[side] = input.lost ? lostFor[side] + dt : 0f;
        // A pinch takes over harnessPinch and lets go under harnessPinchRelease, so a wavering pinch does not drop it.
        // A hand lost for a moment has not let go: the harness waits where it was (Follow).
        if (input.lost && pinchOn[side] && lostFor[side] <= LostHandGrace) { }
        else if (input.pinch > c.harnessPinch) pinchOn[side] = true;
        else if (input.pinch < c.harnessPinchRelease) pinchOn[side] = false;
        return (input.handTrigger ? HandBit : 0) | (input.indexTrigger ? IndexBit : 0) | (pinchOn[side] ? PinchBit : 0);
    }

    bool TryHand(bool right, out HandFrame frame)
    {
        if (HandOverride != null)
        {
            bool present;
            (present, frame) = HandOverride(right);
            return present;
        }
        if (actions != null) return actions.TryGetHand(right, out frame);
        frame = default;
        return false;
    }

    static Quaternion HandRotation(HandFrame frame) => ControllerHands.GloveRotation(frame);

    void Take(int side, int mask, HandFrame frame)
    {
        // Lying (put back or fallen) before this take: the straps lie folded or spread out.
        bool fromLying = Current == Pose.Resting || Current == Pose.Lying || Current == Pose.Settling;
        // Taken over by the other hand: the first must let go before it can take it back.
        if (holder >= 0 && holder != side) mustLift[holder] = true;
        holder = side;
        holdMask = mask;
        arriveClock[0] = arriveClock[1] = 0f;
        toStreet = false;
        goneClock = 0f;
        onPlank = false;
        Current = Pose.Held;
        strapsLaid = false;
        if (heldModel != null)
        {
            if (!swapped)
            {
                swapped = true;
                SetShown(false);
                SetHeldShown(true);
                heldForward = Vector3.zero;
                pickupClock = float.PositiveInfinity;
                PlaceHeld(frame, Cfg);
                straps?.Reset();
            }
            else
            {
                // Taken up again where it lay: the grip comes to the palm and the straps come along with the harness,
                // then unfold and hang down slowly (PickupStrapSpeed).
                if (fromLying) { pickupClock = 0f; pickupHungAt = float.PositiveInfinity; }
                Vector3 fromPosition = heldModel.position;
                Quaternion fromRotation = heldModel.rotation;
                PlaceHeld(frame, Cfg, 0f);
                straps?.Carry(fromPosition, fromRotation, true, true);
            }
            return;
        }
        Quaternion hand = HandRotation(frame);
        Quaternion inverse = Quaternion.Inverse(hand);
        offsetPosition = inverse * (harness.position - frame.Wrist);
        offsetRotation = inverse * harness.rotation;
    }

    void Follow(float dt, PrototypeSettings c)
    {
        // A hand lost for a moment (tracking) leaves the harness where it was; letting go of the input drops it.
        if (TryHand(holder == 1, out HandFrame frame))
        {
            if (swapped)
            {
                Vector3 before = heldGrip.position;
                Vector3 fromPosition = heldModel.position;
                Quaternion fromRotation = heldModel.rotation;
                PlaceHeld(frame, c, dt);
                // The hand jumped (tracking lost and found far away): the straps start again hanging, not flung.
                if ((heldGrip.position - before).sqrMagnitude > JumpDistance * JumpDistance) straps?.Reset();
                // The hand's turn snapped: the straps go round with it.
                else if (Quaternion.Angle(fromRotation, heldModel.rotation) > TurnJump) straps?.Carry(fromPosition, fromRotation);
            }
            else
            {
                Quaternion hand = HandRotation(frame);
                harness.SetPositionAndRotation(frame.Wrist + hand * offsetPosition, hand * offsetRotation);
            }
        }
        if (swapped) TickStraps(dt, c);
    }

    /// <summary>
    /// The held harness on the hand: its GripPoint at the palm centre (kept GripClearance above the surface under it),
    /// upright, its back towards the eye (else along the hand's fingers) and turned harnessHeldTurn round.
    /// </summary>
    void PlaceHeld(HandFrame frame, PrototypeSettings c, float dt = -1f)
    {
        var eye = Head;
        Vector3 away = Vector3.zero;
        if (eye != null)
        {
            Vector3 d = frame.PalmCentre - eye.position;
            d.y = 0f;
            if (d.magnitude >= FacingMinReach) away = d.normalized;
        }
        if (away != Vector3.zero) heldForward = away;
        else
        {
            Vector3 fingers = Flat(frame.Forward);
            if (fingers == Vector3.zero) fingers = Flat(-frame.PalmNormal);
            // Fingers straight up or down: keep the last heading rather than spin. Right under the eye with a heading
            // from it already: keep that one.
            if (fingers != Vector3.zero && (heldForward == Vector3.zero || (eye == null && Mathf.Abs(frame.Forward.y) < 0.97f)))
                heldForward = fingers;
        }
        if (heldForward == Vector3.zero) heldForward = Flat(heldModel.forward) != Vector3.zero ? Flat(heldModel.forward) : Vector3.forward;
        float turn = (holder == 0 ? -1f : 1f) * c.harnessHeldTurn;
        Quaternion upright = Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.LookRotation(heldForward, Vector3.up);
        // With the eye known, the lower end leans towards the body's middle (left for the right hand), round the grip.
        Quaternion hang = eye != null && heldForward != Vector3.zero
            ? Quaternion.AngleAxis((holder == 0 ? 1f : -1f) * c.harnessHeldLean, heldForward) * upright
            : upright;
        Vector3 grip = frame.PalmCentre;
        float surface = SurfaceUnder(grip, out _);
        if (grip.y < surface + GripClearance) grip.y = surface + GripClearance;
        // Low over a surface (taking it off the heap, lowering it) it lies down the way the heap lies, so its back pad
        // does not stand in the pallets: fully flat at GripClearance, upright from LowHang up.
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((surface + LowHang - grip.y) / (LowHang - GripClearance)));
        // Taken up again from lying: it rises at most PickupTiltRate (lowering it again follows at once); else at once.
        bool easing = dt >= 0f && Current == Pose.Held && pickupClock < PickupSlowMax + PickupEaseOut;
        heldLie = easing ? (t < heldLie ? Mathf.MoveTowards(heldLie, t, PickupTiltRate * dt) : t) : t;
        t = heldLie;
        heldUpright = upright;
        Quaternion rotation = t <= 0f ? hang : Quaternion.Slerp(hang, HeldLying(FlatRotation(HeapAsHeld(upright))), t);
        SetHeldGrip(grip, rotation);
    }

    /// <summary>Places the held model so its GripPoint is at grip, the model turned by rotation.</summary>
    void SetHeldGrip(Vector3 grip, Quaternion rotation)
    {
        heldModel.SetPositionAndRotation(grip - rotation * heldGripPosition, rotation);
    }

    void TickStraps(float dt, PrototypeSettings c)
    {
        if (straps == null) return;
        straps.Gravity = Mathf.Max(0.1f, c.gravity);
        straps.Damping = c.harnessStrapDamping;
        straps.Stiffness = c.harnessStrapStiffness;
        straps.MaxBend = c.harnessStrapBend;
        // Laid down by the film (settling, then lying there, or landed from a fall): slow straps; in the hand and falling, free.
        bool laidDown = Current == Pose.Settling || Current == Pose.Resting || Current == Pose.Lying;
        float limit = laidDown ? LaidDownStrapSpeed : float.PositiveInfinity;
        bool pickingUp = Current == Pose.Held && pickupClock < PickupSlowMax + PickupEaseOut
                         && pickupClock < pickupHungAt + PickupEaseOut;
        straps.SpeedLimitRelative = pickingUp;
        if (pickingUp)
        {
            pickupClock += dt;
            if (float.IsPositiveInfinity(pickupHungAt) && (StrapsHung() || pickupClock >= PickupSlowMax)) pickupHungAt = pickupClock;
            // Slow while the straps unfold and come down, then the limit grows to the free swing's cap (3 m/s) and goes.
            float ease = float.IsPositiveInfinity(pickupHungAt) ? 0f : Mathf.Clamp01((pickupClock - pickupHungAt) / PickupEaseOut);
            limit = ease >= 1f ? float.PositiveInfinity : Mathf.Lerp(PickupStrapSpeed, 3f, ease * ease);
        }
        straps.SpeedLimit = limit;
        // Leg loops lying across their bones rest on the surface (out of the hand only).
        straps.UseReach = laidDown || Current == Pose.Falling;
        straps.Tick(dt);
    }

    /// <summary>True when every strap point is within PickupHungDistance of where it hangs at rest.</summary>
    bool StrapsHung()
    {
        float limit = PickupHungDistance * PickupHungDistance;
        for (int k = 0; k < straps.ChainCount; k++)
            for (int i = 1; i < straps.PointCount(k); i++)
                if ((straps.Point(k, i) - straps.RestPoint(k, i)).sqrMagnitude > limit) return false;
        return true;
    }

    /// <summary>
    /// Keeps a strap point out of the pallet stack (pushed out through its nearest face, the bottom excepted), above the
    /// plank's top over the plank, and above the slab (or the street over the gap).
    /// </summary>
    bool CollideStrap(ref Vector3 p)
    {
        bool moved = false;
        var stack = harness != null ? harness.parent : null;
        if (hasStack && stack != null)
        {
            Vector3 local = stack.InverseTransformPoint(p);
            Vector3 min = stackBounds.min - Vector3.one * StrapRadius, max = stackBounds.max + Vector3.one * StrapRadius;
            if (local.x > min.x && local.x < max.x && local.y > stackBounds.min.y && local.y < max.y && local.z > min.z && local.z < max.z)
            {
                float up = max.y - local.y, px = max.x - local.x, nx = local.x - min.x, pz = max.z - local.z, nz = local.z - min.z;
                float side = Mathf.Min(Mathf.Min(px, nx), Mathf.Min(pz, nz));
                // Out through the nearest face, the top preferred by a little (a strap along a side face stays there).
                if (up <= side + TopBias) local.y = max.y;
                else if (side == px) local.x = max.x;
                else if (side == nx) local.x = min.x;
                else if (side == pz) local.z = max.z;
                else local.z = min.z;
                p = stack.TransformPoint(local);
                moved = true;
            }
        }
        if (plank != null)
        {
            Vector3 local = plank.transform.InverseTransformPoint(p);
            Bounds b = plank.RestBounds;
            if (Mathf.Abs(local.x - b.center.x) <= b.extents.x && Mathf.Abs(local.z - b.center.z) <= b.extents.z)
            {
                float top = plank.TopAt(p) + StrapRadius;
                if (p.y < top && p.y > top - 0.15f) { p.y = top; moved = true; }
            }
        }
        float ground = GroundUnder(p) + StrapRadius;
        if (p.y < ground) { p.y = ground; moved = true; }
        return moved;
    }

    /// <summary>The slab's height under a world point, or the street's over the gap (no stack, no plank).</summary>
    float GroundUnder(Vector3 p)
    {
        var c = Cfg;
        float slab = startSpot != null ? startSpot.position.y : 0f;
        if (startSpot != null)
        {
            Vector3 along = Flat(startSpot.forward);
            float s = Vector3.Dot(p - startSpot.position, along) - c.startToEdge;
            if (along != Vector3.zero && s > 0f && s < c.gapWidth) return slab - c.slabHeight;
        }
        return slab;
    }

    /// <summary>Let go: back to the pallets when near them, else a fall.</summary>
    void Release(PrototypeSettings c)
    {
        // Another input of the same hand still down must not take it straight back.
        if (holder >= 0) mustLift[holder] = now[holder] != 0;
        holder = -1;
        holdMask = 0;
        if (DistanceToPalletTop(GripPosition) <= c.harnessReturnDistance + Slack)
        {
            settleClock = 0f;
            Transform moving = swapped ? heldModel : harness;
            settleFrom = moving.position;
            settleFromRotation = moving.rotation;
            Current = Pose.Settling;
        }
        else StartFall();
    }

    /// <summary>
    /// From a world point to the pallet top: the nearest point of the stack's top face; without a stack (a test
    /// stand-in), to the harness's pose on the pallets.
    /// </summary>
    public float DistanceToPalletTop(Vector3 p)
    {
        Init();
        var stack = harness != null ? harness.parent : null;
        if (!hasStack || stack == null) return Vector3.Distance(p, RestGripPosition);
        Vector3 local = stack.InverseTransformPoint(p);
        Vector3 min = stackBounds.min, max = stackBounds.max;
        Vector3 onTop = new Vector3(Mathf.Clamp(local.x, min.x, max.x), max.y, Mathf.Clamp(local.z, min.z, max.z));
        return Vector3.Distance(stack.TransformPoint(onTop), p);
    }

    /// <summary>Out of the hand without letting go (it slipped): always a fall; that hand must let go before it takes again.</summary>
    void Drop()
    {
        if (holder >= 0) mustLift[holder] = true;
        holder = -1;
        holdMask = 0;
        StartFall();
    }

    /// <summary>The held model's rotation that lays its GripPoint the way the heap's lies at the given heap rotation.</summary>
    Quaternion HeldLyingAs(Quaternion heapRotation) => heapRotation * restGripRotation * Quaternion.Inverse(heldGripRotation);

    /// <summary>
    /// The held model lying on a surface, turned about the vertical as the heap at heapRotation: its GripPoint where and
    /// headed as the heap's, but its back pad down (round 2). Back side up, as the heap lies, its 3D shape (the shoulder
    /// arch and the front straps 15-17 cm in front of the back, rigid on Root) stood 13.5 cm into the pallets; back
    /// down, that depth stands up from the surface, as a real harness dropped on its back.
    /// </summary>
    Quaternion HeldLying(Quaternion heapRotation) => HeldLyingAs(heapRotation) * BackDown;
    /// <summary>Half a turn about the held model's own vertical (the line of its straps): back side up becomes back down.</summary>
    static readonly Quaternion BackDown = Quaternion.AngleAxis(180f, Vector3.up);

    /// <summary>The heap's rotation whose GripPoint is turned as the held model's is now.</summary>
    Quaternion HeapAsHeld() => HeapAsHeld(heldModel.rotation);
    Quaternion HeapAsHeld(Quaternion held) => held * heldGripRotation * Quaternion.Inverse(restGripRotation);

    void Settle(float dt, PrototypeSettings c)
    {
        settleClock += dt;
        float u = c.harnessSettleTime > 0f ? Mathf.Clamp01(settleClock / c.harnessSettleTime) : 1f;
        if (swapped)
        {
            // The held harness lies down onto the heap's grip, flat as the heap, its straps on the pallets; then the swap.
            float sHeld = Mathf.SmoothStep(0f, 1f, u);
            Quaternion toRotation = HeldLying(RestRotation);
            Vector3 toPosition = RestGripPosition - toRotation * heldGripPosition;
            // The film lays it down: the straps are carried along as they hang (not whipped round by the turn), and
            // fall onto the pallets from there.
            // User feedback 2026-12-19: left to fall, the straps hung over the pallets' edge in the way. They are laid
            // instead: folded flat beside the back pad, eased in over the same settle time.
            if (straps != null && !strapsLaid)
            {
                PlanLaidStraps(toPosition, toRotation);
                strapsLaid = true;
                layClock = 0f;
            }
            heldModel.SetPositionAndRotation(Vector3.Lerp(settleFrom, toPosition, sHeld), Quaternion.Slerp(settleFromRotation, toRotation, sHeld));
            LayStraps(dt);
            if (u < 1f - Slack) return;
            // Round 2 (supervisor, 2026-12-17): the held harness stays, lying where the heap lay, instead of a swap to
            // the heap's different shape; the heap (hidden) is back at its pose. Restart (ResetHarness) shows the heap.
            harness.localPosition = restLocalPosition;
            harness.localRotation = restLocalRotation;
            restClock = 0f;
            Current = Pose.Resting;
            return;
        }
        if (u >= 1f - Slack)
        {
            harness.localPosition = restLocalPosition;
            harness.localRotation = restLocalRotation;
            Current = Pose.Resting;
            return;
        }
        float s = Mathf.SmoothStep(0f, 1f, u);
        harness.SetPositionAndRotation(Vector3.Lerp(settleFrom, RestPosition, s), Quaternion.Slerp(settleFromRotation, RestRotation, s));
    }

    /// <summary>
    /// Plans the folded strap shape for the held harness lying at framePosition, frameRotation on the pallets: the
    /// lowest layer on the stack's top, the fold run as long as the top leaves room for along the run (less a margin).
    /// </summary>
    void PlanLaidStraps(Vector3 framePosition, Quaternion frameRotation)
    {
        Vector3 along = straps.LaidDirection(frameRotation);
        Vector3 start = Vector3.zero;
        for (int k = 0; k < straps.ChainCount; k++) start += straps.LaidStart(k, framePosition, frameRotation);
        start /= Mathf.Max(1, straps.ChainCount);
        float surface = SurfaceUnder(start, out _);
        float room = HarnessStraps.FoldRun;
        var stack = harness != null ? harness.parent : null;
        if (hasStack && stack != null)
        {
            // Along the run from the pad to the edge of the stack's top (in the stack's space; its top is level).
            Vector3 a = stack.InverseTransformPoint(start), d = stack.InverseTransformDirection(along);
            float reach = float.PositiveInfinity;
            if (d.x > 1e-5f) reach = Mathf.Min(reach, (stackBounds.max.x - a.x) / d.x);
            if (d.x < -1e-5f) reach = Mathf.Min(reach, (stackBounds.min.x - a.x) / d.x);
            if (d.z > 1e-5f) reach = Mathf.Min(reach, (stackBounds.max.z - a.z) / d.z);
            if (d.z < -1e-5f) reach = Mathf.Min(reach, (stackBounds.min.z - a.z) / d.z);
            if (!float.IsInfinity(reach)) room = reach * stack.lossyScale.x - LaidEdgeMargin;
        }
        straps.PlanLaid(framePosition, frameRotation, surface + StrapRadius, room);
    }

    /// <summary>The straps fold over this long from the moment the harness is let go, seconds (longer than the settle,
    /// so the webbing is laid, not flung: about 1.5 m/s at the tips).</summary>
    const float StrapLayTime = 0.8f;
    float layClock;

    void LayStraps(float dt)
    {
        layClock += dt;
        straps?.Lay(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(layClock / StrapLayTime)));
    }

    /// <summary>The folded straps keep this far in from the edge of the pallet stack's top, metres.</summary>
    const float LaidEdgeMargin = 0.05f;

    void SwapToHeap()
    {
        swapped = false;
        SetHeldShown(false);
        SetShown(true);
    }

    void StartFall()
    {
        var c = Cfg;
        Vector3 p = GripPosition;
        targetY = SurfaceUnder(p, out Surface surface);
        LandsOn = surface;
        onPlank = surface == Surface.Plank;
        toStreet = surface == Surface.Street;
        goneClock = 0f;
        fallSpeed = 0f;
        fallClock = 0f;
        float g = Mathf.Max(0.1f, c.gravity);
        // v3: the held harness lands when its grip is at the heap's grip height over the surface.
        float land = targetY + (swapped ? restGripPosition.y : 0f);
        fallDuration = Mathf.Sqrt(2f * Mathf.Max(0f, p.y - land) / g);
        if (swapped)
        {
            fallFromRotation = heldModel.rotation;
            // Headed as the held harness hung last (its lying pose is back down, the heap's back up).
            flatRotation = FlatRotation(HeapAsHeld(heldUpright));
        }
        else
        {
            fallFromRotation = harness.rotation;
            flatRotation = FlatRotation(harness.rotation);
        }
        Current = Pose.Falling;
        if (p.y <= land) Land();
    }

    void Fall(float dt, PrototypeSettings c)
    {
        fallClock += dt;
        fallSpeed += Mathf.Max(0.1f, c.gravity) * dt;
        Vector3 p = GripPosition;
        p.y -= fallSpeed * dt;
        if (onPlank && plank != null) targetY = plank.TopAt(p);
        // It turns to lie flat over the fall, so it lands flat.
        float u = fallDuration > 0f ? Mathf.Clamp01(fallClock / fallDuration) : 1f;
        if (swapped)
        {
            // Turning to lie flat as it falls: the straps turn with it (the fall itself they take from gravity).
            Vector3 fromPosition = heldModel.position;
            Quaternion fromRotation = heldModel.rotation;
            SetHeldGrip(p, Quaternion.Slerp(fallFromRotation, HeldLying(flatRotation), u));
            straps?.Carry(fromPosition, fromRotation, false);
            TickStraps(dt, c);
            if (p.y <= targetY + restGripPosition.y) Land();
            return;
        }
        harness.SetPositionAndRotation(p, Quaternion.Slerp(fallFromRotation, flatRotation, u));
        if (p.y <= targetY) Land();
    }

    void Land()
    {
        if (swapped)
        {
            // The heap (hidden) goes where the held one came down: its GripPoint under the held one's.
            Vector3 grip = heldGrip.position;
            Vector3 pivot = new Vector3(grip.x, targetY + restGripPosition.y, grip.z) - flatRotation * restGripPosition;
            harness.SetPositionAndRotation(pivot, flatRotation);
            // Round 3 (supervisor, 2026-12-17): on the slab, the plank or the pallets the held harness stays lying there,
            // back pad down, its straps settling as after a put back; no pop to the heap's coiled shape. The street
            // (gone after harnessGoneAfter) keeps the swap.
            SetHeldGrip(new Vector3(grip.x, targetY + restGripPosition.y, grip.z), HeldLying(flatRotation));
            if (toStreet) SwapToHeap();
            restClock = 0f;
            Current = Pose.Lying;
            return;
        }
        Vector3 p = harness.position;
        harness.SetPositionAndRotation(new Vector3(p.x, targetY, p.z), flatRotation);
        Current = Pose.Lying;
    }

    /// <summary>
    /// Lying flat: its pose on the pallets turned about the vertical only, by how far the hand had turned it about the
    /// vertical.
    /// </summary>
    public Quaternion FlatRotation(Quaternion current)
    {
        Quaternion rest = RestRotation;
        Quaternion delta = current * Quaternion.Inverse(rest);
        Vector3 from = Flat(rest * Vector3.forward), to = Flat(delta * (rest * Vector3.forward));
        if (from == Vector3.zero || to == Vector3.zero)
        {
            from = Flat(rest * Vector3.right);
            to = Flat(delta * (rest * Vector3.right));
        }
        float yaw = from == Vector3.zero || to == Vector3.zero ? 0f : Vector3.SignedAngle(from, to, Vector3.up);
        return Quaternion.AngleAxis(yaw, Vector3.up) * rest;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.zero;
    }

    /// <summary>
    /// The height it lands at under a world point, and on what: the pallet stack's top over its footprint, the plank's
    /// top over the plank, the street over the gap, else the slab.
    /// </summary>
    public float SurfaceUnder(Vector3 p, out Surface surface)
    {
        Init();
        var stack = harness != null ? harness.parent : null;
        if (hasStack && stack != null)
        {
            Vector3 local = stack.InverseTransformPoint(p);
            if (Mathf.Abs(local.x - stackBounds.center.x) <= stackBounds.extents.x && Mathf.Abs(local.z - stackBounds.center.z) <= stackBounds.extents.z)
            {
                surface = Surface.Stack;
                return stack.TransformPoint(new Vector3(local.x, stackBounds.max.y, local.z)).y;
            }
        }
        if (plank != null)
        {
            Vector3 local = plank.transform.InverseTransformPoint(p);
            Bounds b = plank.RestBounds;
            if (Mathf.Abs(local.x - b.center.x) <= b.extents.x && Mathf.Abs(local.z - b.center.z) <= b.extents.z)
            {
                surface = Surface.Plank;
                return plank.TopAt(p);
            }
        }
        float slab = startSpot != null ? startSpot.position.y : 0f;
        float ground = GroundUnder(p);
        surface = ground < slab - 1e-3f ? Surface.Street : Surface.Slab;
        return ground;
    }

    void SetShown(bool shown)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].enabled = shown && rendererShown[i];
        }
    }

    void SetHeldShown(bool shown)
    {
        for (int i = 0; i < heldRenderers.Length; i++)
        {
            if (heldRenderers[i] != null) heldRenderers[i].enabled = shown;
        }
    }

    /// <summary>Shown (not hidden in the street): the heap or the held harness.</summary>
    public bool Shown
    {
        get
        {
            Init();
            foreach (var r in renderers) if (r != null && r.enabled) return true;
            foreach (var r in heldRenderers) if (r != null && r.enabled) return true;
            return false;
        }
    }
}
