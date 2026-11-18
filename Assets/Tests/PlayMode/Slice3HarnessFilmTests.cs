// Play mode check of slice 3, W3 (docs/INTERACTION_PLAN.md, "W3: harness, take it, look at it, put it back") on the
// built Site scene: a whole VoiceWaits run up to `must_cross` and the restart, with the real harness model on its real
// pallet stack. The earlier waits end by the trainer's escape; the hand and the trigger are HarnessGrab's test hooks;
// the gaze is a stand-in head given to the guided actions (the scene's eye anchor is driven by the camera rig).
// The narration is taken off the clock, so it runs on game time (4x). Test points 1-5 in one run on the real scene:
// the take in the window, the hold at 41.1 s until held and looked at for 1.5 s, the slip at `must_cross` onto the slab
// (lying flat), the lightning at `harness`, and the restart. A picture of the harness lying on the slab goes to
// Logs/snapshots/w3_harness_on_slab.png for a look (the model's straps hang below its pivot).
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class Slice3HarnessFilmTests
{
    const float Dt = 1f / 72f;
    const float Speed = 4f;
    const float HoldPoint = 41.1f;

    FilmDirector director;
    CueTimeline timeline;
    GuidedActions guided;
    HarnessGrab grab;
    Transform head;
    InteractionModel savedInteraction;
    bool savedWaitForever;
    bool rightPresent;
    HandFrame rightFrame;
    HarnessGrab.GrabInput rightInput;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Speed;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;
        director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        director.UserPresent = () => true;
        // The settings asset is shared: what is changed here is put back in TearDown.
        savedInteraction = director.Settings.interaction;
        savedWaitForever = director.Settings.waitForever;
        director.Settings.interaction = InteractionModel.VoiceWaits;
        director.Settings.waitForever = true;
        timeline = director.Timeline;
        timeline.Narration = null;
        guided = director.Actions;
        grab = director.Harness;
        Assert.IsNotNull(guided, "the scene's guided actions");
        Assert.IsNotNull(grab, "the scene's harness (rebuild the scene: Tools/pipeline.sh quick)");
        head = new GameObject("StandInHead").transform;
        head.SetPositionAndRotation(new Vector3(0f, 1.65f, -0.6f), Quaternion.identity);
        guided.Head = head;
        guided.RightHandOverride = () => (false, default);
        guided.LeftHandOverride = () => (false, default);
        grab.HandOverride = right => right ? (rightPresent, rightFrame) : (false, default);
        grab.InputOverride = right => right ? rightInput : default;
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
        if (head != null) Object.Destroy(head.gameObject);
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    static HandFrame PalmDownAt(Vector3 palm)
    {
        Vector3 wrist = palm - new Vector3(0f, -0.015f, 0.04675f);
        return HandFrame.From(wrist, wrist + new Vector3(-0.035f, 0f, 0.09f), wrist + new Vector3(0.035f, 0f, 0.08f), true);
    }

    IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (director.Paused) director.ClearInterruptions(0f);
            yield return null;
        }
    }

    /// <summary>Film seconds as frames (Dt x Speed of film per frame).</summary>
    static int FramesFor(float filmSeconds) => Mathf.CeilToInt(filmSeconds / (Dt * Speed));

    [UnityTest]
    public IEnumerator WholeRun_HoldsAt411UntilTheHarnessIsHeldAndLookedAt_ItSlipsAtMustCross_RestartPutsItBack()
    {
        Vector3 rest = grab.RestPosition;
        Quaternion restRotation = grab.RestRotation;
        Assert.IsFalse(grab.Allowed, "Idle: not to be taken");
        director.StartRun();
        Assert.IsTrue(director.VoiceWaits, "a VoiceWaits run");
        Assert.IsTrue(grab.Allowed, "a VoiceWaits run allows taking it");
        Assert.IsTrue(guided.Holds("harness"), "the voice will wait for the harness");

        float flash = 0f;
        float harnessCue = timeline.TimeOf("harness");
        int frames = 0;
        while (true)
        {
            if (frames++ > 20000) Assert.Fail($"the voice never waited for `harness`; clock at {timeline.Time:0.00} s");
            yield return Frames(1);
            if (timeline.Time >= harnessCue && timeline.Time < harnessCue + 0.6f)
                flash = Mathf.Max(flash, Shader.GetGlobalFloat(SceneEffects.FlashId));
            if (timeline.Time < harnessCue - 0.5f && !timeline.Holding) Assert.IsFalse(grab.CanTake, "before `harness`: not to be taken");
            var held = guided.HeldAction;
            if (held == null) continue;
            if (held.cue == "harness") break;
            Assert.IsTrue(director.TrainerEscape(), $"the trainer ends the wait for `{held.cue}`");
        }
        Assert.Greater(flash, 0f, "the harness lightning flashed at `harness` (a global flash: it lights the harness wherever it is)");
        Assert.AreEqual(HoldPoint, timeline.Time, 1e-3f, "the voice waits for the harness at 41.1 s");
        Assert.IsTrue(grab.CanTake, "and it can be taken then");

        // Out of reach: no take.
        rightPresent = true;
        rightFrame = PalmDownAt(grab.Centre + Vector3.up * 0.4f);
        yield return Frames(1);
        rightInput = new HarnessGrab.GrabInput(false, true);
        yield return Frames(2);
        Assert.IsFalse(grab.Held, "a palm 0.4 m away does not take it");
        rightInput = default;
        rightFrame = PalmDownAt(grab.Centre);
        yield return Frames(1);
        Assert.Less(grab.DistanceTo(rightFrame.PalmCentre), 0.15f, "test setup: the palm in reach");
        rightInput = new HarnessGrab.GrabInput(false, true);
        yield return Frames(1);
        Assert.IsTrue(grab.Held, "the index trigger in reach takes the real harness");

        // Held, looking ahead (away from it): the voice still waits.
        yield return Frames(FramesFor(3f));
        Assert.IsTrue(timeline.Holding && Mathf.Abs(timeline.Time - HoldPoint) < 1e-3f, "held without a look: still waiting at 41.1 s");
        Assert.AreEqual(ActionState.Open, guided.Find("harness").State);

        // Brought up in front of the eyes and looked at.
        rightFrame = PalmDownAt(head.position + new Vector3(0.15f, -0.3f, 0.35f));
        yield return Frames(1);
        head.rotation = Quaternion.LookRotation(grab.Centre - head.position);
        int looked = 0;
        while (guided.Find("harness").State == ActionState.Open)
        {
            if (looked++ > FramesFor(3f)) Assert.Fail("held and looked at for 3 s: still not done");
            head.rotation = Quaternion.LookRotation(grab.Centre - head.position);
            yield return Frames(1);
        }
        Assert.AreEqual(ActionState.Done, guided.Find("harness").State, "held and looked at: done");
        Assert.GreaterOrEqual(looked * Dt * Speed, 1.5f - Dt * Speed, "after 1.5 s of film");
        yield return Frames(2);
        Assert.IsFalse(timeline.Holding, "the voice goes on");

        // Carried over the slab, still held at `must_cross`: it slips and falls onto the slab, flat.
        rightFrame = PalmDownAt(new Vector3(-0.6f, 1.25f, -1.0f));
        float mustCross = timeline.TimeOf("must_cross");
        frames = 0;
        while (timeline.Time < mustCross)
        {
            if (frames++ > 2000) Assert.Fail("the clock never reached `must_cross`");
            Assert.IsTrue(grab.Held, $"held at {timeline.Time:0.00} s, before `must_cross`");
            yield return Frames(1);
        }
        yield return Frames(1);
        Assert.IsFalse(grab.Held, "at `must_cross` it slips from the hand");
        yield return Frames(FramesFor(1.2f));
        Assert.AreEqual(HarnessGrab.Pose.Lying, grab.Current, "and lies where it fell");
        Assert.AreEqual(HarnessGrab.Surface.Slab, grab.LandsOn, "on the slab");
        var model = grab.Target;
        Assert.AreEqual(0f, model.position.y, 1e-3f, "its pivot on the slab top");
        Assert.Less(Vector3.Angle(model.up, restRotation * Vector3.up), 0.1f, "flat, as it lay on the pallets");
        rightInput = default;
        LogModelAndShoot(model);

        // Restart: back on the pallets.
        director.GoIdle();
        yield return Frames(1);
        Assert.AreEqual(HarnessGrab.Pose.Resting, grab.Current);
        Assert.Less(Vector3.Distance(model.position, rest), 1e-4f, "back at its place on the pallets");
        Assert.Less(Quaternion.Angle(model.rotation, restRotation), 0.05f, "as it lay");
        Assert.IsTrue(grab.Shown, "shown");
        Assert.IsFalse(grab.Allowed, "Idle: not to be taken");
    }

    /// <summary>How far the model reaches below its pivot, and a picture of it lying on the slab.</summary>
    static void LogModelAndShoot(Transform model)
    {
        float below = 0f;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            var b = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                below = Mathf.Min(below, model.InverseTransformPoint(filter.transform.TransformPoint(corner)).y);
            }
        }
        Debug.Log($"[W3] Harness lying on the slab at {model.position}; its mesh box reaches {-below:0.000} m below its pivot");

        var go = new GameObject("W3SnapshotCamera");
        var camera = go.AddComponent<Camera>();
        Vector3 eye = model.position + new Vector3(0.55f, 0.75f, -0.55f);
        go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(model.position - eye));
        camera.fieldOfView = 70f;
        camera.nearClipPlane = 0.05f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = RenderSettings.fogColor;
        var rt = new RenderTexture(960, 720, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        string folder = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "snapshots");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "w3_harness_on_slab.png"), texture.EncodeToPNG());
        camera.targetTexture = null;
        Object.Destroy(texture);
        rt.Release();
        Object.Destroy(rt);
        Object.Destroy(go);
    }
}
