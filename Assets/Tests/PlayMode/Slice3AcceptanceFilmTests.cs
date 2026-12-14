// Play mode acceptance checks of slice 3, W4 (docs/INTERACTION_PLAN.md, "Build contract, slice 3", "W4: early fall",
// its build note and "Tests (W4)"), written from the contract's text by a separate agent that did not write the code and
// did not read the build agents' tests. The early fall lives in FilmDirector's own frame loop, so these run in play mode
// on the stand-in film of GuidedFilmTests and Slice2FilmTests: the head is a transform the test moves in the world (real
// walking), the left stick is WalkControls' override, the hands are untracked. The dwell is timed at 72 fps and game
// time scale 1 (one frame is 1/72 s, so "within one frame after the dwell" can be told); the rest of a run goes at 4x.
// The plank frame: the start spot 0.6 m before the slab edge at the origin, facing +z, so s = z and d = x. Expected
// values are the contract's numbers written out here, never read back from the settings or the code under test.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class Slice3AcceptanceFilmTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    // W4 (user feedback 2026-12-23: the early fall past 0.55 m, the plank's side walls at 0.45 m; were 0.45 and 0.35)
    const float EarlyFallSide = 0.55f, EarlyFallDwell = 0.6f, EarlyFallBlack = 2f;
    const float PlankWall = 0.45f;
    /// <summary>Film seconds from the `black` cue to `wake` on the cue table (109.3 s to 113.6 s).</summary>
    const float BlackToWake = 113.6f - 109.3f;
    /// <summary>Over the gap and past s = 0.25, where the threshold is the plain 0.55 m (build note).</summary>
    const float OverTheGap = 0.6f;

    static readonly string[] SkippedAfterAnEarlyFall = { "slippery", "voices", "one_more", "cant_stop", "sway", "jolt", "kick", "cut" };

    GameObject root;
    Transform rig, head, startSpot, bedSpot, factoryTarget, farSideTarget, plankTarget, plankStart;
    PrototypeSettings settings;
    CueTable table;
    RigPlacement placement;
    CueTimeline timeline;
    PlankMotion plank;
    ViewFader fader;
    SoundCues sounds;
    GuidedActions guided;
    HintDisplay hint;
    WalkControls walk;
    FilmDirector director;
    FilmAudio filmAudio;
    FeetStandIn feet;
    readonly List<Object> clips = new List<Object>();

    Vector2 move;
    AudioClip earlyFallLine;
    readonly List<(string cue, float game, float film)> fired = new List<(string, float, float)>();
    readonly List<(string cue, float game)> completed = new List<(string, float)>();
    readonly List<string> cancelled = new List<string>();
    readonly List<(AudioClip clip, float game)> oneShots = new List<(AudioClip, float)>();

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = 1f;
        // The defaults: VoiceWaits (walk mode), waitForever.
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        table = CueTable.CreateDefault();
        move = Vector2.zero;
        fired.Clear();
        completed.Clear();
        cancelled.Clear();
        oneShots.Clear();

        root = new GameObject("TestRoot");
        startSpot = Spot("StartSpot", new Vector3(0f, 0f, -settings.startToEdge));
        plankStart = Spot("PlankStart", Vector3.zero);
        bedSpot = Spot("BedSpot", new Vector3(0.4f, 0.55f, -601.75f));
        rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        Vector3 eyes = new Vector3(0f, EyeHeight, -0.6f);
        factoryTarget = Spot("FactoryTarget", eyes + Quaternion.Euler(-10f, -110f, 0f) * Vector3.forward * 100f);
        farSideTarget = Spot("FarSideTarget", eyes + Quaternion.Euler(10f, 110f, 0f) * Vector3.forward * 7f);
        plankTarget = Spot("PlankTarget", new Vector3(0f, 0f, 0.4f));

        var systems = new GameObject("Systems");
        systems.SetActive(false);
        systems.transform.SetParent(root.transform);

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plankObject.name = "Plank";
        plankObject.transform.SetParent(systems.transform);
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, -0.015f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;

        placement = systems.AddComponent<RigPlacement>();
        Set(placement, "settings", settings);
        Set(placement, "rig", rig);
        Set(placement, "startSpot", startSpot);
        Set(placement, "head", head);

        timeline = systems.AddComponent<CueTimeline>();
        timeline.Table = table;
        fader = systems.AddComponent<ViewFader>();
        sounds = systems.AddComponent<SoundCues>();
        var bedroom = systems.AddComponent<BedroomEffects>();
        var seagull = new GameObject("Seagull").AddComponent<Seagull>();
        seagull.transform.SetParent(systems.transform);
        seagull.transform.position = new Vector3(-1.5f, 0f, -0.16f);

        feet = new GameObject("FeetStandIn").AddComponent<FeetStandIn>();
        feet.transform.SetParent(systems.transform);
        var bootLeft = new GameObject("BootLeft").transform;
        bootLeft.SetParent(feet.transform, false);
        bootLeft.localPosition = new Vector3(-0.11f, 0f, 0.02f);
        new GameObject("BootRight").transform.SetParent(feet.transform, false);
        Set(feet, "head", head);
        Set(feet, "rig", rig);
        Set(feet, "plank", plankObject.transform);
        Set(feet, "placement", placement);

        guided = systems.AddComponent<GuidedActions>();
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factoryTarget;
        guided.FarSideTarget = farSideTarget;
        guided.PlankTarget = plankTarget;
        guided.RightHandOverride = () => (false, default(HandFrame));
        guided.LeftHandOverride = () => (false, default(HandFrame));
        guided.Completed += a => completed.Add((a.cue, Time.time));
        guided.Cancelled += a => cancelled.Add(a.cue);

        hint = systems.AddComponent<HintDisplay>();
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
        hint.PlankStart = plankStart;
        hint.PlankAxis = startSpot;

        director = systems.AddComponent<FilmDirector>();
        Set(director, "settings", settings);
        Set(director, "timeline", timeline);
        Set(director, "placement", placement);
        Set(director, "head", head);
        Set(director, "fader", fader);
        Set(director, "plank", plank);
        Set(director, "bedSpot", bedSpot);
        Set(director, "feet", feet);
        Set(director, "sounds", sounds);
        Set(director, "bedroom", bedroom);
        Set(director, "seagull", seagull);
        director.Actions = guided;
        director.UserPresent = () => true;

        walk = systems.AddComponent<WalkControls>();
        walk.Settings = settings;
        walk.Director = director;
        walk.Placement = placement;
        walk.MoveOverride = () => move;
        walk.TurnOverride = () => Vector2.zero;

        // The film's sound on short silent stand-in clips, as in GuidedFilmTests.
        var audioObject = new GameObject("FilmAudio");
        audioObject.transform.SetParent(systems.transform);
        filmAudio = audioObject.AddComponent<FilmAudio>();
        Set(filmAudio, "settings", settings);
        Set(filmAudio, "timeline", timeline);
        Set(filmAudio, "sounds", sounds);
        Set(filmAudio, "head", head);
        Set(filmAudio, "feet", feet.transform);
        Set(filmAudio, "bedSpot", bedSpot);
        Set(filmAudio, "seagull", seagull);
        foreach (var field in new[] { "rainLight", "rainHeavy", "windBed", "trafficBelow", "bedroomRain", "roomTone", "rainOnPlank",
            "thunderDistant", "thunderClose", "gustAtNape", "fallRush", "heartbeat", "gritRoll", "carHorn", "gullCall", "gullFlyOff",
            "gullWings", "slippers", "doorAjar" })
            Set(filmAudio, field, Clip(field, 1f));
        Set(filmAudio, "plankStress", Clips("stress", 8));
        Set(filmAudio, "plankCreaks", Clips("creak", 3));
        Set(filmAudio, "bootSqueaks", Clips("squeak", 4));
        Set(filmAudio, "gusts", Clips("gust", 4));
        Set(filmAudio, "carPasses", Clips("car", 3));
        Set(filmAudio, "gritHits", Clips("grit", 3));
        Set(filmAudio, "voices", new[]
        {
            new FilmAudio.VoiceLine { clip = Clip("A1", 1.5f), start = 82.3f, where = FilmAudio.Placement.Behind },
            new FilmAudio.VoiceLine { clip = Clip("B1", 0.9f), start = 86.28f, where = FilmAudio.Placement.CloseInFront },
            new FilmAudio.VoiceLine { clip = Clip("W", 5.5f), start = 112.26f, where = FilmAudio.Placement.LeftOfBed },
        });
        Set(filmAudio, "muteWindows", new[] { new Vector2(82.3f, 84.2f), new Vector2(85.95f, 97.3f), new Vector2(112.26f, 118.04f) });
        filmAudio.OneShotStarted += (clip, volume) => oneShots.Add((clip, Time.time));
        director.Audio = filmAudio;

        timeline.CueFired += cue => fired.Add((cue, Time.time, timeline.Time));
        // Test 6: the narrator's clip assigned as the scene would carry it, before the film's Awake.
        earlyFallLine = null;
        if (TestContext.CurrentContext.Test.Name.StartsWith("W4_6"))
        {
            earlyFallLine = Clip("EarlyFallLine", 1.5f);
            filmAudio.EarlyFallLine = earlyFallLine;
        }
        systems.SetActive(true);
        yield return null;
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Object.Destroy(root);
        Object.Destroy(settings);
        Object.Destroy(table);
        foreach (var clip in clips) Object.Destroy(clip);
        clips.Clear();
    }

    // ---- The stand-in film ----

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    Transform Spot(string name, Vector3 at)
    {
        var spot = new GameObject(name).transform;
        spot.SetParent(root.transform);
        spot.position = at;
        return spot;
    }

    AudioClip Clip(string name, float seconds)
    {
        var clip = AudioClip.Create(name, Mathf.CeilToInt(seconds * 8000), 1, 8000, false);
        clips.Add(clip);
        return clip;
    }

    AudioClip[] Clips(string prefix, int count)
    {
        var list = new AudioClip[count];
        for (int i = 0; i < count; i++) list[i] = Clip($"{prefix}{i + 1:00}", 1f);
        return list;
    }

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    float S => head.position.z;
    float D => head.position.x;

    /// <summary>Real walking: the head at (s, d), eye height above the slab, looking along the plank.</summary>
    void PutHead(float s, float d)
    {
        head.position = new Vector3(d, EyeHeight, s);
        head.rotation = Quaternion.identity;
    }

    bool Black => fader.FilmLevel >= 0.99f;

    /// <summary>Nothing of an early fall: the run goes on, not black, no early fall recorded.</summary>
    void AssertNoFall(string what)
    {
        Assert.IsFalse(director.EarlyFell, $"{what}: no early fall (s {S:0.00}, d {D:0.00}, clock {timeline.Time:0.00} s)");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, $"{what}: the run goes on");
        Assert.IsFalse(Black, $"{what}: the view is not black (level {fader.FilmLevel:0.00})");
    }

    void StartRun()
    {
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(director.WalkMode, "VoiceWaits is walk mode");
        PutHead(-0.6f, 0f);
    }

    IEnumerator Frames(float seconds, System.Action each = null)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++)
        {
            yield return null;
            each?.Invoke();
        }
    }

    /// <summary>Real walking from where the head is to (s, d) at a steady speed; checks no fall every frame when asked.</summary>
    IEnumerator WalkHead(float s, float d, float speed, string noFall = null)
    {
        Vector2 from = new Vector2(S, D), to = new Vector2(s, d);
        int frames = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / (speed * Dt)));
        for (int i = 1; i <= frames; i++)
        {
            Vector2 at = Vector2.Lerp(from, to, i / (float)frames);
            PutHead(at.x, at.y);
            yield return null;
            if (noFall != null) AssertNoFall($"{noFall} (walking to s {s:0.00}, d {d:0.00})");
        }
    }

    /// <summary>The clock moved on to the given film time; every wait on the way is ended by the trainer.</summary>
    IEnumerator ClockTo(float filmTime)
    {
        int guard = 0;
        while (timeline.Time < filmTime - 1e-4f)
        {
            if (guard++ > 100) Assert.Fail($"the clock never reached {filmTime:0.00} s: it stands at {timeline.Time:0.00} s");
            timeline.AdvanceTo(filmTime);
            if (timeline.Holding) Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait at {timeline.Time:0.00} s");
            yield return null;
        }
    }

    /// <summary>
    /// The head steps sideways off the plank over the gap at 0.5 m/s until the view goes black; returns through the
    /// callback the number of frames from the first frame past 0.55 m to the black (-1: never black).
    /// </summary>
    IEnumerator StepOffUntilBlack(System.Action<int, float> done)
    {
        float d = D;
        int inZone = -1, blackAt = -1;
        float blackGame = float.NaN;
        int guard = 0;
        while (guard++ < 400)
        {
            d = Mathf.Min(EarlyFallSide + 0.1f, d + 0.5f * Dt);
            PutHead(OverTheGap, d);
            if (inZone < 0 && d > EarlyFallSide) inZone = 0;
            yield return null;
            if (inZone >= 0) inZone++;
            if (Black)
            {
                blackAt = inZone;
                blackGame = Time.time;
                break;
            }
            if (inZone > Mathf.RoundToInt(EarlyFallDwell / Dt) + 30) break;
        }
        done(blackAt, blackGame);
    }

    // ---- Test 1: the early fall ----

    [UnityTest]
    public IEnumerator W4_1_HeadOffTheSideOverTheGapPast0point55mFor0point6s_BlackWithinAFrame_ThenWakeAndEnd_NoKick_NoFallMotion()
    {
        StartRun();
        // The voice waits for `palm` (nobody acts) until its hint shows, at 4x.
        Time.timeScale = 4f;
        int guard = 0;
        while (!(timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue == "palm" && hint.Shown))
        {
            if (guard++ > 4000) Assert.Fail($"the voice never waited for `palm` with its hint (clock {timeline.Time:0.00} s)");
            yield return null;
        }
        Time.timeScale = 1f;
        // Real walking out along the rest line, past the forward limit (walls only), onto the plank over the gap.
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank");
        yield return Frames(0.5f, () => AssertNoFall("centred over the gap"));
        Assert.AreEqual(ActionState.Open, Get("palm").State, "test: `palm` is open");
        Assert.IsTrue(hint.Shown, "test: its hint shows");
        float triggerFilm = timeline.Time, triggerGame = Time.time;
        int firedBefore = fired.Count, completedBefore = completed.Count;

        int blackAt = -1;
        float blackGame = float.NaN;
        yield return StepOffUntilBlack((n, g) => { blackAt = n; blackGame = g; });
        Assert.Greater(blackAt, 0, "W4: past 0.55 m over the gap long enough: the view goes black");
        float dwell = blackAt * Dt;
        Assert.GreaterOrEqual(dwell, EarlyFallDwell - Dt - 1e-4f, $"W4: black after {dwell:0.000} s past 0.55 m: not before the 0.6 s dwell");
        Assert.LessOrEqual(dwell, EarlyFallDwell + 2f * Dt + 1e-4f, $"W4 test 1: black {dwell:0.000} s after the head passed 0.55 m: within one frame after the 0.6 s dwell");
        Assert.IsTrue(director.EarlyFell, "the run ended in an early fall");
        Assert.IsFalse(hint.Shown, "W4: the hint hides");
        Assert.AreNotEqual(ActionState.Open, Get("palm").State, "W4: the open action is closed");
        Assert.AreNotEqual(ActionState.Done, Get("palm").State, "W4: closed without completing (not Done)");
        Assert.AreNotEqual(ActionState.Assisted, Get("palm").State, "W4: closed without completing (not Assisted)");
        Assert.AreEqual(ActionState.Cancelled, Get("palm").State, "build note: closed actions get the state Cancelled");
        Assert.AreEqual(completedBefore, completed.Count, "W4: no Completed raised for the closed action");

        // The rest of the run at 4x, the head still where it fell from.
        Time.timeScale = 4f;
        var phases = new HashSet<FilmDirector.Phase>();
        float maxDrop = 0f;
        bool fallMotion = false;
        bool blackUntilWake = true;
        bool wakeSeen = false;
        guard = 0;
        while (director.Current != FilmDirector.Phase.Idle)
        {
            if (guard++ > 2000) Assert.Fail($"the run never came back to Idle: {director.Current}, clock {timeline.Time:0.00} s");
            yield return null;
            phases.Add(director.Current);
            maxDrop = Mathf.Max(maxDrop, placement.Drop);
            if (placement.CurrentMotion == RigPlacement.Motion.Fall) fallMotion = true;
            if (!wakeSeen) wakeSeen = fired.Skip(firedBefore).Any(f => f.cue == "wake");
            if (!wakeSeen && !Black) blackUntilWake = false;
        }
        var after = fired.Skip(firedBefore).ToList();
        string firedText = string.Join(", ", after.Select(f => $"{f.cue}@{f.film:0.0}"));
        Assert.IsFalse(after.Any(f => f.cue == "kick"), $"W4 test 1: no `kick` cue fired ({firedText})");
        foreach (string cue in SkippedAfterAnEarlyFall)
            Assert.IsFalse(after.Any(f => f.cue == cue), $"W4: `{cue}` is skipped after the early fall ({firedText})");
        foreach (var f in after)
            Assert.GreaterOrEqual(Cue(f.cue), Cue("black") - 1e-3f, $"W4: every cue between the trigger and `black` is skipped, but `{f.cue}` fired ({firedText})");
        Assert.IsTrue(after.Any(f => f.cue == "wake"), $"W4: then `wake` ({firedText})");
        Assert.IsTrue(after.Any(f => f.cue == "end"), $"W4: and `end` ({firedText})");
        int wakeIndex = after.FindIndex(f => f.cue == "wake"), endIndex = after.FindIndex(f => f.cue == "end");
        Assert.Less(wakeIndex, endIndex, "`wake` before `end`");
        Assert.IsTrue(phases.Contains(FilmDirector.Phase.Bedroom), "W4: the bedroom");
        Assert.IsFalse(phases.Contains(FilmDirector.Phase.Falling), "W4 test 1: no fall motion (never Falling)");
        Assert.IsFalse(fallMotion, "W4 test 1: no fall motion of the rig");
        Assert.Less(maxDrop, 1e-4f, $"W4 test 1: no drop of the view ({maxDrop:0.000} m)");
        Assert.IsTrue(blackUntilWake, "black from the early fall until `wake`");
        // 2 s of black, no line (empty slot: no wait), then the clock jumps to `black` and runs to `wake`.
        float wakeAfter = after[wakeIndex].game - blackGame;
        Assert.AreEqual(EarlyFallBlack + BlackToWake, wakeAfter, 0.3f, $"W4: `wake` {wakeAfter:0.00} s after the black (2 s of black, no line, then `black` to `wake`)");
        Assert.Greater(triggerGame, 0f);
        Assert.Less(triggerFilm, Cue("kick"), "test: before `kick`");
    }

    // ---- Test 2: under the threshold, or not long enough ----

    [UnityTest]
    public IEnumerator W4_2_0point5mOffTheLineFor2s_NoFall_TheWallShows()
    {
        StartRun();
        // On the plank as the film means it: past `step_on`, where the plank's side walls at 0.45 m stand (B2, B3).
        yield return ClockTo(Cue("step_on") + 0.1f);
        yield return Frames(2f);
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank");
        yield return WalkHead(OverTheGap, 0.5f, 0.5f, "stepping to 0.5 m");
        float opacity = 0f;
        yield return Frames(2f, () =>
        {
            PutHead(OverTheGap, 0.5f);
            AssertNoFall("W4 test 2: 0.5 m off the rest line");
            opacity = Mathf.Max(opacity, walk.Opacity(WallId.PlankRight));
        });
        Assert.Greater(opacity, 0.3f, "W4 test 2: the side wall at 0.45 m shows (the warning)");
        Assert.Greater(D, PlankWall, "test: past the wall");
    }

    [UnityTest]
    // Was [Category("Slice3Gap")]: fixed by the supervisor 2026-12-16 (WalkLimits.plankSidesTo: the plank side walls
    // stand along the whole gap whatever the forward limit, so they warn before the early fall also before step_on).
    public IEnumerator W4_2_BeforeStepOn_0point5mOffTheLineOverTheGap_TheSideWallShowsAsTheWarning()
    {
        // Contract, W4: the early fall comes "only in VoiceWaits, only before kick" (no cue condition: W4 test 1 shows it
        // armed during the `palm` wait) and "The walls keep showing at 0.35 m as the warning before it". B2: sideways
        // "<= 0.35 once s > 0.15" (no cue condition). Measured (2026-12-16): a head walked really onto the plank before
        // `step_on` (s = 0.6) and held at d = 0.4 for 2 s: the plank's side wall stays at opacity 0.0, so the early fall
        // at 0.45 m comes with no side warning there (the front wall at s = 0.1, which the head has passed, is the only
        // wall). DESIGN 11.5's table puts the 0.35 m side limit in the `step_on` row, so this may be an ambiguity of
        // the contract rather than a gap of the build. (2026-12-23: the side walls at 0.45 m, the early fall at 0.55 m.)
        StartRun();
        yield return Frames(2f);
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank before `step_on`");
        yield return WalkHead(OverTheGap, 0.5f, 0.5f, "stepping to 0.5 m before `step_on`");
        Assert.Less(timeline.Time, Cue("step_on"), "test: before `step_on`");
        Assert.IsTrue(director.EarlyFallArmed, "test: the early fall is armed here");
        float opacity = 0f;
        yield return Frames(2f, () =>
        {
            PutHead(OverTheGap, 0.5f);
            AssertNoFall("0.5 m off the rest line before `step_on`");
            opacity = Mathf.Max(opacity, walk.Opacity(WallId.PlankRight));
        });
        Assert.Greater(opacity, 0.3f, $"W4: the side wall at 0.45 m shows as the warning before the early fall (opacity {opacity:0.00})");
    }

    [UnityTest]
    public IEnumerator W4_2_0point6mFor0point5sThenBack_NoFall_TwiceOver()
    {
        StartRun();
        yield return Frames(2f);
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank");
        yield return WalkHead(OverTheGap, 0.4f, 0.5f, "stepping to 0.4 m");
        for (int round = 0; round < 2; round++)
        {
            int past = 0;
            // Out to 0.6 m in three frames, held, back to 0.4 m in three frames: past 0.55 m for at most 0.53 s.
            var path = new List<float>();
            for (int i = 1; i <= 3; i++) path.Add(Mathf.Lerp(0.4f, 0.6f, i / 3f));
            for (int i = 0; i < Mathf.RoundToInt(0.5f / Dt) - 2; i++) path.Add(0.6f);
            for (int i = 1; i <= 3; i++) path.Add(Mathf.Lerp(0.6f, 0.4f, i / 3f));
            foreach (float d in path)
            {
                PutHead(OverTheGap, d);
                if (d > EarlyFallSide) past++;
                yield return null;
                AssertNoFall($"W4 test 2: round {round + 1}, d {d:0.00}");
            }
            Assert.LessOrEqual(past * Dt, 0.55f, "test: past 0.55 m for about 0.5 s");
            Assert.GreaterOrEqual(past * Dt, 0.45f, "test: past 0.55 m for about 0.5 s");
            yield return Frames(1f, () => AssertNoFall($"W4 test 2: back at 0.4 m after round {round + 1}"));
        }
    }

    // ---- Test 3: the stick ----

    // Where the stick took the head at the slab's corner: the widest d, and the furthest s while |d| > 0.6.
    float cornerMostD, cornerMostS;

    IEnumerator Stick(Vector2 value, float seconds, string what)
    {
        move = value;
        yield return Frames(seconds, () =>
        {
            AssertNoFall($"W4 test 3: {what} (stick {value})");
            cornerMostD = Mathf.Max(cornerMostD, Mathf.Abs(D));
            if (Mathf.Abs(D) > 0.6f) cornerMostS = Mathf.Max(cornerMostS, S);
        });
    }

    [UnityTest]
    public IEnumerator W4_3_StickInputPushingSideways_CanNeverTriggerIt()
    {
        StartRun();
        // Past `step_on`: the forward limit is 2.0, the plank's sides 0.45 m (were 1.0 and 0.35 until 2026-12-23).
        yield return ClockTo(Cue("step_on") + 0.1f);
        yield return Frames(1.5f);
        float most = 0f;
        System.Action track = () => most = Mathf.Max(most, Mathf.Abs(D));

        // On the plank over the gap, the stick hard to each side.
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank");
        move = new Vector2(1f, 0f);
        yield return Frames(3f, () => { track(); AssertNoFall("W4 test 3: stick right on the plank"); });
        move = new Vector2(-1f, 0f);
        yield return Frames(4f, () => { track(); AssertNoFall("W4 test 3: stick left on the plank"); });
        move = new Vector2(1f, 1f);
        yield return Frames(3f, () => { track(); AssertNoFall("W4 test 3: stick forward right on the plank"); });
        move = Vector2.zero;
        yield return Frames(1f, () => AssertNoFall("W4 test 3: stick let go on the plank"));

        // The slab's corner over the gap (build note): really back to s = 0.1 on the line, the stick out to the slab's
        // 0.75 m, then forward past s = 0.15 along it, let go there, then forward and out again.
        yield return WalkHead(0.1f, 0f, 1f, "walking back to the slab's edge");
        cornerMostD = 0f;
        cornerMostS = float.NegativeInfinity;
        yield return Stick(new Vector2(1f, 0f), 3f, "right at the slab's edge");
        track();
        Assert.AreEqual(0.75f, D, 0.01f, "test: at the slab's edge the stick reaches the slab's 0.75 m");
        yield return Stick(new Vector2(0f, 1f), 3f, "forward along the slab's side");
        yield return Stick(Vector2.zero, 2f, "let go at the corner");
        yield return Stick(new Vector2(1f, 1f), 2f, "forward right from the corner");
        yield return Stick(new Vector2(0f, 1f), 2f, "forward from the corner");
        yield return Stick(Vector2.zero, 2f, "let go");
        yield return Stick(new Vector2(-1f, 1f), 2f, "forward left");
        yield return Stick(new Vector2(-1f, 0f), 3f, "left");
        yield return Stick(Vector2.zero, 1.5f, "let go");
        Assert.Greater(most, PlankWall - 0.01f, $"test: the stick took the head out to the side ({most:0.00} m at most)");
        Assert.Greater(cornerMostD, 0.7f, $"test: at the corner the stick took the head out to {cornerMostD:0.00} m");
        TestContext.WriteLine($"[Slice3Acceptance] W4 test 3: at the corner the stick reached d {cornerMostD:0.00} m and, beyond d 0.6, s {cornerMostS:0.00}");
        Assert.Greater(cornerMostS, 0.05f, $"test: the stick carried the head over the gap beside the plank (s {cornerMostS:0.00} at |d| > 0.6)");
    }

    // ---- Test 4: forward and backward limits ----

    [UnityTest]
    public IEnumerator W4_4_PastTheForwardOrBackwardLimit_NoFall()
    {
        StartRun();
        yield return Frames(2f);
        // Before `step_on` the forward limit is s = 0.1: real walking on along the rest line to s = 1.0 and 2.5.
        yield return WalkHead(1f, 0f, 1f, "W4 test 4: past the forward limit");
        yield return Frames(2f, () => AssertNoFall("W4 test 4: 0.9 m past the forward limit, centred"));
        yield return WalkHead(2.5f, 0f, 1f, "W4 test 4: far past the forward limit");
        yield return Frames(1f, () => AssertNoFall("W4 test 4: 2.4 m past the forward limit, centred"));
        // Backward limit s = -1.5: real walking back to s = -2.2.
        yield return WalkHead(-2.2f, 0f, 1f, "W4 test 4: walking back");
        yield return Frames(2f, () => AssertNoFall("W4 test 4: 0.7 m past the backward limit"));
        // Beside the slab, not over the gap (s under 0.05): past the slab's side limit, no fall either.
        yield return WalkHead(-1f, 1f, 1f, "W4: beside the slab");
        yield return Frames(1.5f, () => AssertNoFall("W4: past the slab's side limit, not over the gap"));
        yield return WalkHead(0.03f, 0.95f, 1f, "W4: to the slab's edge, beside it");
        yield return Frames(1.5f, () => AssertNoFall("W4: s = 0.03, d = 0.95: not over the gap (0.05 < s)"));
    }

    // ---- Test 5: FixedFilm ----

    [UnityTest]
    public IEnumerator W4_5_FixedFilm_NoEarlyFallWhateverTheHeadDoes()
    {
        settings.interaction = InteractionModel.FixedFilm;
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the fixed film runs");
        Assert.IsFalse(director.WalkMode, "test: FixedFilm");
        PutHead(-0.6f, 0f);
        yield return Frames(1.5f);
        float before = timeline.Time;
        foreach (var (s, d) in new[] { (0.6f, 0f), (0.6f, 0.7f), (1.5f, -0.8f), (3f, 1.2f) })
        {
            yield return WalkHead(s, d, 1f);
            yield return Frames(1.5f, () =>
            {
                Assert.IsFalse(director.EarlyFell, $"W4 test 5: FixedFilm, head at s {S:0.00}, d {D:0.00}: no early fall");
                Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "W4 test 5: the fixed film runs on");
            });
        }
        Assert.Greater(timeline.Time, before + 5f, "the clock ran on (never frozen or jumped back)");
        Assert.Less(timeline.Time, Cue("kick"), "and never jumped ahead");
        Assert.IsFalse(fired.Any(f => f.cue == "black" || f.cue == "wake"), "no jump to `black` or `wake`");
    }

    // ---- Test 6: the narrator's line in the black ----

    [UnityTest]
    public IEnumerator W4_6_WithEarlyFallLineSetToAClip_ItPlaysInTheBlackBeforeWake()
    {
        var line = earlyFallLine;
        Assert.IsNotNull(line, "test: the clip was assigned in the set-up");
        Assert.AreSame(line, filmAudio.EarlyFallLine, "test: FilmAudio carries the clip");
        StartRun();
        yield return Frames(2f);
        yield return WalkHead(OverTheGap, 0f, 1f, "walking out along the plank");
        int firedBefore = fired.Count;
        int blackAt = -1;
        float blackGame = float.NaN;
        yield return StepOffUntilBlack((n, g) => { blackAt = n; blackGame = g; });
        Assert.Greater(blackAt, 0, "test: the early fall came");

        Time.timeScale = 2f;
        var trace = new List<string>();
        float lineStart = float.NaN;
        bool blackWhilePlaying = true;
        int guard = 0;
        while (!fired.Skip(firedBefore).Any(f => f.cue == "wake"))
        {
            if (guard++ > 1500) Assert.Fail($"`wake` never came: {director.Current}, clock {timeline.Time:0.00} s");
            yield return null;
            var source = filmAudio.EarlyFallSource;
            bool playing = source != null && source.isPlaying && (source.clip == line || source.clip == null);
            if (source != null && trace.Count < 400) trace.Add($"{Time.time - blackGame:0.00}:{(source.clip != null ? source.clip.name : "null")}/{source.isPlaying}/{fader.FilmLevel:0.00}");
            bool oneShot = oneShots.Any(o => o.clip == line);
            if (float.IsNaN(lineStart) && (playing || oneShot)) lineStart = oneShot && !playing ? oneShots.First(o => o.clip == line).game : Time.time;
            if (playing && !Black) blackWhilePlaying = false;
        }
        float wakeGame = fired.Skip(firedBefore).First(f => f.cue == "wake").game;
        string seen = $"EarlyFallLineAt {director.EarlyFallLineAt:0.00}, wake {wakeGame - blackGame:0.00} s after the black, one-shots " +
            string.Join(",", oneShots.Select(o => o.clip != null ? o.clip.name : "null")) + "; source " + string.Join(" ", trace.Where((x, i) => i % 6 == 0));
        TestContext.WriteLine("[Slice3Acceptance] " + seen);
        Assert.IsFalse(float.IsNaN(lineStart), "W4 test 6: the early fall line plays (" + seen + ")");
        Assert.AreEqual(EarlyFallBlack, lineStart - blackGame, 0.15f, $"W4: the line starts after 2 s of black ({lineStart - blackGame:0.00} s)");
        Assert.IsTrue(blackWhilePlaying, "W4 test 6: it plays in the black");
        Assert.Less(lineStart, wakeGame, "W4 test 6: before `wake`");
        Assert.GreaterOrEqual(wakeGame - lineStart, line.length - 0.1f, $"W4: the film waits for the line before going on ({wakeGame - lineStart:0.00} s from the line to `wake`)");
        Assert.AreEqual(EarlyFallBlack + line.length + BlackToWake, wakeGame - blackGame, 0.35f,
            $"W4: `wake` {wakeGame - blackGame:0.00} s after the black: 2 s, the 1.5 s line, then `black` to `wake`");
    }
}
