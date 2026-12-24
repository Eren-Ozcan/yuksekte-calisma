using UnityEngine;

/// <summary>
/// Controller vibration for the film (DESIGN 11.3, 13.3, 14). Two channels, the stronger one wins:
/// - a continuous rumble (the thin buzz while the legs tremble, `sway` to `kick`);
/// - short pulses (the foot slip).
/// Only while a Touch controller is held: with bare hands nothing is sent. Uses Meta's
/// <c>OVRInput.SetControllerVibration</c>, which holds a level for at most about 2 s, so a running rumble is re-sent
/// every <see cref="Refresh"/> seconds. Outside a headset (editor tests, desktop preview) the call does nothing.
/// Stops while the game is paused (time scale 0: headset off).
/// </summary>
public class ControllerHaptics : MonoBehaviour
{
    const float Refresh = 0.5f;
    const OVRInput.Controller Hands = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;

    static readonly OVRInput.Controller[] EachHand = { OVRInput.Controller.LTouch, OVRInput.Controller.RTouch };

    [SerializeField] PrototypeSettings settings;

    float rumble;
    float pulseAmplitude;
    float pulseLeft;
    OVRInput.Controller pulseHands = Hands;
    float sent = -1f;
    float sinceSent;

    public PrototypeSettings Settings { get => settings; set => settings = value; }
    /// <summary>The continuous rumble amplitude, 0-1.</summary>
    public float Rumble => rumble;
    /// <summary>What the controllers get now, 0-1 (0 while paused).</summary>
    public float Amplitude => Time.timeScale <= 0f ? 0f : Mathf.Max(rumble, pulseLeft > 0f ? pulseAmplitude : 0f);

    /// <summary>Is a Touch controller in the trainee's hand (connected and not replaced by hand tracking)?</summary>
    public static bool ControllerHeld => (OVRInput.GetConnectedControllers() & Hands) != 0;

    public void SetRumble(float amplitude) => rumble = Mathf.Clamp01(amplitude);

    /// <summary>A short pulse on both controllers, or only on the given one (a drop on the right palm).</summary>
    public void Pulse(float amplitude, float seconds, OVRInput.Controller hands = Hands)
    {
        // A pulse on one hand never cuts short one still running on both.
        pulseHands = pulseLeft > 0f ? pulseHands | hands : hands;
        pulseAmplitude = Mathf.Clamp01(amplitude);
        pulseLeft = Mathf.Max(pulseLeft, seconds);
    }

    /// <summary>What one controller gets now, 0-1 (0 while paused): the rumble, and the pulse if it is on this hand.</summary>
    public float AmplitudeOn(OVRInput.Controller hand) => (pulseHands & hand) != 0 ? Amplitude : Time.timeScale <= 0f ? 0f : rumble;

    public void StopAll()
    {
        rumble = 0f;
        pulseLeft = 0f;
        Send(0f);
    }

    void OnDisable() => Send(0f);

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        if (pulseLeft > 0f) pulseLeft -= dt;
        float amplitude = Amplitude;
        sinceSent += Time.unscaledDeltaTime;
        bool changed = Mathf.Abs(amplitude - sent) > 0.01f;
        if (changed || (amplitude > 0f && sinceSent >= Refresh)) Send(amplitude);
    }

    void Send(float amplitude)
    {
        sent = amplitude;
        sinceSent = 0f;
        if (!ControllerHeld && amplitude > 0f) return;
        float frequency = amplitude > 0f && settings != null ? settings.rumbleFrequency : 0f;
        foreach (var hand in EachHand)
        {
            float own = amplitude > 0f ? AmplitudeOn(hand) : 0f;
            OVRInput.SetControllerVibration(own > 0f ? frequency : 0f, own, hand);
        }
    }
}
