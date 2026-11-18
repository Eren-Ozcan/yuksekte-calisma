using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the film's sound (DESIGN 7, 13, 14; audio/staging/manifest.md): the voice track on the timeline's clock, the
/// inner voices and the woman placed in space, the weather beds, the placed loops and the one-shots. Timing comes from
/// two places only: the cues (<see cref="CueTimeline.CueFired"/>) and the sound hooks (<see cref="SoundCues.Played"/>),
/// so nothing here decides when the story moves.
///
/// Voices: the voice track (voice_full_leveled.wav, 128 s) is the narration the timeline follows. The inner voices A and B
/// and the woman are cut from the same recording; where they speak the track is muted and the clip plays from its
/// place instead, so nothing is heard twice and the timing stays the recording's own. Placement (build contract
/// slice 2, A6): A, the woman's warning, one dry source 0.5 m to the right of the head at ear height, head-locked; B,
/// the man's shortcut, 0.3 m to the left, head-locked and 3 dB louder than before, with two quieter doubles (6 dB under
/// him) back-left and front-left at 1.5 m, 25 and 40 ms late and low-passed, so he also comes from around. The woman
/// in the bedroom stays left of the bed.
/// </summary>
public class FilmAudio : MonoBehaviour
{
    [Serializable]
    public class VoiceLine
    {
        public AudioClip clip;
        [Tooltip("Film time the clip starts at (its place in the voice track), seconds.")]
        public float start;
        public Placement where;
    }

    /// <summary>
    /// Where a voice clip plays from. Behind and CloseInFront are the older names of the same values (saved scenes and
    /// tests keep working): A was behind on the slab, B close in front.
    /// </summary>
    public enum Placement
    {
        /// <summary>Voice A (the warning): 0.5 m right of the head, ear height, head-locked, dry.</summary>
        RightOfHead = 0,
        /// <summary>Voice B (the shortcut): 0.3 m left of the head, head-locked, +3 dB, with two doubles around.</summary>
        LeftOfHead = 1,
        /// <summary>The woman in the bedroom, left of the bed.</summary>
        LeftOfBed = 2,
        Behind = RightOfHead,
        CloseInFront = LeftOfHead,
    }

    [SerializeField] PrototypeSettings settings;
    [SerializeField] CueTimeline timeline;
    [SerializeField] SoundCues sounds;
    [SerializeField] AudioSource narration;
    [Tooltip("The eye camera: head-locked sounds and the inner voices are placed from it.")]
    [SerializeField] Transform head;
    [SerializeField] Transform feet;
    [SerializeField] Transform bedSpot;
    [SerializeField] Seagull seagull;
    [SerializeField] GameObject truck;
    ScriptedMover truckMover;

    [Header("Voices")]
    [SerializeField] VoiceLine[] voices;
    [Tooltip("Film time spans (x start, y end) where the voice track is muted because a placed clip speaks instead. "
        + "Empty: each clip's own span.")]
    [SerializeField] Vector2[] muteWindows;
    [Tooltip("Film time spans (x start, y end) where the narrator speaks in the voice track, outside the mute windows. "
        + "Measured from the track's level by SiteGreyboxBuilder; everything but the voices ducks under them.")]
    [SerializeField] Vector2[] speechSpans;

    [Header("Inner voices (build contract slice 2, A6)")]
    [Tooltip("Voice A, the warning: this far to the right of the head, metres.")]
    [SerializeField] float warningSide = 0.5f;
    [Tooltip("Voice B, the shortcut: this far to the left of the head, metres, and this much louder than a level of 1, dB.")]
    [SerializeField] float shortcutSide = 0.3f;
    [SerializeField] float shortcutGainDb = 3f;
    [Tooltip("Voice B's doubles: this far under B, dB; this far from the head, metres; their delays, seconds; low-pass, Hz.")]
    [SerializeField] float doubleDb = -6f;
    [SerializeField] float doubleDistance = 1.5f;
    [SerializeField] float[] doubleDelays = { 0.025f, 0.04f };
    [SerializeField] float doubleLowPass = 2500f;

    [Header("Beds (stereo loops)")]
    [SerializeField] AudioClip rainLight;
    [SerializeField] AudioClip rainHeavy;
    [SerializeField] AudioClip windBed;
    [SerializeField] AudioClip trafficBelow;
    [SerializeField] AudioClip bedroomRain;
    [SerializeField] AudioClip roomTone;

    [Header("Placed loops")]
    [SerializeField] AudioClip rainOnPlank;
    [SerializeField] AudioClip tarpFlap;
    [SerializeField] Transform tarp;
    [SerializeField] AudioClip plasticFlap;
    [SerializeField] Transform plasticSheet;
    [SerializeField] Transform bedroomWindow;

    [Header("One-shots")]
    [SerializeField] AudioClip thunderDistant;
    [SerializeField] AudioClip thunderClose;
    [SerializeField] AudioClip gustAtNape;
    [SerializeField] AudioClip[] gusts;
    [SerializeField] AudioClip fallRush;
    [SerializeField] AudioClip heartbeat;
    [SerializeField] AudioClip[] bootSqueaks;
    [SerializeField] AudioClip gritRoll;
    [SerializeField] AudioClip[] gritHits;
    [SerializeField] AudioClip[] carPasses;
    [SerializeField] AudioClip truckPass;
    [SerializeField] AudioClip carHorn;
    [SerializeField] AudioClip gullCall;
    [SerializeField] AudioClip gullFlyOff;
    [SerializeField] AudioClip gullWings;
    [SerializeField] AudioClip slippers;
    [SerializeField] AudioClip doorAjar;
    [SerializeField] Transform door;
    [Tooltip("Plank stress under the feet (DESIGN 13.3, manifest round 2): stress 01-08 first, then the long creaks.")]
    [SerializeField] AudioClip[] plankStress;
    [SerializeField] AudioClip[] plankCreaks;

