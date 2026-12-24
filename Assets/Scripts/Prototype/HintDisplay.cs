using UnityEngine;

/// <summary>
/// The hint while the voice waits (build contract slice 2, A3; placement and arrow from slice 3, W1.1 and W1.2): after
/// settings.hintDelay (6 s) of one wait, the action's text on a dark rounded panel in front of the eyes and an arrow
/// towards what the action is about. It stays until the action completes and hides at once then. Only when the voice
/// waits forever: with slice 1's limits the film does the action itself and no hint shows.
///
/// The panel (W1.1) sits hintDistance (1.5 m) along the head's forward, its yaw following the head's yaw and its pitch
/// the head's pitch clamped to [hintPitchMin, hintPitchMax] (-55, +35 degrees), both smoothed with the same lag
/// (hintFollowLag, 0.35 s; no head lock, no snapping), facing the eye, its centre hintBelowGaze (0.12 m) below the gaze
/// line. Slice 2 kept it level, so looking down at the plank, the hand or the watch (or up at the factory) left it out
/// of view: the third headset run lost the hint exactly when it was needed. With the clamp its centre stays within 30
/// degrees of the gaze for a head pitch from -80 to +50. It is placed in the world, not under the rig.
///
/// The arrow (W1.2), hintArrowLength (0.3 m) long, unlit and drawn over the scene with the text and the panel's back
/// (one layer, none depth-tested; build note D):
/// - target within hintArrowNearAngle (25 degrees) of the gaze: just under the text, inside the panel's frame (the
///   panel grows down to hold it), pointing towards the target with its depth tilt clamped to hintArrowMaxTilt (a
///   target nearer than the panel: where it appears seen from the arrow, face-on to the eye; build notes C and D);
/// - target further off (behind, far down, far to a side): on a circle hintArrowEdgeAngle (20 degrees) round the gaze
///   centre, on the target's side, pointing along the target's direction on the view plane, so the trainee knows which
///   way to turn. It may tilt towards the target's depth by at most hintArrowMaxTilt (30 degrees): more and it is seen
///   end-on and reads as a dot. A target within hintBehindCone (2 degrees) of straight behind has no side of its
///   own: the arrow shows the side the trainee has turned less (as for `alone`).
/// The arrow's frame is the head's rotation smoothed with the panel's lag, and it moves between the two places over
/// the same time, so it never jumps when a target crosses the 25 degrees.
///
/// Arrow targets by cue: palm = the right hand (glove or tracked hand), factory = the factory, watch = the watch,
/// alone = to the side the trainee has turned less so far, harness = the harness (slice 3, W3), must_cross = the far
/// side, plank = the plank target,
/// step_on = the start of the plank (walk mode, with the actions' placement: the s = 0.3 mark on the plank's rest line),
/// one_more = ahead along the plank.
/// </summary>
public class HintDisplay : MonoBehaviour
{
    [SerializeField] GuidedActions actions;
    [Tooltip("Optional; the numbers from here, else from the GuidedActions' settings, else the defaults.")]
    [SerializeField] PrototypeSettings settings;
    [Tooltip("The centre eye anchor.")]
    [SerializeField] Transform head;
    [Tooltip("The near end of the plank, on its top (step_on).")]
    [SerializeField] Transform plankStart;
    [Tooltip("Its forward runs along the plank (the start spot). With plankStart's height: ahead along the plank (one_more).")]
    [SerializeField] Transform plankAxis;

    [Header("Parts (built by the scene builder; missing parts are made on first use)")]
    [SerializeField] Transform panel;
    [SerializeField] MeshFilter back;
    [SerializeField] TextMesh text;
    [SerializeField] Transform arrow;

    [Header("Panel layout [test] (placement and arrow numbers: PrototypeSettings)")]
    [SerializeField] float panelWidth = 0.78f;
    [SerializeField] float lineHeight = 0.075f;

