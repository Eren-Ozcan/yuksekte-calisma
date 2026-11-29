using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// The single owner of the camera rig's placement in the world (DESIGN 12.1).
/// Nothing else may move the rig or the camera. Head tracking applies one to one on top of this placement.
///
/// Placement = base pose + advance (forward along the play axis) + lift (up) - drop (down), and during the fall a
/// sideways slip off the plank.
/// The rig is never rotated relative to the base pose (DESIGN 12.2), and the world never moves.
///
/// Walk mode (build contract slice 2, B1; user decision 2026-12-13, which changes DESIGN 12.2 and 12.3): two more
/// offsets, set by the thumbsticks through <see cref="WalkControls"/>. `walk`: a horizontal shift of the rig (the left
/// stick). `turn`: a yaw of the rig about the head's vertical axis (the right stick), so the head stays where it is in
/// the world; turning about the head moves the rig root, which is kept as <see cref="TurnShift"/>. Both go back to zero
/// with every re-placement (start, Idle, bedroom), which happens while the view is black.
/// </summary>
public class RigPlacement : MonoBehaviour
{
    /// <summary>
    /// The eye camera's near clip, metres (SiteGreyboxBuilder sets it on CenterEyeAnchor; the headset's eye projections
    /// and the desktop preview both use it). 0.05, not the rig's 0.10: at 0.10 the sleeves of a raised arm were cut open
    /// at the edges of the view (2026-12-17). FlickerAudit checks the depth precision it leaves.
    /// </summary>
    public const float EyeNearClip = 0.05f;

    public enum Motion { None, Glide, ForcedAdvance, Fall }

    [SerializeField] PrototypeSettings settings;
    [Tooltip("The OVRCameraRig root.")]
    [SerializeField] Transform rig;
    [Tooltip("Base pose: on the slab at the start spot, forward along the plank.")]
    [SerializeField] Transform startSpot;
    [Tooltip("The centre eye anchor, for reading the head position.")]
    [SerializeField] Transform head;
    [SerializeField] ComfortVignette vignette;

    public float Advance { get; private set; }
    public float Lift { get; private set; }
    public float Drop { get; private set; }
    /// <summary>Walk mode: the thumbstick's horizontal shift of the rig, world metres (y always 0).</summary>
    public Vector3 Walk { get; private set; }
    /// <summary>Walk mode: the thumbstick's yaw of the rig about the head, degrees (positive turns right).</summary>
    public float Turn { get; private set; }
    /// <summary>The rig root's horizontal shift that keeps the head in place while <see cref="Turn"/> turns about it.</summary>
    public Vector3 TurnShift { get; private set; }
    /// <summary>
    /// Counts the re-placements (start spot, bedroom): a change of the rig's rotation without a new count is a turn of
    /// the thumbstick (<see cref="FeetStandIn"/> turns the body with it).
    /// </summary>
    public int Placements { get; private set; }
    /// <summary>The play frame: the start spot (its forward runs along the plank, s and d are measured from it).</summary>
    public Transform StartSpot => startSpot;
    /// <summary>The head the placement reads (the centre eye).</summary>
    public Transform Head => head;
    /// <summary>Which way the fall slips off the plank: +1 right, -1 left, 0 not at all (set at the kick).</summary>
    public float FallSide { get; set; }
    /// <summary>
    /// Sideways slip of the fall, metres, for a drop: the trainee goes off the plank's side while dropping, so the eyes
    /// are clear of the plank before they reach its top (user, 2026-12-11: the view fell straight through the plank).
    /// Half a metre by a drop of 1.2 m (the eyes 0.45 m above the plank top). Public for tests.
    /// </summary>
    /// <summary>
    /// The side the fall slips to: away from the plank's centre line after its kick snap, as seen from the head (both
    /// in metres sideways from the plank's rest line). Towards the snap, a centred head passed 9 cm from the plank's
    /// edge and a head leaning left went through it (review 2026-12-13). Public for tests.
    /// </summary>
    public static float FallSideFor(float headD, float plankCentre) => headD < plankCentre ? -1f : 1f;

