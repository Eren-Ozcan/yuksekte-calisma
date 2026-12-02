using UnityEngine;

/// <summary>
/// Turns a vehicle's wheels by the distance it really moved. Each axle is a child transform with its pivot on the axle
/// line (Tools/Blender/vehicle_wheels.py, VehicleKit.Wheels); it turns about its local +X axis.
/// Sampled in LateUpdate, after every mover's Update (StreetTraffic, ScriptedMover): a car that is held or yielding
/// does not move, so its wheels stand; a step that StreetTraffic.SteppedInto takes back nets to zero within the frame,
/// so the wheels do not advance either. Only the travel along the vehicle's heading counts.
/// Strobe guard: a rim with n spokes looks the same every 360/n degrees, so a turn of more than half that per frame
/// reads as turning backwards (wagon-wheel effect). The turn per frame is capped at <see cref="MaxSpokeStep"/> of the
/// spoke period: below the cap (at 72 fps about 9.5 m/s on a car) the wheel rolls exactly; above it, or when frames
/// drop (36 fps reprojection), the wheel turns forward a little slower than it rolls instead of backwards.
/// No allocation after Configure.
/// </summary>
public class WheelSpin : MonoBehaviour
{
    [Tooltip("Axle transforms (pivot on the axle line, turning about local +X).")]
    [SerializeField] Transform[] wheels = new Transform[0];
    [Tooltip("Rolling radius of each axle, metres (the axle's height above the ground).")]
    [SerializeField] float[] radii = new float[0];
    [Tooltip("The rim's rotational symmetry (spokes); 0 = no strobe cap.")]
    [SerializeField] int spokes = 5;

    /// <summary>Largest turn per frame, as a fraction of the spoke period (0.5 is the strobe limit).</summary>
    public const float MaxSpokeStep = 0.35f;
    /// <summary>A jump of more than this in one frame is a placement (pool reuse, a spawn), not driving.</summary>
    public const float TeleportDistance = 3f;

    Quaternion[] rest;
    float[] angles;
    Vector3 lastPosition;
    bool hasLast;

    public int Count => wheels.Length;
    public int Spokes => spokes;
    public float Radius(int i) => radii[i];
    public Transform Wheel(int i) => wheels[i];
    /// <summary>Accumulated turn of an axle, degrees (forward roll is positive), wrapped to 0..360.</summary>
    public float Angle(int i) { Init(); return angles[i]; }
    /// <summary>Largest turn per frame in degrees, or infinity without a cap.</summary>
    public float MaxStepDegrees => spokes > 0 ? MaxSpokeStep * 360f / spokes : float.PositiveInfinity;

    /// <summary>Sets the axles (editor scene build, tests).</summary>
    public void Configure(Transform[] axles, float[] rollingRadii, int rimSpokes)
    {
        wheels = axles;
        radii = rollingRadii;
        spokes = rimSpokes;
        rest = null;
        hasLast = false;
    }

    void Init()
    {
        if (rest != null && rest.Length == wheels.Length) return;
        rest = new Quaternion[wheels.Length];
        angles = new float[wheels.Length];
        for (int i = 0; i < wheels.Length; i++) rest[i] = wheels[i] != null ? wheels[i].localRotation : Quaternion.identity;
    }

    // A pooled car is enabled before StreetTraffic places it: the first sample after enabling only records the position.
    void OnEnable() => ResetSample();

    /// <summary>Forget the last position: the next <see cref="Advance"/> only records where the vehicle is.</summary>
    public void ResetSample() => hasLast = false;

    void LateUpdate() => Advance();

    /// <summary>
    /// Turns the wheels by the travel since the last call and returns that travel (metres along the heading). Called
    /// from LateUpdate; tests and editor snapshots call it directly.
    /// </summary>
    public float Advance()
    {
        Init();
        Vector3 position = transform.position;
        if (!hasLast)
        {
            lastPosition = position;
            hasLast = true;
            return 0f;
        }
        Vector3 delta = position - lastPosition;
        lastPosition = position;
        if (delta.sqrMagnitude > TeleportDistance * TeleportDistance) return 0f;
        float travel = Vector3.Dot(delta, transform.forward);
        if (travel == 0f) return 0f;
        float cap = MaxStepDegrees;
        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null || radii[i] <= 0f) continue;
            float step = Mathf.Clamp(travel / radii[i] * Mathf.Rad2Deg, -cap, cap);
            angles[i] = Mathf.Repeat(angles[i] + step, 360f);
            // Unity is left-handed: a positive turn about +X carries the top of the wheel forward (+Z).
            wheels[i].localRotation = rest[i] * Quaternion.Euler(angles[i], 0f, 0f);
        }
        return travel;
    }
}
