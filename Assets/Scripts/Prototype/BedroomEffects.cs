using UnityEngine;

/// <summary>
/// The bedroom's few moving lights (DESIGN 6.4, 13.5, 14: wake, nightmare). The room itself is baked: warm morning light
/// through the gap in the curtains and the hallway light through the door left ajar are already in the lightmap. On top
/// of that, glow sheets (no lighting cost) come up at their moments:
/// - the morning light: a sunbeam through the curtain gap, from a faint start at the fade-in to full at `nightmare`;
/// - the hallway light: a warm haze in the door gap, coming up after the slippers walk away.
/// Both are alpha-blended haze sheets; their level scales the alpha.
/// Rain runs down the window glass (two scrolling streak layers), the same rain as the dream, now harmless.
/// Glow strength goes through a property block on _BaseColor, so the shared materials stay untouched.
/// </summary>
public class BedroomEffects : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

    [SerializeField] Renderer[] morningGlows;
    [SerializeField] Renderer[] hallwayGlows;
    [SerializeField] Renderer[] windowRain;
    [Tooltip("Glow level before its moment (0-1): the room is never dark.")]
    [SerializeField] float morningStart = 0.3f;
    [SerializeField] float hallwayStart = 0f;
    [Tooltip("Rain falling outside the window, texture repeats per second, per layer (near, far): about 4 m/s.")]
    [SerializeField] float[] rainSpeeds = { 2.2f, 3f };

    MaterialPropertyBlock block;
    Color[] morningBase, hallwayBase;
    Vector4[] rainSt;
    float morning, hallway;
    float morningTarget, hallwayTarget;
    float morningRate, hallwayRate;
    float rainClock;

    public float MorningLevel => morning;
    public float HallwayLevel => hallway;

    void Awake()
    {
        Init();
        ResetBedroom();
    }

    void Init()
    {
        if (block != null) return;
        block = new MaterialPropertyBlock();
        morningBase = BaseColours(morningGlows);
        hallwayBase = BaseColours(hallwayGlows);
        rainSt = new Vector4[windowRain?.Length ?? 0];
        for (int i = 0; i < rainSt.Length; i++)
        {
            var m = windowRain[i] != null ? windowRain[i].sharedMaterial : null;
            rainSt[i] = m != null && m.HasProperty(BaseMapStId) ? m.GetVector(BaseMapStId) : new Vector4(1f, 1f, 0f, 0f);
        }
    }

    static Color[] BaseColours(Renderer[] renderers)
    {
        var colours = new Color[renderers?.Length ?? 0];
        for (int i = 0; i < colours.Length; i++)
        {
            var m = renderers[i] != null ? renderers[i].sharedMaterial : null;
            colours[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
        }
        return colours;
    }

    /// <summary>Back to the state at the fade-in: faint morning light, hallway dark.</summary>
    public void ResetBedroom()
    {
        Init();
        morning = morningTarget = morningStart;
        hallway = hallwayTarget = hallwayStart;
        Apply();
    }

    /// <summary>The sunbeam through the curtain gap comes up to full (`nightmare`).</summary>
    public void MorningLight(float seconds) => Fade(ref morningTarget, ref morningRate, morning, seconds);

    /// <summary>The hallway light through the door left ajar comes up (after the slippers).</summary>
    public void HallwayLight(float seconds) => Fade(ref hallwayTarget, ref hallwayRate, hallway, seconds);

    static void Fade(ref float target, ref float rate, float current, float seconds)
    {
        target = 1f;
        rate = Mathf.Abs(1f - current) / Mathf.Max(0.01f, seconds);
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        Init();
        morning = Mathf.MoveTowards(morning, morningTarget, morningRate * dt);
        hallway = Mathf.MoveTowards(hallway, hallwayTarget, hallwayRate * dt);
        rainClock += dt;
        Apply();
    }

    void Apply()
    {
        SetGlow(morningGlows, morningBase, morning);
        SetGlow(hallwayGlows, hallwayBase, hallway);
        if (windowRain == null) return;
        for (int i = 0; i < windowRain.Length; i++)
        {
            var r = windowRain[i];
            if (r == null) continue;
            float speed = rainSpeeds != null && i < rainSpeeds.Length ? rainSpeeds[i] : 0.08f;
            Vector4 st = rainSt[i];
            // Streaks run down: the texture moves up in v.
            st.w = Mathf.Repeat(st.w + rainClock * speed, 1f);
            r.GetPropertyBlock(block);
            block.SetVector(BaseMapStId, st);
            r.SetPropertyBlock(block);
        }
    }

    void SetGlow(Renderer[] renderers, Color[] baseColours, float level)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            r.enabled = level > 0.001f;
            Color c = baseColours[i];
            r.GetPropertyBlock(block);
            // The glow's strength is its alpha (alpha-blended haze; an additive blend in URP also scales by alpha).
            block.SetColor(BaseColorId, new Color(c.r, c.g, c.b, c.a * level));
            r.SetPropertyBlock(block);
        }
    }
}