    /// <summary>Shown now (text and arrow).</summary>
    public bool Shown => panel != null && panel.gameObject.activeSelf;
    /// <summary>The hint's text as written in <see cref="Strings"/> (the panel may break it into two lines); empty when hidden.</summary>
    public string ShownText { get; private set; } = "";
    /// <summary>The cue whose hint shows; empty when hidden.</summary>
    public string ShownCue { get; private set; } = "";
    /// <summary>The arrow: its +z (forward) is the way it points; its position is its middle.</summary>
    public Transform Arrow => arrow;
    public Transform Panel => panel;
    /// <summary>The point the arrow is about (for alone: a point 5 m to the side to turn to).</summary>
    public Vector3 TargetPoint { get; private set; }
    /// <summary>From the arrow to <see cref="TargetPoint"/>, normalised (the arrow follows it on the view plane in near mode, its depth tilt clamped; build note D).</summary>
    public Vector3 TargetDirection { get; private set; } = Vector3.forward;
    /// <summary>
    /// The target is further than hintArrowNearAngle off the gaze: the arrow sits at the edge of the gaze circle and
    /// points along the target's direction on the view plane instead of at the target.
    /// </summary>
    public bool ArrowOffView { get; private set; }

    public GuidedActions Actions { get => actions; set => Rebind(value); }
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    public Transform Head { get => head; set => head = value; }
    public Transform PlankStart { get => plankStart; set => plankStart = value; }
    public Transform PlankAxis { get => plankAxis; set => plankAxis = value; }

    /// <summary>Seconds into one wait before the hint shows.</summary>
    public float Delay => Cfg.hintDelay;

    /// <summary>The settings the hint reads: its own, else the actions', else the defaults.</summary>
    PrototypeSettings Cfg
    {
        get
        {
            if (settings != null) return settings;
            if (actions != null && actions.Settings != null) return actions.Settings;
            if (defaults == null)
            {
                defaults = ScriptableObject.CreateInstance<PrototypeSettings>();
                defaults.hideFlags = HideFlags.HideAndDontSave;
            }
            return defaults;
        }
    }

    static PrototypeSettings defaults;

    bool placed, arrowPlaced;
    // The panel's smoothed yaw and (clamped) pitch, degrees, and the head's smoothed rotation (the arrow's frame).
    float panelYaw, panelPitch;
    Quaternion gaze = Quaternion.identity;
    // 0: the arrow under the text pointing towards the target; 1: at the edge of the gaze circle.
    float edgeBlend;
    // The head's turn since the hint showed, degrees (right positive), for a target straight behind.
    float turned, turnedRight, turnedLeft;
    Vector3 lastFlat;
    int shownLines = 1;
    GuidedActions subscribed;
    bool arrowMeshSet, materialsBuilt;
    // The panel for one and two lines, without and with the arrow's place under the text, made once.
    readonly Mesh[] panelMeshes = new Mesh[4];

    void Awake()
    {
        EnsureParts();
        Hide();
    }

    void OnEnable() => Rebind(actions);

    void OnDisable()
    {
        if (subscribed != null) { subscribed.Completed -= OnCompleted; subscribed.Cancelled -= OnCompleted; }
        subscribed = null;
    }

    void Start() => BuildOverSceneMaterials();

