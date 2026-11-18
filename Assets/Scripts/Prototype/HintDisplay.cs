using UnityEngine;

/// <summary>
/// The hint while the voice waits (build contract slice 2, A3): after settings.hintDelay (6 s) of one wait, the action's
/// text on a dark rounded panel about 1.5 m in front, a little below the eye line, and a 3D arrow beside it pointing at
/// what the action is about. It stays until the action completes and hides at once then. Only when the voice waits
/// forever: with slice 1's limits the film does the action itself and no hint shows.
///
/// The panel follows the head with a lag, not locked to it: it eases to the spot in front of the head, so a quick look
/// away leaves it behind for a moment. It is placed in the world, not under the rig; the film carrying the trainee only
/// makes it ease after.
///
/// Arrow targets by cue: palm = the right hand (glove or tracked hand), factory = the factory, watch = the watch,
/// alone = to the side the trainee has turned less so far, must_cross = the far side, plank = the plank target,
/// step_on = the start of the plank (walk mode, with the actions' placement: the s = 0.3 mark on the plank's rest line),
/// one_more = ahead along the plank.
/// </summary>
public class HintDisplay : MonoBehaviour
{
    [SerializeField] GuidedActions actions;
    [Tooltip("Optional; hintDelay from here, else from the GuidedActions' settings, else 6 s.")]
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

    [Header("Placement [test]")]
    [SerializeField] float distance = 1.5f;
    [SerializeField] float belowEye = 0.25f;
    [Tooltip("Seconds the panel takes to come most of the way to its spot in front of the head.")]
    [SerializeField] float followLag = 0.35f;
    [SerializeField] float panelWidth = 0.78f;
    [SerializeField] float lineHeight = 0.065f;
    [SerializeField] float arrowGap = 0.09f;

    /// <summary>Shown now (text and arrow).</summary>
    public bool Shown => panel != null && panel.gameObject.activeSelf;
    /// <summary>The hint's text as written in <see cref="Strings"/> (the panel may break it into two lines); empty when hidden.</summary>
    public string ShownText { get; private set; } = "";
    /// <summary>The cue whose hint shows; empty when hidden.</summary>
    public string ShownCue { get; private set; } = "";
    /// <summary>The arrow: its +z (forward) points at <see cref="TargetPoint"/>.</summary>
    public Transform Arrow => arrow;
    public Transform Panel => panel;
    /// <summary>The point the arrow points at (for alone: a point 5 m to the side to turn to).</summary>
    public Vector3 TargetPoint { get; private set; }
    /// <summary>From the arrow to <see cref="TargetPoint"/>, normalised.</summary>
    public Vector3 TargetDirection { get; private set; } = Vector3.forward;

    public GuidedActions Actions { get => actions; set => Rebind(value); }
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    public Transform Head { get => head; set => head = value; }
    public Transform PlankStart { get => plankStart; set => plankStart = value; }
    public Transform PlankAxis { get => plankAxis; set => plankAxis = value; }

    /// <summary>Seconds into one wait before the hint shows.</summary>
    public float Delay
    {
        get
        {
            if (settings != null) return settings.hintDelay;
            if (actions != null && actions.Settings != null) return actions.Settings.hintDelay;
            return 6f;
        }
    }

    bool placed;
    GuidedActions subscribed;
    // The panel for one and for two lines, made once.
    readonly Mesh[] panelMeshes = new Mesh[2];

    void Awake()
    {
        EnsureParts();
        Hide();
    }

    void OnEnable() => Rebind(actions);

    void OnDisable()
    {
        if (subscribed != null) subscribed.Completed -= OnCompleted;
        subscribed = null;
    }

    void Start()
    {
        if (text == null) return;
        // Over the panel: drawn after it (the panel is transparent, queue 3000).
        var r = text.GetComponent<MeshRenderer>();
        if (r != null && r.sharedMaterial != null) r.material.renderQueue = 3100;
    }

