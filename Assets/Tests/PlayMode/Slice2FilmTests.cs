// Play mode acceptance checks of slice 2 (docs/INTERACTION_PLAN.md, "Build contract, slice 2"), written from the
// contract's text by someone who did not write the code, for the points that need the film's own frame loop:
// - part A point 6: Idle under VoiceWaits does not start by itself after idleStillTime; a trigger starts the run;
// - part B point 4: in a whole VoiceWaits run nothing moves the rig but the walk, the turn, the drop and the slip (no
//   glide, no ForcedAdvance, no lift, no re-placement before the black); with B3 (a real step past a wall changes
//   nothing else, no "Yerinde kal" dim), B4 (the landing when the head first crosses s = 0, both steps wait forever with
//   their hints) and B6 (the fall at `kick`), and part A points 1-2 in a real loop (each hint after 6 s of its hold,
//   gone in the frame its action is done);
// - part A point 8: where the inner voices' real sources sit (Slice2VoiceTests).
// The stand-in rig of GuidedFilmTests: the head is a transform the test turns and moves, the hands are the two
// overrides, the sticks are WalkControls' overrides. The timeline runs on game time, 4x faster than real time (one frame
// is about 56 ms of film). Expected values are the contract's numbers written out here, never read back from the
// settings or the code under test.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class Slice2FilmTests
{
    const float Dt = 1f / 72f;
    const float Speed = 4f;
    const float EyeHeight = 1.65f;
    /// <summary>One frame of film time in these runs.</summary>
    const float FilmFrame = Dt * Speed;
    /// <summary>A1/A3: the hint shows after this long in one hold, seconds.</summary>
    const float HintDelay = 6f;
    /// <summary>A1: Idle's stillness time; the contract says the auto start after it is for FixedFilm only.</summary>
    const float IdleStillTime = 3f;
    const string IdleText = "Hazır olduğunda\nkumandada bir tetiğe bas";
    const string StayInPlace = "Yerinde kal";
    const float StepOnS = 0.3f, OneMoreS = 1.2f;

    static readonly string[] Every = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on", "one_more" };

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
    TrainerControls trainer;
    FilmDirector director;

    // The simulated trainee.
    Vector2 move, turn;
    bool rightTracked, leftTracked;
    HandFrame rightFrame, leftFrame;

    // What the run showed.
    readonly List<string> problems = new List<string>();
    readonly List<float> landings = new List<float>();

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Speed;
        // The defaults: VoiceWaits, waitForever.
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        table = CueTable.CreateDefault();
        problems.Clear();
        landings.Clear();
        move = turn = Vector2.zero;
        rightTracked = leftTracked = false;

        root = new GameObject("TestRoot");
        // The plank frame: the start spot 0.6 m before the slab edge at the origin, facing +z (s = z, d = x).
        startSpot = Spot("StartSpot", new Vector3(0f, 0f, -0.6f));
        plankStart = Spot("PlankStart", Vector3.zero);
        bedSpot = Spot("BedSpot", new Vector3(0.4f, 0.55f, -601.75f));
        // The room: the rig stands anywhere and turned; the start placement puts the head on the start spot.
        rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        // What the gaze beats look at, away from a level gaze along the plank (the trainee's rest): the factory behind
        // the left shoulder, the far side behind the right one, the plank target one metre onto the plank (a look down
        // of about 59 degrees from the start spot).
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
        sounds.Played += (sound, value, time) => { if (sound == SoundCues.Sound.PlankLanding) landings.Add(time); };

        guided = systems.AddComponent<GuidedActions>();
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factoryTarget;
        guided.FarSideTarget = farSideTarget;
        guided.PlankTarget = plankTarget;
        guided.RightHandOverride = () => (rightTracked, rightFrame);
        guided.LeftHandOverride = () => (leftTracked, leftFrame);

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
        Set(director, "sounds", sounds);
        director.Actions = guided;
        director.UserPresent = () => true;

        walk = systems.AddComponent<WalkControls>();
        walk.Settings = settings;
        walk.Director = director;
        walk.Placement = placement;
        walk.MoveOverride = () => move;
        walk.TurnOverride = () => turn;

        // Without an OVRManager its own Update does nothing; the test presses its buttons through Tick.
        trainer = systems.AddComponent<TrainerControls>();
        trainer.Director = director;
        trainer.Fader = fader;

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
    }

    // ---- The stand-in scene ----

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

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    void Problem(string what)
    {
        if (problems.Count < 8) problems.Add(what);
    }

    /// <summary>The head's s and d in the plank frame (the start spot is unrotated at z = -0.6).</summary>
    float S => head.position.z;
    float D => head.position.x;

    // ---- The simulated trainee ----

    static HandFrame Hand(bool right, Vector3 wrist, Quaternion pose)
    {
        float thumbSide = right ? 1f : -1f;
        return HandFrame.From(wrist, wrist + pose * new Vector3(0.03f * thumbSide, 0f, 0.09f),
                              wrist + pose * new Vector3(-0.035f * thumbSide, 0f, 0.08f), right);
    }

    /// <summary>Level, looking along the plank, hands down out of view, sticks at rest.</summary>
    void Rest()
    {
        head.rotation = Quaternion.identity;
        rightTracked = leftTracked = false;
        move = turn = Vector2.zero;
    }

    void LookAt(Transform target) => head.rotation = Quaternion.LookRotation(target.position - head.position);

    // ---- Point A6: Idle ----

    [UnityTest]
    public IEnumerator IdleUnderVoiceWaits_StandingStillPastIdleStillTime_DoesNotStart_TheFixedFilmWould()
    {
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "the film begins in Idle");
        Assert.AreEqual(IdleText, fader.FilmText, "A1: the Idle text");
        // 10 s of a still head: more than three times idleStillTime.
        int frames = Mathf.CeilToInt(10f / FilmFrame);
        for (int i = 0; i < frames; i++)
        {
            yield return null;
            if (director.Current != FilmDirector.Phase.Idle) Assert.Fail($"A1: the run started by itself after {i * FilmFrame:0.0} s of standing still under VoiceWaits");
        }
        Assert.GreaterOrEqual(director.IdleStill, IdleStillTime, "test: the head counted as still for longer than idleStillTime");

        // The control: the same stillness starts the fixed film (A1: the auto start is kept for FixedFilm).
        settings.interaction = InteractionModel.FixedFilm;
        for (int i = 0; i < 3 && director.Current == FilmDirector.Phase.Idle; i++) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "under FixedFilm the still head starts the run");
    }

    [UnityTest]
    public IEnumerator IdleUnderVoiceWaits_ATriggerStartsTheRun()
    {
        for (int i = 0; i < Mathf.CeilToInt(5f / FilmFrame); i++) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "still in Idle after 5 s");
        trainer.Tick(Dt, false, false, false, true, false);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "A1: a trigger starts the run");
        Assert.IsTrue(director.VoiceWaits, "a VoiceWaits run");
        yield return null;
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "and it runs");
    }

    // ---- Point B4 and the rest of a whole run ----

    [UnityTest]
    public IEnumerator AWholeVoiceWaitsRun_MovesTheRigOnlyByWalkTurnDropAndSlip_WaitsForEveryAction_LandsAtSZero_FallsAtKick()
    {
        // The flicks in the `dirty` line are slice 2's snap turn (slice 3, W1.3, made the smooth turn the default; the
        // snap stays with smoothTurn false).
        settings.smoothTurn = false;
        // Started as a trigger would start it (TrainerControls is checked above).
        trainer.Tick(Dt, false, false, false, true, false);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(director.WalkMode, "B1: VoiceWaits is walk mode");
        Assert.AreEqual(-0.6f, S, 1e-3f, "B5: the head on the start spot, s = -0.6");
        Assert.AreEqual(0f, D, 1e-3f, "B5: d = 0");

        // The rig's pose with every allowed offset taken off: it must not change until the black (B, point 4).
        // Tolerances: 1 mm and 0.05 degrees (float through many small offsets).
        int placements = placement.Placements;
        Vector3 basePosition = BasePosition();
        Quaternion baseRotation = BaseRotation();
        Vector3 homeLocal = head.localPosition;

        var shownAt = new Dictionary<string, float>();
        var doneAt = new Dictionary<string, float>();
        var states = new Dictionary<string, ActionState>();
        foreach (string cue in Every) states[cue] = ActionState.Pending;
        float sideStepLevel = float.NaN, sideStepOpacity = 0f;
        Vector3 walkBeforeSideStep = Vector3.zero;
        bool sideStepDone = false;
        float crossedAt = float.NaN, firstFalling = float.NaN;
        float sweepYaw = 0f;
        int sweepLeg = 0;
        int snapStep = 0;
        float turnPeak = 0f;
        bool heartbeatAfterLanding = false;

        int guard = 0;
        while (director.Current == FilmDirector.Phase.Running || director.Current == FilmDirector.Phase.Falling)
        {
            if (guard++ > 12000) Assert.Fail($"the run never reached the black: the clock stands at {timeline.Time:0.00} s, holding: {timeline.Holding} ({guided.HeldAction?.cue})");
            yield return null;
            float t = timeline.Time;
            if (director.Current != FilmDirector.Phase.Running && director.Current != FilmDirector.Phase.Falling) break;

            // ---- What must hold every frame until the black ----
            if (Mathf.Abs(placement.Advance) > 1e-5f) Problem($"{t:0.00} s: the rig was advanced {placement.Advance:0.000} m (no glide in VoiceWaits)");
            if (Mathf.Abs(placement.Lift) > 1e-5f) Problem($"{t:0.00} s: the rig was lifted {placement.Lift:0.000} m");
            if (placement.CurrentMotion == RigPlacement.Motion.Glide || placement.CurrentMotion == RigPlacement.Motion.ForcedAdvance)
                Problem($"{t:0.00} s: a {placement.CurrentMotion} moved the rig (B4: none in VoiceWaits)");
            if (placement.Placements != placements) Problem($"{t:0.00} s: the rig was re-placed during the run");
            if (Vector3.Distance(BasePosition(), basePosition) > 1e-3f)
                Problem($"{t:0.00} s: the rig moved by something other than walk, turn, drop and slip ({BasePosition() - basePosition})");
            if (Quaternion.Angle(BaseRotation(), baseRotation) > 0.05f)
                Problem($"{t:0.00} s: the rig turned by something other than the stick ({Quaternion.Angle(BaseRotation(), baseRotation):0.00} degrees)");
            if (t < Cue("kick") - 1e-3f)
            {
                if (placement.Drop > 1e-5f) Problem($"{t:0.00} s: the view dropped {placement.Drop:0.000} m before `kick`");
                if (placement.CurrentMotion != RigPlacement.Motion.None) Problem($"{t:0.00} s: {placement.CurrentMotion} before `kick`");
                if (director.Current == FilmDirector.Phase.Falling) Problem($"{t:0.00} s: the fall began before `kick`");
            }
            if (float.IsNaN(firstFalling) && director.Current == FilmDirector.Phase.Falling) firstFalling = t;

            // The landing: the first time the head is past s = 0 after the `step_on` cue.
            if (float.IsNaN(crossedAt) && t >= Cue("step_on") - 1e-4f && placement.HeadS > 0f) crossedAt = t;
            if (landings.Count > 0 && sounds.HeartbeatRunning) heartbeatAfterLanding = true;

            // ---- The actions, their holds and their hints ----
            foreach (string cue in Every)
            {
                var state = Get(cue).State;
                if (state == states[cue]) continue;
                states[cue] = state;
                if (state != ActionState.Done && state != ActionState.Assisted) continue;
                doneAt[cue] = cue == "step_on" || cue == "one_more" ? placement.HeadS : t;
                if (state != ActionState.Done) Problem($"`{cue}` became {state}: nothing is Assisted when the trainee does it");
                if (hint.Shown) Problem($"`{cue}`: the hint still shows in the frame its action was done");
                Rest();
            }
            var held = timeline.Holding ? guided.HeldAction : null;
            if (held != null && hint.Shown && hint.ShownCue == held.cue && !shownAt.ContainsKey(held.cue)) shownAt[held.cue] = timeline.HeldFor;
            if (held != null && !hint.Shown && timeline.HeldFor > HintDelay + 3f * FilmFrame)
                Problem($"`{held.cue}`: {timeline.HeldFor:0.00} s into its wait and no hint");
            if (held != null && hint.Shown && timeline.HeldFor < HintDelay - 1e-3f)
                Problem($"`{held.cue}`: the hint shows {timeline.HeldFor:0.00} s into its wait, before 6 s");

            // ---- The trainee for the next frame ----
            if (held != null && hint.Shown)
            {
                // Acts only once the hint shows: every wait lasts at least 6 s.
                switch (held.cue)
                {
                    case "palm":
                        rightTracked = true;
                        rightFrame = Hand(true, head.position + head.rotation * new Vector3(0.25f, -0.35f, 0.3f), Quaternion.identity);
                        break;
                    case "factory": LookAt(factoryTarget); break;
                    case "watch":
                    {
                        Vector3 toWrist = head.rotation * (Quaternion.AngleAxis(15f, Vector3.right) * Vector3.forward);
                        leftTracked = true;
                        leftFrame = Hand(false, head.position + toWrist * 0.3f, head.rotation * Quaternion.LookRotation(Vector3.right, Vector3.forward));
                        break;
                    }
                    case "alone":
                    {
                        // A real look around: 50 degrees right, then 50 degrees left.
                        float target = sweepLeg == 0 ? 50f : -50f;
                        sweepYaw = Mathf.MoveTowards(sweepYaw, target, 4f);
                        if (Mathf.Approximately(sweepYaw, target)) sweepLeg = 1;
                        head.rotation = Quaternion.Euler(0f, sweepYaw, 0f);
                        break;
                    }
                    case "must_cross": LookAt(farSideTarget); break;
                    case "plank": LookAt(plankTarget); break;
                    case "step_on":
                    case "one_more":
                        move = new Vector2(0f, 1f);
                        break;
                }
            }
            else if (held == null)
            {
                move = Vector2.zero;
                // `one_more` does not wait (user decision 2026-12-22): the trainee walks on for the last 1.5 s before its
                // line (to about s = 0.85, short of its mark at 1.2; the forward wall is at 2.0 since 2026-12-23), and on
                // while the line plays.
                var oneMoreState = Get("one_more").State;
                if (oneMoreState == ActionState.Open || (oneMoreState == ActionState.Pending && t >= Cue("one_more") - 1.5f))
                    move = new Vector2(0f, 1f);

                // B3 in the opening lines: a real side step 0.2 m past the slab's side limit, and back. No wall shows there
                // (user feedback 2026-12-23: no wall on the slab).
                if (!sideStepDone && t >= 1.5f && t < 4.5f)
                {
                    if (float.IsNaN(sideStepLevel))
                    {
                        sideStepLevel = fader.Level;
                        walkBeforeSideStep = placement.Walk;
                        head.position = new Vector3(0.95f, head.position.y, head.position.z);
                    }
                    else
                    {
                        foreach (WallId id in System.Enum.GetValues(typeof(WallId))) sideStepOpacity = Mathf.Max(sideStepOpacity, walk.Opacity(id));
                        if (fader.Level > sideStepLevel + 0.01f) Problem($"{t:0.00} s: the view dimmed ({fader.Level:0.00}) past the wall: B3 says no dim");
                        if (fader.ShownText == StayInPlace || fader.FilmText == StayInPlace) Problem($"{t:0.00} s: \"{StayInPlace}\" past the wall: B3 says no text");
                        if (Vector3.Distance(placement.Walk, walkBeforeSideStep) > 1e-6f) Problem($"{t:0.00} s: the real step past the wall moved the walk offset");
                        if (director.Current != FilmDirector.Phase.Running) Problem($"{t:0.00} s: the run stopped past the wall");
                    }
                }
                else if (!sideStepDone && t >= 4.5f)
                {
                    sideStepDone = true;
                    head.localPosition = homeLocal;
                }

                // The right stick in the `dirty` line (no action open): a flick right, re-arm, a flick left.
                if (t >= Cue("dirty") + 0.5f && snapStep < 12)
                {
                    turn = snapStep == 0 ? new Vector2(1f, 0f) : snapStep == 6 ? new Vector2(-1f, 0f) : Vector2.zero;
                    snapStep++;
                    turnPeak = Mathf.Max(turnPeak, placement.Turn);
                }
                else turn = Vector2.zero;
            }
        }

        AssertProblems();
        Assert.IsTrue(sideStepDone, "test: the side step was made");
        // Tolerance: "about 80 %" read as +-5 points.
        Assert.Less(sideStepOpacity, 1e-3f, "B3 (2026-12-23): 0.2 m past the slab's side limit no wall shows");
        Assert.AreEqual(30f, turnPeak, 0.01f, "B1: one flick turned the view 30 degrees");
        Assert.AreEqual(0f, placement.Turn, 0.01f, "and the flick the other way turned it back");

        foreach (string cue in Every)
        {
            Assert.AreEqual(ActionState.Done, Get(cue).State, $"`{cue}`: done by the trainee");
            if (cue == "one_more")
            {
                // 2026-12-22: `one_more` neither holds nor shows a hint; the step inside its line counts.
                Assert.IsFalse(guided.Holds(cue), "`one_more` does not hold the voice");
                Assert.IsFalse(shownAt.ContainsKey(cue), "no hint for `one_more`");
                continue;
            }
            Assert.IsTrue(guided.Holds(cue), $"A2: `{cue}` holds the voice");
            Assert.IsTrue(shownAt.ContainsKey(cue), $"A3: `{cue}`'s hint showed in its wait");
            // Tolerance: the hint is placed in LateUpdate and read here after the next frame's Update: up to two frames.
            Assert.That(shownAt[cue], Is.InRange(HintDelay - 1e-3f, HintDelay + 2f * FilmFrame + 1e-3f), $"A3: `{cue}`'s hint showed 6 s into its wait");
        }
        Assert.GreaterOrEqual(doneAt["step_on"], StepOnS - 1e-4f, "B4: `step_on` done at s >= 0.3");
        Assert.GreaterOrEqual(doneAt["one_more"], OneMoreS - 1e-4f, "B4: `one_more` done at s >= 1.2");

        Assert.AreEqual(1, landings.Count, "B4: one landing sound");
        Assert.IsFalse(float.IsNaN(crossedAt), "test: the head crossed s = 0");
        // Tolerance: two frames (the order of the director's and the controls' Update in a frame is not fixed).
        Assert.AreEqual(crossedAt, landings[0], 2f * FilmFrame + 1e-3f, "B4: the landing comes when the head first crosses s = 0");
        Assert.IsTrue(heartbeatAfterLanding, "B4: the heartbeat runs after the landing");
        Assert.IsTrue(director.Landed, "the director has the landing");

        Assert.IsFalse(float.IsNaN(firstFalling), "B6: the fall came");
        // Tolerance: two frames of film time after the cue (the cue fires within a frame, the phase changes in it).
        Assert.That(firstFalling, Is.InRange(Cue("kick") - 1e-3f, Cue("kick") + 2f * FilmFrame), "B6: the fall begins at `kick`");
    }

    /// <summary>The rig's position with the allowed offsets (walk, turn shift, drop and slip, any advance or lift) taken off.</summary>
    Vector3 BasePosition() =>
        rig.position - placement.Walk - placement.TurnShift - startSpot.forward * placement.Advance
        - Vector3.up * (placement.Lift - placement.Drop) - startSpot.right * (placement.FallSide * RigPlacement.FallSlip(placement.Drop));

    /// <summary>The rig's rotation with the stick's turn taken off.</summary>
    Quaternion BaseRotation() => Quaternion.Inverse(Quaternion.AngleAxis(placement.Turn, Vector3.up)) * rig.rotation;

    void AssertProblems()
    {
        Assert.IsEmpty(problems, string.Join("; ", problems));
    }
}

