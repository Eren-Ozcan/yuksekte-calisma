using UnityEngine;

/// <summary>
/// The Istanbul seagull (DESIGN 14: must_cross): it stands on the slab edge beside the plank from the start, takes off
/// at its moment and flies across the gap towards the OSB, rising (never down: the building is only 3 storeys), until
/// it is out of sight, then hides. Models (Tools/Blender/scene_props.py): a child "Standing" (folded wings) shows until
/// take-off, a child "Flying" after it; the flying gull's wings "Wing_L" and "Wing_R" (pivots at the shoulders) flap
/// about their local z axis (the body's forward axis) from their rest pose. Without those children the placeholder
/// "Model" with "WingLeft"/"WingRight" is posed the same way, its wings folded while standing.
/// </summary>
public class Seagull : MonoBehaviour
{
    [Tooltip("Flight path, world: take-off spot is where the bird stands; it climbs through the control point to the end.")]
    [SerializeField] Vector3 control = new Vector3(-2f, 2.5f, 12f);
    [SerializeField] Vector3 end = new Vector3(-12f, 16f, 95f);
    [Tooltip("Seconds from take-off to out of sight.")]
    [SerializeField] float flightTime = 7f;
    [Tooltip("Wing beats per second, and the beat's angle, degrees.")]
    [SerializeField] float flapRate = 3.2f;
    [SerializeField] float flapAngle = 40f;
    [Tooltip("Wings while standing: folded down against the body, degrees (positive is down on both sides).")]
    [SerializeField] float foldedAngle = 75f;

    Vector3 perch;
    Quaternion perchRotation;
    Transform wingLeft, wingRight;
    Quaternion wingLeftRest = Quaternion.identity, wingRightRest = Quaternion.identity;
    float wingLeftSpan = -1f, wingRightSpan = 1f;
    GameObject standingModel, flyingModel;
    float flightClock = -1f;
    bool initialised;

    public bool Flying => flightClock >= 0f && gameObject.activeSelf;
    /// <summary>0 standing, 1 out of sight.</summary>
    public float Progress => flightClock < 0f ? 0f : Mathf.Clamp01(flightClock / flightTime);
    public Vector3 Perch { get { Init(); return perch; } }
    public Vector3 End => end;

    void Awake() => Init();

    void Init()
    {
        if (initialised) return;
        initialised = true;
        perch = transform.position;
        perchRotation = transform.rotation;
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "WingLeft" || t.name == "Wing_L") wingLeft = t;
            else if (t.name == "WingRight" || t.name == "Wing_R") wingRight = t;
            else if (t.name == "Standing" && t.parent == transform) standingModel = t.gameObject;
            else if (t.name == "Flying" && t.parent == transform) flyingModel = t.gameObject;
        }
        // The Blender wings have their own rest pose (spread); the placeholder's rest is level.
        if (flyingModel != null)
        {
            if (wingLeft != null) wingLeftRest = wingLeft.localRotation;
            if (wingRight != null) wingRightRest = wingRight.localRotation;
        }
        wingLeftSpan = SpanSide(wingLeft, -1f);
        wingRightSpan = SpanSide(wingRight, 1f);
        Pose(0f, false);
    }

    /// <summary>Standing on the edge again, visible (Idle).</summary>
    public void ResetBird()
    {
        Init();
        flightClock = -1f;
        gameObject.SetActive(true);
        transform.SetPositionAndRotation(perch, perchRotation);
        Pose(0f, false);
    }

    public void TakeOff()
    {
        Init();
        if (flightClock >= 0f) return;
        flightClock = 0f;
    }

    /// <summary>Position on the flight, u 0..1: a quadratic curve that only climbs (public for tests).</summary>
    public Vector3 PathAt(float u)
    {
        Init();
        u = Mathf.Clamp01(u);
        // Ease in: a heavy bird gets going slowly, then flies at a steady pace.
        float s = u < 0.25f ? u * u / 0.5f : u - 0.125f;
        s /= 0.875f;
        Vector3 a = Vector3.Lerp(perch, control, s), b = Vector3.Lerp(control, end, s);
        return Vector3.Lerp(a, b, s);
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        Init();
        if (flightClock < 0f) return;
        flightClock += dt;
        float u = flightClock / flightTime;
        if (u >= 1f)
        {
            gameObject.SetActive(false);
            return;
        }
        Vector3 here = PathAt(u), ahead = PathAt(Mathf.Min(1f, u + 0.02f));
        Vector3 dir = ahead - here;
        dir.y *= 0.5f;   // keep the body near level while climbing
        if (dir.sqrMagnitude > 1e-8f) transform.SetPositionAndRotation(here, Quaternion.LookRotation(dir.normalized, Vector3.up));
        Pose(flightClock, true);
    }

    void Pose(float t, bool flying)
    {
        if (flyingModel != null)
        {
            // Two models: the standing gull until take-off, then the flying one.
            if (standingModel != null) standingModel.SetActive(!flying);
            flyingModel.SetActive(flying);
            if (!flying) return;
        }
        // Positive is down on both sides: about +z, a wing reaching out along -x goes down with a positive angle.
        float angle = flying ? Mathf.Sin(t * flapRate * 2f * Mathf.PI) * flapAngle : foldedAngle;
        if (wingLeft != null) wingLeft.localRotation = wingLeftRest * Quaternion.Euler(0f, 0f, -wingLeftSpan * angle);
        if (wingRight != null) wingRight.localRotation = wingRightRest * Quaternion.Euler(0f, 0f, -wingRightSpan * angle);
    }

    /// <summary>Which way along its own x a wing reaches from the shoulder (-1 or +1), from its mesh bounds.</summary>
    static float SpanSide(Transform wing, float fallback)
    {
        if (wing == null) return fallback;
        foreach (var filter in wing.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            Vector3 centre = wing.InverseTransformPoint(filter.transform.TransformPoint(filter.sharedMesh.bounds.center));
            if (Mathf.Abs(centre.x) > 1e-4f) return Mathf.Sign(centre.x);
        }
        return fallback;
    }

    /// <summary>The flying model is showing (after take-off); for checks.</summary>
    public bool ShowsFlyingModel => flyingModel != null && flyingModel.activeSelf;
}
