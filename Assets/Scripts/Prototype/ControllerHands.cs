using UnityEngine;

/// <summary>
/// Gloved hands on the Touch controllers (build contract slice 2, A4): the trainee holds the controllers the whole run,
/// so with a controller tracked and no tracked hand on that side, a glove in a holding pose sits on the controller's
/// anchor. A tracked hand wins: then the SDK's hand mesh (with the glove material, <see cref="HandGloves"/>) is the
/// hand and this glove hides. The gloves show only during the dream (<see cref="Dressed"/>); awake in the bedroom the
/// hands are bare (<see cref="Bare"/>, user feedback 2026-12-24: on waking the hands and arms were missing).
///
/// The same pose gives a <see cref="HandFrame"/> (<see cref="TryGetFrame"/>), so the palm beat, the watch, the look at
/// the wrist and the hint arrows all read one hand: tuning <see cref="wristOffset"/> on the headset fixes them together.
///
/// Where the hand sits on the anchor: the Meta SDK has no fixed hand-on-controller offset for OVRCameraRig's hand
/// anchors. OVRCameraRig.LeftHandOnControllerAnchor is filled per frame from the runtime's hand pose (only when the
/// runtime tracks hands with controllers); the Interaction SDK's UnityXRControllerHands prefab has a root offset, but
/// relative to the Unity XR controller pose, not to OVRInput's pose, and its left and right values do not mirror, so
/// its frame could not be resolved without a headset. The pose here is therefore assumed, the same grip frame the
/// earlier code used (PalmRain, Wristwatch): +z out of the fist (fingers forward), +y up (thumb side up), the right
/// palm facing -x and the left palm +x; the wrist behind the grip. [test] on the headset.
///
/// Slice 3 (W2.2): the gloves are the Blender models (Tools/Blender/gloves.py, Assets/Models/Hands/Glove_Left|Right.fbx)
/// under the glove roots, built in that same hand frame. Two empties of theirs are read here as constants (a mesh pose
/// does not need the empties at run time): <see cref="SleeveEndBack"/> (where the jacket sleeve's hem sits, the arm's
/// end, <see cref="ArmRig"/>) and <see cref="WatchMountPosition"/> / <see cref="WatchMountEuler"/> (the watch on the
/// left glove, <see cref="Wristwatch"/>). Both poses are computed from the same hand frame as the glove, never read from
/// the glove's transform, so they cannot lag a frame behind it whatever order the scripts run in.
///
/// Open hand (user request 2026-12-24): a glove holding nothing is a relaxed open hand (the models' blend shape
/// <see cref="GloveCuff.OpenShape"/>). It closes with the controller's grip button (the analog hand trigger, fully
/// squeezed: the fist) and stays closed while that hand holds the harness (<see cref="HarnessGrab"/>), easing over
/// <see cref="handCloseTime"/>. Tests and previews drive it with <see cref="GripOverride"/> and <see cref="HoldingOverride"/>.
/// </summary>
public class ControllerHands : MonoBehaviour
{
    [Tooltip("OVRCameraRig LeftHandAnchor / RightHandAnchor (the controller pose).")]
    [SerializeField] Transform leftAnchor;
    [SerializeField] Transform rightAnchor;
    [Tooltip("The tracked hands: while one is tracked, it is the hand and the glove on that side hides.")]
    [SerializeField] OVRHand leftHand;
    [SerializeField] OVRSkeleton leftSkeleton;
    [SerializeField] OVRHand rightHand;
    [SerializeField] OVRSkeleton rightSkeleton;
    [Tooltip("The glove models, posed on the hand frame each frame: +z to the fingers, +y out of the back of the hand.")]
    [SerializeField] Transform leftGlove;
    [SerializeField] Transform rightGlove;
    [Tooltip("The bare hands of the bedroom (Tools/Blender/wake_outfit.py), in the gloves' frame.")]
    [SerializeField] Transform leftBare;
    [SerializeField] Transform rightBare;
    [Tooltip("[test] The right wrist in the right anchor's space, metres (x mirrored for the left hand).")]
    [SerializeField] Vector3 wristOffset = new Vector3(0.02f, -0.015f, -0.08f);
    [Tooltip("[test] The right hand's turn on the grip about its wrist, Euler degrees in the anchor's space (mirrored for " +
             "the left hand). Zero: fingers along the anchor's +z, thumb side up, right palm towards -x.")]
    [SerializeField] Vector3 gripRotation = Vector3.zero;
    [Tooltip("Seconds a controller glove takes to go from open to the closed fist, or back (grip button, the harness).")]
    [SerializeField] float handCloseTime = 0.1f;
    [Tooltip("The harness: while a hand holds it, that glove stays closed.")]
    [SerializeField] HarnessGrab harness;

