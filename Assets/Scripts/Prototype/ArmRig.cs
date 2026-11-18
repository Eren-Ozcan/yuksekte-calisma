using UnityEngine;

/// <summary>
/// The trainee's arms (build contract slice 3, W2.3): a two-bone jacket sleeve per side, from the torso's shoulder to the
/// glove's SleeveEnd. Sits on the body stand-in (<see cref="FeetStandIn"/>), which poses it at the end of each frame, after
/// the body, so the shoulders are this frame's; the hand end comes from the hand frame (<see cref="ControllerHands"/>),
/// not from the glove's transform, so it never lags the glove.
///
/// - Shoulders: the torso's ShoulderL / ShoulderR (<see cref="FeetStandIn.ShoulderPoint"/>), so they turn with the body
///   heading and not with every nod (the torso is stretched from the level eye height, supervisor decision B).
/// - Lengths (supervisor decision A, 2026-12-16): upper arm armUpper (0.30 m), forearm armFore (0.192 m) to the glove's
///   SleeveEnd, 0.078 m behind the wrist, so the sleeve's hem covers the glove's cuff.
/// - The elbow bends down and out (armElbowPole in the body's axes, mirrored for the left arm). Past the reach the arm
///   stretches up to armStretch (10 %); beyond that the sleeve ends short of the glove, straight towards it (never a
///   rubber arm across the view).
/// - Shown only while that side's glove shows: the dream, and a held controller or a tracked hand on that side
///   (<see cref="ControllerHands.TryGetSleeveEnd"/>). Hidden with the legs and the torso at the kick
///   (<see cref="FeetStandIn.Hidden"/> switches every renderer under the body off; the side's show/hide here switches
///   its sleeve objects, so the two never undo each other).
/// Children of the body: "UpperArmLeft", "ForearmLeft", "UpperArmRight", "ForearmRight", unit-length meshes along +y
/// from their near joint (Tools/Blender/gloves.py UpperArm.fbx, Forearm.fbx), stretched like the trouser legs.
/// </summary>
public class ArmRig : MonoBehaviour
{
    [SerializeField] ControllerHands hands;
    [Tooltip("Arm lengths, stretch and the elbow's bend. Without it, the defaults.")]
    [SerializeField] PrototypeSettings settings;

    public ControllerHands Hands { get => hands; set => hands = value; }
    public PrototypeSettings Settings { get => settings; set => settings = value; }

    static PrototypeSettings defaults;
    PrototypeSettings Cfg
    {
        get
        {
            if (settings != null) return settings;
            if (defaults == null)
            {
                defaults = ScriptableObject.CreateInstance<PrototypeSettings>();
                defaults.hideFlags = HideFlags.HideAndDontSave;
            }
            return defaults;
        }
    }

    Transform upperLeft, foreLeft, upperRight, foreRight;
    readonly bool[] shown = new bool[2];
    readonly Vector3[] elbow = new Vector3[2], end = new Vector3[2], target = new Vector3[2];

    /// <summary>The arm on this side shows (its glove shows).</summary>
    public bool Shown(bool right) => shown[right ? 1 : 0];
    /// <summary>The last pose's elbow and the forearm's end (the sleeve's hem) on this side, world.</summary>
    public Vector3 Elbow(bool right) => elbow[right ? 1 : 0];
    public Vector3 End(bool right) => end[right ? 1 : 0];
    /// <summary>Where the arm was asked to reach: the glove's SleeveEnd.</summary>
    public Vector3 Target(bool right) => target[right ? 1 : 0];
    public Transform UpperArm(bool right) { Find(); return right ? upperRight : upperLeft; }
    public Transform Forearm(bool right) { Find(); return right ? foreRight : foreLeft; }

    void Find()
    {
        if (upperLeft != null) return;
        upperLeft = transform.Find("UpperArmLeft");
        foreLeft = transform.Find("ForearmLeft");
        upperRight = transform.Find("UpperArmRight");
        foreRight = transform.Find("ForearmRight");
    }

