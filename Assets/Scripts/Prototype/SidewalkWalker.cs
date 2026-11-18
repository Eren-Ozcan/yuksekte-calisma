using UnityEngine;

/// <summary>
/// A pedestrian who walks up and down a stretch of sidewalk for the whole session, so the street below the plank is
/// never frozen. Not part of the film timeline: the position is a pure function of time (ping-pong between two
/// points, turning at the ends), with a walk bob and legs (pivots at the hip) that swing in step.
/// </summary>
public class SidewalkWalker : MonoBehaviour
{
    [SerializeField] Vector3 from;
    [SerializeField] Vector3 to;
    [Tooltip("Metres per second.")]
    [SerializeField] float speed = 1.25f;
    [Tooltip("Metres along the round trip at time zero, so walkers do not move in lockstep.")]
    [SerializeField] float offset;
    [SerializeField] float bob = 0.025f;
    [SerializeField] Transform legLeft;
    [SerializeField] Transform legRight;
    [SerializeField] float legSwing = 20f;
    [SerializeField] float stepsPerSecond = 1.8f;

    public Vector3 From => from;
    public Vector3 To => to;

    public void Configure(Vector3 from, Vector3 to, float speed, float offset, Transform legLeft, Transform legRight)
    {
        this.from = from;
        this.to = to;
        this.speed = speed;
        this.offset = offset;
        this.legLeft = legLeft;
        this.legRight = legRight;
    }

    void OnEnable() => Place(Time.time);
    void Update() => Place(Time.time);

    /// <summary>Puts the walker where it is at the given time (seconds).</summary>
    public void Place(float time)
    {
        float length = Vector3.Distance(from, to);
        if (length < 0.01f) return;
        float walked = offset + speed * time;
        float s = Mathf.Repeat(walked, 2f * length);
        bool back = s > length;
        float d = back ? 2f * length - s : s;
        Vector3 position = Vector3.Lerp(from, to, d / length);
        float phase = Mathf.PI * stepsPerSecond * walked / Mathf.Max(0.01f, speed);
        float swing = legSwing * Mathf.Sin(phase);
        // Rigid legs from the hip: at full stride the hip drops by hip height x (1 - cos swing), so both feet stay on the
        // ground. The old bob lifted the body at full stride instead and both feet floated (user feedback 2026-12-07).
        if (legLeft != null) position.y -= legLeft.localPosition.y * (1f - Mathf.Cos(swing * Mathf.Deg2Rad));
        else position.y += bob * Mathf.Abs(Mathf.Cos(phase));
        if (legLeft != null) legLeft.localRotation = Quaternion.Euler(swing, 0f, 0f);
        if (legRight != null) legRight.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        Vector3 direction = back ? from - to : to - from;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
    }
}
