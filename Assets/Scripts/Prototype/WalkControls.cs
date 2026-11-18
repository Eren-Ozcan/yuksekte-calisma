using System;
using UnityEngine;

/// <summary>The transparent walls of walk mode, one per side of the walkable area (build contract slice 2, B3).</summary>
public enum WallId
{
    /// <summary>Across the plank or slab at the forward limit.</summary>
    Front,
    /// <summary>Across at the backward limit.</summary>
    Back,
    /// <summary>Along the slab's sides (|d| = 0.75), from the backward limit to where the plank part starts.</summary>
    SlabLeft,
    SlabRight,
    /// <summary>Along the plank's sides (|d| = 0.35), from s = 0.15 to the forward limit.</summary>
    PlankLeft,
    PlankRight,
    /// <summary>Across at s = 0.15 between the slab's and the plank's sideways limits (the corner where the area narrows).</summary>
    StepLeft,
    StepRight,
}

/// <summary>
/// Walk mode's unlocked range, in the plank frame (DESIGN 11.5: s along the plank from the slab edge, d sideways from
/// the plank's rest line), with the changes of build contract slice 2, B2. The area is two rectangles: the slab part,
/// |d| &lt;= sideSlab up to s = narrowFrom, and the plank part, |d| &lt;= sidePlank beyond; both between backward and
/// forward.
/// </summary>
[Serializable]
public struct WalkLimits
{
    public float forward, backward, sideSlab, sidePlank, narrowFrom;

    /// <summary>The sideways limit at this s.</summary>
    public float SideAt(float s) => s > narrowFrom ? sidePlank : sideSlab;

    /// <summary>The head at (s, d) is inside every limit.</summary>
    public bool Inside(float s, float d) => s <= forward && s >= backward && Mathf.Abs(d) <= SideAt(s);

    /// <summary>
    /// The limits for a moment of the run (B2): forward 0.1 from the start, 1.0 from the `step_on` cue, 2.0 from the
    /// `one_more` cue; backward -1.5, and 0.6 once `one_more` is done; sideways 0.75 on the slab, 0.35 once s > 0.15.
    /// </summary>
    public static WalkLimits For(PrototypeSettings settings, bool stepOnReached, bool oneMoreReached, bool oneMoreDone)
    {
        return new WalkLimits
        {
            forward = oneMoreReached ? settings.walkForwardOneMore : stepOnReached ? settings.walkForwardStepOn : settings.walkForwardStart,
            backward = oneMoreDone ? settings.walkBackwardAfterOneMore : settings.walkBackward,
            sideSlab = settings.walkSideSlab,
            sidePlank = settings.walkSidePlank,
            narrowFrom = settings.walkNarrowFrom,
        };
    }

    /// <summary>
    /// The thumbstick's move of the head from (s, d) to (s, d), x = s, y = d, clamped so that it never goes past a
    /// limit and never makes a limit already passed (by real walking) worse: a head outside can always be brought back
    /// in, and is never pushed. With the head beside the plank part (|d| beyond its sideways limit) the move stops at
    /// s = narrowFrom instead of entering the plank part.
    /// </summary>
    public Vector2 ClampMove(Vector2 from, Vector2 to)
    {
        float toS = Mathf.Min(to.x, Mathf.Max(from.x, forward));
        toS = Mathf.Max(toS, Mathf.Min(from.x, backward));
        float toD = ClampSide(from.y, to.y, SideAt(toS));
        if (Mathf.Abs(toD) > SideAt(toS) + 1e-5f && SideAt(toS) < SideAt(from.x))
        {
            // Into the narrow part with the head beside it: stop at its start, on the slab's side.
            toS = narrowFrom;
            toD = ClampSide(from.y, to.y, SideAt(toS));
        }
        return new Vector2(toS, toD);
    }

    static float ClampSide(float fromD, float toD, float side)
    {
        float most = Mathf.Max(Mathf.Abs(fromD), side);
        return Mathf.Clamp(toD, -most, most);
    }

