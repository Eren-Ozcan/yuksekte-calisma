using UnityEngine;

/// <summary>
/// Darkness and text in front of the eyes (DESIGN 4, 11.4, 13.4). Two channels, the darker one wins:
/// - the film's fade (black, cut, fade in, fade out), set by <see cref="FilmDirector"/>;
/// - the "stay in place" dim when the trainee moves away from their spot in film mode.
/// Drives Meta's OVRScreenFade through SetExplicitFade, so a cut is one frame, with no fade animation of its own.
/// One line of head-locked text sits in front of the fade quad and stays readable on black.
/// </summary>
public class ViewFader : MonoBehaviour
{
    [SerializeField] OVRScreenFade screenFade;
    [SerializeField] TextMesh text;

    float level;
    float from, to, start, duration;
    bool animating, eased;
    float dim, dimTarget, dimRate = 2f;
    string filmText = "";
    string dimText = "";
    float clock;

    /// <summary>Film fade level, 0 clear to 1 black.</summary>
    public float FilmLevel => level;
    /// <summary>Where the film's fade is going: the running fade's target, else the level it stands at.</summary>
    public float FilmTarget => animating ? to : level;
    /// <summary>What the trainee sees: the darker of the two channels.</summary>
    public float Level => Mathf.Max(level, dim);
    public string ShownText { get; private set; } = "";
    /// <summary>The film text (Idle, end), without the dim text.</summary>
    public string FilmText => filmText;

    void Start()
    {
        if (text != null)
        {
            // Draw after the fade quad (queue 4999) and through it, so the text stays readable on black.
            // 5000 is the last queue URP draws as transparent.
            var material = text.GetComponent<MeshRenderer>().material;
            material.renderQueue = 5000;
            material.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
        }
    }

    /// <summary>Instant level: a hard cut to black (1) or to clear (0).</summary>
    public void Set(float value)
    {
        animating = false;
        level = Mathf.Clamp01(value);
    }

    /// <summary>Fades from the current level to the target over the given seconds.</summary>
    public void FadeTo(float target, float seconds) => FadeTo(target, seconds, false);

    /// <summary>
    /// Fade-in that reads as eyes opening (DESIGN 13.5, 14: intro): from black to clear on the <see cref="EyesOpen"/>
    /// curve. The film starts and ends with waking, so the intro and the bedroom use this same curve.
    /// </summary>
    public void OpenEyes(float seconds) => FadeTo(0f, seconds, true);

    /// <summary>Eyes-opening curve: a slow first glimpse, then the view opens (smoothstep). u 0..1 to openness 0..1.</summary>
    public static float EyesOpen(float u)
    {
        u = Mathf.Clamp01(u);
        return u * u * (3f - 2f * u);
    }

    void FadeTo(float target, float seconds, bool easeEyes)
    {
        if (seconds <= 0f) { Set(target); return; }
        from = level;
        to = Mathf.Clamp01(target);
        start = clock;
        duration = seconds;
        animating = true;
        eased = easeEyes;
    }

    public void SetText(string value) => filmText = value ?? "";

    /// <summary>The "Yerinde kal" dim: on darkens to about 85 % over the given seconds; off clears it.</summary>
    public void SetDim(bool on, float seconds)
    {
        dimTarget = on ? 0.85f : 0f;
        dimRate = 0.85f / Mathf.Max(0.01f, seconds);
        dimText = on ? Strings.StayInPlace : "";
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        clock += dt;
        if (animating)
        {
            float u = Mathf.Clamp01((clock - start) / duration);
            level = Mathf.Lerp(from, to, eased ? EyesOpen(u) : u);
            if (u >= 1f) animating = false;
        }
        dim = Mathf.MoveTowards(dim, dimTarget, dimRate * dt);
        ShownText = filmText.Length > 0 ? filmText : (dim > 0.3f ? dimText : "");
        Apply();
    }

    void LateUpdate() => Apply();

    void Apply()
    {
        // Applied every frame: OVRScreenFade resets its explicit level when it starts.
        if (screenFade != null) screenFade.SetExplicitFade(Level);
        if (text != null)
        {
            if (text.text != ShownText) text.text = ShownText;
            bool show = ShownText.Length > 0;
            var r = text.GetComponent<MeshRenderer>();
            if (r.enabled != show) r.enabled = show;
        }
    }
}
