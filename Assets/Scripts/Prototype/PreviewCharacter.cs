using UnityEngine;

/// <summary>
/// Desktop preview only: a grey-box worker standing where the trainee's head is, so the film can be watched from a
/// free camera. Walks (legs and arms swing) while the scene carries the trainee, holds the arms out for balance on the
/// plank, and at `kick` falls to the street with real gravity, tumbling, and lies there until the run moves to the
/// bedroom. Hidden in the bedroom and at the end; back on the start spot at Idle.
/// The trainee's own view never rotates (DESIGN 12.2); this body is only seen from outside.
/// </summary>
public class PreviewCharacter : MonoBehaviour
{
    [SerializeField] Transform head;
    [SerializeField] Transform rig;
    [SerializeField] FilmDirector director;
    [SerializeField] PrototypeSettings settings;
    [SerializeField] RigPlacement placement;

    public enum State { Following, Falling, Lying, Away }

    State state;
    float timer;
    Transform body, legLeft, legRight, armLeft, armRight;
    Renderer[] renderers;
    bool visible = true;
    Vector3 fallStart;
    Quaternion fallStartRotation;
    Vector3 fallSide;
    Vector3 lastPosition;
    float walkPhase;
    float walkWeight;
    float balance;

    public State Current => state;
    public bool Falling => state == State.Falling;
    public bool Lying => state == State.Lying;
    public Transform Body => body;
    /// <summary>Leg swing angle now, degrees (left leg; the right one is opposite).</summary>
    public float LegSwing { get; private set; }

    void Awake()
    {
        body = BuildFigure().transform;
        renderers = body.GetComponentsInChildren<Renderer>();
    }

    public void SetVisible(bool value)
    {
        visible = value;
        ApplyVisible();
    }

    void ApplyVisible()
    {
        bool show = visible && state != State.Away;
        foreach (var r in renderers) r.enabled = show;
    }

    void LateUpdate()
    {
        var phase = director != null ? director.Current : FilmDirector.Phase.Running;
        switch (state)
        {
            case State.Following:
                if (phase == FilmDirector.Phase.Falling) { StartFall(); break; }
                if (phase == FilmDirector.Phase.Black || phase == FilmDirector.Phase.Bedroom || phase == FilmDirector.Phase.Ending)
                {
                    Go(State.Away);
                    break;
                }
                Follow(Time.deltaTime);
                break;

            case State.Falling:
                timer += Time.deltaTime;
                Fall(timer);
                break;

            case State.Lying:
                if (phase == FilmDirector.Phase.Bedroom || phase == FilmDirector.Phase.Ending) Go(State.Away);
                else if (phase == FilmDirector.Phase.Idle) Go(State.Following);
                break;

            case State.Away:
                if (phase == FilmDirector.Phase.Idle || phase == FilmDirector.Phase.Running) Go(State.Following);
                break;
        }
    }

    void Go(State next)
    {
        state = next;
        timer = 0f;
        if (next == State.Following) lastPosition = new Vector3(head.position.x, rig.position.y, head.position.z);
        ApplyVisible();
    }

    void Follow(float dt)
    {
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = rig.forward;
        var position = new Vector3(head.position.x, rig.position.y, head.position.z);
        body.SetPositionAndRotation(position, Quaternion.LookRotation(forward));

        Vector3 delta = position - lastPosition;
        lastPosition = position;
        delta.y = 0f;
        float speed = dt > 0f ? delta.magnitude / dt : 0f;
        bool walking = speed > 0.05f && speed < 3f;
        walkWeight = Mathf.MoveTowards(walkWeight, walking ? 1f : 0f, dt * 4f);
        if (walking) walkPhase += Mathf.PI * speed / 0.45f * dt;
        bool onPlank = placement != null && placement.HeadS > settings.onPlankS;
        balance = Mathf.MoveTowards(balance, onPlank ? 1f : 0f, dt * 1.5f);
        Pose(Mathf.Sin(walkPhase) * 28f * walkWeight, balance, 0f);
    }

    void StartFall()
    {
        state = State.Falling;
        timer = 0f;
        fallStart = body.position;
        fallStartRotation = body.rotation;
        // Off to the side the plank kicks out to: the plank's local right is world +x at the start spot.
        fallSide = rig.right;
        ApplyVisible();
    }