    [Tooltip("Music bed (user decision 2026-12-09): a low drone with no melody, from `voices` to `kick` (Tools/make_drone.py).")]
    [SerializeField] AudioClip musicDrone;

    [Header("Early fall (build contract slice 3, W4)")]
    [Tooltip("The narrator's line in the black after an early fall (\"Daha ben soylemeden dustun\" or similar). Empty slot: " +
             "it waits for the same narrator's recording (no TTS). Empty, the early fall goes on to `black` after the black " +
             "with no line and no wait.")]
    [SerializeField] AudioClip earlyFallLine;

    [Header("Levels")]
    [Tooltip("The drone's level: the file is -20 dBFS RMS, so 0.3 puts it near -30 LUFS, under the beds. Line-ducked.")]
    [SerializeField, Range(0f, 1f)] float droneLevel = 0.3f;
    [SerializeField, Range(0f, 1f)] float bedLevel = 0.6f;   // 0.8 left the narrator +3.7 dB over the bed (audit 2026-12-09)
    [Tooltip("The slab section (intro to step_on) plays its weather this much lower: at 1.0 the narrator was only 8.8 dB " +
             "over it (target 10); the street's car passes, the horn and the side gusts too. The rain and the street " +
             "come back up at step_on.")]
    [SerializeField, Range(0f, 1f)] float openingTrim = 0.6f;
    [SerializeField, Range(0f, 1f)] float heartbeatLevel = 0.35f;
    [SerializeField, Range(0f, 1f)] float voicesDuck = 0.45f;
    [Tooltip("Everything but the voices (beds, loops, one-shots) under every spoken line: the narrator, the inner voices "
        + "and the woman, so the words always stay on top (package 8): 0.33 = -9.6 dB.")]
    [SerializeField, Range(0f, 1f)] float lineDuck = 0.33f;
    [Tooltip("Seconds to duck fully; the duck starts this long before a line, so the first syllable is already clear.")]
    [SerializeField] float lineDuckAttack = 0.15f;
    [SerializeField] float lineDuckRelease = 0.6f;

    /// <summary>A looping source whose volume moves towards a target at a set rate.</summary>
    class Loop
    {
        public AudioSource source;
        /// <summary>The loop's own volume (fades); the source plays it times the line duck.</summary>
        public float value;
        public float target, rate, level = 1f;
        /// <summary>The target before a bed duck, restored when the duck ends; below 0 when not ducked.</summary>
        public float restore = -1f;
        public void Fade(float to, float seconds)
        {
            target = to;
            rate = Mathf.Abs(to - value) / Mathf.Max(0.01f, seconds);
        }
    }

    /// <summary>A pooled one-shot source, optionally following a transform.</summary>
    class Voice
    {
        public AudioSource source;
        public Transform follow;
        public Vector3 offset;
        public float level;
    }

    readonly List<Loop> loops = new List<Loop>();
    readonly List<Voice> pool = new List<Voice>();
    Loop rainLightLoop, rainHeavyLoop, windLoop, trafficLoop, plankRainLoop, tarpLoop, plasticLoop, windowRainLoop, roomToneLoop, droneLoop;
    AudioLowPassFilter trafficFilter;
    AudioSource[] voiceSources;
    // The early fall's narrator line (W4): 2D, its own source, so the site's stop never cuts it. Made the first time a
    // line plays (an empty slot makes nothing).
    AudioSource earlyFallSource;
    // After an early fall (W4) the voice track stays silent up to this film time: the end of the spoken span the jump
    // lands in (the last line before the cut runs to 109.64 s), so no fragment of a skipped line is heard.
    float earlyFallMuteUntil = float.NegativeInfinity;
    // Voice B's doubles, per voice line (empty for the others).
    AudioSource[][] doubleSources;
    int nextVoice;
    readonly HashSet<int> started = new HashSet<int>();
    bool onSlab;   // intro to step_on: the opening trim applies
    bool running, site, gullWasFlying, truckWasActive, sequencerOn;
    float nextCarPass, nextGust, nextStress, lastFibreCrack = -10f;
    float swayTime = float.NaN, joltTime = float.NaN, kickTime = float.NaN;
    readonly List<int> lastStress = new List<int>();
    System.Random rng = new System.Random(47);

    /// <summary>How many one-shots and voice clips have been started since the run began; for checks.</summary>
    public int Started { get; private set; }
    /// <summary>The site's sound is on (from `intro` to the cut to black); for checks.</summary>
    public bool SiteSound => site;
    /// <summary>The narration volume the voice windows ask for now (0 while a placed voice speaks); for checks.</summary>
    public float NarrationLevel { get; private set; } = 1f;
    public IReadOnlyList<VoiceLine> Voices => voices;
    /// <summary>The duck under the spoken lines now (1 = none, lineDuck under a line); for checks.</summary>
    public float LineDuck { get; private set; } = 1f;
    /// <summary>Raised when a one-shot starts (clip, film time); for checks.</summary>
    public event Action<AudioClip, float> OneShotStarted;
    /// <summary>After an early fall: the voice track is silent up to this film time (W4); -infinity otherwise.</summary>
    public float EarlyFallMuteUntil => earlyFallMuteUntil;
    /// <summary>The narrator's early fall line (W4); null: none yet (the empty slot).</summary>
    public AudioClip EarlyFallLine { get => earlyFallLine; set => earlyFallLine = value; }
    /// <summary>The source that plays the early fall line, for checks.</summary>
    public AudioSource EarlyFallSource => earlyFallSource;
    /// <summary>The fall rush clip (played at `kick`, and at an early fall), for checks.</summary>
    public AudioClip FallRush => fallRush;

