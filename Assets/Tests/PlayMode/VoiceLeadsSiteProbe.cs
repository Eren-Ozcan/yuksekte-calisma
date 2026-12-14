// Probe (Explicit, about 2 min real time) for the headset report of 2026-12-23: "the hint came first, then the line".
// The real Site scene, VoiceWaits with waitForever, the real narration on its own clock (game time 1x, real frames), a
// trainee who never does anything until the hint shows and then does it 1 s later (the trainer's escape stands in for
// the doing). Per waiting action up to `step_on` it logs ([VoiceLeadsProbe]) the line's cue, the hold point (end of the
// line), the clock and the narration's own position (timeSamples) when the hold begins, when the hint shows and when the
// hold ends. It fails if a hint shows before the narration has reached the end of its line, or if the clock runs more
// than 0.1 s ahead of the narration while the narration should be playing.
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class VoiceLeadsSiteProbe
{
    const float EyeHeight = 1.65f;
    const float Drift = 0.1f;
    const float DoItAfterHint = 1f;

    FilmDirector director;
    CueTimeline timeline;
    GuidedActions guided;
    HintDisplay hint;
    AudioSource narration;
    InteractionModel savedInteraction;
    bool savedWaitForever;

    [TearDown]
    public void TearDown()
    {
        if (director != null)
        {
            director.Settings.interaction = savedInteraction;
            director.Settings.waitForever = savedWaitForever;
        }
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    float VoiceAt => narration.timeSamples / (float)narration.clip.frequency;

    [UnityTest, Explicit("probe: about 2 min of real time with the real narration")]
    public IEnumerator Probe_EveryHint_ComesAfterItsLine_AndTheClockNeverLeadsTheVoice()
    {
        Time.captureDeltaTime = 0f;
        Time.timeScale = 1f;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;
        director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        director.UserPresent = () => true;
        savedInteraction = director.Settings.interaction;
        savedWaitForever = director.Settings.waitForever;
        director.Settings.interaction = InteractionModel.VoiceWaits;
        director.Settings.waitForever = true;
        timeline = director.Timeline;
        narration = timeline.Narration;
        guided = director.Actions;
        hint = Object.FindFirstObjectByType<HintDisplay>();
        var placement = Object.FindFirstObjectByType<RigPlacement>();
        var walk = Object.FindFirstObjectByType<WalkControls>();
        Assert.IsNotNull(narration, "the narration source");
        Assert.IsNotNull(narration.clip, "the narration clip");
        Assert.IsNotNull(hint, "the hint");
        var eye = placement.Head;
        Behaviour cameraRig = null;
        for (var t = eye; t != null && cameraRig == null; t = t.parent) cameraRig = t.GetComponent("OVRCameraRig") as Behaviour;
        Assert.IsNotNull(cameraRig, "test: the eye anchor is under the OVRCameraRig");
        cameraRig.enabled = false;
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        if (walk != null)
        {
            walk.MoveOverride = () => Vector2.zero;
            walk.TurnOverride = () => Vector2.zero;
        }
        if (director.Current != FilmDirector.Phase.Idle) director.GoIdle();
        Debug.Log($"[VoiceLeadsProbe] clip '{narration.clip.name}' {narration.clip.length:0.00} s, {narration.clip.frequency} Hz, load type {narration.clip.loadType}");

        // Standing at the start spot, looking 100 degrees to the right of the plank and level: no look, step or hand
        // counts, so every action waits.
        void Pose()
        {
            eye.position = placement.PointAt(-0.6f, 0f) + Vector3.up * EyeHeight;
            eye.rotation = placement.StartSpot.rotation * Quaternion.Euler(0f, 100f, 0f);
        }
        Pose();
        director.StartRun();
        Assert.IsTrue(director.VoiceWaits, "a VoiceWaits run");

        var table = timeline.Table;
        var report = new StringBuilder();
        report.AppendLine("[VoiceLeadsProbe] action | cue s | hold point s | hold begins clock/voice | hint clock/voice (real s after the voice arrived) | hold ends clock/voice");
        var failures = new List<string>();
        float worstLead = 0f;
        string heldCue = null, hintCue = null;
        string row = "";
        float voiceArrivedReal = float.NaN, hintShownReal = float.NaN;
        float holdPoint = float.NaN;
        var done = new HashSet<string>();
        float deadline = Time.realtimeSinceStartup + 400f;

        while (!done.Contains("step_on"))
        {
            if (Time.realtimeSinceStartup > deadline) Assert.Fail($"probe timed out at clock {timeline.Time:0.00} s");
            Pose();
            if (director.Paused) director.ClearInterruptions(0f);
            yield return null;
            if (director.Current != FilmDirector.Phase.Running) Assert.Fail($"left Running ({director.Current}) at clock {timeline.Time:0.00} s");

            float voice = VoiceAt;
            float clock = timeline.Time;
            // While nothing holds and the narration should be playing, the clock must not lead it.
            if (!timeline.Holding && clock < narration.clip.length - 0.5f)
            {
                float lead = clock - voice;
                if (lead > worstLead) worstLead = lead;
                if (lead > Drift && failures.Count < 30) failures.Add($"clock {clock:0.000} s leads the voice {voice:0.000} s by {lead:0.000} s (playing {narration.isPlaying})");
            }

            var held = guided.HeldAction;
            if (held != null && heldCue != held.cue)
            {
                heldCue = held.cue;
                hintCue = null;
                voiceArrivedReal = hintShownReal = float.NaN;
                holdPoint = table.TimeOf(held.until) - (held.lead > 0f ? held.lead : GuidedActions.HoldLead);
                row = $"{held.cue} | {table.TimeOf(held.cue):0.00} | {holdPoint:0.00} | {clock:0.000}/{voice:0.000}";
            }
            if (heldCue != null && float.IsNaN(voiceArrivedReal) && voice >= holdPoint - 0.01f) voiceArrivedReal = Time.realtimeSinceStartup;
            if (heldCue != null && hint.Shown && hintCue == null)
            {
                hintCue = hint.ShownCue;
                hintShownReal = Time.realtimeSinceStartup;
                float after = hintShownReal - voiceArrivedReal;
                row += $" | {clock:0.000}/{voice:0.000} ({(float.IsNaN(after) ? "voice not there" : after.ToString("0.00"))})";
                if (hint.ShownCue != heldCue) failures.Add($"hint `{hint.ShownCue}` shows in the hold for `{heldCue}`");
                if (voice < holdPoint - 0.01f) failures.Add($"hint `{hintCue}` shows with the voice at {voice:0.000} s, before the end of its line ({holdPoint:0.00} s)");
                if (float.IsNaN(after) || after < hint.Delay - 0.1f) failures.Add($"hint `{hintCue}` shows {after:0.00} s after the voice reached the end of its line (delay {hint.Delay:0.0} s)");
            }
            if (heldCue != null && hintCue != null && Time.realtimeSinceStartup - hintShownReal >= DoItAfterHint && timeline.Holding)
            {
                // The late trainee does it now (the trainer's escape stands in for the doing).
                Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"complete `{heldCue}`");
                yield return null;
                row += $" | {timeline.Time:0.000}/{VoiceAt:0.000} (playing {narration.isPlaying})";
                report.AppendLine("[VoiceLeadsProbe] " + row);
                done.Add(heldCue);
                heldCue = null;
            }
        }
        report.AppendLine($"[VoiceLeadsProbe] worst clock lead over the voice while it should play: {worstLead:0.000} s; held {string.Join(", ", done)}");
        Debug.Log(report.ToString());
        foreach (var f in failures) Debug.Log("[VoiceLeadsProbe] FAIL " + f);
        Assert.IsEmpty(failures, string.Join("\n", failures));
    }
}
