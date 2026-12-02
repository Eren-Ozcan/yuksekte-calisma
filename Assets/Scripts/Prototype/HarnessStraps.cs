using UnityEngine;

/// <summary>
/// Secondary motion for the held harness's strap bones (harness v3): each chain that hangs from the rig's Root
/// (Strap_ShoulderL/R_01..04 and their Strap_LegL/R_01..03) is a row of points moved by Verlet integration at a fixed
/// 72 Hz step: gravity, damped inertia (the hand's motion reaches the straps only through the pinned top point, so they
/// lag and swing), a soft pull back to the hanging shape (not for points lying on a surface), fixed segment lengths, a
/// bend limit between segments (tighter at the back pad), the two chains kept apart, a collision callback (the pallet
/// stack, the slab, the plank) inside every pass, so the straps rest on a surface instead of sinking, friction there (a
/// point on a surface stops), a cap on the motion a point keeps from a step and a rigid carry for moves of the whole
/// harness (Carry). The bones are then aimed along the points. No Cloth, no physics engine, no allocation
/// after construction; 14 bones.
/// </summary>
public class HarnessStraps
{
    /// <summary>
    /// Pushes a world point out of whatever it is inside (radius already added by the caller's surfaces); true when it
    /// moved it. A pushed point loses its velocity (webbing does not slide or bounce on wood or concrete).
    /// </summary>
    public delegate bool CollideFn(ref Vector3 point);

    public const float Step = 1f / 72f;
    const int MaxSteps = 4;
    const int Iterations = 3;
    /// <summary>The two chains' points never come closer than this to each other (same index), metres.</summary>
    const float ChainGap = 0.05f;
    /// <summary>
    /// A point keeps at most this much motion from a step into the next (3 m/s): a solver correction (a surface, a bend
    /// limit, a hand that jumped) never turns into a burst of speed. The fastest swing of a hand measured 1.8 m/s.
    /// </summary>
    const float MaxMove = 0.042f;
    /// <summary>The pull to the hanging shape moves a point at most this far in a step (0.36 m/s), metres.</summary>
    const float MaxPull = 0.005f;
    /// <summary>The first segment bends this fraction of MaxBend off its rest direction (the joint at the back pad).</summary>
    const float FirstBend = 0.3f;

    readonly Transform frame;
    readonly Transform[][] bones;
    readonly Quaternion[][] restLocalRotation;
    readonly Vector3[][] aimLocal;
    readonly Vector3[][] restPoint;   // in frame space
    readonly float[][] length;
    readonly Vector3[][] point, previous, stepStart;
    /// <summary>How far each chain's top point (on Root) moved in the step, for SpeedLimitRelative.</summary>
    readonly Vector3[] topMove;
    readonly bool[][] contact;
    /// <summary>Per bone, in its own space: the normal of the plane its webbing spreads in about its axis (zero: unknown).</summary>
    readonly Vector3[][] flatNormal;
    /// <summary>
    /// Per bone, in its own space: the outermost of the vertices weighted mostly to it, one per 26 directions (their
    /// lowest in the world is the webbing's lowest, near enough); empty: unknown.
    /// </summary>
    readonly Vector3[][][] webHull;
    /// <summary>
    /// Per point: how far the webbing next to it reaches below it, metres, from the last pose (a leg loop's ring stands
    /// across its bone, so lying it reaches some 4 cm below the bone line however the bone turns). The point collides
    /// that much lower, so the ring rests on the surface instead of standing in it.
    /// </summary>
    readonly float[][] reachBelow, reachTarget;
    /// <summary>How fast a point's reach-below follows the pose, metres per second.</summary>
    const float ReachRate = 0.2f;
    /// <summary>The most a point is held up for the webbing below it, metres.</summary>
    const float MaxReachBelow = 0.08f;
    /// <summary>Per bone, 0..1: how far it is turned about its axis to lie flat (eased in on a surface, out off it).</summary>
    readonly float[][] flatten;
    /// <summary>How fast a bone turns to lie flat on a surface and back, per second.</summary>
    const float FlattenRate = 8f;
    float accumulator;