    void Awake()
    {
        rainLightLoop = MakeLoop("RainLight", rainLight, false);
        rainHeavyLoop = MakeLoop("RainHeavy", rainHeavy, false);
        windLoop = MakeLoop("WindBed", windBed, false);
        trafficLoop = MakeLoop("TrafficBelow", trafficBelow, false);
        if (trafficLoop != null) trafficFilter = trafficLoop.source.gameObject.AddComponent<AudioLowPassFilter>();
        plankRainLoop = MakeLoop("RainOnPlank", rainOnPlank, true, 1.5f);
        tarpLoop = MakeLoop("TarpFlap", tarpFlap, true, 2f);
        plasticLoop = MakeLoop("PlasticFlap", plasticFlap, true, 1.5f);
        windowRainLoop = MakeLoop("WindowRain", bedroomRain, true, 1.5f);
        roomToneLoop = MakeLoop("RoomTone", roomTone, false);
        droneLoop = MakeLoop("MusicDrone", musicDrone, false);
        for (int i = 0; i < 10; i++) pool.Add(new Voice { source = NewSource("OneShot" + i, true, 2f) });
        voiceSources = new AudioSource[voices?.Length ?? 0];
        doubleSources = new AudioSource[voiceSources.Length][];
        for (int i = 0; i < voiceSources.Length; i++)
        {
            voiceSources[i] = NewSource("Voice" + i, true, 0.5f);
            doubleSources[i] = new AudioSource[0];
            if (voices[i].where != Placement.LeftOfHead) continue;
            // B is louder than a source's volume can make him: a fixed gain on his signal.
            voiceSources[i].gameObject.AddComponent<VoiceGain>().Gain = ShortcutGain;
            int count = doubleDelays != null ? Mathf.Min(doubleDelays.Length, DoubleDirections.Length) : 0;
            doubleSources[i] = new AudioSource[count];
            for (int k = 0; k < count; k++)
            {
                var d = NewSource($"Voice{i}Double{k}", true, doubleDistance);
                d.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = doubleLowPass;
                d.volume = Mathf.Min(1f, ShortcutGain * Mathf.Pow(10f, doubleDb / 20f));
                doubleSources[i][k] = d;
            }
        }
    }

    /// <summary>Voice B's gain over a level of 1 (linear).</summary>
    public float ShortcutGain => Mathf.Pow(10f, shortcutGainDb / 20f);
    /// <summary>Voice B's doubles, head-local directions: back-left and front-left.</summary>
    public static readonly Vector3[] DoubleDirections = { new Vector3(-1f, 0f, -1f).normalized, new Vector3(-1f, 0f, 1f).normalized };

    /// <summary>The source that plays a voice line, for checks; null for an unknown line.</summary>
    public AudioSource VoiceSource(int line) => voiceSources != null && line >= 0 && line < voiceSources.Length ? voiceSources[line] : null;
    /// <summary>A voice line's doubles (voice B only; empty for the others), for checks.</summary>
    public IReadOnlyList<AudioSource> DoublesOf(int line) =>
        doubleSources != null && line >= 0 && line < doubleSources.Length ? doubleSources[line] : new AudioSource[0];
    /// <summary>A source's level: its volume times its fixed gain (<see cref="VoiceGain"/>), linear.</summary>
    public static float LevelOf(AudioSource s)
    {
        if (s == null) return 0f;
        var g = s.GetComponent<VoiceGain>();
        return s.volume * (g != null ? g.Gain : 1f);
    }

    /// <summary>
    /// Where a head-locked voice sits in the head's own space (A right, B left), metres; zero for the bedroom voice,
    /// which is placed in the room. Public for tests.
    /// </summary>
    public Vector3 HeadOffset(Placement where)
    {
        switch (where)
        {
            case Placement.RightOfHead: return new Vector3(warningSide, 0f, 0f);
            case Placement.LeftOfHead: return new Vector3(-shortcutSide, 0f, 0f);
            default: return Vector3.zero;
        }
    }

    void OnEnable()
    {
        if (timeline != null) timeline.CueFired += OnCue;
        if (sounds != null) sounds.Played += OnSound;
    }

    void OnDisable()
    {
        if (timeline != null) timeline.CueFired -= OnCue;
        if (sounds != null) sounds.Played -= OnSound;
    }

