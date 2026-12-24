using UnityEngine;

/// <summary>
/// Trainer controls on a Touch controller for the prototype test (DESIGN 4: start and restart only; 8: fall and
/// vertigo variants in the trainer menu). Slice 2: the trainee holds the Touch controllers through the run and starts
/// it with a trigger; the trainer's buttons are the same controllers'.
/// - B or Y held 1.5 s: restart at any time (the run goes black and returns to Idle).
/// - In Idle: A or X = next fall variant (A, B, C, Void), a thumbstick click = next vertigo variant (Stretch, Drop,
///   DollyZoom, None), any of the four triggers (index or hand trigger, either hand) = start now (slice 2, A1: the
///   trainee starts the run). Each change shows the current pair on the Idle text for 4 s.
/// - While the voice waits for an action: both index triggers held together for settings.trainerEscapeHold (2 s)
///   complete it as assisted and the film goes on (slice 2, A2). Once per wait; let go to arm it again. With only one
///   controller connected: both triggers of that one.
/// The desktop preview has its own keys (<see cref="DesktopPreview"/>); this does nothing without an OVRManager.
/// </summary>
public class TrainerControls : MonoBehaviour
{
    [SerializeField] FilmDirector director;
    [SerializeField] ViewFader fader;
    [SerializeField] float restartHold = 1.5f;
    [SerializeField] float noticeSeconds = 4f;

    float held;
    bool latched;
    float escapeHeld;
    bool escapeLatched;
    float noticeLeft;

    public FilmDirector Director { get => director; set => director = value; }
    public ViewFader Fader { get => fader; set => fader = value; }
    /// <summary>The trainer notice shown now, empty when none; for checks.</summary>
    public string Notice { get; private set; } = "";

    // Touch controllers only: with hand tracking OVRInput maps a pinch to RawButton.A / X (OVRControllerHands), and the
    // trainee's pinch must never change a variant.
    const OVRInput.Controller Touch = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;

    void Update()
    {
        if (OVRManager.instance == null) return;
        Tick(Time.unscaledDeltaTime,
            OVRInput.Get(OVRInput.RawButton.B, Touch) || OVRInput.Get(OVRInput.RawButton.Y, Touch),
            OVRInput.GetDown(OVRInput.RawButton.A, Touch) || OVRInput.GetDown(OVRInput.RawButton.X, Touch),
            OVRInput.GetDown(OVRInput.RawButton.LThumbstick, Touch) || OVRInput.GetDown(OVRInput.RawButton.RThumbstick, Touch),
            OVRInput.GetDown(OVRInput.RawButton.LIndexTrigger, Touch) || OVRInput.GetDown(OVRInput.RawButton.RIndexTrigger, Touch)
            || OVRInput.GetDown(OVRInput.RawButton.LHandTrigger, Touch) || OVRInput.GetDown(OVRInput.RawButton.RHandTrigger, Touch),
            EscapePressed(OVRInput.GetConnectedControllers(),
                OVRInput.Get(OVRInput.RawButton.LIndexTrigger, Touch), OVRInput.Get(OVRInput.RawButton.RIndexTrigger, Touch),
                OVRInput.Get(OVRInput.RawButton.LHandTrigger, Touch), OVRInput.Get(OVRInput.RawButton.RHandTrigger, Touch)));
    }

    /// <summary>
    /// The escape's grip: both index triggers. With only one Touch controller connected (the other's battery is dead) both
    /// triggers of that one, or the film could wait for ever. Public for tests.
    /// </summary>
    public static bool EscapePressed(OVRInput.Controller connected, bool leftIndex, bool rightIndex, bool leftHand, bool rightHand)
    {
        var touch = connected & Touch;
        if (touch == OVRInput.Controller.LTouch) return leftIndex && leftHand;
        if (touch == OVRInput.Controller.RTouch) return rightIndex && rightHand;
        return leftIndex && rightIndex;
    }

    /// <summary>One step of the controls with the buttons already read (unscaled seconds: it works while paused).</summary>
    public void Tick(float dt, bool restartHeld, bool nextFall, bool nextVertigo, bool startNow)
        => Tick(dt, restartHeld, nextFall, nextVertigo, startNow, false);

    /// <summary>
    /// One step of the controls with the buttons already read (unscaled seconds). startNow: a trigger went down this
    /// frame. bothIndexHeld: both index triggers are down now (the trainer's escape during a wait).
    /// </summary>
    public void Tick(float dt, bool restartHeld, bool nextFall, bool nextVertigo, bool startNow, bool bothIndexHeld)
    {
        if (director == null) return;
        TickEscape(dt, bothIndexHeld);
        if (!restartHeld) { held = 0f; latched = false; }
        else if (!latched)
        {
            held += dt;
            if (held >= restartHold)
            {
                latched = true;
                director.GoIdle();
                Show(Strings.TrainerRestart);
            }
        }

        if (director.Current == FilmDirector.Phase.Idle)
        {
            var s = director.Settings;
            if (nextFall)
            {
                s.fallVariant = (FallVariant)(((int)s.fallVariant + 1) % System.Enum.GetValues(typeof(FallVariant)).Length);
                ShowSettings();
            }
            if (nextVertigo)
            {
                s.vertigoVariant = PrototypeSettings.NextVertigo(s.vertigoVariant);
                ShowSettings();
            }
            // Not with the headset off: a trigger squeezed while the controllers are handed over would start the film
            // with nobody in it (review 2026-12-24).
            if (startNow && (director.UserPresent == null || director.UserPresent())) director.StartRun();
        }

        if (noticeLeft > 0f)
        {
            noticeLeft -= dt;
            if (noticeLeft <= 0f || director.Current != FilmDirector.Phase.Idle) Clear();
        }
    }

    /// <summary>
    /// Both index triggers held during a wait: after trainerEscapeHold seconds the waited-for action completes as
    /// assisted. The count starts again when the triggers are let go, the run pauses or the voice is not waiting.
    /// </summary>
    void TickEscape(float dt, bool bothIndexHeld)
    {
        bool waiting = director.Current == FilmDirector.Phase.Running && !director.Paused && director.VoiceWaits
                       && director.Timeline != null && director.Timeline.Holding;
        if (!bothIndexHeld) { escapeHeld = 0f; escapeLatched = false; return; }
        if (!waiting || escapeLatched) { escapeHeld = 0f; return; }
        escapeHeld += dt;
        float hold = director.Settings != null ? director.Settings.trainerEscapeHold : 2f;
        if (escapeHeld < hold - 1e-4f) return;
        escapeLatched = true;
        escapeHeld = 0f;
        director.TrainerEscape();
    }

    /// <summary>How long both index triggers have been held in the current wait, seconds; for checks.</summary>
    public float EscapeHeld => escapeHeld;

    void ShowSettings()
    {
        var s = director.Settings;
        Show(string.Format(Strings.TrainerSettings, s.fallVariant, s.vertigoVariant));
    }

    void Show(string notice)
    {
        Notice = notice;
        noticeLeft = noticeSeconds;
        if (fader != null && director.Current == FilmDirector.Phase.Idle) fader.SetText(Strings.IdleFilm + "\n\n" + notice);
    }

    void Clear()
    {
        Notice = "";
        noticeLeft = 0f;
        if (fader != null && director.Current == FilmDirector.Phase.Idle) fader.SetText(Strings.IdleFilm);
    }
}