    /// <summary>
    /// Where a wall stands for these limits, in the plank frame: from a to b (x = s, y = d), with the unit normal
    /// pointing into the walkable area. False when that wall does not exist for these limits.
    /// </summary>
    public bool Wall(WallId id, out Vector2 a, out Vector2 b, out Vector2 inward)
    {
        float f = forward, back = backward, n = narrowFrom, ws = sideSlab, wp = sidePlank;
        a = b = inward = Vector2.zero;
        switch (id)
        {
            case WallId.Front:
                a = new Vector2(f, -SideAt(f)); b = new Vector2(f, SideAt(f)); inward = new Vector2(-1f, 0f);
                return true;
            case WallId.Back:
                a = new Vector2(back, -SideAt(back)); b = new Vector2(back, SideAt(back)); inward = new Vector2(1f, 0f);
                return true;
            case WallId.SlabLeft:
            case WallId.SlabRight:
            {
                float end = Mathf.Min(f, n);
                if (back >= end) return false;
                float side = id == WallId.SlabLeft ? -ws : ws;
                a = new Vector2(back, side); b = new Vector2(end, side); inward = new Vector2(0f, id == WallId.SlabLeft ? 1f : -1f);
                return true;
            }
            case WallId.PlankLeft:
            case WallId.PlankRight:
            {
                float start = Mathf.Max(back, n);
                if (f <= start) return false;
                float side = id == WallId.PlankLeft ? -wp : wp;
                a = new Vector2(start, side); b = new Vector2(f, side); inward = new Vector2(0f, id == WallId.PlankLeft ? 1f : -1f);
                return true;
            }
            case WallId.StepLeft:
            case WallId.StepRight:
            {
                if (!(back < n && n < f) || wp >= ws) return false;
                float sign = id == WallId.StepLeft ? -1f : 1f;
                a = new Vector2(n, sign * wp); b = new Vector2(n, sign * ws); inward = new Vector2(-1f, 0f);
                return true;
            }
        }
        return false;
    }

    public bool Equals(WalkLimits o) =>
        forward == o.forward && backward == o.backward && sideSlab == o.sideSlab && sidePlank == o.sidePlank && narrowFrom == o.narrowFrom;
}

