using UnityEngine;

/// <summary>
/// Weather and small events around the trainee (DESIGN 5, 9, 12.8, 13.3):
/// - Rain: streak particles in a fixed box of world around the start spot and the plank (attached to the world, not
///   the head). A gust tilts new streaks for a moment.
/// - Lightning: a brief global flash through the site shader's _LightningFlash (the scene's light is baked, so a light's
///   intensity would not reach it). Single flash or double flash.
/// - Grit: a few concrete crumbs roll off the slab edge beside the plank and fall to the street.
/// - Lightning also lights up the haze: the fog colour (and the eye camera's background, which matches it) brightens
///   with the flash. A distant flash (the intro, DESIGN 14) is mostly that glow, with little light on the surfaces.
/// - Voices fog (DESIGN 14: voices, one_more): the scene's linear fog closes in around the plank until the city and the
///   OSB fade out, then opens again. Only RenderSettings fog distances change: no extra pass, no camera change.
/// Built at start from code; only materials come from the scene.
/// </summary>
public class SceneEffects : MonoBehaviour
{
    public static readonly int FlashId = Shader.PropertyToID("_LightningFlash");

    [SerializeField] PrototypeSettings settings;
    [SerializeField] Material rainMaterial;
    [SerializeField] Material gritMaterial;
    [Tooltip("Centre of the rain box, world (over the start spot and the plank).")]
    [SerializeField] Vector3 rainCentre = new Vector3(0f, 7f, 2f);
    [SerializeField] Vector3 rainSize = new Vector3(14f, 1f, 16f);
    [SerializeField] float rainRate = 1400f;
    [Tooltip("Where the grit leaves the slab edge, world (beside the plank).")]
    [SerializeField] Vector3 gritOrigin = new Vector3(0.45f, 0.02f, 0f);
    [Tooltip("The trainee's eye camera: its background follows the fog colour during a flash.")]
    [SerializeField] Camera eyeCamera;

    ParticleSystem rain;
    ParticleSystem fallStreaks;
    Transform fallFollow;
    Transform[] grit;
    Vector3[] gritVelocity;
    float gritTime = -1f;
    float flashTime = -1f;
    bool doubleFlash;
    float gustTime = -1f;
    float flashSurface = 1f;
    bool baseCaptured;
    float baseFogStart, baseFogEnd;
    Color baseFogColour;
    float fogClosed, fogTarget, fogRate;
    float darkness, darkPulse;

    public float Flash { get; private set; }
    /// <summary>Fog glow added at this moment by lightning, 0 to the glow setting.</summary>
    public float FogGlow { get; private set; }
    /// <summary>How far the voices fog has closed in, 0 open to 1 closed.</summary>
    public float FogClosed => fogClosed;
    /// <summary>Dark fog (vertigo variant DarkFog): 0 none to 1 fully dark.</summary>
    public float Darkness => darkness;
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    public bool Raining => rain != null && rain.isPlaying;
    public bool GritFalling => gritTime >= 0f;

    void Awake()
    {
        CaptureFog();
        BuildRain();
        BuildFallStreaks();
        BuildGrit();
        Shader.SetGlobalFloat(FlashId, 0f);
    }

    void OnDisable()
    {
        Shader.SetGlobalFloat(FlashId, 0f);
        if (baseCaptured) { FogGlow = 0f; fogClosed = fogTarget = 0f; darkness = darkPulse = 0f; ApplyFog(); }
    }

    /// <summary>Remembers the scene's own fog as the open state (once).</summary>
    void CaptureFog()
    {
        if (baseCaptured) return;
        baseCaptured = true;
        baseFogStart = RenderSettings.fogStartDistance;
        baseFogEnd = RenderSettings.fogEndDistance;
        baseFogColour = RenderSettings.fogColor;
    }

    /// <summary>
    /// The dark fog (vertigo variant DarkFog): how dark (0-1) and the heartbeat pulse at this moment (0-1). Set every
    /// frame by FilmDirector; 0, 0 gives the scene's own fog back.
    /// </summary>
    public void SetDarkness(float amount, float pulse)
    {
        amount = Mathf.Clamp01(amount);
        pulse = Mathf.Clamp01(pulse);
        if (Mathf.Approximately(amount, darkness) && Mathf.Approximately(pulse, darkPulse)) return;
        darkness = amount;
        darkPulse = pulse;
        CaptureFog();
        ApplyFog();
    }

    /// <summary>Heartbeat pulse envelope, seconds after a beat: up over the attack, then easing back. Public for tests.</summary>
    public static float BeatPulse(float sinceBeat, float attack, float release)
    {
        if (sinceBeat < 0f) return 0f;
        if (sinceBeat < attack) return sinceBeat / Mathf.Max(0.001f, attack);
        return Mathf.Exp(-(sinceBeat - attack) / Mathf.Max(0.001f, release));
    }

    /// <summary>The fog closes in around the plank over the given seconds (`voices`).</summary>
    public void CloseFog(float seconds) => FogTo(1f, seconds);

    /// <summary>The fog opens again to the scene's own distances (`one_more`).</summary>
    public void OpenFog(float seconds) => FogTo(0f, seconds);

