using System;
using UnityEngine;

/// <summary>
/// The harness on the pallets, to take, look at and put back (docs/INTERACTION_PLAN.md, build contract slice 3, W3).
/// No physics engine: taking, following, settling and the fall are written out here, like the rest of the film.
///
/// - Take: a hand trigger or an index trigger goes down on a controller whose glove palm is within harnessReach
///   (0.15 m) of the harness, or a tracked hand's index pinch passes harnessPinch (0.8) that close. The distance is to
///   the nearest point of the harness's own mesh box (its local bounds, turned with it), not to a world box, which
///   grows once the harness is turned. The hands are the guided actions' (<see cref="GuidedActions.TryGetHand"/>: test
///   override, tracked hand, then the glove on a held controller). The other hand can take it over the same way.
/// - Only while the film allows it (<see cref="Allowed"/>: a VoiceWaits run; never in FixedFilm, Idle or a pause) and
///   only in its window on the clock, from the `harness` cue until `nobody` (the contract's window of `harness`). The
///   clock stands at 41.1 s while the voice waits for it, inside the window, and everything here runs on frame time, so
///   it works during that wait.
/// - Held: it follows that hand with the offset it had when taken, so it can be turned and looked at. It goes when the
///   input that took it is let go.
/// - Let go with its pivot within harnessReturnDistance (0.4 m) of the pallet top (the nearest point of the stack's top
///   face; without a stack, of its pose there): it settles back to its pose on the pallets over harnessSettleTime (0.3 s). Anywhere else it falls straight down (gravity, from rest) to the surface
///   under it and lies flat (its pose on the pallets, turned only about the vertical): the pallet stack's top, the
///   plank's top (<see cref="PlankMotion.TopAt"/>, followed while it lies there), the slab (the start spot's height),
///   or over the gap the street (slabHeight lower), where it is hidden harnessGoneAfter (2 s) after it was let go.
///   It lies on its pivot, which is where it touches the pallets; the straps that hang down the pallets' face then go
///   into the surface under it.
/// - Still held when the clock reaches `must_cross`: it slips from the hand and falls the same way. It can be taken
///   again with a fresh press until `nobody`; still held then (the window's end) it drops the same way.
/// - <see cref="ResetHarness"/> (Idle, restart): back on the pallets, shown.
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

        public GrabInput(bool handTrigger, bool indexTrigger, float pinch = 0f)
        {
            this.handTrigger = handTrigger;
            this.indexTrigger = indexTrigger;
            this.pinch = pinch;
        }
    }

    [SerializeField] PrototypeSettings settings;
    [SerializeField] CueTimeline timeline;
    [Tooltip("The harness model, a child of its pallet stack (its pose there at the first frame is the rest pose).")]
    [SerializeField] Transform harness;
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

    bool initialized;
    Vector3 restLocalPosition;
    Quaternion restLocalRotation = Quaternion.identity;
    Bounds localBounds;
    bool hasStack;
    Bounds stackBounds;
    Renderer[] renderers = new Renderer[0];
    bool[] rendererShown = new bool[0];

    readonly int[] previous = new int[2];
    readonly int[] now = new int[2];
    readonly bool[] pinchOn = new bool[2];
    int holder = -1;
    int holdMask;
    Vector3 offsetPosition;
    Quaternion offsetRotation = Quaternion.identity;

    float settleClock;
    Vector3 settleFrom;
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
    public Transform Target { get => harness; set { harness = value; initialized = false; } }
    public GuidedActions Actions { get => actions; set => actions = value; }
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

    /// <summary>The middle of the harness's own mesh box, in the world: what the gaze and the hint arrow aim at.</summary>
    public Vector3 Centre
    {
        get
        {
            Init();
            return harness != null ? harness.TransformPoint(localBounds.center) : transform.position;
        }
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

    /// <summary>The rest pose, the harness's own mesh box and the pallet stack's, read once (lazily, as PlankMotion does).</summary>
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
    }

    /// <summary>The box round every mesh under root (but not under skip), in space's local frame.</summary>
    static Bounds MeshBox(Transform root, Transform space, Transform skip, out bool found)
    {
        found = false;
        var box = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || (skip != null && filter.transform.IsChildOf(skip))) continue;
            var b = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = space.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!found) { box = new Bounds(p, Vector3.zero); found = true; }
                else box.Encapsulate(p);
            }
        }
        return box;
    }

    /// <summary>Distance from a world point to the nearest point of the harness's own mesh box, metres.</summary>
    public float DistanceTo(Vector3 point)
    {
        Init();
        if (harness == null) return float.PositiveInfinity;
        Vector3 nearest = harness.TransformPoint(localBounds.ClosestPoint(harness.InverseTransformPoint(point)));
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
        goneClock = 0f;
        toStreet = false;
        onPlank = false;
        lastClock = float.NaN;
        Current = Pose.Resting;
        if (harness == null) return;
        harness.localPosition = restLocalPosition;
        harness.localRotation = restLocalRotation;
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
        for (int side = 0; side < 2; side++) now[side] = ReadInput(side == 1, c);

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
                int down = now[side] & ~previous[side];
                if (down == 0 || (Held && holder == side)) continue;
                if (!TryHand(side == 1, out HandFrame frame) || DistanceTo(frame.PalmCentre) > c.harnessReach + Slack) continue;
                Take(side, down, frame);
                break;
            }
        }
        previous[0] = now[0];
        previous[1] = now[1];

        switch (Current)
        {
            case Pose.Held: Follow(); break;
            case Pose.Settling: Settle(dt, c); break;
            case Pose.Falling: Fall(dt, c); break;
            case Pose.Lying:
                if (onPlank && plank != null)
                {
                    Vector3 p = harness.position;
                    harness.position = new Vector3(p.x, plank.TopAt(p), p.z);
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
            }
        }
    }

    int ReadInput(bool right, PrototypeSettings c)
    {
        GrabInput input;
        if (InputOverride != null) input = InputOverride(right);
        else
        {
            var hand = right ? rightHand : leftHand;
            float pinch = hand != null && hand.IsTracked ? hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) : 0f;
            input = new GrabInput(false, false, pinch);
            if (OVRManager.instance != null)
            {
                // Touch controllers only: with hand tracking OVRInput maps a pinch to buttons (as TrainerControls notes).
                const OVRInput.Controller touch = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;
                input.handTrigger = OVRInput.Get(right ? OVRInput.RawButton.RHandTrigger : OVRInput.RawButton.LHandTrigger, touch);
                input.indexTrigger = OVRInput.Get(right ? OVRInput.RawButton.RIndexTrigger : OVRInput.RawButton.LIndexTrigger, touch);
            }
        }
        int side = right ? 1 : 0;
        // A pinch takes over harnessPinch and lets go under harnessPinchRelease, so a wavering pinch does not drop it.
        if (input.pinch > c.harnessPinch) pinchOn[side] = true;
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
        holder = side;
        holdMask = mask;
        toStreet = false;
        goneClock = 0f;
        onPlank = false;
        Quaternion hand = HandRotation(frame);
        Quaternion inverse = Quaternion.Inverse(hand);
        offsetPosition = inverse * (harness.position - frame.Wrist);
        offsetRotation = inverse * harness.rotation;
        Current = Pose.Held;
    }

    void Follow()
    {
        // A hand lost for a moment (tracking) leaves the harness where it was; letting go of the input drops it.
        if (!TryHand(holder == 1, out HandFrame frame)) return;
        Quaternion hand = HandRotation(frame);
        harness.SetPositionAndRotation(frame.Wrist + hand * offsetPosition, hand * offsetRotation);
    }

    /// <summary>Let go: back to the pallets when near them, else a fall.</summary>
    void Release(PrototypeSettings c)
    {
        holder = -1;
        holdMask = 0;
        if (DistanceToPalletTop(harness.position) <= c.harnessReturnDistance + Slack)
        {
            settleClock = 0f;
            settleFrom = harness.position;
            settleFromRotation = harness.rotation;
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
        if (!hasStack || stack == null) return Vector3.Distance(p, RestPosition);
        Vector3 local = stack.InverseTransformPoint(p);
        Vector3 min = stackBounds.min, max = stackBounds.max;
        Vector3 onTop = new Vector3(Mathf.Clamp(local.x, min.x, max.x), max.y, Mathf.Clamp(local.z, min.z, max.z));
        return Vector3.Distance(stack.TransformPoint(onTop), p);
    }

    /// <summary>Out of the hand without letting go (it slipped): always a fall.</summary>
    void Drop()
    {
        holder = -1;
        holdMask = 0;
        StartFall();
    }

    void Settle(float dt, PrototypeSettings c)
    {
        settleClock += dt;
        float u = c.harnessSettleTime > 0f ? Mathf.Clamp01(settleClock / c.harnessSettleTime) : 1f;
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

    void StartFall()
    {
        var c = Cfg;
        Vector3 p = harness.position;
        targetY = SurfaceUnder(p, out Surface surface);
        LandsOn = surface;
        onPlank = surface == Surface.Plank;
        toStreet = surface == Surface.Street;
        goneClock = 0f;
        fallSpeed = 0f;
        fallClock = 0f;
        float g = Mathf.Max(0.1f, c.gravity);
        fallDuration = Mathf.Sqrt(2f * Mathf.Max(0f, p.y - targetY) / g);
        fallFromRotation = harness.rotation;
        flatRotation = FlatRotation(harness.rotation);
        Current = Pose.Falling;
        if (p.y <= targetY) Land();
    }

    void Fall(float dt, PrototypeSettings c)
    {
        fallClock += dt;
        fallSpeed += Mathf.Max(0.1f, c.gravity) * dt;
        Vector3 p = harness.position;
        p.y -= fallSpeed * dt;
        if (onPlank && plank != null) targetY = plank.TopAt(p);
        // It turns to lie flat over the fall, so it lands flat.
        float u = fallDuration > 0f ? Mathf.Clamp01(fallClock / fallDuration) : 1f;
        harness.SetPositionAndRotation(p, Quaternion.Slerp(fallFromRotation, flatRotation, u));
        if (p.y <= targetY) Land();
    }

    void Land()
    {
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
        var c = Cfg;
        float slab = startSpot != null ? startSpot.position.y : 0f;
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
        if (startSpot != null)
        {
            Vector3 along = Flat(startSpot.forward);
            float s = Vector3.Dot(p - startSpot.position, along) - c.startToEdge;
            if (along != Vector3.zero && s > 0f && s < c.gapWidth)
            {
                surface = Surface.Street;
                return slab - c.slabHeight;
            }
        }
        surface = Surface.Slab;
        return slab;
    }

    void SetShown(bool shown)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].enabled = shown && rendererShown[i];
        }
    }

    /// <summary>Shown (not hidden in the street).</summary>
    public bool Shown
    {
        get
        {
            Init();
            foreach (var r in renderers) if (r != null && r.enabled) return true;
            return false;
        }
    }
}
