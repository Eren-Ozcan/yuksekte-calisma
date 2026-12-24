// Play mode checks of slice 3, W4 (docs/INTERACTION_PLAN.md, "W4: early fall") on the built Site scene. The camera
// rig's own tracking update is switched off, so the test moves the real eye anchor (the head the film reads) as head
// tracking would; the sticks are WalkControls' overrides, the hand and trigger HarnessGrab's hooks.
// - The whole early fall with the real narration on its own clock (game time 1x), from the voice's hold for `palm` (the
//   narration parked there by the hold): off the plank's side over the gap for 0.6 s, black within a frame, the fall rush, all of the site's sound stopped, the body hidden, no fall motion; 2 s of
//   black with the empty narrator slot; the clock jumps to `black` with the narration on that cue's sample; `wake`, the
//   bedroom, `end`, Idle; `kick` never fires (test point 1).
// - The rules at 4x with the narration off the clock: 0.5 m for 2 s (the wall shows) and 0.6 m for 0.5 s then back: no
//   fall; past the forward and backward limits: no fall; the stick pushing sideways on the plank and at the slab's
//   corner over the gap, diagonally from the slab, and forward along the slab's 0.75 m from a hair past the narrowing
//   (where WalkLimits lets it slide on into the zone's geometry): no fall (test points 2-4).
// - A held harness, an open action with its hint, and a narrator line set to a clip: the harness drops, the action is
//   Cancelled (no Completed), the hint goes, the line plays in the black before the jump and `wake` (test point 6).
// - FixedFilm: no early fall whatever the head does (test point 5).
// Expected numbers are the contract's written out here (0.55 m, 0.45 m side walls, both since the user feedback of
// 2026-12-23; 0.6 s, 2 s, the cue times 109.3 and 113.6 s).
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class Slice3EarlyFallFilmTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float Dwell = 0.6f;
    const float Black = 2f;
    const float BlackCue = 109.3f;
    const float WakeCue = 113.6f;

    FilmDirector director;
    CueTimeline timeline;
    GuidedActions guided;
    HarnessGrab grab;
    RigPlacement placement;
    WalkControls walk;
    FilmAudio audio;
    ViewFader fader;
    FeetStandIn feet;
    HintDisplay hint;
    Transform eye;
    AudioSource narration;
    InteractionModel savedInteraction;
    bool savedWaitForever;
    Vector2 move;
    bool rightPresent;
    HandFrame rightFrame;
    HarnessGrab.GrabInput rightInput;
    readonly List<string> fired = new List<string>();
    readonly List<string> completed = new List<string>();
    readonly List<(AudioClip clip, float time)> oneShots = new List<(AudioClip, float)>();

    IEnumerator Load(float speed)
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = speed;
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
        grab = director.Harness;
        audio = director.Audio;
        Assert.IsNotNull(audio, "the director's FilmAudio (rebuild the scene: Tools/pipeline.sh quick)");
        placement = Object.FindFirstObjectByType<RigPlacement>();
        walk = Object.FindFirstObjectByType<WalkControls>();
        fader = Object.FindFirstObjectByType<ViewFader>();
        feet = Object.FindFirstObjectByType<FeetStandIn>();
        hint = Object.FindFirstObjectByType<HintDisplay>();
        Assert.IsNotNull(walk, "WalkControls");
        Assert.IsNotNull(feet, "the body stand-in");
        Assert.IsNotNull(hint, "the hint");
        eye = placement.Head;
        // The rig's tracking update would put the eye anchor back every frame: the test is the head tracking here.
        // (By name: the test assembly does not reference Oculus.VR.)
        Behaviour cameraRig = null;
        for (var t = eye; t != null && cameraRig == null; t = t.parent) cameraRig = t.GetComponent("OVRCameraRig") as Behaviour;
        Assert.IsNotNull(cameraRig, "test: the eye anchor is under the OVRCameraRig");
        cameraRig.enabled = false;
        eye.localPosition = new Vector3(0f, EyeHeight, 0f);
        eye.localRotation = Quaternion.identity;
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        grab.HandOverride = right => right ? (rightPresent, rightFrame) : (false, default);
        grab.InputOverride = right => right ? rightInput : default;
        walk.MoveOverride = () => move;
        walk.TurnOverride = () => Vector2.zero;
        move = Vector2.zero;
        rightPresent = false;
        rightFrame = default;
        rightInput = default;
        fired.Clear();
        completed.Clear();
        oneShots.Clear();
        timeline.CueFired += cue => fired.Add(cue);
        guided.Completed += a => completed.Add(a.cue);
        audio.OneShotStarted += (clip, time) => oneShots.Add((clip, time));
        if (director.Current != FilmDirector.Phase.Idle) director.GoIdle();
    }

    [TearDown]
    public void TearDown()
    {
        if (director != null)
        {
            director.Settings.interaction = savedInteraction;
            director.Settings.waitForever = savedWaitForever;
        }
        if (audio != null) audio.EarlyFallLine = null;
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    /// <summary>The real head at plank coordinates (s, d), eye height above the slab, looking along the plank.</summary>
    void PutHead(float s, float d)
    {
        eye.position = placement.PointAt(s, d) + Vector3.up * EyeHeight;
        eye.rotation = placement.StartSpot.rotation;
    }

    IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (director.Paused) director.ClearInterruptions(0f);
            yield return null;
        }
    }

    IEnumerator HeadAt(float s, float d, float seconds)
    {
        float t = 0f;
        while (t < seconds - 1e-4f)
        {
            PutHead(s, d);
            yield return Frames(1);
            t += Time.deltaTime;
        }
    }

    /// <summary>Runs the clock (the trainer ends every other wait) until the voice waits for this cue's action.</summary>
    IEnumerator ToTheHoldOf(string cue)
    {
        int frames = 0;
        while (true)
        {
            if (frames++ > 40000) Assert.Fail($"the voice never waited for `{cue}`; clock at {timeline.Time:0.00} s");
            PutHead(-0.6f, 0f);
            yield return Frames(1);
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == cue) yield break;
            Assert.IsTrue(director.TrainerEscape(), $"the trainer ends the wait for `{held.cue}`");
        }
    }

    bool AnySiteLoopPlaying()
    {
        foreach (var source in audio.GetComponentsInChildren<AudioSource>(true))
        {
            if (source.loop && source.isPlaying) return true;
        }
        return false;
    }

    [UnityTest]
    public IEnumerator EarlyFall_OffThePlankSide_BlackAtOnce_JumpsToBlackOnItsSample_ThenBedroomEndAndIdle()
    {
        yield return Load(1f);
        Assert.IsNotNull(narration, "the narration source");
        Assert.IsNotNull(narration.clip, "the narration clip");
        director.StartRun();
        Assert.IsTrue(director.VoiceWaits, "a VoiceWaits run");
        // The common case on a headset: the voice is waiting (here for `palm`, at 13.75 s), the narration parked there.
        yield return ToTheHoldOf("palm");
        Assert.IsTrue(timeline.Holding, "test: the voice waits");
        Assert.IsFalse(narration.isPlaying, "test: the narration is parked by the hold");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
        Assert.IsTrue(audio.SiteSound, "test: the site's sound is on");

        // Off the plank's side over the gap (s = 1.0, d = 0.6), for real.
        float inZone = 0f;
        int guard = 0;
        while (!director.EarlyFell)
        {
            if (guard++ > 400) Assert.Fail($"no early fall after {inZone:0.00} s off the side");
            PutHead(1.0f, 0.6f);
            yield return Frames(1);
            inZone += Time.deltaTime;
            if (!director.EarlyFell) Assert.Less(fader.FilmLevel, 1f - 1e-3f, $"not black before the dwell is over ({inZone:0.000} s)");
        }
        // Tolerance: one frame (the dwell is counted in frames; the black is in the frame it ends).
        Assert.That(inZone, Is.InRange(Dwell - 1e-3f, Dwell + Dt + 1e-3f), "test point 1: the early fall after 0.6 s off the side");
        Assert.AreEqual(1f, fader.FilmLevel, 1e-4f, "black at once (variant B's instant black)");
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current);
        Assert.IsTrue(timeline.Frozen, "the clock stands still in the black");
        float frozenAt = timeline.Time;
        Assert.AreEqual(frozenAt, director.EarlyFallTime, 1e-4f);
        Assert.AreEqual(13.75f, frozenAt, 0.02f, "test: the fall came in the hold for `palm`");
        Assert.AreEqual(ActionState.Cancelled, guided.Find("palm").State, "the action waited for closes without completing");
        Assert.IsFalse(completed.Contains("palm"), "no Completed for it");
        Assert.IsFalse(audio.SiteSound, "all of the site's sound stopped");
        Assert.IsFalse(AnySiteLoopPlaying(), "no bed or loop plays");
        Assert.IsTrue(oneShots.Exists(o => o.clip == audio.FallRush), "the fall rush plays");
        Assert.IsTrue(feet.Hidden, "the legs, the torso and the arms are hidden");
        Assert.IsFalse(hint.Shown, "no hint");
        Assert.IsFalse(walk.Active, "the sticks do nothing in the black");
        Assert.IsFalse(narration.isPlaying, "the narration is paused");
        Assert.AreEqual(0f, placement.Drop, 1e-6f, "no fall motion: no drop");

        // The black: 2 s, the narrator's slot empty (no line, no wait), then the jump.
        float black = 0f;
        double lastFrameAt = Time.realtimeSinceStartupAsDouble;
        guard = 0;
        while (timeline.Frozen)
        {
            if (guard++ > 400) Assert.Fail("the black never ended");
            lastFrameAt = Time.realtimeSinceStartupAsDouble;
            yield return Frames(1);
            black += Time.deltaTime;
            if (!timeline.Frozen) break;
            Assert.AreEqual(frozenAt, timeline.Time, 1e-6f, "frozen: the clock stands still");
            Assert.AreEqual(1f, fader.FilmLevel, 1e-4f, "black all along");
            Assert.AreEqual(0f, placement.Drop, 1e-6f, "no fall motion");
        }
        double realSinceLastFrame = Time.realtimeSinceStartupAsDouble - lastFrameAt;
        // Read in the frame of the jump, before anything else moves it.
        float narrationAt = narration.timeSamples / (float)narration.clip.frequency;
        Assert.That(black, Is.InRange(Black - 1e-3f, Black + Dt + 1e-3f), "2 s of black, then (no line) at once the jump");
        Assert.AreEqual(BlackCue, timeline.Time, 0.05f, "the clock jumped to `black`");
        // Tolerance: the real time of the frame the jump came in (the narration plays on from the sample in real time).
        Assert.That(narrationAt, Is.InRange(BlackCue - 0.005f, BlackCue + (float)realSinceLastFrame + 0.02f),
            $"the narration resumes on `black`'s sample ({narrationAt:0.000} s)");
        // The voice track at 109.3 s still has the tail of the last line before the cut (spoken span to 109.64 s): it stays
        // silent until that span ends, so no fragment of a skipped line is heard.
        Assert.AreEqual(0f, narration.volume, 1e-6f, "the voice track is silent at the jump");
        Assert.Greater(audio.EarlyFallMuteUntil, BlackCue + 0.2f, "test: the jump lands in a spoken span (the last line's tail)");
        Assert.AreEqual(0f, audio.NarrationLevelAt(audio.EarlyFallMuteUntil - 0.01f), 1e-6f, "silent until its end");
        Assert.AreEqual(1f, audio.NarrationLevelAt(audio.EarlyFallMuteUntil + 0.05f), 1e-6f, "then the voice track is heard again");
        Assert.IsFalse(feet.Hidden, "the body is back, unseen, in the black");
        int afterFall = fired.IndexOf("black");
        Assert.GreaterOrEqual(afterFall, 0, "`black` fired");
        Assert.AreEqual(fired.Count - 1, afterFall, "and it is the only cue since the fall");
        foreach (var skipped in new[] { "factory", "watch", "step_on", "voices", "one_more", "sway", "jolt", "kick", "cut" })
            Assert.IsFalse(fired.Contains(skipped), $"`{skipped}` was skipped");

        // `wake`: the bedroom placement, as after the normal fall.
        guard = 0;
        while (director.Current != FilmDirector.Phase.Bedroom)
        {
            if (guard++ > 20000) Assert.Fail($"no bedroom; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
        }
        Assert.AreEqual(WakeCue, timeline.Time, 0.1f, "the bedroom comes at `wake`");
        Assert.IsTrue(fired.Contains("wake"));
        Assert.IsTrue(narration.isPlaying, "the narration plays on (\"Hayatim, uyan\")");
        float narrationInBed = narration.timeSamples / (float)narration.clip.frequency;
        Assert.AreEqual(timeline.Time, narrationInBed, 0.1f, "on the film's clock");

        guard = 0;
        while (director.Current != FilmDirector.Phase.Ending)
        {
            if (guard++ > 40000) Assert.Fail($"no `end`; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
        }
        guard = 0;
        while (director.Current != FilmDirector.Phase.Idle)
        {
            if (guard++ > 40000) Assert.Fail("never back to Idle");
            yield return Frames(1);
        }
        Assert.IsFalse(fired.Contains("kick"), "test point 1: `kick` never fired");
        Assert.IsFalse(director.EarlyFell, "Idle: ready for the next trainee");
        Assert.IsFalse(timeline.Frozen);
    }

    [UnityTest]
    public IEnumerator NoEarlyFall_At05m_ShortLean_PastForwardOrBackward_OrByTheStick()
    {
        yield return Load(4f);
        timeline.Narration = null;
        director.StartRun();
        yield return ToTheHoldOf("step_on");
        Assert.GreaterOrEqual(timeline.Time, timeline.TimeOf("step_on"), "test: the plank is unlocked (forward limit 2.0)");

        // Test point 2: 0.5 m off the line (past the side wall at 0.45 m, short of 0.55 m) for 2 s: the wall shows, no fall.
        float wall = 0f;
        float t = 0f;
        while (t < 2f)
        {
            PutHead(0.6f, 0.5f);
            yield return Frames(1);
            t += Time.deltaTime;
            wall = Mathf.Max(wall, walk.Opacity(WallId.PlankRight));
        }
        Assert.IsFalse(director.EarlyFell, "0.5 m off the line for 2 s: no fall");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
        Assert.Greater(wall, 0.5f, "the side wall shows (past it)");
        // 0.6 m (past 0.55 m) for 0.5 s, then back; both sides.
        yield return HeadAt(0.6f, 0.6f, 0.5f);
        yield return HeadAt(0.6f, 0f, 1f);
        yield return HeadAt(0.6f, -0.6f, 0.5f);
        yield return HeadAt(0.6f, 0f, 1f);
        Assert.IsFalse(director.EarlyFell, "0.6 m for 0.5 s then back: no fall");
        // Test point 4: past the forward (2.0) and backward (-1.5) limits, centred: no fall.
        yield return HeadAt(2.6f, 0f, 2f);
        yield return HeadAt(4.0f, 0.3f, 2f);
        yield return HeadAt(-2.0f, 0f, 2f);
        Assert.IsFalse(director.EarlyFell, "past the forward or backward limit: no fall");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);

        // Test point 3: the stick pushing sideways, the real head still. On the plank (s = 0.6): it stops at the wall.
        PutHead(0.6f, 0f);
        yield return Frames(1);
        Vector3 still = eye.localPosition;
        move = new Vector2(1f, 0f);
        for (t = 0f; t < 4f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
        }
        Assert.AreEqual(0.45f, placement.HeadD, 0.01f, "test: the stick stopped at the plank's side wall");
        move = new Vector2(-1f, 0f);
        for (t = 0f; t < 6f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
        }
        Assert.AreEqual(-0.45f, placement.HeadD, 0.01f, "test: and at the other one");
        Assert.IsFalse(director.EarlyFell, "the stick on the plank: no fall");
        // At the slab's corner over the gap (s = 0.1, where the slab's 0.75 m limit holds): stick to the side.
        move = Vector2.zero;
        yield return Frames(2);
        Vector3 walkNow = placement.Walk;
        eye.position = placement.PointAt(0.1f, 0f) + Vector3.up * EyeHeight;
        yield return Frames(1);
        still = eye.localPosition;
        move = new Vector2(1f, 0f);
        for (t = 0f; t < 4f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
        }
        Assert.Greater(placement.HeadD, 0.7f, "test: the stick took the head to the slab's side (0.75 m) over the gap");
        Assert.Greater(placement.HeadS, 0.05f, "test: over the gap");
        Assert.AreNotEqual(walkNow, placement.Walk, "test: the stick did it");
        Assert.IsFalse(director.EarlyFell, "the stick at the slab's corner over the gap: no fall");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);

        // A hair past the narrowing beside the plank (s = 0.16, d = 0.75, really there), then the stick forward: it
        // stays where it is (until 2026-12-24 WalkLimits let it slide on along d = 0.75, through the air beside the plank,
        // into the zone's geometry). No fall either way.
        move = Vector2.zero;
        yield return Frames(2);
        eye.position = placement.PointAt(0.16f, 0.75f) + Vector3.up * EyeHeight;
        yield return Frames(1);
        still = eye.localPosition;
        move = new Vector2(0f, 1f);
        float deepest = 0f;
        for (t = 0f; t < 4f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
            if (FilmDirector.InEarlyFallZone(director.Settings, placement.HeadS, placement.HeadD)) deepest = Mathf.Max(deepest, placement.HeadS);
        }
        Assert.AreEqual(0f, deepest, $"the stick does not carry the head beside the plank into the zone (s {placement.HeadS:0.00}, d {placement.HeadD:0.00})");
        Assert.AreEqual(0.16f, placement.HeadS, 0.02f, "it stays where the real lean put it");
        Assert.AreEqual(0.75f, placement.HeadD, 0.02f, "test: still beside the plank");
        Assert.IsFalse(director.EarlyFell, "the stick at the slab's 0.75 m past the narrowing: no fall");
        // Holding still there afterwards (no stick, no real step): still none.
        move = Vector2.zero;
        for (t = 0f; t < 2f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
        }
        Assert.IsFalse(director.EarlyFell, "standing where the stick brought it: no fall");

        // The stick held diagonally forward and right from the slab for 6 s.
        yield return Frames(1);
        eye.position = placement.PointAt(-0.6f, 0f) + Vector3.up * EyeHeight;
        yield return Frames(1);
        still = eye.localPosition;
        move = new Vector2(0.7071f, 0.7071f);
        for (t = 0f; t < 6f; t += Time.deltaTime)
        {
            eye.localPosition = still;
            yield return Frames(1);
        }
        Assert.IsFalse(director.EarlyFell, "the stick diagonally forward-right from the slab: no fall");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
        move = Vector2.zero;
    }

    [UnityTest]
    public IEnumerator EarlyFall_HeldHarnessDrops_OpenActionCancelled_HintGoes_TheLinePlaysInTheBlackBeforeWake()
    {
        yield return Load(4f);
        timeline.Narration = null;
        var line = AudioClip.Create("EarlyFallLineStandIn", 48000, 1, 48000, false);
        audio.EarlyFallLine = line;
        director.StartRun();
        yield return ToTheHoldOf("harness");
        // Take the harness (index trigger, palm on it), then let the hint come (6 s into the wait).
        rightPresent = true;
        rightFrame = PalmDownAt(grab.Centre);
        yield return Frames(1);
        rightInput = new HarnessGrab.GrabInput(false, true);
        yield return Frames(1);
        Assert.IsTrue(grab.Held, "test: the harness is in the hand");
        rightFrame = PalmDownAt(eye.position + new Vector3(0.15f, -0.5f, 0.2f));
        // Harness v3 round 2 (supervisor, 2026-12-17): the hint stays hidden while the harness is in the hand (the
        // trainee is doing it); past the hint's 6 s it still has not shown.
        int guard = 0;
        while (timeline.HeldFor < 6.5f)
        {
            if (guard++ > 2000) Assert.Fail("the voice never waited 6.5 s");
            PutHead(-0.6f, 0f);
            yield return Frames(1);
        }
        Assert.IsFalse(hint.Shown, "the harness in the hand: no hint over it");
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State, "test: `harness` open, the voice waiting");

        // Off the side over the gap, harness in hand.
        guard = 0;
        while (!director.EarlyFell)
        {
            if (guard++ > 400) Assert.Fail("no early fall");
            PutHead(1.0f, 0.6f);
            yield return Frames(1);
        }
        Assert.IsFalse(grab.Held, "the harness slips from the hand");
        Assert.IsFalse(grab.Allowed, "and cannot be taken any more");
        Assert.AreEqual(ActionState.Cancelled, guided.Find("harness").State, "the open action closes without completing");
        Assert.IsFalse(completed.Contains("harness"), "no Completed for it");
        Assert.IsFalse(hint.Shown, "no hint after the fall either");
        Assert.IsNull(guided.HeldAction, "nothing is waited for");

        // The black: 2 s, then the line (1 s), then the jump to `black`, then `wake`.
        float sinceFall = 0f;
        float lineAt = float.NaN, jumpAt = float.NaN, wakeAt = float.NaN;
        guard = 0;
        while (director.Current != FilmDirector.Phase.Bedroom)
        {
            if (guard++ > 4000) Assert.Fail($"no bedroom; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
            sinceFall += Time.deltaTime;
            if (float.IsNaN(lineAt) && audio.EarlyFallSource != null && audio.EarlyFallSource.clip == line && !float.IsNaN(director.EarlyFallLineAt)) lineAt = sinceFall;
            if (float.IsNaN(jumpAt) && !timeline.Frozen) jumpAt = sinceFall;
            if (float.IsNaN(lineAt)) Assert.IsTrue(timeline.Frozen, "the line comes before the jump");
        }
        wakeAt = sinceFall;
        Assert.IsNotNull(audio.EarlyFallSource, "the line had its source");
        Assert.That(lineAt, Is.InRange(Black - 1e-3f, Black + Dt * 4f + 1e-3f), "the line plays after the 2 s of black");
        Assert.AreEqual(Black, director.EarlyFallLineAt, Dt * 4f + 1e-3f, "asked for 2 s after the fall");
        // Tolerance: a frame of game time each side (4x: about 56 ms of game time per frame).
        Assert.AreEqual(Black + line.length, jumpAt, 2f * Dt * 4f + 1e-3f, "the jump waits for the line's end");
        Assert.AreEqual(Black + line.length + (WakeCue - BlackCue), wakeAt, 3f * Dt * 4f + 1e-3f, "then `wake`, 4.3 s on");
        Assert.IsFalse(fired.Contains("kick"), "`kick` never fired");
        Assert.IsFalse(fired.Contains("must_cross"), "nor anything between the fall and `black`");
        rightInput = default;
    }

    [UnityTest]
    public IEnumerator FixedFilm_NoEarlyFall_WhateverTheHeadDoes()
    {
        yield return Load(4f);
        timeline.Narration = null;
        director.Settings.interaction = InteractionModel.FixedFilm;
        director.StartRun();
        Assert.IsFalse(director.VoiceWaits, "test: the fixed film");
        yield return HeadAt(-0.6f, 0f, 1f);
        yield return HeadAt(1.0f, 0.6f, 3f);
        yield return HeadAt(0.5f, -1.2f, 3f);
        yield return HeadAt(0.1f, 1.0f, 3f);
        Assert.IsFalse(director.EarlyFell, "FixedFilm: no early fall");
        Assert.IsFalse(timeline.Frozen);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the film runs on");
        Assert.AreEqual(0f, director.EarlyFallDwell, 1e-6f, "nothing counted");
    }

    static HandFrame PalmDownAt(Vector3 palm)
    {
        Vector3 wrist = palm - new Vector3(0f, -0.015f, 0.04675f);
        return HandFrame.From(wrist, wrist + new Vector3(-0.035f, 0f, 0.09f), wrist + new Vector3(0.035f, 0f, 0.08f), true);
    }

    // Review 2026-12-24.
    [UnityTest]
    public IEnumerator HeadsetPutBackOnBesideTheLine_NoEarlyFall_UntilTheHeadHasBeenBackAndStepsOff()
    {
        yield return Load(4f);
        timeline.Narration = null;
        director.StartRun();
        yield return ToTheHoldOf("step_on");
        yield return HeadAt(0.6f, 0f, 0.5f);
        director.HeadsetRemoved();
        PutHead(0.6f, 0.9f);
        yield return null;
        director.HeadsetPutOn(10f);
        yield return HeadAt(0.6f, 0.9f, 2f);
        Assert.IsFalse(director.EarlyFell, "it never stepped off: the headset was put on there");
        yield return HeadAt(0.6f, 0f, 0.5f);
        yield return HeadAt(0.6f, 0.9f, 1f);
        Assert.IsTrue(director.EarlyFell, "back on the line and then a real step off: the fall");
    }
}