    AudioSource NewSource(string name, bool spatial, float minDistance)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = spatial ? 1f : 0f;
        s.dopplerLevel = 0f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = minDistance;
        s.maxDistance = 120f;
        return s;
    }

    Loop MakeLoop(string name, AudioClip clip, bool spatial, float minDistance = 2f)
    {
        if (clip == null) return null;
        var s = NewSource(name, spatial, minDistance);
        s.clip = clip;
        s.loop = true;
        s.volume = 0f;
        var loop = new Loop { source = s };
        loops.Add(loop);
        return loop;
    }

    // ------------------------------------------------------------------ the run

    void Update()
    {
        if (timeline == null) return;
        if (!timeline.Running)
        {
            if (running) StopEverything();
            return;
        }
        if (timeline.Paused) return;
        float t = timeline.Time;
        float dt = Time.deltaTime;
        UpdateVoices(t);
        // While the voice waits for the trainee nobody speaks: the rain and the wind come up again until it goes on. The
        // early fall's frozen clock (W4) is no line either: the rush is never ducked.
        float duckTo = timeline.Holding || timeline.Frozen ? 1f : LineDuckTarget(t);
        LineDuck = Mathf.MoveTowards(LineDuck, duckTo, (1f - lineDuck) / Mathf.Max(0.01f, duckTo < LineDuck ? lineDuckAttack : lineDuckRelease) * dt);
        foreach (var loop in loops)
        {
            if (loop.value != loop.target) loop.value = Mathf.MoveTowards(loop.value, loop.target, loop.rate * dt);
            loop.source.volume = loop.value * LineDuck;
            if (loop.source.isPlaying && loop.target <= 0f && loop.value <= 0f) loop.source.Stop();
        }
        foreach (var v in pool)
        {
            if (!v.source.isPlaying) continue;
            if (v.follow != null) v.source.transform.position = v.follow.position + v.offset;
            v.source.volume = v.level * LineDuck;
        }
        if (plankRainLoop != null && feet != null) plankRainLoop.source.transform.position = feet.position;
        if (!site) return;

        // Cars passing in the wet street below, every 6-10 s, until the cut.
        if (t >= nextCarPass && carPasses != null && carPasses.Length > 0)
        {
            nextCarPass = t + Range(6f, 10f);
            var street = new Vector3(Range(-14f, 14f), -(settings != null ? settings.slabHeight : 9f), Range(2f, 8f));
            PlayAt(Pick(carPasses), street, Range(0.5f, 0.8f) * SlabTrim, Range(0.95f, 1.05f), 6f);
        }
        // Gusts from any side now and then, low (the one at the nape is its own cue).
        if (t >= nextGust && gusts != null && gusts.Length > 1)
        {
            nextGust = t + Range(14f, 22f);
            var dir = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward;
            PlayAt(gusts[1 + rng.Next(gusts.Length - 1)], HeadPosition + dir * 6f, 0.35f * SlabTrim, Range(0.9f, 1.1f), 4f);
        }
        // The gull's call and wing beats as it takes off, following it.
        bool gullFlying = seagull != null && seagull.Flying;
        if (gullFlying && !gullWasFlying)
        {
            Play(gullWings, seagull.transform, 0.9f, 1f, 2f);
            Play(gullFlyOff, seagull.transform, 0.8f, 1f, 4f);
        }
        gullWasFlying = gullFlying;
        // The truck's wet spray as it passes under the plank, following it: from 5 s before it is under the plank (it
        // now drives in along the streets for about 13 s first).
        if (truckMover == null && truck != null) truckMover = truck.GetComponent<ScriptedMover>();
        bool truckActive = truck != null && truck.activeInHierarchy && (truckMover == null || truckMover.TimeToMark <= 5f);
        if (truckActive && !truckWasActive) Play(truckPass, truck.transform, 0.9f, 1f, 6f);
        truckWasActive = truckActive;
        if (sequencerOn) StepStress(t);
    }

    float HeadHeight => head != null ? head.position.y : 1.6f;
    Vector3 HeadPosition => head != null ? head.position : new Vector3(0f, 1.6f, -0.6f);

    /// <summary>
    /// The voice clips at their places in the recording, and the voice track muted while one of them speaks.
    /// Each clip is scheduled on the audio clock a little ahead, so it starts on its sample, not on a frame.
    /// </summary>
    void UpdateVoices(float t)
    {
        NarrationLevel = NarrationLevelAt(t);
        if (narration != null) narration.volume = NarrationLevel;
        if (voices == null) return;
        for (int i = 0; i < voices.Length; i++)
        {
            var line = voices[i];
            if (line.clip == null || started.Contains(i)) continue;
            if (t < line.start - 0.15f || t > line.start + 0.2f) continue;
            started.Add(i);
            var s = voiceSources[i];
            s.clip = line.clip;
            PlaceVoice(s, line.where);
            double at = AudioSettings.dspTime + Mathf.Max(0f, line.start - t);
            s.PlayScheduled(at);
            // B's doubles: the same clip, a few tens of milliseconds late, from around.
            var doubles = doubleSources[i];
            for (int k = 0; k < doubles.Length; k++)
            {
                doubles[k].clip = line.clip;
                PlaceDouble(doubles[k], k);
                doubles[k].PlayScheduled(at + doubleDelays[k]);
            }
            Started++;
        }
        // A and B stay at the head while it moves; the woman moves to the bed once the listener is there.
        for (int i = 0; i < voices.Length; i++)
        {
            if (voiceSources[i].isPlaying) PlaceVoice(voiceSources[i], voices[i].where);
            var doubles = doubleSources[i];
            for (int k = 0; k < doubles.Length; k++) if (doubles[k].isPlaying) PlaceDouble(doubles[k], k);
        }
    }

    /// <summary>One of B's doubles: head-locked at doubleDistance, back-left or front-left, doubleDb under B.</summary>
    void PlaceDouble(AudioSource s, int k)
    {
        Vector3 local = DoubleDirections[k % DoubleDirections.Length] * doubleDistance;
        s.transform.position = head != null ? head.TransformPoint(local) : HeadPosition + local;
        s.minDistance = doubleDistance;
        s.spatialBlend = 1f;
        s.volume = Mathf.Min(1f, ShortcutGain * Mathf.Pow(10f, doubleDb / 20f));
    }

    /// <summary>The full duck under a spoken line (1 = none).</summary>
    public float LineDuckLevel => lineDuck;
    public IReadOnlyList<Vector2> SpeechSpans => speechSpans;

    /// <summary>
    /// lineDuck while anyone speaks (a narrator span, an inner voice, the woman) and for the attack time before, so
    /// the duck is down when the first word starts; else 1. Public for tests.
    /// </summary>
    public float LineDuckTarget(float t)
    {
        float lead = lineDuckAttack;
        if (speechSpans != null)
            foreach (var span in speechSpans)
                if (t >= span.x - lead && t <= span.y) return lineDuck;
        if (voices != null)
            foreach (var line in voices)
                if (line.clip != null && t >= line.start - lead && t <= line.start + line.clip.length) return lineDuck;
        return 1f;
    }

    void PlaceVoice(AudioSource s, Placement where)
    {
        switch (where)
        {
            case Placement.RightOfHead:
                // A, the warning: to the right at ear height, head-locked, dry; full level at her distance.
                s.transform.position = head != null ? head.TransformPoint(HeadOffset(where)) : HeadPosition + HeadOffset(where);
                s.minDistance = Mathf.Max(0.5f, warningSide);
                s.maxDistance = 20f;
                s.spatialBlend = 1f;
                s.volume = 1f;
                break;
            case Placement.LeftOfHead:
                // B, the shortcut: close at the left ear, head-locked, dry; 3 dB louder through his VoiceGain.
                s.transform.position = head != null ? head.TransformPoint(HeadOffset(where)) : HeadPosition + HeadOffset(where);
                s.minDistance = 0.5f;
                s.spatialBlend = 1f;
                s.volume = 1f;
                break;
            case Placement.LeftOfBed:
                // The partner, left of the bed, about 1 m from the trainee (heard, never seen). Her first faint
                // "Hayatim" starts in the black, before the listener is moved into the bedroom (600 m away), so until
                // then she follows the head, 1 m to its left (it was about 60 dB down and inaudible; audit 2026-12-09).
                bool inBedroom = bedSpot != null && Vector3.Distance(HeadPosition, bedSpot.position) < 5f;
                if (inBedroom) s.transform.position = bedSpot.position + new Vector3(-1f, 0.65f, 0.2f);
                else s.transform.position = head != null ? head.TransformPoint(new Vector3(-1f, 0f, 0.2f)) : HeadPosition + Vector3.left;
                s.minDistance = 1f;
                s.volume = 1f;
                break;
        }
    }

    /// <summary>
    /// 0 inside a mute window (a placed voice clip speaks there), 1 elsewhere, with 40 ms ramps. After an early fall (W4)
    /// also 0 up to the end of the spoken span the film went on in (<see cref="EarlyFallMuteUntil"/>), rising over the
    /// same ramp after it. Public for tests.
    /// </summary>
    public float NarrationLevelAt(float t)
    {
        const float ramp = 0.04f;
        float level = 1f;
        if (!float.IsNegativeInfinity(earlyFallMuteUntil))
            level = Mathf.InverseLerp(earlyFallMuteUntil, earlyFallMuteUntil + ramp, t);
        void Window(float a, float b)
        {
            float inside = Mathf.Min(Mathf.InverseLerp(a - ramp, a, t), 1f - Mathf.InverseLerp(b, b + ramp, t));
            level = Mathf.Min(level, 1f - Mathf.Clamp01(inside));
        }
        if (muteWindows != null && muteWindows.Length > 0)
            foreach (var w in muteWindows) Window(w.x, w.y);
        else if (voices != null)
            foreach (var line in voices) if (line.clip != null) Window(line.start, line.start + line.clip.length);
        return level;
    }

    void OnCue(string cue)
    {
        var s = settings;
        float t = timeline.Time;
        switch (cue)
        {
            case "intro":
                Begin(t);
                onSlab = true;
                StartLoop(rainLightLoop, bedLevel * openingTrim, 1.2f);
                StartLoop(windLoop, bedLevel * 0.7f * openingTrim, 1.2f);
                StartLoop(trafficLoop, bedLevel * 0.6f * openingTrim, 1.2f);
                SetTrafficMuffled(true);
                if (tarp != null) StartLoop(tarpLoop, 0.4f * openingTrim, 1f);
                break;
            case "weather":
                if (plasticSheet != null) StartLoop(plasticLoop, 0.55f * openingTrim, 1.5f);
                break;
            case "factory":
                PlayAt(carHorn, new Vector3(-25f, -(s != null ? s.slabHeight : 9f), 22f), 0.6f * SlabTrim, 1f, 8f);
                break;
            case "dirty":
                // The tarp behind snaps with the gust.
                if (tarpLoop != null) { tarpLoop.Fade(openingTrim, 0.4f); timeline.Schedule(4f, () => tarpLoop.Fade(0.4f * openingTrim, 3f)); }
                break;
            case "must_cross":
                if (seagull != null) Play(gullCall, seagull.transform, 0.4f, 1f, 3f);   // was 0.8: it masked "Karsiya gecmen"
                break;
            case "step_on":
                // These creaks sit on the line's words, so they stay with the cue. The void opens with the foot
                // landing (SoundCues.Sound.PlankLanding): at this same moment in the fixed film, later when the voice
                // waits for the step.
                ScheduleCreaks(s != null ? s.stepOnCreaks : null, s != null ? s.stepOnCreakVolumes : null);
                break;
            case "nobody":
                // A gust from behind left, 7 s after the sigh's line starts (manifest).
                if (gusts != null && gusts.Length > 0)
                    timeline.Schedule(s != null ? s.gustDelay : 7f, () => PlayAt(gusts[0], HeadPosition + new Vector3(-4f, 0.5f, -4f), 0.8f, 1f, 4f));
                break;
            case "slippery":
                Swell();
                break;
            case "voices":
                // The ambience ducks with the fog closing in (DESIGN 14: the visual side of the duck).
                DuckBeds(voicesDuck, s != null ? s.voicesFogCloseTime : 3f, s != null ? s.voicesFogDelay : 0.8f);
                // The music bed rises as the world ducks (DESIGN 6 `voices`); it is not a bed, so the duck leaves it.
                StartLoop(droneLoop, droneLevel, 6f);
                break;
            case "one_more":
                DuckBeds(1f, s != null ? s.oneMoreFogOpenTime : 2.5f, 0f);
                ScheduleCreaks(s != null ? s.oneMoreCreaks : null, s != null ? s.oneMoreCreakVolumes : null);
                break;
            case "sway":
                swayTime = t;
                joltTime = timeline.TimeOf("jolt");
                kickTime = timeline.TimeOf("kick");
                sequencerOn = plankStress != null && plankStress.Length > 0;
                nextStress = t;
                break;
            case "jolt":
                // One heavy stress at the jolt: 03, 04 or 07 at pitch 0.75, full volume (manifest).
                if (plankStress != null && plankStress.Length >= 7)
                    PlayAtFeet(plankStress[new[] { 2, 3, 6 }[rng.Next(3)]], 1f, 0.75f);
                break;
            case "kick":
                sequencerOn = false;
                // The air past the ears (stereo, 2D): starts with the kick; the cut to black stops it.
                Play2D(fallRush, 1f);
                // The music ends with the kick, under the rush.
                if (droneLoop != null) droneLoop.Fade(0f, 0.2f);
                break;
            case "cut":
                // Cut to black: the site's sound stops with the picture (variant C has no cut; it ends at `black`).
                if (s == null || s.fallVariant != FallVariant.C) StopSite();
                break;
            case "black":
                StopSite();
                break;
        }
    }

    void OnSound(SoundCues.Sound sound, float value, float time)
    {
        switch (sound)
        {
            case SoundCues.Sound.Thunder:
                Play2D(value > 0.5f ? thunderDistant : thunderClose, value > 0.5f ? 0.7f : 0.5f);   // close crack was 1.0, over the narrator
                break;
            case SoundCues.Sound.GustAtNape:
                Play2D(gustAtNape, 0.45f);   // was 0.9: it masked "Yagli, oldukca kirli" (audit 2026-12-09)
                break;
            case SoundCues.Sound.RainDip:
                // With the sigh the rain and wind dip for 1-2 s and come back (DESIGN 14: nobody).
                foreach (var loop in new[] { rainLightLoop, rainHeavyLoop, windLoop })
                {
                    if (loop == null) continue;
                    float back = loop.target;
                    loop.Fade(back * 0.25f, 0.3f);
                    timeline.Schedule(1.5f, () => loop.Fade(back, 0.6f));
                }
                break;
            case SoundCues.Sound.BootSqueak:
                if (bootSqueaks != null && bootSqueaks.Length > 0) PlayAtFeet(Pick(bootSqueaks), 0.9f, 1f);
                PlayCreak(0.8f);   // the plank answers the slip
                break;
            case SoundCues.Sound.Heartbeat:
            case SoundCues.Sound.CalmHeartbeat:
                Play2D(heartbeat, sound == SoundCues.Sound.Heartbeat ? heartbeatLevel : heartbeatLevel * 0.8f);
                break;
            case SoundCues.Sound.Grit:
                // Grit rolls off the slab edge beside the plank, and lands in the street 1.4 s later.
                PlayAt(gritRoll, new Vector3(0.4f, 0f, 0f), 0.8f, 1f, 1f);
                if (gritHits != null && gritHits.Length > 0)
                    timeline.Schedule(1.4f, () => PlayAt(Pick(gritHits), new Vector3(0.4f, -(settings != null ? settings.slabHeight : 9f), 1.5f), 0.7f, 1f, 3f));
                break;
            case SoundCues.Sound.RainOnWindow:
                // The bedroom: the same rain on the window, now harmless; a quiet room under it.
                running = true;
                if (windowRainLoop != null && bedroomWindow != null) windowRainLoop.source.transform.position = bedroomWindow.position;
                StartLoop(windowRainLoop, 0.8f, 1.2f);
                StartLoop(roomToneLoop, 0.2f, 1.2f);
                break;
            case SoundCues.Sound.SlippersAway:
                // From the left of the bed towards the door (the recede is in the recording), then the door left ajar.
                if (bedSpot != null) PlayAt(slippers, bedSpot.position + new Vector3(-0.9f, 0.1f, 0.6f), 1f, 1f, 1f);
                // The door in the pause before "Iyisin, iyi" (123.1 s), quieter: it was on "Vucudunu yokluyorsun" at 0.55.
                timeline.Schedule(4.9f, () => { if (door != null) PlayAt(doorAjar, door.position, 0.25f, 1f, 1.5f); });
                break;
            case SoundCues.Sound.PlankCreak:
                PlayCreak(value);
                break;
            case SoundCues.Sound.PlankLanding:
                // Past the edge: the wind is up (+4 dB), the street below is no longer muffled, the rain swells.
                if (windLoop != null) windLoop.Fade(Mathf.Min(1f, bedLevel * 0.7f * 1.58f), 2f);
                SetTrafficMuffled(false);
                onSlab = false;
                // The slab section's trim ends: the rain and the street come back to the full bed.
                Retarget(rainLightLoop, bedLevel, 2f);
                Retarget(trafficLoop, bedLevel * 0.6f, 2f);
                Swell();
                StartLoop(plankRainLoop, 0.7f, 1.5f);
                break;
            case SoundCues.Sound.StopAll:
                StopSite();
                break;
        }
    }

    // ------------------------------------------------------------------ plank stress sequencer

    /// <summary>
    /// Wood stress under the feet from `sway` to `kick` (manifest, round 2): events every 0.9-1.6 s at first, every
    /// 0.35-0.7 s by `jolt`, a quarter skipped; never one of the last two again; pitch 0.80-0.95; louder with the sway;
    /// the small fibre cracks (05, 06) rare and only in the second half.
    /// </summary>
    void StepStress(float t)
    {
        if (t < nextStress) return;
        float u = float.IsNaN(joltTime) || joltTime <= swayTime ? 1f : Mathf.Clamp01((t - swayTime) / (joltTime - swayTime));
        nextStress = t + Mathf.Lerp(Range(0.9f, 1.6f), Range(0.35f, 0.7f), u);
        if (!float.IsNaN(kickTime) && t >= kickTime) { sequencerOn = false; return; }
        if (rng.NextDouble() < 0.25) return;
        int count = plankStress.Length + (plankCreaks?.Length ?? 0);
        int pick = -1;
        for (int tries = 0; tries < 12 && pick < 0; tries++)
        {
            int k = rng.Next(count);
            if (lastStress.Contains(k)) continue;
            bool fibre = k == 4 || k == 5;
            if (fibre && (u < 0.5f || t - lastFibreCrack < 4f)) continue;
            if (fibre) lastFibreCrack = t;
            pick = k;
        }
        if (pick < 0) return;
        lastStress.Add(pick);
        if (lastStress.Count > 2) lastStress.RemoveAt(0);
        var clip = pick < plankStress.Length ? plankStress[pick] : plankCreaks[pick - plankStress.Length];
        float volume = Mathf.Lerp(0.4f, 1f, u) * Mathf.Pow(10f, Range(-8f, 0f) * (1f - u) / 20f);
        PlayAtFeet(clip, volume, Range(0.8f, 0.95f), along: Range(-0.3f, 0.3f));
    }

    /// <summary>Creaks at fixed offsets from the current cue, placed on the narration's words (settings).</summary>
    void ScheduleCreaks(float[] delays, float[] volumes)
    {
        if (delays == null || delays.Length == 0) { PlayCreak(0.8f); return; }
        for (int i = 0; i < delays.Length; i++)
        {
            float volume = volumes != null && i < volumes.Length ? volumes[i] : 0.8f;
            timeline.Schedule(delays[i], () => PlayCreak(volume));
        }
    }

    void PlayCreak(float volume)
    {
        if (plankCreaks != null && plankCreaks.Length > 0) PlayAtFeet(Pick(plankCreaks), volume, Range(0.85f, 0.95f));
    }

    // ------------------------------------------------------------------ helpers

    void Begin(float t)
    {
        earlyFallMuteUntil = float.NegativeInfinity;
        running = true;
        site = true;
        Started = 0;
        nextCarPass = t + Range(3f, 6f);
        nextGust = t + Range(10f, 16f);
        gullWasFlying = false;
        truckWasActive = truck != null && truck.activeInHierarchy;
        sequencerOn = false;
        lastStress.Clear();
        lastFibreCrack = -10f;
    }

    void StartLoop(Loop loop, float volume, float fadeIn)
    {
        if (loop == null) return;
        if (!loop.source.isPlaying)
        {
            loop.value = 0f;
            loop.source.volume = 0f;
            // Start each loop at a random point so two runs do not sound the same.
            loop.source.time = Range(0f, Mathf.Max(0f, loop.source.clip.length - 1f));
            loop.source.Play();
        }
        loop.level = volume;
        loop.Fade(volume, fadeIn);
    }

    void Swell()
    {
        if (rainHeavyLoop == null) return;
        StartLoop(rainHeavyLoop, bedLevel * 0.8f, 2f);
        timeline.Schedule(6f, () => rainHeavyLoop.Fade(bedLevel * 0.15f, 4f));
    }

    float SlabTrim => onSlab ? openingTrim : 1f;

    /// <summary>Moves a loop to a new level, keeping a running bed duck: the duck's depth applies to the new level.</summary>
    static void Retarget(Loop loop, float to, float seconds)
    {
        if (loop == null) return;
        loop.level = to;
        if (loop.restore > 0f)
        {
            float depth = loop.target / loop.restore;
            loop.restore = to;
            loop.Fade(to * depth, seconds);
        }
        else loop.Fade(to, seconds);
    }

    void DuckBeds(float factor, float seconds, float delay)
    {
        void Duck()
        {
            foreach (var loop in new[] { rainLightLoop, rainHeavyLoop, windLoop, trafficLoop, plankRainLoop, tarpLoop, plasticLoop })
            {
                if (loop == null || !loop.source.isPlaying) continue;
                // Duck from, and come back to, the loop's current target: its start level is stale once a swell or
                // the edge boost has moved it (heavy rain came back 14.5 dB too loud at one_more, wind lost its boost).
                if (factor < 1f)
                {
                    if (loop.restore < 0f) loop.restore = loop.target;
                    loop.Fade(loop.restore * factor, seconds);
                }
                else
                {
                    loop.Fade(loop.restore >= 0f ? loop.restore : loop.target, seconds);
                    loop.restore = -1f;
                }
            }
        }
        if (delay > 0f) timeline.Schedule(delay, Duck);
        else Duck();
    }

    void SetTrafficMuffled(bool muffled)
    {
        if (trafficFilter != null) trafficFilter.cutoffFrequency = muffled ? 900f : 22000f;
    }

    Voice Free()
    {
        foreach (var v in pool) if (!v.source.isPlaying) return v;
        // All busy: take the one closest to its end.
        Voice best = pool[0];
        float left = float.MaxValue;
        foreach (var v in pool)
        {
            float l = v.source.clip != null ? v.source.clip.length - v.source.time : 0f;
            if (l < left) { left = l; best = v; }
        }
        return best;
    }

    void Fire(AudioClip clip, Vector3 position, Transform follow, float volume, float pitch, float minDistance, bool spatial)
    {
        if (clip == null) return;
        var v = Free();
        v.follow = follow;
        v.offset = Vector3.zero;
        v.source.transform.position = follow != null ? follow.position : position;
        v.source.spatialBlend = spatial ? 1f : 0f;
        v.source.minDistance = minDistance;
        v.source.clip = clip;
        v.source.volume = volume * LineDuck;
        v.level = volume;
        v.source.pitch = pitch;
        v.source.loop = false;
        v.source.Play();
        Started++;
        OneShotStarted?.Invoke(clip, timeline != null ? timeline.Time : 0f);
    }

    void PlayAt(AudioClip clip, Vector3 position, float volume, float pitch, float minDistance) => Fire(clip, position, null, volume, pitch, minDistance, true);
    void Play(AudioClip clip, Transform follow, float volume, float pitch, float minDistance) => Fire(clip, Vector3.zero, follow, volume, pitch, minDistance, true);
    void Play2D(AudioClip clip, float volume) => Fire(clip, Vector3.zero, null, volume, 1f, 1f, false);

    void PlayAtFeet(AudioClip clip, float volume, float pitch, float along = 0f)
    {
        Vector3 at = feet != null ? feet.position : HeadPosition - Vector3.up * 1.6f;
        Fire(clip, at + new Vector3(0f, 0.05f, along), null, volume, pitch, 1f, true);
    }

    AudioClip Pick(AudioClip[] clips) => clips[rng.Next(clips.Length)];
    float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    /// <summary>
    /// The early fall (build contract slice 3, W4): all of the site stops at once (beds, loops, one-shots), the voice clips
    /// stop and every one placed before resumeAt (the film goes on at `black`) is skipped, so no inner voice is heard;
    /// then the fall rush plays (2D, as at `kick`), never ducked.
    /// </summary>
    public void EarlyFall(float resumeAt)
    {
        StopSite();
        if (voices != null && voiceSources != null)
        {
            for (int i = 0; i < voices.Length && i < voiceSources.Length; i++)
            {
                if (float.IsNaN(resumeAt) || voices[i].start < resumeAt) started.Add(i);
                // Stop cancels a clip scheduled a little ahead (PlayScheduled) too.
                if (started.Contains(i))
                {
                    voiceSources[i].Stop();
                    foreach (var d in doubleSources[i]) d.Stop();
                }
            }
        }
        LineDuck = 1f;
        // The voice track goes on at resumeAt: silent until the spoken span there ends (the tail of the last line).
        earlyFallMuteUntil = resumeAt;
        if (!float.IsNaN(resumeAt) && speechSpans != null)
            foreach (var span in speechSpans)
                if (resumeAt >= span.x - lineDuckAttack && resumeAt <= span.y) earlyFallMuteUntil = Mathf.Max(earlyFallMuteUntil, span.y);
        if (float.IsNaN(earlyFallMuteUntil)) earlyFallMuteUntil = float.NegativeInfinity;
        if (narration != null) narration.volume = 0f;
        Play2D(fallRush, 1f);
    }

    /// <summary>
    /// The early fall's narrator line, in the black (W4). Returns its length in seconds; 0 when the slot is empty (nothing
    /// plays, nothing waits).
    /// </summary>
    public float PlayEarlyFallLine()
    {
        if (earlyFallLine == null) return 0f;
        if (earlyFallSource == null) earlyFallSource = NewSource("EarlyFallLine", false, 1f);
        earlyFallSource.clip = earlyFallLine;
        earlyFallSource.volume = 1f;
        earlyFallSource.loop = false;
        earlyFallSource.Play();
        Started++;
        return earlyFallLine.length;
    }

    /// <summary>Everything of the site stops at once (the cut to black); the voice track and its clips go on.</summary>
    void StopSite()
    {
        site = false;
        sequencerOn = false;
        // A bed duck left open (an early fall between `voices` and `one_more`, W4) must not carry into the next run.
        foreach (var loop in loops) { loop.source.Stop(); loop.source.volume = 0f; loop.value = 0f; loop.target = 0f; loop.restore = -1f; }
        foreach (var v in pool) { v.source.Stop(); v.follow = null; }
    }

    /// <summary>The run is over (Idle): all sound stops and the voice clips can play again next run.</summary>
    void StopEverything()
    {
        StopSite();
        if (voiceSources != null) foreach (var s in voiceSources) s.Stop();
        if (doubleSources != null) foreach (var doubles in doubleSources) foreach (var d in doubles) d.Stop();
        if (earlyFallSource != null) earlyFallSource.Stop();
        earlyFallMuteUntil = float.NegativeInfinity;
        started.Clear();
        onSlab = false;
        running = false;
        NarrationLevel = 1f;
        LineDuck = 1f;
        if (narration != null) narration.volume = 1f;
    }
}
