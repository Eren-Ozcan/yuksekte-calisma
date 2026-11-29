using UnityEngine;

/// <summary>
/// The wristwatch on the left wrist (DESIGN 11.3, 14: watch), showing 07:47, the same as the bedside clock. It is on
/// the wrist the whole run, so a trainee who never looks still has it. Follows the tracked left hand (skeleton joints,
/// <see cref="HandFrame"/>): on the back of the wrist, the face out of the back of the hand, reading towards the
/// fingers. With a controller in the left hand instead, it sits on the wrist of the left glove on that controller
/// (<see cref="ControllerHands"/>, slice 2 A4: the same hand frame, so it is looked at the same way). Hidden (the
/// "Model" child off) when neither a tracked left wrist nor a tracked left controller pose is there, and outside the dream (the director sets <see cref="Worn"/>): it is never left floating at
/// a resting spot in the world. The scene saves it hidden too.
/// Placeholder body: the child "Model" (case, strap, face, digits); a Blender watch replaces that child, keeping its
/// local frame: +x towards the fingers, +y out of the face, +z towards the little finger.
/// Slice 2 (A5): the face and the digits show only from the front; from behind the face's plane they are hidden, the
/// case and the strap stay (all renderers under children named "Face" or "Digits").
/// Slice 3 (W2.2): the "Model" child is the worn watch (Assets/Models/Hands/Wristwatch_Worn.fbx: the bedside watch's case
/// and face on a strap closed round the glove's cuff, the same local frame, its origin on the strap's inner face under
/// the case). On a held left controller it sits on the left glove's WatchMount (<see cref="ControllerHands.TryGetWatchMount"/>),
/// computed from the same hand frame as the glove, so it moves with the glove and cannot drift from it. With a tracked
/// left hand it sits on the wrist joint as before (the same spot: WatchMount is that pose on the glove).
/// </summary>
public class Wristwatch : MonoBehaviour
{
    public const string Time0747 = "07:47";

    [SerializeField] OVRHand leftHand;
    [SerializeField] OVRSkeleton leftSkeleton;
    [Tooltip("The left controller anchor (OVRCameraRig LeftHandAnchor), for the controller case.")]
    [SerializeField] Transform leftAnchor;
    [Tooltip("From the wrist joint back along the forearm, and out of the back of the wrist, metres.")]
    [SerializeField] float backFromWrist = 0.035f;
    [SerializeField] float aboveWrist = 0.022f;
    [Tooltip("The glove on the held left controller (slice 2, A4). Without it, the older assumed spot on the left anchor.")]
    [SerializeField] ControllerHands controllerHands;
    [Tooltip("The eye (centre eye anchor): the face hides when the eye is behind its plane. Without it, the main camera.")]
    [SerializeField] Transform eye;

    Transform model;
    readonly System.Collections.Generic.List<Renderer> faceRenderers = new System.Collections.Generic.List<Renderer>();
    bool faceFound;

    /// <summary>Worn during the dream (set by the film).</summary>
    public bool Worn { get; set; }
    public bool Shown => model != null && model.gameObject.activeSelf;
    public Transform Eye { get => eye; set => eye = value; }
    public ControllerHands ControllerHands { get => controllerHands; set => controllerHands = value; }
    /// <summary>The face and digits are drawn (the eye is in front of the face), for checks.</summary>
    public bool FaceVisible { get; private set; } = true;

    /// <summary>Test and preview hook: replaces the tracked hand when set.</summary>
    public System.Func<(bool tracked, HandFrame frame)> HandOverride { get; set; }

    void Awake()
    {
        model = transform.Find("Model");
        if (model != null) model.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (model == null) model = transform.Find("Model");
        bool show = Worn && Place();
        if (model != null && model.gameObject.activeSelf != show) model.gameObject.SetActive(show);
        if (show)
        {
            Transform from = eye != null ? eye : (Camera.main != null ? Camera.main.transform : null);
            if (from != null) UpdateFace(from.position);
        }
    }

    /// <summary>
    /// Shows the face and the digits only when the given eye is in front of the face (on the side its +y points to);
    /// the case and the strap are left alone. Public for tests.
    /// </summary>
    public void UpdateFace(Vector3 eyePosition)
    {
        FindFace();
        if (faceRenderers.Count == 0) return;
        Transform face = faceRenderers[0].transform;
        Vector3 up = model != null ? model.up : transform.up;
        bool front = SeenFromFront(face.position, up, eyePosition);
        FaceVisible = front;
        foreach (var r in faceRenderers) if (r != null && r.enabled != front) r.enabled = front;
    }

    /// <summary>True when the eye is in front of a face at the given point whose front is the given normal.</summary>
    public static bool SeenFromFront(Vector3 facePoint, Vector3 faceNormal, Vector3 eyePosition)
        => Vector3.Dot(eyePosition - facePoint, faceNormal) > 0f;

    void FindFace()
    {
        if (faceFound) return;
        if (model == null) model = transform.Find("Model");
        faceRenderers.Clear();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            for (var t = r.transform; t != null && t != transform; t = t.parent)
            {
                if (t.name == "Face" || t.name == "Digits") { faceRenderers.Add(r); break; }
            }
        }
        faceFound = faceRenderers.Count > 0;
    }

    /// <summary>Puts the watch on the wrist; false if neither the left hand nor the left controller pose is tracked.</summary>
    public bool Place()
    {
        bool tracked;
        HandFrame frame;
        if (HandOverride != null) (tracked, frame) = HandOverride();
        else tracked = HandFrame.TryRead(leftHand, leftSkeleton, false, out frame);
        // The glove's cuff is drawn fatter than its model (GloveCuff.CuffThick): the watch grows with it, out from the
        // wrist's axis, so its strap still sits on the cuff.
        float thick = GloveCuff.Thickness(-backFromWrist);
        transform.localScale = Vector3.one * thick;
        if (tracked)
        {
            var pose = PoseOnWrist(frame, backFromWrist, aboveWrist * thick);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            return true;
        }
        if (controllerHands != null)
        {
            // The left glove on the held controller: on its WatchMount (slice 3, W2.2).
            if (!controllerHands.TryGetWatchMount(out Pose onGlove)) return false;
            transform.SetPositionAndRotation(onGlove.position, onGlove.rotation);
            return true;
        }
        if (leftAnchor != null && (OVRInput.GetConnectedControllers() & OVRInput.Controller.LTouch) != 0
            && OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch)
            && OVRInput.GetControllerOrientationTracked(OVRInput.Controller.LTouch))
        {
            // Assumed grip pose: +z out of the fist, +y up; the back of the left hand faces -x, the little finger -y.
            Quaternion rotation = leftAnchor.rotation * Quaternion.LookRotation(Vector3.down, Vector3.left);
            transform.SetPositionAndRotation(leftAnchor.TransformPoint(new Vector3(-0.035f, -0.01f, -0.11f)), rotation);
            return true;
        }
        return false;
    }

    /// <summary>The watch pose on a hand frame: on the back of the wrist, +x to the fingers, +y out of the face.</summary>
    public static Pose PoseOnWrist(HandFrame hand, float back, float above)
    {
        Vector3 dorsal = -hand.PalmNormal;
        Vector3 position = hand.Wrist - hand.Forward * back + dorsal * above;
        // LookRotation(z, y): x = y cross z = dorsal cross littleSide, which points to the fingers.
        return new Pose(position, Quaternion.LookRotation(hand.LittleSide, dorsal));
    }
}