    void Rebind(GuidedActions value)
    {
        if (subscribed != null) subscribed.Completed -= OnCompleted;
        subscribed = null;
        actions = value;
        if (actions != null && isActiveAndEnabled)
        {
            actions.Completed += OnCompleted;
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
        if (a == null || timeline == null || hint.Length == 0 || timeline.HeldFor < Delay - 1e-4f)
        {
            Hide();
            return;
        }
        if (!Shown || ShownCue != a.cue) Show(a.cue, hint);
        Follow(dt);
        Aim(a);
    }

    void Show(string cue, string hint)
    {
        EnsureParts();
        ShownCue = cue;
        ShownText = hint;
        // Two lines at the comma: shorter lines read without turning the head.
        string shown = hint.Replace(", ", ",\n");
        int lines = shown.Split('\n').Length;
        if (text != null) text.text = shown;
        if (back != null)
        {
            back.transform.localScale = Vector3.one;
            int k = Mathf.Clamp(lines, 1, panelMeshes.Length) - 1;
            if (panelMeshes[k] == null) panelMeshes[k] = RoundedPanel(panelWidth, lineHeight * (k + 1) + 0.07f, 0.035f);
            back.sharedMesh = panelMeshes[k];
        }
        if (panel != null) panel.gameObject.SetActive(true);
        placed = false;
    }

    void Hide()
    {
        ShownText = "";
        ShownCue = "";
        placed = false;
        if (panel != null && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
    }

    /// <summary>Eases the panel to its spot in front of the head, facing the eye. The first frame it is put there.</summary>
    void Follow(float dt)
    {
        if (panel == null) return;
        Vector3 forward = FlatForward(head);
        Vector3 spot = head.position + forward * distance + Vector3.down * belowEye;
        Vector3 position = placed ? Vector3.Lerp(panel.position, spot, 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, followLag))) : spot;
        Vector3 away = position - head.position;
        away.y = 0f;
        if (away.sqrMagnitude < 1e-6f) away = forward;
        panel.SetPositionAndRotation(position, Quaternion.LookRotation(away.normalized, Vector3.up));
        placed = true;
    }

    /// <summary>The arrow beside the panel, on the side of the target, pointing at it.</summary>
    void Aim(GuidedAction a)
    {
        if (arrow == null || panel == null) return;
        Vector3 target = TargetOf(a);
        TargetPoint = target;
        float side = Vector3.Dot(target - panel.position, panel.right) >= 0f ? 1f : -1f;
        arrow.position = panel.TransformPoint(new Vector3(side * (panelWidth / 2f + arrowGap), 0f, 0f));
        Vector3 direction = target - arrow.position;
        if (direction.sqrMagnitude < 1e-6f) direction = panel.forward;
        TargetDirection = direction.normalized;
        Vector3 up = Mathf.Abs(Vector3.Dot(TargetDirection, Vector3.up)) > 0.98f ? panel.forward : Vector3.up;
        arrow.rotation = Quaternion.LookRotation(TargetDirection, up);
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
    /// text and the arrow, with plain unlit materials. The scene builder makes them with its own materials.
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
            text.characterSize = 0.007f;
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
        }
        var filter = arrow.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh == null) filter.sharedMesh = ArrowMesh();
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
        var mesh = new Mesh { name = "HintPanel" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A 3D arrow along +z, its tail at the origin: a square shaft and a four-sided head, 0.14 m long.</summary>
    public static Mesh ArrowMesh()
    {
        const float shaft = 0.08f, length = 0.14f, half = 0.008f, headHalf = 0.025f;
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
        Quad(P(-half, half, 0), P(-half, half, shaft), P(half, half, shaft), P(half, half, 0));
        Quad(P(half, -half, 0), P(half, -half, shaft), P(-half, -half, shaft), P(-half, -half, 0));
        Quad(P(half, half, 0), P(half, half, shaft), P(half, -half, shaft), P(half, -half, 0));
        Quad(P(-half, -half, 0), P(-half, -half, shaft), P(-half, half, shaft), P(-half, half, 0));
        Quad(P(-half, -half, 0), P(-half, half, 0), P(half, half, 0), P(half, -half, 0));
        // Head: a square base and four faces to the tip.
        Vector3 tip = P(0, 0, length);
        Vector3 a0 = P(-headHalf, headHalf, shaft), a1 = P(headHalf, headHalf, shaft), a2 = P(headHalf, -headHalf, shaft), a3 = P(-headHalf, -headHalf, shaft);
        Quad(a3, a0, a1, a2);
        Tri(a0, tip, a1);
        Tri(a1, tip, a2);
        Tri(a2, tip, a3);
        Tri(a3, tip, a0);
        var mesh = new Mesh { name = "HintArrow" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
