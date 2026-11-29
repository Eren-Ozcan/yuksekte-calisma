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
///   SleeveEnd, 0.078 m behind the wrist, so the sleeve's hem covers the glove's cuff. Since 2026-12-19 the arm reaches the
///   wrist and the glove's cuff turns onto the forearm (<see cref="ControllerHands.SetCuff"/>, <see cref="GloveCuff"/>),
///   so the wrist bends at the wrist and not at the hem ("the wrists look broken").
/// - The elbow (user feedback 2026-12-19, "the arms fold strangely"; <see cref="SolveHand"/>): it turns about the
///   shoulder-wrist line by where the hand is (<see cref="SwivelAngle"/>, Parger et al. 2018 / VRArmIK; down under a
///   hand raised at the face, <see cref="FaceDrop"/>, 2026-12-20), plus a little of
///   the hand's roll, a light pull towards a straight wrist and a stronger one past armWristFlex (60) and armWristSide
///   (25) degrees; the forearm sleeve rolls with half the hand's roll. A far hand draws the shoulder forward
///   (armShoulderReach), slides the hem back along the cuff (armCuffSlide) and stretches the bones (armStretch, 15 %), so
///   the sleeve still meets the glove up to <see cref="ReachLimit"/>; only beyond it the sleeve ends short, straight
///   towards the glove (never a rubber arm).
/// - Shown only while that side's glove shows: the dream, and a held controller or a tracked hand on that side
///   (<see cref="ControllerHands.TryGetWrist"/>). Hidden with the legs and the torso at the kick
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
    readonly Vector3[] elbow = new Vector3[2], end = new Vector3[2], target = new Vector3[2], root = new Vector3[2];
    readonly Quaternion[] glove = { Quaternion.identity, Quaternion.identity };
    readonly float[] rollDelta = new float[2];
    readonly float[] boneScale = { 1f, 1f };
    readonly Vector3[] wristAt = new Vector3[2];
    readonly float[] turned = new float[2], elbowAngle = new float[2];

    /// <summary>The arm on this side shows (its glove shows).</summary>
    public bool Shown(bool right) => shown[right ? 1 : 0];
    /// <summary>The last pose's elbow and the forearm's end (the sleeve's hem) on this side, world.</summary>
    public Vector3 Elbow(bool right) => elbow[right ? 1 : 0];
    public Vector3 End(bool right) => end[right ? 1 : 0];
    /// <summary>The glove's SleeveEnd this frame: SleeveEndBack behind the wrist along the forearm (the cuff's line).</summary>
    public Vector3 Target(bool right) => target[right ? 1 : 0];
    /// <summary>The last pose's turn of the elbow from the swivel and the hand's roll on this side, degrees (SolveHand).</summary>
    public float Turn(bool right) => turned[right ? 1 : 0];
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
            Vector3 lastWrist = wristAt[i], lastElbow = elbow[i];
            Vector3 wrist = default;
            bool show = hands != null && body != null && hands.TryGetWrist(right, out wrist, out glove[i]);
            bool wasShown = shown[i];
            shown[i] = show;
            SetShown(upper, show);
            SetShown(fore, show);
            if (!show) continue;
            float x = right ? 1f : -1f;
            Vector3 shoulder = body.ShoulderPoint(right);
            Vector3 pole = body.transform.TransformDirection(new Vector3(x * c.armElbowPole.x, c.armElbowPole.y, c.armElbowPole.z));
            // An arm that just appeared starts fresh (no easing in from a stale pose).
            if (!wasShown) { rollDelta[i] = 0f; boneScale[i] = 1f; }
            float dt = Time.deltaTime > 0f ? Time.deltaTime : 1f / 72f;
            Vector3? eye = body.Head != null ? body.Head.position : (Vector3?)null;
            Vector3 eyeSide = body.Head != null ? body.Head.right * EyeHalfSpacing : Vector3.zero;
            float scale = boneScale[i];
            // A hand that jumped (HandJump, below) is solved afresh: the elbow does not swing over from where it was.
            float handMove = Vector3.Distance(wrist, lastWrist);
            wristAt[i] = wrist;
            bool steady = wasShown && handMove < HandJump;
            SolveHand(shoulder, wrist, glove[i], body.transform, right, c, ref rollDelta[i], ref scale, dt,
                      out root[i], out elbow[i], out end[i], ref elbowAngle[i], out turned[i], steady, eye, eyeSide);
            boneScale[i] = scale;
            // The cuff runs from the sleeve's hem to the wrist (the forearm's line, or close to it where the eye clearance
            // moved the hem), and the glove's SleeveEnd is SleeveEndBack behind the wrist along it.
            Vector3 cuffDir = CuffLine(wrist, elbow[i], end[i], glove[i]);
            target[i] = wrist - cuffDir * ControllerHands.SleeveEndBack;
            // A hand moving smoothly never throws the elbow: it moves at most ElbowStep a frame, or a little more than the
            // hand (a hand turning past the wrist's limits swung the elbow up to 8.7 cm in one frame, 2026-12-17). A hand
            // that jumps (a re-placement, a tracking pop) is followed at once. The hand's move is the wrist's: the glove's
            // SleeveEnd swings with the cuff onto the newly solved forearm, so an elbow flipping round the arm moved it
            // over HandJump and let the flip through in one frame (2026-12-20, the hand passing over the shoulder: the
            // elbow moved 4 cm a frame, 125 degrees round the arm in four frames).
            if (steady)
            {
                float upperLength = Vector3.Distance(root[i], elbow[i]);
                Vector3 elbowAt = lastElbow + Vector3.ClampMagnitude(elbow[i] - lastElbow, Mathf.Max(ElbowStep, 1.5f * handMove));
                Vector3 fromRoot = elbowAt - root[i];
                Vector3 held = fromRoot.sqrMagnitude > 1e-8f ? root[i] + fromRoot.normalized * upperLength : elbow[i];
                if ((held - elbow[i]).sqrMagnitude > 1e-10f)
                {
                    // The held-back elbow keeps the forearm on the cuff's line: the hem stays as far from the wrist,
                    // on the line from the elbow it now has (before 2026-12-20 the forearm ran from the held elbow to
                    // the hem solved for the other one, so the sleeve met the cuff at an angle while the elbow caught up).
                    // Only a hem the solve left on the elbow-wrist line: one the eye clearance turned away stays there.
                    float hemBack = Vector3.Distance(wrist, end[i]);
                    bool onLine = (wrist - elbow[i]).sqrMagnitude > 1e-8f &&
                                  Vector3.Cross(end[i] - elbow[i], (wrist - elbow[i]).normalized).magnitude < 0.002f;
                    elbow[i] = held;
                    Vector3 fromElbow = wrist - elbow[i];
                    if (onLine && fromElbow.sqrMagnitude > 1e-8f) end[i] = wrist - fromElbow.normalized * hemBack;
                    cuffDir = CuffLine(wrist, elbow[i], end[i], glove[i]);
                    target[i] = wrist - cuffDir * ControllerHands.SleeveEndBack;
                }
            }
            PlaceSegment(upper, root[i], elbow[i], pole);
            // The glove's cuff onto that line, so the wrist bends at the wrist (GloveCuff).
            hands.SetCuff(right, cuffDir, glove[i]);
            // The forearm sleeve rolls with part of the hand's roll about it (relative to a hand held thumb up, the back of
            // the hand outwards), so the twist is spread along the forearm instead of all at the wrist.
            Vector3 axis = end[i] - elbow[i];
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis);
            if (axis.sqrMagnitude > 1e-8f && bend.sqrMagnitude > 1e-8f)
            {
                Vector3 outward = body.transform.right * x;
                float roll = Mathf.DeltaAngle(Vector3.SignedAngle(bend, Vector3.ProjectOnPlane(outward, axis), axis),
                                              Vector3.SignedAngle(bend, Vector3.ProjectOnPlane(glove[i] * Vector3.up, axis), axis));
                bend = Quaternion.AngleAxis(c.armForearmTwist * roll, axis) * bend;
            }
            PlaceSegment(fore, elbow[i], end[i], bend);
        }
    }

    /// <summary>The cuff's line into the wrist (unit, towards the fingers): from the sleeve's hem, else from the elbow.</summary>
    static Vector3 CuffLine(Vector3 wrist, Vector3 elbowPoint, Vector3 hem, Quaternion gloveRotation)
    {
        Vector3 hemToWrist = wrist - hem;
        Vector3 toWrist = wrist - elbowPoint;
        return hemToWrist.magnitude > 0.02f ? hemToWrist.normalized
            : toWrist.sqrMagnitude > 1e-8f ? toWrist.normalized : gloveRotation * Vector3.forward;
    }

    /// <summary>
    /// The reach limit, shoulder to the glove's SleeveEnd, metres: both bones stretched by armStretch, plus the shoulder's
    /// slide and the hem's slide along the cuff. Within it the sleeve meets the glove; beyond it ends short.
    /// </summary>
    public static float ReachLimit(PrototypeSettings c) =>
        (c.armUpper + c.armFore) * (1f + Mathf.Max(0f, c.armStretch)) + Mathf.Max(0f, c.armShoulderReach) + Mathf.Max(0f, c.armCuffSlide);

    /// <summary>
    /// The wrist's bend for a forearm running along `forearm` (elbow to hand) into a glove with this rotation (+z to the
    /// fingers, +y out of the back of the hand), degrees: flexion/extension about the glove's x axis and side bend about its
    /// y axis; both 0 when the forearm continues the hand's line. Public for tests.
    /// </summary>
    public static Vector2 WristBend(Vector3 forearm, Quaternion gloveRotation)
    {
        Vector3 local = Quaternion.Inverse(gloveRotation) * forearm.normalized;
        return new Vector2(Mathf.Atan2(local.y, local.z) * Mathf.Rad2Deg, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg);
    }

    /// <summary>The last pose's wrist bend on this side (x flexion, y side bend), degrees.</summary>
    public Vector2 Wrist(bool right)
    {
        int i = right ? 1 : 0;
        return WristBend(end[i] - elbow[i], glove[i]);
    }

    /// <summary>Where the upper arm starts this frame (the shoulder, drawn towards a far hand by up to armShoulderReach).</summary>
    public Vector3 Root(bool right) => root[right ? 1 : 0];

    /// <summary>
    /// How far the sleeves' axes stay from each eye, metres. The eye camera clips at view depth RigPlacement.EyeNearClip
    /// (0.05) and a sleeve is at most 0.054 m round its axis, so its surface stays about 0.1 m from either eye: clear of
    /// the near plane over the whole of each eye's view (tested to 56 by 50 degrees either side). Harness frames
    /// 2026-12-17: with the hand up and to the left the upper arm passed 4.5 cm from the eye and the near plane (then 0.10)
    /// cut it open into thin dark blades across the view. The sleeve's end at the glove is exempt (the hand may come close).
    /// </summary>
    public const float EyeClearance = 0.15f;
    /// <summary>Each eye's distance from the head's centre (CenterEyeAnchor), metres.</summary>
    public const float EyeHalfSpacing = 0.032f;
    // The part of the forearm, from the elbow, that keeps the clearance (the rest leads into the glove).
    const float ForearmClearPart = 0.6f;

    /// <summary>How far the shoulder end and the elbow may move off the eye to keep the sleeve on the glove, metres.</summary>
    public const float EyeShift = 0.14f;

    /// <summary>
    /// What the elbow's choice could not do (the arm near straight, or past its reach). First the upper arm moves off the
    /// eye as a whole (the shoulder end, behind the eyes and out of view, and the elbow; at most EyeShift) and the forearm
    /// turns about the sleeve's end, so the sleeve stays on the glove. What is left turns the whole arm about the shoulder
    /// and the forearm about the elbow; the sleeve then ends away from the glove, which is better than a sleeve cut open
    /// by the near plane across the view (2026-12-17: turning alone left the glove up to 0.39 m from the sleeve).
    /// </summary>
    static void KeepOffEye(Vector3? eye, Vector3 eyeSide, float foreMost, ref Vector3 rootPoint, ref Vector3 elbowPoint,
        ref Vector3 endPoint)
    {
        if (!eye.HasValue) return;
        KeepOffEye(eye.Value - eyeSide, ref rootPoint, ref elbowPoint, ref endPoint);
        KeepOffEye(eye.Value + eyeSide, ref rootPoint, ref elbowPoint, ref endPoint);
        // Moving the elbow must not stretch the forearm sleeve past its limit: the end then comes off the glove.
        Vector3 forearm = endPoint - elbowPoint;
        if (forearm.magnitude > foreMost) endPoint = elbowPoint + forearm.normalized * foreMost;
    }

    static void KeepOffEye(Vector3 eye, ref Vector3 rootPoint, ref Vector3 elbowPoint, ref Vector3 endPoint)
    {
        // The upper arm off the eye, moved as a whole.
        Vector3 shift = OffEye(eye, rootPoint, elbowPoint, 1f);
        rootPoint += shift;
        elbowPoint += shift;
        // The forearm's clear part off the eye: the elbow moves, the sleeve's end stays (a point at t along the forearm
        // moves 1 - t of the elbow's move).
        Vector3 clearEnd = Vector3.Lerp(elbowPoint, endPoint, ForearmClearPart);
        float along = Mathf.Clamp(Vector3.Dot(eye - elbowPoint, clearEnd - elbowPoint) /
                                  Mathf.Max(1e-8f, (clearEnd - elbowPoint).sqrMagnitude), 0f, 1f) * ForearmClearPart;
        Vector3 elbowShift = OffEye(eye, elbowPoint, clearEnd, 1f / (1f - along));
        if (elbowShift.sqrMagnitude > 0f)
        {
            // The upper arm keeps its length, pointed at the moved elbow.
            Vector3 upperNow = elbowPoint - rootPoint;
            Vector3 moved = elbowPoint + elbowShift - rootPoint;
            if (moved.sqrMagnitude > 1e-8f) elbowPoint = rootPoint + moved.normalized * upperNow.magnitude;
        }
        Vector3 upperArm = elbowPoint - rootPoint;
        float upperLength = upperArm.magnitude;
        if (upperLength > 1e-5f)
        {
            Vector3 axis = upperArm / upperLength;
            Quaternion turn = Quaternion.FromToRotation(axis, ClearAxis(rootPoint, axis, upperLength, eye));
            elbowPoint = rootPoint + turn * upperArm;
            endPoint = rootPoint + turn * (endPoint - rootPoint);
        }
        Vector3 forearm = endPoint - elbowPoint;
        float foreLength = forearm.magnitude;
        if (foreLength > 1e-5f)
        {
            Vector3 axis = forearm / foreLength;
            endPoint = elbowPoint + ClearAxis(elbowPoint, axis, foreLength * ForearmClearPart, eye) * foreLength;
        }
    }

    /// <summary>
    /// The move (at most EyeShift) that takes the segment a-b's nearest point to the eye out to EyeClearance, scaled by
    /// `gain`; zero when it is already clear.
    /// </summary>
    static Vector3 OffEye(Vector3 eye, Vector3 a, Vector3 b, float gain)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(eye - a, ab) / ab.sqrMagnitude) : 0f;
        Vector3 away = a + ab * t - eye;
        float distance = away.magnitude;
        if (distance >= EyeClearance) return Vector3.zero;
        Vector3 direction = distance > 1e-5f ? away / distance : Vector3.down;
        return direction * Mathf.Min(EyeShift, (EyeClearance - distance) * gain);
    }

    /// <summary>Distance from a point to the segment a-b.</summary>
    public static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(point, a + ab * t);
    }

    /// <summary>
    /// The axis from `root` turned (in the plane of the axis and the eye) just far enough that a segment of this length
    /// along it passes the eye at EyeClearance; the axis unchanged when it already does.
    /// </summary>
    static Vector3 ClearAxis(Vector3 root, Vector3 axis, float length, Vector3 eye)
    {
        Vector3 toEye = eye - root;
        float distance = toEye.magnitude;
        if (distance <= EyeClearance || SegmentDistance(eye, root, root + axis * length) >= EyeClearance) return axis;
        float wanted = Mathf.Asin(EyeClearance / distance);
        Vector3 away = Vector3.ProjectOnPlane(axis, toEye);
        if (away.sqrMagnitude < 1e-8f) away = Vector3.ProjectOnPlane(Vector3.down, toEye);
        Vector3 eyeDir = toEye / distance;
        return (eyeDir * Mathf.Cos(wanted) + away.normalized * Mathf.Sin(wanted)).normalized;
    }

    // ---- The elbow (user feedback 2026-12-19: "the arms fold strangely") ----
    // Before this the elbow was searched on its circle so the forearm continued the glove's line: every turn of the hand
    // swung the elbow round. Now, as in Parger et al. 2018 ("Human Upper-Body Inverse Kinematics for Increased Embodiment in
    // Consumer-Grade VR") and its MIT reference code (github.com/dabeschte/VRArmIK, VRArmIK.cs and ShoulderPoser.cs, whose
    // constants are kept below), the elbow's turn about the shoulder-hand line comes from where the wrist is relative to the
    // shoulder, plus a small, smoothed share of the hand's roll; the wrist bends instead of the elbow swinging. Only a
    // wrist bent past its natural limits (armWristFlex, armWristSide) turns the elbow further, by as little as it can.

    /// <summary>Elbow turn about the shoulder-wrist line from "up", degrees, before the wrist's position (VRArmIK offsetAngle).</summary>
    public const float SwivelOffset = 135f;
    // VRArmIK ArmIKElbowSettings: yWeight, zWeightTop, zWeightBottom, zDistanceStart, xWeight, xDistanceStart, min/max angle.
    const float SwivelY = -60f, SwivelZTop = 260f, SwivelZBottom = -100f, SwivelZStart = 0.6f, SwivelX = -50f, SwivelXStart = 0.1f;
    const float SwivelMin = 13f, SwivelSoft = 10f, SwivelMax = 175f;
    // VRArmIK ElbowCorrectionSettings: near the shoulder (hand low and close) the elbow goes to a fixed back-down-out side.
    const float NearStartDistance = 0.5f, NearStartBelowY = 0.1f, NearWeight = 2f;
    static readonly Vector3 NearElbow = new Vector3(0.3f, -1f, -2f);
    // The correction fades out for an arm within asin(NearFadeFrom) (44 degrees) of NearElbow's line and is gone within
    // asin(NearFadeTo) (17 degrees): the sine of the angle between the arm and that line.
    const float NearFadeFrom = 0.7f, NearFadeTo = 0.3f;
    // VRArmIK HandSettings (rotateElbowWithHandRight): the hand's roll turns the elbow by -0.3 of it, to the power 1.5,
    // eased over 0.08 s. Neutral roll: the back of the hand turned RollNeutral degrees up from straight out.
    const float RollFactor = -0.3f, RollPow = 1.5f, RollDelay = 0.08f, RollNeutral = 30f;
    // A wrist past its limits: the elbow turns at most WristFix degrees from the swivel, in WristFixStep steps; a turn of
    // t degrees costs t^2 / WristFixCost, a degree past the wrist's limits WristOverCost per degree squared.
    const float WristFix = 150f, WristFixStep = 2.5f, WristFixCost = 40f, WristOverCost = 12f;
    // Where the elbow may be about the arm, degrees from "up" (ArmUp) towards the outside: ElbowLow to ElbowHigh, so
    // never on the inner side between up and the body (the arc of 60 degrees centred 85 degrees inwards of "up"), and
    // it moves along that range by at most TurnStep a frame (ArmRig.Pose, 72 Hz: 1080 degrees a second). The best
    // elbow can leap: a wrist bent past its limits has two good elbows about half a turn apart, and as the hand turned
    // on, the best one went from one end of the window to the other (300 degrees) the short way round the arm, so the
    // elbow kept going the same way: a hand twirled about the arm turned the elbow a full turn per turn
    // (Slice3BodyTests.Arms_TheElbowNeverSpinsRoundTheArm..., 2026-12-20; the rate limit on the elbow's position only
    // spread each leap over a few frames). Kept on a range shorter than a turn, it swings back instead, and with "up"
    // never turning a full turn for a hand that circles within reach (ArmUp) it cannot go round the arm.
    const float ElbowLow = -55f, ElbowHigh = 245f, TurnStep = 15f;

    /// <summary>The angle about the arm (degrees from "up" towards the outside) brought into ElbowLow to ElbowLow + 360.</summary>
    static float InElbowRange(float angle) => ElbowLow + Mathf.Repeat(angle - ElbowLow, 360f);
    // Any bend of the wrist costs b^2 / WristEaseCost (degrees): a light pull towards a straight wrist, far weaker than
    // the swivel's own pull, so a turning hand does not swing the elbow round.
    const float WristEaseCost = 30f;
    // A sleeve's axis a metre inside EyeClearance costs this per metre squared in the elbow's choice (1 cm: 100, about a
    // 63 degree turn): the eye clearance wins over the swivel and the wrist.
    const float EyeChoiceCost = 1e6f;
    // Soft reach (no snap to a straight arm): from SoftReachStart of the reach the bones are solved for a distance that
    // nears the reach exponentially and stretch to meet the hem, so the elbow never races out as the arm straightens.
    const float SoftReachStart = 0.96f;

    /// <summary>
    /// The elbow's turn about the shoulder-wrist line, degrees from "up" towards the outside, for a wrist at `local`
    /// (shoulder to wrist in the body's axes, x outward for this arm, y up, z forward, divided by the arm's length to the
    /// wrist): VRArmIK's getElbowTargetAngle. 135 is down and out; a raised hand brings the elbow out and up, a hand near
    /// the face high takes it down, a hand across the body takes it out. Public for tests.
    /// </summary>
    public static float SwivelAngle(Vector3 local)
    {
        float angle = SwivelOffset + SwivelY * local.y;
        float near = Mathf.Max(SwivelZStart - local.z, 0f);
        angle += local.y > 0f ? SwivelZTop * near * local.y : SwivelZBottom * near * -local.y;
        // Hand towards the body's middle (x < 0 for this arm) or across it.
        angle += SwivelX * Mathf.Max(-local.x + SwivelXStart, 0f);
        // A hand raised in front of the face: the elbow drops under it (FaceDrop).
        angle += FaceDrop * FaceWeight(local);
        // Soft floor (smooth, unlike VRArmIK's log), hard ceiling.
        float soft = SwivelMin + SwivelSoft;
        if (angle < soft) angle = SwivelMin + SwivelSoft * Mathf.Exp((angle - soft) / SwivelSoft);
        return Mathf.Min(angle, SwivelMax);
    }

    // ---- "Up" about the arm (user, headset run 2026-12-20: "an elbow can do a 360") ----
    // The elbow's turn (and the hand's roll) is counted about the shoulder-wrist line from a direction square to it. Until
    // 2026-12-20 that was up + 0.25 forward made square to the arm, which has no direction when the arm points along it:
    // a hand overhead, a little in front of the shoulder (14 degrees from straight up), and its opposite, hanging a
    // little behind. Circling the hand round that line overhead (3 or 8 cm circles at 0.42 m) turned "up" a full turn
    // per circle and the elbow with it (Slice3BodyTests.Arms_TheElbowNeverSpinsRoundTheArm...). Every such field of
    // directions square to the arm has somewhere it is undefined (two points, or one), so the direction counted from
    // now leans back as the arm rises (ArmUp) and forward as it hangs back, which puts both points where no arm goes:
    // up and back, 37.5 degrees behind straight up, and back, 7.5 degrees above the horizontal (UpPoleHigh, UpPoleLow,
    // in the body's middle plane; an arm pointing back is out of reach from about 60 degrees behind hanging down). For an arm from 26 degrees in front of hanging straight down to 36 degrees above
    // horizontal, or out to the side, it is the old one exactly, so the tuned swivel (SwivelAngle) reads the same there.

    /// <summary>The old "up" about the arm (up + 0.25 forward), degrees from forward towards up in the body's middle plane.</summary>
    static readonly float UpBase = Mathf.Atan2(1f, 0.25f) * Mathf.Rad2Deg;
    // Where the arm's elevation (degrees from forward towards up, in the middle plane) starts to tilt "up" back (UpRiseFrom)
    // and forward (UpDropFrom), and the arc behind the shoulder where "up" swings round (UpArcFrom to UpArcFrom + UpArc,
    // straight back).
    const float UpRiseFrom = 36f, UpDropFrom = -64f, UpArcFrom = 120f, UpArc = 60f;

    /// <summary>Where "up" about the arm is undefined: arm elevations (degrees from forward towards up) in the body's
    /// middle plane, both out of reach (behind the head, and behind the back near shoulder height).</summary>
    public const float UpPoleHigh = 127.5f, UpPoleLow = 172.5f;

    /// <summary>
    /// The direction the elbow's turn about the arm is counted from, before it is made square to the arm (unit, in the
    /// body's middle plane), for an arm along `axis` (unit): up + 0.25 forward, as before, for an arm in front between
    /// 26 degrees ahead of hanging straight down and 36 degrees above horizontal, or reaching out to the side; for an arm
    /// raised higher it stays 30 degrees above it (so behind straight up for an arm straight up), for an arm hanging
    /// further back 30 degrees short of half a turn ahead of it; behind the shoulder, out of reach, it swings from the one
    /// to the other. Public for tests.
    /// </summary>
    public static Vector3 ArmUp(Vector3 axis, Vector3 up, Vector3 forward)
    {
        float y = Vector3.Dot(axis, up), z = Vector3.Dot(axis, forward);
        float inPlane = Mathf.Sqrt(y * y + z * z);
        float elevation = Mathf.Atan2(y, z) * Mathf.Rad2Deg;
        if (elevation < UpArcFrom + UpArc - 360f) elevation += 360f;
        float angle;
        if (elevation <= UpArcFrom) angle = UpBase + Ramp(elevation - UpRiseFrom) - Ramp(UpDropFrom - elevation);
        else
        {
            // Across the arc: from 30 degrees above the arm at its start to 30 short of half a turn ahead at its end.
            float from = UpBase + Ramp(UpArcFrom - UpRiseFrom), to = UpBase - Ramp(UpDropFrom - (UpArcFrom + UpArc - 360f));
            angle = Mathf.Lerp(from, to, (elevation - UpArcFrom) / UpArc);
        }
        // An arm out to the side (little of it in the middle plane) keeps the old direction: the elevation means little there.
        angle = UpBase + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.9f, inPlane)) * (angle - UpBase);
        float r = angle * Mathf.Deg2Rad;
        return forward * Mathf.Cos(r) + up * Mathf.Sin(r);
    }

    /// <summary>0 below 0, then easing in over 20 degrees to x - 10: a smooth max(0, x).</summary>
    static float Ramp(float x) => x <= 0f ? 0f : x < 20f ? x * x / 40f : x - 10f;

    // ---- A hand raised at the face (user feedback 2026-12-20: hands up near the face, "the wrists look broken") ----
    // VRArmIK drops the elbow for a high hand only once it is nearer the shoulder than 0.6 of the arm (zWeightTop), but
    // the shoulder here sits 0.13 m behind the eyes, so a hand 0.28 m in front of the face is 0.72 of the arm ahead of
    // it: the elbow stayed out at the side, level with the hand, and the eye saw the forearm come in flat from the edge
    // of the view under a hand pointing up. A person raising the hands to the face brings the elbows down and in, under
    // the hands, the forearms near upright. From the shoulder's height up to a hand's width above it, in front and
    // within about the arm's reach, the elbow turns down by up to FaceDrop degrees (smooth in the hand's position, so it
    // never jumps; no part of it comes from the hand's rotation, so a turning hand still does not swing the elbow).

    /// <summary>The most the elbow turns down for a hand raised in front of the face, degrees.</summary>
    public const float FaceDrop = 45f;
    /// <summary>
    /// How far the shoulder comes forward for a hand raised in front of the face, metres (within armShoulderReach). The
    /// shoulder sits 0.13 m behind the eyes and the upper arm is 0.30 m, so for a hand 0.28 m in front of the face the
    /// elbow could not come under it: the forearm leaned 25-30 degrees off the upright hand (head 35 degrees down).
    /// </summary>
    public const float FaceProtraction = 0.06f;

    /// <summary>
    /// How much of FaceDrop a wrist at `local` (as for SwivelAngle) takes, 0-1: from 0.25 of the arm under the shoulder up
    /// to 0.1 above it, fading out again above 0.45 (a hand above the head); within 0.8 of the arm from the shoulder,
    /// fading out by 1.1; ahead of the shoulder by 0.1 of the arm. Public for tests.
    /// </summary>
    public static float FaceWeight(Vector3 local)
    {
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.25f, 0.10f, local.y)) *
                     (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.75f, local.y)));
        float near = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1.1f, local.magnitude));
        float ahead = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.1f, local.z));
        return rise * near * ahead;
    }

    /// <summary>
    /// One arm from the torso's shoulder to the wrist (headset verdicts 2026-12-16 and 2026-12-19). The forearm runs from
    /// the elbow to the wrist: the sleeve (armFore) and then the glove's cuff (SleeveEndBack), which turns onto the forearm
    /// (GloveCuff), so the wrist bends at the wrist. For a hand past the arm's reach the shoulder is first drawn towards
    /// it (the shoulder blade, armShoulderReach), then the hem slides back along the cuff (armCuffSlide) and the bones
    /// stretch (armStretch, soft as the arm nears straight); past that the arm points straight at the wrist and ends
    /// short. In reach the elbow turns about the shoulder-wrist line by SwivelAngle, eased towards a fixed back-down-out
    /// elbow for a hand low and close to the shoulder, plus the hand's eased roll (rollDelta, kept per arm), and further
    /// a little to ease the wrist's bend and more for a wrist past its limits; the eye clearance comes last. `endPoint` is
    /// the sleeve's hem. Public for tests.
    /// </summary>
    public static void SolveHand(Vector3 shoulder, Vector3 wrist, Quaternion gloveRotation, Transform body,
        bool rightArm, PrototypeSettings c, ref float rollDelta, ref float boneScale, float dt, out Vector3 rootPoint,
        out Vector3 elbowPoint, out Vector3 endPoint, bool continuous = true, Vector3? eye = null, Vector3 eyeSide = default)
    {
        float angle = 0f;
        Solve(shoulder, wrist, gloveRotation, body, rightArm, c, ref rollDelta, ref boneScale, dt, out rootPoint,
              out elbowPoint, out endPoint, ref angle, out _, false, continuous, eye, eyeSide);
    }

    /// <summary>
    /// As above, with the elbow's place about the arm kept from frame to frame: `angle` is last frame's in and this
    /// frame's out, degrees from "up" (ArmUp) towards the outside, within ElbowLow to ElbowHigh; while `continuous` it
    /// moves along that range at most TurnStep a frame towards the best elbow, so it never leaps round the arm (see
    /// TurnStep); ArmRig.Pose keeps it per arm. `turn` is how far it is from the swivel and the hand's roll (eased wrist,
    /// clear eyes), degrees, 0 past the reach limit. Public for tests.
    /// </summary>
    public static void SolveHand(Vector3 shoulder, Vector3 wrist, Quaternion gloveRotation, Transform body,
        bool rightArm, PrototypeSettings c, ref float rollDelta, ref float boneScale, float dt, out Vector3 rootPoint,
        out Vector3 elbowPoint, out Vector3 endPoint, ref float angle, out float turn, bool continuous = true,
        Vector3? eye = null, Vector3 eyeSide = default) =>
        Solve(shoulder, wrist, gloveRotation, body, rightArm, c, ref rollDelta, ref boneScale, dt, out rootPoint,
              out elbowPoint, out endPoint, ref angle, out turn, continuous, continuous, eye, eyeSide);

    static void Solve(Vector3 shoulder, Vector3 wrist, Quaternion gloveRotation, Transform body,
        bool rightArm, PrototypeSettings c, ref float rollDelta, ref float boneScale, float dt, out Vector3 rootPoint,
        out Vector3 elbowPoint, out Vector3 endPoint, ref float angle, out float turn, bool keepAngle, bool continuous,
        Vector3? eye, Vector3 eyeSide)
    {
        float lastAngle = Mathf.Clamp(angle, ElbowLow, ElbowHigh);
        turn = 0f;
        float side = rightArm ? 1f : -1f;
        Vector3 right = body.right, up = body.up, forward = body.forward;
        float upper = c.armUpper, fore = c.armFore, cuffBack = ControllerHands.SleeveEndBack;
        float bones = upper + fore, natural = bones + cuffBack;
        float stretch = Mathf.Max(0f, c.armStretch);

        // The wrist in the shoulder's frame (x outward for this arm), in arm lengths.
        Vector3 off = wrist - shoulder;
        Vector3 local = new Vector3(side * Vector3.Dot(off, right), Vector3.Dot(off, up), Vector3.Dot(off, forward)) / natural;

        // Past the reach: the shoulder drawn towards the hand, by up to armShoulderReach.
        float distance = off.magnitude;
        Vector3 dir = distance > 1e-5f ? off / distance : -up;
        rootPoint = shoulder + dir * Mathf.Min(Mathf.Max(0f, distance - natural), Mathf.Max(0f, c.armShoulderReach));
        // A hand raised at the face: the shoulder comes forward (the shoulder blade's protraction, VRArmIK ShoulderPoser
        // "distinct shoulder rotation"), so the elbow can come under a hand held ahead of the eyes; both moves together
        // stay within armShoulderReach.
        rootPoint += forward * (FaceProtraction * FaceWeight(local));
        rootPoint = shoulder + Vector3.ClampMagnitude(rootPoint - shoulder, Mathf.Max(0f, c.armShoulderReach));
        Vector3 d = wrist - rootPoint;
        float length = d.magnitude;
        Vector3 axis = length > 1e-5f ? d / length : dir;
        // Then the hem slides back along the cuff (the cuff part of the forearm grows), then the bones stretch.
        float slide = Mathf.Clamp(length - natural, 0f, Mathf.Max(0f, c.armCuffSlide));
        float cuffPart = cuffBack + slide;
        float total = bones + cuffPart;
        float most = bones * (1f + stretch) + cuffPart;
        if (length >= most)
        {
            // Beyond the reach limit: straight at the wrist, ending short.
            boneScale = 1f + stretch;
            elbowPoint = rootPoint + axis * upper * boneScale;
            endPoint = rootPoint + axis * bones * boneScale;
            KeepOffEye(eye, eyeSide, fore * (1f + stretch), ref rootPoint, ref elbowPoint, ref endPoint);
            return;
        }
        // Soft reach: solved for a distance that nears the full length smoothly; the bones stretch by the difference.
        float softFrom = total * SoftReachStart;
        float solved = length <= softFrom ? length
            : softFrom + (total - softFrom) * (1f - Mathf.Exp(-(length - softFrom) / (total - softFrom)));
        boneScale = Mathf.Clamp((total * length / solved - cuffPart) / bones, 1f, 1f + stretch);
        float su = upper * boneScale, sf = fore * boneScale + cuffPart;
        float least = Mathf.Abs(su - sf) + 1e-4f;
        Vector3 reachTo = wrist;
        if (length < least)
        {
            length = least;
            reachTo = rootPoint + axis * least;
        }
        float x = (su * su - sf * sf + length * length) / (2f * length);
        float h = Mathf.Sqrt(Mathf.Max(su * su - x * x, 0f));
        Vector3 centre = rootPoint + axis * x;

        // "Up" about the arm (ArmUp): the body's up leaning forward a little, so a hanging arm has one too (it becomes
        // "forward"), tilting back for an arm raised high, so it is never along a reachable arm.
        Vector3 reference = Vector3.ProjectOnPlane(ArmUp(axis, up, forward), axis);
        if (reference.sqrMagnitude < 1e-6f) reference = Vector3.ProjectOnPlane(-forward, axis);
        reference.Normalize();
        Vector3 outward = side * Vector3.Cross(reference, axis);
        outward.Normalize();

        float swivel = SwivelAngle(local);
        // Hand low and close to the shoulder: towards the fixed back-down-out elbow (VRArmIK correctElbowAfterPositioning).
        Vector3 flat = new Vector3(local.x, 0f, local.z);
        float nearWeight = Mathf.Clamp01(Mathf.Clamp01((NearStartDistance - flat.magnitude) / NearStartDistance) * NearWeight +
                                         Mathf.Clamp01((-local.z + 0.1f) * 3f)) *
                           Mathf.Clamp01((NearStartBelowY - local.y) / NearStartBelowY);
        if (nearWeight > 0f)
        {
            Vector3 fixedElbow = (right * (side * NearElbow.x) + up * NearElbow.y + forward * NearElbow.z).normalized;
            Vector3 onCircle = Vector3.ProjectOnPlane(fixedElbow, axis);
            // An arm along the fixed elbow's own line leaves it no side of the arm to be on: its side turns a full turn as
            // the hand circles that line (behind and low; the elbow went round with every circle, 2026-12-20). Within
            // NearFadeFrom of that line the correction fades out, so the elbow keeps to the swivel there.
            nearWeight *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(NearFadeTo, NearFadeFrom, onCircle.magnitude));
            if (nearWeight > 0f)
            {
                // Blended as directions on the elbow's circle, not as angles: two angles half a turn apart have no
                // shorter way between them, and the blend of the two flipped sides as the hand moved.
                float a = swivel * Mathf.Deg2Rad;
                Vector3 blend = (reference * Mathf.Cos(a) + outward * Mathf.Sin(a)) * (1f - nearWeight) + onCircle.normalized * nearWeight;
                if (blend.sqrMagnitude > 1e-8f)
                    swivel = Mathf.Atan2(Vector3.Dot(blend, outward), Vector3.Dot(blend, reference)) * Mathf.Rad2Deg;
            }
        }

        // The hand's roll about the arm: the back of the hand against "out", RollNeutral up from it at rest.
        Vector3 back = Vector3.ProjectOnPlane(gloveRotation * Vector3.up, axis);
        float wanted = 0f;
        if (back.sqrMagnitude > 1e-6f)
        {
            float roll = Mathf.Atan2(Vector3.Dot(back, reference), Vector3.Dot(back, outward)) * Mathf.Rad2Deg - RollNeutral;
            float u = Mathf.DeltaAngle(0f, roll) / 180f;
            // Fades to nothing towards half a turn from neutral (out of the wrist's range), so it never flips there.
            float fade = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(u) - 0.75f) / 0.25f);
            wanted = Mathf.Sign(u) * Mathf.Pow(Mathf.Abs(u), RollPow) * 180f * RollFactor * fade;
        }
        rollDelta = continuous ? Mathf.LerpAngle(rollDelta, wanted, Mathf.Clamp01(dt / RollDelay)) : wanted;
        float baseAngle = swivel + rollDelta;
        float best = float.NaN, bestCost = float.MaxValue;
        for (float tried = -WristFix; tried <= WristFix + 1e-3f; tried += WristFixStep)
        {
            float at = InElbowRange(baseAngle + tried);
            if (at > ElbowHigh) continue;   // the inner side of the arm, between up and the body
            float a = at * Mathf.Deg2Rad;
            Vector3 e = centre + (reference * Mathf.Cos(a) + outward * Mathf.Sin(a)) * h;
            Vector2 bend = WristBend(reachTo - e, gloveRotation);
            float flexOver = Mathf.Max(0f, Mathf.Abs(bend.x) - c.armWristFlex), sideOver = Mathf.Max(0f, Mathf.Abs(bend.y) - c.armWristSide);
            float cost = tried * tried / WristFixCost + (bend.x * bend.x + bend.y * bend.y) / WristEaseCost +
                         WristOverCost * (flexOver * flexOver + sideOver * sideOver);
            if (eye.HasValue)
            {
                // The sleeves clear of both eyes (EyeClearance) by the elbow's choice, so the eye clearance below rarely
                // has to push the sleeve off the glove (2026-12-20: hands at the face, the sleeve came off the cuff).
                Vector3 hemAt = e + (reachTo - e).normalized * fore * boneScale;
                Vector3 clearEnd = Vector3.Lerp(e, hemAt, ForearmClearPart);
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 eyeAt = eye.Value + eyeSide * k;
                    float near = Mathf.Min(SegmentDistance(eyeAt, rootPoint, e), SegmentDistance(eyeAt, e, clearEnd));
                    float over = Mathf.Max(0f, EyeClearance - near);
                    cost += EyeChoiceCost * over * over;
                }
            }
            if (cost < bestCost) { bestCost = cost; best = at; }
        }
        if (float.IsNaN(best)) best = Mathf.Clamp(InElbowRange(baseAngle), ElbowLow, ElbowHigh);
        // Towards the best elbow by at most TurnStep a frame, along the range (never across its inner side).
        angle = keepAngle ? lastAngle + Mathf.Clamp(best - lastAngle, -TurnStep, TurnStep) : best;
        turn = Mathf.DeltaAngle(baseAngle, angle);
        float chosen = angle * Mathf.Deg2Rad;
        elbowPoint = centre + (reference * Mathf.Cos(chosen) + outward * Mathf.Sin(chosen)) * h;
        Vector3 forearm = reachTo - elbowPoint;
        endPoint = elbowPoint + (forearm.sqrMagnitude > 1e-10f ? forearm.normalized : axis) * fore * boneScale;
        KeepOffEye(eye, eyeSide, fore * (1f + stretch), ref rootPoint, ref elbowPoint, ref endPoint);
    }

    // The elbow's largest move in a frame for a smoothly moving hand, and what counts as a hand jumping, metres.
    const float ElbowStep = 0.02f, HandJump = 0.03f;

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