    public float Gravity = 9.8f;
    /// <summary>Velocity decay per second (exponential).</summary>
    public float Damping = 5f;
    /// <summary>Pull back to the hanging shape, per second.</summary>
    public float Stiffness = 2.5f;
    /// <summary>Largest bend between neighbouring segments, degrees (the first against its rest direction).</summary>
    public float MaxBend = 40f;
    public CollideFn Collide;
    /// <summary>
    /// Fastest a point may move in a step, m/s, beyond being carried (Carry): the solver's corrections included, so a
    /// strap never shoots out. Set low while the film lays the harness down (the pallets, the bends and the back pad all
    /// push on the straps at once there).
    /// </summary>
    public float SpeedLimit = float.PositiveInfinity;
    /// <summary>
    /// SpeedLimit counts only the motion relative to the chain's top point (on Root, the hand) in the step: the straps
    /// still come along with a hand that lifts them fast, only their own swing is slowed (taken up from lying).
    /// </summary>
    public bool SpeedLimitRelative;
    /// <summary>
    /// Points are held up by the webbing reaching below them (leg loops lying on a surface). Off in the hand: there the
    /// straps pile under a moving harness and the hold-up fights the bend limits (bursts of speed).
    /// </summary>
    public bool UseReach;
    /// <summary>UseReach eased in and out (ReachBlendRate), so switching it never lifts or drops a point in one step.</summary>
    float reachBlend;
    const float ReachBlendRate = 3f;

    /// <summary>Per point, in the frame's space: the folded shape planned by <see cref="PlanLaid"/>.</summary>
    readonly Vector3[][] laidLocal;
    /// <summary>Per point, in the world: where <see cref="Lay"/> starts from (the points when the plan was made).</summary>
    readonly Vector3[][] layFrom;
    /// <summary>Height of one layer of folded webbing over the one under it, metres.</summary>
    public const float LayerStep = 0.022f;
    /// <summary>Longest straight run of a fold, metres (the leg loops fold back over the shoulder straps).</summary>
    public const float FoldRun = 0.26f;
    /// <summary>Shortest straight run of a fold, metres, however little room the surface leaves.</summary>
    const float MinFoldRun = 0.12f;

    public int ChainCount => bones.Length;
    public int BoneCount { get; }

    /// <summary>
    /// The chains under root: every child of root whose name starts with "Strap_" starts one, followed down through the
    /// first "Strap_" child of each bone. Frame is the transform the shape is kept in (the held model's top).
    /// </summary>
    public HarnessStraps(Transform frame, Transform root, SkinnedMeshRenderer skin = null)
    {
        this.frame = frame;
        int chains = 0;
        foreach (Transform c in root) if (c.name.StartsWith("Strap_")) chains++;
        bones = new Transform[chains][];
        restLocalRotation = new Quaternion[chains][];
        aimLocal = new Vector3[chains][];
        restPoint = new Vector3[chains][];
        length = new float[chains][];
        point = new Vector3[chains][];
        previous = new Vector3[chains][];
        stepStart = new Vector3[chains][];
        topMove = new Vector3[chains];
        contact = new bool[chains][];
        flatNormal = new Vector3[chains][];
        webHull = new Vector3[chains][][];
        reachBelow = new float[chains][];
        reachTarget = new float[chains][];
        flatten = new float[chains][];
        laidLocal = new Vector3[chains][];
        layFrom = new Vector3[chains][];
        int k = 0;
        foreach (Transform start in root)
        {
            if (!start.name.StartsWith("Strap_")) continue;
            int n = 0;
            for (var b = start; b != null; b = NextBone(b)) n++;
            var chain = new Transform[n];
            int i = 0;
            for (var b = start; b != null; b = NextBone(b)) chain[i++] = b;
            bones[k] = chain;
            BoneCount += n;
            restLocalRotation[k] = new Quaternion[n];
            aimLocal[k] = new Vector3[n];
            restPoint[k] = new Vector3[n + 1];
            length[k] = new float[n];
            point[k] = new Vector3[n + 1];
            previous[k] = new Vector3[n + 1];
            stepStart[k] = new Vector3[n + 1];
            contact[k] = new bool[n + 1];
            flatNormal[k] = new Vector3[n];
            webHull[k] = new Vector3[n][];
            reachBelow[k] = new float[n + 1];
            reachTarget[k] = new float[n + 1];
            flatten[k] = new float[n];
            laidLocal[k] = new Vector3[n + 1];
            layFrom[k] = new Vector3[n + 1];
            for (i = 0; i < n; i++)
            {
                restLocalRotation[k][i] = chain[i].localRotation;
                restPoint[k][i] = frame.InverseTransformPoint(chain[i].position);
            }
            // The last bone's tip: as long as the bone before it, along its own +y.
            float last = n > 1 ? Vector3.Distance(chain[n - 1].position, chain[n - 2].position) : 0.06f;
            restPoint[k][n] = frame.InverseTransformPoint(chain[n - 1].position + chain[n - 1].up * last);
            for (i = 0; i < n; i++)
            {
                Vector3 a = frame.TransformPoint(restPoint[k][i]), b = frame.TransformPoint(restPoint[k][i + 1]);
                length[k][i] = Vector3.Distance(a, b);
                aimLocal[k][i] = chain[i].InverseTransformDirection(b - a).normalized;
            }
            if (skin != null)
                for (i = 0; i < n; i++)
                {
                    flatNormal[k][i] = FlatNormal(skin, chain[i], aimLocal[k][i]);
                    webHull[k][i] = WebHull(skin, chain[i]);
                }
            k++;
        }
        Reset();
    }