    public static float FallSlip(float drop)
    {
        float u = Mathf.Clamp01(drop / 1.2f);
        return 0.5f * u * (2f - u);
    }
    public Motion CurrentMotion { get; private set; } = Motion.None;

    /// <summary>s of the head: distance along the play axis past the slab edge (DESIGN 11.5).</summary>
    public float HeadS => Vector3.Dot(head.position - startSpot.position, startSpot.forward) - settings.startToEdge;

    /// <summary>d of the head: sideways distance from the plank's rest line.</summary>
    public float HeadD => Vector3.Dot(head.position - startSpot.position, startSpot.right);

    /// <summary>The world point at plank coordinates (s, d) on the slab plane (the start spot's height).</summary>
    public Vector3 PointAt(float s, float d) =>
        startSpot.position + startSpot.forward * (s + settings.startToEdge) + startSpot.right * d;

    Coroutine running;
    Vector3 basePosition;
    Quaternion baseRotation = Quaternion.identity;

    void Start()
    {
        basePosition = startSpot.position;
        baseRotation = startSpot.rotation;
        ResetAll();
    }

    /// <summary>
    /// Film mode: re-places the rig so that the head stands on the start spot, facing along the plank.
    /// This is a re-placement, so call it only while the view is fully black (DESIGN 12.2).
    /// Walk mode does the same at the start of each run (build contract slice 2, B5: no calibrated spot; the head's
    /// floor position becomes s = -0.6, d = 0, its yaw along the plank).
    /// </summary>
    public void PlaceHeadAtStart()
    {
        // Head pose relative to the rig root, on the floor plane.
        Vector3 local = rig.InverseTransformPoint(head.position);
        float headYaw = HeadYaw();

        // A re-placement: the thumbstick's walk and turn start again from here (walk mode, slice 2 B1, B5).
        ClearWalk();
        Placements++;
        baseRotation = startSpot.rotation * Quaternion.Euler(0f, -headYaw, 0f);
        Vector3 localFlat = new Vector3(local.x, 0f, local.z);
        basePosition = startSpot.position - baseRotation * localFlat;
        Apply();
    }

    /// <summary>Back to the base placement with all offsets zero. Call only while the view is black (DESIGN 12.2, 12.3).</summary>
    public void ResetAll()
    {
        if (running != null) StopCoroutine(running);
        running = null;
        glideDone = null;
        CurrentMotion = Motion.None;
        Advance = 0f;
        Lift = 0f;
        Drop = 0f;
        FallSide = 0f;
        ClearWalk();
        if (vignette != null) { vignette.SetMoving(false); vignette.SetStickMoving(false); }
        PlaceHeadAtStart();
    }

    void ClearWalk()
    {
        Walk = Vector3.zero;
        Turn = 0f;
        TurnShift = Vector3.zero;
    }

    /// <summary>
    /// Walk mode, left stick: shifts the rig horizontally by the given world vector (its height part is dropped). The
    /// caller keeps the head inside the walk limits (<see cref="WalkControls"/>).
    /// </summary>
    public void AddWalk(Vector3 worldDelta)
    {
        worldDelta.y = 0f;
        if (worldDelta.sqrMagnitude <= 0f) return;
        Walk += worldDelta;
        Apply();
    }

    /// <summary>
    /// Walk mode, right stick: turns the rig about the head's vertical axis by the given degrees (positive turns right),
    /// so the head keeps its place in the world and only the view around it turns.
    /// </summary>
    public void TurnAboutHead(float degrees)
    {
        if (Mathf.Abs(degrees) < 1e-6f) return;
        Vector3 offset = rig.position - head.position;
        offset.y = 0f;
        Vector3 shift = Quaternion.AngleAxis(degrees, Vector3.up) * offset - offset;
        shift.y = 0f;
        Turn += degrees;
        TurnShift += shift;
        Apply();
    }

    /// <summary>The thumbstick moves the trainee: the comfort vignette narrows (slice 2 B1). Off clears only the stick's part.</summary>
    public void SetStickMoving(bool moving)
    {
        if (vignette != null) vignette.SetStickMoving(moving);
    }