    /// <summary>
    /// Back, text and arrow as one layer over the scene (none tests depth), drawn in this order: the back at queue
    /// BackQueue, after the scene's transparents, then the text and the arrow at TextQueue. A slab edge, the plank or a
    /// hand between the eye and the hint never hides it, and never hides one part of it but not the others (the eye
    /// probe saw a near sleeve hide the depth-tested back while the text and the arrow showed on top; build note D).
    /// Once. Called from Start; public so edit mode tests, where Start never runs, can build them.
    /// </summary>
    public void BuildOverSceneMaterials()
    {
        if (materialsBuilt) return;
        EnsureParts();
        materialsBuilt = true;
        var textRenderer = text != null ? text.GetComponent<MeshRenderer>() : null;
        var textShader = textRenderer != null && textRenderer.sharedMaterial != null ? textRenderer.sharedMaterial.shader : null;
        if (textRenderer != null && textRenderer.sharedMaterial != null)
        {
            // A copy (the font's own material is shared), drawn after the back.
            textRenderer.sharedMaterial = new Material(textRenderer.sharedMaterial) { renderQueue = TextQueue };
        }
        if (back != null)
        {
            var r = back.GetComponent<MeshRenderer>();
            if (r != null)
            {
                // Its dark colour and transparency as built (0.94 opaque in the scene: at 0.82 the bricks and bars behind it still broke up the letters).
                var over = OverSceneMaterial(ColourOf(r.sharedMaterial, new Color(0.04f, 0.045f, 0.05f, 0.94f)), textShader, "HintBackOverScene", BackQueue);
                if (over != null) r.sharedMaterial = over;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
        if (arrow != null)
        {
            // W1.2: the arrow is drawn over the scene like the text.
            var r = arrow.GetComponent<MeshRenderer>();
            if (r != null)
            {
                Color colour = ColourOf(r.sharedMaterial, new Color(1f, 0.82f, 0.25f, 1f));
                colour.a = 1f;
                var over = OverSceneMaterial(colour, textShader, "HintArrowOverScene", TextQueue);
                if (over != null) r.sharedMaterial = over;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
    }

    /// <summary>The back's queue: after the scene's transparents (3000), before the text and the arrow.</summary>
    const int BackQueue = 3050;
    /// <summary>The text's and the arrow's queue.</summary>
    const int TextQueue = 3100;

    static Color ColourOf(Material m, Color fallback)
    {
        if (m != null && m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
        if (m != null && m.HasProperty("_Color")) return m.color;
        return fallback;
    }

    void Rebind(GuidedActions value)
    {
        if (subscribed != null) { subscribed.Completed -= OnCompleted; subscribed.Cancelled -= OnCompleted; }
        subscribed = null;
        actions = value;
        if (actions != null && isActiveAndEnabled)
        {
            actions.Completed += OnCompleted;
            // The early fall closes the open actions without completing them (W4): the hint goes the same way.
            actions.Cancelled += OnCompleted;
            subscribed = actions;
        }
    }

    // The action done: the hint goes in the same frame.
    void OnCompleted(GuidedAction a) => Hide();

    void LateUpdate() => Step(Time.deltaTime);

    /// <summary>One step: show, place and aim, or hide. Public so tests drive it without frames.</summary>
    public void Step(float dt)
    {
        EnsureParts();
        var a = actions != null && head != null && actions.WaitForever ? actions.HeldAction : null;
        var timeline = actions != null ? actions.Timeline : null;
        string hint = a != null ? Strings.HintFor(a.cue) : "";
        // The harness in a hand: the trainee is doing what the hint asks, and the panel would draw over the harness held
        // before the eye (round 2, supervisor 2026-12-17). Put down or dropped before the action is done, it shows again.
        bool doing = a != null && a.cue == "harness" && actions.Harness != null && actions.Harness.Held;
        if (a == null || timeline == null || hint.Length == 0 || timeline.HeldFor < Delay - 1e-4f || doing)
        {
            Hide();
            return;
        }
        if (!Shown || ShownCue != a.cue)
        {
            Show(a.cue, hint);
            // For the headset log: the hint against the voice (HeldFor counts only once the voice has reached the end of
            // its line, CueTimeline 2026-12-23).
            Debug.Log($"[HintDisplay] `{a.cue}` shows at clock {timeline.Time:0.000} s, voice at {timeline.NarrationTime:0.000} s, held {timeline.HeldFor:0.00} s");
        }
        TrackTurn();
        Follow(dt);
        Aim(a, dt);
    }

    /// <summary>The longest line, in characters, that stays on the panel with its margins.</summary>
    public const int LongestLine = 25;

    /// <summary>
    /// The hint in lines: two at the comma (shorter lines read without turning the head); a long hint without a comma
    /// is broken at the space nearest its middle, else it runs over the panel's sides (the harness hint, 2026-12-24).
    /// </summary>
    public static string InLines(string hint)
    {
        string shown = hint.Replace(", ", ",\n");
        if (shown.Length <= LongestLine || shown.IndexOf('\n') >= 0) return shown;
        int best = -1;
        for (int i = 0; i < shown.Length; i++)
            if (shown[i] == ' ' && (best < 0 || Mathf.Abs(2 * i - shown.Length) < Mathf.Abs(2 * best - shown.Length))) best = i;
        return best < 0 ? shown : shown.Substring(0, best) + "\n" + shown.Substring(best + 1);
    }

    void Show(string cue, string hint)
    {
        EnsureParts();
        ShownCue = cue;
        ShownText = hint;
        string shown = InLines(hint);
        shownLines = Mathf.Clamp(shown.Split('\n').Length, 1, 2);
        if (text != null) text.text = shown;
        if (panel != null) panel.gameObject.SetActive(true);
        placed = arrowPlaced = false;
        turned = turnedRight = turnedLeft = 0f;
        lastFlat = Vector3.zero;
    }

    void Hide()
    {
        ShownText = "";
        ShownCue = "";
        placed = arrowPlaced = false;
        if (panel != null && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
    }

    /// <summary>Adds up the head's turn since the hint showed, frame to frame (a turn right round is never read as the other side).</summary>
    void TrackTurn()
    {
        Vector3 flat = FlatForward(head);
        if (lastFlat != Vector3.zero) turned += Vector3.SignedAngle(lastFlat, flat, Vector3.up);
        lastFlat = flat;
        turnedRight = Mathf.Max(turnedRight, turned);
        turnedLeft = Mathf.Max(turnedLeft, -turned);
    }

    /// <summary>
    /// Eases the panel's yaw and clamped pitch after the head's and puts it at its spot along them, facing the eye. The
    /// first frame it is put there.
    /// </summary>
    void Follow(float dt)
    {
        if (panel == null) return;
        var c = Cfg;
        Vector3 flat = FlatForward(head);
        float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        float pitch = Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        float targetPitch = Mathf.Clamp(pitch, Mathf.Min(c.hintPitchMin, c.hintPitchMax), Mathf.Max(c.hintPitchMin, c.hintPitchMax));
        if (!placed)
        {
            panelYaw = yaw;
            panelPitch = targetPitch;
            gaze = head.rotation;
        }
        else
        {
            float k = 1f - Mathf.Exp(-Mathf.Max(0f, dt) / Mathf.Max(0.01f, c.hintFollowLag));
            panelYaw += Mathf.DeltaAngle(panelYaw, yaw) * k;
            panelPitch += (targetPitch - panelPitch) * k;
            gaze = Quaternion.Slerp(gaze, head.rotation, k);
        }
        var frame = Quaternion.Euler(-panelPitch, panelYaw, 0f);
        Vector3 up = frame * Vector3.up;
        Vector3 position = head.position + frame * Vector3.forward * c.hintDistance - up * c.hintBelowGaze;
        Vector3 away = position - head.position;
        if (away.sqrMagnitude < 1e-6f) away = frame * Vector3.forward;
        panel.SetPositionAndRotation(position, Quaternion.LookRotation(away.normalized, up));
        placed = true;
    }

    /// <summary>The text block's height for the lines shown, metres.</summary>
    float TextHeight => lineHeight * shownLines + 0.07f;
    /// <summary>
    /// Height of the arrow's place under the text as a part of its length. Sized when the near arrow pointed at the
    /// target in 3D (within about 40 degrees of the depth, so at most length * sin 40 across the panel). Since build note
    /// D the near arrow tilts at most hintArrowMaxTilt into the depth, so pointing up or down it spans up to
    /// length * cos 30 (0.87 of its length) and may reach past this place, over the text or below the panel [test].
    /// </summary>
    const float ArrowAreaPerLength = 0.65f;
    /// <summary>The arrow's place under the text, metres.</summary>
    float ArrowArea => ArrowAreaPerLength * Cfg.hintArrowLength;

    /// <summary>
    /// The arrow: under the text pointing towards the target when the target is near the gaze (depth tilt clamped; build
    /// note D), else at the edge of the gaze circle on the target's side, pointing along its direction on the view plane
    /// (W1.2).
    /// </summary>
    void Aim(GuidedAction a, float dt)
    {
        if (arrow == null || panel == null) return;
        var c = Cfg;
        Vector3 target = TargetOf(a);
        TargetPoint = target;

        Vector3 f = gaze * Vector3.forward, r = gaze * Vector3.right, u = gaze * Vector3.up;
        Vector3 toTarget = target - head.position;
        Vector3 t = toTarget.sqrMagnitude > 1e-8f ? toTarget.normalized : f;
        bool offView = Vector3.Angle(f, t) > c.hintArrowNearAngle;
        float goal = offView ? 1f : 0f;
        edgeBlend = arrowPlaced ? Mathf.MoveTowards(edgeBlend, goal, Mathf.Max(0f, dt) / Mathf.Max(0.01f, c.hintFollowLag)) : goal;
        ArrowOffView = edgeBlend > 0.5f;
        arrowPlaced = true;

        // The panel holds the arrow's place under the text while the arrow is (going) there.
        LayOutBack(edgeBlend < 1f);

        // Off view: on the gaze circle on the target's side, along the target's direction on the view plane, tilted
        // towards its depth by at most hintArrowMaxTilt.
        Vector3 side = OffViewSide(a, t, f, r, c);
        float tilt = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(Vector3.Dot(t, f), -1f, 1f)) * Mathf.Rad2Deg, -c.hintArrowMaxTilt, c.hintArrowMaxTilt) * Mathf.Deg2Rad;
        Vector3 edgeDirection = (Mathf.Cos(tilt) * side + Mathf.Sin(tilt) * f).normalized;

        // Near: under the text, pointing towards the target (build note D, 2026-12-16, eye probe).
        Vector3 nearPosition = panel.TransformPoint(new Vector3(0f, -(TextHeight / 2f + ArrowArea / 2f), -0.01f));
        Vector3 nearDirection = toTarget.magnitude < c.hintDistance
            ? NearTargetDirection(target, nearPosition, edgeDirection)
            : FarTargetDirection(target, nearPosition, head.forward, c, edgeDirection);
        float edge = c.hintArrowEdgeAngle * Mathf.Deg2Rad;
        Vector3 edgePosition = head.position + (Mathf.Cos(edge) * f + Mathf.Sin(edge) * side) * c.hintDistance;

        float s = Mathf.SmoothStep(0f, 1f, edgeBlend);
        Vector3 direction = Vector3.Slerp(nearDirection, edgeDirection, s);
        if (direction.sqrMagnitude < 1e-8f) direction = edgeDirection;
        Vector3 upHint = Mathf.Abs(Vector3.Dot(direction.normalized, u)) > 0.98f ? -f : u;
        arrow.SetPositionAndRotation(Vector3.Lerp(nearPosition, edgePosition, s), Quaternion.LookRotation(direction, upHint));

        Vector3 fromArrow = target - arrow.position;
        TargetDirection = fromArrow.sqrMagnitude > 1e-8f ? fromArrow.normalized : arrow.forward;
    }

    /// <summary>
    /// A target nearer to the eye than the panel (the palm, the watch, the harness in the hand) lies in front of the arrow,
    /// so pointing at it in 3D points back at the viewer (decision C), and its way seen from the head says nothing when it
    /// is on the gaze line (a harness held straight ahead gave an arbitrary arrow; build note D). The arrow points where
    /// the target appears as seen from the arrow: (target - arrow) projected on the plane across the line of sight to the
    /// arrow (the eye's view of it, so the near target's parallax is taken into account), lying flat to that line so it
    /// is seen face-on, tilted NearAwayFromEye degrees away from the eye so it never points towards it. A held harness
    /// straight ahead: up from under the text. When the target is (nearly) on the line of sight through the arrow, the
    /// off-view rule's direction.
    /// </summary>
    Vector3 NearTargetDirection(Vector3 target, Vector3 arrowAt, Vector3 fallback)
    {
        Vector3 sight = arrowAt - head.position;
        if (sight.sqrMagnitude < 1e-8f) return fallback;
        sight.Normalize();
        Vector3 toTarget = target - arrowAt;
        if (toTarget.sqrMagnitude < 1e-8f) return fallback;
        Vector3 across = Vector3.ProjectOnPlane(toTarget.normalized, sight);
        if (across.magnitude < NearTinyAcross) return fallback;
        float away = NearAwayFromEye * Mathf.Deg2Rad;
        return (Mathf.Cos(away) * across.normalized + Mathf.Sin(away) * sight).normalized;
    }

    /// <summary>Degrees a near target's arrow tilts away from the eye beyond face-on: a margin so it never points towards it.</summary>
    const float NearAwayFromEye = 3f;
    /// <summary>Below this (about 0.6 degrees) the target is on the line of sight through the arrow and has no way of its own.</summary>
    const float NearTinyAcross = 0.01f;

    /// <summary>
    /// A target beyond the panel within hintArrowNearAngle of the gaze: the direction from the arrow to it, its part on the
    /// view plane (perpendicular to f) kept, its tilt towards the depth clamped to hintArrowMaxTilt like the off-view
    /// rule. f is the head's forward now, not the smoothed frame: how end-on the arrow looks depends on where the eye
    /// looks this frame, and a turn's lag would otherwise let the tilt run past the clamp for a moment. Pointed at fully in 3D, a mark 15 degrees under the gaze put the arrow 55 degrees into the depth and
    /// the flat arrow was seen end-on, as a blob (build note D). With no view-plane part, the off-view rule's direction.
    /// </summary>
    static Vector3 FarTargetDirection(Vector3 target, Vector3 arrowAt, Vector3 f, PrototypeSettings c, Vector3 fallback)
    {
        Vector3 to = target - arrowAt;
        if (to.sqrMagnitude < 1e-8f) return fallback;
        to.Normalize();
        Vector3 onPlane = to - Vector3.Dot(to, f) * f;
        if (onPlane.magnitude < 1e-3f) return fallback;
        float tilt = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(Vector3.Dot(to, f), -1f, 1f)) * Mathf.Rad2Deg, -c.hintArrowMaxTilt, c.hintArrowMaxTilt) * Mathf.Deg2Rad;
        return (Mathf.Cos(tilt) * onPlane.normalized + Mathf.Sin(tilt) * f).normalized;
    }

    /// <summary>
    /// The unit direction on the view plane (perpendicular to the gaze f) towards the target t. Inside hintBehindCone of
    /// straight behind the target has none of its own: the side the trainee has turned less (W1.2, as for `alone`).
    /// </summary>
    Vector3 OffViewSide(GuidedAction a, Vector3 t, Vector3 f, Vector3 r, PrototypeSettings c)
    {
        Vector3 onPlane = t - Vector3.Dot(t, f) * f;
        bool behind = Vector3.Dot(t, f) < 0f && onPlane.magnitude < Mathf.Sin(Mathf.Clamp(c.hintBehindCone, 0f, 89f) * Mathf.Deg2Rad);
        if (behind || onPlane.sqrMagnitude < 1e-8f) return r * SideTurnedLess(a);
        return onPlane.normalized;
    }

    /// <summary>+1 (right) or -1 (left): the side the trainee has turned less; `alone` keeps its own count.</summary>
    int SideTurnedLess(GuidedAction a)
    {
        if (a != null && a.cue == "alone") return GuidedActions.SideToTurn(a);
        return turnedRight <= turnedLeft ? 1 : -1;
    }

    /// <summary>The panel's back for the text alone, or grown down to hold the arrow's place under it.</summary>
    void LayOutBack(bool withArrow)
    {
        if (back == null) return;
        int k = (shownLines - 1) * 2 + (withArrow ? 1 : 0);
        if (panelMeshes[k] == null)
            panelMeshes[k] = RoundedPanel(panelWidth, TextHeight + (withArrow ? ArrowArea : 0f), 0.035f);
        back.sharedMesh = panelMeshes[k];
        back.transform.localScale = Vector3.one;
        back.transform.localPosition = new Vector3(0f, withArrow ? -ArrowArea / 2f : 0f, 0f);
    }

    /// <summary>What the arrow points at for this action, in the world.</summary>
    public Vector3 TargetOf(GuidedAction a)
    {
        Vector3 eye = head.position;
        Vector3 forward = FlatForward(head);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        switch (a.cue)
        {
            case "palm":
                if (actions.TryGetHand(true, out HandFrame hand)) return hand.PalmCentre;
                return eye + right * 0.2f + forward * 0.3f + Vector3.down * 0.45f;
            case "factory":
                if (actions.FactoryTarget != null) return actions.FactoryTarget.position;
                break;
            case "watch":
                var watch = actions.Watch;
                if (watch != null && watch.Shown) return watch.transform.position;
                if (actions.TryGetHand(false, out HandFrame left)) return left.Wrist;
                return eye - right * 0.2f + forward * 0.3f + Vector3.down * 0.45f;
            case "alone":
                return eye + right * (GuidedActions.SideToTurn(a) * 5f);
            case "harness":
                // Slice 3, W3: the harness itself, on the pallets or in the hand (the middle of its mesh box).
                if (actions.Harness != null) return actions.Harness.Centre;
                break;
            case "must_cross":
                if (actions.FarSideTarget != null) return actions.FarSideTarget.position;
                break;
            case "plank":
                if (actions.PlankTarget != null) return actions.PlankTarget.position;
                break;
            case "step_on":
                // Walk mode (slice 2, B4): the mark the head has to reach on the plank (s = 0.3), on its rest line, so
                // the arrow is right wherever the trainee has walked or turned to. The plank's near end is the start
                // spot itself, under the feet.
                var walkFrame = actions.Placement;
                if (walkFrame != null && walkFrame.StartSpot != null)
                {
                    Vector3 mark = walkFrame.PointAt(actions.StepOnS, 0f);
                    if (plankStart != null) mark.y = plankStart.position.y;
                    return mark;
                }
                if (plankStart != null) return plankStart.position;
                if (actions.PlankTarget != null) return actions.PlankTarget.position;
                break;
            case "one_more":
            {
                Vector3 along = plankAxis != null ? Flat(plankAxis.forward, forward) : forward;
                float top = plankStart != null ? plankStart.position.y : eye.y - 1.6f;
                // Well past the panel (1.5 m ahead), so the arrow points on along the plank, not back at the feet.
                return new Vector3(eye.x, top, eye.z) + along * 4f;
            }
        }
        return eye + forward * 5f;
    }

    /// <summary>The head's forward on the ground plane (its up when it looks straight down or up), normalised.</summary>
    public static Vector3 FlatForward(Transform t) => Flat(t.forward, Flat(t.up, Vector3.forward));

    static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-4f ? v.normalized : fallback;
    }

    /// <summary>
    /// Makes whatever part is missing (a HintDisplay added in code, as in tests, has none): the panel, its back, the
    /// text and the arrow, with plain unlit materials. The scene builder makes them with its own materials. The arrow's
    /// mesh is always made here at hintArrowLength, so a scene saved with slice 2's small arrow gets the new one.
    /// </summary>
    void EnsureParts()
    {
        if (panel == null)
        {
            panel = new GameObject("Panel").transform;
            panel.SetParent(transform, false);
            panel.gameObject.SetActive(false);
        }
        if (back == null)
        {
            var go = new GameObject("Back");
            go.transform.SetParent(panel, false);
            back = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = PlainMaterial(new Color(0.04f, 0.045f, 0.05f, 1f));
        }
        if (back.sharedMesh == null) back.sharedMesh = RoundedPanel(panelWidth, lineHeight + 0.07f, 0.035f);
        if (text == null)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(panel, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.005f);
            text = go.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            text.fontSize = 64;
            text.characterSize = 0.0088f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
            if (font != null) go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }
        if (arrow == null)
        {
            var go = new GameObject("Arrow");
            go.transform.SetParent(panel, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = PlainMaterial(new Color(1f, 0.82f, 0.25f, 1f));
            arrow = go.transform;
            arrowMeshSet = false;
        }
        if (!arrowMeshSet)
        {
            var filter = arrow.GetComponent<MeshFilter>();
            if (filter != null) filter.sharedMesh = ArrowMesh(Cfg.hintArrowLength);
            arrowMeshSet = true;
        }
    }

    static Material PlainMaterial(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) return null;
        var material = new Material(shader) { color = color };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        return material;
    }

