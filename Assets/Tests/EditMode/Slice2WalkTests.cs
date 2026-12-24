// Edit mode acceptance checks of slice 2, part B (docs/INTERACTION_PLAN.md, "Build contract, slice 2", "What the tests
// must show (part B)"), written from the contract's text by someone who did not write the code: the thumbsticks' walk
// and turn and the limits (point 1), the transparent walls under real walking (2), the two steps and the backward limit
// after `one_more` (3), the start placement (5). Point 4 (a whole run: no rig movement but walk, turn, drop and slip)
// needs the film's frame loop and cues and is in the play mode suite (Slice2FilmTests).
// A film is built around the controls but never started by Unity: FilmDirector.StartRun and GoIdle are called by hand,
// the clock is moved with AdvanceTo or Tick, WalkControls.Step(dt, move, turn) gets the stick values. Real walking is
// the head transform moved in the room.
// The plank frame of the fixture: the start spot 0.6 m before the slab edge at the origin, facing +z, so a head's
// s is its world z and its d its world x. Expected values are the contract's numbers written out here, never read back
// from the settings or the code under test.
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class Slice2WalkTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;

    // B1
    const float SlabSpeed = 0.6f, PlankSpeed = 0.35f, DeadZone = 0.2f, MaxEase = 0.2f;
    const float SnapAngle = 30f, SnapFlick = 0.7f, SnapRearm = 0.3f, SmoothTurnRate = 60f;
    // B2 (user feedback 2026-12-23: forward 2.0 and 3.5, were 1.0 and 2.0; the plank's sides 0.45, were 0.35)
    const float ForwardAtStart = 0.1f, ForwardFromStepOn = 2.0f, ForwardFromOneMore = 3.5f;
    const float Backward = -1.5f, BackwardAfterOneMore = 0.6f, SideSlab = 0.75f, SidePlank = 0.45f, NarrowFrom = 0.15f;
    // B3 (user feedback 2026-12-23: shown within 0.10 m, was 0.25; no wall on the slab)
    const float WallShowDistance = 0.10f, WallOpacityAt = 0.5f, WallOpacityPast = 0.8f, WallHeight = 2.5f;
    /// <summary>"About 50 %" and "about 80 %": read as +-5 points.</summary>
    const float About = 0.05f;
    // B4, B5
    const float StepOnS = 0.3f, OneMoreS = 1.2f, StartS = -0.6f;

    /// <summary>Speeds: +-0.01 m/s (float through the rig's transforms and the frame quantisation of the ease).</summary>
    const float SpeedTolerance = 0.01f;
    /// <summary>Positions at a limit or a placement: 1 mm (float through the rig's transforms).</summary>
    const float Exact = 1e-3f;

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    ComfortVignette vignette;
    RigPlacement placement;
    ViewFader fader;
    FilmDirector director;
    WalkControls walk;
    HintDisplay hint;
    Transform rig, head, startSpot, plankStart;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);

        startSpot = Spot("StartSpot", new Vector3(0f, 0f, StartS));
        plankStart = Spot("PlankStart", Vector3.zero);
        // The room: the rig stands anywhere and turned, the head somewhere in it.
        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;
        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.Settings = settings;
        vignette = Make<ComfortVignette>("Vignette");
        SetPrivate(vignette, "settings", settings);
        placement = Make<RigPlacement>("Placement");
        SetPrivate(placement, "settings", settings);
        SetPrivate(placement, "rig", rig);
        SetPrivate(placement, "startSpot", startSpot);
        SetPrivate(placement, "head", head);
        SetPrivate(placement, "vignette", vignette);
        fader = Make<ViewFader>("Fader");
        director = Make<FilmDirector>("Director");
        SetPrivate(director, "settings", settings);
        SetPrivate(director, "timeline", timeline);
        SetPrivate(director, "placement", placement);
        SetPrivate(director, "head", head);
        SetPrivate(director, "fader", fader);
        director.Actions = guided;
        walk = Make<WalkControls>("WalkControls");
        walk.Settings = settings;
        walk.Director = director;
        walk.Placement = placement;
        hint = Make<HintDisplay>("HintDisplay");
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
        hint.PlankStart = plankStart;
        director.GoIdle();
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

    // ---- The stand-in film ----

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

    float Cue(string name) => table.TimeOf(name);

    GuidedAction Get(string cue)
    {
        var action = guided.Find(cue);
        Assert.IsNotNull(action, $"the table has an action that opens at `{cue}`");
        return action;
    }

    /// <summary>The head's s and d in the fixture's plank frame.</summary>
    float S => head.position.z;
    float D => head.position.x;

    static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

    float HeadYaw() => Vector3.SignedAngle(Vector3.forward, Level(head.forward), Vector3.up);

    void StartRun()
    {
        director.StartRun();
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
        Assert.IsTrue(director.WalkMode, "B1: VoiceWaits is walk mode");
        Assert.IsTrue(walk.Active, "the sticks work in a running walk-mode run");
    }

    /// <summary>The head turned in the world to this yaw, pitched down this much (degrees), no roll.</summary>
    void Face(float yawDegrees, float pitchDown = 0f) => head.rotation = Quaternion.Euler(pitchDown, yawDegrees, 0f);

    /// <summary>Real walking: the head moved to (s, d) at eye height above the slab.</summary>
    void PutHead(float s, float d) => head.position = new Vector3(d, EyeHeight, s);

    /// <summary>One frame of the sticks, then the detection (so a step counts in the frame the head gets there).</summary>
    void Step(Vector2 move, Vector2 turn)
    {
        walk.Step(Dt, move, turn);
        guided.Step(Dt);
    }

    /// <summary>The stick held for the given time; the head's position after each frame (index 0: before).</summary>
    List<Vector3> Walk(Vector2 move, float seconds)
    {
        var path = new List<Vector3> { head.position };
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++)
        {
            Step(move, Vector2.zero);
            path.Add(head.position);
        }
        return path;
    }

    void Turn(float x, int frames)
    {
        for (int i = 0; i < frames; i++) Step(Vector2.zero, new Vector2(x, 0f));
    }

    static float LevelSpeed(List<Vector3> path, int from, int to) => Level(path[to] - path[from]).magnitude / ((to - from) * Dt);

    /// <summary>The clock moved on to the given film time; every wait on the way is ended by the trainer.</summary>
    void ClockTo(float filmTime)
    {
        int guard = 0;
        while (timeline.Time < filmTime - 1e-4f)
        {
            if (guard++ > 100) Assert.Fail($"the clock never reached {filmTime:0.00} s: it stands at {timeline.Time:0.00} s");
            timeline.AdvanceTo(filmTime);
            if (!timeline.Holding) continue;
            Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait at {timeline.Time:0.00} s");
            timeline.Tick(0f);
        }
    }

    /// <summary>One whole frame: sticks, clock, detection, hint.</summary>
    void FilmFrame(Vector2 move)
    {
        walk.Step(Dt, move, Vector2.zero);
        timeline.Tick(Dt);
        guided.Step(Dt);
        hint.Step(Dt);
    }

    // ---- Point 5: the start placement ----

    [TestCase(0f, 0f, 0f, 0f)]
    [TestCase(1.2f, -0.7f, 135f, 0f)]
    [TestCase(-2.5f, 3.1f, -60f, 0f)]
    [TestCase(0.4f, 0.9f, 200f, 55f)]
    [TestCase(-0.8f, -1.6f, 80f, -25f)]
    public void TheStartPlacement_PutsTheHeadAtSMinus0point6D0_LookingAlongThePlank_WhateverItsRoomPositionAndYaw(float x, float z, float yaw, float pitchDown)
    {
        head.localPosition = new Vector3(x, EyeHeight, z);
        head.localRotation = Quaternion.Euler(pitchDown, yaw, 0f);
        director.StartRun();
        Assert.AreEqual(1f, fader.FilmLevel, 1e-4f, "B5: placed while the view is black");
        Assert.AreEqual(StartS, S, Exact, "B5: the head on the start spot, s = -0.6");
        Assert.AreEqual(0f, D, Exact, "B5: d = 0");
        Assert.Less(Vector3.Angle(Level(head.forward), Vector3.forward), 0.5f, "B5: the head's yaw looks along the plank");
    }

    [Test]
    public void GoingIdle_ClearsTheWalkAndTurn_InTheBlack_AndTheNextStartPlacesTheHeadAgain()
    {
        // The snap turn (slice 3, W1.3, made the smooth turn the default; the snap stays with smoothTurn false).
        settings.smoothTurn = false;
        StartRun();
        Face(0f);
        Walk(new Vector2(0.5f, 1f), 0.6f);
        Turn(1f, 3);
        Turn(0f, 3);
        Assert.Greater(placement.Walk.magnitude, 0.1f, "test: the stick walked");
        Assert.AreEqual(SnapAngle, placement.Turn, 0.01f, "test: the stick turned");

        director.GoIdle();
        Assert.AreEqual(1f, fader.FilmLevel, 1e-4f, "Idle is black");
        Assert.AreEqual(0f, placement.Walk.magnitude, 1e-6f, "B1: the walk offset is reset at Idle");
        Assert.AreEqual(0f, placement.Turn, 1e-6f, "B1: the turn offset is reset at Idle");
        Assert.AreEqual(0f, placement.TurnShift.magnitude, 1e-6f, "and what the turn shifted");

        head.localPosition = new Vector3(1f, EyeHeight, 1.4f);
        head.localRotation = Quaternion.Euler(0f, 70f, 0f);
        director.StartRun();
        Assert.AreEqual(StartS, S, Exact, "the next run starts at s = -0.6");
        Assert.AreEqual(0f, D, Exact, "and d = 0");
        Assert.Less(Vector3.Angle(Level(head.forward), Vector3.forward), 0.5f, "looking along the plank");
    }

    // ---- Point 1: the left stick ----

    [Test]
    public void TheLeftStick_WalksAlongTheHeadsLevelForwardAndRight_At0point6mPerSecondOnTheSlab()
    {
        StartRun();
        // Looking 30 degrees off the plank and 20 degrees down: the walk goes along the level part of the gaze.
        Face(30f, 20f);
        float eyeY = head.position.y;
        var path = Walk(new Vector2(0f, 1f), 1f);
        Assert.Less(S, ForwardAtStart - 0.05f, "test: the walk stayed clear of the forward limit");
        Assert.Less(D, SideSlab - 0.05f, "test: and of the side limit");
        // The ease is over by 0.2 s: full speed from 0.25 s to 0.75 s.
        Assert.AreEqual(SlabSpeed, LevelSpeed(path, 18, 54), SpeedTolerance, "B1: 0.6 m/s at full tilt on the slab");
        for (int i = 1; i < path.Count; i++)
        {
            if (LevelSpeed(path, i - 1, i) > SlabSpeed + SpeedTolerance) Assert.Fail($"frame {i}: {LevelSpeed(path, i - 1, i):0.000} m/s, over 0.6 m/s");
        }
        Assert.Less(Vector3.Angle(Level(path[54] - path[18]), Level(head.forward)), 1f, "B1: along the head's horizontal forward");
        Assert.AreEqual(eyeY, head.position.y, 1e-5f, "B1: horizontal: the eye height does not change");

        Walk(Vector2.zero, 0.4f);
        var side = Walk(new Vector2(1f, 0f), 0.6f);
        Assert.Less(D, SideSlab - 0.05f, "test: clear of the side limit");
        Assert.Less(Vector3.Angle(Level(side[36] - side[18]), Level(head.right)), 1f, "B1: the stick to the right walks to the head's right");
        Assert.AreEqual(SlabSpeed, LevelSpeed(side, 18, 36), SpeedTolerance, "at the same speed");
    }

    [Test]
    public void TheLeftStick_WalksAt0point35mPerSecondOnceTheHeadIsPastTheSlabEdge()
    {
        StartRun();
        ClockTo(Cue("step_on") + 0.1f);
        Face(0f);
        PutHead(0.05f, 0f);
        var path = Walk(new Vector2(0f, 1f), 1.5f);
        Assert.Less(S, ForwardFromStepOn - 0.05f, "test: clear of the forward limit");
        Assert.AreEqual(PlankSpeed, LevelSpeed(path, 18, 90), SpeedTolerance, "B1: 0.35 m/s once s > 0");
        for (int i = 1; i < path.Count; i++)
        {
            if (LevelSpeed(path, i - 1, i) > PlankSpeed + SpeedTolerance) Assert.Fail($"frame {i}: {LevelSpeed(path, i - 1, i):0.000} m/s past the edge, over 0.35 m/s");
        }
    }

    [Test]
    public void TheLeftStick_HasADeadZoneOf0point2()
    {
        StartRun();
        Face(0f);
        Vector3 from = head.position;
        Walk(new Vector2(0f, DeadZone - 0.01f), 1f);
        Walk(new Vector2(0.14f, 0.14f), 1f);
        Assert.Less(Vector3.Distance(from, head.position), 1e-4f, "B1: the stick inside the 0.2 dead zone does not walk");
        Walk(new Vector2(0f, DeadZone + 0.05f), 1f);
        Assert.Greater(Vector3.Distance(from, head.position), 1e-3f, "just outside it, it walks");
    }

    [Test]
    public void TheStickWalk_ReachesSpeedAndStops_WithinTwoTenthsOfASecond()
    {
        StartRun();
        Face(0f);
        int ease = Mathf.CeilToInt(MaxEase / Dt);
        var go = Walk(new Vector2(0f, 1f), 0.5f);
        // Tolerance: one frame after 0.2 s.
        Assert.GreaterOrEqual(LevelSpeed(go, ease + 1, ease + 2), SlabSpeed - SpeedTolerance, "B1: full speed within 0.2 s");
        var stop = Walk(Vector2.zero, 0.5f);
        Assert.Less(Level(stop[ease + 2] - stop[ease + 1]).magnitude, 1e-5f, "B1: stopped within 0.2 s of letting go");
        Assert.Less(Level(stop[stop.Count - 1] - stop[ease + 1]).magnitude, 1e-5f, "and stays stopped");
    }

    [Test]
    public void TheComfortVignette_NarrowsWhileTheStickWalksTheTrainee()
    {
        StartRun();
        Face(0f);
        Walk(Vector2.zero, 0.1f);
        Assert.IsFalse(vignette.Moving, "open while nothing moves the trainee");
        Walk(new Vector2(0f, 1f), 0.3f);
        Assert.IsTrue(vignette.Moving, "B1: narrowed while the stick walks the trainee");
        Walk(Vector2.zero, 0.4f);
        Assert.IsFalse(vignette.Moving, "open again once the stick walk has stopped");
    }

    [TestCase("forward from the start")]
    [TestCase("forward from step_on")]
    [TestCase("forward from one_more")]
    [TestCase("backward")]
    [TestCase("right on the slab")]
    [TestCase("left on the slab")]
    [TestCase("right on the plank")]
    [TestCase("left on the plank")]
    public void TheStick_StopsAtTheLimit_AndNeverPassesIt(string which)
    {
        StartRun();
        Face(0f);
        Vector2 move;
        bool alongS;
        float limit;
        switch (which)
        {
            case "forward from the start": move = new Vector2(0f, 1f); alongS = true; limit = ForwardAtStart; break;
            case "forward from step_on":
                ClockTo(Cue("step_on") + 0.1f);
                move = new Vector2(0f, 1f); alongS = true; limit = ForwardFromStepOn; break;
            case "forward from one_more":
                ClockTo(Cue("step_on") + 0.1f);
                PutHead(ForwardFromStepOn, 0f);
                ClockTo(Cue("one_more") + 0.1f);
                move = new Vector2(0f, 1f); alongS = true; limit = ForwardFromOneMore; break;
            case "backward": move = new Vector2(0f, -1f); alongS = true; limit = Backward; break;
            case "right on the slab": move = new Vector2(1f, 0f); alongS = false; limit = SideSlab; break;
            case "left on the slab": move = new Vector2(-1f, 0f); alongS = false; limit = -SideSlab; break;
            case "right on the plank":
                ClockTo(Cue("step_on") + 0.1f);
                PutHead(0.5f, 0f);
                move = new Vector2(1f, 0f); alongS = false; limit = SidePlank; break;
            case "left on the plank":
                ClockTo(Cue("step_on") + 0.1f);
                PutHead(0.5f, 0f);
                move = new Vector2(-1f, 0f); alongS = false; limit = -SidePlank; break;
            default: Assert.Fail(which); return;
        }
        bool upper = limit > (alongS ? S : D);
        float most = alongS ? S : D;
        // 10 s: from the start spot to s = 2.0 is 0.6 m at 0.6 m/s and 2.0 m at 0.35 m/s, about 6.7 s.
        int frames = Mathf.RoundToInt(10f / Dt);
        for (int i = 0; i < frames; i++)
        {
            Step(move, Vector2.zero);
            float now = alongS ? S : D;
            most = upper ? Mathf.Max(most, now) : Mathf.Min(most, now);
        }
        if (upper) Assert.LessOrEqual(most, limit + Exact, $"B2: {which}: the stick never takes the head past {limit} m");
        else Assert.GreaterOrEqual(most, limit - Exact, $"B2: {which}: the stick never takes the head past {limit} m");
        Assert.AreEqual(limit, alongS ? S : D, Exact, $"B1: {which}: the walk stops at the limit");
    }

    // ---- Point 1: the right stick ----

    [Test]
    public void TheRightStick_SnapsThirtyDegreesPerFlick_AboutTheHead_AndOnlyAgainOnceReArmed()
    {
        // The snap turn (slice 3, W1.3, made the smooth turn the default; the snap stays with smoothTurn false).
        settings.smoothTurn = false;
        StartRun();
        Face(0f);
        Vector3 at = head.position;
        float start = HeadYaw();
        float Turned() => Mathf.DeltaAngle(start, HeadYaw());

        Turn(1f, 20);
        Assert.AreEqual(SnapAngle, Turned(), 0.01f, "B1: one flick to the right turns 30 degrees to the right, once");
        Turn(0.5f, 20);
        Assert.AreEqual(SnapAngle, Turned(), 0.01f, "the stick between 0.3 and 0.7: nothing more");
        Turn(1f, 20);
        Assert.AreEqual(SnapAngle, Turned(), 0.01f, "not re-armed (never back under 0.3): no second turn");
        Turn(SnapRearm - 0.05f, 2);
        Turn(SnapFlick - 0.05f, 10);
        Assert.AreEqual(SnapAngle, Turned(), 0.01f, "re-armed, but 0.65 is not a flick past 0.7");
        Turn(SnapFlick + 0.05f, 10);
        Assert.AreEqual(2f * SnapAngle, Turned(), 0.01f, "past 0.7 after re-arming: 30 degrees more");
        Turn(0f, 2);
        Turn(-1f, 10);
        Assert.AreEqual(SnapAngle, Turned(), 0.01f, "a flick to the left turns 30 degrees back");
        Assert.AreEqual(0f, Level(head.position - at).magnitude, 1e-4f, "B1: the rig turns about the head's vertical axis: the head stays put");
        Assert.AreEqual(at.y, head.position.y, 1e-5f, "at the same height");
    }

    [Test]
    public void SmoothTurn_TurnsAt60DegreesPerSecond()
    {
        settings.smoothTurn = true;
        // Slice 3 (W1.3) made the full rate 90 degrees per second and eases the rate over about 0.1 s; this slice 2
        // check keeps B1's 60 degrees per second by setting it, and measures the rate once the ease is over (the
        // slice 3 rate, dead zone and ease are in Slice3UiTests).
        settings.smoothTurnSpeed = SmoothTurnRate;
        StartRun();
        Face(0f);
        Vector3 at = head.position;
        Turn(1f, 18);
        float start = HeadYaw();
        Turn(1f, 72);
        // Tolerance: 1.5 degrees (a frame is 0.83 degrees at 60 degrees per second).
        Assert.AreEqual(SmoothTurnRate, Mathf.DeltaAngle(start, HeadYaw()), 1.5f, "B1: smoothTurn turns at 60 degrees per second");
        // Let go: the eased stop (W1.3, about 0.1 s) is over within 10 frames; from then on nothing turns.
        Turn(0f, 10);
        float after = HeadYaw();
        Turn(0f, 10);
        Assert.AreEqual(after, HeadYaw(), 0.01f, "and stops with the stick");
        Assert.AreEqual(0f, Level(head.position - at).magnitude, 1e-4f, "about the head");
    }

    // ---- Point 2: the transparent walls under real walking ----

    void AssertHidden(WallId id, string what)
    {
        Assert.Less(walk.Opacity(id), 1e-3f, $"{what}: {id} opacity");
        var r = walk.Wall(id);
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return;
        var block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        Assert.Less(block.GetColor("_BaseColor").a, 1e-3f, $"{what}: {id} is drawn but must be invisible");
    }

    [TestCase("front")]
    [TestCase("front from step_on")]
    [TestCase("front from one_more")]
    [TestCase("plank side")]
    public void RealWalkingPastALimit_ShowsItsWall_HiddenBeyond0point10m_About50PercentAtIt_About80PercentPast_AndNothingElse(string which)
    {
        StartRun();
        Face(0f);
        WallId id;
        // Where the head stands for a given distance inside the wall (negative: past it), as (s, d).
        System.Func<float, Vector2> at;
        bool across;
        float line;
        switch (which)
        {
            case "front": id = WallId.Front; across = true; line = ForwardAtStart; at = inside => new Vector2(ForwardAtStart - inside, 0f); break;
            case "front from step_on":
                ClockTo(Cue("step_on") + 0.1f);
                id = WallId.Front; across = true; line = ForwardFromStepOn; at = inside => new Vector2(ForwardFromStepOn - inside, 0f); break;
            case "front from one_more":
                ClockTo(Cue("step_on") + 0.1f);
                PutHead(1.0f, 0f);
                Step(Vector2.zero, Vector2.zero);
                ClockTo(Cue("one_more") + 0.1f);
                id = WallId.Front; across = true; line = ForwardFromOneMore; at = inside => new Vector2(ForwardFromOneMore - inside, 0f); break;
            case "plank side":
                ClockTo(Cue("step_on") + 0.1f);
                id = WallId.PlankRight; across = false; line = SidePlank; at = inside => new Vector2(0.6f, SidePlank - inside); break;
            default: Assert.Fail(which); return;
        }
        Vector3 walkBefore = placement.Walk;
        float turnBefore = placement.Turn;
        float Opacity(float inside)
        {
            Vector2 sd = at(inside);
            PutHead(sd.x, sd.y);
            Step(Vector2.zero, Vector2.zero);
            return walk.Opacity(id);
        }

        Opacity(0.30f);
        AssertHidden(id, $"{which}: 0.30 m from the wall");
        Opacity(0.25f);
        AssertHidden(id, $"{which}: 0.25 m from the wall (shown there until 2026-12-23)");
        Opacity(WallShowDistance + 0.01f);
        AssertHidden(id, $"{which}: 0.11 m from the wall (B3: invisible further than 0.10 m)");
        // How it rises between 0.10 m and the wall is not in the contract: only that it shows and does not overshoot the 50 %.
        Assert.That(Opacity(0.05f), Is.InRange(1e-3f, WallOpacityAt + About), $"{which}: 0.05 m from the wall it shows, at most about 50 %");
        Assert.AreEqual(WallOpacityAt, Opacity(0f), About, $"{which}: about 50 % at the wall");
        var r = walk.Wall(id);
        Assert.IsNotNull(r, $"{which}: the wall exists");
        Assert.IsTrue(r.enabled && r.gameObject.activeInHierarchy, $"{which}: the wall is drawn");
        // B3: vertical, from the walking surface (the slab, y = 0) up to 2.5 m, standing at the limit.
        Bounds b = r.bounds;
        Assert.AreEqual(0f, b.min.y, 0.05f, $"{which}: the wall starts at the walking surface");
        Assert.AreEqual(WallHeight, b.max.y, 0.05f, $"{which}: up to 2.5 m");
        if (across)
        {
            Assert.AreEqual(line, b.center.z, 0.02f, $"{which}: across the walk at s = {line}");
            Assert.Less(b.size.z, 0.05f, $"{which}: a thin wall across");
        }
        else
        {
            Assert.AreEqual(line, b.center.x, 0.02f, $"{which}: along the side at d = {line}");
            Assert.Less(b.size.x, 0.05f, $"{which}: a thin wall along");
        }
        Assert.AreEqual(WallOpacityPast, Opacity(-0.2f), About, $"{which}: about 80 % past it");

        Assert.AreEqual(0f, (placement.Walk - walkBefore).magnitude, 1e-6f, $"{which}: B2: real walking past the limit moves nothing");
        Assert.AreEqual(turnBefore, placement.Turn, 1e-6f, $"{which}: and turns nothing");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, $"{which}: the run goes on");

        if (which == "plank side")
        {
            PutHead(0.6f, 0f);
            Step(Vector2.zero, Vector2.zero);
            AssertHidden(WallId.PlankLeft, "a head in the middle of the plank (0.45 m from each side)");
            AssertHidden(WallId.PlankRight, "a head in the middle of the plank (0.45 m from each side)");
            // A lean or a step of up to 0.35 m from the rest line shows nothing (2026-12-23: from 0.10 m before).
            PutHead(0.6f, SidePlank - WallShowDistance - 0.01f);
            Step(Vector2.zero, Vector2.zero);
            AssertHidden(WallId.PlankRight, "0.34 m off the rest line");
        }
    }

    // ---- No wall on the slab (user feedback 2026-12-23) ----

    static readonly WallId[] NeverDrawn = { WallId.Back, WallId.SlabLeft, WallId.SlabRight, WallId.StepLeft, WallId.StepRight };

    void AssertNoWallDrawn(string what)
    {
        foreach (WallId id in System.Enum.GetValues(typeof(WallId)))
        {
            var r = walk.Wall(id);
            Assert.IsFalse(r != null && r.enabled && r.gameObject.activeInHierarchy, $"{what}: {id} is drawn (opacity {walk.Opacity(id):0.00})");
            Assert.Less(walk.Opacity(id), 1e-3f, $"{what}: {id} opacity");
        }
    }

    /// <summary>The heads at (s, d) on the slab (s &lt;= 0) and beside it, out past its side and backward limits.</summary>
    static IEnumerable<Vector2> SlabHeads()
    {
        for (float s = -2.2f; s <= 1e-4f; s += 0.1f)
            for (float d = -1.2f; d <= 1.2f + 1e-4f; d += 0.1f)
                yield return new Vector2(s, d);
    }

    [TestCase("start")]
    [TestCase("step_on")]
    [TestCase("one_more done")]
    public void NoWallRendersOnTheSlab_WhereverTheHeadWalks_AndTheStickLimitsThereStillHold(string when)
    {
        // User feedback 2026-12-23: "only along the middle of the plank, not in other places". The slab's side walls,
        // the backward wall and the step walls at the narrowing are never drawn; their limits still clamp the stick.
        StartRun();
        Face(0f);
        if (when != "start") ClockTo(Cue("step_on") + 0.1f);
        if (when == "one_more done")
        {
            PutHead(OneMoreS - 0.1f, 0f);
            Step(Vector2.zero, Vector2.zero);
            ClockTo(Cue("one_more") + 0.1f);
            PutHead(OneMoreS + 0.1f, 0f);
            Step(Vector2.zero, Vector2.zero);
            Step(Vector2.zero, Vector2.zero);
            Assert.AreEqual(BackwardAfterOneMore, walk.Limits.backward, 1e-4f, "test: the backward limit is 0.6");
        }
        int heads = 0;
        foreach (var at in SlabHeads())
        {
            PutHead(at.x, at.y);
            Step(Vector2.zero, Vector2.zero);
            AssertNoWallDrawn($"{when}: head on the slab at s {at.x:0.00}, d {at.y:0.00}");
            heads++;
        }
        Assert.Greater(heads, 400, "test: the slab was covered");

        // Over the gap but not over the plank: the slab part's corner (0.05 < s <= 0.15, out to 0.75 m and past it),
        // and, once `one_more` is done, the plank behind the backward limit at s = 0.6.
        foreach (var at in new[] { new Vector2(0.1f, 0.6f), new Vector2(0.12f, -0.7f), new Vector2(NarrowFrom, 0.75f), new Vector2(NarrowFrom, -0.8f),
                                   new Vector2(0.5f, 0f), new Vector2(0.55f, 0.2f) })
        {
            PutHead(at.x, at.y);
            Step(Vector2.zero, Vector2.zero);
            foreach (var id in NeverDrawn)
            {
                var r = walk.Wall(id);
                Assert.IsFalse(r != null && r.enabled, $"{when}: head at s {at.x:0.00}, d {at.y:0.00}: {id} is drawn");
                Assert.Less(walk.Opacity(id), 1e-3f, $"{when}: head at s {at.x:0.00}, d {at.y:0.00}: {id} opacity");
            }
        }

        // The stick limits on the slab hold as before (B2): sideways 0.75 m, backward -1.5 (0.6 once `one_more` is done).
        if (when == "one_more done")
        {
            PutHead(1.0f, 0f);
            Walk(new Vector2(0f, -1f), 4f);
            Assert.AreEqual(BackwardAfterOneMore, S, Exact, "the stick still stops at s = 0.6, with no wall drawn there");
            AssertHidden(WallId.Back, "at the backward limit");
            return;
        }
        PutHead(StartS, 0f);
        Walk(new Vector2(1f, 0f), 3f);
        Assert.AreEqual(SideSlab, D, Exact, "the stick still stops at the slab's 0.75 m");
        AssertNoWallDrawn("at the slab's side limit");
        PutHead(StartS, 0f);
        Walk(new Vector2(0f, -1f), 3f);
        Assert.AreEqual(Backward, S, Exact, "the stick still stops at s = -1.5");
        AssertNoWallDrawn("at the backward limit");
    }

    [Test]
    public void AlreadyPastS1point2WhenOneMoreOpens_TheStepCountsAsDone_AndTheBackwardLimitIs0point6()
    {
        // From `step_on` the forward limit is 2.0 (2026-12-23), so a trainee can stand past `one_more`'s mark (1.2)
        // before its line. The step counts as done when its window opens, without a new step.
        StartRun();
        Face(0f);
        ClockTo(Cue("step_on") + 0.1f);
        PutHead(0.3f, 0f);
        Step(Vector2.zero, Vector2.zero);
        Walk(new Vector2(0f, 1f), 8f);
        Assert.AreEqual(ForwardFromStepOn, S, Exact, "test: the stick walked the head up to the forward wall at s = 2.0");
        ClockTo(Cue("one_more") - 0.05f);
        Assert.AreEqual(ActionState.Pending, Get("one_more").State, "test: the `one_more` window has not opened yet");
        int frames = 0;
        while (Get("one_more").State != ActionState.Done)
        {
            if (frames++ > 20) Assert.Fail($"`one_more` is {Get("one_more").State} {frames} frames on, the head at s {S:0.00}");
            FilmFrame(Vector2.zero);
        }
        Assert.LessOrEqual(timeline.Time, Cue("one_more") + 2f * Dt + 1e-4f, "done within the first frames of its window");
        FilmFrame(Vector2.zero);
        Assert.AreEqual(BackwardAfterOneMore, walk.Limits.backward, 1e-4f, "B2: once `one_more` is done the backward limit is 0.6");
        Assert.AreEqual(ForwardFromOneMore, walk.Limits.forward, 1e-4f, "B2: and the forward limit 3.5");
    }

    // ---- Point 3: the two steps and the backward limit ----

    [Test]
    public void StepOn_IsDoneAtS0point3_NotBefore_OneMoreAtS1point2_AndThenTheBackwardLimitIs0point6()
    {
        StartRun();
        Face(0f);
        ClockTo(Cue("step_on") + 0.1f);
        Assert.AreEqual(ActionState.Open, Get("step_on").State, "the `step_on` window is open");
        PutHead(StepOnS - 0.001f, 0f);
        for (int i = 0; i < 10; i++) Step(Vector2.zero, Vector2.zero);
        Assert.AreEqual(ActionState.Open, Get("step_on").State, "B4: at s = 0.299 the step is not done");
        PutHead(StepOnS + 0.001f, 0f);
        Step(Vector2.zero, Vector2.zero);
        Assert.AreEqual(ActionState.Done, Get("step_on").State, "B4: at s = 0.301 it is done");

        ClockTo(Cue("one_more") + 0.1f);
        Assert.AreEqual(ActionState.Open, Get("one_more").State, "the `one_more` window is open");
        Assert.AreEqual(Backward, walk.Limits.backward, 1e-4f, "B2: before `one_more` is done the backward limit is -1.5");
        PutHead(OneMoreS - 0.001f, 0f);
        for (int i = 0; i < 10; i++) Step(Vector2.zero, Vector2.zero);
        Assert.AreEqual(ActionState.Open, Get("one_more").State, "B4: at s = 1.199 the step is not done");
        PutHead(OneMoreS + 0.001f, 0f);
        Step(Vector2.zero, Vector2.zero);
        Assert.AreEqual(ActionState.Done, Get("one_more").State, "B4: at s = 1.201 it is done");
        Step(Vector2.zero, Vector2.zero);
        Assert.AreEqual(BackwardAfterOneMore, walk.Limits.backward, 1e-4f, "B2: once `one_more` is done the backward limit is 0.6");

        float least = S;
        for (int i = 0; i < Mathf.RoundToInt(6f / Dt); i++)
        {
            Step(new Vector2(0f, -1f), Vector2.zero);
            least = Mathf.Min(least, S);
        }
        Assert.GreaterOrEqual(least, BackwardAfterOneMore - Exact, "the stick never takes the head back past s = 0.6");
        Assert.AreEqual(BackwardAfterOneMore, S, Exact, "it stops there");
    }

    [Test]
    public void StepOnWaitsForever_OneMoreDoesNot_AndBothCountWhenTheStickWalksTheHeadThere()
    {
        StartRun();
        Face(0f);
        ClockTo(Cue("step_on") + 0.1f);
        // Standing still on the start spot: the voice reaches the end of the line and waits, 10 s and more.
        int frames = 0;
        while (!timeline.Holding)
        {
            if (frames++ > 20000) Assert.Fail("the voice never waited for `step_on`");
            FilmFrame(Vector2.zero);
        }
        for (int i = 0; i < Mathf.RoundToInt(10f / Dt); i++) FilmFrame(Vector2.zero);
        Assert.IsTrue(timeline.Holding, "B4: `step_on` waits forever (10 s into the wait)");
        Assert.AreEqual("step_on", guided.HeldAction?.cue, "for the step");
        Assert.IsTrue(hint.Shown, "with its hint");

        frames = 0;
        while (Get("step_on").State == ActionState.Open)
        {
            if (frames++ > 10 * 72) Assert.Fail("the stick walk never completed `step_on`");
            FilmFrame(new Vector2(0f, 1f));
            if (Get("step_on").State == ActionState.Open && S >= StepOnS + 1e-4f) Assert.Fail($"at s = {S:0.000} `step_on` is still open");
        }
        Assert.AreEqual(ActionState.Done, Get("step_on").State, "B4: walked onto the plank by stick: Done");
        Assert.GreaterOrEqual(S, StepOnS - 1e-4f, "B4: not before s = 0.3");
        FilmFrame(Vector2.zero);
        Assert.IsFalse(timeline.Holding, "the voice goes on");
        Assert.IsFalse(hint.Shown, "the hint is gone");

        // `one_more` never waits (user decision 2026-12-22): the voice runs on, and a step inside its line still counts.
        // The stick walks on to s = 1.0 before the line (short of its mark at 1.2; the forward wall is at 2.0 since
        // 2026-12-23, so the walk stops short of it here).
        frames = 0;
        while (S < 1.0f - 0.01f)
        {
            if (frames++ > 10 * 72) Assert.Fail("the stick walk never reached s = 1.0");
            walk.Step(Dt, new Vector2(0f, 1f), Vector2.zero);
        }
        for (int i = 0; i < Mathf.RoundToInt(0.3f / Dt); i++) walk.Step(Dt, Vector2.zero, Vector2.zero);
        Assert.Less(S, OneMoreS - 0.1f, "test: the head stopped short of `one_more`'s mark");
        ClockTo(Cue("one_more") + 0.1f);
        Assert.IsFalse(guided.Holds("one_more"), "no hold for `one_more`");
        frames = 0;
        while (Get("one_more").State == ActionState.Open)
        {
            if (frames++ > 10 * 72) Assert.Fail("the stick walk never completed `one_more`");
            FilmFrame(new Vector2(0f, 1f));
            if (timeline.Holding) Assert.Fail($"the voice waits at {timeline.Time:0.00} s, after `one_more`");
            if (Get("one_more").State == ActionState.Open && S >= OneMoreS + 1e-4f) Assert.Fail($"at s = {S:0.000} `one_more` is still open");
        }
        Assert.AreEqual(ActionState.Done, Get("one_more").State, "B4: walked on by stick inside the line: Done");
        Assert.GreaterOrEqual(S, OneMoreS - 1e-4f, "B4: not before s = 1.2");
    }

    [Test]
    public void NoStepAtOneMore_TheTraineeStaysWhereTheyAre_TheVoiceRunsOn_AndTheSlabIsOutOfReachBehind()
    {
        // User decision 2026-12-22: nothing waits for the second step and nothing carries the trainee in walk mode.
        StartRun();
        Face(0f);
        ClockTo(Cue("step_on") + 0.1f);
        PutHead(1.0f, 0f);
        FilmFrame(Vector2.zero);
        Assert.AreEqual(ActionState.Done, Get("step_on").State, "on the plank: `step_on` is done");
        ClockTo(Cue("one_more") - 0.1f);
        float held = timeline.TotalHeld;
        int frames = 0;
        while (timeline.Time < Cue("kick") - 0.1f)
        {
            if (frames++ > 40000) Assert.Fail($"the clock stopped at {timeline.Time:0.00} s");
            FilmFrame(Vector2.zero);
            if (timeline.Holding) Assert.Fail($"the voice waits at {timeline.Time:0.00} s, after `one_more`");
        }
        Assert.AreEqual(held, timeline.TotalHeld, 1e-4f, "nothing was held from `one_more` on");
        Assert.AreEqual(1.0f, S, Exact, "nothing moved the head: the trainee stays where they are");
        Assert.AreEqual(ActionState.Closed, Get("one_more").State, "no step: Closed");
        Assert.AreEqual(BackwardAfterOneMore, walk.Limits.backward, 1e-4f,
            "from the `one_more` cue, with the head past s = 0.6, the backward limit is 0.6: no walking back onto the slab");
        float least = S;
        for (int i = 0; i < Mathf.RoundToInt(4f / Dt); i++)
        {
            walk.Step(Dt, new Vector2(0f, -1f), Vector2.zero);
            least = Mathf.Min(least, S);
        }
        Assert.GreaterOrEqual(least, BackwardAfterOneMore - Exact, "the stick never takes the head back past s = 0.6");
    }

    // ---- A3 in walk mode: the `step_on` arrow ----

    [Test]
    public void InWalkMode_TheStepOnArrow_PointsAtTheStartOfThePlank_WithinTenDegrees()
    {
        // A3: "the start of the plank (the s = 0.3 mark in walk mode) for step_on". The trainee stands on the start
        // spot. Slice 3 (W1.2) points the arrow at the target in 3D only while the target is within 25 degrees of the
        // gaze (further off it moves to the edge of the view: that case is in Slice3UiTests), so the trainee looks
        // down towards the mark, 15 degrees above it. With the arrow under the text, about 0.4 m above the slab, the
        // mark is measured where A3 puts it (s = 0.3 on the rest line, plank-top height), not at s = 0: from that close
        // the 0.3 m between them is some 30 degrees, where at slice 2's 1.5 m it was under 10.
        StartRun();
        Face(0f);
        ClockTo(Cue("step_on") + 0.1f);
        Vector3 mark = new Vector3(0f, plankStart.position.y, StepOnS);
        Vector3 toMark = mark - head.position;
        head.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(15f, Vector3.Cross(toMark, Vector3.up).normalized) * toMark);
        Assert.AreEqual(15f, Vector3.Angle(head.forward, toMark), 0.1f, "test: the head 15 degrees above the mark");
        int frames = 0;
        while (!(timeline.Holding && timeline.HeldFor >= 6.5f))
        {
            if (frames++ > 20000) Assert.Fail("the voice never waited 6.5 s for `step_on`");
            FilmFrame(Vector2.zero);
        }
        Assert.IsTrue(hint.Shown, "the hint shows");
        Assert.AreEqual("step_on", hint.ShownCue);
        Vector3 to = mark - hint.Arrow.position;
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): its way on the view plane, at most 30 degrees into the depth.
        float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, head.forward), Vector3.ProjectOnPlane(to, head.forward));
        Assert.Less(onPlane, 10f, $"the arrow points towards the start of the plank (the s = 0.3 mark, d = 0) on the view plane ({onPlane:0.0} degrees off)");
        float tilt = Mathf.Asin(Mathf.Clamp(Vector3.Dot(hint.Arrow.forward, head.forward), -1f, 1f)) * Mathf.Rad2Deg;
        Assert.LessOrEqual(Mathf.Abs(tilt), 31f, $"the arrow tilts {tilt:0.0} degrees into the depth (at most 30)");
    }

    // ---- The shipped settings asset against part B's numbers ----

    [Test]
    public void ShippedSettings_HoldPartBsNumbers()
    {
        var s = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(s, "Assets/Settings/PrototypeSettings.asset");
        Assert.AreEqual(SlabSpeed, s.walkSpeedSlab, 1e-4f, "B1: 0.6 m/s on the slab");
        Assert.AreEqual(PlankSpeed, s.walkSpeedPlank, 1e-4f, "B1: 0.35 m/s once s > 0");
        Assert.AreEqual(DeadZone, s.stickDeadZone, 1e-4f, "B1: dead zone 0.2");
        Assert.LessOrEqual(s.walkEase, MaxEase, "B1: no ease longer than 0.2 s");
        Assert.AreEqual(SnapAngle, s.snapTurnAngle, 1e-4f, "B1: snap turn 30 degrees");
        Assert.AreEqual(SnapFlick, s.snapTurnFlick, 1e-4f, "B1: flick past 0.7");
        Assert.AreEqual(SnapRearm, s.snapTurnRearm, 1e-4f, "B1: re-armed below 0.3");
        // Slice 3 (W1.3) replaced B1's smoothTurn false at 60 degrees/s: smooth turn by default, 90 degrees/s.
        Assert.IsTrue(s.smoothTurn, "W1.3: smoothTurn true by default");
        Assert.AreEqual(90f, s.smoothTurnSpeed, 1e-4f, "W1.3: 90 degrees/s at full deflection");
        Assert.AreEqual(ForwardAtStart, s.walkForwardStart, 1e-4f, "B2");
        Assert.AreEqual(ForwardFromStepOn, s.walkForwardStepOn, 1e-4f, "B2");
        Assert.AreEqual(ForwardFromOneMore, s.walkForwardOneMore, 1e-4f, "B2");
        Assert.AreEqual(Backward, s.walkBackward, 1e-4f, "B2");
        Assert.AreEqual(BackwardAfterOneMore, s.walkBackwardAfterOneMore, 1e-4f, "B2");
        Assert.AreEqual(SideSlab, s.walkSideSlab, 1e-4f, "B2");
        Assert.AreEqual(SidePlank, s.walkSidePlank, 1e-4f, "B2");
        Assert.AreEqual(NarrowFrom, s.walkNarrowFrom, 1e-4f, "B2: narrow once s > 0.15");
        Assert.AreEqual(WallHeight, s.wallHeight, 1e-4f, "B3: up to 2.5 m");
        Assert.AreEqual(WallShowDistance, s.wallShowDistance, 1e-4f, "B3: invisible beyond 0.10 m (2026-12-23)");
        Assert.AreEqual(WallOpacityAt, s.wallOpacityAt, About, "B3: about 50 % at the wall");
        Assert.AreEqual(WallOpacityPast, s.wallOpacityPast, About, "B3: about 80 % past it");
        Assert.AreEqual(StepOnS, guided.StepOnS, 1e-4f, "B4: `step_on` at s >= 0.3 (serialized default)");
        Assert.AreEqual(OneMoreS, guided.OneMoreS, 1e-4f, "B4: `one_more` at s >= 1.2 (serialized default)");
    }

    // ---- Tracking origin change (headset run 2026-12-20; not part of the slice 2 contract) ----

    static float WorldYaw(Transform t)
    {
        Vector3 flat = FeetStandIn.HeadYawForward(t.forward, t.up);
        return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
    }

    [Test]
    public void Rebase_PutsTheHeadBackInTheWorld_KeepingWalkTurnAndLift()
    {
        placement.AddWalk(new Vector3(0.2f, 0f, 0.5f));
        placement.TurnAboutHead(30f);
        placement.SetLift(0.3f);
        Vector3 walk = placement.Walk;
        float turned = placement.Turn;
        int placements = placement.Placements;
        Vector3 before = head.position;
        float yawBefore = WorldYaw(head);
        Vector3 oldLocal = placement.HeadLocal;
        float oldYaw = placement.HeadLocalYaw;

        // The origin moves: the floor 20 cm higher (the head 20 cm lower in tracking space) and a recentre.
        var turn = Quaternion.Euler(0f, 80f, 0f);
        head.localPosition = turn * head.localPosition + new Vector3(0.5f, -0.2f, 0.3f);
        head.localRotation = turn * head.localRotation;
        placement.Rebase(oldLocal, oldYaw, false);
        Assert.AreEqual(before.x, head.position.x, Exact);
        Assert.AreEqual(before.z, head.position.z, Exact);
        Assert.AreEqual(0f, Mathf.DeltaAngle(yawBefore, WorldYaw(head)), 0.1f, "the same heading in the world");
        Assert.AreEqual(startSpot.position.y + 0.3f + EyeHeight - 0.2f, head.position.y, Exact, "the floor kept: the new height plus the lift");
        Assert.AreEqual(walk, placement.Walk, "walk kept");
        Assert.AreEqual(turned, placement.Turn, 1e-4f, "turn kept");
        Assert.AreEqual(0.3f, placement.Lift, 1e-4f, "lift kept (the director sets it again)");
        Assert.AreEqual(placements + 1, placement.Placements, "a re-placement");

        // keepHeight: back at the old height too (the bedroom).
        before = head.position;
        oldLocal = placement.HeadLocal;
        oldYaw = placement.HeadLocalYaw;
        head.localPosition += new Vector3(-0.3f, 0.25f, 0.1f);
        placement.Rebase(oldLocal, oldYaw, true);
        Assert.AreEqual(0f, Vector3.Distance(before, head.position), Exact);
    }

    [Test]
    public void LiftAfterOriginChange_FilmAsAtTheStart_WalkKeepsTheEyeWhenTheOriginIsNotOnTheFloor()
    {
        var s = settings;
        Assert.AreEqual(0f, FilmDirector.LiftAfterOriginChange(s, false, 1.72f, 1.65f), 1e-4f, "film, standing: none");
        Assert.AreEqual(1.65f - 1.20f, FilmDirector.LiftAfterOriginChange(s, false, 1.20f, 1.65f), 1e-4f, "film, seated: to the standing eye");
        Assert.AreEqual(1.65f - 0.05f, FilmDirector.LiftAfterOriginChange(s, false, 0.05f, 1.65f), 1e-4f, "film, origin at eye level: to the standing eye");
        Assert.AreEqual(0f, FilmDirector.LiftAfterOriginChange(s, true, 1.58f, 1.70f), 1e-4f, "walk, a standing height: the real floor");
        Assert.AreEqual(1.70f - 0.1f, FilmDirector.LiftAfterOriginChange(s, true, 0.1f, 1.70f), 1e-4f, "walk, origin at eye level: the eye stays");
        Assert.AreEqual(1.70f - 3.4f, FilmDirector.LiftAfterOriginChange(s, true, 3.4f, 1.70f), 1e-4f, "walk, origin far below: the eye stays");
        Assert.AreEqual(1.65f - 0.1f, FilmDirector.LiftAfterOriginChange(s, true, 0.1f, 0.2f), 1e-4f, "walk, no standing eye before either: the standing eye");
    }

    // ---- Review 2026-12-24 ----

    [Test]
    public void TheStick_BesideThePlank_AHairPastTheNarrowing_DoesNotCarryTheHeadAlongThePlank()
    {
        StartRun();
        ClockTo(Cue("step_on") + 0.1f);
        foreach (float d in new[] { 0.7f, -0.7f })
        {
            // A real lean of a centimetre past s = 0.15, beside the plank's part.
            PutHead(NarrowFrom + 0.01f, d);
            Walk(new Vector2(0f, 1f), 3f);
            Assert.AreEqual(NarrowFrom + 0.01f, S, Exact, $"d {d}: the stick goes no further forward beside the plank");
            Walk(new Vector2(-Mathf.Sign(d), 0f), 3f);
            Assert.Less(Mathf.Abs(D), SidePlank, $"d {d}: sideways back to the plank's part");
            Walk(new Vector2(0f, 1f), 3f);
            Assert.Greater(S, 0.5f, $"d {d}: and from there forward along the plank");
        }
    }

    [Test]
    public void ThePlanksSideWall_BesideTheSlabsCorner_CountsTheRealDistanceToItsEnd()
    {
        Vector2 a = new Vector2(NarrowFrom, SidePlank), b = new Vector2(6f, SidePlank), inward = new Vector2(0f, -1f);
        Assert.AreEqual(0f, WalkControls.WallOpacity(settings, new Vector2(0.10f, 0.75f), a, b, inward), 1e-4f, "0.3 m from the wall's end");
        Assert.Greater(WalkControls.WallOpacity(settings, new Vector2(0.12f, 0.45f), a, b, inward), 0.2f, "0.03 m from it: shown");
        Assert.AreEqual(WallOpacityPast, WalkControls.WallOpacity(settings, new Vector2(1f, 0.75f), a, b, inward), About, "past its line beside it: past it");
    }

    [Test]
    public void LiftAfterOriginChange_ASeatedWalker_KeepsTheirOwnEyeHeight()
    {
        Assert.AreEqual(0f, FilmDirector.LiftAfterOriginChange(settings, true, 1.15f, 1.15f), 1e-4f, "seated, a recentre: nothing changes");
        Assert.AreEqual(1.15f - 0.1f, FilmDirector.LiftAfterOriginChange(settings, true, 0.1f, 1.15f), 1e-4f, "seated, the origin at eye level: the eye stays");
    }

    [Test]
    public void ATriggerInIdle_WithTheHeadsetOff_DoesNotStartTheRun()
    {
        var trainer = Make<TrainerControls>("Trainer");
        trainer.Director = director;
        director.UserPresent = () => false;
        trainer.Tick(Dt, false, false, false, true);
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "nobody wears the headset");
        director.UserPresent = () => true;
        trainer.Tick(Dt, false, false, false, true);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "worn: it starts");
    }

    [Test]
    public void TheTrainersEscape_WithOneControllerDead_IsBothTriggersOfTheOther()
    {
        const OVRInput.Controller both = OVRInput.Controller.LTouch | OVRInput.Controller.RTouch;
        Assert.IsTrue(TrainerControls.EscapePressed(both, true, true, false, false), "both index triggers");
        Assert.IsFalse(TrainerControls.EscapePressed(both, false, true, false, true), "both connected: one hand's two triggers are not it");
        Assert.IsTrue(TrainerControls.EscapePressed(OVRInput.Controller.RTouch, false, true, false, true), "only the right one");
        Assert.IsFalse(TrainerControls.EscapePressed(OVRInput.Controller.RTouch, false, true, false, false), "its index trigger alone");
        Assert.IsTrue(TrainerControls.EscapePressed(OVRInput.Controller.LTouch, true, false, true, false), "only the left one");
        Assert.IsFalse(TrainerControls.EscapePressed(OVRInput.Controller.None, false, false, false, false), "none");
    }
}
