using UnityEngine;

/// <summary>
/// Vertigo effect (DESIGN 12.6): while the trainee is on the plank and looks down past 45 degrees, the effect rises
/// to full over 2.5 s; once the gaze lifts above 30 degrees it goes back over 4 s. Off from `kick` to the end of the
/// run. What "full" means depends on <see cref="PrototypeSettings.vertigoVariant"/> (package 8, compared as videos):
/// - Stretch (reference): everything below the slab plane stretches downward, 1.0 to 1.6.
/// - Drop: everything below the slab moves straight down by vertigoDrop (5 m).
/// - DollyZoom: the street drops by vertigoDrop and widens about the trainee so its angular size stays the same.
/// - None: nothing.
/// The geometry variants run in the site shader (WorkingAtHeight/Simple Lit Vertigo) through global values, so static
/// batching and baked light stay intact; the camera and its field of view never change (DESIGN 12.2).
/// </summary>
public class VertigoEffect : MonoBehaviour
{
    public static readonly int ScaleId = Shader.PropertyToID("_VertigoScale");
    public static readonly int AreaId = Shader.PropertyToID("_VertigoArea");
    public static readonly int DropId = Shader.PropertyToID("_VertigoDrop");
    public static readonly int WidenId = Shader.PropertyToID("_VertigoWiden");
    public static readonly int EyeId = Shader.PropertyToID("_VertigoEye");

    [SerializeField] PrototypeSettings settings;
    [SerializeField] RigPlacement placement;
    [SerializeField] Transform head;

    bool engaged;
    Vector2 centre;

    public PrototypeSettings Settings { get => settings; set => settings = value; }
    /// <summary>The Stretch variant's vertical scale (1 in the other variants).</summary>
    public float Scale { get; private set; } = 1f;
    /// <summary>How far the effect is in, 0 .. vertigoStrength, whatever the variant.</summary>
    public float Progress { get; private set; }
    public bool Frozen { get; private set; }
    /// <summary>False outside a run (Idle, bedroom): the effect stays at 1.</summary>
    public bool Active { get; set; }
    public VertigoVariant Variant => settings.vertigoVariant;

    /// <summary>Full stretch with the current strength setting.</summary>
    public float MaxScale => 1f + (settings.vertigoMaxScale - 1f) * Mathf.Clamp01(settings.vertigoStrength);

    /// <summary>Eye height above the slab used for the dolly's widening (standing eye on the plank), metres.</summary>
    const float EyeAboveSlab = 1.7f;

    void OnEnable()
    {
        // Centred under the plank (site origin: the plank runs along z across the gap at x = 0).
        Shader.SetGlobalVector(AreaId, new Vector4(0f, settings.gapWidth / 2f, settings.vertigoAreaInner, settings.vertigoAreaOuter));
        centre = new Vector2(0f, settings.gapWidth / 2f);
        Apply();
    }

    void Start() => WidenCullingBounds();

    void OnDisable()
    {
        Progress = 0f;
        Scale = 1f;
        Apply();
    }

    /// <summary>
    /// The effect moves vertices in the shader, so culling must use the moved extent: every renderer that reaches
    /// below the slab plane gets its bounds grown to cover the largest any variant can move it (down for all of
    /// them, sideways for the dolly). Still renderers get world bounds; moving ones (cars, the truck,
    /// the pedestrian) get local bounds, which move with them.
    /// </summary>
    public void WidenCullingBounds()
    {
        float stretch = Mathf.Max(0f, settings.vertigoMaxScale - 1f);
        float dropScale = settings.vertigoDrop / Mathf.Max(1f, settings.slabHeight);
        float widen = settings.vertigoDrop / (settings.slabHeight + EyeAboveSlab);
        float sideways = widen * (settings.vertigoAreaOuter + settings.gapWidth);
        int widened = 0;
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // Pooled cars and the scripted pass-bys start inactive; their bounds are not valid then, their pivot is.
            bool live = r.enabled && r.gameObject.activeInHierarchy;
            Bounds world = r.bounds;
            float minY = live ? world.min.y : r.transform.position.y;
            if (minY >= 0f) continue;
            float down = -minY * Mathf.Max(stretch, dropScale) + settings.vertigoDrop + 0.5f;
            // Sideways growth scales with depth below the slab (zero at the slab, full at the street).
            float side = sideways * Mathf.Clamp01(-minY / Mathf.Max(1f, settings.slabHeight)) + 0.5f;
            if (live && r.isPartOfStaticBatch)
            {
                world.Encapsulate(new Vector3(world.center.x, world.min.y - down, world.center.z));
                world.Expand(new Vector3(2f * side, 0f, 2f * side));
                r.bounds = world;
            }
            else
            {
                Bounds local = r.localBounds;
                var scale = r.transform.lossyScale;
                float sy = Mathf.Max(1e-4f, Mathf.Abs(scale.y));
                float sh = Mathf.Max(1e-4f, Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
                local.Encapsulate(new Vector3(local.center.x, local.min.y - down / sy, local.center.z));
                local.Expand(new Vector3(2f * side / sh, 0f, 2f * side / sh));
                r.localBounds = local;
            }
            widened++;
        }
        Debug.Log($"[Vertigo] Culling bounds widened on {widened} renderers below the slab plane.");
    }

