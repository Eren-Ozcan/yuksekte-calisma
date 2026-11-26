using UnityEngine;

/// <summary>
/// Gloved hands on the Touch controllers (build contract slice 2, A4): the trainee holds the controllers the whole run,
/// so with a controller tracked and no tracked hand on that side, a glove in a holding pose sits on the controller's
/// anchor. A tracked hand wins: then the SDK's hand mesh (with the glove material, <see cref="HandGloves"/>) is the
/// hand and this glove hides. The gloves show only during the dream (<see cref="Dressed"/>).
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
    [Tooltip("[test] The right wrist in the right anchor's space, metres (x mirrored for the left hand).")]
    [SerializeField] Vector3 wristOffset = new Vector3(0.02f, -0.015f, -0.08f);
    [Tooltip("[test] The right hand's turn on the grip about its wrist, Euler degrees in the anchor's space (mirrored for " +
             "the left hand). Zero: fingers along the anchor's +z, thumb side up, right palm towards -x.")]
    [SerializeField] Vector3 gripRotation = Vector3.zero;

    public Transform LeftAnchor { get => leftAnchor; set => leftAnchor = value; }
    public Transform RightAnchor { get => rightAnchor; set => rightAnchor = value; }
    public Transform LeftGlove { get => leftGlove; set => leftGlove = value; }
    public Transform RightGlove { get => rightGlove; set => rightGlove = value; }
    public Vector3 WristOffset { get => wristOffset; set => wristOffset = value; }
    public Vector3 GripRotation { get => gripRotation; set => gripRotation = value; }

    /// <summary>Gloves shown (the dream) or hidden. Set by the film. The hand frames are there either way.</summary>
    public bool Dressed { get; set; }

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

    /// <summary>
    /// Test and preview hook: when set, replaces the tracked hand on a side (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, (bool tracked, HandFrame frame)> TrackedOverride { get; set; }

    /// <summary>
    /// Test and preview hook: when set, replaces "this controller is tracked and no hand is tracked on this side"
    /// (argument: true for the right hand).
    /// </summary>
    public System.Func<bool, bool> ControllerOverride { get; set; }

    void Awake()
    {
        Apply(false, leftGlove, default);
        Apply(false, rightGlove, default);
    }

    void LateUpdate() => Refresh();

    /// <summary>Poses and shows or hides the gloves for this frame. Public for tests and the editor snapshots.</summary>
    public void Refresh()
    {
        bool left = TryGetFrame(false, out HandFrame leftFrame);
        bool right = TryGetFrame(true, out HandFrame rightFrame);
        Apply(Dressed && left, leftGlove, leftFrame);
        Apply(Dressed && right, rightGlove, rightFrame);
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
    /// Where the arm on this side ends during the dream (slice 3, W2.3): the glove's SleeveEnd on a held controller, or
    /// the same point on a tracked hand (a tracked hand wins). False outside the dream and when no hand is there: then
    /// the arm hides with the glove.
    /// </summary>
    public bool TryGetSleeveEnd(bool right, out Vector3 point) => TryGetSleeveEnd(right, out point, out _);

    /// <summary>As above, with the glove's rotation there (+z to the fingers, +y out of the back of the hand): the arm
    /// follows the hand's line (headset verdict 2026-12-16).</summary>
    public bool TryGetSleeveEnd(bool right, out Vector3 point, out Quaternion glove)
    {
        point = default;
        glove = Quaternion.identity;
        if (!Dressed) return false;
        if (!TryGetTrackedFrame(right, out HandFrame frame) && !TryGetFrame(right, out frame)) return false;
        point = frame.Wrist - frame.Forward * SleeveEndBack;
        glove = GloveRotation(frame);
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
        Quaternion glove = GloveRotation(frame);
        pose = new Pose(frame.Wrist + glove * WatchMountPosition, glove * Quaternion.Euler(WatchMountEuler));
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
