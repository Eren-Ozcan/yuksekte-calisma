using UnityEngine;

/// <summary>
/// Narrows the view during any artificial motion (DESIGN 8, 12.4), using Meta's OVRVignette on the eye camera.
/// The vignette is world-independent and head-locked, which is what a comfort vignette needs.
/// </summary>
public class ComfortVignette : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [SerializeField] OVRVignette vignette;

    bool moving;
    bool stickMoving;
    float current;

    /// <summary>
    /// Narrowed now or narrowing: a motion of the film (glide, fall) or the thumbstick moving the trainee (walk mode,
    /// slice 2 B1). Public for tests.
    /// </summary>
    public bool Moving => moving || stickMoving;

    void Start()
    {
        current = settings.vignetteFovIdle;
        vignette.VignetteFalloffDegrees = settings.vignetteFalloffDegrees;
        vignette.VignetteColor = Color.black;
        ApplyFov();
    }

    public void SetMoving(bool value)
    {
        moving = value;
    }

    /// <summary>The thumbstick walks or smoothly turns the trainee (a second source, so the film's motions and the stick never clear each other).</summary>
    public void SetStickMoving(bool value)
    {
        stickMoving = value;
    }

    void Update()
    {
        if (settings == null || vignette == null) return;
        bool narrowed = Moving;
        float target = narrowed ? settings.vignetteFovMoving : settings.vignetteFovIdle;
        // Close fast, open slowly (DESIGN 8: the view is narrowed during any artificial motion, including the fall).
        float seconds = narrowed ? settings.vignetteCloseTime : settings.vignetteTransition;
        float rate = (settings.vignetteFovIdle - settings.vignetteFovMoving) / Mathf.Max(0.01f, seconds);
        current = Mathf.MoveTowards(current, target, rate * Time.deltaTime);
        ApplyFov();
    }

    void ApplyFov()
    {
        vignette.VignetteFieldOfView = current;
        // Skip the vignette's draw entirely when it is fully open.
        vignette.enabled = current < settings.vignetteFovIdle - 0.5f;
    }
}
