using UnityEngine;

/// <summary>
/// Master gain and peak limiter on the audio listener (audit 2026-12-09, F5): the film mix sat at -23.3 LUFS, quiet
/// for near-ear Quest speakers in a noisy training room. Raises the whole mix by <see cref="gainDb"/> towards -18 LUFS
/// and holds every sample under <see cref="ceilingDb"/>: instant attack, smooth release, both channels together so
/// the stereo image does not shift. Runs on the audio thread; nothing is allocated.
/// </summary>
[RequireComponent(typeof(AudioListener))]
public class MasterLimiter : MonoBehaviour
{
    [Tooltip("Gain on the whole mix, dB. Set from the offline mixdown so the film lands at -18 LUFS integrated.")]
    [SerializeField] float gainDb = 4f;
    [Tooltip("Sample peak ceiling, dBFS.")]
    [SerializeField] float ceilingDb = -1f;
    [Tooltip("Release time, seconds.")]
    [SerializeField] float releaseSeconds = 0.15f;

    float gain = 1f, ceiling = 1f, releaseCoef, envelope = 1f;

    /// <summary>The lowest limiter gain since the last read, 0..1 (1 = not limiting); for checks.</summary>
    public float MinGainSinceRead { get; private set; } = 1f;
    public float GainDb { get => gainDb; set { gainDb = value; Apply(); } }

    void Awake() => Apply();
    void OnValidate() => Apply();

    void Apply()
    {
        gain = Mathf.Pow(10f, gainDb / 20f);
        ceiling = Mathf.Pow(10f, ceilingDb / 20f);
        int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        releaseCoef = Mathf.Exp(-1f / (Mathf.Max(0.005f, releaseSeconds) * rate));
    }

    /// <summary>Returns the lowest limiter gain since the last call and resets it.</summary>
    public float ReadMinGain()
    {
        float g = MinGainSinceRead;
        MinGainSinceRead = 1f;
        return g;
    }

    void OnAudioFilterRead(float[] data, int channels) => Process(data, channels);

    /// <summary>The limiter on an interleaved buffer; public for tests.</summary>
    public void Process(float[] data, int channels)
    {
        float env = envelope, low = MinGainSinceRead;
        for (int i = 0; i + channels <= data.Length; i += channels)
        {
            float peak = 0f;
            for (int c = 0; c < channels; c++) peak = Mathf.Max(peak, Mathf.Abs(data[i + c] * gain));
            float need = peak > ceiling ? ceiling / peak : 1f;
            env = need < env ? need : need + (env - need) * releaseCoef;
            if (env < low) low = env;
            float g = gain * env;
            for (int c = 0; c < channels; c++) data[i + c] *= g;
        }
        envelope = env;
        MinGainSinceRead = low;
    }
}