    public void SetLift(float value)
    {
        Lift = value;
        Apply();
    }

    /// <summary>
    /// Fall drop, metres down (DESIGN 12.3); with it comes the sideways slip of <see cref="FallSlip"/> to
    /// <see cref="FallSide"/>. Stops any glide still running.
    /// </summary>
    public void SetDrop(float value)
    {
        if (running != null && CurrentMotion != Motion.Fall) StopMotion();
        CurrentMotion = value > 0f ? Motion.Fall : Motion.None;
        if (vignette != null) vignette.SetMoving(value > 0f);
        Drop = value;
        Apply();
    }

    /// <summary>Ends a running glide where it is (the fall can start while one is still running).</summary>
    public void StopMotion()
    {
        if (running != null) StopCoroutine(running);
        running = null;
        glideDone = null;
        CurrentMotion = Motion.None;
        if (vignette != null) vignette.SetMoving(false);
    }

    /// <summary>
    /// The head's yaw in tracking space, degrees. From the same steady heading the body uses: the forward vector alone
    /// gave 45 degrees of false yaw for a head hanging 80 degrees down and tilted 10, which is how people are found
    /// after the fall, and the bedroom came up that far off (review 2026-12-13).
    /// </summary>
    float HeadYaw()
    {
        Vector3 flat = FeetStandIn.HeadYawForward(rig.InverseTransformDirection(head.forward), rig.InverseTransformDirection(head.up));
        return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
    }

    /// <summary>Head position relative to the rig root (tracking space), metres.</summary>
    public Vector3 HeadLocal => rig.InverseTransformPoint(head.position);

    /// <summary>The head's steady yaw relative to the rig root (tracking space), degrees.</summary>
    public float HeadLocalYaw => HeadYaw();

    /// <summary>A point in the rig's (tracking) space in the world, with the rig where it is now.</summary>
    public Vector3 RigToWorld(Vector3 local) => rig.TransformPoint(local);

    /// <summary>A world point in the rig's (tracking) space, with the rig where it is now.</summary>
    public Vector3 WorldToRig(Vector3 world) => rig.InverseTransformPoint(world);

    /// <summary>
    /// The tracking origin moved under the rig (the floor height was set again, or the view was recentred): re-places
    /// the rig so that the head is back where the old head pose put it in the world, on the floor plane and in yaw. The
    /// old pose is given in the rig's space as it was before the change (read it a few frames before the change came).
    /// Height: keepHeight puts the head back at its old world height too (the bedroom, where the head is placed at a
    /// fixed height); otherwise the rig keeps its floor (the slab top plus lift minus drop), so the head stands at its
    /// new tracked height over the real floor and the caller sets the lift again. Advance, lift, drop, walk and turn are
    /// kept: only the base pose changes, so a glide or the walk limits go on from where they were. Only while the view
    /// is black. Counts as a re-placement (<see cref="Placements"/>).
    /// </summary>
    public void Rebase(Vector3 oldHeadLocal, float oldHeadLocalYaw, bool keepHeight)
    {
        Vector3 target = rig.TransformPoint(oldHeadLocal);
        float targetYaw = rig.eulerAngles.y + oldHeadLocalYaw;
        Vector3 local = rig.InverseTransformPoint(head.position);
        Quaternion rotation = Quaternion.Euler(0f, targetYaw - HeadYaw(), 0f);
        Vector3 position = target - rotation * local;
        Vector3 offsets = Walk + TurnShift + startSpot.forward * Advance + Vector3.up * (Lift - Drop) +
                          startSpot.right * (FallSide * FallSlip(Drop));
        float baseY = keepHeight ? position.y - offsets.y : basePosition.y;
        basePosition = position - offsets;
        basePosition.y = baseY;
        baseRotation = Quaternion.AngleAxis(-Turn, Vector3.up) * rotation;
        Placements++;
        Apply();
    }

