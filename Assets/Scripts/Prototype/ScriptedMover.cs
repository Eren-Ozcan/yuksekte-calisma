using UnityEngine;

/// <summary>
/// One scripted pass below the plank (DESIGN 13.3): the truck and the pedestrian with the umbrella. Hidden until
/// <see cref="Play"/>, then moves at constant speed in a straight line (from, to) or along a path of points (the
/// truck follows the streets: user feedback 2026-12-10, it drove straight through the rows of flats), and hides again
/// at the end. Optional walk bob
/// for a person. Driven by <see cref="Step"/>; Update calls it with the frame time, tests call it directly.
/// </summary>
public class ScriptedMover : MonoBehaviour
{
    [SerializeField] Vector3 from;
    [SerializeField] Vector3 to;
    [Tooltip("Metres per second.")]
    [SerializeField] float speed = 8f;
    [Tooltip("Up and down per step, metres (0 for vehicles).")]
    [SerializeField] float bob = 0f;
    // Optional legs (pivots at the hip) that swing while walking, in step with the bob.
    [SerializeField] Transform legLeft;
    [SerializeField] Transform legRight;
    [SerializeField] float legSwing = 20f;
    [SerializeField] float stepsPerSecond = 1.8f;
    [Tooltip("Optional path (world points); when set it replaces from and to.")]
    [SerializeField] Vector3[] path;
    [Tooltip("Distance along the path to the point under the plank, metres.")]
    [SerializeField] float markDistance;
    [Tooltip("A vehicle on the streets (the truck): it keeps its distance to the traffic and stops for people, and the " +
             "traffic keeps its distance to it (StreetTraffic).")]
    [SerializeField] bool inTraffic;

    float[] cumulative;

    float travelled = -1f;

    public bool Moving => travelled >= 0f;
    public Vector3 From { get => from; set => from = value; }
    public Vector3 To { get => to; set => to = value; }
    public float Speed { get => speed; set => speed = value; }
    public Vector3[] Path { get => path; set { path = value; cumulative = null; } }
    public float MarkDistance { get => markDistance; set => markDistance = value; }
    public bool InTraffic { get => inTraffic; set => inTraffic = value; }
    /// <summary>Distance along the path where the last run started (a vehicle in traffic starts where there is room).</summary>
    public float StartedAt { get; private set; }
    /// <summary>
    /// The film is waiting for the trainee (CueTimeline.Holding): the pacing clock stands still, so the vehicle goes
    /// on driving but still aims for the mark at its place in the film, not in the room's time. Set by the film.
    /// </summary>
    public bool ClockHeld { get; set; }
    /// <summary>How far along its path a vehicle in traffic may start, metres.</summary>
    public const float StartSearch = 50f;
    bool HasPath => path != null && path.Length > 1;
    /// <summary>Seconds from <see cref="Play"/> to the point under the plank.</summary>
    public float LeadTime => markDistance / Mathf.Max(0.01f, speed);
    /// <summary>Seconds until the point under the plank while moving, otherwise infinity.</summary>
    public float TimeToMark => Moving ? (markDistance - travelled) / Mathf.Max(0.01f, speed) : float.PositiveInfinity;

    public float Length
    {
        get
        {
            if (!HasPath) return Vector3.Distance(from, to);
            Cumulate();
            return cumulative[cumulative.Length - 1];
        }
    }

    void Cumulate()
    {
        if (cumulative != null && cumulative.Length == path.Length) return;
        cumulative = new float[path.Length];
        for (int i = 1; i < path.Length; i++) cumulative[i] = cumulative[i - 1] + Vector3.Distance(path[i - 1], path[i]);
    }

    /// <summary>Position and direction of travel at a distance along the line or path.</summary>
    public void Sample(float distance, out Vector3 position, out Vector3 direction)
    {
        if (!HasPath)
        {
            direction = (to - from).normalized;
            position = from + direction * distance;
            return;
        }
        Cumulate();
        int i = 1;
        while (i < path.Length - 1 && cumulative[i] < distance) i++;
        Vector3 a = path[i - 1], b = path[i];
        float span = Mathf.Max(0.0001f, cumulative[i] - cumulative[i - 1]);
        direction = (b - a).normalized;
        position = Vector3.Lerp(a, b, Mathf.Clamp01((distance - cumulative[i - 1]) / span));
    }

    void Awake()
    {
        if (travelled < 0f) gameObject.SetActive(false);
    }

    void OnEnable() { if (inTraffic) StreetTraffic.Join(transform); }
    void OnDisable() => StreetTraffic.Leave(transform);