    public Transform LeftAnchor { get => leftAnchor; set => leftAnchor = value; }
    public Transform RightAnchor { get => rightAnchor; set => rightAnchor = value; }
    public Transform LeftGlove { get => leftGlove; set => leftGlove = value; }
    public Transform RightGlove { get => rightGlove; set => rightGlove = value; }
    public Transform LeftBare { get => leftBare; set => leftBare = value; }
    public Transform RightBare { get => rightBare; set => rightBare = value; }
    public Vector3 WristOffset { get => wristOffset; set => wristOffset = value; }
    public Vector3 GripRotation { get => gripRotation; set => gripRotation = value; }
    public float HandCloseTime { get => handCloseTime; set => handCloseTime = value; }
    public HarnessGrab Harness { get => harness; set => harness = value; }

    enum Wear { Nothing, Gloves, Bare }
    Wear wear;

    /// <summary>Gloves shown (the dream) or hidden. Set by the film. The hand frames are there either way.</summary>
    public bool Dressed { get => wear == Wear.Gloves; set => wear = value ? Wear.Gloves : Wear.Nothing; }

    /// <summary>Bare hands shown (awake in the bedroom), never together with the gloves. Set by the film.</summary>
    public bool Bare { get => wear == Wear.Bare; set => wear = value ? Wear.Bare : Wear.Nothing; }

    /// <summary>The hand model shown on this side while a controller is held: the glove, or the bare hand once awake.</summary>
    public Transform HandModel(bool right) => Bare ? (right ? rightBare : leftBare) : (right ? rightGlove : leftGlove);

    /// <summary>
    /// The glove's SleeveEnd empty (gloves.py, both gloves): 0.078 m back from the wrist joint along the glove (-z), on its
    /// axis. The arm reaches this point, so the sleeve's hem covers the glove's cuff (supervisor decision A, 2026-12-16).
    /// The same point back along a tracked hand's forearm.
    /// </summary>
    public const float SleeveEndBack = 0.078f;
    /// <summary>
    /// The left glove's WatchMount empty in the glove frame (gloves.py): 0.035 m back from the wrist, 0.022 m out of the
    /// back of the hand, turned so the watch model's +x runs to the fingers, +y out of the face, +z to the little finger
    /// (the pose <see cref="Wristwatch.PoseOnWrist"/> gives a tracked hand).
    /// </summary>
    public static readonly Vector3 WatchMountPosition = new Vector3(0f, 0.022f, -0.035f);
    public static readonly Vector3 WatchMountEuler = new Vector3(0f, -90f, 0f);

    // The cuff's turn about the wrist in the glove's space, per side (left, right): set by the arm (SetCuff).
    readonly Quaternion[] cuffTurn = { Quaternion.identity, Quaternion.identity };

    /// <summary>The most the cuff turns off the hand's line, degrees (past it the knit would fold over itself).</summary>
    public const float CuffMostTurn = 80f;

    /// <summary>
    /// Turns this side's glove cuff about the wrist onto the forearm (world direction, elbow to hand; user feedback
    /// 2026-12-19: "the wrists look broken"), at most CuffMostTurn off the hand's line. Called by the arm each frame it
    /// shows; the cuff's empties, SleeveEnd and WatchMount, turn with it (<see cref="GloveCuff"/>).
    /// </summary>
    public void SetCuff(bool right, Vector3 forearm, Quaternion gloveRotation)
    {
        int i = right ? 1 : 0;
        Vector3 local = Quaternion.Inverse(gloveRotation) * forearm;
        Quaternion turn = local.sqrMagnitude > 1e-10f ? Quaternion.FromToRotation(Vector3.forward, local) : Quaternion.identity;
        float angle = Quaternion.Angle(Quaternion.identity, turn);
        if (angle > CuffMostTurn) turn = Quaternion.Slerp(Quaternion.identity, turn, CuffMostTurn / angle);
        cuffTurn[i] = turn;
        Transform g = HandModel(right);
        if (g == null) return;
        var skin = g.GetComponent<GloveCuff>();
        if (skin == null) skin = g.gameObject.AddComponent<GloveCuff>();
        skin.Turn(turn);
    }

    /// <summary>This side's cuff turn about the wrist, in the glove's space (identity: on the hand's line).</summary>
    public Quaternion CuffTurn(bool right) => cuffTurn[right ? 1 : 0];

    /// <summary>
    /// Test and preview hook: when set, replaces the tracked hand on a side (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, (bool tracked, HandFrame frame)> TrackedOverride { get; set; }

    /// <summary>
    /// Test and preview hook: when set, replaces "this controller is tracked and no hand is tracked on this side"
    /// (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, bool> ControllerOverride { get; set; }

    /// <summary>
    /// Test and preview hook: when set, replaces the grip button's analog value on a side, 0 released to 1 squeezed
    /// (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, float> GripOverride { get; set; }

