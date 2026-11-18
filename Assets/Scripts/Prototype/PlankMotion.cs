using UnityEngine;

/// <summary>
/// The plank's own motion (DESIGN 13.3, 13.4): dip, gust drift, slip, growing sway and rock, jolt, kick, and the slow
/// tip of fall variant C. The plank never falls: at `kick` it snaps sideways and holds (user decision 2026-12-07). Moves the plank object only; the rig, the horizon and the feet stay put (12.8).
/// Sideways is the plank's local x, down is world down, rock turns about the plank's long axis.
/// The plank bends rather than moving whole (user feedback 2026-12-10: sinking and rocking as one rigid piece pushed
/// its ends into the concrete): side, down and rock are applied to the mesh vertices over the gap, most under the
/// trainee (<see cref="BendWeight"/>), and fade to nothing at the slab edges, so the ends stay lying on the slabs. The
/// transform stays at rest. The mesh is cut into strips along its length for this (SiteLook.BoxMesh zSegments).
/// Driven by <see cref="Step"/>; Update calls it with the frame time, tests call it directly.
/// </summary>
public class PlankMotion : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [Tooltip("The trainee's head: the plank bends most under it.")]
    [SerializeField] Transform load;

    Vector3 restPosition;
    Quaternion restRotation;
    bool initialized;
    float clock;

    // Dip: eased from the old depth to a new one.
    float dipFrom, dipTo, dipStart = -1f;
    // Drift (gust): out and back.
    float driftStart = -1f;
    // Slip: jump, then settle to a small residual offset.
    float slipStart = -1f;
    // Sway: from swayStart, growing until swayFullAt; phase integrated so the rate can change smoothly.
    float swayStart = -1f, swayFullAt;
    float swayPhase;
    // Jolt: a fast lurch that stays.
    float joltStart = -1f;
    // Kick: a last hard snap that throws the trainee off; tip: variant C.
    float kickStart = -1f;
    float tipStart = -1f;

    public PrototypeSettings Settings { get => settings; set => settings = value; }

    /// <summary>Current sideways offset, metres (plank local x).</summary>
    public float Side { get; private set; }
    /// <summary>Current downward offset, metres.</summary>
    public float Down { get; private set; }
    /// <summary>Current rock about the long axis, degrees.</summary>
    public float Rock { get; private set; }
    public bool Kicked => kickStart >= 0f;

    public Transform Load { get => load; set => load = value; }

    // The bending mesh: an own copy of the plank's mesh, its rest vertices, and the rest bounds.
    Mesh bent;
    Vector3[] restVertices, bentVertices;
    Bounds restBounds = new Bounds(Vector3.zero, Vector3.one);
    /// <summary>The plank's own box at rest, mesh units (the bent mesh's bounds are widened for culling).</summary>
    public Bounds RestBounds { get { Init(); return restBounds; } }

    void Awake() => Init();

    void Init()
    {
        if (initialized) return;
        initialized = true;
        restPosition = transform.position;
        restRotation = transform.rotation;
        var filter = GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
        {
            restBounds = filter.sharedMesh.bounds;
            if (filter.sharedMesh.isReadable)
            {
                bent = Instantiate(filter.sharedMesh);
                bent.name = filter.sharedMesh.name + "_Bent";
                bent.MarkDynamic();
                filter.sharedMesh = bent;
                restVertices = bent.vertices;
                bentVertices = new Vector3[restVertices.Length];
            }
        }
    }

    /// <summary>Half the gap between the slab edges, metres: the free span the plank bends over.</summary>
    float HalfSpan => settings != null ? settings.gapWidth / 2f : 1.5f;

    /// <summary>Where the load is along the plank, metres from its centre (local z).</summary>
    float LoadZ()
    {
        if (load == null) return 0f;
        return transform.InverseTransformPoint(load.position).z * Mathf.Abs(transform.lossyScale.z);
    }

    /// <summary>
    /// How much of the plank's motion reaches the point z metres from its centre along its length, for a load at
    /// loadZ, over a free span of +-halfSpan: 1 under the load, easing (quarter sine) to 0 at both slab edges, 0 on
    /// the slabs. Public for tests.
    /// </summary>
    public static float BendWeight(float z, float loadZ, float halfSpan)
    {
        if (halfSpan <= 0f || Mathf.Abs(z) >= halfSpan) return 0f;
        float l = Mathf.Clamp(loadZ, -halfSpan + 0.25f, halfSpan - 0.25f);
        float u = z <= l ? (z + halfSpan) / (l + halfSpan) : (halfSpan - z) / (halfSpan - l);
        return Mathf.Sin(0.5f * Mathf.PI * Mathf.Clamp01(u));
    }

    /// <summary>A point of the plank at rest (local, mesh units) moved by the current side, down and rock.</summary>
    Vector3 Bend(Vector3 local, float loadZ)
    {
        Vector3 scale = transform.lossyScale;
        float sx = Mathf.Max(1e-4f, Mathf.Abs(scale.x)), sy = Mathf.Max(1e-4f, Mathf.Abs(scale.y)), sz = Mathf.Abs(scale.z);
        float w = BendWeight(local.z * sz, loadZ, HalfSpan);
        if (w <= 0f) return local;
        // Turn about the long axis through the plank's centre, in metres, then shift and sink.
        float x = local.x * sx, y = (local.y - restBounds.center.y) * sy;
        float a = Rock * w * Mathf.Deg2Rad;
        float c = Mathf.Cos(a), sn = Mathf.Sin(a);
        float xr = x * c - y * sn, yr = x * sn + y * c;
        xr += Side * w;
        yr -= Down * w;
        return new Vector3(xr / sx, yr / sy + restBounds.center.y, local.z);
    }

    /// <summary>
    /// World height of the plank's top face over world point p (its rest footprint, the bend included); the rest top
    /// where the plank does not bend. For the boots (FeetStandIn).
    /// </summary>
    public float TopAt(Vector3 p)
    {
        Init();
        Vector3 local = transform.InverseTransformPoint(p);
        // The top at this point: a bent point's sideways shift is undone first, so the boots read the top under them.
        float sz = Mathf.Abs(transform.lossyScale.z), sx = Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));
        float w = BendWeight(local.z * sz, LoadZ(), HalfSpan);
        local.x -= Side * w / sx;
        var top = Bend(new Vector3(local.x, restBounds.max.y, local.z), LoadZ());
        return transform.TransformPoint(top).y;
    }

    void ApplyBend()
    {
        if (bent == null) return;
        float loadZ = LoadZ();
        for (int i = 0; i < restVertices.Length; i++) bentVertices[i] = Bend(restVertices[i], loadZ);
        bent.vertices = bentVertices;
        bent.RecalculateNormals();
        // Bounds kept wide enough for the whole motion, so culling never drops it.
        var b = restBounds;
        b.Expand(new Vector3(0.6f, 0.6f, 0f));
        bent.bounds = b;
    }

    /// <summary>Back to rest, all events cleared. Call while the view is black.</summary>
    public void ResetPlank()
    {
        Init();
        clock = 0f;
        dipFrom = dipTo = 0f;
        dipStart = driftStart = slipStart = swayStart = joltStart = kickStart = tipStart = -1f;
        swayPhase = 0f;
        Side = Down = Rock = 0f;
        gameObject.SetActive(true);
        transform.SetPositionAndRotation(restPosition, restRotation);
        ApplyBend();
    }

    /// <summary>Sinks to the given depth under the trainee (`step_on` 1.5 cm, `one_more` 3 cm).</summary>
    public void Dip(float depth)
    {
        dipFrom = DipNow();
        dipTo = depth;
        dipStart = clock;
    }

    public void Drift() => driftStart = clock;
    public void Slip() => slipStart = clock;

    /// <summary>Starts the sway; it grows to full over `duration` seconds (from `sway` to `jolt`).</summary>
    public void StartSway(float duration)
    {
        swayStart = clock;
        swayFullAt = clock + Mathf.Max(0.01f, duration);
    }

    public void Jolt() => joltStart = clock;
    public void Kick() => kickStart = clock;
    public void Tip() => tipStart = clock;

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        Init();
        clock += dt;
        var s = settings;

        float side = 0f;
        float down = DipNow();
        float rock = 0f;

        if (driftStart >= 0f)
        {
            float u = (clock - driftStart) / s.driftTime;
            if (u < 1f) side += s.driftAmount * Mathf.Sin(Mathf.PI * u);
        }

        if (slipStart >= 0f)
        {
            float t = clock - slipStart;
            if (t < s.slipTime) side += s.slipAmount * Smooth(t / s.slipTime);
            else side += Mathf.Lerp(s.slipAmount, s.slipResidual, Smooth((t - s.slipTime) / s.slipSettle));
        }

        if (swayStart >= 0f)
        {
            float p = Mathf.Clamp01((clock - swayStart) / (swayFullAt - swayStart));
            float rate = Mathf.Lerp(s.swayRateFrom, s.swayRateTo, p);
            swayPhase += 2f * Mathf.PI * rate * dt;
            float amplitude = Mathf.Lerp(s.swaySideFrom, s.swaySideTo, p);
            float rockAmplitude = Mathf.Lerp(s.rockFrom, s.rockTo, p);
            if (joltStart >= 0f)
            {
                // After the lurch the plank holds, groaning: the sway calms to a third.
                float calm = Smooth((clock - joltStart) / 0.6f);
                amplitude *= Mathf.Lerp(1f, 0.35f, calm);
                rockAmplitude *= Mathf.Lerp(1f, 0.35f, calm);
            }
            side += amplitude * Mathf.Sin(swayPhase);
            rock += rockAmplitude * Mathf.Sin(swayPhase + 0.6f);
        }

        if (joltStart >= 0f)
        {
            float u = Smooth((clock - joltStart) / s.joltTime);
            side += s.joltSide * u;
            down += s.joltDown * u;
        }

        if (tipStart >= 0f)
        {
            rock += s.variantCPlankTip * Smooth((clock - tipStart) / s.variantCPlankTipTime);
        }

        if (kickStart >= 0f)
        {
            float u = Smooth((clock - kickStart) / s.kickTime);
            side += s.kickSide * u;
            rock += s.kickRock * u;
        }

        Side = side;
        Down = down;
        Rock = rock;
        ApplyBend();
    }

    float DipNow()
    {
        if (dipStart < 0f) return dipTo;
        return Mathf.Lerp(dipFrom, dipTo, Smooth((clock - dipStart) / settings.dipTime));
    }

    static float Smooth(float u)
    {
        u = Mathf.Clamp01(u);
        return u * u * (3f - 2f * u);
    }
}