    // A vehicle in traffic drives this much slower or faster than its speed to be at the mark on time.
    const float SlowestPace = 0.7f, FastestPace = 1.3f;

    float clock;
    // A person the traffic stops for (the pedestrian): they in turn do not walk into a vehicle's side.
    TrafficYield person;
    const float PersonClearance = 0.45f;

    public void Play()
    {
        clock = 0f;
        person = GetComponent<TrafficYield>();
        if (person != null) person.WaitingFor = null;
        travelled = inTraffic ? FreeStart() : 0f;
        StartedAt = travelled;
        gameObject.SetActive(true);
        Place();
    }

    /// <summary>
    /// The first distance along the path where the vehicle has room among the traffic. It used to appear at the path's
    /// start whatever stood there, inside a passing car now and then (review 2026-12-13). Starting a little further on
    /// also makes up some of the time it then loses behind the cars.
    /// </summary>
    float FreeStart()
    {
        // A comfortable gap first, then any gap at all.
        foreach (float margin in StartMargins)
            for (float d = 0f; d <= Mathf.Min(StartSearch, Length - 1f); d += 1f)
            {
                Sample(d, out Vector3 position, out Vector3 direction);
                if (StreetTraffic.HasRoom(transform, position, Quaternion.LookRotation(direction, Vector3.up), margin)) return d;
            }
        return 0f;
    }

    static readonly float[] StartMargins = { 4f, 0.5f };

    /// <summary>
    /// The speed that brings the vehicle to the mark at the planned time (LeadTime after Play), within the pace limits:
    /// slower after a start further along the path, faster after waiting behind a car. Past the mark, its own speed.
    /// </summary>
    float PacedSpeed()
    {
        float left = markDistance - travelled;
        if (left <= 0f) return speed;
        return Mathf.Clamp(left / Mathf.Max(0.5f, LeadTime - clock), speed * SlowestPace, speed * FastestPace);
    }

    public void ResetMover()
    {
        travelled = -1f;
        gameObject.SetActive(false);
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        if (travelled < 0f) return;
        float was = travelled;
        Vector3 wasPosition = transform.position;
        Quaternion wasRotation = transform.rotation;
        if (!ClockHeld) clock += dt;
        if (person != null)
        {
            // Stands still rather than walk into the side of a car; that car then need not stop for them.
            Sample(Mathf.Min(travelled + speed * dt, Length), out Vector3 next, out _);
            person.WaitingFor = StreetTraffic.BesideVehicle(transform.position, next, PersonClearance);
            if (person.WaitingFor != null) return;
        }
        travelled += (inTraffic ? StreetTraffic.SpeedAmongTraffic(transform, PacedSpeed()) : speed) * dt;
        if (travelled >= Length)
        {
            ResetMover();
            return;
        }
        Place();
        // The traffic's last guard holds for the truck too: a step into another vehicle is not taken.
        if (inTraffic && StreetTraffic.SteppedInto(transform, wasPosition, wasRotation))
        {
            travelled = was;
            Place();
        }
    }

    void Place()
    {
        Sample(travelled, out Vector3 position, out Vector3 direction);
        if (inTraffic)
        {
            // A vehicle: both axles on the path (see StreetTraffic.Place), so the tail does not swing out in a turn.
            float axle = StreetTraffic.AxleFromCentre(transform);
            Sample(Mathf.Min(travelled + axle, Length), out Vector3 front, out _);
            Sample(Mathf.Max(travelled - axle, 0f), out Vector3 rear, out _);
            if ((front - rear).sqrMagnitude > 1e-6f)
            {
                position = (front + rear) * 0.5f;
                direction = (front - rear).normalized;
            }
        }
        float phase = Mathf.PI * stepsPerSecond * travelled / Mathf.Max(0.01f, speed);
        // One leg forward while the other goes back: a full swing every two steps.
        float swing = legSwing * Mathf.Sin(phase);
        // Rigid legs from the hip: at full stride the hip drops by hip height x (1 - cos swing), so both feet stay on the
        // ground. The old bob lifted the body at full stride instead and both feet floated (user feedback 2026-12-07).
        if (legLeft != null) position.y -= legLeft.localPosition.y * (1f - Mathf.Cos(swing * Mathf.Deg2Rad));
        else position.y += bob * Mathf.Abs(Mathf.Cos(phase));
        if (legLeft != null) legLeft.localRotation = Quaternion.Euler(swing, 0f, 0f);
        if (legRight != null) legRight.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
    }
}
