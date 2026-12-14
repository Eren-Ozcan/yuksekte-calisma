// Edit mode checks of slice 3, W4 (docs/INTERACTION_PLAN.md, "W4: early fall"): the trigger zone and its numbers, that
// the stick alone can never reach it, the clock's freeze and forward jump to `black` (no cue in between fires, no delayed
// action from before fires after it, the gates go), and the open guided actions closing without completing. The film's
// own run (black, the line, the bedroom, Idle, the narration's sample) is in the play mode file on the built scene.
// Expected numbers are the contract's written out here (0.55 m, 0.6 s, 0.05 m, 2 s, the 0.45 m side wall; 0.45 m and
// 0.35 m until the user feedback of 2026-12-23), not read back from the code under test. A second class checks the
// wiring in the built Site scene.
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice3EarlyFallTests
{
    const float Dt = 1f / 72f;
    const float Side = 0.55f;
    const float SideWall = 0.45f;
    const float SlabSide = 0.75f;
    const float NarrowFrom = 0.15f;
    const float GapLength = 6f;

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    // ---- The numbers ----

    [Test]
    public void Settings_TheContractNumbers_TaggedTest_InTheCodeAndTheAsset()
    {
        Assert.AreEqual(Side, settings.earlyFallSide, 1e-6f, "earlyFallSide");
        Assert.AreEqual(0.6f, settings.earlyFallDwell, 1e-6f, "earlyFallDwell");
        Assert.AreEqual(0.05f, settings.earlyFallFromS, 1e-6f, "over the gap from s = 0.05");
        Assert.AreEqual(2f, settings.earlyFallBlack, 1e-6f, "earlyFallBlack");
        foreach (var name in new[] { "earlyFallSide", "earlyFallDwell", "earlyFallFromS", "earlyFallBlack" })
        {
            var tip = typeof(PrototypeSettings).GetField(name).GetCustomAttribute<TooltipAttribute>();
            Assert.IsNotNull(tip, $"{name} has a tooltip");
            StringAssert.Contains("[test]", tip.tooltip, $"{name}: not measured on a headset");
        }
        var asset = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(asset, "the settings asset");
        Assert.AreEqual(Side, asset.earlyFallSide, 1e-6f);
        Assert.AreEqual(0.6f, asset.earlyFallDwell, 1e-6f);
        Assert.AreEqual(0.05f, asset.earlyFallFromS, 1e-6f);
        Assert.AreEqual(2f, asset.earlyFallBlack, 1e-6f);
        Assert.AreEqual(GapLength, asset.gapWidth, 1e-6f, "the gap the zone ends at");
    }

    [Test]
    public void FallVoice_TheNarratorSlotIsEmptyForNow()
    {
        var field = typeof(FilmAudio).GetField("earlyFallLine", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "FilmAudio has the narrator's early fall slot");
        Assert.AreEqual(typeof(AudioClip), field.FieldType);
        StringAssert.Contains("no TTS", field.GetCustomAttribute<TooltipAttribute>().tooltip, "it waits for the narrator's recording");
    }

    // ---- The zone (test points 2 and 4 on the rule itself) ----

    [Test]
    public void Zone_OnThePlank_PastSide055_OverTheGapOnly()
    {
        // Over the plank part the threshold is the contract's 0.55 m (0.45 until 2026-12-23).
        foreach (float s in new[] { 0.3f, 1.0f, 2.0f, 3.5f, 5.9f })
        {
            Assert.AreEqual(Side, FilmDirector.EarlyFallSideAt(settings, s), 1e-5f, $"s = {s}: 0.55 m");
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, 0.50f), $"s = {s}: 0.5 m off the line is past the wall, not a fall");
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, -0.50f), $"s = {s}: same to the left");
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, SideWall), $"s = {s}: at the wall");
            Assert.IsTrue(FilmDirector.InEarlyFallZone(settings, s, 0.60f), $"s = {s}: 0.6 m to the right");
            Assert.IsTrue(FilmDirector.InEarlyFallZone(settings, s, -0.60f), $"s = {s}: 0.6 m to the left");
        }
        // Not over the gap: on the slab (s <= 0.05) and on the far side (s >= the gap's length), however far sideways.
        foreach (float s in new[] { -1.5f, -0.6f, 0f, 0.05f, GapLength, 7f })
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, 1.5f), $"s = {s}: not over the gap");
        // Forward and backward limits never count: centred, anywhere along.
        foreach (float s in new[] { -3f, -1.6f, 0.2f, 1.1f, 2.5f, 4f })
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, 0f), $"s = {s}: centred, past a forward or backward limit");
    }

    [Test]
    public void Zone_TheSlabCornerOverTheGap_NeedsTheStickReachPlusTheSameMargin()
    {
        // Contract deviation (reported): where the slab's 0.75 m sideways limit still holds over the gap (s up to 0.15),
        // the stick alone reaches 0.75 m; the threshold there is that reach plus the plank's 0.10 m margin, over s up to
        // 0.15 + 0.10. A lean of up to 0.10 m from where the stick can bring the head is never a fall.
        float margin = Side - SideWall;
        foreach (float s in new[] { 0.06f, 0.1f, NarrowFrom, NarrowFrom + margin })
        {
            Assert.AreEqual(SlabSide + margin, FilmDirector.EarlyFallSideAt(settings, s), 1e-5f, $"s = {s}");
            Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, s, SlabSide + margin - 0.01f), $"s = {s}: inside the margin");
            Assert.IsTrue(FilmDirector.InEarlyFallZone(settings, s, SlabSide + margin + 0.01f), $"s = {s}: past it");
        }
        Assert.AreEqual(0.10f, margin, 1e-5f, "test: the margin stays 0.10 m (0.55 - 0.45)");
        Assert.AreEqual(Side, FilmDirector.EarlyFallSideAt(settings, NarrowFrom + margin + 0.01f), 1e-5f, "beyond: the plank's 0.55 m");
    }

    [Test]
    public void Zone_TheStickAlone_NeverReachesIt_InAnyLimitsOfTheRun()
    {
        // Test point 3 on the rule: random stick walks from inside each set of limits of a run (start, `step_on`,
        // `one_more`, `one_more` done), clamped as WalkControls clamps them, never enter the zone; pushing sideways at
        // every s on the way neither.
        var rng = new System.Random(4);
        var limitsSets = new[]
        {
            WalkLimits.For(settings, false, false, false),
            WalkLimits.For(settings, true, false, false),
            WalkLimits.For(settings, true, true, false),
            WalkLimits.For(settings, true, true, true),
        };
        int checkedPoints = 0;
        foreach (var limits in limitsSets)
        {
            for (int walk = 0; walk < 200; walk++)
            {
                var at = new Vector2(Mathf.Lerp(limits.backward, limits.forward, (float)rng.NextDouble()), 0f);
                at.y = Mathf.Lerp(-1f, 1f, (float)rng.NextDouble()) * limits.SideAt(at.x);
                for (int step = 0; step < 300; step++)
                {
                    var push = new Vector2((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f) * 0.05f;
                    // Every fourth step straight sideways, the hardest push.
                    if (step % 4 == 0) push = new Vector2(0f, rng.Next(2) == 0 ? 0.05f : -0.05f);
                    at = limits.ClampMove(at, at + push);
                    checkedPoints++;
                    Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, at.x, at.y),
                        $"the stick alone brought the head to s = {at.x:0.000}, d = {at.y:0.000} (forward limit {limits.forward})");
                }
            }
        }
        Assert.Greater(checkedPoints, 100000);
        // The corner itself: stick forward to the start's forward limit, then sideways to the slab's limit.
        var start = WalkLimits.For(settings, false, false, false);
        var corner = start.ClampMove(new Vector2(-0.6f, 0f), new Vector2(5f, 0f));
        corner = start.ClampMove(corner, corner + new Vector2(0f, 5f));
        Assert.AreEqual(0.1f, corner.x, 1e-5f, "test: the stick stops at the start's forward limit");
        Assert.AreEqual(SlabSide, corner.y, 1e-5f, "test: and at the slab's side");
        Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, corner.x, corner.y), "the slab corner over the gap, by stick: no fall");
        // After `step_on`, beside the plank by stick (0.6 m on the slab), forward stops at s = 0.15: no fall there either.
        var stepOn = WalkLimits.For(settings, true, false, false);
        var beside = stepOn.ClampMove(new Vector2(-0.6f, 0.6f), new Vector2(1f, 0.6f));
        Assert.AreEqual(NarrowFrom, beside.x, 1e-5f, "test: stopped at the narrowing");
        Assert.IsFalse(FilmDirector.InEarlyFallZone(settings, beside.x, beside.y), "beside the plank's start by stick: no fall");
    }

    // ---- The clock: freeze, then jump to `black` ----

    CueTimeline MakeTimeline(List<string> fired)
    {
        var timeline = Make<CueTimeline>("Timeline");
        var table = CueTable.CreateDefault();
        created.Add(table);
        timeline.Table = table;
        timeline.CueFired += cue => fired.Add(cue);
        return timeline;
    }

    [Test]
    public void Timeline_Freeze_StandsStill_DropsScheduledAndGates_JumpToBlack_SkipsEverythingBetween()
    {
        var fired = new List<string>();
        var timeline = MakeTimeline(fired);
        timeline.Play();
        for (float t = 0f; t < 47f; t += Dt) timeline.AdvanceTo(t);
        Assert.AreEqual("plank", fired[fired.Count - 1], "test: the clock is past `plank`");
        var ran = new List<string>();
        // Delayed actions from before the fall: the truck's start (before `black`), the gull, a gust after `nobody`, and
        // one set after `black` (a scheduled event of the site must never fire in the bedroom).
        timeline.At(55f, () => ran.Add("truck"));
        timeline.At(60f, () => ran.Add("gust"));
        timeline.At(111f, () => ran.Add("after black"));
        timeline.AddGate(50.47f, () => false);
        timeline.AdvanceTo(51f);
        Assert.IsTrue(timeline.Holding, "test: the voice waits at the `step_on` hold point");
        float at = timeline.Time;
        int before = fired.Count;

        timeline.Freeze();
        Assert.IsTrue(timeline.Frozen);
        Assert.IsFalse(timeline.Holding, "the hold ends (without opening anything)");
        timeline.AdvanceTo(80f);
        for (int i = 0; i < 300; i++) timeline.Tick(Dt);
        timeline.Pause();
        timeline.Resume();
        for (int i = 0; i < 10; i++) timeline.Tick(Dt);
        Assert.AreEqual(at, timeline.Time, 1e-6f, "frozen: the clock stands still");
        Assert.AreEqual(before, fired.Count, "frozen: no cue fires");
        Assert.IsEmpty(ran, "frozen: no delayed action runs");

        Assert.IsTrue(timeline.JumpTo("black"), "the jump to `black`");
        Assert.IsFalse(timeline.Frozen, "the jump ends the freeze");
        Assert.AreEqual(109.3f, timeline.Time, 1e-4f, "the clock at `black` (109.3 s)");
        Assert.AreEqual(before + 1, fired.Count, "one cue fired by the jump");
        Assert.AreEqual("black", fired[fired.Count - 1], "and that is `black`: `step_on` .. `kick` and `cut` are skipped");
        for (float t = timeline.Time; t < 130f; t += Dt) timeline.AdvanceTo(t);
        Assert.IsEmpty(ran, "no delayed action from before the jump ever runs");
        Assert.IsFalse(timeline.Holding, "no gate from before the jump holds the clock");
        CollectionAssert.AreEqual(new[] { "black", "wake", "nightmare", "check_body", "end" }, fired.GetRange(before, fired.Count - before),
            "after the jump the film goes on from `black`, every cue once");
        foreach (var skipped in new[] { "step_on", "nobody", "slippery", "voices", "one_more", "cant_stop", "sway", "jolt", "kick", "cut" })
            Assert.IsFalse(fired.Contains(skipped), $"`{skipped}` never fired");
        Assert.IsFalse(timeline.JumpTo("black"), "no jump backwards");
        Assert.IsFalse(timeline.JumpTo("step_on"), "nor to a cue already passed");
    }

    [Test]
    public void Timeline_JumpTo_WithoutAFreeze_WorksFromAHoldToo_AndStopEndsAFreeze()
    {
        var fired = new List<string>();
        var timeline = MakeTimeline(fired);
        timeline.Play();
        timeline.AddGate(9.0f, () => false);
        timeline.AdvanceTo(12f);
        Assert.IsTrue(timeline.Holding, "test: holding at 9 s");
        Assert.IsTrue(timeline.JumpTo("black"));
        Assert.AreEqual("black", fired[fired.Count - 1]);
        Assert.IsFalse(fired.Contains("palm"), "`palm` (9.4 s) was skipped");
        timeline.Freeze();
        timeline.Stop();
        Assert.IsFalse(timeline.Frozen, "Stop ends a freeze");
        timeline.Play();
        Assert.IsFalse(timeline.Frozen, "and Play starts unfrozen");
        timeline.AdvanceTo(1f);
        Assert.AreEqual(1f, timeline.Time, 1e-6f);
    }

    // ---- The open actions close without completing ----

    [Test]
    public void Actions_CancelOpen_ClosesOpenOnes_AsCancelled_NoCompleted_PendingStayPending_TheGateLetsGo()
    {
        var timeline = Make<CueTimeline>("Timeline");
        var table = CueTable.CreateDefault();
        created.Add(table);
        timeline.Table = table;
        var rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        var head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0f, 1.65f, 0f);
        var guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.Settings = settings;   // waitForever, the default
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        var completed = new List<string>();
        var cancelled = new List<string>();
        guided.Completed += a => completed.Add(a.cue);
        guided.Cancelled += a => cancelled.Add(a.cue);
        timeline.Play();
        guided.Begin(timeline, table);
        for (float t = 0f; t < 13.7f; t += Dt) { timeline.AdvanceTo(t); guided.Step(Dt); }
        for (int i = 0; i < 144; i++) { timeline.Tick(Dt); guided.Step(Dt); }
        Assert.IsTrue(timeline.Holding, "test: the voice waits for `palm`");
        Assert.AreEqual(ActionState.Open, guided.Find("palm").State);

        Assert.AreEqual(1, guided.CancelOpen(), "one open action closed");
        Assert.AreEqual(ActionState.Cancelled, guided.Find("palm").State, "`palm`: Cancelled, neither Done nor Assisted");
        Assert.Greater(guided.Find("palm").HeldSeconds, 1.5f, "how long the voice had waited is kept");
        Assert.IsEmpty(completed, "Completed is not raised: nothing the film does in answer to an action happens");
        CollectionAssert.AreEqual(new[] { "palm" }, cancelled, "Cancelled is raised for it");
        Assert.AreEqual(ActionState.Pending, guided.Find("factory").State, "an action whose cue has not come stays Pending");
        Assert.IsNull(guided.HeldAction, "nothing is held for any more");
        timeline.Tick(Dt);
        Assert.IsFalse(timeline.Holding, "its gate lets the clock go if asked again");
        for (int i = 0; i < 72; i++) { timeline.Tick(Dt); guided.Step(Dt); }
        Assert.AreEqual(ActionState.Cancelled, guided.Find("palm").State, "and it stays Cancelled");
        Assert.IsEmpty(completed);
    }
}

/// <summary>The W4 wiring in the built Site scene (read only, nothing saved).</summary>
public class Slice3EarlyFallSceneTests
{
    const string SitePath = "Assets/Scenes/Site.unity";

    [OneTimeSetUp]
    public void OpenScene() => EditorSceneManager.OpenScene(SitePath, OpenSceneMode.Single);

    [Test]
    public void Director_HasTheFilmAudio_ItsNarratorSlotEmpty()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the scene");
        var prop = new SerializedObject(director).FindProperty("filmAudio");
        Assert.IsNotNull(prop, "FilmDirector.filmAudio exists");
        var audio = prop.objectReferenceValue as FilmAudio;
        Assert.IsNotNull(audio, "wired to the scene's FilmAudio (rebuild the scene: Tools/pipeline.sh quick)");
        Assert.AreSame(Object.FindFirstObjectByType<FilmAudio>(), audio, "the one FilmAudio");
        Assert.IsNull(audio.EarlyFallLine, "the narrator's line is not recorded yet: the slot is empty");
        Assert.IsNotNull(audio.FallRush, "the fall rush is there");
    }
}
