// Edit mode acceptance checks of the guided actions (docs/INTERACTION_PLAN.md, "Build contract, slice 1"), written from
// the contract's text by someone who did not write the code: the action table, the clock's gates as GuidedActions
// uses them, every detection just inside and just outside its limits and outside its window, and the rule that
// nothing waits from `one_more` on.
// No scene and no frames: the clock and the detection are stepped by hand (CueTimeline.Tick, GuidedActions.Step), the
// head is a transform the test moves, the hands are the two overrides. Whole runs through FilmDirector are in the
// play mode suite (GuidedFilmTests).
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class GuidedActionsTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    /// <summary>The trainee who acts only while the voice waits starts this long into each wait, seconds.</summary>
    const float HoldDelay = 2f;

    static readonly string[] Waiting = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on" };
    static readonly string[] Every = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on", "one_more" };

    enum Trainee { NeverActs, InsideTheLine, InTheHold }

    readonly List<Object> created = new List<Object>();
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    Transform rig, head, factory, farSide, plankTarget;
    /// <summary>Where the head rests in the rig; a real step moves it.</summary>
    Vector3 home;
    /// <summary>The head's yaw in the rig while it is turned by hand, degrees.</summary>
    float yaw;
    bool rightTracked, leftTracked;
    HandFrame rightFrame, leftFrame;
    /// <summary>Runs between the clock's tick and the detection's step of every frame.</summary>
    System.Action afterTick;

    readonly List<string> cues = new List<string>();
    readonly List<float> cueTimes = new List<float>();
    readonly List<string> opened = new List<string>();
    readonly List<float> openedAt = new List<float>();
    readonly List<string> completed = new List<string>();
    readonly List<ActionState> completedAs = new List<ActionState>();
    readonly List<float> completedAt = new List<float>();
    readonly Dictionary<string, int> heldFrames = new Dictionary<string, int>();
    readonly HashSet<string> stepped = new HashSet<string>();
    bool sweeping;
    float sweepBase;
    int sweepLeg;

    [SetUp]
    public void SetUp()
    {
        cues.Clear(); cueTimes.Clear(); opened.Clear(); openedAt.Clear();
        completed.Clear(); completedAs.Clear(); completedAt.Clear();
        heldFrames.Clear(); stepped.Clear();
        afterTick = null;
        sweeping = false;

        table = CueTable.CreateDefault();
        created.Add(table);
        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;
        timeline.CueFired += cue => { cues.Add(cue); cueTimes.Add(timeline.Time); };

        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        home = new Vector3(0f, EyeHeight, 0f);
        head.localPosition = home;

        // The three things to look at stand far apart, and far from a level gaze straight ahead, so that a head at
        // rest looks at none of them: the factory behind the left shoulder, the far side behind the right one, the
        // plank ahead and steeply down.
        Vector3 eyes = home;
        factory = Spot("FactoryTarget", eyes + Direction(-110f, 10f) * 100f);
        farSide = Spot("FarSideTarget", eyes + Direction(110f, -10f) * 7f);
        plankTarget = Spot("PlankTarget", new Vector3(0f, 0f, 1.6f));

        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factory;
        guided.FarSideTarget = farSide;
        guided.PlankTarget = plankTarget;
        // These tests are slice 1's: limits and assist (slice 2 waits forever by default).
        var slice1 = ScriptableObject.CreateInstance<PrototypeSettings>();
        slice1.waitForever = false;
        created.Add(slice1);
        guided.Settings = slice1;
        guided.RightHandOverride = () => (rightTracked, rightFrame);
        guided.LeftHandOverride = () => (leftTracked, leftFrame);
        guided.Opened += action => { opened.Add(action.cue); openedAt.Add(timeline.Time); };
        guided.Completed += action => { completed.Add(action.cue); completedAs.Add(action.State); completedAt.Add(timeline.Time); };
        Rest();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) Object.DestroyImmediate(o);
        created.Clear();
    }

    // ---- The stand-in world and its clock ----

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    Transform Spot(string name, Vector3 at)
    {
        var go = new GameObject(name);
        created.Add(go);
        go.transform.position = at;
        return go.transform;
    }

    /// <summary>Unit vector at the given yaw (right positive) and pitch (up positive), degrees.</summary>
    static Vector3 Direction(float yawDegrees, float pitchUp) => Quaternion.Euler(-pitchUp, yawDegrees, 0f) * Vector3.forward;

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    ActionState State(string cue) => Get(cue).State;

    static float LeadOf(GuidedAction action) => action.lead > 0f ? action.lead : GuidedActions.HoldLead;

    /// <summary>Where the film holds for an action: its lead before its `until` cue (contract: 0 means HoldLead).</summary>
    float HoldPoint(GuidedAction action) => Cue(action.until) - LeadOf(action);
    float HoldPoint(string cue) => HoldPoint(Get(cue));

    GuidedAction OpenAction()
    {
        foreach (var action in guided.Actions)
        {
            if (action.State == ActionState.Open) return action;
        }
        return null;
    }

    string States(string except = null)
    {
        var parts = new List<string>();
        foreach (var action in guided.Actions)
        {
            if (action.cue != except) parts.Add($"{action.cue}={action.State}");
        }
        return string.Join(" ", parts);
    }

    int Raised(string cue)
    {
        int count = 0;
        foreach (var name in completed)
        {
            if (name == cue) count++;
        }
        return count;
    }

    /// <summary>The start of a run as the film does it: the clock from 0, the actions reset and their gates asked for.</summary>
    void StartRun()
    {
        timeline.Play();
        guided.Begin(timeline, table);
    }

    /// <summary>One frame at 72 Hz: the clock, then the detection.</summary>
    void Frame()
    {
        timeline.Tick(Dt);
        afterTick?.Invoke();
        guided.Step(Dt);
    }

    void RunFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) Frame();
    }

    /// <summary>Steps frames until the film clock reaches the given time; the waits on the way take their own time.</summary>
    void RunTo(float filmTime)
    {
        int frames = 0;
        while (timeline.Time < filmTime - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"the clock never reached {filmTime:0.00} s: it stands at {timeline.Time:0.00} s (holding: {timeline.Holding}; {States()})");
            Frame();
        }
    }

    /// <summary>Steps frames until the film waits, and checks that it waits for this action at the end of its line.</summary>
    void RunToHold(string cue)
    {
        int frames = 0;
        while (!timeline.Holding)
        {
            if (frames++ > 40000) Assert.Fail($"the film never waited for `{cue}`: the clock is at {timeline.Time:0.00} s ({States()})");
            Frame();
        }
        Assert.AreEqual(HoldPoint(cue), timeline.Time, 1e-4f, $"the film waits for `{cue}` at the end of its line, its lead before `{Get(cue).until}`");
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}` is still open while the film waits for it");
    }

    /// <summary>Runs with the trainee at rest until just after the action's cue and checks that its window is open.</summary>
    void OpenWindow(string cue)
    {
        Rest();
        RunTo(Cue(cue) + 0.1f);
        Assert.AreEqual(ActionState.Open, State(cue), $"the window of `{cue}` is open 0.1 s after its cue");
        Assert.IsFalse(timeline.Holding, $"the film does not wait at the start of the `{cue}` line");
    }

    void AssertCueAt(string cue)
    {
        int first = cues.IndexOf(cue), last = cues.LastIndexOf(cue);
        Assert.GreaterOrEqual(first, 0, $"the cue `{cue}` fired");
        Assert.AreEqual(first, last, $"the cue `{cue}` fired once only");
        Assert.AreEqual(Cue(cue), cueTimes[first], 1e-4f, $"`{cue}` fires at the table's time on the film clock");
    }

    void AssertEveryCueOnTheTable(string who)
    {
        Assert.AreEqual(CueTable.Defaults.Length, cues.Count, $"{who}: every cue of the table fired once ({string.Join(" ", cues)})");
        for (int i = 0; i < cues.Count; i++)
        {
            Assert.AreEqual(CueTable.Defaults[i].name, cues[i], $"{who}: the cues come in the table's order");
            Assert.AreEqual(CueTable.Defaults[i].time, cueTimes[i], 1e-4f, $"{who}: `{cues[i]}` fires at the table's time on the film clock");
        }
    }

    // ---- The simulated trainee ----

    /// <summary>Head level and straight ahead at its place, no hands in view.</summary>
    void Rest()
    {
        yaw = 0f;
        sweeping = false;
        head.localRotation = Quaternion.identity;
        head.localPosition = home;
        rightTracked = leftTracked = false;
    }

    void NoHands() => rightTracked = leftTracked = false;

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

    /// <summary>The right hand held out in front, its palm tilted the given angle away from straight up.</summary>
    void RightPalm(float tiltFromUp)
    {
        rightTracked = true;
        rightFrame = Hand(true, head.position + new Vector3(0.25f, -0.35f, 0.3f), Quaternion.AngleAxis(tiltFromUp, Vector3.forward));
        Assert.AreEqual(tiltFromUp, Vector3.Angle(rightFrame.PalmNormal, Vector3.up), 0.1f, "test pose: the palm's angle from straight up");
    }

    void LeftPalmUp()
    {
        leftTracked = true;
        leftFrame = Hand(false, head.position + new Vector3(-0.25f, -0.35f, 0.3f), Quaternion.identity);
        Assert.Less(Vector3.Angle(leftFrame.PalmNormal, Vector3.up), 0.1f, "test pose: left palm up");
    }

    /// <summary>
    /// A wrist raised in front of the face: the given distance from the eyes, the given angle below the line of
    /// sight, the forearm across the chest. The back of the hand (where the watch sits) faces the eyes unless
    /// palmToEyes.
    /// </summary>
    void WristAt(bool right, float distance, float offAxis, bool palmToEyes = false)
    {
        Vector3 direction = head.rotation * (Quaternion.AngleAxis(offAxis, Vector3.right) * Vector3.forward);
        Vector3 wrist = head.position + direction * distance;
        Quaternion pose = head.rotation * Quaternion.LookRotation(Vector3.right, palmToEyes ? Vector3.back : Vector3.forward);
        var frame = Hand(right, wrist, pose);
        if (right) { rightTracked = true; rightFrame = frame; }
        else { leftTracked = true; leftFrame = frame; }
        Assert.AreEqual(distance, Vector3.Distance(frame.Wrist, head.position), 1e-3f, "test pose: the wrist's distance from the eyes");
        Assert.AreEqual(offAxis, Vector3.Angle(head.forward, frame.Wrist - head.position), 0.1f, "test pose: the wrist's angle from the view");
    }

    /// <summary>Turns the head at once to face the target, or the given angle off it (above or below it, or to its side).</summary>
    void LookAt(Transform target, float off = 0f, bool sideways = false)
    {
        Vector3 to = (target.position - head.position).normalized;
        Vector3 level = Vector3.Cross(Vector3.up, to).normalized;
        Vector3 axis = sideways ? Vector3.Cross(to, level) : level;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(off, axis) * to);
        Assert.AreEqual(off, Vector3.Angle(head.forward, target.position - head.position), 0.1f, $"test pose: the gaze's angle from {target.name}");
    }

    /// <summary>Turns the head to the given yaw three degrees a frame, as a head turns, stepping the film as it goes.</summary>
    void TurnHeadTo(float target)
    {
        while (!Mathf.Approximately(yaw, target))
        {
            yaw = Mathf.MoveTowards(yaw, target, 3f);
            head.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Frame();
        }
    }

    /// <summary>One frame of the trainee doing what the given action asks, well inside its limits.</summary>
    void Perform(GuidedAction action)
    {
        switch (action.cue)
        {
            case "palm": RightPalm(0f); break;
            case "factory": LookAt(factory); break;
            case "watch": WristAt(false, 0.3f, 15f); break;
            case "alone":
                // 50 degrees to one side, then 50 to the other, from where the head was.
                if (!sweeping) { sweeping = true; sweepBase = yaw; sweepLeg = 0; }
                float target = sweepBase + (sweepLeg == 0 ? 50f : -50f);
                yaw = Mathf.MoveTowards(yaw, target, 3f);
                if (Mathf.Approximately(yaw, target)) sweepLeg = 1;
                head.localRotation = Quaternion.Euler(0f, yaw, 0f);
                break;
            case "must_cross": LookAt(farSide); break;
            case "plank": LookAt(plankTarget); break;
            case "step_on":
            case "one_more":
                if (stepped.Add(action.cue))
                {
                    home += Vector3.forward * 0.3f;
                    head.localPosition = home;
                }
                break;
        }
    }

    /// <summary>
    /// One frame of a trainee trying everything in turn, each for phaseFrames frames: the three gazes, a look left and
    /// right, a step out and back, with the right palm up and the left wrist at the face the whole time. `skip`
    /// leaves one action out (and, for `alone`, the gaze that would make the head look both ways).
    /// </summary>
    void TryEverything(int frame, int phaseFrames, string skip = null)
    {
        int phase = frame / phaseFrames % 5;
        float u = frame % phaseFrames / (float)phaseFrames;
        head.localPosition = home;
        head.localRotation = Quaternion.identity;
        switch (phase)
        {
            case 0: if (skip != "factory") LookAt(factory); break;
            case 1: if (skip != "must_cross" && skip != "alone") LookAt(farSide); break;
            case 2: if (skip != "plank") LookAt(plankTarget); break;
            case 3: if (skip != "alone") head.localRotation = Quaternion.Euler(0f, 60f * Mathf.Sin(u * 2f * Mathf.PI), 0f); break;
            case 4: if (skip != "step_on" && skip != "one_more" && u < 0.5f) head.localPosition = home + Vector3.forward * 0.3f; break;
        }
        NoHands();
        if (skip != "palm") RightPalm(0f);
        if (skip != "watch") WristAt(false, 0.3f, 15f);
    }

    void TryEverythingFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int f = 0; f < frames; f++)
        {
            TryEverything(f, 72);
            Frame();
        }
        Rest();
    }

    /// <summary>
    /// Runs the film with one kind of trainee until the clock reaches `until`; returns the frames it took. The trainee
    /// who acts inside the line starts half a second after each cue; the one who acts in the hold starts HoldDelay
    /// into each wait; both go back to rest as soon as the action is over.
    /// </summary>
    int RunFilm(Trainee who, float until)
    {
        int frames = 0;
        while (timeline.Time < until - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"the clock never reached {until:0.00} s: it stands at {timeline.Time:0.00} s (holding: {timeline.Holding}; {States()})");
            GuidedAction open = OpenAction();
            bool act = open != null &&
                       (who == Trainee.InsideTheLine ? timeline.Time >= Cue(open.cue) + 0.5f
                                                     : who == Trainee.InTheHold && timeline.Holding && timeline.HeldFor >= HoldDelay);
            if (act) Perform(open);
            else Rest();
            Frame();
        }
        return frames;
    }

    /// <summary>After each tick: while the film waits, it waits for the one open action, at that action's hold point.</summary>
    void WatchTheHold()
    {
        if (!timeline.Holding) return;
        GuidedAction open = OpenAction();
        if (open == null) Assert.Fail($"the film holds at {timeline.Time:0.00} s but no action is open ({States()})");
        Assert.IsTrue(open.waits, $"the film holds at {timeline.Time:0.00} s for `{open.cue}`, which does not wait");
        Assert.AreEqual(HoldPoint(open), timeline.Time, 1e-4f, $"while the film waits for `{open.cue}` the clock stands exactly at the end of that line");
        Assert.Less(timeline.Time, Cue("one_more"), "nothing waits at or after `one_more`");
        heldFrames.TryGetValue(open.cue, out int count);
        heldFrames[open.cue] = count + 1;
    }

    static void SetPrivate(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name} has the serialized field `{field}` the contract names");
        f.SetValue(target, value);
    }

    // ---- The action table (contract: the table, points 3 and 4) ----

    [Test]
    public void Table_HasTheEightActionsOfTheContract_WithTheirCuesLimitsAndWaits()
    {
        var expected = new (string cue, string until, bool waits, float limit)[]
        {
            ("palm", "factory", true, 8f),
            ("factory", "watch", true, 6f),
            ("watch", "alone", true, 8f),
            ("alone", "harness", true, 6f),
            // Slice 3, W3 added this row (harness, window to `nobody`, hold point 41.1 s, 8 s in slice 1 mode).
            ("harness", "nobody", true, 8f),
            ("must_cross", "plank", true, 6f),
            ("plank", "step_on", true, 6f),
            ("step_on", "nobody", true, 6f),
            ("one_more", "cant_stop", false, 0f),
        };
        var lists = new (string name, IReadOnlyList<GuidedAction> actions)[]
        {
            ("GuidedActions.DefaultActions()", GuidedActions.DefaultActions()),
            ("a new GuidedActions component", guided.Actions),
        };
        foreach (var (name, actions) in lists)
        {
            // Slice 3, W3: nine rows now, the eight of slice 1 and `harness` (`dirty` stayed in the harness lines).
            Assert.AreEqual(expected.Length, actions.Count, $"{name}: the eight actions of slice 1 and `harness` of slice 3, no more");
            foreach (var row in expected)
            {
                GuidedAction found = null;
                foreach (var action in actions)
                {
                    if (action.cue == row.cue) found = action;
                }
                Assert.IsNotNull(found, $"{name}: an action that opens at `{row.cue}`");
                Assert.AreEqual(row.until, found.until, $"{name}: `{row.cue}` lasts until `{row.until}`");
                Assert.AreEqual(row.waits, found.waits, $"{name}: `{row.cue}` {(row.waits ? "waits" : "does not wait")}");
                Assert.AreEqual(row.limit, found.limit, 1e-4f, $"{name}: `{row.cue}` holds {row.limit} s at most");
                Assert.IsFalse(float.IsNaN(table.TimeOf(found.cue)), $"{name}: the cue table has `{found.cue}`");
                Assert.IsFalse(float.IsNaN(table.TimeOf(found.until)), $"{name}: the cue table has `{found.until}`");
            }
        }
        foreach (var action in GuidedActions.DefaultActions())
        {
            Assert.AreEqual(ActionState.Pending, action.State, $"`{action.cue}` starts Pending");
            Assert.AreEqual(0f, action.HeldSeconds, $"`{action.cue}` starts with nothing held");
        }
        Assert.AreSame(guided.Actions[0], guided.Find(guided.Actions[0].cue), "Find gives the action of that cue");
    }

    [Test]
    public void Table_HoldPoints_FactoryAloneAndStepOnHaveTheirMeasuredLeads_TheOthersUseHoldLead()
    {
        // Contract: "`factory` holds 0.28 s, `alone` 0.30 s and `step_on` 0.33 s before" (read as: the action of that
        // cue holds that long before its own `until` cue); "0 means HoldLead", 0.15 s.
        Assert.AreEqual(0.15f, GuidedActions.HoldLead, 1e-5f, "HoldLead");
        var expected = new Dictionary<string, float>
        {
            { "palm", 0.15f }, { "factory", 0.28f }, { "watch", 0.15f }, { "alone", 0.30f },
            { "must_cross", 0.15f }, { "plank", 0.15f }, { "step_on", 0.33f },
        };
        foreach (var pair in expected)
        {
            Assert.AreEqual(pair.Value, LeadOf(Get(pair.Key)), 1e-4f, $"`{pair.Key}` holds {pair.Value} s before `{Get(pair.Key).until}`");
        }
    }

    [Test]
    public void WorstCaseHold_IsTheSumOfTheWaitingLimits_46s_WithinTheMinuteOfTheVision()
    {
        float sum = 0f;
        foreach (var action in guided.Actions)
        {
            // Slice 3, W3: `harness` is offered only with a harness to take; this fixture has none, so it does not wait
            // and is not in the sum (with one it adds 8 s: 54 s, Slice3HarnessTests).
            if (action.waits && guided.Offered(action)) sum += action.limit;
        }
        Assert.AreEqual(sum, guided.WorstCaseHold, 1e-4f, "WorstCaseHold is the sum of `limit` over the waiting actions");
        Assert.AreEqual(46f, guided.WorstCaseHold, 1e-4f, "slice 1 can wait 46 s at most");
        Assert.LessOrEqual(guided.WorstCaseHold, 65f, "at most 65 s of waiting (VISION: about a minute)");
        Assert.LessOrEqual(guided.WorstCaseHold + 8f + 8f, 65f, "and still at most 65 s with the harness slice's two waits of 8 s");
    }

    [Test]
    public void Table_NoActionWaitsAtOrAfterOneMore_AndEveryHoldPointLiesInsideItsOwnLine()
    {
        float oneMore = Cue("one_more");
        foreach (var action in guided.Actions)
        {
            float opens = Cue(action.cue), until = Cue(action.until);
            Assert.Less(opens, until, $"`{action.cue}` opens before `{action.until}`");
            if (opens >= oneMore) Assert.IsFalse(action.waits, $"`{action.cue}` opens at or after `one_more`: it must not wait");
            if (!action.waits) continue;
            float hold = HoldPoint(action);
            Assert.Less(hold, oneMore, $"the hold point of `{action.cue}` ({hold} s) comes before `one_more` ({oneMore} s)");
            Assert.Greater(hold, opens, $"the hold point of `{action.cue}` comes after its own cue");
            Assert.Less(hold, until, $"the hold point of `{action.cue}` comes before the next line starts at `{action.until}`");
        }
    }

    /// <summary>The table was broken before this call: Begin has to say so, leave that gate out and keep the others.</summary>
    void AssertTheGateIsRefused(string what, float heldByTheOthers)
    {
        int errors = 0;
        Application.LogCallback count = (message, stack, type) => { if (type == LogType.Error) errors++; };
        Application.logMessageReceived += count;
        LogAssert.Expect(LogType.Error, new Regex(".+"));
        try { StartRun(); }
        finally { Application.logMessageReceived -= count; }
        Assert.GreaterOrEqual(errors, 1, $"{what}: Begin refuses it with an error log");

        float oneMore = Cue("one_more"), end = Cue("end") + 0.5f;
        RunTo(oneMore - 0.2f);
        float held = timeline.TotalHeld, from = timeline.Time;
        Assert.AreEqual(heldByTheOthers, held, 7f * Dt + 1e-3f, $"{what}: the other waiting actions keep their gates");
        int frames = 0;
        while (timeline.Time < end - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"{what}: the clock is stuck at {timeline.Time:0.00} s");
            Frame();
            if (timeline.Holding) Assert.Fail($"{what}: the film holds at {timeline.Time:0.00} s, at or after `one_more` ({oneMore} s); that gate was to be refused");
        }
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, $"{what}: nothing was held from `one_more` to the end");
        Assert.AreEqual(end - from, frames * Dt, 2f * Dt, $"{what}: from `one_more` to the end the clock is the recording's");
        AssertCueAt("kick");
    }

    [Test]
    public void Begin_RefusesOneMoreMadeToWait_WithAnErrorLog_AndAddsNoGateForIt()
    {
        var oneMore = Get("one_more");
        oneMore.waits = true;
        oneMore.limit = 6f;
        AssertTheGateIsRefused("`one_more` set to wait", 46f);
        Assert.AreNotEqual(ActionState.Assisted, oneMore.State, "the film never waited for `one_more`, so it was not Assisted");
        Assert.AreEqual(0f, oneMore.HeldSeconds, 1e-5f, "no time was held for `one_more`");
    }

    [Test]
    public void Begin_RefusesAHoldPointMovedPastOneMore_WithAnErrorLog_AndAddsNoGateForIt()
    {
        // `step_on` now lasts until `sway` (103.9 s): its hold point would come after `one_more` (97.6 s).
        var stepOn = Get("step_on");
        stepOn.until = "sway";
        AssertTheGateIsRefused("`step_on` made to hold just before `sway`", 46f - stepOn.limit);
        Assert.AreEqual(0f, stepOn.HeldSeconds, 1e-5f, "no time was held for `step_on`");
    }

    // ---- The clock and the gates (contract: Clock, Actions; points 1, 2, 4, 5, 7) ----

    [Test]
    public void NobodyActs_TheFilmWaitsAtTheEndOfEachLineForItsLimit_ThenDoesItItself()
    {
        afterTick = WatchTheHold;
        StartRun();
        foreach (var action in guided.Actions) Assert.AreEqual(ActionState.Pending, action.State, $"`{action.cue}` is Pending until its cue");
        float until = Cue("end") + 1f;
        int frames = RunFilm(Trainee.NeverActs, until);

        float frame = Dt + 1e-3f;
        foreach (string cue in Waiting)
        {
            var action = Get(cue);
            Assert.AreEqual(ActionState.Assisted, action.State, $"nobody did `{cue}`: the film waited and then did it itself");
            Assert.AreEqual(action.limit, action.HeldSeconds, frame, $"the film waited the whole limit of `{cue}`, within a frame");
            heldFrames.TryGetValue(cue, out int held);
            Assert.AreEqual(action.limit, held * Dt, 3f * Dt, $"the clock stood still for the limit of `{cue}`");
        }
        Assert.AreEqual(ActionState.Closed, State("one_more"), "`one_more` does not wait: not done, its window is just over (Closed)");
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, 1e-5f, "nothing was held for `one_more`");
        Assert.AreEqual(guided.WorstCaseHold, timeline.TotalHeld, frame, "nobody acts: TotalHeld equals WorstCaseHold within a frame");
        Assert.IsFalse(timeline.Holding, "nothing holds at the end");

        CollectionAssert.AreEqual(Waiting, completed, "Completed was raised once for each waiting action, in the film's order, and not for `one_more`");
        for (int i = 0; i < completed.Count; i++)
        {
            Assert.AreEqual(ActionState.Assisted, completedAs[i], $"`{completed[i]}` reads Assisted when Completed is raised");
            Assert.AreEqual(HoldPoint(completed[i]), completedAt[i], 1e-4f, $"`{completed[i]}` is assisted with the clock still at the end of its line");
        }
        CollectionAssert.AreEqual(Every, opened, "Opened was raised once for each action, in the film's order");
        for (int i = 0; i < opened.Count; i++)
        {
            Assert.AreEqual(Cue(opened[i]), openedAt[i], frame, $"the window of `{opened[i]}` opens at its cue");
        }
        AssertEveryCueOnTheTable("nobody acts");
        Assert.AreEqual(until + guided.WorstCaseHold, frames * Dt, 9f * Dt,
            "the longest run is the recording plus the sum of the limits");
    }

    [Test]
    public void TheLimitRunsOut_OnTheClockAlone_WithoutStepEverBeingCalled()
    {
        // Contract: "The limit is counted on the clock's own hold timer (HeldFor), so it runs out without Step being
        // called", and "AdvanceTo obeys gates too". Here nothing ever calls GuidedActions.Step.
        StartRun();
        timeline.AdvanceTo(Cue("end") + 10f);
        Assert.IsTrue(timeline.Holding, "one jump of the clock to the end stops at the first closed gate");
        Assert.AreEqual(HoldPoint("palm"), timeline.Time, 1e-4f, "which is the end of the `palm` line");
        Assert.AreEqual(ActionState.Open, State("palm"), "`palm` is open while the film waits for it");

        float until = Cue("end") + 1f;
        int frames = 0;
        while (timeline.Time < until - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"without Step the clock is stuck at {timeline.Time:0.00} s (holding: {timeline.Holding}; {States()})");
            timeline.Tick(Dt);
        }
        foreach (string cue in Waiting)
        {
            Assert.AreEqual(ActionState.Assisted, State(cue), $"`{cue}` is assisted when its limit runs out on the clock, without Step");
            Assert.AreEqual(Get(cue).limit, Get(cue).HeldSeconds, 2f * Dt, $"the film waited the limit of `{cue}`");
        }
        Assert.AreEqual(guided.WorstCaseHold, timeline.TotalHeld, 8f * Dt, "all seven waits ran their limits");
        AssertEveryCueOnTheTable("clock only");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Begin_MayComeBeforeOrAfterPlay_TheFilmWaitsEitherWay(bool beginFirst)
    {
        if (beginFirst)
        {
            guided.Begin(timeline, table);
            timeline.Play();
        }
        else
        {
            timeline.Play();
            guided.Begin(timeline, table);
        }
        RunTo(Cue("palm") - 0.2f);
        Assert.AreEqual(ActionState.Pending, State("palm"), "`palm` is Pending before its cue");
        RunTo(Cue("palm") + 0.1f);
        Assert.AreEqual(ActionState.Open, State("palm"), "`palm` opens at its cue");
        RunToHold("palm");
        RunFor(1f);
        Assert.IsTrue(timeline.Holding, "still waiting a second later");
        Assert.AreEqual(1f, timeline.HeldFor, 3f * Dt, "HeldFor counts the wait");
        Assert.AreEqual(HoldPoint("palm"), timeline.Time, 1e-4f, "the clock does not move in a wait");
    }

    [Test]
    public void DoneInsideItsLine_ThereIsNoHoldAtAll_AndTheNextCueComesAtTheTablesTime()
    {
        afterTick = () => { if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s although `palm` was done inside its line"); };
        StartRun();
        OpenWindow("palm");
        RightPalm(0f);
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Done, State("palm"), "the right palm was up for half a second inside the line");
        Assert.AreEqual(1, Raised("palm"), "Completed was raised once");
        Assert.AreEqual(ActionState.Done, completedAs[0], "`palm` reads Done when Completed is raised");
        Assert.Less(completedAt[0], HoldPoint("palm"), "it was done before the end of the line");
        NoHands();
        int frames = 0;
        float from = timeline.Time, until = Cue("factory") + 0.5f;
        while (timeline.Time < until - 1e-4f)
        {
            if (frames++ > 2000) Assert.Fail($"the clock is stuck at {timeline.Time:0.00} s");
            Frame();
        }
        Assert.AreEqual(until - from, frames * Dt, 2f * Dt, "the clock ran straight through the gate");
        Assert.AreEqual(0f, timeline.TotalHeld, "a gate that is open when the clock reaches it costs nothing");
        Assert.AreEqual(0f, Get("palm").HeldSeconds, "nothing was held for `palm`");
        Assert.AreEqual(ActionState.Done, State("palm"), "`palm` stays Done");
        AssertCueAt("factory");
    }

    [Test]
    public void DoneDuringTheHold_TheWaitEndsAtOnce_AndTheClockGoesOnFromTheSamePlace()
    {
        StartRun();
        RunToHold("palm");
        RunFor(2f);
        Assert.IsTrue(timeline.Holding, "still waiting after 2 s (the limit is 8 s)");
        Assert.AreEqual(2f, timeline.HeldFor, 3f * Dt, "HeldFor counts the wait");
        Assert.AreEqual(ActionState.Open, State("palm"), "doing it still counts while the film waits");

        RightPalm(0f);
        RunFor(0.3f + 3f * Dt);
        Assert.AreEqual(ActionState.Done, State("palm"), "the trainee did it during the wait: Done, not Assisted");
        NoHands();
        Frame();
        Frame();
        Assert.IsFalse(timeline.Holding, "the wait ends as soon as the action is done");
        Assert.AreEqual(0f, timeline.HeldFor, "HeldFor is 0 when not holding");
        Assert.Greater(timeline.Time, HoldPoint("palm"), "the clock goes on");
        Assert.Less(timeline.Time, HoldPoint("palm") + 6f * Dt, "from the gate's own time, skipping nothing");
        float held = Get("palm").HeldSeconds;
        Assert.That(held, Is.InRange(2.3f - 2f * Dt, 2.3f + 4f * Dt), "HeldSeconds: 2 s of waiting plus the 0.3 s the palm had to be held");
        Assert.AreEqual(held, timeline.TotalHeld, 1e-3f, "TotalHeld is what was held so far");
        Assert.AreEqual(1, Raised("palm"), "Completed was raised once");
        Assert.AreEqual(ActionState.Done, completedAs[0], "with the state Done");

        RunTo(Cue("factory") + 0.1f);
        AssertCueAt("factory");
        Assert.AreEqual(ActionState.Open, State("factory"), "the next window opens at its cue");
        Assert.AreEqual(ActionState.Done, State("palm"), "`palm` stays Done");
    }

    [Test]
    public void APauseDuringAHold_DoesNotUseUpTheLimit()
    {
        StartRun();
        RunToHold("palm");
        RunFor(3f);
        float heldFor = timeline.HeldFor, total = timeline.TotalHeld;
        Assert.AreEqual(3f, heldFor, 3f * Dt, "3 s into the wait");

        timeline.Pause();
        RunFor(20f);
        timeline.Tick(30f);
        Assert.AreEqual(heldFor, timeline.HeldFor, 1e-4f, "paused for 50 s: the wait's timer stood still");
        Assert.AreEqual(total, timeline.TotalHeld, 1e-4f, "and so did TotalHeld");
        Assert.AreEqual(HoldPoint("palm"), timeline.Time, 1e-4f, "and the clock");
        Assert.AreEqual(ActionState.Open, State("palm"), "the pause did not use up the 8 s limit: the film has not done `palm` itself");

        timeline.Resume();
        Assert.IsTrue(timeline.Holding, "resuming from the pause does not end the wait");
        RunFor(4.5f);
        Assert.AreEqual(ActionState.Open, State("palm"), "7.5 s of real waiting: still inside the 8 s limit");
        Assert.IsTrue(timeline.Holding, "still waiting");
        RunFor(1f);
        Assert.AreEqual(ActionState.Assisted, State("palm"), "8 s of real waiting: the film does it itself");
        Assert.AreEqual(8f, Get("palm").HeldSeconds, Dt + 1e-3f, "the film waited its 8 s, the pause not counted");
        Assert.IsFalse(timeline.Holding, "and goes on");
    }

    [Test]
    public void WhilePaused_NothingTheTraineeDoesCounts()
    {
        // The contract is silent here; the doc comment of GuidedActions.Step says detection runs "only while the clock
        // runs or holds (not paused)".
        StartRun();
        OpenWindow("palm");
        timeline.Pause();
        RightPalm(0f);
        RunFor(1f);
        Assert.AreEqual(ActionState.Open, State("palm"), "the palm was up for a second while the film was paused: that does not count");
        timeline.Resume();
        RunFor(0.3f + 4f * Dt);
        Assert.AreEqual(ActionState.Done, State("palm"), "after the pause the same palm counts again");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ANewRun_StartsClean_EverythingPending_NothingHeld_AndTheFilmWaitsAgain(bool resetAllBetween)
    {
        StartRun();
        OpenWindow("palm");
        RightPalm(0f);
        RunFor(0.5f);
        NoHands();
        Assert.AreEqual(ActionState.Done, State("palm"), "first run: `palm` done inside its line");
        RunToHold("factory");
        RunFor(1f);
        Assert.Greater(timeline.TotalHeld, 0.9f, "first run: a second held for `factory`");

        timeline.Stop();
        Assert.IsFalse(timeline.Holding, "Stop ends the hold");
        Assert.AreEqual(0f, timeline.HeldFor, "Stop clears HeldFor");
        Assert.AreEqual(0f, timeline.TotalHeld, "Stop clears TotalHeld");
        if (resetAllBetween)
        {
            guided.ResetAll();
            foreach (var action in guided.Actions)
            {
                Assert.AreEqual(ActionState.Pending, action.State, $"after ResetAll `{action.cue}` is Pending");
                Assert.AreEqual(0f, action.HeldSeconds, $"after ResetAll nothing is held for `{action.cue}`");
            }
        }

        completed.Clear();
        completedAs.Clear();
        completedAt.Clear();
        StartRun();
        foreach (var action in guided.Actions)
        {
            Assert.AreEqual(ActionState.Pending, action.State, $"Begin resets `{action.cue}` to Pending");
            Assert.AreEqual(0f, action.HeldSeconds, $"Begin resets what was held for `{action.cue}`");
        }
        Assert.AreEqual(0f, timeline.TotalHeld, "Play clears TotalHeld");
        RunToHold("palm");
        RunFor(8f + 3f * Dt);
        Assert.AreEqual(ActionState.Assisted, State("palm"), "second run: nobody did `palm`, so the film waited again and did it");
        Assert.AreEqual(8f, Get("palm").HeldSeconds, Dt + 1e-3f, "second run: the whole limit, nothing left over from the first run");
        Assert.AreEqual(1, Raised("palm"), "second run: Completed is raised again, once");
    }

    [Test]
    public void ResetAll_DuringAHold_EndsIt_AndNothingIsWatchedUntilTheNextBegin()
    {
        // From the doc comment of GuidedActions.ResetAll ("nothing watched until the next Begin. Ends a hold."); the
        // contract only says that going back to Idle clears holds and resets the actions.
        StartRun();
        RunToHold("palm");
        RunFor(1f);
        guided.ResetAll();
        Frame();
        Frame();
        Assert.IsFalse(timeline.Holding, "ResetAll ends the hold: the clock goes on");
        foreach (var action in guided.Actions) Assert.AreEqual(ActionState.Pending, action.State, $"after ResetAll `{action.cue}` is Pending");
        RightPalm(0f);
        afterTick = () => { if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s after ResetAll, before any new Begin"); };
        RunTo(HoldPoint("factory") + 1f);
        Assert.AreEqual(0, completed.Count, "nothing is watched after ResetAll: no action completes");
        foreach (var action in guided.Actions) Assert.AreEqual(ActionState.Pending, action.State, $"`{action.cue}` stays Pending until the next Begin");
    }

    [Test]
    public void EverybodyActsInsideTheLine_NothingIsHeld_AndTheFilmIsExactlyTheRecording()
    {
        afterTick = () => { if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s although every action was done inside its line ({States()})"); };
        StartRun();
        float until = Cue("end") + 1f;
        int frames = RunFilm(Trainee.InsideTheLine, until);

        foreach (string cue in Every)
        {
            Assert.AreEqual(ActionState.Done, State(cue), $"the trainee did `{cue}` inside its line");
            Assert.AreEqual(0f, Get(cue).HeldSeconds, $"nothing was held for `{cue}`");
        }
        Assert.AreEqual(0f, timeline.TotalHeld, "everybody acts at once: TotalHeld is 0");
        CollectionAssert.AreEqual(Every, completed, "Completed was raised once for each action, in the film's order");
        for (int i = 0; i < completed.Count; i++)
        {
            Assert.AreEqual(ActionState.Done, completedAs[i], $"`{completed[i]}` reads Done when Completed is raised");
            Assert.Greater(completedAt[i], Cue(completed[i]), $"`{completed[i]}` was done after its cue");
            Assert.Less(completedAt[i], Cue(Get(completed[i]).until) - LeadOf(Get(completed[i])), $"`{completed[i]}` was done before the end of its line");
        }
        AssertEveryCueOnTheTable("everybody acts inside the line");
        Assert.AreEqual(until, frames * Dt, 2f * Dt, "the film is as long as the recording");
    }

    [Test]
    public void ActingOnlyInTheHolds_EachWaitEndsWithTheAction_AndTheFilmClockStillShowsTheTablesTimes()
    {
        afterTick = WatchTheHold;
        StartRun();
        float until = Cue("end") + 1f;
        int frames = RunFilm(Trainee.InTheHold, until);

        // How long each action takes once the trainee starts it, seconds (the look around: 50 degrees out, 100 back).
        var takes = new Dictionary<string, float>
        {
            { "palm", 0.3f }, { "factory", 0.5f }, { "watch", 0.3f }, { "alone", 0.75f },
            { "must_cross", 0.5f }, { "plank", 0.5f }, { "step_on", 0f },
        };
        float sum = 0f;
        foreach (string cue in Waiting)
        {
            var action = Get(cue);
            Assert.AreEqual(ActionState.Done, action.State, $"`{cue}` was done {HoldDelay} s into its wait: Done, not Assisted");
            Assert.That(action.HeldSeconds, Is.InRange(HoldDelay - Dt, HoldDelay + takes[cue] + 5f * Dt),
                $"the film waited for `{cue}` until it was done ({HoldDelay} s and the {takes[cue]} s the action takes), not its whole limit of {action.limit} s");
            Assert.IsTrue(heldFrames.ContainsKey(cue), $"the film did hold for `{cue}`");
            sum += action.HeldSeconds;
        }
        Assert.AreEqual(sum, timeline.TotalHeld, 1e-2f, "TotalHeld is the sum of what was held for each action");
        Assert.Less(timeline.TotalHeld, guided.WorstCaseHold - 20f, "far less than the worst case");
        Assert.AreEqual(ActionState.Closed, State("one_more"), "`one_more` never waits, so this trainee never did it: Closed");
        CollectionAssert.AreEqual(Waiting, completed, "Completed was raised once for each waiting action");
        foreach (var state in completedAs) Assert.AreEqual(ActionState.Done, state, "each reads Done when Completed is raised");
        AssertEveryCueOnTheTable("acting only in the holds");
        Assert.AreEqual(until + timeline.TotalHeld, frames * Dt, 9f * Dt, "the run is the recording plus what was held");
    }

    [TestCase("nothing")]
    [TestCase("the step")]
    [TestCase("everything")]
    public void FromOneMoreToTheEnd_TheClockIsTheRecordings_WhateverTheTraineeDoes(string does)
    {
        StartRun();
        float from = Cue("one_more") - 0.5f, until = Cue("end") + 1f;
        RunFilm(Trainee.NeverActs, from);
        float held = timeline.TotalHeld;
        string before = States("one_more");
        int raised = completed.Count;
        Assert.AreEqual(guided.WorstCaseHold, held, 8f * Dt, "the waits before `one_more` ran their limits");

        int frames = 0;
        float start = timeline.Time;
        while (timeline.Time < until - 1e-4f)
        {
            if (frames > 40000) Assert.Fail($"the clock is stuck at {timeline.Time:0.00} s");
            // "everything" is every pose in turn the whole way, and the real step inside the `one_more` line as well.
            if (does == "everything") TryEverything(frames, 72);
            if (does != "nothing" && timeline.Time >= Cue("one_more") + 0.5f && timeline.Time < Cue("cant_stop")) Perform(Get("one_more"));
            Frame();
            frames++;
            if (timeline.Holding) Assert.Fail($"trainee does {does}: the film holds at {timeline.Time:0.00} s; nothing waits from `one_more` on");
        }
        Assert.AreEqual(until - start, frames * Dt, 2f * Dt, $"trainee does {does}: from `one_more` to the end the clock is the recording's");
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, $"trainee does {does}: nothing more was held");
        Assert.AreEqual(before, States("one_more"), $"trainee does {does}: the actions whose windows are over stay as they were");
        if (does == "nothing")
        {
            Assert.AreEqual(ActionState.Closed, State("one_more"), "no step: `one_more` is Closed");
            Assert.AreEqual(raised, completed.Count, "and Completed is not raised for it");
        }
        else
        {
            Assert.AreEqual(ActionState.Done, State("one_more"), "a real step inside the `one_more` line is Done");
            Assert.AreEqual(raised + 1, completed.Count, "Completed is raised for `one_more` and for nothing else");
            Assert.AreEqual("one_more", completed[completed.Count - 1], "Completed is raised for `one_more`");
        }
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, "nothing was held for `one_more`");
        AssertEveryCueOnTheTable($"trainee does {does} after one_more");
        AssertCueAt("kick");
    }

    // ---- Each detection, just inside and just outside its limits (contract: the "Done when" column; point 6) ----

    [Test]
    public void Palm_RightPalmUpWithin50Degrees_For0point3s()
    {
        StartRun();
        OpenWindow("palm");
        RightPalm(51f);
        RunFor(1.5f);
        Assert.AreEqual(ActionState.Open, State("palm"), "a palm 51 degrees from straight up is outside the 50 degree limit");
        NoHands();
        Frame();
        RightPalm(49f);
        RunFor(0.3f - 3f * Dt);
        Assert.AreEqual(ActionState.Open, State("palm"), "a palm 49 degrees from straight up, held 0.26 s: not yet 0.3 s");
        RunFor(6f * Dt);
        Assert.AreEqual(ActionState.Done, State("palm"), "a palm 49 degrees from straight up, held 0.35 s, is the open hand");
        Assert.AreEqual(1, Raised("palm"), "Completed was raised once");
        Assert.AreEqual(ActionState.Done, completedAs[0], "`palm` reads Done when Completed is raised");
    }

    [Test]
    public void Palm_ABreakStartsTheCountAgain_AndOnlyATrackedRightHandCounts()
    {
        StartRun();
        OpenWindow("palm");
        RightPalm(0f);
        RunFor(0.2f);
        NoHands();
        Frame();
        RightPalm(0f);
        RunFor(0.2f);
        Assert.AreEqual(ActionState.Open, State("palm"), "two holds of 0.2 s with a break between them are not one of 0.3 s");
        NoHands();
        Frame();

        LeftPalmUp();
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("palm"), "the left palm does not count: right hand only");
        NoHands();
        RightPalm(0f);
        rightTracked = false;
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("palm"), "a right hand that is not tracked does not count");
        RightPalm(180f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("palm"), "the right palm facing down does not count");
        Assert.AreEqual(0, completed.Count, "nothing was completed so far");

        RightPalm(0f);
        RunFor(0.3f + 3f * Dt);
        Assert.AreEqual(ActionState.Done, State("palm"), "the tracked right palm, up for 0.3 s, counts");
    }

    /// <summary>A gaze beat: `limit` degrees around its target for 0.5 s; the other two targets do nothing.</summary>
    void GazeCase(string cue, Transform target, float limit, Transform other1, Transform other2)
    {
        StartRun();
        OpenWindow(cue);
        LookAt(target, limit + 1f);
        RunFor(1f);
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}`: a gaze {limit + 1f} degrees above or below {target.name} is outside the {limit} degree limit");
        LookAt(target, limit + 1f, true);
        RunFor(1f);
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}`: a gaze {limit + 1f} degrees to the side of {target.name} is outside the {limit} degree limit");
        LookAt(other1);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}`: looking at {other1.name} does nothing");
        LookAt(other2);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}`: looking at {other2.name} does nothing");
        Rest();
        Frame();
        Assert.AreEqual(0, Raised(cue), $"`{cue}`: not completed so far");

        LookAt(target, limit - 1f, true);
        RunFor(0.5f - 3f * Dt);
        Assert.AreEqual(ActionState.Open, State(cue), $"`{cue}`: a gaze {limit - 1f} degrees off {target.name}, held 0.46 s: not yet 0.5 s");
        RunFor(6f * Dt);
        Assert.AreEqual(ActionState.Done, State(cue), $"`{cue}`: a gaze {limit - 1f} degrees off {target.name}, held 0.54 s, counts");
        Assert.AreEqual(1, Raised(cue), $"`{cue}`: Completed was raised once");
    }

    [Test]
    public void Factory_HeadWithin20DegreesOfTheFactory_For0point5s() => GazeCase("factory", factory, 20f, farSide, plankTarget);

    [Test]
    public void MustCross_HeadWithin20DegreesOfTheFarSide_For0point5s() => GazeCase("must_cross", farSide, 20f, factory, plankTarget);

    [Test]
    public void Plank_HeadWithin25DegreesOfThePlank_For0point5s() => GazeCase("plank", plankTarget, 25f, factory, farSide);

    [Test]
    public void Gaze_AGlanceAwayStartsTheCountAgain()
    {
        StartRun();
        OpenWindow("factory");
        LookAt(factory);
        RunFor(0.3f);
        Rest();
        Frame();
        LookAt(factory);
        RunFor(0.3f);
        Assert.AreEqual(ActionState.Open, State("factory"), "two looks of 0.3 s with a glance away between them are not one of 0.5 s");
        RunFor(0.2f + 4f * Dt);
        Assert.AreEqual(ActionState.Done, State("factory"), "the second look, held on to 0.5 s, counts");
    }

    [TestCase(0.44f, 2f, false)]
    [TestCase(0.30f, 34f, false)]
    [TestCase(0.44f, 34f, false)]
    [TestCase(0.30f, 15f, true)]
    public void Watch_LeftWristWithin45cmOfTheEyes_AndWithin35DegreesOfTheView_For0point3s(float distance, float offAxis, bool palmToEyes)
    {
        // palmToEyes: the contract names only the distance and the angle, so the way the hand is turned must not matter.
        StartRun();
        OpenWindow("watch");
        WristAt(false, distance, offAxis, palmToEyes);
        RunFor(0.3f - 3f * Dt);
        Assert.AreEqual(ActionState.Open, State("watch"), $"left wrist {distance} m from the eyes, {offAxis} degrees off the view, held 0.26 s: not yet 0.3 s");
        RunFor(6f * Dt);
        Assert.AreEqual(ActionState.Done, State("watch"), $"left wrist {distance} m from the eyes and {offAxis} degrees off the view, held 0.35 s, is a look at the watch");
        Assert.AreEqual(1, Raised("watch"), "Completed was raised once");
    }

    [Test]
    public void Watch_TooFar_OutOfTheView_TheRightWrist_OrAnUntrackedHand_DoesNotCount()
    {
        StartRun();
        OpenWindow("watch");
        WristAt(false, 0.46f, 2f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "a left wrist 0.46 m from the eyes is outside the 0.45 m limit");
        WristAt(false, 0.30f, 36f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "a left wrist 36 degrees off the view is outside the 35 degree limit");
        WristAt(false, 0.20f, 178f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "a left wrist behind the head is not in the view");
        NoHands();
        WristAt(true, 0.30f, 15f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "the right wrist does not count: left wrist only");
        NoHands();
        WristAt(false, 0.30f, 15f);
        leftTracked = false;
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "a left hand that is not tracked does not count");

        // The wrist stays where it is and the head turns away from it: out of the view, then back in.
        WristAt(false, 0.30f, 15f);
        head.localRotation = Quaternion.Euler(0f, 60f, 0f);
        RunFor(0.8f);
        Assert.AreEqual(ActionState.Open, State("watch"), "the wrist is raised but the head looks 60 degrees away from it");
        Assert.AreEqual(0, Raised("watch"), "not completed so far");
        head.localRotation = Quaternion.identity;
        RunFor(0.3f + 3f * Dt);
        Assert.AreEqual(ActionState.Done, State("watch"), "the head turns back to the raised wrist for 0.3 s: that counts");
    }

    [TestCase(1f)]
    [TestCase(-1f)]
    public void Alone_YawPast40DegreesToEachSide_WhicheverSideComesFirst(float first)
    {
        StartRun();
        OpenWindow("alone");
        TurnHeadTo(41f * first);
        Assert.AreEqual(ActionState.Open, State("alone"), "41 degrees to one side only is not looking around");
        TurnHeadTo(0f);
        Assert.AreEqual(ActionState.Open, State("alone"), "back to the middle: still one side only");
        TurnHeadTo(-39f * first);
        Assert.AreEqual(ActionState.Open, State("alone"), "39 degrees to the other side is not past 40");
        TurnHeadTo(-41f * first);
        Frame();
        Assert.AreEqual(ActionState.Done, State("alone"), "past 40 degrees to each side: the trainee looked around");
        Assert.AreEqual(1, Raised("alone"), "Completed was raised once");
    }

    [Test]
    public void Alone_39DegreesEachWay_OrOneSideTwice_IsNotLookingAround()
    {
        StartRun();
        OpenWindow("alone");
        TurnHeadTo(39f);
        TurnHeadTo(-39f);
        TurnHeadTo(0f);
        Assert.AreEqual(ActionState.Open, State("alone"), "39 degrees to each side does not pass 40");
        TurnHeadTo(60f);
        TurnHeadTo(0f);
        TurnHeadTo(60f);
        TurnHeadTo(-39f);
        Frame();
        Assert.AreEqual(ActionState.Open, State("alone"), "the same side twice, and 39 degrees to the other, is not each side");
        Assert.AreEqual(0, Raised("alone"), "not completed");
    }

    [Test]
    public void Alone_IsMeasuredFromWhereTheHeadWasWhenTheWindowOpened()
    {
        StartRun();
        Rest();
        RunTo(Cue("alone") - 1f);
        TurnHeadTo(30f);
        RunTo(Cue("alone") + 0.1f);
        Assert.AreEqual(ActionState.Open, State("alone"), "the window of `alone` is open, with the head 30 degrees to the right");
        TurnHeadTo(41f);
        TurnHeadTo(-41f);
        Frame();
        Assert.AreEqual(ActionState.Open, State("alone"),
            "41 degrees either side of straight ahead is only 11 right and 71 left of where the head was when the window opened");
        TurnHeadTo(71f);
        Frame();
        Assert.AreEqual(ActionState.Done, State("alone"), "41 degrees to each side of where the head was (30): done");
    }

    [Test]
    public void StepOn_TheHeadMoving25cmOrMoreForward_IsAStep_AtOnce()
    {
        StartRun();
        OpenWindow("step_on");
        head.localPosition = home + Vector3.forward * 0.24f;
        RunFor(1f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "the head 0.24 m forward is short of the 0.25 m of a step");
        head.localPosition = home + Vector3.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("step_on"), "the head 0.26 m forward of where it was when the window opened is the step, with no time to hold");
        Assert.AreEqual(1, Raised("step_on"), "Completed was raised once");
        Assert.AreEqual(ActionState.Done, completedAs[completedAs.Count - 1], "`step_on` reads Done when Completed is raised");
    }

    [Test]
    public void StepOn_Sideways_Backwards_Crouching_OrBeingCarried_IsNotAStep()
    {
        StartRun();
        OpenWindow("step_on");
        head.localPosition = home + Vector3.right * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.4 m to the right is not a step forward");
        head.localPosition = home + Vector3.left * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.4 m to the left is not a step forward");
        head.localPosition = home + Vector3.back * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.4 m backwards is not a step forward");
        head.localPosition = home + Vector3.down * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "crouching 0.4 m is not a step forward");
        head.localPosition = home;
        rig.position += rig.forward * 1f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "the rig carried 1 m forward with the head in it is not a step: only movement relative to the rig counts");
        Assert.AreEqual(0, Raised("step_on"), "not completed so far");
        head.localPosition = home + Vector3.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("step_on"), "a real step in the carried rig still counts");
    }

    [Test]
    public void StepOn_CountsFromWhereTheHeadWasWhenTheWindowOpened()
    {
        StartRun();
        Rest();
        RunTo(Cue("step_on") - 1f);
        // The trainee shuffles forward before the voice asks for the step.
        home += Vector3.forward * 0.3f;
        head.localPosition = home;
        RunTo(Cue("step_on") + 0.1f);
        RunFor(1f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.3 m moved before the window opened is not the step");
        head.localPosition = home + Vector3.forward * 0.24f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.24 m from where the head was when the window opened is short of a step");
        head.localPosition = home + Vector3.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("step_on"), "0.26 m from where the head was when the window opened is the step");
    }

    [Test]
    public void Step_IsMeasuredAlongTheRigsForward_WhenThereIsNoStepAxis()
    {
        // The rig faces 60 degrees to the right of the world's forward; at that angle a head at rest looks at no target.
        rig.rotation = Quaternion.Euler(0f, 60f, 0f);
        StartRun();
        OpenWindow("step_on");
        Vector3 start = head.position;
        head.position = start + Vector3.forward * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.4 m along the world's forward is only 0.2 m along the rig's forward: not a step");
        head.position = start + rig.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("step_on"), "0.26 m along the rig's forward is the step");
    }

    [Test]
    public void Step_IsMeasuredAlongTheStepAxis_WhenThereIsOne()
    {
        // The room's tracking space points 60 degrees away from the plank; the step axis is the way onto the plank.
        rig.rotation = Quaternion.Euler(0f, 60f, 0f);
        var axis = Spot("StepAxis", Vector3.zero);
        SetPrivate(guided, "stepAxis", axis);
        StartRun();
        OpenWindow("step_on");
        Vector3 start = head.position;
        head.position = start + rig.forward * 0.4f;
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Open, State("step_on"), "0.4 m along the rig's forward is only 0.2 m along the plank: not a step");
        head.position = start + axis.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("step_on"), "0.26 m along the step axis is the step");
    }

    [Test]
    public void OneMore_ARealStepIsDone_ButNothingWaits_AndTheClockKeepsTheRecordingsTimes()
    {
        StartRun();
        OpenWindow("one_more");
        float held = timeline.TotalHeld;
        afterTick = () => { if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s; nothing waits from `one_more` on"); };
        head.localPosition = home + Vector3.forward * 0.24f;
        RunFor(0.3f);
        Assert.AreEqual(ActionState.Open, State("one_more"), "the head 0.24 m forward is short of a step (as `step_on`)");
        head.localPosition = home + Vector3.forward * 0.26f;
        RunFor(3f * Dt);
        Assert.AreEqual(ActionState.Done, State("one_more"), "the head 0.26 m forward inside the `one_more` line is the step");
        Assert.AreEqual(1, Raised("one_more"), "Completed was raised once for `one_more`");
        RunTo(Cue("end") + 1f);
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, "nothing was held from `one_more` on");
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, "nothing was held for `one_more`");
        Assert.AreEqual(ActionState.Done, State("one_more"), "`one_more` stays Done");
        AssertEveryCueOnTheTable("a real step at one_more");
    }

    [Test]
    public void OneMore_NotDone_IsClosedAtCantStop_WithoutAHold_AndAStepAfterwardsIsTooLate()
    {
        StartRun();
        OpenWindow("one_more");
        float held = timeline.TotalHeld;
        int raised = completed.Count;
        afterTick = () => { if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s; nothing waits from `one_more` on"); };
        RunTo(Cue("cant_stop") + 0.3f);
        Assert.AreEqual(ActionState.Closed, State("one_more"), "not done and nothing waited: Closed once `cant_stop` has come");
        head.localPosition = home + Vector3.forward * 0.3f;
        RunFor(1f);
        Assert.AreEqual(ActionState.Closed, State("one_more"), "a step after the window is over does nothing");
        Assert.AreEqual(raised, completed.Count, "Completed is not raised for an action that was Closed");
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, "nothing was held");
        RunTo(Cue("kick") + 0.5f);
        AssertCueAt("cant_stop");
        AssertCueAt("kick");
    }

    // ---- Nothing counts outside its window (contract: "An action counts only while its window is open"; point 6) ----

    [Test]
    public void OutsideEveryWindow_DoingEverythingChangesNothing()
    {
        afterTick = () =>
        {
            if (timeline.Holding && OpenAction() == null) Assert.Fail($"the film holds at {timeline.Time:0.00} s with no window open ({States()})");
        };
        StartRun();
        RunTo(1f);
        TryEverythingFor(7.5f);
        Assert.Less(timeline.Time, Cue("palm"), "test timing: still before `palm`");
        foreach (var action in guided.Actions)
        {
            Assert.AreEqual(ActionState.Pending, action.State, $"before the first window: `{action.cue}` is Pending whatever the trainee does");
        }
        Assert.AreEqual(0, completed.Count, "before the first window nothing completes");

        // Between `harness` and `must_cross` no window of slice 1 is open.
        RunTo(Cue("harness") + 0.5f);
        string before = States();
        int raised = completed.Count;
        TryEverythingFor(9.5f);
        Assert.Less(timeline.Time, Cue("must_cross"), "test timing: still before `must_cross`");
        Assert.AreEqual(before, States(), "between `harness` and `must_cross` nothing the trainee does changes an action");
        Assert.AreEqual(raised, completed.Count, "and nothing completes");

        // Between `nobody` and `one_more` neither.
        RunTo(Cue("nobody") + 0.5f);
        before = States();
        raised = completed.Count;
        TryEverythingFor(20f);
        Assert.Less(timeline.Time, Cue("one_more"), "test timing: still before `one_more`");
        Assert.AreEqual(before, States(), "between `nobody` and `one_more` nothing the trainee does changes an action");
        Assert.AreEqual(raised, completed.Count, "and nothing completes");

        // After `cant_stop` nothing counts any more, to the end of the film.
        RunTo(Cue("cant_stop") + 0.3f);
        before = States();
        raised = completed.Count;
        float held = timeline.TotalHeld;
        int frames = 0;
        while (timeline.Time < Cue("end") + 1f)
        {
            if (frames > 40000) Assert.Fail($"the clock is stuck at {timeline.Time:0.00} s");
            TryEverything(frames++, 72);
            Frame();
            if (timeline.Holding) Assert.Fail($"the film holds at {timeline.Time:0.00} s; nothing waits from `one_more` on");
        }
        Assert.AreEqual(before, States(), "after `cant_stop` nothing the trainee does changes an action");
        Assert.AreEqual(raised, completed.Count, "and nothing completes");
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, "and nothing is held");
        AssertEveryCueOnTheTable("doing everything outside the windows");
    }

    [Test]
    public void InsideAWindow_OnlyItsOwnActionCounts()
    {
        StartRun();
        foreach (string cue in Every)
        {
            Rest();
            RunTo(Cue(cue) + 0.05f);
            Assert.AreEqual(ActionState.Open, State(cue), $"the window of `{cue}` is open just after its cue");
            string others = States(cue);
            int raised = completed.Count;
            // Five seconds of everything else (1.2 s in the short `one_more` line), never the action itself.
            int phaseFrames = cue == "one_more" ? 17 : 72;
            for (int f = 0; f < 5 * phaseFrames; f++)
            {
                TryEverything(f, phaseFrames, cue);
                Frame();
            }
            Rest();
            Assert.AreEqual(ActionState.Open, State(cue), $"in the window of `{cue}` the other actions' moves do not complete it");
            Assert.AreEqual(others, States(cue), $"in the window of `{cue}` no other action changes");
            Assert.AreEqual(raised, completed.Count, $"in the window of `{cue}` nothing completes");
        }
    }

    [Test]
    public void ADoneAction_StaysDone_AndCompletedIsRaisedOnlyOnce_HoweverLongThePoseIsKept()
    {
        StartRun();
        OpenWindow("palm");
        RightPalm(0f);
        RunFor(0.5f);
        Assert.AreEqual(ActionState.Done, State("palm"), "`palm` done inside its line");
        // The palm stays up through the rest of the line, the `factory` line and into the `watch` line.
        RunTo(Cue("watch") + 1f);
        Assert.AreEqual(ActionState.Done, State("palm"), "`palm` stays Done");
        Assert.AreEqual(1, Raised("palm"), "Completed was raised once for `palm`, not again while the palm stayed up");
        Assert.AreEqual(ActionState.Assisted, State("factory"), "an open palm is not a look at the factory: the film waited and did it itself");
        Assert.AreEqual(ActionState.Open, State("watch"), "nor a look at the watch");
    }
}