    void FogTo(float target, float seconds)
    {
        CaptureFog();
        fogTarget = target;
        fogRate = Mathf.Abs(target - fogClosed) / Mathf.Max(0.01f, seconds);
    }

    /// <summary>Linear fog distances for a closed-in amount (0 open, 1 closed), eased; public for tests.</summary>
    public static Vector2 FogDistances(float closed, Vector2 open, Vector2 shut)
    {
        float u = Mathf.Clamp01(closed);
        u = u * u * (3f - 2f * u);
        return Vector2.Lerp(open, shut, u);
    }

    void ApplyFog()
    {
        if (settings != null)
        {
            var d = FogDistances(fogClosed, new Vector2(baseFogStart, baseFogEnd),
                new Vector2(settings.voicesFogStart, settings.voicesFogEnd));
            float u = darkness * darkness * (3f - 2f * darkness);
            if (u > 0f)
            {
                float squeeze = 1f - settings.darkFogPulse * darkPulse;
                d = Vector2.Lerp(d, new Vector2(settings.darkFogStart * squeeze, settings.darkFogEnd * squeeze), u);
            }
            RenderSettings.fogStartDistance = d.x;
            RenderSettings.fogEndDistance = d.y;
        }
        Color baseColour = baseFogColour;
        if (settings != null && darkness > 0f)
            baseColour = Color.Lerp(baseFogColour, settings.darkFogColour, darkness * darkness * (3f - 2f * darkness));
        Color fog = baseColour + new Color(FogGlow, FogGlow, FogGlow * 1.08f, 0f);
        RenderSettings.fogColor = fog;
        if (eyeCamera != null && eyeCamera.clearFlags == CameraClearFlags.SolidColor) eyeCamera.backgroundColor = fog;
    }

    void BuildRain()
    {
        if (rainMaterial == null) return;
        var go = new GameObject("Rain");
        go.transform.SetParent(transform, false);
        go.transform.position = rainCentre;
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = rain.main;
        main.loop = true;
        main.duration = 5f;
        main.startLifetime = 1.6f;
        main.startSpeed = 0f;
        main.startSize = 0.012f;
        main.startColor = new Color(0.8f, 0.85f, 0.9f, 0.35f);
        main.maxParticles = 3000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true;

        var emission = rain.emission;
        emission.rateOverTime = rainRate;

        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = rainSize;

        // Falling straight down with a slight lean from the wind behind (DESIGN 5: wind from behind).
        var velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        velocity.y = new ParticleSystem.MinMaxCurve(-9.5f, -8f);
        velocity.z = new ParticleSystem.MinMaxCurve(0.6f, 1f);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.045f;
        renderer.lengthScale = 1f;
        renderer.sharedMaterial = rainMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    void BuildGrit()
    {
        if (gritMaterial == null) return;
        grit = new Transform[6];
        gritVelocity = new Vector3[grit.Length];
        for (int i = 0; i < grit.Length; i++)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(piece.GetComponent<Collider>());
            piece.name = "Grit" + i;
            piece.transform.SetParent(transform, false);
            piece.transform.localScale = Vector3.one * (0.025f + 0.012f * (i % 3));
            piece.GetComponent<Renderer>().sharedMaterial = gritMaterial;
            piece.SetActive(false);
            grit[i] = piece.transform;
        }
    }