    void Fall(float t)
    {
        float g = settings != null ? settings.gravity : 9.8f;
        float ground = -(settings != null ? settings.slabHeight : 9f);
        var position = fallStart + fallSide * (0.9f * t) + Vector3.down * (0.5f * g * t * t);
        if (position.y <= ground)
        {
            position.y = ground + 0.12f;
            body.position = position;
            body.rotation = Quaternion.AngleAxis(90f, Vector3.Cross(Vector3.up, fallSide)) * fallStartRotation;
            Pose(10f, 0.4f, 0f);
            Go(State.Lying);
            return;
        }
        body.position = position;
        // Tips over towards the fall side and turns a little; arms and legs flail.
        float tip = Mathf.Min(100f, t * 120f);
        body.rotation = Quaternion.AngleAxis(tip, Vector3.Cross(Vector3.up, fallSide)) * Quaternion.AngleAxis(t * 40f, Vector3.up) * fallStartRotation;
        Pose(Mathf.Sin(t * 14f) * 35f, 1f, Mathf.Sin(t * 11f) * 50f);
    }

    /// <summary>Leg swing (degrees), arms out for balance (0..1), extra arm flail (degrees).</summary>
    void Pose(float legSwing, float armsOut, float flail)
    {
        LegSwing = legSwing;
        legLeft.localRotation = Quaternion.Euler(legSwing, 0f, 0f);
        legRight.localRotation = Quaternion.Euler(-legSwing, 0f, 0f);
        float spread = 70f * armsOut;
        armLeft.localRotation = Quaternion.Euler(-legSwing * 0.8f * (1f - armsOut) + flail, 0f, -spread);
        armRight.localRotation = Quaternion.Euler(legSwing * 0.8f * (1f - armsOut) - flail, 0f, spread);
    }

    GameObject BuildFigure()
    {
        var root = new GameObject("PreviewCharacter");
        var clothes = Lit(new Color(0.22f, 0.3f, 0.45f));
        var skin = Lit(new Color(0.8f, 0.64f, 0.52f));
        var vest = Lit(new Color(0.95f, 0.55f, 0.1f));
        var helmet = Lit(new Color(0.95f, 0.8f, 0.1f));
        var boots = Lit(new Color(0.15f, 0.13f, 0.1f));
        // Legs and arms hang from pivots at the hip and the shoulder, so they can swing.
        legLeft = Pivot(root, new Vector3(-0.1f, 0.84f, 0f));
        legRight = Pivot(root, new Vector3(0.1f, 0.84f, 0f));
        Part(legLeft, PrimitiveType.Cube, new Vector3(0f, -0.42f, 0f), new Vector3(0.14f, 0.84f, 0.16f), clothes);
        Part(legRight, PrimitiveType.Cube, new Vector3(0f, -0.42f, 0f), new Vector3(0.14f, 0.84f, 0.16f), clothes);
        Part(legLeft, PrimitiveType.Cube, new Vector3(0f, -0.78f, 0.05f), new Vector3(0.13f, 0.12f, 0.28f), boots);
        Part(legRight, PrimitiveType.Cube, new Vector3(0f, -0.78f, 0.05f), new Vector3(0.13f, 0.12f, 0.28f), boots);
        Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 1.15f, 0f), new Vector3(0.42f, 0.62f, 0.24f), vest);
        armLeft = Pivot(root, new Vector3(-0.27f, 1.42f, 0f));
        armRight = Pivot(root, new Vector3(0.27f, 1.42f, 0f));
        Part(armLeft, PrimitiveType.Cube, new Vector3(0f, -0.3f, 0f), new Vector3(0.1f, 0.6f, 0.12f), clothes);
        Part(armRight, PrimitiveType.Cube, new Vector3(0f, -0.3f, 0f), new Vector3(0.1f, 0.6f, 0.12f), clothes);
        Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 1.6f, 0f), new Vector3(0.22f, 0.26f, 0.24f), skin);
        Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 1.7f, 0f), new Vector3(0.27f, 0.14f, 0.29f), helmet);
        return root;
    }

    static Transform Pivot(GameObject root, Vector3 position)
    {
        var pivot = new GameObject("Pivot").transform;
        pivot.SetParent(root.transform, false);
        pivot.localPosition = position;
        return pivot;
    }

    static Material Lit(Color color)
    {
        // The site shader, so it is already in the build and takes the lightning flash and the vertigo stretch.
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        var m = new Material(shader);
        m.SetColor("_BaseColor", color);
        return m;
    }

    static void Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }
}