    /// <summary>
    /// The normal, in the bone's space, of the plane the bone's webbing spreads in about its axis: the axis crossed with
    /// the widest spread across it of the vertices weighted mostly to the bone (a leg loop's ring, or the front and back
    /// layers of a strap 17 cm apart). Lying on a surface the bone turns about its axis to lay that plane flat, so a ring
    /// or a strap pair does not stand on edge half inside the pallets. Zero when the mesh is not readable.
    /// </summary>
    /// <summary>The outermost vertices, in the bone's space, of those weighted mostly to the bone, one per 26 directions.</summary>
    static Vector3[] WebHull(SkinnedMeshRenderer skin, Transform bone)
    {
        var none = new Vector3[0];
        var mesh = skin.sharedMesh;
        if (mesh == null || !mesh.isReadable) return none;
        int index = System.Array.IndexOf(skin.bones, bone);
        var bind = mesh.bindposes;
        if (index < 0 || index >= bind.Length) return none;
        var vertices = mesh.vertices;
        var weights = mesh.boneWeights;
        var hull = new Vector3[26];
        var best = new float[26];
        for (int d = 0; d < 26; d++) best[d] = float.NegativeInfinity;
        int count = 0;
        for (int j = 0; j < vertices.Length && j < weights.Length; j++)
        {
            if (weights[j].boneIndex0 != index || weights[j].weight0 < 0.5f) continue;
            Vector3 local = bind[index].MultiplyPoint3x4(vertices[j]);
            count++;
            int d = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        float along = Vector3.Dot(local, new Vector3(x, y, z));
                        if (along > best[d]) { best[d] = along; hull[d] = local; }
                        d++;
                    }
        }
        return count > 0 ? hull : none;
    }

    /// <summary>The collision callback for a chain's point, asked that point's reach-below lower.</summary>
    bool CollideAt(int k, int i, ref Vector3 p)
    {
        if (Collide == null) return false;
        float reach = reachBelow[k][i] * reachBlend;
        if (reach <= 0f) return Collide(ref p);
        Vector3 low = p + Vector3.down * reach;
        if (!Collide(ref low)) return false;
        p = low + Vector3.up * reach;
        return true;
    }

    static Vector3 FlatNormal(SkinnedMeshRenderer skin, Transform bone, Vector3 axis)
    {
        var mesh = skin.sharedMesh;
        if (mesh == null || !mesh.isReadable || axis == Vector3.zero) return Vector3.zero;
        int index = System.Array.IndexOf(skin.bones, bone);
        var bind = mesh.bindposes;
        if (index < 0 || index >= bind.Length) return Vector3.zero;
        Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 v = Vector3.Cross(axis, u);
        var vertices = mesh.vertices;
        var weights = mesh.boneWeights;
        double su = 0, sv = 0, suu = 0, svv = 0, suv = 0;
        int count = 0;
        for (int j = 0; j < vertices.Length && j < weights.Length; j++)
        {
            var w = weights[j];
            if (w.boneIndex0 != index || w.weight0 < 0.5f) continue;
            Vector3 local = bind[index].MultiplyPoint3x4(vertices[j]);
            double a = Vector3.Dot(local, u), b = Vector3.Dot(local, v);
            su += a; sv += b; suu += a * a; svv += b * b; suv += a * b;
            count++;
        }
        if (count < 8) return Vector3.zero;
        su /= count; sv /= count;
        double cuu = suu / count - su * su, cvv = svv / count - sv * sv, cuv = suv / count - su * sv;
        float angle = 0.5f * Mathf.Atan2((float)(2.0 * cuv), (float)(cuu - cvv));
        Vector3 spread = Mathf.Cos(angle) * u + Mathf.Sin(angle) * v;
        return Vector3.Cross(axis, spread).normalized;
    }

    static Transform NextBone(Transform b)
    {
        foreach (Transform c in b) if (c.name.StartsWith("Strap_")) return c;
        return null;
    }

    /// <summary>The bones' rest pose and the points on it, at rest (no velocity), then pushed out of surfaces.</summary>
    public void Reset()
    {
        accumulator = 0f;
        for (int k = 0; k < bones.Length; k++)
        {
            for (int i = 0; i < bones[k].Length; i++) bones[k][i].localRotation = restLocalRotation[k][i];
            for (int i = 0; i < point[k].Length; i++)
            {
                Vector3 p = frame.TransformPoint(restPoint[k][i]);
                if (i > 0) Collide?.Invoke(ref p);
                point[k][i] = previous[k][i] = p;
            }
        }
        SolveLengths();
        for (int k = 0; k < bones.Length; k++)
        {
            for (int i = 0; i < point[k].Length; i++) { previous[k][i] = point[k][i]; contact[k][i] = false; }
            for (int i = 0; i < flatten[k].Length; i++) flatten[k][i] = 0f;
        }
        Apply(0f);
    }

    /// <summary>Advances the straps by dt (fixed 72 Hz steps, at most four a frame) and poses the bones.</summary>
    public void Tick(float dt)
    {
        reachBlend = Mathf.MoveTowards(reachBlend, UseReach ? 1f : 0f, ReachBlendRate * Mathf.Max(0f, dt));
        accumulator = Mathf.Min(accumulator + Mathf.Max(0f, dt), Step * MaxSteps);
        while (accumulator >= Step - 1e-6f)
        {
            accumulator -= Step;
            Integrate(Step);
        }
        Apply(dt);
    }

    void Integrate(float h)
    {
        float keep = Mathf.Exp(-Damping * h);
        float pull = Mathf.Clamp01(Stiffness * h);
        Vector3 g = Vector3.down * (Gravity * h * h);
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            var q = previous[k];
            // The top point rides on Root (the hand).
            topMove[k] = bones[k][0].position - p[0];
            p[0] = q[0] = bones[k][0].position;
            for (int i = 1; i < p.Length; i++)
            {
                stepStart[k][i] = p[i];
                Vector3 velocity = (p[i] - q[i]) * keep;
                q[i] = p[i];
                Vector3 next = p[i] + velocity + g;
                // A point lying on a surface is not pulled back to the hanging shape (that pull would drag it into
                // the surface every step).
                // Capped (MaxPull): far from the hanging shape (taken up from lying flat) it is a drift back, not a fling.
                if (!contact[k][i]) next += Vector3.ClampMagnitude((frame.TransformPoint(restPoint[k][i]) - next) * pull, MaxPull);
                p[i] = next;
                contact[k][i] = false;
            }
        }
        // Collisions inside every iteration, last in each, so the solved straps end on a surface rather than in it.
        for (int it = 0; it < Iterations; it++)
        {
            SolveLengths();
            SeparateChains();
            CollideAll();
        }
        // A last pass from the top with each point pushed out as it is placed: the bones (rigid lengths) aim along it,
        // so every bone lies between two points that are out of the surfaces.
        SolveLengths();
        // Webbing on a surface stops (no slide, no bounce); elsewhere the step is capped.
        float limit = SpeedLimit * h;
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            var q = previous[k];
            Vector3 carried = SpeedLimitRelative ? topMove[k] : Vector3.zero;
            for (int i = 1; i < p.Length; i++)
            {
                Vector3 step = p[i] - stepStart[k][i] - carried;
                if (step.sqrMagnitude > limit * limit)
                {
                    p[i] = stepStart[k][i] + carried + step.normalized * limit;
                    if (CollideAt(k, i, ref p[i])) contact[k][i] = true;
                }
                if (contact[k][i]) { q[i] = p[i]; continue; }
                Vector3 move = p[i] - q[i];
                if (move.sqrMagnitude > MaxMove * MaxMove) q[i] = p[i] - move.normalized * MaxMove;
            }
        }
    }

    void CollideAll()
    {
        if (Collide == null) return;
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            for (int i = 1; i < p.Length; i++)
                if (CollideAt(k, i, ref p[i])) contact[k][i] = true;
        }
    }

    /// <summary>Lengths and bends, from the pinned top down (follow the leader), each point pushed out of surfaces.</summary>
    void SolveLengths()
    {
        float maxBend = Mathf.Max(1f, MaxBend);
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            for (int i = 1; i < p.Length; i++)
            {
                Vector3 reference = i == 1
                    ? frame.TransformDirection(restPoint[k][1] - restPoint[k][0])
                    : p[i - 1] - p[i - 2];
                float limit = i == 1 ? maxBend * FirstBend : maxBend;
                Vector3 dir = p[i] - p[i - 1];
                if (dir.sqrMagnitude < 1e-10f) dir = reference;
                float angle = Vector3.Angle(reference, dir);
                if (angle > limit && reference.sqrMagnitude > 1e-10f)
                    dir = Vector3.Slerp(reference.normalized, dir.normalized, limit / angle);
                p[i] = p[i - 1] + dir.normalized * length[k][i - 1];
                if (CollideAt(k, i, ref p[i])) contact[k][i] = true;
            }
        }
    }

    void SeparateChains()
    {
        if (bones.Length != 2) return;
        var a = point[0];
        var b = point[1];
        int n = Mathf.Min(a.Length, b.Length);
        for (int i = 1; i < n; i++)
        {
            Vector3 d = a[i] - b[i];
            float m = d.magnitude;
            if (m >= ChainGap) continue;
            Vector3 dir = m > 1e-5f ? d / m : frame.right;
            Vector3 push = dir * ((ChainGap - m) * 0.5f);
            a[i] += push;
            b[i] -= push;
        }
    }

    /// <summary>Aims every bone from its point to the next (from the rest pose, so no twist builds up).</summary>
    /// <summary>A point within FlattenHeight above a surface (the collision callback asked about a point that far lower).</summary>
    bool NearSurface(Vector3 p)
    {
        if (Collide == null) return false;
        Vector3 below = p + Vector3.down * FlattenHeight;
        return Collide(ref below);
    }

    /// <summary>A bone whose lower end is this close above a surface turns to lie flat, metres (a leg loop is ~18 cm across).</summary>
    const float FlattenHeight = 0.08f;

    void Apply(float dt)
    {
        float ease = Mathf.Clamp01(FlattenRate * Mathf.Max(0f, dt));
        for (int k = 0; k < bones.Length; k++)
        {
            var chain = bones[k];
            var p = point[k];
            for (int i = 0; i < chain.Length; i++)
            {
                var bone = chain[i];
                bone.localRotation = restLocalRotation[k][i];
                Vector3 now = bone.TransformDirection(aimLocal[k][i]);
                Vector3 want = p[i + 1] - bone.position;
                if (want.sqrMagnitude < 1e-10f) continue;
                bone.rotation = Quaternion.FromToRotation(now, want) * bone.rotation;
                // On a surface: turned about its axis so its webbing lies flat (eased, so it never snaps).
                float target = contact[k][i] || contact[k][i + 1] || NearSurface(p[i + 1]) ? 1f : 0f;
                flatten[k][i] = Mathf.MoveTowards(flatten[k][i], target, ease);
                if (flatten[k][i] <= 0f || flatNormal[k][i] == Vector3.zero) continue;
                Vector3 axis = want.normalized;
                Vector3 up = Vector3.up - axis * axis.y;
                if (up.sqrMagnitude < 0.04f) continue;   // the bone near vertical: no flat to lie in
                Vector3 normal = bone.TransformDirection(flatNormal[k][i]);
                normal -= axis * Vector3.Dot(normal, axis);
                if (normal.sqrMagnitude < 1e-8f) continue;
                if (Vector3.Dot(normal, up) < 0f) normal = -normal;
                float turn = Vector3.SignedAngle(normal, up, axis);
                bone.rotation = Quaternion.AngleAxis(turn * flatten[k][i], axis) * bone.rotation;
            }
            // How far each bone's webbing reaches below its two points, for the next step's collisions; eased (ReachRate),
            // so a point is not pushed up and let down frame to frame as its bones turn.
            var reach = reachTarget[k];
            for (int i = 0; i <= chain.Length; i++) reach[i] = 0f;
            for (int i = 0; i < chain.Length; i++)
            {
                var hull = webHull[k][i];
                if (hull.Length == 0) continue;
                var bone = chain[i];
                float lowest = float.PositiveInfinity;
                for (int c = 0; c < hull.Length; c++) lowest = Mathf.Min(lowest, bone.TransformPoint(hull[c]).y);
                float below = Mathf.Clamp(Mathf.Min(p[i].y, p[i + 1].y) - lowest, 0f, MaxReachBelow);
                reach[i] = Mathf.Max(reach[i], below);
                reach[i + 1] = Mathf.Max(reach[i + 1], below);
            }
            for (int i = 0; i <= chain.Length; i++)
                reachBelow[k][i] = dt <= 0f ? reach[i] : Mathf.MoveTowards(reachBelow[k][i], reach[i], ReachRate * dt);
        }
    }

    /// <summary>
    /// Plans the shape the straps are laid in when the harness is put back (user feedback 2026-12-19: left to fall
    /// they hung over the pallets' edge in the way): each chain runs out flat from the back pad the way it hangs, then
    /// folds back over itself in layers (LayerStep apart, a half turn at each end) until its length is used up, so the
    /// whole strap lies in a short flat bundle beside the pad. framePosition and frameRotation are the frame's final pose
    /// (the harness lying where it is put); surfaceY is the height the lowest layer rests at (the surface plus the strap
    /// radius); room is how far the surface reaches from the pad along the run, metres (the fold run shrinks to fit).
    /// The plan is kept in the frame's space, so it moves with the harness while the film lays it down.
    /// </summary>
    public void PlanLaid(Vector3 framePosition, Quaternion frameRotation, float surfaceY, float room)
    {
        Vector3 along = LaidDirection(frameRotation);
        for (int k = 0; k < bones.Length; k++)
        {
            var rp = restPoint[k];
            int n = rp.Length;
            for (int i = 0; i < n; i++) layFrom[k][i] = point[k][i];
            // Where the chain starts once the harness lies there; both chains run the same way, side by side.
            Vector3 start = framePosition + frameRotation * rp[0];
            float run = Mathf.Clamp(room, MinFoldRun, FoldRun);
            float turn = LayerStep * 0.5f;
            float leg = run + Mathf.PI * turn;
            Vector3 origin = new Vector3(start.x, surfaceY, start.z);
            float s = 0f;
            Quaternion toLocal = Quaternion.Inverse(frameRotation);
            laidLocal[k][0] = rp[0];
            for (int i = 1; i < n; i++)
            {
                s += length[k][i - 1];
                int layer = Mathf.FloorToInt(s / leg);
                float u = s - layer * leg;
                bool outward = (layer & 1) == 0;
                float y = surfaceY + layer * LayerStep;
                Vector3 w;
                if (u <= run)
                    w = origin + along * (outward ? u : run - u);
                else
                {
                    // The half turn up onto the next layer, at the far end (outward) or back at the pad.
                    float a = (u - run) / turn;
                    float x = (outward ? run : 0f) + (outward ? 1f : -1f) * Mathf.Sin(a) * turn;
                    w = origin + along * x;
                    y += turn - Mathf.Cos(a) * turn;
                }
                w.y = y;
                laidLocal[k][i] = toLocal * (w - framePosition);
            }
        }
    }

    /// <summary>
    /// The flat direction the straps run out in when the frame has frameRotation: the way they hang from the back pad
    /// (both chains averaged), laid flat. Away from the pad, so the folded straps lie beside it, not under it.
    /// </summary>
    public Vector3 LaidDirection(Quaternion frameRotation)
    {
        Vector3 along = Vector3.zero;
        for (int k = 0; k < bones.Length; k++)
        {
            var rp = restPoint[k];
            along += frameRotation * (rp[rp.Length - 1] - rp[0]);
        }
        along.y = 0f;
        if (along.sqrMagnitude < 1e-8f) along = frameRotation * Vector3.forward;
        along.y = 0f;
        return along.sqrMagnitude > 1e-8f ? along.normalized : Vector3.forward;
    }

    /// <summary>Where chain k starts once the frame lies at framePosition and frameRotation (its pad end).</summary>
    public Vector3 LaidStart(int chain, Vector3 framePosition, Quaternion frameRotation) =>
        framePosition + frameRotation * restPoint[chain][0];

    /// <summary>
    /// Poses the straps between where they were when <see cref="PlanLaid"/> ran (blend 0) and the folded shape (blend 1),
    /// kinematically: no gravity, no swing, the bones lying flat. The shape follows the frame as it moves.
    /// </summary>
    public void Lay(float blend)
    {
        float t = Mathf.Clamp01(blend);
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            p[0] = bones[k][0].position;
            for (int i = 1; i < p.Length; i++)
            {
                p[i] = Vector3.Lerp(layFrom[k][i], frame.TransformPoint(laidLocal[k][i]), t);
                // On its way a strap that hung beside the stack is lifted over its edge, not drawn through it.
                if (t < 1f) Collide?.Invoke(ref p[i]);
                previous[k][i] = p[i];
                contact[k][i] = true;
            }
            for (int i = 0; i < flatten[k].Length; i++) flatten[k][i] = Mathf.Max(flatten[k][i], t);
        }
        accumulator = 0f;
        Apply(0f);
    }

    /// <summary>The planned folded shape, point by point, in the world (tests and probes).</summary>
    public Vector3 LaidPoint(int chain, int index) => frame.TransformPoint(laidLocal[chain][index]);

    /// <summary>
    /// The harness was moved as a whole (a snap of the hand's turn, the film laying it down): the straps go with it as
    /// they hang, their own swing kept, so the move does not fling them. fromPosition and fromRotation are the frame's
    /// pose before the move; translate false carries the turn only (about the frame's position), for a fall, where
    /// gravity already moves the points with the body. Points lying on a surface stay (friction), unless all (the
    /// harness picked up as a whole).
    /// </summary>
    public void Carry(Vector3 fromPosition, Quaternion fromRotation, bool translate = true, bool all = false)
    {
        Quaternion turn = frame.rotation * Quaternion.Inverse(fromRotation);
        Vector3 pivot = translate ? fromPosition : frame.position;
        Vector3 to = frame.position;
        for (int k = 0; k < bones.Length; k++)
        {
            var p = point[k];
            var q = previous[k];
            // The top point too (it is put back on Root at the next step anyway), so that step's top move (SpeedLimitRelative)
            // is the hand's own motion, not the carry.
            p[0] = to + turn * (p[0] - pivot);
            q[0] = to + turn * (q[0] - pivot);
            for (int i = 1; i < p.Length; i++)
            {
                // Webbing lying on a surface stays where it lies (friction); the rest is carried.
                if (contact[k][i] && !all) continue;
                p[i] = to + turn * (p[i] - pivot);
                q[i] = to + turn * (q[i] - pivot);
            }
        }
    }

    /// <summary>A chain's point in the world (0 = top, on Root; the last = the tip of the last bone).</summary>
    public Vector3 Point(int chain, int index) => point[chain][index];
    public int PointCount(int chain) => point[chain].Length;

    /// <summary>Where a chain's point would hang at rest, in the world (the shape the pull keeps).</summary>
    public Vector3 RestPoint(int chain, int index) => frame.TransformPoint(restPoint[chain][index]);

    /// <summary>The fastest point's speed over the last step, m/s.</summary>
    public float MaxSpeed
    {
        get
        {
            float max = 0f;
            for (int k = 0; k < bones.Length; k++)
                for (int i = 1; i < point[k].Length; i++) max = Mathf.Max(max, (point[k][i] - previous[k][i]).magnitude / Step);
            return max;
        }
    }

    /// <summary>The lowest point of any strap, world y.</summary>
    public float Lowest
    {
        get
        {
            float min = float.PositiveInfinity;
            for (int k = 0; k < bones.Length; k++)
                for (int i = 0; i < point[k].Length; i++) min = Mathf.Min(min, point[k][i].y);
            return min;
        }
    }
}