    /// <summary>
    /// Fall streaks (user decision 2026-12-08, fall variants A and Void): rain streaks rushing upward past the trainee
    /// in a ring 1 to 4 m around the head (never through the face), faster as the fall speeds up. The world's own rain
    /// falls almost as fast as the trainee, so it would not show the speed. Kept world-upright, following the head.
    /// </summary>
    void BuildFallStreaks()
    {
        if (rainMaterial == null) return;
        var go = new GameObject("FallStreaks");
        go.transform.SetParent(transform, false);
        fallStreaks = go.AddComponent<ParticleSystem>();
        fallStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = fallStreaks.main;
        main.loop = true;
        main.startLifetime = 0.5f;
        main.startSpeed = 0f;
        main.startSize = 0.014f;
        main.startColor = new Color(0.82f, 0.86f, 0.9f, 0.45f);
        main.maxParticles = 1500;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = fallStreaks.emission;
        emission.rateOverTime = 2200f;
        var shape = fallStreaks.shape;
        shape.shapeType = ParticleSystemShapeType.Donut;
        shape.radius = 2.5f;
        shape.donutRadius = 1.5f;
        shape.rotation = new Vector3(90f, 0f, 0f);   // the ring lies flat around the head
        shape.position = new Vector3(0f, -5f, 0f);
        var velocity = fallStreaks.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        // All three axes in the same mode (two constants): mixed modes made Unity warn "Particle Velocity curves must
        // all be in the same mode".
        velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.y = new ParticleSystem.MinMaxCurve(18f, 24f);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.04f;
        renderer.lengthScale = 1f;
        renderer.sharedMaterial = rainMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>Starts the upward streaks around the head; null stops them.</summary>
    public void SetFallStreaks(Transform head)
    {
        fallFollow = head;
        if (fallStreaks == null) return;
        if (head != null)
        {
            fallStreaks.transform.SetPositionAndRotation(head.position, Quaternion.identity);
            fallStreaks.Play();
        }
        else fallStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public bool FallStreaksOn => fallStreaks != null && fallStreaks.isPlaying;

    void LateUpdate()
    {
        if (fallFollow != null && fallStreaks != null)
            fallStreaks.transform.SetPositionAndRotation(fallFollow.position, Quaternion.identity);
    }

    public void SetRain(bool on)
    {
        if (rain == null) return;
        if (on && !rain.isPlaying) rain.Play();
        if (!on) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public void Lightning(bool twice = false) => Lightning(twice, 1f);

    /// <summary>
    /// A flash. surface 1: near lightning, full light on the surfaces. Less: a distant flash inside the fog, the haze
    /// glows but the surfaces barely change (DESIGN 14: intro).
    /// </summary>
    public void Lightning(bool twice, float surface)
    {
        CaptureFog();
        flashTime = 0f;
        doubleFlash = twice;
        flashSurface = Mathf.Clamp01(surface);
    }

    /// <summary>Gust from behind-left (13.3): new rain streaks lean for a moment.</summary>
    public void Gust() => gustTime = 0f;

    public void DropGrit()
    {
        if (grit == null) return;
        gritTime = 0f;
        for (int i = 0; i < grit.Length; i++)
        {
            grit[i].gameObject.SetActive(true);
            grit[i].position = gritOrigin + new Vector3(0.04f * i, 0f, -0.03f * (i % 2));
            // Rolled off the edge: a little forward speed out over the void, some spread.
            gritVelocity[i] = new Vector3(0.05f * (i - 2), 0f, 0.35f + 0.06f * i);
        }
    }

    public void ResetEffects()
    {
        flashTime = -1f;
        // A gust cut short by the reset would leave the rain leaning into the next run.
        if (gustTime >= 0f && rain != null) LeanRain(0f);
        gustTime = -1f;
        Flash = 0f;
        Shader.SetGlobalFloat(FlashId, 0f);
        CaptureFog();
        FogGlow = 0f;
        fogClosed = fogTarget = 0f;
        darkness = darkPulse = 0f;
        ApplyFog();
        gritTime = -1f;
        if (grit != null) foreach (var g in grit) g.gameObject.SetActive(false);
        SetFallStreaks(null);
    }

    /// <summary>The rain's slant, 0 as built to 1 at the gust's peak.</summary>
    void LeanRain(float lean)
    {
        var velocity = rain.velocityOverLifetime;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.2f + 2.5f * lean, 0.2f + 3f * lean);
        velocity.z = new ParticleSystem.MinMaxCurve(0.6f + 1.5f * lean, 1f + 2f * lean);
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        bool fogChanged = false;
        if (flashTime >= 0f)
        {
            flashTime += dt;
            float envelope = FlashAt(flashTime, doubleFlash, settings.doubleFlashGap);
            Flash = envelope * settings.lightningStrength * flashSurface;
            FogGlow = envelope * settings.lightningFogGlow;
            if (flashTime > 1.2f) { flashTime = -1f; Flash = 0f; FogGlow = 0f; }
            Shader.SetGlobalFloat(FlashId, Flash);
            fogChanged = true;
        }

        if (!Mathf.Approximately(fogClosed, fogTarget))
        {
            fogClosed = Mathf.MoveTowards(fogClosed, fogTarget, fogRate * dt);
            fogChanged = true;
        }
        if (fogChanged && baseCaptured) ApplyFog();

        if (gustTime >= 0f && rain != null)
        {
            gustTime += dt;
            float lean = Mathf.Sin(Mathf.PI * Mathf.Clamp01(gustTime / 1.5f));
            LeanRain(lean);
            if (gustTime > 1.5f) gustTime = -1f;
        }

        if (gritTime >= 0f)
        {
            gritTime += dt;
            float ground = -settings.slabHeight;
            bool any = false;
            for (int i = 0; i < grit.Length; i++)
            {
                var g = grit[i];
                if (!g.gameObject.activeSelf) continue;
                // Rolls the few centimetres to the edge, then falls freely.
                if (g.position.z > 0.02f || gritTime > 0.25f) gritVelocity[i].y -= settings.gravity * dt;
                g.position += gritVelocity[i] * dt;
                g.Rotate(400f * dt, 250f * dt, 0f, Space.Self);
                if (g.position.y <= ground) g.gameObject.SetActive(false);
                else any = true;
            }
            if (!any) gritTime = -1f;
        }
    }

    /// <summary>Flash envelope: a fast rise, a short decay; the double flash repeats it after the gap.</summary>
    public static float FlashAt(float t, bool twice, float gap)
    {
        float a = Pulse(t);
        if (twice) a = Mathf.Max(a, 0.8f * Pulse(t - gap));
        return a;
    }

    static float Pulse(float t)
    {
        if (t < 0f) return 0f;
        if (t < 0.04f) return t / 0.04f;
        return Mathf.Exp(-(t - 0.04f) / 0.12f);
    }
}