    /// <summary>
    /// Unlit, one colour (its alpha blended), no depth test, at the given queue: the font shader the hint text already
    /// uses (taken from the text's own material, so it is surely in the build and renders in both eyes exactly as the
    /// text does), on a white texture. Null when there is no such shader (the part then keeps its depth-tested material).
    /// The meshes carry white vertex colours, which this shader multiplies by.
    /// </summary>
    static Material OverSceneMaterial(Color color, Shader textShader, string name, int queue)
    {
        var shader = textShader != null ? textShader : Shader.Find("GUI/Text Shader");
        if (shader == null) return null;
        var material = new Material(shader) { name = name, color = color, mainTexture = Texture2D.whiteTexture };
        material.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
        material.renderQueue = queue;
        return material;
    }

    /// <summary>
    /// A flat rounded rectangle facing -z (towards a viewer on its -z side, as a TextMesh reads), centred, metres.
    /// </summary>
    public static Mesh RoundedPanel(float width, float height, float radius, int cornerSegments = 6)
    {
        radius = Mathf.Min(radius, Mathf.Min(width, height) / 2f);
        var outline = new System.Collections.Generic.List<Vector3>();
        Vector2[] centres =
        {
            new Vector2(width / 2f - radius, height / 2f - radius),
            new Vector2(-width / 2f + radius, height / 2f - radius),
            new Vector2(-width / 2f + radius, -height / 2f + radius),
            new Vector2(width / 2f - radius, -height / 2f + radius),
        };
        for (int c = 0; c < 4; c++)
        {
            for (int i = 0; i <= cornerSegments; i++)
            {
                float angle = (c * 90f + 90f * i / cornerSegments) * Mathf.Deg2Rad;
                outline.Add(new Vector3(centres[c].x + Mathf.Cos(angle) * radius, centres[c].y + Mathf.Sin(angle) * radius, 0f));
            }
        }
        var vertices = new System.Collections.Generic.List<Vector3> { Vector3.zero };
        vertices.AddRange(outline);
        var triangles = new System.Collections.Generic.List<int>();
        for (int i = 0; i < outline.Count; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % outline.Count;
            // The outline runs counter-clockwise as seen from the -z side; Unity's front faces wind clockwise, so reversed.
            triangles.Add(0); triangles.Add(b); triangles.Add(a);
        }
        var normals = new Vector3[vertices.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;
        // White vertex colours, for the font shader of the over-scene back (it multiplies by them).
        var colours = new Color[vertices.Count];
        for (int i = 0; i < colours.Length; i++) colours[i] = Color.white;
        var mesh = new Mesh { name = "HintPanel" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.colors = colours;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// A 3D arrow along +z, centred on the origin (so it turns about its middle): a square shaft and a four-sided head,
    /// <paramref name="length"/> metres long (W1.2: about 0.3 m), the proportions of slice 2's arrow a little thickened.
    /// White vertex colours, for the font shader that multiplies by them.
    /// </summary>
    public static Mesh ArrowMesh(float length = 0.3f)
    {
        length = Mathf.Max(0.01f, length);
        float tail = -length / 2f, tip = length / 2f;
        float shaft = tail + 0.57f * length, half = 0.05f * length, headHalf = 0.17f * length;
        var v = new System.Collections.Generic.List<Vector3>();
        var t = new System.Collections.Generic.List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }
        Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        // Shaft: four sides and the tail cap (outward winding, clockwise seen from outside).
        Quad(P(-half, half, tail), P(-half, half, shaft), P(half, half, shaft), P(half, half, tail));
        Quad(P(half, -half, tail), P(half, -half, shaft), P(-half, -half, shaft), P(-half, -half, tail));
        Quad(P(half, half, tail), P(half, half, shaft), P(half, -half, shaft), P(half, -half, tail));
        Quad(P(-half, -half, tail), P(-half, -half, shaft), P(-half, half, shaft), P(-half, half, tail));
        Quad(P(-half, -half, tail), P(-half, half, tail), P(half, half, tail), P(half, -half, tail));
        // Head: a square base and four faces to the tip.
        Vector3 point = P(0, 0, tip);
        Vector3 a0 = P(-headHalf, headHalf, shaft), a1 = P(headHalf, headHalf, shaft), a2 = P(headHalf, -headHalf, shaft), a3 = P(-headHalf, -headHalf, shaft);
        Quad(a3, a0, a1, a2);
        Tri(a0, point, a1);
        Tri(a1, point, a2);
        Tri(a2, point, a3);
        Tri(a3, point, a0);
        var colours = new Color[v.Count];
        for (int i = 0; i < colours.Length; i++) colours[i] = Color.white;
        var mesh = new Mesh { name = "HintArrow" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.colors = colours;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