    /// <summary>
    /// Test and preview hook: when set, replaces "this hand holds the harness" (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, bool> HoldingOverride { get; set; }

    // How open each controller glove is, per side (left, right): 1 the relaxed open hand, 0 the fist round the grip.
    readonly float[] open = { 1f, 1f };

    /// <summary>How open this side's controller glove is now: 1 open, 0 the closed fist.</summary>
    public float OpenAmount(bool right) => open[right ? 1 : 0];

    /// <summary>How open this side's glove should be: closed while it holds the harness, else less open the harder
    /// the grip button is squeezed.</summary>
    public float OpenTarget(bool right)
    {
        bool holding = HoldingOverride != null ? HoldingOverride(right) : harness != null && harness.Held && harness.HeldInRight == right;
        return holding ? 0f : 1f - Mathf.Clamp01(Grip(right));
    }

    float Grip(bool right)
    {
        if (GripOverride != null) return GripOverride(right);
        if (OVRManager.instance == null) return 0f;
        // Touch controllers only, as HarnessGrab reads the grip button.
        const OVRInput.Controller touch = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;
        return OVRInput.Get(right ? OVRInput.RawAxis1D.RHandTrigger : OVRInput.RawAxis1D.LHandTrigger, touch);
    }

    void Awake()
    {
        Apply(false, leftGlove, default);
        Apply(false, rightGlove, default);
        Apply(false, leftBare, default);
        Apply(false, rightBare, default);
    }

    void LateUpdate() => Refresh(Time.deltaTime);

    /// <summary>
    /// Poses and shows or hides the gloves for this frame. Public for tests and the editor snapshots: outside play mode
    /// the hands go straight to how open they should be.
    /// </summary>
    public void Refresh() => Refresh(Application.isPlaying ? Time.deltaTime : float.PositiveInfinity);

    /// <summary>As above, the hands opening or closing by this many seconds' worth (infinity: straight there).</summary>
    public void Refresh(float deltaTime)
    {
        bool left = TryGetFrame(false, out HandFrame leftFrame);
        bool right = TryGetFrame(true, out HandFrame rightFrame);
        Apply(Dressed && left, leftGlove, leftFrame);
        Apply(Dressed && right, rightGlove, rightFrame);
        Apply(Bare && left, leftBare, leftFrame);
        Apply(Bare && right, rightBare, rightFrame);
        Ease(false, wear != Wear.Nothing && left, deltaTime);
        Ease(true, wear != Wear.Nothing && right, deltaTime);
    }

    void Ease(bool right, bool shown, float deltaTime)
    {
        int i = right ? 1 : 0;
        float target = OpenTarget(right);
        open[i] = handCloseTime > 0f && !float.IsInfinity(deltaTime)
            ? Mathf.MoveTowards(open[i], target, Mathf.Max(0f, deltaTime) / handCloseTime)
            : target;
        if (!shown) return;
        Transform g = HandModel(right);
        if (g == null) return;
        // The blend shape is drawn by GloveCuff's skinned copy (Unity imports the glove as a plain mesh, whose
        // MeshRenderer does not apply blend shapes), so the copy is built as soon as the glove shows.
        var skin = g.GetComponent<GloveCuff>();
        if (skin == null) skin = g.gameObject.AddComponent<GloveCuff>();
        skin.Build();
        GloveCuff.SetOpen(g, open[i]);
    }

    static void Apply(bool show, Transform glove, HandFrame frame)
    {
        if (glove == null) return;
        if (show) glove.SetPositionAndRotation(frame.Wrist, GloveRotation(frame));
        if (glove.gameObject.activeSelf != show) glove.gameObject.SetActive(show);
    }

    /// <summary>The glove model's rotation on a hand frame: +z to the fingers, +y out of the back of the hand.</summary>
    public static Quaternion GloveRotation(HandFrame frame) => Quaternion.LookRotation(frame.Forward, -frame.PalmNormal);

    /// <summary>
    /// The hand on this side's controller: true while the controller is tracked and no hand is tracked on that side
    /// (a tracked hand wins). The frame is the glove's: wrist, palm centre, fingers, palm normal.
    /// </summary>
    public bool TryGetFrame(bool right, out HandFrame frame)
    {
        frame = default;
        Transform anchor = right ? rightAnchor : leftAnchor;
        if (anchor == null) return false;
        bool held = ControllerOverride != null ? ControllerOverride(right) : ControllerHeld(right);
        if (!held) return false;
        frame = FrameOnAnchor(anchor, right, wristOffset, gripRotation);
        return true;
    }

