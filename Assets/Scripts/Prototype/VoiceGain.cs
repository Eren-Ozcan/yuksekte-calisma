using UnityEngine;

/// <summary>
/// A fixed gain on one AudioSource's signal, for levels above the source's volume of 1 (FilmAudio: voice B 3 dB louder,
/// build contract slice 2, A6). Runs on the audio thread; nothing is allocated. The master limiter on the listener
/// still holds the peaks of the whole mix.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class VoiceGain : MonoBehaviour
{
    [Tooltip("Linear gain on the source's samples (1.41 = +3 dB).")]
    [SerializeField] float gain = 1f;

    // Read on the audio thread: a plain field, written whole.
    volatile float current = 1f;

    public float Gain
    {
        get => gain;
        set { gain = Mathf.Max(0f, value); current = gain; }
    }

    void Awake() => current = gain;
    void OnValidate() => current = Mathf.Max(0f, gain);

    void OnAudioFilterRead(float[] data, int channels)
    {
        float g = current;
        if (g == 1f) return;
        for (int i = 0; i < data.Length; i++) data[i] *= g;
    }
}
