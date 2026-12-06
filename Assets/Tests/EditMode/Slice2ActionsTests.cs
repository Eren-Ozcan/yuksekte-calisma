// Edit mode acceptance checks of slice 2, part A (docs/INTERACTION_PLAN.md, "Build contract, slice 2", "What the tests
// must show (part A)"), written from the contract's text by someone who did not write the code: waiting forever and the
// hint (points 1-3), the trainer's escape (4), slice 1 behaviour with waitForever off (5), the trigger start (6, the
// parts that need no frame loop), the watch face from behind (7) and the inner voices' head offsets (8, the parts that
// need no Awake). Idle's own frame loop and the voices' real sources are in the play mode suite (Slice2FilmTests).
// No frames: the clock, the detection, the hint and the trainer's controls are stepped by hand, in that order (the
// hint is a LateUpdate). Expected values are the contract's numbers and texts written out here, never read back from
// the settings, Strings or the code under test.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice2ActionsTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    /// <summary>A3: the hint shows after this long in one hold, seconds.</summary>
    const float HintDelay = 6f;
    /// <summary>A2: both index triggers held this long complete the open action; held this much less they do not (point 4).</summary>
    const float EscapeHold = 2f;
    const float TooShortEscape = 1.5f;
    /// <summary>A3: the arrow points at its target within this angle (point 3), degrees.</summary>
    const float ArrowAngle = 10f;
    /// <summary>A1: the Idle text.</summary>
    const string IdleText = "Hazır olduğunda\nkumandada bir tetiğe bas";

    static readonly string[] Every = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on", "one_more" };
    /// <summary>The actions the voice waits for: every one before `one_more` (it never waits, user decision 2026-12-22).</summary>
    static readonly string[] Waiting = { "palm", "factory", "watch", "alone", "must_cross", "plank", "step_on" };
    /// <summary>A3: the actions whose arrow points at a place (point 3); `alone` points to a side, `one_more` ahead.</summary>
    static readonly string[] WithAPosition = { "palm", "factory", "watch", "must_cross", "plank", "step_on" };

    /// <summary>A3: the hint texts, as the contract's table writes them.</summary>
    static readonly Dictionary<string, string> HintTexts = new Dictionary<string, string>
    {
        { "palm", "Avucunu yukarı çevir, yağmuru hisset" },
        { "factory", "Fabrikaya bak" },
        { "watch", "Sol bileğindeki saate bak" },
        { "alone", "Etrafına bak" },
        { "must_cross", "Karşıdaki binaya bak" },
        { "plank", "Aşağıya, kalasa bak" },
        { "step_on", "Kalasa çık" },
        { "one_more", "Bir adım daha at" },
    };

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    HintDisplay hint;
    Transform rig, head, factory, farSide, plankTarget, plankStart, plankAxis;
    /// <summary>Where the head rests in the rig; a real step moves it.</summary>
    Vector3 home;
    /// <summary>The head's yaw in the rig while it is turned by hand, degrees.</summary>
    float yaw;
    bool rightTracked, leftTracked;
    HandFrame rightFrame, leftFrame;
    readonly HashSet<string> stepped = new HashSet<string>();
    bool sweeping;
    float sweepBase;
    int sweepLeg;
    readonly List<string> completed = new List<string>();
    readonly List<ActionState> completedAs = new List<ActionState>();

    // Only for the tests that need a film around the actions (the trainer's controls, Idle).
    FilmDirector director;
    TrainerControls trainer;
    ViewFader fader;
    bool bothIndexHeld;

    [SetUp]
    public void SetUp()
    {
        completed.Clear();
        completedAs.Clear();
        stepped.Clear();
        sweeping = false;
        bothIndexHeld = false;
        director = null;
        trainer = null;
        fader = null;

        // The defaults: VoiceWaits, waitForever (A2: "New setting PrototypeSettings.waitForever = true").
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);
        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;

        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        home = new Vector3(0f, EyeHeight, 0f);
        head.localPosition = home;

        // The three things to look at stand far apart and far from a level gaze straight ahead (as in
        // GuidedActionsTests): the factory behind the left shoulder, the far side behind the right one, the plank
        // target ahead and steeply down. The plank starts 0.6 m ahead and runs along +z.
        Vector3 eyes = home;
        factory = Spot("FactoryTarget", eyes + Direction(-110f, 10f) * 100f);
        farSide = Spot("FarSideTarget", eyes + Direction(110f, -10f) * 7f);
        plankTarget = Spot("PlankTarget", new Vector3(0f, 0f, 1.6f));
        plankStart = Spot("PlankStart", new Vector3(0f, 0f, 0.6f));
        plankAxis = Spot("PlankAxis", new Vector3(0f, 0f, 0.6f));

        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.FactoryTarget = factory;
        guided.FarSideTarget = farSide;
        guided.PlankTarget = plankTarget;
        guided.Settings = settings;
        guided.RightHandOverride = () => (rightTracked, rightFrame);
        guided.LeftHandOverride = () => (leftTracked, leftFrame);
        guided.Completed += a => { completed.Add(a.cue); completedAs.Add(a.State); };

        hint = Make<HintDisplay>("HintDisplay");
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
        hint.PlankStart = plankStart;
        hint.PlankAxis = plankAxis;
        Rest();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created)
        {
            if (o != null) Object.DestroyImmediate(o);
        }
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

    static void SetPrivate(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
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

    int Raised(string cue) => completed.Count(name => name == cue);

    void StartRun()
    {
        timeline.Play();
        guided.Begin(timeline, table);
    }

    /// <summary>One frame at 72 Hz: the clock, the detection, the trainer's controls (when built), then the hint.</summary>
    void Frame()
    {
        timeline.Tick(Dt);
        guided.Step(Dt);
        if (trainer != null) trainer.Tick(Dt, false, false, false, false, bothIndexHeld);
        hint.Step(Dt);
    }

    void RunFor(float seconds)
    {
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++) Frame();
    }

    void RunTo(float filmTime)
    {
        int frames = 0;
        while (timeline.Time < filmTime - 1e-4f)
        {
            if (frames++ > 40000) Assert.Fail($"the clock never reached {filmTime:0.00} s: it stands at {timeline.Time:0.00} s (holding: {timeline.Holding})");
            Frame();
        }
    }

    /// <summary>
    /// Runs with the trainee at rest until the voice waits for the given action. Earlier waits are ended by the
    /// trainer (CompleteHeldAsAssisted), so the run gets there without anybody acting.
    /// </summary>
    void RunToHoldOf(string cue)
    {
        int frames = 0;
        while (true)
        {
            if (frames++ > 40000) Assert.Fail($"the voice never waited for `{cue}`: the clock is at {timeline.Time:0.00} s");
            Frame();
            if (!timeline.Holding) continue;
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == cue) break;
            Assert.Less(System.Array.IndexOf(Every, held.cue), System.Array.IndexOf(Every, cue),
                $"the voice waits for `{held.cue}` on the way to `{cue}`: only earlier actions come first");
            Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait for `{held.cue}`");
        }
        Assert.AreEqual(ActionState.Open, Get(cue).State, $"`{cue}` is open while the voice waits for it");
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

    /// <summary>The right hand held out in front and to the right, its palm tilted the given angle from straight up.</summary>
    void RightHand(float tiltFromUp)
    {
        rightTracked = true;
        rightFrame = Hand(true, head.position + new Vector3(0.25f, -0.35f, 0.3f), Quaternion.AngleAxis(tiltFromUp, Vector3.forward));
    }

    /// <summary>The left hand hanging low beside the body: 0.67 m from the eyes, well outside the watch's 0.45 m.</summary>
    void LeftHandLowered()
    {
        leftTracked = true;
        leftFrame = Hand(false, head.position + new Vector3(-0.25f, -0.6f, 0.15f), Quaternion.identity);
    }

    /// <summary>The left wrist raised to the face: 0.3 m from the eyes, 15 degrees below the line of sight.</summary>
    void LeftWristToTheFace()
    {
        Vector3 direction = head.rotation * (Quaternion.AngleAxis(15f, Vector3.right) * Vector3.forward);
        leftTracked = true;
        leftFrame = Hand(false, head.position + direction * 0.3f, head.rotation * Quaternion.LookRotation(Vector3.right, Vector3.forward));
    }

    void LookAt(Transform target) => head.rotation = Quaternion.LookRotation(target.position - head.position);

    /// <summary>Turns the head to the given yaw three degrees a frame, stepping the film as it goes.</summary>
    void TurnHeadTo(float target)
    {
        while (!Mathf.Approximately(yaw, target))
        {
            yaw = Mathf.MoveTowards(yaw, target, 3f);
            head.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Frame();
        }
    }

    /// <summary>What the trainee holds during the wait before acting: a pose that is not the action, for the arrow.</summary>
    void PrepareForHint(string cue)
    {
        if (cue == "palm") RightHand(180f);   // tracked, palm down: not the open palm
        if (cue == "watch") LeftHandLowered();
    }

    /// <summary>One frame of the trainee doing what the given action asks, well inside its limits.</summary>
    void Perform(string cue)
    {
        switch (cue)
        {
            case "palm": RightHand(0f); break;
            case "factory": LookAt(factory); break;
            case "watch": LeftWristToTheFace(); break;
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
                // No placement here (no film): the slice 1 step, the head 0.3 m forward in the rig.
                if (stepped.Add(cue))
                {
                    home += Vector3.forward * 0.3f;
                    head.localPosition = home;
                }
                break;
        }
    }

    /// <summary>Where the arrow has to point for an action with a place (A3).</summary>
    Vector3 TargetFor(string cue)
    {
        switch (cue)
        {
            case "palm": return rightFrame.PalmCentre;       // the right glove
            case "factory": return factory.position;
            case "watch": return leftFrame.Wrist;            // the watch sits on the left wrist
            case "must_cross": return farSide.position;
            case "plank": return plankTarget.position;
            case "step_on": return plankStart.position;      // the start of the plank
        }
        Assert.Fail($"`{cue}` has no place to point at");
        return Vector3.zero;
    }

    /// <summary>The trainer's controls around the same clock and actions: a film, its placement, fader and controls.</summary>
    void BuildDirector()
    {
        var startSpot = Spot("StartSpot", new Vector3(0f, 0f, -0.6f));
        var placement = Make<RigPlacement>("Placement");
        SetPrivate(placement, "settings", settings);
        SetPrivate(placement, "rig", rig);
        SetPrivate(placement, "startSpot", startSpot);
        SetPrivate(placement, "head", head);
        fader = Make<ViewFader>("Fader");
        director = Make<FilmDirector>("Director");
        SetPrivate(director, "settings", settings);
        SetPrivate(director, "timeline", timeline);
        SetPrivate(director, "placement", placement);
        SetPrivate(director, "head", head);
        SetPrivate(director, "fader", fader);
        director.Actions = guided;
        trainer = Make<TrainerControls>("Trainer");
        trainer.Director = director;
        trainer.Fader = fader;
        director.GoIdle();
    }

    // ---- Point 1: waiting forever, nobody acting ----

    [Test]
    public void WaitForever_WorstCaseHold_IsInfinite()
    {
        Assert.IsTrue(guided.WaitForever, "A2: the voice waits forever by default");
        Assert.AreEqual(float.PositiveInfinity, guided.WorstCaseHold, "A2: WorstCaseHold is float.PositiveInfinity when waiting forever");
        StartRun();
        Assert.AreEqual(float.PositiveInfinity, guided.WorstCaseHold, "and during the run");
    }

    [Test]
    public void WaitForever_NobodyActs_TheClockStaysAtTheFirstHoldFor60s_NothingIsAssisted_AndTheHintShowsOnlyAfter6s()
    {
        StartRun();
        int frames = 0;
        while (!timeline.Holding)
        {
            if (frames++ > 40000) Assert.Fail($"the voice never waited: the clock is at {timeline.Time:0.00} s");
            Frame();
            if (hint.Shown) Assert.Fail($"the hint shows at {timeline.Time:0.00} s, before any wait");
        }
        var first = guided.HeldAction;
        Assert.IsNotNull(first, "the clock holds for an action");
        Assert.AreEqual("palm", first.cue, "the first hold is the first action's, `palm`");
        float at = timeline.Time;
        Assert.That(at, Is.InRange(Cue("palm"), Cue("factory")), "it holds at the end of the `palm` line");

        // 60 s of film time in the hold, a frame at a time. Tolerance: one frame either side of 6 s (the hint is
        // stepped once a frame).
        int holdFrames = Mathf.RoundToInt(60f / Dt);
        bool everShown = false;
        for (int i = 0; i < holdFrames; i++)
        {
            Frame();
            float held = timeline.HeldFor;
            if (!timeline.Holding || Mathf.Abs(timeline.Time - at) > 1e-5f)
                Assert.Fail($"{held:0.00} s into the wait the clock moved on to {timeline.Time:0.000} s (holding: {timeline.Holding}); it has to stay at {at:0.000} s");
            if (held < HintDelay - Dt && hint.Shown) Assert.Fail($"the hint shows {held:0.00} s into the wait; not before {HintDelay} s");
            if (held >= HintDelay + Dt && !hint.Shown) Assert.Fail($"the hint is hidden {held:0.00} s into the wait; it shows after {HintDelay} s");
            everShown |= hint.Shown;
        }
        Assert.IsTrue(everShown, "the hint showed");
        Assert.AreEqual(60f, timeline.HeldFor, 2f * Dt, "the clock waited 60 s of film");
        foreach (var action in guided.Actions)
            Assert.AreNotEqual(ActionState.Assisted, action.State, $"waiting forever, nothing becomes Assisted by time: `{action.cue}`");
        Assert.AreEqual(ActionState.Open, Get("palm").State, "`palm` still waits to be done");
        Assert.AreEqual(0, completed.Count, "nothing completed in 60 s of waiting");
        Assert.AreEqual(HintTexts["palm"], hint.ShownText, "the hint is `palm`'s");
    }

    [Test]
    public void WaitForever_OneMoreDoesNotHold_TheVoiceRunsToTheFall_AndNoHintShows()
    {
        // User decision 2026-12-22: "Bir adim daha atiyorsun" runs into "Durduramiyorsun kendini" with no silence, so a
        // hold there split the sentence. Nobody steps here: the clock is the recording's from `one_more` on.
        StartRun();
        Assert.IsFalse(guided.Holds("one_more"), "`one_more` gets no hold");
        RunToHoldOf("step_on");
        Assert.IsTrue(guided.CompleteHeldAsAssisted(), "the trainer ends the `step_on` wait");
        while (timeline.Time < Cue("one_more") - 0.1f) Frame();
        float held = timeline.TotalHeld;
        int frames = 0;
        while (timeline.Time < Cue("kick"))
        {
            if (frames++ > 40000) Assert.Fail($"the clock stopped at {timeline.Time:0.00} s");
            Frame();
            if (timeline.Holding) Assert.Fail($"the voice waits at {timeline.Time:0.00} s, after `one_more`");
            if (hint.Shown) Assert.Fail($"a hint shows at {timeline.Time:0.00} s, after `one_more`");
        }
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, "nothing was held from `one_more` to `kick`");
        Assert.AreEqual(ActionState.Closed, Get("one_more").State, "no step: its window is just over (Closed)");
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, 1e-5f, "nothing held for `one_more`");
    }

    // ---- Points 2 and 3: the hint, its text and its arrow ----

    [TestCaseSource(nameof(Waiting))]
    public void DoingTheActionWhileTheHintShows_CompletesIt_HidesTheHintAtOnce_AndTheVoiceGoesOn(string cue)
    {
        StartRun();
        RunToHoldOf(cue);
        PrepareForHint(cue);
        RunFor(HintDelay + 0.5f);
        Assert.IsTrue(hint.Shown, $"`{cue}`: the hint shows {HintDelay + 0.5f} s into the wait");
        Assert.AreEqual(cue, hint.ShownCue, $"the hint is `{cue}`'s");
        Assert.AreEqual(ActionState.Open, Get(cue).State, $"`{cue}` is still open");
        float at = timeline.Time;

        int frames = 0;
        while (Get(cue).State == ActionState.Open)
        {
            if (frames++ > 5 * 72) Assert.Fail($"`{cue}` was not done in 5 s of doing it");
            Perform(cue);
            Frame();
            if (Get(cue).State == ActionState.Open && !hint.Shown) Assert.Fail($"`{cue}`: the hint went away before the action was done");
        }
        Assert.AreEqual(ActionState.Done, Get(cue).State, $"`{cue}`: the trainee did it, so Done, not Assisted");
        Assert.AreEqual(1, Raised(cue), $"`{cue}`: Completed raised once");
        Assert.IsFalse(hint.Shown, $"`{cue}`: the hint hides in the very frame the action is done");

        Rest();
        Frame();
        Assert.IsFalse(timeline.Holding, $"`{cue}`: the voice goes on (the hold ends on the next tick)");
        Assert.Greater(timeline.Time, at, $"`{cue}`: the clock moves on from the hold");
        Assert.IsFalse(hint.Shown, $"`{cue}`: the hint stays hidden");
    }

    [TestCaseSource(nameof(Waiting))]
    public void TheHintText_IsTheContractsLineForThatAction(string cue)
    {
        StartRun();
        RunToHoldOf(cue);
        RunFor(HintDelay + 0.5f);
        Assert.IsTrue(hint.Shown, $"`{cue}`: the hint shows");
        Assert.AreEqual(cue, hint.ShownCue, "the hint of the action the voice waits for");
        Assert.AreEqual(HintTexts[cue], hint.ShownText, $"`{cue}`: the text of the contract's table");
    }

    [TestCaseSource(nameof(WithAPosition))]
    public void TheArrow_PointsAtTheActionsTarget_WithinTenDegrees(string cue)
    {
        // Slice 3 (W1.2) points the arrow at the target in 3D only while the target is within 25 degrees of the gaze;
        // further off it moves to the edge of the view and points along the target's direction on the view plane (that
        // case is in Slice3UiTests). So the head turns to 22 degrees off the target first: outside the 20 degree look of
        // `factory` and `must_cross`, and turned only 0.2 s before the hint shows and measured 0.2 s after, so `plank`
        // (its look is 25 degrees, held 0.5 s) is not done by the look either. The arrow is placed exactly the frame
        // the hint shows. Keep the look (0.2 s before the hint + 0.2 s after = 0.4 s) under the 0.5 s gaze hold: a
        // longer run here completes `plank` and hides the hint before it is measured.
        StartRun();
        RunToHoldOf(cue);
        PrepareForHint(cue);
        RunFor(HintDelay - 0.2f);
        Assert.IsFalse(hint.Shown, $"`{cue}`: test: the hint is not up yet");
        Vector3 toTarget = TargetFor(cue) - head.position;
        Vector3 across = Vector3.Cross(toTarget, Vector3.up);
        if (across.sqrMagnitude < 1e-6f) across = Vector3.right;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(22f, across.normalized) * toTarget);
        Assert.AreEqual(22f, Vector3.Angle(head.forward, toTarget), 0.1f, "test: the head 22 degrees off the target");
        RunFor(0.4f);
        Assert.AreEqual(ActionState.Open, Get(cue).State, $"`{cue}`: test: the look did not do the action");
        Assert.IsTrue(hint.Shown, $"`{cue}`: the hint shows");
        Assert.IsNotNull(hint.Arrow, "the hint has an arrow");
        Assert.IsTrue(hint.Arrow.gameObject.activeInHierarchy, "the arrow shows with the text");
        Vector3 toFromEye = TargetFor(cue) - head.position;
        if (toFromEye.magnitude < 1.5f)
        {
            // Changed in slice 3, W2 (supervisor decision C, 2026-12-16): a target nearer to the eye than the hint panel
            // (1.5 m; here `palm` and `watch`) lies behind the arrow, so pointing at it in 3D meant pointing back at the
            // viewer. The arrow now takes the off-view rule's direction: within 20 degrees of the target's way on the
            // view plane, and no part of it towards the eye. Far targets: the check below (build note D).
            float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, head.forward), Vector3.ProjectOnPlane(toFromEye, head.forward));
            Assert.Less(onPlane, 20f, $"`{cue}`: near target: on the view plane the arrow is {onPlane:0.0} degrees off the target's way");
            Assert.LessOrEqual(Vector3.Dot(hint.Arrow.forward, head.position - hint.Arrow.position), 0f, $"`{cue}`: near target: the arrow does not point towards the eye");
            return;
        }
        Vector3 to = TargetFor(cue) - hint.Arrow.position;
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): its way on the view plane, at most 30 degrees into the depth.
        float angle = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, head.forward), Vector3.ProjectOnPlane(to, head.forward));
        Assert.Less(angle, ArrowAngle, $"`{cue}`: on the view plane, the angle between the arrow and the direction to its target");
        float tilt = Mathf.Asin(Mathf.Clamp(Vector3.Dot(hint.Arrow.forward, head.forward), -1f, 1f)) * Mathf.Rad2Deg;
        Assert.LessOrEqual(Mathf.Abs(tilt), 31f, $"`{cue}`: the arrow tilts {tilt:0.0} degrees into the depth (at most 30)");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TheArrowForTheLookAround_PointsToTheSideTurnedLess(bool turnedRight)
    {
        StartRun();
        RunToHoldOf("alone");
        // Past 40 degrees to one side and back: only that side is done.
        TurnHeadTo(turnedRight ? 45f : -45f);
        TurnHeadTo(0f);
        Assert.AreEqual(ActionState.Open, Get("alone").State, "one side only: the look around is not done");
        RunFor(HintDelay + 0.5f);
        Assert.IsTrue(hint.Shown, "the hint shows");
        Vector3 flat = Vector3.ProjectOnPlane(hint.Arrow.forward, Vector3.up).normalized;
        float toRight = Vector3.Dot(flat, head.right);
        // Tolerance: "to the side" read as within 60 degrees of straight sideways (|dot| > 0.5).
        if (turnedRight) Assert.Less(toRight, -0.5f, "turned right already: the arrow points to the left");
        else Assert.Greater(toRight, 0.5f, "turned left already: the arrow points to the right");
    }

    [Test]
    public void TheHintPanel_StandsAbout1point5mInFront_SlightlyBelowTheEyes_AndFollowsTheHeadWithALag()
    {
        StartRun();
        RunToHoldOf("factory");
        RunFor(HintDelay + 0.5f);
        Assert.IsTrue(hint.Shown, "the hint shows");
        Transform panel = hint.Panel;
        Vector3 away = panel.position - head.position;
        Vector3 level = Vector3.ProjectOnPlane(away, Vector3.up);
        // Tolerances: "about 1.5 m" read as 1.3-1.7 m; "slightly below the eye line" as 2 cm to 60 cm below.
        Assert.That(level.magnitude, Is.InRange(1.3f, 1.7f), "about 1.5 m in front");
        Assert.That(-away.y, Is.InRange(0.02f, 0.6f), "slightly below the eye line");
        Assert.Less(Vector3.Angle(level, Vector3.ProjectOnPlane(head.forward, Vector3.up)), 5f, "in front of the head after it has been still");

        // A quick turn of the head: the panel is not locked to it, it comes after.
        yaw = 60f;
        head.localRotation = Quaternion.Euler(0f, yaw, 0f);
        Frame();
        Vector3 newForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        float lagging = Vector3.Angle(Vector3.ProjectOnPlane(panel.position - head.position, Vector3.up), newForward);
        Assert.Greater(lagging, 10f, "one frame after a 60 degree turn the panel has not jumped in front: no head lock");
        RunFor(3f);
        Assert.IsTrue(hint.Shown, "the voice still waits (the factory is behind the left shoulder)");
        float settled = Vector3.Angle(Vector3.ProjectOnPlane(panel.position - head.position, Vector3.up), newForward);
        Assert.Less(settled, 5f, "3 s later it is in front of the head again: it follows");
    }

    // ---- Point 4: the trainer's escape ----

    [Test]
    public void TrainerEscape_BothIndexTriggersHeld2sDuringAHold_CompleteTheOpenActionAsAssisted_AndTheVoiceGoesOn()
    {
        BuildDirector();
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(director.VoiceWaits, "this run waits");
        RunToHoldOf("palm");
        float at = timeline.Time;

        // Tolerance: two frames either side of 2 s (the controls are stepped once a frame).
        bothIndexHeld = true;
        int justShort = Mathf.FloorToInt(EscapeHold / Dt) - 2;
        for (int i = 0; i < justShort; i++)
        {
            Frame();
            if (Get("palm").State != ActionState.Open) Assert.Fail($"`palm` completed after only {(i + 1) * Dt:0.000} s of both triggers");
        }
        int more = 0;
        while (Get("palm").State == ActionState.Open)
        {
            if (more++ > 4) Assert.Fail("both triggers held past 2 s and `palm` is still open");
            Frame();
        }
        Assert.AreEqual(EscapeHold, (justShort + more) * Dt, 2f * Dt + 1e-4f, "it completes when both triggers have been held 2 s");
        Assert.AreEqual(ActionState.Assisted, Get("palm").State, "the trainer's escape completes the open action as Assisted");
        Assert.AreEqual(1, Raised("palm"), "Completed raised once");
        Assert.AreEqual(ActionState.Assisted, completedAs[completedAs.Count - 1], "with the state Assisted");

        bothIndexHeld = false;
        Frame();
        Assert.IsFalse(timeline.Holding, "the voice goes on");
        Assert.Greater(timeline.Time, at, "from the hold");
    }

    [Test]
    public void TrainerEscape_TriggersHeld1point5s_DoNothing_NorDoesHoldingThemWhileTheVoiceSpeaks()
    {
        BuildDirector();
        director.StartRun();
        RunTo(Cue("palm") + 0.2f);
        // During the line (no hold): 3 s of both triggers change nothing.
        bothIndexHeld = true;
        RunFor(3f);
        Assert.IsFalse(timeline.Holding, "test: still inside the `palm` line");
        Assert.AreEqual(ActionState.Open, Get("palm").State, "both triggers while the voice speaks do nothing");
        bothIndexHeld = false;

        RunToHoldOf("palm");
        bothIndexHeld = true;
        RunFor(TooShortEscape);
        Assert.AreEqual(ActionState.Open, Get("palm").State, "both triggers held 1.5 s in a hold: nothing");
        Assert.IsTrue(timeline.Holding, "the voice still waits");
        bothIndexHeld = false;
        Frame();
        bothIndexHeld = true;
        RunFor(TooShortEscape);
        Assert.AreEqual(ActionState.Open, Get("palm").State, "two holds of 1.5 s with a let-go between are not 2 s held together");
        Assert.IsTrue(timeline.Holding, "the voice still waits");
        Assert.AreEqual(0, completed.Count, "nothing completed");
    }

    // ---- Point 5: waitForever off is slice 1 ----

    [Test]
    public void WaitForeverOff_Slice1Behaviour_EachWaitRunsItsLimitThenTheFilmDoesIt_WorstCase46s()
    {
        settings.waitForever = false;
        Assert.AreEqual(46f, guided.WorstCaseHold, 1e-4f, "slice 1's worst case: 46 s");
        // Slice 1's table: the limits of the seven waiting actions; `one_more` does not wait.
        var limits = new Dictionary<string, float>
        {
            { "palm", 8f }, { "factory", 6f }, { "watch", 8f }, { "alone", 6f },
            { "must_cross", 6f }, { "plank", 6f }, { "step_on", 6f },
        };
        StartRun();
        Assert.IsFalse(guided.WaitForever, "this run is slice 1's");
        Assert.IsFalse(guided.Holds("one_more"), "slice 1: `one_more` does not hold");
        RunTo(Cue("end") + 1f);
        // Tolerance: a hold ends on a frame (slice 1 contract: "within a frame").
        foreach (var pair in limits)
        {
            Assert.AreEqual(ActionState.Assisted, Get(pair.Key).State, $"nobody did `{pair.Key}`: after its limit the film did it");
            Assert.AreEqual(pair.Value, Get(pair.Key).HeldSeconds, Dt + 1e-3f, $"`{pair.Key}` waited its limit of {pair.Value} s");
        }
        Assert.AreEqual(ActionState.Closed, Get("one_more").State, "`one_more` did not wait: Closed");
        Assert.AreEqual(0f, Get("one_more").HeldSeconds, 1e-5f, "nothing held for `one_more`");
        Assert.AreEqual(46f, timeline.TotalHeld, Dt + 1e-3f, "the holds add up to 46 s within a frame");
        Assert.IsFalse(timeline.Holding, "nothing holds at the end");
    }

    // ---- Point 6 (the parts without a frame loop; the loop itself is in Slice2FilmTests) ----

    [Test]
    public void InIdleUnderVoiceWaits_TheRunDoesNotStartByItself_ATriggerStartsIt_AndTheIdleTextSaysSo()
    {
        BuildDirector();
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "Idle");
        Assert.AreEqual(IdleText, fader.FilmText, "A1: the Idle text");
        Assert.IsFalse(director.StartsByItself, "A1: under VoiceWaits Idle does not start by itself");
        for (int i = 0; i < Mathf.RoundToInt(10f / Dt); i++) trainer.Tick(Dt, false, false, false, false, false);
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "no trigger, no run");
        trainer.Tick(Dt, false, false, false, true, false);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "a trigger starts the run");
        Assert.IsTrue(director.VoiceWaits, "as a VoiceWaits run");

        settings.interaction = InteractionModel.FixedFilm;
        Assert.IsTrue(director.StartsByItself, "A1: the auto start is kept for FixedFilm");
    }

    // ---- Point 7: the watch face from behind (stand-in watch; the scene's own watch is checked below) ----

    static MeshRenderer Part(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>();
        return go.AddComponent<MeshRenderer>();
    }

    static bool Drawn(Renderer r) => r.enabled && r.gameObject.activeInHierarchy;

    [Test]
    public void TheWatchFace_AndDigits_AreNotDrawnFromBehind_TheCaseAndStrapStay()
    {
        var watchObject = new GameObject("Wristwatch");
        created.Add(watchObject);
        var watch = watchObject.AddComponent<Wristwatch>();
        var model = new GameObject("Model").transform;
        model.SetParent(watchObject.transform, false);
        var watchCase = Part(model, "Case");
        var strap = Part(model, "Strap");
        var face = Part(model, "Face");
        var digits = Part(face.transform, "Digits");
        watchObject.transform.SetPositionAndRotation(new Vector3(-0.2f, 1.2f, 0.3f), Quaternion.Euler(20f, 35f, -70f));
        // The stand-in's face looks out along the Model's +y (Wristwatch's documented frame).
        Vector3 normal = model.up;
        Vector3 facePoint = face.transform.position;

        watch.UpdateFace(facePoint + normal * 0.3f + model.right * 0.05f);
        Assert.IsTrue(watch.FaceVisible, "seen from the front");
        Assert.IsTrue(Drawn(face) && Drawn(digits), "from the front the face and digits are drawn");
        watch.UpdateFace(facePoint - normal * 0.3f);
        Assert.IsFalse(watch.FaceVisible, "seen from behind");
        Assert.IsFalse(Drawn(face), "A5: from behind the face is not drawn");
        Assert.IsFalse(Drawn(digits), "A5: from behind the digits are not drawn");
        Assert.IsTrue(Drawn(watchCase) && Drawn(strap), "A5: the case and strap stay visible from all sides");
        watch.UpdateFace(facePoint - normal * 0.01f + model.right * 0.3f);
        Assert.IsFalse(Drawn(face) || Drawn(digits), "from just behind the face's plane, at a grazing angle: not drawn");
        watch.UpdateFace(facePoint + normal * 0.3f);
        Assert.IsTrue(Drawn(face) && Drawn(digits), "back in front: drawn again");
        Assert.IsTrue(Drawn(watchCase) && Drawn(strap), "the case and strap were never hidden");
    }

    // ---- Point 8 (the parts that need no Awake; the real sources are in Slice2FilmTests) ----

    [Test]
    public void InnerVoices_ASitsRightOfTheHeadAtEarHeight_BLeft_BsDoublesBackLeftAndFrontLeft()
    {
        var audio = Make<FilmAudio>("FilmAudio");
        Vector3 a = audio.HeadOffset(FilmAudio.Placement.RightOfHead);
        Vector3 b = audio.HeadOffset(FilmAudio.Placement.LeftOfHead);
        // Tolerances: "about 0.5 m" and "about 0.3 m" read as +-0.1 m; "at ear height" as within 5 cm.
        Assert.That(a.x, Is.InRange(0.4f, 0.6f), "A6: A about 0.5 m to the right of the head");
        Assert.AreEqual(0f, a.y, 0.05f, "A6: A at ear height");
        Assert.AreEqual(0f, a.z, 0.1f, "A6: A beside the head");
        Assert.That(b.x, Is.InRange(-0.4f, -0.2f), "A6: B about 0.3 m to the left of the head");
        Assert.AreEqual(0f, b.z, 0.1f, "A6: B beside the head");
        var doubles = FilmAudio.DoubleDirections;
        Assert.AreEqual(2, doubles.Length, "A6: two doubles");
        Assert.IsTrue(doubles.All(d => d.x < 0f), "both on the left");
        Assert.IsTrue(doubles.Any(d => d.z < 0f) && doubles.Any(d => d.z > 0f), "one back-left, one front-left");
    }

    // ---- The shipped settings asset against part A's numbers ----

    [Test]
    public void ShippedSettings_HoldPartAsNumbers()
    {
        var s = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(s, "Assets/Settings/PrototypeSettings.asset");
        Assert.AreEqual(InteractionModel.VoiceWaits, s.interaction, "VoiceWaits");
        Assert.IsTrue(s.waitForever, "A2: waitForever = true");
        Assert.AreEqual(6f, s.hintDelay, 1e-4f, "A3: hintDelay 6 s");
        Assert.AreEqual(2f, s.trainerEscapeHold, 1e-4f, "A2: both index triggers held 2 s");
    }
}