    /// <summary>The tracked hand on this side (the headset's hand tracking), its frame; false when it is not tracked.</summary>
    public bool TryGetTrackedFrame(bool right, out HandFrame frame)
    {
        if (TrackedOverride != null)
        {
            bool tracked;
            (tracked, frame) = TrackedOverride(right);
            return tracked;
        }
        return HandFrame.TryRead(right ? rightHand : leftHand, right ? rightSkeleton : leftSkeleton, right, out frame);
    }

    /// <summary>
    /// The wrist the arm reaches in the dream and awake in the bedroom, and the glove's (hand's) rotation there: on a held
    /// controller, or a tracked hand (a tracked hand wins). False otherwise and when no hand is there: then the arm hides
    /// with the hand. Since 2026-12-19 the arm aims at the wrist and turns the cuff onto its forearm (SetCuff).
    /// </summary>
    public bool TryGetWrist(bool right, out Vector3 wrist, out Quaternion glove)
    {
        wrist = default;
        glove = Quaternion.identity;
        if (wear == Wear.Nothing) return false;
        if (!TryGetTrackedFrame(right, out HandFrame frame) && !TryGetFrame(right, out frame)) return false;
        wrist = frame.Wrist;
        glove = GloveRotation(frame);
        return true;
    }

    /// <summary>
    /// Where the arm on this side ends (slice 3, W2.3): the glove's SleeveEnd, SleeveEndBack behind the
    /// wrist along the cuff (turned onto the forearm, SetCuff), on a held controller or a tracked hand. False as
    /// <see cref="TryGetWrist"/>: then the arm hides with the hand.
    /// </summary>
    public bool TryGetSleeveEnd(bool right, out Vector3 point) => TryGetSleeveEnd(right, out point, out _);

    /// <summary>As above, with the cuff's rotation there (the glove's rotation turned by the cuff: +z towards the
    /// fingers along the cuff, +y out of the back).</summary>
    public bool TryGetSleeveEnd(bool right, out Vector3 point, out Quaternion cuff)
    {
        point = default;
        if (!TryGetWrist(right, out Vector3 wrist, out cuff)) return false;
        cuff *= cuffTurn[right ? 1 : 0];
        point = wrist - cuff * Vector3.forward * SleeveEndBack;
        return true;
    }

    /// <summary>
    /// The left glove's WatchMount on the held left controller this frame (slice 3, W2.2): the glove's pose from the hand
    /// frame times the mount's pose in the glove. False when the left controller is not the hand.
    /// </summary>
    public bool TryGetWatchMount(out Pose pose)
    {
        pose = default;
        if (!TryGetFrame(false, out HandFrame frame)) return false;
        // On the cuff's skin (it turns onto the forearm about the wrist, SetCuff; GloveCuff.OnCuff).
        Quaternion glove = GloveRotation(frame);
        Pose on = GloveCuff.OnCuff(GloveCuff.Thicken(WatchMountPosition), Quaternion.Euler(WatchMountEuler), cuffTurn[0]);
        pose = new Pose(frame.Wrist + glove * on.position, glove * on.rotation);
        return true;
    }

    bool ControllerHeld(bool right)
    {
        if (TryGetTrackedFrame(right, out _)) return false;
        var controller = right ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;
        return (OVRInput.GetConnectedControllers() & controller) != 0
               && OVRInput.GetControllerPositionTracked(controller)
               && OVRInput.GetControllerOrientationTracked(controller);
    }

    /// <summary>
    /// The hand frame of a hand holding the controller at the given anchor: the wrist at the offset (x mirrored for
    /// the left hand), the fingers along the anchor's +z, the thumb side up, the palm towards the controller's centre
    /// line (right palm -x, left palm +x). Built from three joints the way a tracked hand is.
    /// </summary>
    public static HandFrame FrameOnAnchor(Transform anchor, bool right, Vector3 rightWristOffset)
        => FrameOnAnchor(anchor, right, rightWristOffset, Vector3.zero);

    /// <summary>As above, the hand turned on the grip about its wrist by the right hand's Euler angles (mirrored left).</summary>
    public static HandFrame FrameOnAnchor(Transform anchor, bool right, Vector3 rightWristOffset, Vector3 rightGripEuler)
    {
        float side = right ? 1f : -1f;
        Vector3 wrist = new Vector3(rightWristOffset.x * side, rightWristOffset.y, rightWristOffset.z);
        // Mirroring across the anchor's yz plane keeps the x angle and flips the y and z angles.
        Quaternion turn = Quaternion.Euler(rightGripEuler.x, rightGripEuler.y * side, rightGripEuler.z * side);
        Vector3 index = wrist + turn * new Vector3(0f, 0.02f, 0.09f);
        Vector3 little = wrist + turn * new Vector3(0f, -0.02f, 0.08f);
        return HandFrame.From(anchor.TransformPoint(wrist), anchor.TransformPoint(index), anchor.TransformPoint(little), right);
    }
}