/// <summary>
/// Walk mode (build contract slice 2, part B; DESIGN 11.5 with the user's changes of 2026-12-13). Under VoiceWaits the
/// trainee walks for real (head tracking, 1:1, nothing to do here) and by thumbstick:
/// - left stick: walks the head along its own level forward and right, up to 0.6 m/s on the slab and 0.35 m/s once
///   s > 0, dead zone 0.2, reaching speed and stopping within <c>walkEase</c> (0.15 s); the comfort vignette narrows
///   while it moves the trainee;
/// - right stick: snap turn of 30 degrees on a flick past 0.7, again only after the stick came back under 0.3; with
///   <c>smoothTurn</c> 60 degrees per second. The rig turns about the head (<see cref="RigPlacement.TurnAboutHead"/>).
/// The stick never takes the head past an active limit (<see cref="WalkLimits"/>); real walking can, and then only the
/// wall there shows: a light, semi-transparent wall from the slab up to 2.5 m at each active limit, invisible beyond
/// wallShowDistance (0.25 m), about 50 % at the wall and 80 % past it. No dim, no text, nothing else happens.
///
/// Active only while the run is Running under walk mode and not paused (a hold of the voice included); from the kick
/// on, in the bedroom and in Idle the sticks do nothing and the walls are hidden. The offsets themselves live in
/// <see cref="RigPlacement"/> and are cleared there at every re-placement, in the black.
///
/// Input: OVRInput on Touch controllers when an OVRManager is there; <see cref="MoveOverride"/> and
/// <see cref="TurnOverride"/> replace it (desktop preview keys, tests). Tests can also call Step(dt, move, turn)
/// with the stick values.
/// </summary>
public class WalkControls : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [SerializeField] FilmDirector director;
    [SerializeField] RigPlacement placement;

    [Header("Walls (made at first use when missing)")]
    [Tooltip("One renderer per WallId, in its order.")]
    [SerializeField] MeshRenderer[] walls = new MeshRenderer[0];
    [Tooltip("Transparent unlit, two-sided; its base colour is the walls' tint, its texture a faint grid.")]
    [SerializeField] Material wallMaterial;
    [Tooltip("Size of one grid cell of the wall texture, metres.")]
    [SerializeField] float wallCell = 0.25f;

    // Touch controllers only, as TrainerControls.
    const OVRInput.Controller Touch = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;
    const int WallCount = 8;

    Vector3 velocity;
    bool snapArmed = true;
    bool stickMoving;
    bool backLatched;
    bool laidOut;
    WalkLimits laidOutFor;
    readonly float[] opacity = new float[WallCount];
    readonly Mesh[] wallMeshes = new Mesh[WallCount];
    MaterialPropertyBlock block;
    Color wallTint = Color.white;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public PrototypeSettings Settings
    {
        get => settings != null ? settings : director != null ? director.Settings : null;
        set => settings = value;
    }
    public FilmDirector Director { get => director; set => director = value; }
    public RigPlacement Placement { get => placement; set => placement = value; }

    /// <summary>Test and desktop hooks: when set, they replace the left (walk) and right (turn) thumbsticks.</summary>
    public Func<Vector2> MoveOverride { get; set; }
    public Func<Vector2> TurnOverride { get; set; }

    /// <summary>The sticks move the trainee now: a walk-mode run, Running, not paused.</summary>
    public bool Active
    {
        get
        {
            return director != null && placement != null && Settings != null && director.WalkMode
                   && director.Current == FilmDirector.Phase.Running && !director.Paused;
        }
    }

    /// <summary>The stick walk's current velocity, world m/s (horizontal).</summary>
    public Vector3 Velocity => velocity;
    /// <summary>The stick is moving the trainee (walking or turning smoothly): the comfort vignette is narrowed.</summary>
    public bool StickMoving => stickMoving;
    /// <summary>The right stick has come back under the re-arm threshold since the last snap turn.</summary>
    public bool SnapArmed => snapArmed;

    /// <summary>The limits active now (from the run's clock and the `one_more` action).</summary>
    public WalkLimits Limits => WalkLimits.For(Settings, Reached("step_on"), Reached("one_more"), backLatched);

    /// <summary>A wall's opacity now, 0 (hidden) to about 0.8.</summary>
    public float Opacity(WallId id) => opacity[(int)id];
    /// <summary>The renderer of a wall (null before the walls are made).</summary>
    public MeshRenderer Wall(WallId id) => walls != null && (int)id < walls.Length ? walls[(int)id] : null;

    void Update() => Step(Time.deltaTime);

    /// <summary>One frame with the sticks read from the controllers or the overrides.</summary>
    public void Step(float dt)
    {
        Vector2 move = MoveOverride != null ? MoveOverride() : Vector2.zero;
        Vector2 turn = TurnOverride != null ? TurnOverride() : Vector2.zero;
        if (OVRManager.instance != null)
        {
            if (MoveOverride == null) move = OVRInput.Get(OVRInput.RawAxis2D.LThumbstick, Touch);
            if (TurnOverride == null) turn = OVRInput.Get(OVRInput.RawAxis2D.RThumbstick, Touch);
        }
        Step(dt, move, turn);
    }

    /// <summary>One frame with the given stick values (x right, y forward; -1 to 1). Public for tests.</summary>
    public void Step(float dt, Vector2 move, Vector2 turn)
    {
        var cfg = Settings;
        if (cfg != null && Mathf.Abs(turn.x) < cfg.snapTurnRearm) snapArmed = true;
        if (director != null && director.Current == FilmDirector.Phase.Idle) backLatched = false;
        if (!Active)
        {
            velocity = Vector3.zero;
            SetStickMoving(false);
            HideWalls();
            return;
        }
        UpdateBackLatch(cfg);
        bool turning = Turning(cfg, dt, turn.x);
        bool walking = Walking(cfg, dt, move);
        SetStickMoving(turning || walking);
        UpdateWalls(cfg);
    }

    bool Reached(string cue)
    {
        var timeline = director != null ? director.Timeline : null;
        if (timeline == null || !timeline.Running) return false;
        float at = timeline.TimeOf(cue);
        return !float.IsNaN(at) && timeline.Time >= at - 1e-4f;
    }

    /// <summary>
    /// The backward limit moves to s >= 0.6 once `one_more` is done (B2) and the head has been there since: after a
    /// trainer escape with the trainee still on the slab, the wall would otherwise stand in front of them at 80 %.
    /// </summary>
    void UpdateBackLatch(PrototypeSettings cfg)
    {
        if (backLatched) return;
        var actions = director.Actions;
        var oneMore = actions != null ? actions.Find("one_more") : null;
        bool done = oneMore != null && (oneMore.State == ActionState.Done || oneMore.State == ActionState.Assisted);
        if (done && placement.HeadS >= cfg.walkBackwardAfterOneMore - 1e-4f) backLatched = true;
    }

    float StickAmount(PrototypeSettings cfg, float magnitude)
    {
        float dead = Mathf.Clamp(cfg.stickDeadZone, 0f, 0.95f);
        if (magnitude <= dead) return 0f;
        return Mathf.Clamp01((magnitude - dead) / (1f - dead));
    }

    bool Turning(PrototypeSettings cfg, float dt, float x)
    {
        if (cfg.smoothTurn)
        {
            float amount = StickAmount(cfg, Mathf.Abs(x));
            if (amount <= 0f || dt <= 0f) return false;
            placement.TurnAboutHead(Mathf.Sign(x) * amount * cfg.smoothTurnSpeed * dt);
            return true;
        }
        if (snapArmed && Mathf.Abs(x) >= cfg.snapTurnFlick)
        {
            snapArmed = false;
            placement.TurnAboutHead(Mathf.Sign(x) * cfg.snapTurnAngle);
        }
        return false;
    }

    bool Walking(PrototypeSettings cfg, float dt, Vector2 move)
    {
        var head = placement.Head;
        var spot = placement.StartSpot;
        if (head == null || spot == null || dt <= 0f) return false;
        float headS = placement.HeadS, headD = placement.HeadD;

        // Along the head's own level forward and right: steady when looking down (the body's heading).
        Vector3 forward = FeetStandIn.HeadYawForward(head.forward, head.up);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float magnitude = Mathf.Min(1f, move.magnitude);
        float amount = StickAmount(cfg, magnitude);
        Vector3 direction = amount > 0f ? (forward * move.y + right * move.x).normalized : Vector3.zero;
        float top = headS > 0f ? cfg.walkSpeedPlank : cfg.walkSpeedSlab;
        Vector3 target = direction * amount * top;
        float accel = Mathf.Max(cfg.walkSpeedSlab, cfg.walkSpeedPlank) / Mathf.Clamp(cfg.walkEase, 0.01f, 0.2f);
        velocity = Vector3.MoveTowards(velocity, target, accel * dt);
        if (velocity.sqrMagnitude < 1e-8f) { velocity = Vector3.zero; return false; }

        Vector3 delta = velocity * dt;
        Vector3 along = Flat(spot.forward), across = Flat(spot.right);
        var from = new Vector2(headS, headD);
        var to = from + new Vector2(Vector3.Dot(delta, along), Vector3.Dot(delta, across));
        Vector2 clamped = Limits.ClampMove(from, to);
        Vector3 actual = along * (clamped.x - from.x) + across * (clamped.y - from.y);
        // Against a limit: what the wall stopped does not build up as speed.
        if ((actual - delta).sqrMagnitude > 1e-10f) velocity = actual / dt;
        placement.AddWalk(actual);
        return actual.magnitude / dt > 0.02f;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
    }

    void SetStickMoving(bool value)
    {
        if (value == stickMoving) return;
        stickMoving = value;
        if (placement != null) placement.SetStickMoving(value);
    }

    // ---- Walls ----

    /// <summary>
    /// A wall's opacity for the head's distance to it (B3): 0 beyond showDistance (0.25 m), rising to wallOpacityAt
    /// (0.5) at the wall, and past it (negative distance) to wallOpacityPast (0.8) over wallPastRamp. Public for tests.
    /// </summary>
    public static float WallOpacity(PrototypeSettings cfg, float insideDistance)
    {
        if (insideDistance < 0f)
            return Mathf.Lerp(cfg.wallOpacityAt, cfg.wallOpacityPast, Mathf.Clamp01(-insideDistance / Mathf.Max(1e-4f, cfg.wallPastRamp)));
        if (insideDistance >= cfg.wallShowDistance) return 0f;
        return cfg.wallOpacityAt * (1f - insideDistance / Mathf.Max(1e-4f, cfg.wallShowDistance));
    }

    /// <summary>
    /// A wall's opacity for a head at (s, d) and a wall from a to b with its inward normal: past the wall's line within
    /// its length is past it; beside its ends counts the distance to the nearest end. Public for tests.
    /// </summary>
    public static float WallOpacity(PrototypeSettings cfg, Vector2 headSD, Vector2 a, Vector2 b, Vector2 inward)
    {
        float perp = Vector2.Dot(headSD - a, inward);
        Vector2 ab = b - a;
        float length = ab.magnitude;
        float t = length > 1e-6f ? Vector2.Dot(headSD - a, ab / length) : 0f;
        float beyondEnd = Mathf.Max(0f, Mathf.Max(-t, t - length));
        if (beyondEnd <= 0f) return WallOpacity(cfg, perp);
        float near = Mathf.Sqrt(Mathf.Max(0f, perp) * Mathf.Max(0f, perp) + beyondEnd * beyondEnd);
        return WallOpacity(cfg, near);
    }

    void UpdateWalls(PrototypeSettings cfg)
    {
        EnsureWalls();
        var limits = Limits;
        if (!laidOut || !limits.Equals(laidOutFor)) LayOut(cfg, limits);
        var headSD = new Vector2(placement.HeadS, placement.HeadD);
        for (int i = 0; i < WallCount; i++)
        {
            float value = limits.Wall((WallId)i, out Vector2 a, out Vector2 b, out Vector2 inward)
                ? WallOpacity(cfg, headSD, a, b, inward) : 0f;
            SetOpacity(i, value);
        }
    }

    void HideWalls()
    {
        for (int i = 0; i < WallCount; i++) SetOpacity(i, 0f);
    }

    void SetOpacity(int i, float value)
    {
        opacity[i] = value;
        var r = walls != null && i < walls.Length ? walls[i] : null;
        if (r == null) return;
        bool show = value > 1e-3f;
        if (r.enabled != show) r.enabled = show;
        if (!show) return;
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor(BaseColorId, new Color(wallTint.r, wallTint.g, wallTint.b, value));
        r.SetPropertyBlock(block);
    }

    /// <summary>Builds each wall's quad in the world for these limits (they change only at cues).</summary>
    void LayOut(PrototypeSettings cfg, WalkLimits limits)
    {
        laidOut = true;
        laidOutFor = limits;
        for (int i = 0; i < WallCount; i++)
        {
            var r = walls[i];
            if (r == null) continue;
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null) continue;
            if (wallMeshes[i] == null)
            {
                wallMeshes[i] = new Mesh { name = "WalkWall_" + (WallId)i };
                wallMeshes[i].MarkDynamic();
            }
            var mesh = wallMeshes[i];
            mesh.Clear();
            if (limits.Wall((WallId)i, out Vector2 a, out Vector2 b, out _))
            {
                // World vertices: the wall's object stays at the origin, unrotated.
                r.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Vector3 p0 = placement.PointAt(a.x, a.y), p1 = placement.PointAt(b.x, b.y);
                Vector3 up = Vector3.up * cfg.wallHeight;
                float length = Vector3.Distance(p0, p1) / Mathf.Max(0.01f, wallCell);
                float height = cfg.wallHeight / Mathf.Max(0.01f, wallCell);
                mesh.vertices = new[] { p0, p1, p1 + up, p0 + up };
                mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(length, 0f), new Vector2(length, height), new Vector2(0f, height) };
                mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                mesh.RecalculateBounds();
            }
            filter.sharedMesh = mesh;
        }
    }

    /// <summary>
    /// Makes whatever is missing (a WalkControls added in code, as in tests): eight walls under this object and a plain
    /// transparent material. The scene builder makes them with the grid material.
    /// </summary>
    void EnsureWalls()
    {
        if (walls == null || walls.Length != WallCount)
        {
            var list = new MeshRenderer[WallCount];
            for (int i = 0; i < WallCount && walls != null && i < walls.Length; i++) list[i] = walls[i];
            walls = list;
        }
        for (int i = 0; i < WallCount; i++)
        {
            if (walls[i] != null) continue;
            var go = new GameObject("Wall" + (WallId)i);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            if (wallMaterial == null) wallMaterial = PlainWallMaterial();
            r.sharedMaterial = wallMaterial;
            walls[i] = r;
            laidOut = false;
        }
        if (wallMaterial == null && walls[0] != null) wallMaterial = walls[0].sharedMaterial;
        if (wallMaterial != null && wallMaterial.HasProperty(BaseColorId)) wallTint = wallMaterial.GetColor(BaseColorId);
    }

    static Material PlainWallMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;
        var material = new Material(shader) { name = "WalkWallPlain" };
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_Cull", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetColor(BaseColorId, new Color(1f, 0.93f, 0.7f, 1f));
        return material;
    }

    void OnDestroy()
    {
        foreach (var mesh in wallMeshes)
        {
            if (mesh == null) continue;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