    /// <summary>Poses both arms from the body's shoulders to the hands of this frame. Called by the body; public for tests.</summary>
    public void Pose(FeetStandIn body)
    {
        Find();
        var c = Cfg;
        for (int i = 0; i < 2; i++)
        {
            bool right = i == 1;
            Transform upper = right ? upperRight : upperLeft, fore = right ? foreRight : foreLeft;
            bool show = hands != null && body != null && hands.TryGetSleeveEnd(right, out target[i]);
            shown[i] = show;
            SetShown(upper, show);
            SetShown(fore, show);
            if (!show) continue;
            Vector3 shoulder = body.ShoulderPoint(right);
            Vector3 pole = body.transform.TransformDirection(new Vector3(right ? c.armElbowPole.x : -c.armElbowPole.x,
                c.armElbowPole.y, c.armElbowPole.z));
            Solve(shoulder, target[i], pole, c.armUpper, c.armFore, c.armStretch, out elbow[i], out end[i]);
            PlaceSegment(upper, shoulder, elbow[i], pole);
            PlaceSegment(fore, elbow[i], end[i], pole);
        }
    }

    static void SetShown(Transform part, bool show)
    {
        if (part != null && part.gameObject.activeSelf != show) part.gameObject.SetActive(show);
    }

    /// <summary>
    /// Two-bone arm from the shoulder towards the target (Tools/Blender/gloves.py arm_ik): the elbow on the pole's side of
    /// the shoulder-target line. Past the reach (upper + fore) both bones stretch by the same part, up to `stretch`; beyond
    /// that the arm points straight at the target and ends short of it. A target nearer than the two bones can fold to
    /// is not reached either (the forearm folds fully back). Public for tests.
    /// </summary>
    public static void Solve(Vector3 shoulder, Vector3 targetPoint, Vector3 pole, float upper, float fore, float stretch,
        out Vector3 elbowPoint, out Vector3 endPoint)
    {
        Vector3 d = targetPoint - shoulder;
        float distance = d.magnitude;
        Vector3 dir = distance > 1e-5f ? d / distance : Vector3.down;
        float reach = upper + fore;
        float most = reach * (1f + Mathf.Max(0f, stretch));
        if (distance >= most)
        {
            float k = most / reach;
            elbowPoint = shoulder + dir * upper * k;
            endPoint = shoulder + dir * most;
            return;
        }
        if (distance >= reach)
        {
            float k = distance / reach;
            elbowPoint = shoulder + dir * upper * k;
            endPoint = targetPoint;
            return;
        }
        float least = Mathf.Abs(upper - fore) + 1e-4f;
        if (distance < least)
        {
            distance = least;
            targetPoint = shoulder + dir * least;
        }
        float x = (upper * upper - fore * fore + distance * distance) / (2f * distance);
        float h = Mathf.Sqrt(Mathf.Max(upper * upper - x * x, 0f));
        Vector3 side = Vector3.ProjectOnPlane(pole, dir);
        if (side.sqrMagnitude < 1e-8f) side = Vector3.ProjectOnPlane(Vector3.down, dir);
        if (side.sqrMagnitude < 1e-8f) side = Vector3.ProjectOnPlane(Vector3.forward, dir);
        elbowPoint = shoulder + dir * x + side.normalized * h;
        endPoint = targetPoint;
    }

    /// <summary>
    /// A unit-length sleeve along +y from `from` to `to`: scaled in y to the distance, its +z (the elbow's point in
    /// gloves.py, the creases on -z) turned to the pole, as the trouser legs are stretched (FeetStandIn.PoseLeg).
    /// </summary>
    static void PlaceSegment(Transform segment, Vector3 from, Vector3 to, Vector3 pole)
    {
        if (segment == null) return;
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 1e-5f) return;
        Vector3 y = d / length;
        Vector3 z = Vector3.ProjectOnPlane(pole, y);
        if (z.sqrMagnitude < 1e-8f) z = Vector3.ProjectOnPlane(Vector3.forward, y);
        if (z.sqrMagnitude < 1e-8f) z = Vector3.ProjectOnPlane(Vector3.right, y);
        segment.SetPositionAndRotation(from, Quaternion.LookRotation(z.normalized, y));
        segment.localScale = new Vector3(1f, length, 1f);
    }
}