/// <summary>
/// Part A point 8 on the real sources (FilmAudio makes them in Awake): A right of the head at ear height, B left, B's
/// two doubles back-left and front-left about 1.5 m away, 6 dB under B, with a low-pass. The clips are silent stand-ins;
/// the timeline has no cues, so only the voices play.
/// </summary>
public class Slice2VoiceTests
{
    const float Dt = 1f / 72f;
    const float Speed = 4f;

    GameObject root;
    CueTable table;
    PrototypeSettings settings;
    readonly List<Object> clips = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        Time.timeScale = 1f;
        if (root != null) Object.Destroy(root);
        if (table != null) Object.Destroy(table);
        if (settings != null) Object.Destroy(settings);
        foreach (var clip in clips) Object.Destroy(clip);
        clips.Clear();
    }

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    AudioClip Clip(string name, float seconds)
    {
        var clip = AudioClip.Create(name, Mathf.CeilToInt(seconds * 8000), 1, 8000, false);
        clips.Add(clip);
        return clip;
    }

    static float Db(float ratio) => 20f * Mathf.Log10(ratio);

    [UnityTest]
    public IEnumerator InnerVoices_ARightAtEarHeight_BLeft_BsTwoDoublesBackLeftAndFrontLeft_SixDbUnder_LowPassed()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Speed;
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        table = ScriptableObject.CreateInstance<CueTable>();
        table.cues.Clear();
        root = new GameObject("TestRoot");
        var head = new GameObject("Head").transform;
        head.SetParent(root.transform);
        head.SetPositionAndRotation(new Vector3(1f, 1.6f, 2f), Quaternion.Euler(0f, 70f, 0f));

        var systems = new GameObject("Systems");
        systems.SetActive(false);
        systems.transform.SetParent(root.transform);
        var timeline = systems.AddComponent<CueTimeline>();
        timeline.Table = table;
        var audio = systems.AddComponent<FilmAudio>();
        Set(audio, "settings", settings);
        Set(audio, "timeline", timeline);
        Set(audio, "head", head);
        Set(audio, "voices", new[]
        {
            new FilmAudio.VoiceLine { clip = Clip("A", 1.5f), start = 1.0f, where = FilmAudio.Placement.RightOfHead },
            new FilmAudio.VoiceLine { clip = Clip("B", 1.5f), start = 1.5f, where = FilmAudio.Placement.LeftOfHead },
        });
        Set(audio, "muteWindows", new Vector2[0]);
        systems.SetActive(true);
        yield return null;

        timeline.Play();
        int guard = 0;
        while (timeline.Time < 1.9f)
        {
            if (guard++ > 500) Assert.Fail($"the clock never reached 1.9 s: {timeline.Time:0.00}");
            yield return null;
        }

        var a = audio.VoiceSource(0);
        var b = audio.VoiceSource(1);
        Assert.IsNotNull(a, "voice A has a source");
        Assert.IsNotNull(b, "voice B has a source");
        Vector3 aLocal = head.InverseTransformPoint(a.transform.position);
        Vector3 bLocal = head.InverseTransformPoint(b.transform.position);
        // Tolerances: "about 0.5 m" and "about 0.3 m" read as +-0.1 m; "at ear height" as within 5 cm.
        Assert.That(aLocal.x, Is.InRange(0.4f, 0.6f), $"A6: A about 0.5 m right of the head ({aLocal})");
        Assert.AreEqual(0f, aLocal.y, 0.05f, "A6: A at ear height");
        Assert.That(bLocal.x, Is.InRange(-0.4f, -0.2f), $"A6: B about 0.3 m left of the head ({bLocal})");

        Assert.AreEqual(0, audio.DoublesOf(0).Count, "A6: A is a single source");
        var doubles = audio.DoublesOf(1);
        Assert.AreEqual(2, doubles.Count, "A6: B has two doubles");
        bool backLeft = false, frontLeft = false;
        foreach (var d in doubles)
        {
            Vector3 local = head.InverseTransformPoint(d.transform.position);
            // Tolerance: "about 1.5 m" read as +-0.2 m.
            Assert.That(local.magnitude, Is.InRange(1.3f, 1.7f), $"A6: a double about 1.5 m from the head ({local})");
            Assert.Less(local.x, 0f, $"A6: the doubles are on the left ({local})");
            if (local.z < 0f) backLeft = true;
            else frontLeft = true;
            Assert.IsNotNull(d.GetComponent<AudioLowPassFilter>(), "A6: a double is low-passed");
            // Tolerance: +-1 dB on "6 dB under the main".
            Assert.AreEqual(-6f, Db(FilmAudio.LevelOf(d) / FilmAudio.LevelOf(b)), 1f, "A6: a double 6 dB under B");
            Assert.Less(FilmAudio.LevelOf(d), FilmAudio.LevelOf(b), "A6: quieter than B");
        }
        Assert.IsTrue(backLeft && frontLeft, "A6: one double back-left, one front-left");
    }
}
