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
/// - The arm follows the hand (headset verdict 2026-12-16, <see cref="SolveHand"/>): the elbow is chosen on its circle so
///   the forearm continues the glove's own line, the wrist within armWristFlex (60) and armWristSide (25) degrees, near
///   the natural down-and-out pole (armElbowPole in the body's axes, mirrored for the left arm); the forearm sleeve rolls
///   with half the hand's roll. A far hand draws the shoulder forward (armShoulderReach), slides the hem back along the
///   cuff (armCuffSlide) and stretches the bones (armStretch, 15 %), so the sleeve still meets the glove up to
///   <see cref="ReachLimit"/>; only beyond it the sleeve ends short, straight towards the glove (never a rubber arm).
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
    readonly Vector3[] elbow = new Vector3[2], end = new Vector3[2], target = new Vector3[2], root = new Vector3[2];
    readonly Quaternion[] glove = { Quaternion.identity, Quaternion.identity };
    readonly float[] poleAngle = new float[2];
    readonly float[] boneScale = { 1f, 1f };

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
            Vector3 lastTarget = target[i], lastElbow = elbow[i];
            bool show = hands != null && body != null && hands.TryGetSleeveEnd(right, out target[i], out glove[i]);
            bool wasShown = shown[i];
            shown[i] = show;
            SetShown(upper, show);
            SetShown(fore, show);
            if (!show) continue;
            float x = right ? 1f : -1f;
            Vector3 shoulder = body.ShoulderPoint(right);
            Vector3 pole = body.transform.TransformDirection(new Vector3(x * c.armElbowPole.x, c.armElbowPole.y, c.armElbowPole.z));
            // An arm that just appeared starts from the best elbow and bone scale (no easing in from a stale pose).
            float angle = poleAngle[i];
            float scale = boneScale[i];
            Vector3? eye = body.Head != null ? body.Head.position : (Vector3?)null;
            Vector3 eyeSide = body.Head != null ? body.Head.right * EyeHalfSpacing : Vector3.zero;
            SolveHand(shoulder, target[i], glove[i], pole, c, ref angle, ref scale, out root[i], out elbow[i], out end[i], wasShown,
                      eye, eyeSide);
            poleAngle[i] = angle;
            boneScale[i] = scale;
            // A hand moving smoothly never throws the elbow: it moves at most ElbowStep a frame, or a little more than the
            // hand (a hand turning past the wrist's limits swung the elbow up to 8.7 cm in one frame, 2026-12-17). A hand
            // that jumps (a re-placement, a tracking pop) is followed at once.
            float handMove = Vector3.Distance(target[i], lastTarget);
            if (wasShown && handMove < HandJump)
            {
                float upperLength = Vector3.Distance(root[i], elbow[i]);
                Vector3 elbowAt = lastElbow + Vector3.ClampMagnitude(elbow[i] - lastElbow, Mathf.Max(ElbowStep, 1.5f * handMove));
                Vector3 fromRoot = elbowAt - root[i];
                if (fromRoot.sqrMagnitude > 1e-8f) elbow[i] = root[i] + fromRoot.normalized * upperLength;
            }
            PlaceSegment(upper, root[i], elbow[i], pole);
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

    const int Samples = 36;

    /// <summary>
    /// The arm follows the hand (headset verdict 2026-12-16: the wrist broke at impossible angles). Order of what gives
    /// way when the hand is far: the shoulder is drawn towards it (armShoulderReach), the hem slides back along the cuff
    /// (armCuffSlide), the bones stretch (armStretch); past that limit the arm points straight at the hand and ends short.
    /// In reach, the elbow is chosen on its circle (the points armUpper from the shoulder and armFore from the hem) so
    /// that the forearm continues the glove's own line: a wrist bent past armWristFlex / armWristSide costs most, then
    /// any wrist bend, then leaving the natural down-and-out pole, then a jump from last frame's choice (`angle`, radians
    /// about the shoulder-hem line from the pole; kept per arm). Public for tests.
    /// </summary>
    // How fast the bones' scale eases between the plain and the roomy answer, per solve (frame).
    const float ScaleRate = 0.002f;
    // How far the elbow may turn on its circle per solve (frame), degrees.
    const float ElbowTurn = 4f;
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

    public static void SolveHand(Vector3 shoulder, Vector3 sleeveEnd, Quaternion gloveRotation, Vector3 pole, PrototypeSettings c,
        ref float angle, ref float boneScale, out Vector3 rootPoint, out Vector3 elbowPoint, out Vector3 endPoint,
        bool continuous = true, Vector3? eye = null, Vector3 eyeSide = default)
    {
        float upper = c.armUpper, fore = c.armFore, reach = upper + fore;
        float stretch = Mathf.Max(0f, c.armStretch);
        Vector3 toHand = sleeveEnd - shoulder;
        float distance = toHand.magnitude;
        Vector3 dir = distance > 1e-5f ? toHand / distance : Vector3.down;
        // The shoulder comes forward first.
        rootPoint = shoulder + dir * Mathf.Clamp(distance - reach, 0f, Mathf.Max(0f, c.armShoulderReach));
        // Then the hem slides back along the cuff, as little as needed to bring it into the stretched reach.
        Vector3 gloveForward = gloveRotation * Vector3.forward;
        Vector3 hem = sleeveEnd;
        float most = reach * (1f + stretch);
        Vector3 fromRoot = sleeveEnd - rootPoint;
        if (fromRoot.magnitude > reach && c.armCuffSlide > 0f)
        {
            // |fromRoot - gloveForward * k| = reach: k = b - sqrt(b^2 - (|fromRoot|^2 - reach^2)).
            float b = Vector3.Dot(gloveForward, fromRoot);
            float disc = b * b - (fromRoot.sqrMagnitude - reach * reach);
            float k = disc >= 0f ? b - Mathf.Sqrt(disc) : b;
            hem = sleeveEnd - gloveForward * Mathf.Clamp(k, 0f, c.armCuffSlide);
        }
        Vector3 d = hem - rootPoint;
        float length = d.magnitude;
        Vector3 axis = length > 1e-5f ? d / length : dir;
        if (length >= most)
        {
            // Beyond the reach limit: straight at the glove's SleeveEnd (not the slid hem), ending short.
            Vector3 toEnd = sleeveEnd - rootPoint;
            if (toEnd.sqrMagnitude > 1e-10f) axis = toEnd.normalized;
            float k = 1f + stretch;
            elbowPoint = rootPoint + axis * upper * k;
            endPoint = rootPoint + axis * most;
            KeepOffEye(eye, eyeSide, fore * (1f + stretch), ref rootPoint, ref elbowPoint, ref endPoint);
            return;
        }
        float flexMax = Mathf.Max(1f, c.armWristFlex) * Mathf.Deg2Rad, sideMax = Mathf.Max(1f, c.armWristSide) * Mathf.Deg2Rad;
        Quaternion toGlove = Quaternion.Inverse(gloveRotation);
        float last = angle;
        float rootY = rootPoint.y;
        Vector3 rootAt = rootPoint;

        // The elbow circle for a bone scale, and the best elbow on it. Near full reach the arm is nearly straight and the
        // circle tiny, so the hand's turn cannot be taken by the elbow: a second try stretches the bones (up to
        // armStretch) to give the elbow room, and the cheaper of the two wins (stretch costs a little).
        float searchAngle = angle;
        float Search(float scale, out Vector3 elbow, out float uOut, out float fOut, ref Vector3 end, bool final = false)
        {
            float su = upper * scale, sf = fore * scale;
            float len = length;
            float least = Mathf.Abs(su - sf) + 1e-4f;
            Vector3 endAt = hem;
            if (len < least)
            {
                len = least;
                endAt = rootAt + axis * least;
            }
            end = endAt;
            uOut = su;
            fOut = sf;
            float x = (su * su - sf * sf + len * len) / (2f * len);
            float h = Mathf.Sqrt(Mathf.Max(su * su - x * x, 0f));
            Vector3 centre = rootAt + axis * x;
            Vector3 b1 = Vector3.ProjectOnPlane(pole, axis);
            if (b1.sqrMagnitude < 1e-8f) b1 = Vector3.ProjectOnPlane(Vector3.down, axis);
            if (b1.sqrMagnitude < 1e-8f) b1 = Vector3.ProjectOnPlane(Vector3.forward, axis);
            b1.Normalize();
            Vector3 b2 = Vector3.Cross(axis, b1);
            float stretchCost = 4f * (scale - 1f) * (scale - 1f) / Mathf.Max(1e-4f, stretch * stretch) * 0.05f;
            float Cost(float a)
            {
                Vector3 e = centre + (b1 * Mathf.Cos(a) + b2 * Mathf.Sin(a)) * h;
                Vector3 local = toGlove * (endAt - e).normalized;
                float flex = Mathf.Atan2(local.y, local.z), side = Mathf.Atan2(local.x, local.z);
                float overFlex = Mathf.Max(0f, Mathf.Abs(flex) - flexMax), overSide = Mathf.Max(0f, Mathf.Abs(side) - sideMax);
                float off = Mathf.DeltaAngle(0f, a * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float jump = Mathf.DeltaAngle(last * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                // An elbow raised above the shoulder is the last thing a relaxed arm does.
                float raised = Mathf.Max(0f, e.y - rootY + 0.05f);
                // A sleeve through the eye's near plane costs most of all.
                float near = 0f;
                if (eye.HasValue)
                {
                    Vector3 foreClear = Vector3.Lerp(e, endAt, ForearmClearPart);
                    float clearUpper = Mathf.Max(0f, EyeClearance - Mathf.Min(SegmentDistance(eye.Value - eyeSide, rootAt, e),
                                                                             SegmentDistance(eye.Value + eyeSide, rootAt, e)));
                    float clearFore = Mathf.Max(0f, EyeClearance - Mathf.Min(SegmentDistance(eye.Value - eyeSide, e, foreClear),
                                                                            SegmentDistance(eye.Value + eyeSide, e, foreClear)));
                    near = clearUpper * clearUpper + clearFore * clearFore;
                }
                return 12f * (overFlex * overFlex + overSide * overSide) + 0.5f * (flex * flex + 2f * side * side)
                       + 0.35f * off * off + 0.1f * jump * jump + 60f * raised * raised + stretchCost + 4000f * near;
            }
            if (h < 1e-4f)
            {
                elbow = centre;
                return Cost(0f);
            }
            float best = 0f, bestCost = float.MaxValue;
            for (int i = 0; i < Samples; i++)
            {
                float a = (i - Samples / 2) * (2f * Mathf.PI / Samples);
                float cost = Cost(a);
                if (cost < bestCost) { bestCost = cost; best = a; }
            }
            // Refine around the best sample.
            float stepSize = Mathf.PI / Samples;
            for (int pass = 0; pass < 4; pass++)
            {
                float lo = Cost(best - stepSize), hi = Cost(best + stepSize);
                if (lo < bestCost && lo <= hi) { bestCost = lo; best -= stepSize; }
                else if (hi < bestCost) { bestCost = hi; best += stepSize; }
                stepSize *= 0.5f;
            }
            // The chosen elbow turns at most ElbowTurn degrees a solve: the cheapest point can flip across the circle.
            if (final && continuous)
            {
                float step = Mathf.DeltaAngle(last * Mathf.Rad2Deg, best * Mathf.Rad2Deg);
                if (Mathf.Abs(step) > ElbowTurn) best = last + Mathf.Sign(step) * ElbowTurn * Mathf.Deg2Rad;
                bestCost = Cost(best);
            }
            searchAngle = best;
            elbow = centre + (b1 * Mathf.Cos(best) + b2 * Mathf.Sin(best)) * h;
            return bestCost;
        }

        Vector3 end1 = hem, end2 = hem;
        float plain = Mathf.Max(1f, length / reach), roomy = Mathf.Max(plain, 1f + stretch);
        float cost1 = Search(plain, out _, out _, out _, ref end1);
        float wanted = plain;
        if (roomy > plain + 1e-3f)
        {
            float cost2 = Search(roomy, out _, out _, out _, ref end2);
            if (cost2 < cost1) wanted = roomy;
        }
        // The bones ease to the wanted scale (ScaleRate a solve) so the elbow never jumps between the two answers.
        boneScale = continuous ? Mathf.MoveTowards(Mathf.Clamp(boneScale, plain, roomy), wanted, ScaleRate) : wanted;
        Vector3 endAt = hem;
        searchAngle = angle;
        Search(boneScale, out elbowPoint, out float u, out float f, ref endAt, true);
        endPoint = endAt;
        angle = searchAngle;
        hem = endPoint;

        // No elbow on the circle keeps the wrist inside its limits: the shoulder end gives way (the least seen part of the
        // arm), moving at most armShoulderReach from the torso's shoulder, so the forearm comes to the limit's edge.
        Vector3 bent = toGlove * (hem - elbowPoint).normalized;
        float flexNow = Mathf.Atan2(bent.y, bent.z), sideNow = Mathf.Atan2(bent.x, bent.z);
        if (Mathf.Abs(flexNow) > flexMax || Mathf.Abs(sideNow) > sideMax)
        {
            float flexAt = Mathf.Clamp(flexNow, -flexMax, flexMax), sideAt = Mathf.Clamp(sideNow, -sideMax, sideMax);
            Vector3 along = gloveRotation * new Vector3(Mathf.Tan(sideAt), Mathf.Tan(flexAt), 1f).normalized;
            Vector3 ideal = hem - along * f;
            Vector3 toIdeal = ideal - rootPoint;
            if (toIdeal.sqrMagnitude >= 1e-8f)
            {
                // The shoulder end goes towards where the upper arm would reach the ideal elbow, at most armShoulderReach
                // from the torso's shoulder in all, and the upper arm points at the ideal elbow from there. (Lerping the
                // elbow and rebuilding the shoulder from it overshot the budget and moved the elbow up to 8 cm in a frame
                // as the give ran into its limit, 2026-12-17.)
                Vector3 movedRoot = ideal - toIdeal.normalized * u;
                Vector3 given = shoulder + Vector3.ClampMagnitude(movedRoot - shoulder, Mathf.Max(0f, c.armShoulderReach));
                Vector3 toward = ideal - given;
                if (toward.sqrMagnitude > 1e-8f)
                {
                    rootPoint = given;
                    elbowPoint = given + toward.normalized * u;
                }
            }
        }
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