    /// <summary>Holds the current value for the rest of the run (the director resets to nothing first at `kick`).</summary>
    public void Freeze() => Frozen = true;

    /// <summary>Back to nothing and unfrozen.</summary>
    public void ResetEffect()
    {
        Frozen = false;
        engaged = false;
        Progress = 0f;
        Scale = 1f;
        Apply();
    }

    void Update()
    {
        if (head == null || placement == null) return;
        float pitchDown = Mathf.Asin(Mathf.Clamp(-head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        bool onPlank = Active && placement.HeadS > settings.onPlankS;
        Step(Time.deltaTime, pitchDown, onPlank, head.position);
    }

    /// <summary>One update: gaze angle below the horizon in degrees, and whether the trainee is out on the plank.</summary>
    public void Step(float dt, float pitchDownDegrees, bool onPlank) => Step(dt, pitchDownDegrees, onPlank, null);

    /// <summary>One update; the head position (optional) centres the dolly widening on the trainee.</summary>
    public void Step(float dt, float pitchDownDegrees, bool onPlank, Vector3? headPosition)
    {
        if (Frozen) return;
        if (onPlank && pitchDownDegrees > settings.vertigoLookDown) engaged = true;
        else if (!onPlank || pitchDownDegrees < settings.vertigoLookUp) engaged = false;

        // The centre follows the trainee only while nothing is moved, so the world never slides with the head.
        if (headPosition.HasValue && Progress <= 0f) centre = new Vector2(headPosition.Value.x, headPosition.Value.z);
        // Rates are set by the full range, so a weaker setting reaches its smaller peak sooner.
        float target = engaged ? Mathf.Clamp01(settings.vertigoStrength) : 0f;
        float rate = engaged ? 1f / Mathf.Max(0.01f, settings.vertigoRampUp) : 1f / Mathf.Max(0.01f, settings.vertigoRampDown);
        Progress = Mathf.MoveTowards(Progress, target, rate * dt);
        Apply();
    }

    /// <summary>Sets the shader globals for the current variant and progress.</summary>
    void Apply()
    {
        var variant = settings != null ? settings.vertigoVariant : VertigoVariant.Stretch;
        float p = Progress;
        float slab = settings != null ? settings.slabHeight : 9f;
        float drop = settings != null ? settings.vertigoDrop : 5f;
        Scale = variant == VertigoVariant.Stretch && settings != null ? 1f + (settings.vertigoMaxScale - 1f) * p : 1f;
        float scale = Scale, dropNow = 0f, widen = 0f;
        switch (variant)
        {
            case VertigoVariant.Drop:
                dropNow = drop * p;
                break;
            case VertigoVariant.DollyZoom:
                // Down by the drop at street depth (a stretch about the slab), wider by the same ratio the street's
                // distance from the eye grows, so the street covers the same part of the view.
                scale = 1f + drop / slab * p;
                widen = drop / (slab + EyeAboveSlab) * p;
                break;
        }
        Shader.SetGlobalFloat(ScaleId, scale);
        Shader.SetGlobalFloat(DropId, dropNow);
        Shader.SetGlobalFloat(WidenId, widen);
        Shader.SetGlobalVector(EyeId, new Vector4(centre.x, 0f, centre.y, slab));
    }

    /// <summary>Where a point below the slab is drawn now (the shader's VertigoStretch on the CPU); for checks.</summary>
    public static Vector3 Deform(Vector3 p)
    {
        if (p.y >= 0f) return p;
        var area = Shader.GetGlobalVector(AreaId);
        float k = 1f;
        if (area.w > 0f)
            k = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(area.z, area.w, Vector2.Distance(new Vector2(p.x, p.z), new Vector2(area.x, area.y))));
        float s = 1f + (Mathf.Max(Shader.GetGlobalFloat(ScaleId), 1f) - 1f) * k;
        var eye = Shader.GetGlobalVector(EyeId);
        float depth = eye.w > 0f ? Mathf.Clamp01(-p.y / eye.w) : 0f;
        var q = p;
        q.y = p.y * s - Shader.GetGlobalFloat(DropId) * k * Mathf.Clamp01((-p.y - 0.3f) / 0.2f);
        float w = 1f + Shader.GetGlobalFloat(WidenId) * k * depth;
        q.x = eye.x + (p.x - eye.x) * w;
        q.z = eye.z + (p.z - eye.z) * w;
        return q;
    }
}
