using UnityEngine;

/// <summary>
/// The `palm` hand moment (DESIGN 11.3, 14): in its window (from `palm` to the next cue), if the right hand is tracked
/// with the palm facing up for 0.3 s, rain drops land on the palm with small splashes. With a controller in the right
/// hand instead, held palm up, each drop is a light tick on the controller. Doing nothing changes nothing, and
/// nothing waits. Two small world-space particle systems (a few dozen particles at most) follow the palm.
/// The wet sheen on the palm is not built: the hand mesh uses Meta's hand material.
/// </summary>
public class PalmRain : MonoBehaviour
{
    [SerializeField] PrototypeSettings settings;
    [SerializeField] OVRHand rightHand;
    [SerializeField] OVRSkeleton rightSkeleton;
    [Tooltip("The right controller anchor (OVRCameraRig RightHandAnchor), for the controller case.")]
    [SerializeField] Transform rightAnchor;
    [Tooltip("The glove on the held right controller (slice 2, A4): its palm counts as the palm, drops land on it.")]
    [SerializeField] ControllerHands controllerHands;
    [SerializeField] ControllerHaptics haptics;
    [SerializeField] Material dropMaterial;
    [Tooltip("Palm up: palm normal within this angle of straight up, held this long, seconds.")]
    [SerializeField] float palmUpAngle = 50f;
    [SerializeField] float holdTime = 0.3f;
    [Tooltip("Drops landing on the palm per second.")]
    [SerializeField] float dropRate = 7f;

    ParticleSystem drops, splashes;
    float palmUpFor;
    float nextDrop;
    bool window;

    /// <summary>The moment's window is open (set by the film at `palm`, closed at the next cue).</summary>
    public bool WindowOpen => window;
    /// <summary>Drops are landing on the palm now.</summary>
    public bool Raining { get; private set; }
    public int DropsLanded { get; private set; }
    public PrototypeSettings Settings { get => settings; set => settings = value; }
    public ControllerHaptics Haptics { get => haptics; set => haptics = value; }
    public ControllerHands ControllerHands { get => controllerHands; set => controllerHands = value; }

    /// <summary>Test and preview hook: when set, replaces the tracked hand (true: a palm frame is available).</summary>
    public System.Func<(bool tracked, HandFrame frame)> HandOverride { get; set; }

    void Awake()
    {
        drops = Build("PalmDrops", 0.012f, 0.06f);
        splashes = Build("PalmSplashes", 0.006f, 0.25f);
    }

    ParticleSystem Build(string name, float size, float lifetime)
    {
        if (dropMaterial == null) return null;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = size;
        main.startColor = new Color(0.85f, 0.9f, 0.95f, 0.6f);
        main.maxParticles = 64;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = name == "PalmSplashes" ? 0.6f : 0f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = name == "PalmDrops" ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        renderer.velocityScale = 0.03f;
        renderer.sharedMaterial = dropMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    public void OpenWindow() { window = true; palmUpFor = 0f; }

    public void CloseWindow()
    {
        window = false;
        palmUpFor = 0f;
        Raining = false;
    }

    public void ResetMoment()
    {
        CloseWindow();
        DropsLanded = 0;
        if (drops != null) drops.Clear();
        if (splashes != null) splashes.Clear();
    }

    void Update() => Step(Time.deltaTime);

    public void Step(float dt)
    {
        if (!window) { Raining = false; return; }
        bool handUp = ReadHand(out HandFrame frame);
        HandFrame glove = default;
        bool controllerUp = !handUp && ControllerPalmUp(out glove);
        palmUpFor = handUp || controllerUp ? palmUpFor + dt : 0f;
        Raining = palmUpFor >= holdTime;
        if (!Raining) return;
        nextDrop -= dt;
        if (nextDrop > 0f) return;
        nextDrop = (0.6f + 0.8f * Random.value) / dropRate;
        DropsLanded++;
        if (handUp) Splash(frame);
        else
        {
            if (controllerHands != null) Splash(glove);
            if (haptics != null) haptics.Pulse(0.25f, 0.03f, OVRInput.Controller.RTouch);
        }
    }

    bool ReadHand(out HandFrame frame)
    {
        bool tracked;
        if (HandOverride != null) (tracked, frame) = HandOverride();
        else tracked = HandFrame.TryRead(rightHand, rightSkeleton, true, out frame);
        return tracked && frame.PalmUp(palmUpAngle);
    }

    /// <summary>
    /// Controller held in the right hand, palm up: the right glove's palm normal (<see cref="ControllerHands"/>) within
    /// the palm angle of up. Without the gloves wired, the older assumed grip pose (+z out of the fist, +y up, the right
    /// palm facing -x). To be checked on the headset.
    /// </summary>
    bool ControllerPalmUp(out HandFrame glove)
    {
        glove = default;
        if (controllerHands != null) return controllerHands.TryGetFrame(true, out glove) && glove.PalmUp(palmUpAngle);
        if (rightAnchor == null || (OVRInput.GetConnectedControllers() & OVRInput.Controller.RTouch) == 0) return false;
        return Vector3.Angle(-rightAnchor.right, Vector3.up) <= palmUpAngle;
    }

    /// <summary>One drop falls the last few centimetres onto the palm and splashes into a few droplets.</summary>
    void Splash(HandFrame frame)
    {
        Vector3 spot = frame.PalmCentre + Random.insideUnitSphere * 0.025f;
        if (drops != null)
        {
            var p = new ParticleSystem.EmitParams { position = spot + Vector3.up * 0.18f, velocity = Vector3.down * 3f, startLifetime = 0.06f };
            drops.Emit(p, 1);
        }
        if (splashes != null)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = (Random.onUnitSphere * 0.35f) + Vector3.up * 0.5f;
                splashes.Emit(new ParticleSystem.EmitParams { position = spot, velocity = v }, 1);
            }
        }
    }
}