    /// <summary>
    /// Bedroom placement (DESIGN 12.7): re-places the rig so that the head is over the spot, facing the spot's forward,
    /// at the given world height. Advance, lift and drop go to zero. Only while the view is black.
    /// </summary>
    public void PlaceHeadAt(Transform spot, float headWorldY)
    {
        StopMotion();
        Advance = 0f;
        Lift = 0f;
        Drop = 0f;
        FallSide = 0f;
        ClearWalk();
        Placements++;
        if (vignette != null) vignette.SetStickMoving(false);
        Vector3 local = rig.InverseTransformPoint(head.position);
        float headYaw = HeadYaw();
        baseRotation = Quaternion.Euler(0f, spot.eulerAngles.y - headYaw, 0f);
        Vector3 localFlat = new Vector3(local.x, 0f, local.z);
        basePosition = spot.position - baseRotation * localFlat;
        basePosition.y = headWorldY - local.y;
        rig.SetPositionAndRotation(basePosition, baseRotation);
    }

    /// <summary>
    /// Moves the rig forward so that the head reaches the given s, at constant speed (DESIGN 12.4).
    /// Returns false if another motion is running or the head is already there.
    /// </summary>
    public bool StartAdvance(Motion kind, float targetS, float speed, Action onDone = null)
    {
        if (CurrentMotion != Motion.None) return false;
        float distance = Mathf.Min(targetS - HeadS, 2f);
        if (distance <= 0.01f) return false;
        glideEnd = Advance + distance;
        glideDone = onDone;
        running = StartCoroutine(AdvanceRoutine(kind, distance, speed, onDone));
        return true;
    }

    IEnumerator AdvanceRoutine(Motion kind, float distance, float speed, Action onDone)
    {
        CurrentMotion = kind;
        if (vignette != null) vignette.SetMoving(true);

        float start = Advance;
        float ease = Mathf.Min(settings.motionEase, distance / speed * 0.25f);
        // Trapezoid velocity profile: ramp up over `ease`, cruise, ramp down over `ease`.
        float cruise = Mathf.Max(0f, distance / speed - ease);
        float total = cruise + ease * 2f;
        float t = 0f;
        while (t < total)
        {
            t += Time.deltaTime;
            Advance = start + DistanceAt(Mathf.Min(t, total), speed, ease, cruise);
            Apply();
            yield return null;
        }
        Advance = start + distance;
        Apply();

        if (vignette != null) vignette.SetMoving(false);
        CurrentMotion = Motion.None;
        running = null;
        glideDone = null;
        onDone?.Invoke();
    }

    float glideEnd;
    Action glideDone;

    /// <summary>
    /// Headset off or focus lost during a glide (DESIGN 11.7): the glide jumps to its end while nobody is looking, so
    /// the trainee never sees it resume mid-way. The fall is not a glide and is left alone.
    /// </summary>
    public void SnapToEnd()
    {
        if (running == null || CurrentMotion == Motion.Fall || CurrentMotion == Motion.None) return;
        StopCoroutine(running);
        running = null;
        Advance = glideEnd;
        Apply();
        if (vignette != null) vignette.SetMoving(false);
        CurrentMotion = Motion.None;
        var done = glideDone;
        glideDone = null;
        done?.Invoke();
    }

    // Distance covered at time t for a trapezoid profile with peak speed v.
    static float DistanceAt(float t, float v, float ease, float cruise)
    {
        if (ease <= 0f) return v * t;
        if (t < ease) return 0.5f * v / ease * t * t;
        float d = 0.5f * v * ease;
        if (t < ease + cruise) return d + v * (t - ease);
        d += v * cruise;
        float tr = t - ease - cruise;
        return d + v * tr - 0.5f * v / ease * tr * tr;
    }

    void Apply()
    {
        rig.SetPositionAndRotation(
            basePosition + Walk + TurnShift + startSpot.forward * Advance + Vector3.up * (Lift - Drop) +
            startSpot.right * (FallSide * FallSlip(Drop)),
            Quaternion.AngleAxis(Turn, Vector3.up) * baseRotation);
    }
}