/// <summary>
/// Point 7 on the scene's own watch (Assets/Scenes/Site.unity, opened read-only, nothing saved): its face and digits are
/// not drawn from behind, the rest of it stays as it was. Front is where the digits read from (a text mesh reads
/// towards its -z, as SiteSceneTests checks for the clocks), not the code's idea of the face's normal.
/// </summary>
public class Slice2WatchSceneTests
{
    static bool UnderFaceOrDigits(Transform t, Transform model)
    {
        for (; t != null && t != model; t = t.parent)
        {
            if (t.name == "Face" || t.name == "Digits") return true;
        }
        return false;
    }

    [Test]
    public void TheScenesWatch_DrawsItsFaceAndDigitsOnlyFromTheFront_TheRestStaysAsItWas()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Site.unity", OpenSceneMode.Single);
        try
        {
            var director = Object.FindFirstObjectByType<FilmDirector>();
            Assert.IsNotNull(director, "FilmDirector in the scene");
            var watch = new SerializedObject(director).FindProperty("watch").objectReferenceValue as Wristwatch;
            Assert.IsNotNull(watch, "FilmDirector.watch");
            var digitsText = watch.GetComponentInChildren<TextMesh>(true);
            Assert.IsNotNull(digitsText, "the watch's digits");
            var renderers = watch.GetComponentsInChildren<Renderer>(true);
            var faceParts = renderers.Where(r => UnderFaceOrDigits(r.transform, watch.transform)).ToArray();
            var rest = renderers.Except(faceParts).ToArray();
            Assert.IsNotEmpty(faceParts, "the watch has its face and digits under children named Face or Digits");
            Assert.IsNotEmpty(rest, "and a case or strap besides");
            var saved = renderers.ToDictionary(r => r, r => r.enabled);
            try
            {
                Vector3 at = digitsText.transform.position;
                Vector3 reads = -digitsText.transform.forward;
                watch.UpdateFace(at + reads * 0.3f);
                foreach (var r in faceParts) Assert.IsTrue(r.enabled, $"from the front {r.name} is drawn");
                watch.UpdateFace(at - reads * 0.3f);
                foreach (var r in faceParts) Assert.IsFalse(r.enabled, $"A5: from behind {r.name} is not drawn");
                foreach (var r in rest) Assert.AreEqual(saved[r], r.enabled, $"A5: {r.name} (case or strap) stays as it was from all sides");
                Assert.IsTrue(rest.Any(r => saved[r]), "test: at least one case or strap renderer is enabled in the scene");
            }
            finally
            {
                foreach (var pair in saved)
                {
                    if (pair.Key != null) pair.Key.enabled = pair.Value;
                }
            }
        }
        finally
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
