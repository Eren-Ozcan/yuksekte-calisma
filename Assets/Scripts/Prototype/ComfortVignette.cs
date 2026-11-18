using UnityEngine;

/// <summary>
/// Narrows the view during any artificial motion (DESIGN 8, 12.4), using Meta's OVRVignette on the eye camera.
/// The vignette is world-independent and head-locked, which is what a comfort vignette needs.
///
/// Three sources: a motion of the film (glide, fall) and the stick walk narrow it fully (to vignetteFovMoving); the
/// smooth turn (build contract slice 3, W1.3) narrows it in proportion to the turn rate, the full rate as far as the
/// walk, so a slow turn barely shows it and a fast one gets the same protection as walking. The narrowest wins.
/// </summary>
public class ComfortVignette : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [SerializeField] OVRVignette vignette;

    bool moving;
    bool stickMoving;
    float turnAmount;
    float current = float.NaN;

    /// <summary>
    /// Narrowed now or narrowing: a motion of the film (glide, fall), the thumbstick walking the trainee (walk mode,
    /// slice 2 B1) or the smooth turn turning them (slice 3 W1.3). Public for tests.
    /// </summary>
    public bool Moving => moving || stickMoving || turnAmount > 1e-3f;

    /// <summary>The vertical field of view the vignette is heading to now, degrees (smaller is narrower). Public for tests.</summary>
    public float TargetFov
    {
        get
        {
            if (settings == null) return 0f;
            if (moving || stickMoving) return settings.vignetteFovMoving;
            return Mathf.Lerp(settings.vignetteFovIdle, settings.vignetteFovMoving, turnAmount);
        }
    }

    /// <summary>The vertical field of view of the open area now, degrees. Public for tests.</summary>
    public float CurrentFov
    {
        get
        {
            if (float.IsNaN(current)) current = settings != null ? settings.vignetteFovIdle : 0f;
            return current;
        }
    }

    void Start()
    {
        if (settings == null) return;
        current = settings.vignetteFovIdle;
        if (vignette != null)
        {
            vignette.VignetteFalloffDegrees = settings.vignetteFalloffDegrees;
            vignette.VignetteColor = Color.black;
        }
        ApplyFov();
    }

    public void SetMoving(bool value)
    {
        moving = value;
    }

    /// <summary>The thumbstick walks the trainee (a second source, so the film's motions and the stick never clear each other).</summary>
    public void SetStickMoving(bool value)
    {
        stickMoving = value;
    }

    /// <summary>
    /// The smooth turn's rate as a part of its full rate, 0 to 1 (a third source): the vignette narrows that part of the
    /// way from open to the walk's narrowing.
    /// </summary>
    public void SetTurnAmount(float amount)
    {
        turnAmount = Mathf.Clamp01(amount);
    }

    void Update()
    {
        if (settings == null) return;
        Step(Time.deltaTime);
    }

    /// <summary>One step towards <see cref="TargetFov"/>. Public so tests drive it without frames.</summary>
    public void Step(float dt)
    {
        if (settings == null) return;
        float target = TargetFov;
        float now = CurrentFov;
        // Close fast, open slowly (DESIGN 8: the view is narrowed during any artificial motion, including the fall).
        float seconds = target < now ? settings.vignetteCloseTime : settings.vignetteTransition;
        float rate = (settings.vignetteFovIdle - settings.vignetteFovMoving) / Mathf.Max(0.01f, seconds);
        current = Mathf.MoveTowards(now, target, rate * dt);
        ApplyFov();
    }

    void ApplyFov()
    {
        if (vignette == null) return;
        vignette.VignetteFieldOfView = current;
        // Skip the vignette's draw entirely when it is fully open.
        vignette.enabled = current < settings.vignetteFovIdle - 0.5f;
    }
}
