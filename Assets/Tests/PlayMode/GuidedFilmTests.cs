// Play mode acceptance tests of the film with the voice waiting (docs/INTERACTION_PLAN.md, "Build contract, slice 1";
// points 1, 2, 4, 5 and 7 of "What the tests must show"), written from the contract's text by someone who did not
// write the code. Whole runs through FilmDirector on the stand-in rig of FilmDirectorTests, with a GuidedActions and a
// simulated trainee: the head is a transform the test turns and moves, the hands are the two overrides, a real step is
// the head moving forward in the rig. Five trainees: one who never acts, one who does each action inside its line,
// one who acts only while the voice waits, one whose headset comes off during a wait, and one who tries everything
// after `one_more`. In every run the fall has to come at `kick` on the film clock.
// No headset, no audio: the timeline runs on game time, 4x faster than real time (one frame is about 56 ms of film).
// Slice 2 part B (VoiceWaits is walk mode) changed what the steps are and what follows them: the trainee walks onto the
// plank (s >= 0.3, then s >= 1.2) instead of a 0.3 m step, and nothing carries them or dips the plank after it. The
// assertions that named the glides and the step dip were changed to that; the rest is slice 1's as written.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class GuidedFilmTests
{
    const float Dt = 1f / 72f;
    const float Speed = 4f;
    /// <summary>The length of a real step, metres (the contract asks for 0.25 m or more).</summary>
    const float StepLength = 0.3f;
    /// <summary>The trainee who acts inside the line starts this long after each cue, seconds.</summary>
    const float ActDelay = 0.5f;
    /// <summary>The trainee who acts only while the voice waits starts this long into each wait, seconds.</summary>
    const float HoldDelay = 2f;
    /// <summary>At rest the trainee looks level, 90 degrees to the right of the plank: at none of the three targets.</summary>
    const float RestYaw = 90f;

    static readonly string[] Waiting = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on" };
    static readonly string[] Every = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on", "one_more" };

    enum Trainee { NeverActs, InsideTheLine, InTheHold, TriesEverythingAfterOneMore }

    GameObject root;
    Transform rig, head, startSpot, bedSpot, factoryTarget, farSideTarget, plankTarget;
    RigPlacement placement;
    CueTimeline timeline;
    FilmDirector director;
    GuidedActions guided;
    ViewFader fader;
    PlankMotion plank;
    VertigoEffect vertigo;
    PrototypeSettings settings;
    CueTable table;
    SceneEffects effects;
    FeetStandIn feet;
    ControllerHaptics haptics;
    SoundCues sounds;
    BedroomEffects bedroom;
    Seagull seagull;
    FilmAudio filmAudio;
    readonly List<Object> clips = new List<Object>();
    float fogStart, fogEnd;
    Color fogColour;
    bool userPresent = true;

    // The simulated trainee.
    Trainee trainee;
    bool rightTracked, leftTracked;
    HandFrame rightFrame, leftFrame;
    readonly HashSet<string> stepped = new HashSet<string>();
    bool sweeping;
    float sweepYaw;
    int sweepLeg;

    // What the run showed.
    readonly List<string> firedOrder = new List<string>();
    readonly Dictionary<string, float> filmAt = new Dictionary<string, float>();
    readonly Dictionary<string, float> gameAt = new Dictionary<string, float>();
    readonly List<string> completed = new List<string>();
    readonly List<ActionState> completedAs = new List<ActionState>();
    readonly List<string> problems = new List<string>();
    readonly HashSet<string> heldFor = new HashSet<string>();
    int holdFrames, holdingWithNothingOpen;
    bool oneMoreFired, factoryOpen, factoryCompleted, stepOnFired, stepCompleted;
    float heldAtOneMore, factoryOpenedAt, factoryCompletedAt, stepCompletedAt;
    float flashBeforeFactory, flashAfterFactory, dipBeforeStep, dipAfterStep;
    float firstFalling, maxDim, frameTime;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Speed;
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        settings.vertigoVariant = VertigoVariant.Stretch;     // as in FilmDirectorTests
        settings.interaction = InteractionModel.VoiceWaits;   // the default, said here because these tests are about it
        settings.waitForever = false;   // these tests are slice 1's: limits and assist (slice 2 waits forever by default)
        table = CueTable.CreateDefault();

        root = new GameObject("TestRoot");
        startSpot = new GameObject("StartSpot").transform;
        startSpot.SetParent(root.transform);
        startSpot.SetPositionAndRotation(new Vector3(0f, 0f, -settings.startToEdge), Quaternion.identity);
        bedSpot = new GameObject("BedSpot").transform;
        bedSpot.SetParent(root.transform);
        bedSpot.SetPositionAndRotation(new Vector3(0.4f, 0.55f, -601.75f), Quaternion.identity);

        rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, 1.65f, -0.3f);
        // The head looks straight ahead in the room, so that once it is placed at the start the rig's forward is the
        // plank's direction: without a step axis the rig's forward is what a real step is measured along.
        head.localRotation = Quaternion.identity;

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plankObject.name = "Plank";
        plankObject.transform.SetParent(root.transform);
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, -0.015f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);

        // What the gaze beats look at, where the contract puts them: the factory's face across the street, the plank's
        // far end, and a point one metre onto the plank from the start spot. All three lie straight ahead of the
        // start spot, so the trainee at rest (looking 90 degrees to the right) looks at none of them.
        factoryTarget = Spot("FactoryTarget", new Vector3(0f, 12f, 80f));
        farSideTarget = Spot("FarSideTarget", new Vector3(0f, 0f, 6.6f));
        plankTarget = Spot("PlankTarget", new Vector3(0f, 0f, 0.4f));

        var systems = new GameObject("Systems");
        systems.SetActive(false);
        systems.transform.SetParent(root.transform);
        plankObject.transform.SetParent(systems.transform, true);

        placement = systems.AddComponent<RigPlacement>();
        Set(placement, "settings", settings);
        Set(placement, "rig", rig);
        Set(placement, "startSpot", startSpot);
        Set(placement, "head", head);

        timeline = systems.AddComponent<CueTimeline>();
        timeline.Table = table;

        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;

        vertigo = systems.AddComponent<VertigoEffect>();
        vertigo.Settings = settings;
        Set(vertigo, "placement", placement);
        Set(vertigo, "head", head);

        fogStart = RenderSettings.fogStartDistance;
        fogEnd = RenderSettings.fogEndDistance;
        fogColour = RenderSettings.fogColor;
        RenderSettings.fogStartDistance = 40f;
        RenderSettings.fogEndDistance = 420f;
        effects = systems.AddComponent<SceneEffects>();
        Set(effects, "settings", settings);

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
        haptics = systems.AddComponent<ControllerHaptics>();
        haptics.Settings = settings;
        sounds = systems.AddComponent<SoundCues>();
        bedroom = systems.AddComponent<BedroomEffects>();
        seagull = new GameObject("Seagull").AddComponent<Seagull>();
        seagull.transform.SetParent(systems.transform);
        seagull.transform.position = new Vector3(-1.5f, 0f, -0.16f);

        fader = systems.AddComponent<ViewFader>();

        // The guided actions: the head and the rig of the stand-in, the three targets, the simulated hands.
        guided = systems.AddComponent<GuidedActions>();
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factoryTarget;
        guided.FarSideTarget = farSideTarget;
        guided.PlankTarget = plankTarget;
        guided.RightHandOverride = () => (rightTracked, rightFrame);
        guided.LeftHandOverride = () => (leftTracked, leftFrame);
        guided.Completed += OnCompleted;

        director = systems.AddComponent<FilmDirector>();
        Set(director, "settings", settings);
        Set(director, "timeline", timeline);
        Set(director, "placement", placement);
        Set(director, "head", head);
        Set(director, "fader", fader);
        Set(director, "plank", plank);
        Set(director, "vertigo", vertigo);
        Set(director, "effects", effects);
        Set(director, "bedSpot", bedSpot);
        Set(director, "feet", feet);
        Set(director, "haptics", haptics);
        Set(director, "sounds", sounds);
        Set(director, "bedroom", bedroom);
        Set(director, "seagull", seagull);
        director.Actions = guided;

        // The film's sound on short silent stand-in clips, as in FilmDirectorTests: it listens to the same clock, so
        // it is there while the clock holds.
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

        timeline.CueFired += OnCue;
        ClearRecords();
        trainee = Trainee.NeverActs;
        rightTracked = leftTracked = false;

        director.UserPresent = () => userPresent;
        userPresent = true;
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
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = fogEnd;
        RenderSettings.fogColor = fogColour;
        Object.Destroy(settings);
        Object.Destroy(table);
        foreach (var clip in clips) Object.Destroy(clip);
        clips.Clear();
        Shader.SetGlobalFloat(VertigoEffect.ScaleId, 1f);
        Shader.SetGlobalFloat(SceneEffects.FlashId, 0f);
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

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    ActionState StateOf(string cue) => Get(cue).State;

    /// <summary>Where the film holds for an action: its lead before its `until` cue (contract: 0 means HoldLead).</summary>
    float HoldPoint(GuidedAction action) => Cue(action.until) - (action.lead > 0f ? action.lead : GuidedActions.HoldLead);
    float HoldPoint(string cue) => HoldPoint(Get(cue));

    GuidedAction OpenAction()
    {
        foreach (var action in guided.Actions)
        {
            if (action.State == ActionState.Open) return action;
        }
        return null;
    }

    string StatesOf(string[] names)
    {
        var parts = new List<string>();
        foreach (string cue in names) parts.Add($"{cue}={StateOf(cue)}");
        return string.Join(" ", parts);
    }

    /// <summary>One frame of film time in these runs: the longest game-time frame seen, about 56 ms.</summary>
    float OneFrame => Mathf.Max(frameTime, Dt * Speed);

    // ---- What is recorded while the film runs ----

    void ClearRecords()
    {
        firedOrder.Clear(); filmAt.Clear(); gameAt.Clear();
        completed.Clear(); completedAs.Clear(); problems.Clear(); heldFor.Clear(); stepped.Clear();
        holdFrames = holdingWithNothingOpen = 0;
        oneMoreFired = factoryOpen = factoryCompleted = stepOnFired = stepCompleted = false;
        heldAtOneMore = factoryOpenedAt = factoryCompletedAt = stepCompletedAt = 0f;
        flashBeforeFactory = flashAfterFactory = dipBeforeStep = dipAfterStep = 0f;
        firstFalling = float.NaN;
        maxDim = frameTime = 0f;
        sweeping = false;
    }

    void OnCue(string cue)
    {
        firedOrder.Add(cue);
        filmAt[cue] = timeline.Time;
        gameAt[cue] = Time.time;
        if (cue == "factory") { factoryOpen = true; factoryOpenedAt = Time.time; }
        if (cue == "step_on") stepOnFired = true;
        if (cue == "one_more") { oneMoreFired = true; heldAtOneMore = timeline.TotalHeld; }
    }

    void OnCompleted(GuidedAction action)
    {
        completed.Add(action.cue);
        completedAs.Add(action.State);
        if (action.cue == "factory") { factoryCompleted = true; factoryCompletedAt = Time.time; }
        if (action.cue == "step_on") { stepCompleted = true; stepCompletedAt = Time.time; }
    }

    void Problem(string what)
    {
        if (problems.Count < 5) problems.Add(what);
    }

    /// <summary>Every frame of a run: the rules that must hold all the way, and the moments the tests ask about later.</summary>
    void Watch()
    {
        float t = timeline.Time;
        frameTime = Mathf.Max(frameTime, Time.deltaTime);

        if (timeline.Holding)
        {
            holdFrames++;
            if (oneMoreFired) Problem($"the film holds at {t:0.00} s, after `one_more`: nothing may wait from there on");
            GuidedAction open = OpenAction();
            if (open == null)
            {
                // The frame in which the action was done: the gate opens on the clock's next tick.
                if (++holdingWithNothingOpen > 1) Problem($"the film holds at {t:0.00} s but no action is open");
            }
            else
            {
                holdingWithNothingOpen = 0;
                heldFor.Add(open.cue);
                if (!open.waits) Problem($"the film holds at {t:0.00} s for `{open.cue}`, which does not wait");
                if (Mathf.Abs(t - HoldPoint(open)) > 1e-3f)
                    Problem($"while the film waits for `{open.cue}` the clock stands at {t:0.000} s, not at the end of that line ({HoldPoint(open):0.000} s)");
            }
        }
        else holdingWithNothingOpen = 0;

        // The fall: never before `kick`, whatever the trainee does.
        if (t < Cue("kick") - 1e-3f && (director.Current == FilmDirector.Phase.Falling || plank.Kicked || placement.Drop > 1e-4f))
            Problem($"the fall began at {t:0.00} s on the film clock, before `kick` ({Cue("kick")} s)");
        if (float.IsNaN(firstFalling) && director.Current == FilmDirector.Phase.Falling) firstFalling = t;
        if (t > 3f && t < Cue("kick")) maxDim = Mathf.Max(maxDim, fader.Level);

        // The lightning that shows the factory: none while its line waits to be done, one when it is done or assisted.
        float flash = Mathf.Max(effects.Flash, effects.FogGlow);
        if (factoryOpen && !factoryCompleted && Time.time - factoryOpenedAt > 0.2f) flashBeforeFactory = Mathf.Max(flashBeforeFactory, flash);
        if (factoryCompleted && Time.time - factoryCompletedAt <= 1f) flashAfterFactory = Mathf.Max(flashAfterFactory, flash);

        // The plank's dip under the foot: not on the `step_on` cue, but when the step is done or assisted.
        if (stepOnFired && !stepCompleted) dipBeforeStep = Mathf.Max(dipBeforeStep, plank.Down);
        if (stepCompleted && Time.time - stepCompletedAt <= 1.5f) dipAfterStep = Mathf.Max(dipAfterStep, plank.Down);
    }

    void AssertNoProblems(string who)
    {
        Assert.IsEmpty(problems, $"{who}: {string.Join("; ", problems)}");
    }

    // ---- The simulated trainee ----

    /// <summary>
    /// A hand from its three joints. With `pose` identity the fingers point ahead (+z) and the palm faces up; the
    /// index knuckle is on the thumb side (+x for a right hand held palm up).
    /// </summary>
    static HandFrame Hand(bool right, Vector3 wrist, Quaternion pose)
    {
        float thumbSide = right ? 1f : -1f;
        return HandFrame.From(wrist, wrist + pose * new Vector3(0.03f * thumbSide, 0f, 0.09f),
                              wrist + pose * new Vector3(-0.035f * thumbSide, 0f, 0.08f), right);
    }

    /// <summary>Looking level to the right of the plank, no hands in view. The head stays where it stands.</summary>
    void Rest()
    {
        sweeping = false;
        head.localRotation = Quaternion.Euler(0f, RestYaw, 0f);
        rightTracked = leftTracked = false;
    }

    /// <summary>The right hand held out in front of the body, palm straight up.</summary>
    void RightPalmUp()
    {
        Quaternion facing = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        rightTracked = true;
        rightFrame = Hand(true, head.position + facing * new Vector3(0.2f, -0.35f, 0.3f), facing);
    }

    /// <summary>The left wrist raised to the face: 0.3 m from the eyes, 15 degrees below the line of sight, the watch side to the eyes.</summary>
    void LeftWristToTheFace()
    {
        Vector3 direction = head.rotation * (Quaternion.AngleAxis(15f, Vector3.right) * Vector3.forward);
        leftTracked = true;
        leftFrame = Hand(false, head.position + direction * 0.3f, head.rotation * Quaternion.LookRotation(Vector3.right, Vector3.forward));
    }

    void LookAt(Transform target) => head.rotation = Quaternion.LookRotation(target.position - head.position);

    /// <summary>One real step forward in the room: the head moves in the rig, along the rig's forward.</summary>
    void RealStep(string name, float metres)
    {
        if (stepped.Add(name)) head.localPosition += Vector3.forward * metres;
    }

    /// <summary>A little past each step's mark, metres.</summary>
    const float PastTheMark = 0.05f;

    /// <summary>
    /// Slice 2 part B (walk mode, which VoiceWaits now is): the steps the voice asks for are positions on the plank,
    /// `step_on` at s >= 0.3 and `one_more` at s >= 1.2. The trainee walks there for real in one go: the head moves
    /// along the plank to a little past the mark.
    /// </summary>
    void WalkOnto(string name)
    {
        float mark = name == "one_more" ? guided.OneMoreS : guided.StepOnS;
        if (stepped.Add(name)) head.position += startSpot.forward * (mark + PastTheMark - placement.HeadS);
    }

    /// <summary>One frame of the trainee doing what the given action asks, well inside its limits.</summary>
    void Perform(GuidedAction action)
    {
        switch (action.cue)
        {
            case "palm": RightPalmUp(); break;
            case "factory": LookAt(factoryTarget); break;
            case "watch": LeftWristToTheFace(); break;
            case "alone":
                // 50 degrees to one side, then 50 to the other, from where the head rests; 5 degrees a frame.
                if (!sweeping) { sweeping = true; sweepYaw = RestYaw; sweepLeg = 0; }
                float target = RestYaw + (sweepLeg == 0 ? 50f : -50f);
                sweepYaw = Mathf.MoveTowards(sweepYaw, target, 5f);
                if (Mathf.Approximately(sweepYaw, target)) sweepLeg = 1;
                head.localRotation = Quaternion.Euler(0f, sweepYaw, 0f);
                break;
            case "must_cross": LookAt(farSideTarget); break;
            case "plank": LookAt(plankTarget); break;
            case "step_on":
            case "one_more": WalkOnto(action.cue); break;
        }
    }

    /// <summary>
    /// From `one_more` to the cut: the real step the voice asks for, then every action there is, over and over (both
    /// hands up the whole time, the three gazes and a look left and right, a second each), a step back at `sway` and a
    /// lunge forward at `jolt`. None of it may hold the film, move a cue or touch the fall.
    /// </summary>
    void TryEverything()
    {
        float t = timeline.Time;
        if (t >= Cue("cut"))
        {
            Rest();
            return;
        }
        if (t >= Cue("one_more") + ActDelay && t < Cue("cant_stop")) WalkOnto("one_more");
        if (t >= Cue("sway")) RealStep("back", -0.4f);
        if (t >= Cue("jolt")) RealStep("lunge", 0.5f);
        float since = Mathf.Max(0f, t - Cue("one_more"));
        float u = since - Mathf.Floor(since);
        switch ((int)since % 4)
        {
            case 0: LookAt(factoryTarget); break;
            case 1: LookAt(farSideTarget); break;
            case 2: LookAt(plankTarget); break;
            default: head.localRotation = Quaternion.Euler(0f, RestYaw + 60f * Mathf.Sin(u * 2f * Mathf.PI), 0f); break;
        }
        RightPalmUp();
        LeftWristToTheFace();
    }

    void Act()
    {
        if (trainee == Trainee.TriesEverythingAfterOneMore && oneMoreFired)
        {
            TryEverything();
            return;
        }
        GuidedAction open = OpenAction();
        bool act = false;
        if (open != null)
        {
            if (trainee == Trainee.InsideTheLine) act = timeline.Time >= Cue(open.cue) + ActDelay;
            else if (trainee == Trainee.InTheHold) act = timeline.Holding && timeline.HeldFor >= HoldDelay;
        }
        if (act) Perform(open);
        else Rest();
    }

    /// <summary>Every frame of a run: look at what the film did, then move the trainee for the next frame.</summary>
    void EachFrame()
    {
        Watch();
        Act();
    }

    // ---- Driving a run ----

    IEnumerator WaitForRun()
    {
        // Slice 2: with the voice waiting, Idle no longer starts by itself; a trigger does (here: the call it makes).
        if (director.Current == FilmDirector.Phase.Idle) director.StartRun();
        int frames = 0;
        while (director.Current == FilmDirector.Phase.Idle && frames++ < 2000) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
    }

    IEnumerator RunUntil(float t)
    {
        int frames = 0;
        while (timeline.Running && timeline.Time < t && frames++ < 20000)
        {
            EachFrame();
            yield return null;
        }
    }

    /// <summary>Runs until the film waits, and checks that it waits for this action at the end of its line.</summary>
    IEnumerator RunUntilHolding(string cue)
    {
        int frames = 0;
        while (timeline.Running && !timeline.Holding && frames++ < 3000)
        {
            EachFrame();
            yield return null;
        }
        Assert.IsTrue(timeline.Holding, $"the film waits for `{cue}` (the clock is at {timeline.Time:0.00} s; {StatesOf(Every)})");
        Assert.AreEqual(HoldPoint(cue), timeline.Time, 1e-3f, $"the film waits for `{cue}` at the end of its line, its lead before `{Get(cue).until}`");
        Assert.AreEqual(ActionState.Open, StateOf(cue), $"`{cue}` is still open while the film waits for it");
    }

    IEnumerator RunWhileHolding()
    {
        int frames = 0;
        while (timeline.Running && timeline.Holding && frames++ < 1000)
        {
            EachFrame();
            yield return null;
        }
        Assert.IsFalse(timeline.Holding, $"the wait ended by itself (the clock is at {timeline.Time:0.00} s, held {timeline.HeldFor:0.00} s; {StatesOf(Every)})");
    }

    /// <summary>
    /// From before `one_more` to just before the fade-out: the second glide at its usual time, the fall at `kick`, the
    /// cut to black, the bedroom. The same things FilmDirectorTests asks of the fixed film, and nothing held on the way.
    /// </summary>
    IEnumerator TheFall(string who, float heldBeforeOneMore)
    {
        yield return RunUntil(Cue("one_more") + 6f);
        // Slice 2 part B: VoiceWaits is walk mode; no glide after `one_more` (was: carried to s = 1.5 at its usual time).
        Assert.AreEqual(0f, placement.Advance, 1e-4f, $"{who}: walk mode, nothing carries the trainee after `one_more`");
        Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion, $"{who}: walk mode, no glide after `one_more`");
        yield return RunUntil(Cue("kick") - 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, $"{who}: still on the plank just before `kick`");
        Assert.IsFalse(plank.Kicked, $"{who}: the plank has not snapped before `kick`");
        yield return RunUntil(Cue("kick") + 0.3f);
        Assert.AreEqual(FilmDirector.Phase.Falling, director.Current, $"{who}: the fall happens at `kick`");
        Assert.IsTrue(plank.Kicked, $"{who}: the plank snapped at `kick`");
        Assert.Greater(placement.Drop, 0.3f, $"{who}: dropping 0.3 s after `kick`");

        yield return RunUntil(Cue("cut") + 0.05f);
        Assert.AreEqual(0.5f * 9.8f * 0.81f, director.DropAtCut, 0.01f, $"{who}: the same drop at the cut as in the fixed film");
        Assert.AreEqual(1f, fader.Level, 1e-4f, $"{who}: hard cut to black");
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current, $"{who}: black after the cut");

        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current, $"{who}: the bedroom at `wake`");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(bedSpot.position)), 1e-3f, $"{who}: head on the sitting-up spot");
        Assert.AreEqual(bedSpot.position.y + settings.bedHeadAboveMattress, head.position.y, 1e-3f, $"{who}: mattress 0.75 m below the head");
        Assert.AreEqual(0f, Vector3.Angle(Flat(head.forward), bedSpot.forward), 0.1f, $"{who}: facing the foot of the bed");

        yield return RunUntil(Cue("end") + settings.endHold - 0.1f);
        Assert.Less(fader.Level, 0.01f, $"{who}: the bedroom is open until the end has held 3 s");
        Assert.IsFalse(timeline.Holding, $"{who}: nothing holds at the end");
        Assert.AreEqual(heldBeforeOneMore, timeline.TotalHeld, 1e-3f, $"{who}: nothing was held from `one_more` to `end`");
    }

    /// <summary>The fade-out and the return to Idle, where everything has to read reset for the next trainee.</summary>
    IEnumerator TheEnding(string who)
    {
        yield return RunUntil(Cue("end") + settings.endHold + settings.endFade + 0.2f);
        Assert.AreEqual(1f, fader.Level, 1e-4f, $"{who}: faded out");
        Assert.AreEqual(Strings.TakeOffHeadset, fader.ShownText, $"{who}: the text to take the headset off");
        int frames = 0;
        while (director.Current != FilmDirector.Phase.Idle && frames++ < 2000) yield return null;
        AssertEverythingReadsReset($"{who}: after the run");
        yield return null;
        Assert.AreEqual(Strings.IdleFilm, fader.ShownText, $"{who}: the Idle text for the next trainee");
        Assert.IsFalse(plank.Kicked, $"{who}: the plank is back");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(startSpot.position)), 1e-3f, $"{who}: the rig is back on the start spot");
    }

    void AssertEverythingReadsReset(string when)
    {
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, $"{when}: back to Idle");
        Assert.IsFalse(timeline.Holding, $"{when}: no hold is left");
        Assert.AreEqual(0f, timeline.HeldFor, $"{when}: HeldFor is 0");
        Assert.AreEqual(0f, timeline.TotalHeld, $"{when}: TotalHeld is 0");
        foreach (var action in guided.Actions)
        {
            Assert.AreEqual(ActionState.Pending, action.State, $"{when}: `{action.cue}` is Pending again");
            Assert.AreEqual(0f, action.HeldSeconds, $"{when}: nothing is held for `{action.cue}`");
        }
    }

    /// <summary>
    /// The film clock against the table, once `end` has fired: every cue once at the table's time; from `one_more` on
    /// game time and film time run together (the clock is the recording's); before it the run is longer only by what
    /// was held; and the fall begins at `kick`.
    /// </summary>
    void AssertTheClock(string who, int holds)
    {
        foreach (var cue in CueTable.Defaults)
        {
            Assert.AreEqual(1, firedOrder.FindAll(name => name == cue.name).Count, $"{who}: the cue `{cue.name}` fired once");
            Assert.AreEqual(cue.time, filmAt[cue.name], 1e-3f, $"{who}: `{cue.name}` comes at the table's time on the film clock");
        }
        float frame = OneFrame, oneMore = Cue("one_more");
        bool from = false;
        foreach (var cue in CueTable.Defaults)
        {
            if (cue.name == "one_more") from = true;
            if (!from) continue;
            Assert.AreEqual(cue.time - oneMore, gameAt[cue.name] - gameAt["one_more"], 2f * frame,
                $"{who}: `{cue.name}` comes {cue.time - oneMore:0.0} s after `one_more`, as in the recording, whatever the trainee does");
        }
        Assert.AreEqual(oneMore + heldAtOneMore, gameAt["one_more"] - gameAt["intro"], (holds + 2) * frame,
            $"{who}: `one_more` comes after the recording's {oneMore} s plus the {heldAtOneMore:0.00} s the film waited");
        Assert.AreEqual(Cue("kick") - oneMore, gameAt["kick"] - gameAt["one_more"], frame + 1e-3f,
            $"{who}: the fall comes 10.8 s after `one_more`, within a frame");
        Assert.IsFalse(float.IsNaN(firstFalling), $"{who}: the fall happened");
        Assert.That(firstFalling, Is.InRange(Cue("kick") - 1e-3f, Cue("kick") + 2f * frame), $"{who}: the fall begins at `kick` on the film clock");
    }

    // ---- Point 1: nobody acts ----

    [UnityTest]
    public IEnumerator NobodyActs_EveryWaitEndsAssisted_TheHoldsAddUpToTheWorstCase_AndTheFilmEndsAsTheFixedOne()
    {
        const string who = "nobody acts";
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "the setting is VoiceWaits and a GuidedActions is there: this run waits");
        float worst = guided.WorstCaseHold;

        // The step onto the plank hangs on the action, not on the cue: 4.5 s after `step_on` the fixed film has
        // carried the trainee out; here the line is not even over.
        yield return RunUntil(Cue("step_on") + 4.5f);
        Assert.AreEqual(ActionState.Open, StateOf("step_on"), "4.5 s into the `step_on` line its window is still open");
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 0.02f, "nobody stepped and the wait is not over: the scene has not carried the trainee yet");
        Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion, "no glide before the step is done or assisted");

        yield return RunUntil(HoldPoint("step_on") + settings.stepGlideDelay + 4.5f);
        Assert.AreEqual(ActionState.Assisted, StateOf("step_on"), "nobody stepped: the film waited and then did it");
        // Slice 2 part B (walk mode): the assist carries nobody and nothing dips (was: glide to s = 0.5, plank dip).
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 0.02f, "walk mode: the assist of `step_on` carries nobody; the head stays on the start spot");
        Assert.AreEqual(0f, placement.Advance, 1e-4f, "walk mode: no glide");
        Assert.Less(dipBeforeStep, 1e-4f, "the plank does not dip under a foot that has not landed (from the `step_on` cue to the assist)");
        Assert.Less(dipAfterStep, 1e-4f, "walk mode: no dip at the assist either");

        yield return RunUntil(Cue("one_more") - 0.5f);
        float frame = OneFrame;
        foreach (string cue in Waiting)
        {
            var action = Get(cue);
            Assert.AreEqual(ActionState.Assisted, action.State, $"nobody did `{cue}`: the film waited and then did it itself");
            Assert.AreEqual(action.limit, action.HeldSeconds, frame + 1e-3f, $"the film waited the whole limit of `{cue}`, within a frame");
            Assert.IsTrue(heldFor.Contains(cue), $"the clock was seen holding for `{cue}`");
        }
        Assert.AreEqual(worst, timeline.TotalHeld, frame + 1e-3f, "nobody acts: TotalHeld equals WorstCaseHold within a frame");
        float held = timeline.TotalHeld;

        yield return TheFall(who, held);
        AssertNoProblems(who);
        AssertTheClock(who, Waiting.Length);
        Assert.AreEqual(ActionState.Closed, StateOf("one_more"), "`one_more` does not wait: not done, its window is just over (Closed)");
        CollectionAssert.AreEqual(Waiting, completed, "Completed was raised once for each waiting action, in the film's order, and not for `one_more`");
        foreach (var state in completedAs) Assert.AreEqual(ActionState.Assisted, state, "each reads Assisted when Completed is raised");
        Assert.Less(flashBeforeFactory, 0.01f, "no lightning while the film waits for the look at the factory");
        Assert.Greater(flashAfterFactory, 0.05f, "the assist of `factory`: the lightning that shows the factory");
        Assert.Less(maxDim, 0.01f, "no fade or dim during the film");

        yield return TheEnding(who);
    }

    // ---- Tracking origin change in walk mode (headset run 2026-12-20) ----

    [UnityTest]
    public IEnumerator WalkMode_FloorSetAgainOnThePlank_KeepsSAndD_NoLift_NoEarlyFall()
    {
        trainee = Trainee.InsideTheLine;
        yield return WaitForRun();
        Assert.IsTrue(director.WalkMode, "this run is walk mode");
        yield return RunUntil(Cue("step_on") + ActDelay + 1f);
        Assert.Greater(placement.HeadS, 0.3f, "walked onto the plank");
        float s = placement.HeadS, d = placement.HeadD, clock = timeline.Time;
        director.TrackingOriginChanged();
        // The floor 10 cm lower and a recentre, as the head sees them.
        var turn = Quaternion.Euler(0f, -55f, 0f);
        head.localPosition = turn * head.localPosition + new Vector3(0.4f, 0.1f, -0.7f);
        head.localRotation = turn * head.localRotation;
        int frames = 0;
        while (director.Recalibrating && frames++ < FilmDirector.RecalibrateMaxFrames + 50) yield return null;
        Assert.IsFalse(director.Recalibrating);
        Assert.IsFalse(director.Paused, "going on");
        Assert.AreEqual(s, placement.HeadS, 1e-3f, "still where the trainee walked along the plank");
        Assert.AreEqual(d, placement.HeadD, 1e-3f, "and across it");
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "walk mode: no lift");
        Assert.AreEqual(startSpot.position.y + 1.75f, head.position.y, 1e-3f, "the slab top is the real floor");
        Assert.AreEqual(clock, timeline.Time, 0.05f, "the run goes on from where it was");
        yield return RunUntil(Cue("one_more") - 0.5f);
        Assert.IsFalse(director.EarlyFell, "no early fall from the change");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
    }

    [UnityTest]
    public IEnumerator WalkMode_FloorLoweredFromTheMenu_TheJumpBeforeTheEvent_IsNoStep_AndKeepsSAndD()
    {
        // The headset order (2026-12-20): the head jumps while the menu is open, and the event comes some frames after
        // focus is back; for those frames the run goes on with the jumped head.
        trainee = Trainee.InsideTheLine;
        yield return WaitForRun();
        yield return RunUntil(Cue("step_on") + ActDelay + 1f);
        Assert.Greater(placement.HeadS, 0.3f, "walked onto the plank");
        float s = placement.HeadS, d = placement.HeadD;
        director.FocusLost();
        yield return null;
        // The floor 0.3 m lower and a recentre, as the head sees them.
        var turn = Quaternion.Euler(0f, 40f, 0f);
        head.localPosition = turn * head.localPosition + new Vector3(-0.3f, 0.3f, 0.5f);
        head.localRotation = turn * head.localRotation;
        for (int i = 0; i < 5; i++) yield return null;
        director.FocusAcquired();
        for (int i = 0; i < 8; i++) yield return null;
        director.TrackingOriginChanged();
        int frames = 0;
        while (director.Recalibrating && frames++ < FilmDirector.RecalibrateMaxFrames + 50) yield return null;
        Assert.IsFalse(director.Recalibrating);
        Assert.IsFalse(director.Paused, "going on");
        Assert.AreEqual(s, placement.HeadS, 1e-3f, "still where the trainee walked along the plank, from before the menu");
        Assert.AreEqual(d, placement.HeadD, 1e-3f, "and across it");
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "walk mode: no lift");
        Assert.AreEqual(startSpot.position.y + 1.95f, head.position.y, 1e-3f, "the slab top is the real floor");
        yield return RunUntil(Cue("one_more") - 0.5f);
        Assert.IsFalse(director.EarlyFell, "no early fall from the jump");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
    }

    [UnityTest]
    public IEnumerator WalkMode_OriginFallsToEyeLevel_TheEyeStaysAboveTheSlab_AndComesBackToTheRealFloor()
    {
        trainee = Trainee.InsideTheLine;
        yield return WaitForRun();
        yield return RunUntil(Cue("step_on") + ActDelay + 1f);
        float eye = head.position.y - startSpot.position.y;
        Assert.AreEqual(1.65f, eye, 1e-3f);
        float s = placement.HeadS;
        // The Stage space falls back to eye level while the floor is set again: the head reads about 0.1 m.
        director.TrackingOriginChanged();
        head.localPosition = new Vector3(head.localPosition.x, 0.1f, head.localPosition.z);
        int frames = 0;
        while (director.Recalibrating && frames++ < FilmDirector.RecalibrateMaxFrames + 50) yield return null;
        Assert.IsFalse(director.Paused);
        Assert.AreEqual(1.65f, head.position.y - startSpot.position.y, 1e-3f, "the eye stays where it was, not in the slab");
        Assert.AreEqual(s, placement.HeadS, 1e-3f);
        // The floor is set: the next change brings the real floor back, and the lift goes.
        director.TrackingOriginChanged();
        head.localPosition = new Vector3(head.localPosition.x, 1.70f, head.localPosition.z);
        frames = 0;
        while (director.Recalibrating && frames++ < FilmDirector.RecalibrateMaxFrames + 50) yield return null;
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "a standing height again: no lift");
        Assert.AreEqual(1.70f, head.position.y - startSpot.position.y, 1e-3f, "the slab top is the real floor");
        yield return RunUntil(Cue("one_more") - 0.5f);
        Assert.IsFalse(director.EarlyFell);
    }

    // ---- Point 2: everybody acts at once ----

    [UnityTest]
    public IEnumerator EverybodyActsInsideTheLine_NothingIsHeld_TheCuesKeepTheTablesTimes_AndRealStepsMoveTheSpot()
    {
        const string who = "everybody acts inside the line";
        trainee = Trainee.InsideTheLine;
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "this run waits");

        yield return RunUntil(Cue("step_on") + 0.3f);
        Vector3 spot = director.SpotLocal;
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 0.02f, "still on the start spot just after the `step_on` cue: nothing happens on the cue itself");
        yield return RunUntil(Cue("step_on") + ActDelay + 0.7f);
        // Slice 2 part B (walk mode): the step is the head at s >= 0.3, walked onto the plank; nothing carries the
        // trainee after it and the plank does not dip (was: a 0.3 m step, then a glide to s = 0.5 and a dip).
        Assert.AreEqual(ActionState.Done, StateOf("step_on"), "the trainee walked onto the plank (s >= 0.3) inside the line");
        Assert.Greater(Vector3.Dot(director.SpotLocal - spot, Vector3.forward), 0.3f, "the stay-in-place spot moved forward with the real walk");
        Assert.Less(Flat(director.SpotLocal - placement.HeadLocal).magnitude, 0.03f, "the spot is where the trainee stands now");
        yield return RunUntil(Cue("step_on") + ActDelay + settings.stepGlideDelay + 4.5f);
        Assert.AreEqual(guided.StepOnS + PastTheMark, placement.HeadS, 0.02f, "walk mode: the head stays where the trainee walked; no glide");
        Assert.AreEqual(0f, placement.Advance, 1e-4f, "walk mode: no glide");
        Assert.Less(dipBeforeStep, 1e-4f, "the plank does not dip before the foot lands");
        Assert.Less(dipAfterStep, 1e-4f, "walk mode: no dip under the step");

        yield return RunUntil(Cue("one_more") - 0.5f);
        foreach (string cue in Waiting)
        {
            Assert.AreEqual(ActionState.Done, StateOf(cue), $"the trainee did `{cue}` inside its line");
            Assert.AreEqual(0f, Get(cue).HeldSeconds, $"nothing was held for `{cue}`");
        }
        Assert.AreEqual(0f, timeline.TotalHeld, "everybody acts at once: TotalHeld is 0");

        spot = director.SpotLocal;
        yield return RunUntil(Cue("one_more") + ActDelay + 0.7f);
        Assert.AreEqual(ActionState.Done, StateOf("one_more"), "the trainee walked on to s >= 1.2 inside the `one_more` line");
        Assert.AreEqual(guided.OneMoreS - guided.StepOnS, Vector3.Dot(director.SpotLocal - spot, Vector3.forward), 0.03f, "the walk at `one_more` moves the spot (walk mode: from s = 0.35 to 1.25)");

        yield return TheFall(who, 0f);
        AssertNoProblems(who);
        Assert.AreEqual(0, holdFrames, "the film never held: each action was done inside its line");
        AssertTheClock(who, 0);
        foreach (var cue in CueTable.Defaults)
        {
            Assert.AreEqual(cue.time, gameAt[cue.name] - gameAt["intro"], 2f * OneFrame, $"`{cue.name}` comes when the recording has it: the film is no longer than the recording");
        }
        CollectionAssert.AreEqual(Every, completed, "Completed was raised once for each action, in the film's order");
        foreach (var state in completedAs) Assert.AreEqual(ActionState.Done, state, "each reads Done when Completed is raised");
        Assert.Less(flashBeforeFactory, 0.01f, "no lightning before the trainee looks at the factory");
        Assert.Greater(flashAfterFactory, 0.05f, "the lightning comes when the trainee looks at the factory");
        Assert.Less(maxDim, 0.01f, "two real steps the voice asked for, 0.6 m in all: the view never dims");

        yield return TheEnding(who);
    }

    // ---- Points 1, 2 and 7 between the two: acting only while the voice waits ----

    [UnityTest]
    public IEnumerator ActingOnlyInTheHolds_EachWaitEndsWithTheAction_AndTheFallStillComesAtKick()
    {
        const string who = "acting only in the holds";
        trainee = Trainee.InTheHold;
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "this run waits");

        yield return RunUntil(Cue("one_more") - 0.5f);
        float frame = OneFrame;
        // How long each action takes once the trainee starts it, seconds (the look around: 10 frames out, 18 back past 40).
        var takes = new Dictionary<string, float>
        {
            { "palm", 0.3f }, { "factory", 0.5f }, { "watch", 0.3f }, { "alone", 1.6f },
            { "must_cross", 0.5f }, { "plank", 0.5f }, { "step_on", 0f },
        };
        float sum = 0f;
        foreach (string cue in Waiting)
        {
            var action = Get(cue);
            Assert.AreEqual(ActionState.Done, action.State, $"`{cue}` was done {HoldDelay} s into its wait: Done, not Assisted");
            Assert.That(action.HeldSeconds, Is.InRange(HoldDelay - frame, HoldDelay + takes[cue] + 6f * frame),
                $"the film waited for `{cue}` until it was done ({HoldDelay} s and the {takes[cue]} s the action takes), not its whole limit of {action.limit} s");
            Assert.IsTrue(heldFor.Contains(cue), $"the clock was seen holding for `{cue}`");
            sum += action.HeldSeconds;
        }
        Assert.AreEqual(sum, timeline.TotalHeld, 0.01f, "TotalHeld is the sum of what was held for each action");
        Assert.Less(timeline.TotalHeld, guided.WorstCaseHold - 15f, "far less than the worst case");
        // Slice 2 part B (walk mode): no glide after the step (was: carried to s = 0.5).
        Assert.AreEqual(guided.StepOnS + PastTheMark, placement.HeadS, 0.02f, "walk mode: after the walk onto the plank in the wait the head stays where the trainee walked");
        float held = timeline.TotalHeld;

        yield return TheFall(who, held);
        AssertNoProblems(who);
        AssertTheClock(who, Waiting.Length);
        Assert.AreEqual(ActionState.Closed, StateOf("one_more"), "`one_more` never waits, so this trainee never did it: Closed");
        CollectionAssert.AreEqual(Waiting, completed, "Completed was raised once for each waiting action");
        foreach (var state in completedAs) Assert.AreEqual(ActionState.Done, state, "each reads Done when Completed is raised");
        Assert.Greater(flashAfterFactory, 0.05f, "the lightning comes when the trainee looks at the factory, here during the wait");
        Assert.Less(maxDim, 0.01f, "no fade or dim during the film");

        yield return TheEnding(who);
    }

    // ---- Point 5: the headset comes off during a wait ----

    [UnityTest]
    public IEnumerator HeadsetOff_DuringAWait_DoesNotUseUpTheLimit_AndBackOnTheFilmStillWaits()
    {
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        yield return RunUntilHolding("palm");
        int frames = 0;
        while (timeline.HeldFor < 3f && frames++ < 400)
        {
            EachFrame();
            yield return null;
        }
        Assert.IsTrue(timeline.Holding, "3 s into the wait for `palm` (limit 8 s) the film still waits");
        float heldFor = timeline.HeldFor, at = timeline.Time;

        director.HeadsetRemoved();
        // 400 frames: 22 s of film time at this speed had the clock run on, far more than the 5 s left of the limit.
        for (int i = 0; i < 400; i++) yield return null;
        Assert.IsTrue(director.Paused, "paused while the headset is off");
        Assert.AreEqual(at, timeline.Time, 1e-4f, "the clock stands still while the headset is off");
        Assert.AreEqual(heldFor, timeline.HeldFor, 1e-3f, "the wait's own timer stands still while the headset is off");
        Assert.AreEqual(ActionState.Open, StateOf("palm"), "the pause did not use up the limit: the film has not done `palm` itself");
        Assert.AreEqual(0, completed.Count, "nothing completed while the headset was off");

        director.HeadsetPutOn(20f);
        Assert.IsFalse(director.Paused, "the headset is back on");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "back within 60 s: the run goes on");
        Assert.IsTrue(timeline.Holding, "putting the headset back on does not end the wait");
        for (int i = 0; i < 5; i++)
        {
            EachFrame();
            yield return null;
        }
        Assert.IsTrue(timeline.Holding, "a few frames later the film still waits: 5 s of the limit are left");
        Assert.AreEqual(at, timeline.Time, 1e-4f, "and the clock has not moved");
        Assert.AreEqual(ActionState.Open, StateOf("palm"), "`palm` is still open");

        yield return RunWhileHolding();
        Assert.AreEqual(ActionState.Assisted, StateOf("palm"), "nobody did it: after the rest of the limit the film does it itself");
        Assert.AreEqual(Get("palm").limit, Get("palm").HeldSeconds, OneFrame + 1e-3f, "the film waited its whole 8 s; the time with the headset off is not part of it");
        yield return RunUntil(Cue("factory") + 0.2f);
        Assert.AreEqual(Cue("factory"), filmAt["factory"], 1e-3f, "the next cue comes at the table's time on the film clock");
        Assert.AreEqual(ActionState.Open, StateOf("factory"), "and its window opens");
        AssertNoProblems("headset off during a wait");
    }

    [UnityTest]
    public IEnumerator HeadsetOff_NothingTheTraineeDoesCounts()
    {
        // The contract is silent here; the doc comment of GuidedActions.Step says detection runs "only while the clock
        // runs or holds (not paused)".
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        yield return RunUntil(Cue("palm") + 0.5f);
        Assert.AreEqual(ActionState.Open, StateOf("palm"), "the window of `palm` is open");
        float at = timeline.Time;

        director.HeadsetRemoved();
        RightPalmUp();
        for (int i = 0; i < 100; i++) yield return null;
        Assert.AreEqual(at, timeline.Time, 1e-4f, "the clock stands still while the headset is off");
        Assert.AreEqual(ActionState.Open, StateOf("palm"), "a palm held up while the film is paused does not count");
        Assert.AreEqual(0, completed.Count, "nothing completed while the headset was off");

        director.HeadsetPutOn(10f);
        for (int i = 0; i < 36; i++)
        {
            Watch();
            RightPalmUp();
            yield return null;
        }
        Assert.AreEqual(ActionState.Done, StateOf("palm"), "with the film running again the same palm, held 2 s, counts");
        Assert.Less(timeline.Time, HoldPoint("palm"), "test timing: still inside the `palm` line");
    }

    [UnityTest]
    public IEnumerator HeadsetOff_DuringAWait_ForMoreThan60s_ReturnsToIdle_AndTheNextRunWaitsAgainInFull()
    {
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        yield return RunUntilHolding("palm");
        for (int i = 0; i < 18; i++)
        {
            EachFrame();
            yield return null;
        }
        Assert.Greater(timeline.TotalHeld, 0.5f, "a second into the wait for `palm`");

        director.HeadsetRemoved();
        for (int i = 0; i < 30; i++) yield return null;
        director.HeadsetPutOn(settings.pauseResumeWindow + 1f);
        AssertEverythingReadsReset("headset off for more than 60 s during a wait");
        Assert.AreEqual(Speed, Time.timeScale, 1e-4f, "time scale restored");
        AssertNoProblems("first run");

        // The next trainee: the same film from the start, and the voice waits for them the whole limit again.
        head.localRotation = Quaternion.identity;
        rightTracked = leftTracked = false;
        ClearRecords();
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "the next run waits too");
        yield return RunUntil(Cue("palm") - 0.5f);
        foreach (var action in guided.Actions) Assert.AreEqual(ActionState.Pending, action.State, $"next run: `{action.cue}` is Pending before the first window");
        yield return RunUntil(Cue("palm") + 0.3f);
        Assert.AreEqual(ActionState.Open, StateOf("palm"), "next run: `palm` opens at its cue");
        yield return RunUntilHolding("palm");
        Assert.Less(timeline.TotalHeld, 2f * OneFrame, "next run: nothing held before the first wait");
        yield return RunWhileHolding();
        Assert.AreEqual(ActionState.Assisted, StateOf("palm"), "next run: nobody did `palm`, the film did");
        Assert.AreEqual(Get("palm").limit, Get("palm").HeldSeconds, OneFrame + 1e-3f, "next run: the whole limit, nothing left over from the run before");

        // The trainer restarts during a wait: the same reset.
        yield return RunUntilHolding("factory");
        director.GoIdle();
        AssertEverythingReadsReset("trainer restart during a wait");
        AssertNoProblems("second run");
    }

    // ---- Points 4 and 7: nothing the trainee does from `one_more` on moves the clock or the fall ----

    [UnityTest]
    public IEnumerator AfterOneMore_WhateverTheTraineeTries_NothingWaits_NoCueMoves_AndTheFallComesAtKick()
    {
        const string who = "everything tried after one_more";
        trainee = Trainee.TriesEverythingAfterOneMore;
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "this run waits");
        yield return RunUntil(Cue("one_more") - 0.5f);
        foreach (string cue in Waiting) Assert.AreEqual(ActionState.Assisted, StateOf(cue), $"before `one_more` this trainee did nothing: `{cue}` was assisted");
        string before = StatesOf(Waiting);
        float held = timeline.TotalHeld;
        int raised = completed.Count;

        // From here: a real step inside the `one_more` line, then both hands, all three gazes and looks around over
        // and over, a step back at `sway`, a lunge forward at `jolt`.
        yield return TheFall(who, held);
        AssertNoProblems(who);
        AssertTheClock(who, Waiting.Length);
        Assert.IsTrue(stepped.Contains("back") && stepped.Contains("lunge"), "test: the trainee did step back and lunge");
        Assert.AreEqual(before, StatesOf(Waiting), "the actions whose windows are over stay as they were");
        Assert.AreEqual(ActionState.Done, StateOf("one_more"), "the real step inside the `one_more` line is Done");
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, "but nothing was held for it");
        Assert.AreEqual(raised + 1, completed.Count, "Completed was raised for `one_more` and for nothing else");
        Assert.AreEqual("one_more", completed[completed.Count - 1], "Completed was raised for `one_more`");

        yield return TheEnding(who);
    }

    // ---- The switch (contract: Switch, and "VoiceWaits is fixed at the start of a run") ----

    IEnumerator TheFixedFilmPlays(string why)
    {
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        Assert.IsFalse(director.VoiceWaits, $"{why}: this run does not wait");
        yield return RunUntil(Cue("step_on") + 5f);
        Assert.AreEqual(0, holdFrames, $"{why}: the film never holds");
        Assert.AreEqual(0f, timeline.TotalHeld, $"{why}: TotalHeld stays 0");
        Assert.AreEqual(settings.glide1Target, placement.HeadS, 0.02f, $"{why}: glide 1 comes on the `step_on` cue, as in the fixed film");
        foreach (string cue in new[] { "palm", "factory", "watch", "alone", "harness", "must_cross", "plank", "step_on" })
        {
            Assert.AreEqual(Cue(cue), filmAt[cue], 1e-3f, $"{why}: `{cue}` at the table's time on the film clock");
            Assert.AreEqual(Cue(cue), gameAt[cue] - gameAt["intro"], 2f * OneFrame, $"{why}: `{cue}` comes when the recording has it");
        }
        AssertNoProblems(why);
    }

    [UnityTest]
    public IEnumerator SettingFixedFilm_WithGuidedActionsThere_NothingWaits()
    {
        settings.interaction = InteractionModel.FixedFilm;
        yield return TheFixedFilmPlays("FixedFilm with a GuidedActions");
    }

    [UnityTest]
    public IEnumerator SettingVoiceWaits_WithoutGuidedActions_TheFixedFilmPlays()
    {
        director.Actions = null;
        yield return TheFixedFilmPlays("VoiceWaits without a GuidedActions");
    }

    [UnityTest]
    public IEnumerator TheSwitch_IsFixedAtTheStartOfARun()
    {
        trainee = Trainee.NeverActs;
        yield return WaitForRun();
        Assert.IsTrue(director.VoiceWaits, "started as VoiceWaits");
        yield return RunUntil(5f);
        settings.interaction = InteractionModel.FixedFilm;
        yield return RunUntilHolding("palm");
        Assert.IsTrue(director.VoiceWaits, "changing the setting during a run does not change that run");
        yield return RunWhileHolding();
        Assert.AreEqual(ActionState.Assisted, StateOf("palm"), "the run goes on waiting as it started");
        Assert.AreEqual(Get("palm").limit, Get("palm").HeldSeconds, OneFrame + 1e-3f, "for the whole limit");
    }
}
