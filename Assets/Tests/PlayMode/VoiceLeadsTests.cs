// The voice leads (headset report 2026-12-23, scenario cddef6d in the VR platform player): "the arrow 'Sol bilegindeki
// saate bak' showed first, then the narration said 'Saatine bakiyorsun'". The clock ran on game time whenever the
// narration was not playing (CueTimeline.Tick), so a narration that did not play for a while (a streamed clip starting
// or not resuming after a pause or a hold) let the clock, the holds and the hints run ahead of the words; and a hold's
// timer, and with it the hint, counted from the clock's arrival at the gate whatever the voice was doing.
// These tests play a real AudioSource (a generated clip, real time, real frames) under CueTimeline, GuidedActions and
// HintDisplay, stall the narration behind the timeline's back (paused every frame, as a stream that does not resume),
// and check:
// 1. A short stall (under the grace): the clock never runs more than 0.1 s past the narration's own position; the hold
//    comes when the voice reaches the end of the line, and the hint only hintDelay after that.
// 2. A long stall (past the grace, so the clock goes on without the voice, with a warning): the hint still waits until
//    the voice has reached the end of its line and waited hintDelay there.
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class VoiceLeadsTests
{
    const int Rate = 48000;
    const float PalmCue = 0.5f, FactoryCue = 4f;
    // The palm action holds GuidedActions.HoldLead (0.15 s) before `factory`.
    const float HoldPoint = FactoryCue - GuidedActions.HoldLead;
    const float HintDelay = 1f;
    const float Drift = 0.1f;

    GameObject root;
    AudioClip clip;
    CueTable table;
    PrototypeSettings settings;
    CueTimeline timeline;
    GuidedActions guided;
    HintDisplay hint;
    AudioSource voice;
    bool warned;

    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Warning && message.StartsWith("[CueTimeline] The narration has not played")) warned = true;
    }

    // No EmptySceneFixture: run as the first fixture it unloaded the test runner's own scene and the run hung. The objects
    // here are self-contained, so a Site left loaded by an earlier fixture does not matter (its film stays in Idle).
    [SetUp]
    public void SetUp()
    {
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= OnLog;
        if (root != null) Object.Destroy(root);
        if (clip != null) Object.Destroy(clip);
        if (table != null) Object.Destroy(table);
        if (settings != null) Object.Destroy(settings);
    }

    void Build()
    {
        root = new GameObject("VoiceLeadsRoot");
        if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
        var head = new GameObject("Head").transform;
        head.SetParent(root.transform, false);
        head.localPosition = new Vector3(0f, 1.6f, 0f);

        // 12 s of near silence: what matters is the play position, not what is heard.
        clip = AudioClip.Create("VoiceLeadsClip", Rate * 12, 1, Rate, false);
        var data = new float[Rate * 12];
        for (int i = 0; i < data.Length; i++) data[i] = (i % 2 == 0 ? 1e-4f : -1e-4f);
        clip.SetData(data, 0);
        voice = root.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        voice.clip = clip;

        table = ScriptableObject.CreateInstance<CueTable>();
        table.cues.Add(new CueTable.Cue { name = "intro", time = 0f });
        table.cues.Add(new CueTable.Cue { name = "palm", time = PalmCue });
        table.cues.Add(new CueTable.Cue { name = "factory", time = FactoryCue });

        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        settings.waitForever = true;
        settings.hintDelay = HintDelay;

        timeline = root.AddComponent<CueTimeline>();
        timeline.Table = table;
        timeline.Narration = voice;
        guided = root.AddComponent<GuidedActions>();
        guided.Settings = settings;
        guided.Head = head;
        // Nobody acts: no hand is tracked.
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        hint = root.AddComponent<HintDisplay>();
        hint.Settings = settings;
        hint.Head = head;
        hint.Actions = guided;
    }

    float VoiceAt => voice.timeSamples / (float)Rate;

    IEnumerator StartRun()
    {
        Build();
        Debug.Log($"[VoiceLeadsTests] {TestContext.CurrentContext.Test.Name} starts");
        timeline.Play();
        guided.Begin(timeline, table);
        for (int i = 0; i < 30 && !voice.isPlaying; i++) yield return null;
        if (!voice.isPlaying) Assert.Ignore("no audio output in this editor: the narration does not play");
        float until = Time.realtimeSinceStartup + 5f;
        while (VoiceAt < 1f)
        {
            if (Time.realtimeSinceStartup > until) Assert.Ignore($"no audio output in this editor: the narration's position does not move ({VoiceAt:0.000} s)");
            yield return null;
        }
    }

    /// <summary>The narration does not play for this long (real time): paused again every frame after the clock's update.</summary>
    IEnumerator Stall(float seconds, bool clockFollows)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            voice.Pause();
            yield return null;
            voice.Pause();
            if (clockFollows)
                Assert.LessOrEqual(timeline.Time, VoiceAt + Drift,
                    $"the clock stays with the narration while it does not play (clock {timeline.Time:0.000} s, voice {VoiceAt:0.000} s)");
        }
    }

    /// <summary>
    /// On to the hold and through it until the hint shows, checking every frame that the hint never shows before the
    /// voice has reached the end of its line and waited there; returns when it shows.
    /// </summary>
    IEnumerator ToTheHint(bool clockFollows)
    {
        float voiceArrived = float.NaN;
        float deadline = Time.realtimeSinceStartup + 20f;
        while (!hint.Shown)
        {
            if (Time.realtimeSinceStartup > deadline)
                Assert.Fail($"no hint (clock {timeline.Time:0.000} s, voice {VoiceAt:0.000} s, holding {timeline.Holding}, held {timeline.HeldFor:0.00} s)");
            yield return null;
            if (clockFollows && !timeline.Holding)
                Assert.LessOrEqual(timeline.Time, VoiceAt + Drift,
                    $"the clock never runs ahead of the narration (clock {timeline.Time:0.000} s, voice {VoiceAt:0.000} s)");
            if (float.IsNaN(voiceArrived) && VoiceAt >= HoldPoint - 0.01f) voiceArrived = Time.realtimeSinceStartup;
            if (timeline.HeldFor > 0f && VoiceAt >= HoldPoint - 0.01f)
                Assert.IsFalse(voice.isPlaying, "the voice is paused while it waits at the end of its line");
        }
        Assert.AreEqual("palm", hint.ShownCue);
        Assert.IsFalse(float.IsNaN(voiceArrived), $"the hint showed before the voice reached the end of its line (voice {VoiceAt:0.000} s)");
        // Real time from the voice's arrival: at least the delay, less a frame (HeldFor sums the frames' game time).
        Assert.GreaterOrEqual(Time.realtimeSinceStartup - voiceArrived, HintDelay - 0.1f,
            "the hint shows hintDelay after the voice has reached the end of its line, not before");
        Assert.IsTrue(timeline.Holding);
        Assert.AreEqual(HoldPoint, timeline.Time, 1e-3f, "the clock stands at the hold point");
    }

    [UnityTest]
    public IEnumerator ShortStall_TheClockWaitsForTheVoice_AndTheHintComesAfterTheLine()
    {
        yield return StartRun();
        Assert.AreEqual(2f, timeline.NarrationStallGrace, 1e-6f, "the default grace");
        yield return Stall(1.5f, true);
        yield return ToTheHint(true);

        // The trainer's escape (as a late trainee doing it): the hint goes, the voice goes on from where it waited.
        float parkedAt = VoiceAt;
        Assert.IsTrue(guided.CompleteHeldAsAssisted());
        yield return null;
        yield return null;
        Assert.IsFalse(timeline.Holding, "the hold ended");
        Assert.IsTrue(voice.isPlaying, "the voice goes on");
        Assert.IsFalse(hint.Shown, "the hint went");
        Assert.GreaterOrEqual(VoiceAt, parkedAt, "on from where it waited, nothing said again");
        Assert.LessOrEqual(parkedAt, HoldPoint + 0.1f, "it waited at the end of its line, within a frame or two");
        Assert.LessOrEqual(timeline.Time, VoiceAt + Drift, "the clock with the voice");
    }

    [UnityTest]
    public IEnumerator LongStall_TheClockGoesOnWithoutTheVoice_ButTheHintStillWaitsForTheLine()
    {
        yield return StartRun();
        timeline.NarrationStallGrace = 0.3f;
        warned = false;
        Application.logMessageReceived += OnLog;
        // Past the grace the clock runs on game time: by the end of the stall it is at the hold, the voice still at 1 s.
        yield return Stall(3.5f, false);
        Assert.IsTrue(timeline.Holding, "test: the clock reached the hold without the voice");
        Assert.Less(VoiceAt, HoldPoint - 1f, "test: the voice is still well behind");
        Assert.IsFalse(hint.Shown, "no hint before the voice has said its line");
        Assert.Less(timeline.HeldFor, HintDelay, "test: the hold without the voice has not reached the hint's delay");
        yield return ToTheHint(false);
        Assert.IsTrue(warned, "the stall past the grace is logged as a warning");
    }
}
