// Play mode tests of a whole film-mode session (DESIGN 4, 11, 12, 13) on a stand-in rig: Idle start after 3 s of
// stillness, the two glides, the fall variants, black, the bedroom placement, the end and the return to Idle, plus
// the headset-off pause and the "stay in place" dim, and the section 14 moments (eyes-opening intro with a distant
// flash, voices fog, trembling legs and rumble, heartbeat hook, bedroom light). No headset, no audio: the timeline runs
// on game time.
// Game time runs 4x faster than real time so a 2-minute film takes about 30 s.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class FilmDirectorTests
{
    const float Dt = 1f / 72f;
    const float Speed = 4f;

    GameObject root;
    Transform rig, head, startSpot, bedSpot, partnerMouth;
    RigPlacement placement;
    CueTimeline timeline;
    FilmDirector director;
    ViewFader fader;
    PlankMotion plank;
    VertigoEffect vertigo;
    PrototypeSettings settings;
    CueTable table;
    SceneEffects effects;
    FeetStandIn feet;
    Transform bootLeft;
    ControllerHaptics haptics;
    SoundCues sounds;
    BedroomEffects bedroom;
    Seagull seagull;
    FilmAudio filmAudio;
    AudioClip[] stressClips, creakClips;
    readonly List<Object> clips = new List<Object>();
    float fogStart, fogEnd;
    Color fogColour;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        Time.timeScale = Speed;
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        settings.vertigoVariant = VertigoVariant.Stretch;   // the fog and vertigo checks below are for the distortion path; DarkFog has its own test
        settings.interaction = InteractionModel.FixedFilm;  // these tests describe the fixed film (the default is VoiceWaits)
        table = CueTable.CreateDefault();

        root = new GameObject("TestRoot");
        startSpot = new GameObject("StartSpot").transform;
        startSpot.SetParent(root.transform);
        startSpot.SetPositionAndRotation(new Vector3(0f, 0f, -settings.startToEdge), Quaternion.identity);
        bedSpot = new GameObject("BedSpot").transform;
        bedSpot.SetParent(root.transform);
        bedSpot.SetPositionAndRotation(new Vector3(0.4f, 0.55f, -601.75f), Quaternion.identity);
        // Her mouth as Partner.json places it from the trainee's sitting-up spot (voice_offset_from_bedspot_unity).
        partnerMouth = new GameObject("PartnerMouth").transform;
        partnerMouth.SetParent(root.transform);
        partnerMouth.position = bedSpot.position + new Vector3(-0.68f, 0.786f, 0.114f);

        rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, 1.65f, -0.3f);
        head.localRotation = Quaternion.Euler(0f, 25f, 0f);

        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plankObject.name = "Plank";
        plankObject.transform.SetParent(root.transform);
        plankObject.transform.SetPositionAndRotation(new Vector3(0f, -0.015f, 3f), Quaternion.identity);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);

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
        bootLeft = new GameObject("BootLeft").transform;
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

        // The film's sound on short silent stand-in clips (the real ones are checked in edit mode).
        // Under the inactive Systems, so its Awake (which builds the sources from the clips) runs after the fields are set.
        var audioObject = new GameObject("FilmAudio");
        audioObject.transform.SetParent(systems.transform);
        filmAudio = audioObject.AddComponent<FilmAudio>();
        Set(filmAudio, "settings", settings);
        Set(filmAudio, "timeline", timeline);
        Set(filmAudio, "sounds", sounds);
        Set(filmAudio, "head", head);
        Set(filmAudio, "feet", feet.transform);
        Set(filmAudio, "bedSpot", bedSpot);
        Set(filmAudio, "partnerMouth", partnerMouth);
        Set(filmAudio, "seagull", seagull);
        foreach (var field in new[] { "rainLight", "rainHeavy", "windBed", "trafficBelow", "bedroomRain", "roomTone", "rainOnPlank",
            "thunderDistant", "thunderClose", "gustAtNape", "fallRush", "heartbeat", "gritRoll", "carHorn", "gullCall", "gullFlyOff",
            "gullWings" })
            Set(filmAudio, field, Clip(field, 1f));
        stressClips = Clips("stress", 8);
        creakClips = Clips("creak", 3);
        Set(filmAudio, "plankStress", stressClips);
        Set(filmAudio, "plankCreaks", creakClips);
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

        director.UserPresent = () => userPresent;
        userPresent = true;
        systems.SetActive(true);
        yield return null;
    }

    bool userPresent = true;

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

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    float Cue(string name) => table.TimeOf(name);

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

    IEnumerator WaitForRun()
    {
        int frames = 0;
        while (director.Current == FilmDirector.Phase.Idle && frames++ < 2000) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "the run started");
    }

    IEnumerator RunUntil(float t, System.Action perFrame = null)
    {
        int frames = 0;
        while (timeline.Running && timeline.Time < t && frames++ < 20000)
        {
            perFrame?.Invoke();
            yield return null;
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    [UnityTest]
    public IEnumerator Idle_IsBlackWithText_AndStartsAfter3sOfStillness()
    {
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current);
        yield return null;
        Assert.AreEqual(1f, fader.Level, 1e-4f, "black in Idle");
        Assert.AreEqual(Strings.IdleFilm, fader.ShownText);

        // Moving resets the stillness count.
        float startTime = Time.time;
        for (int i = 0; i < 60; i++)
        {
            head.localPosition += new Vector3(0.02f, 0f, 0f);
            yield return null;
        }
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "still Idle while moving");
        float stillFrom = Time.time;
        yield return WaitForRun();
        Assert.AreEqual(settings.idleStillTime, Time.time - stillFrom, 0.15f, "3 s of stillness");
        Assert.AreEqual(1.65f, director.StartHeadHeight, 1e-3f);
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "standing trainee: no lift");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(startSpot.position)), 1e-3f, "head on the start spot");
    }

    [UnityTest]
    public IEnumerator HeadsetLyingOnATable_DoesNotStartTheFilm()
    {
        userPresent = false;
        for (int i = 0; i < 120; i++) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "still and not worn: stays Idle");
        userPresent = true;
        yield return WaitForRun();
    }

    [UnityTest]
    public IEnumerator SeatedTrainee_IsLiftedToStandingEyeHeight()
    {
        head.localPosition = new Vector3(0.1f, 1.18f, 0f);
        yield return WaitForRun();
        Assert.AreEqual(1.18f, director.StartHeadHeight, 1e-3f);
        Assert.AreEqual(settings.standingEyeHeight - 1.18f, placement.Lift, 1e-3f);
        Assert.AreEqual(settings.standingEyeHeight, head.position.y, 1e-3f);
    }

    [UnityTest]
    public IEnumerator WholeFilm_VariantA_GlidesFallsWakesEnds_NeverRotatingTheView()
    {
        yield return WaitForRun();
        Quaternion runRotation = rig.rotation;
        float maxRotation = 0f;
        float maxFaderBeforeKick = 0f;
        System.Action watch = () =>
        {
            maxRotation = Mathf.Max(maxRotation, Quaternion.Angle(rig.rotation, runRotation));
            if (timeline.Time > 3f && timeline.Time < Cue("kick")) maxFaderBeforeKick = Mathf.Max(maxFaderBeforeKick, fader.Level);
        };

        yield return RunUntil(Cue("step_on") + 5f, watch);
        Assert.AreEqual(settings.glide1Target, placement.HeadS, 0.02f, "glide 1 to s = 0.5");
        yield return RunUntil(Cue("one_more") + 6f, watch);
        Assert.AreEqual(settings.glide2Target, placement.HeadS, 0.02f, "glide 2 to s = 1.5");
        Assert.AreEqual(0f, placement.HeadD, 1e-3f, "glides never move sideways");

        yield return RunUntil(Cue("kick") + 0.3f, watch);
        Assert.AreEqual(FilmDirector.Phase.Falling, director.Current);
        Assert.IsTrue(vertigo.Frozen, "vertigo frozen at kick");
        Assert.IsTrue(plank.Kicked, "the plank snapped at kick");
        Assert.IsTrue(plank.gameObject.activeSelf, "the plank stays; it never falls");
        Assert.AreEqual(-0.015f, plank.transform.position.y, 1e-3f, "plank still at rest: it bends, its ends stay on the slabs");
        Assert.Greater(placement.Drop, 0.3f, "dropping");
        Assert.Less(fader.Level, 0.01f, "variant A: the view stays open while falling");

        yield return RunUntil(Cue("cut") + 0.05f, watch);
        Assert.AreEqual(0.5f * 9.8f * 0.81f, director.DropAtCut, 0.01f, "drop at the cut");
        Assert.GreaterOrEqual(director.EyeAboveStreetAtCut, 3f, "the street never arrives");
        Assert.AreEqual(1f, fader.Level, 1e-4f, "hard cut to black");
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current);
        Assert.AreEqual(0f, placement.Drop, 1e-4f, "drop reset while black");
        Assert.Less(maxRotation, 0.01f, "the rig never rotated from the start to the cut");
        Assert.Less(maxFaderBeforeKick, 0.01f, "no fade or dim during the film");

        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current);
        Assert.AreEqual(1f, fader.Level, 1e-4f, "still black just after wake");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(bedSpot.position)), 1e-3f, "head on the sitting-up spot");
        Assert.AreEqual(bedSpot.position.y + settings.bedHeadAboveMattress, head.position.y, 1e-3f, "mattress 0.75 m below the head");
        Assert.AreEqual(0f, Vector3.Angle(Flat(head.forward), bedSpot.forward), 0.1f, "facing the foot of the bed");
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "lift zero in the bedroom");
        Vector3 euler = rig.rotation.eulerAngles;
        Assert.AreEqual(0f, Mathf.DeltaAngle(0f, euler.x), 1e-3f, "bedroom placement: yaw only");
        Assert.AreEqual(0f, Mathf.DeltaAngle(0f, euler.z), 1e-3f);

        yield return RunUntil(Cue("wake") + settings.wakeFadeDelay + settings.wakeFadeTime + 0.1f);
        Assert.Less(fader.Level, 0.01f, "faded in to the bedroom");

        float end = Cue("end");
        yield return RunUntil(end + settings.endHold - 0.1f);
        Assert.Less(fader.Level, 0.01f, "the end holds 3 s");
        yield return RunUntil(end + settings.endHold + settings.endFade + 0.2f);
        Assert.AreEqual(1f, fader.Level, 1e-4f, "faded out");
        Assert.AreEqual(Strings.TakeOffHeadset, fader.ShownText);

        int frames = 0;
        while (director.Current != FilmDirector.Phase.Idle && frames++ < 2000) yield return null;
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "back to Idle for the next trainee");
        yield return null;
        Assert.AreEqual(Strings.IdleFilm, fader.ShownText);
        Assert.IsFalse(plank.Kicked, "plank back");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(startSpot.position)), 1e-3f, "rig back on the start spot");
    }

    [UnityTest]
    public IEnumerator VariantB_GoesBlack80msAfterKick_WithoutDrop()
    {
        settings.fallVariant = FallVariant.B;
        yield return WaitForRun();
        // Let the intro fade-in finish before jumping ahead.
        yield return RunUntil(2f);
        Assert.Less(fader.Level, 0.01f, "intro faded in");
        // Real-time frames from here: the checks are 30-50 ms apart.
        Time.timeScale = 1f;
        timeline.AdvanceTo(Cue("kick") - 0.5f);
        yield return RunUntil(Cue("kick") + 0.05f);
        Assert.Less(fader.Level, 0.01f, "not yet black at 50 ms");
        yield return RunUntil(Cue("kick") + 0.12f);
        Assert.AreEqual(1f, fader.Level, 1e-4f, "black by 120 ms");
        Assert.AreEqual(0f, placement.Drop, 1e-4f, "no drop");
    }

    [UnityTest]
    public IEnumerator VariantC_SinksSlowly_AndFadesInTheLastSecond()
    {
        settings.fallVariant = FallVariant.C;
        yield return WaitForRun();
        // Let the intro fade-in finish before jumping ahead.
        yield return RunUntil(2f);
        Assert.Less(fader.Level, 0.01f, "intro faded in");
        // Real-time frames from here: the checks are 30-50 ms apart.
        Time.timeScale = 1f;
        timeline.AdvanceTo(Cue("kick") - 0.5f);
        yield return RunUntil(Cue("kick") + 0.95f);
        Assert.AreEqual(FilmDirector.Phase.Falling, director.Current, "no hard cut at `cut` in variant C");
        Assert.Less(fader.Level, 0.05f);
        Assert.Less(placement.Drop, 0.35f);
        yield return RunUntil(Cue("kick") + 1.5f);
        Assert.AreEqual(0.5f, fader.Level, 0.1f, "half faded");
        yield return RunUntil(Cue("kick") + settings.variantCSinkTime + 0.1f);
        Assert.AreEqual(1f, fader.Level, 1e-4f);
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current);
    }

    [UnityTest]
    public IEnumerator VariantVoid_HidesTheWorld_FallsLikeA_AndRestoresItAtIdle()
    {
        settings.fallVariant = FallVariant.Void;
        var building = GameObject.CreatePrimitive(PrimitiveType.Cube);
        building.name = "WorldBuilding";
        var buildingRenderer = building.GetComponent<Renderer>();
        try
        {
            yield return WaitForRun();
            yield return RunUntil(2f);
            Time.timeScale = 1f;
            timeline.AdvanceTo(Cue("kick") - 0.5f);
            yield return RunUntil(Cue("kick") - 0.1f);
            Assert.IsTrue(buildingRenderer.enabled, "the world is there before the kick");
            yield return RunUntil(Cue("kick") + 0.5f);
            Assert.IsFalse(buildingRenderer.enabled, "the world is gone after the kick");
            Assert.IsTrue(director.VoidOn);
            Assert.AreEqual(1f, vertigo.Scale, 1e-4f, "no stretch during the fall");
            Assert.AreEqual(FilmDirector.DropAt(settings, FallVariant.A, 0.5f), placement.Drop, 0.15f, "same drop as A");
            director.GoIdle();
            yield return null;
            Assert.IsTrue(buildingRenderer.enabled, "the world is back at Idle");
            Assert.IsFalse(director.VoidOn);
        }
        finally
        {
            Object.Destroy(building);
        }
    }

    [UnityTest]
    public IEnumerator HeadsetOff_PausesTheClock_ResumesWithin60s_ElseIdle()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        director.HeadsetRemoved();
        float paused = timeline.Time;
        for (int i = 0; i < 30; i++) yield return null;
        Assert.AreEqual(paused, timeline.Time, 1e-5f, "clock holds while the headset is off");
        Assert.IsTrue(AudioListener.pause, "muted");
        director.HeadsetPutOn(20f);
        Assert.IsFalse(AudioListener.pause);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.Greater(timeline.Time, paused, "resumed");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);

        director.HeadsetRemoved();
        director.HeadsetPutOn(settings.pauseResumeWindow + 1f);
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "off too long: back to Idle");
        Assert.AreEqual(Speed, Time.timeScale, 1e-4f, "time scale restored");
    }

    [UnityTest]
    public IEnumerator HeadsetOff_DuringAGlide_SnapsToItsEnd_AndResumesWithAFadeIn()
    {
        // DESIGN 11.7: the glide jumps to its end while nobody is looking; back on, the view fades in over 1 s.
        yield return WaitForRun();
        yield return RunUntil(Cue("step_on") + settings.glide1Delay + 0.5f);
        Assert.AreNotEqual(RigPlacement.Motion.None, placement.CurrentMotion, "glide 1 is running");
        director.HeadsetRemoved();
        Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion, "the glide ended");
        Assert.AreEqual(settings.glide1Target, placement.HeadS, 0.02f, "at the glide's end");
        Assert.AreEqual(1f, fader.Level, 1e-4f, "black while paused");
        director.HeadsetPutOn(5f);
        yield return null;
        Assert.Greater(fader.Level, 0.5f, "fading in, not a jump");
        yield return RunUntil(timeline.Time + settings.resumeFadeTime * 1.2f);
        Assert.Less(fader.Level, 0.01f, "open again");
    }

    [UnityTest]
    public IEnumerator HeadsetOffForLong_GoesToIdle_AlsoWhenTrackingComesBackLast()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        // A headset taken off loses tracking too; on the way back the headset event comes first, tracking last.
        director.HeadsetRemoved();
        director.TrackingLost();
        director.HeadsetPutOn(settings.pauseResumeWindow + 60f);
        Assert.IsTrue(director.Paused, "still paused: tracking is still lost");
        director.TrackingAcquired();
        Assert.IsFalse(director.Paused);
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "the next trainee starts from the beginning");
    }

    [UnityTest]
    public IEnumerator TrackingLost_ShowsText_WaitsWithoutTimeout_FocusLossStacks()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        float paused = timeline.Time;
        director.TrackingLost();
        Assert.IsTrue(director.Paused);
        Assert.AreEqual(Strings.TrackingLost, fader.FilmText);
        director.FocusLost();
        director.TrackingAcquired();
        Assert.IsTrue(director.Paused, "still paused: focus is still lost");
        Assert.AreNotEqual(Strings.TrackingLost, fader.FilmText, "tracking text cleared");
        director.FocusAcquired();
        Assert.IsFalse(director.Paused);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.Greater(timeline.Time, paused, "resumed");
    }

    // ---- Tracking origin change (headset run 2026-12-20: the floor set again mid-run put the eye into the slab) ----

    static float WorldYaw(Transform t)
    {
        Vector3 flat = FeetStandIn.HeadYawForward(t.forward, t.up);
        return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
    }

    /// <summary>The runtime's change as the head sees it: the floor height and a recentre (position and yaw) at once.</summary>
    void ShiftTrackingOrigin(float headUp, Vector3 shift, float yaw)
    {
        head.localPosition = Quaternion.Euler(0f, yaw, 0f) * head.localPosition + shift + Vector3.up * headUp;
        head.localRotation = Quaternion.Euler(0f, yaw, 0f) * head.localRotation;
    }

    IEnumerator WaitForRecalibration(System.Action perFrame = null)
    {
        int frames = 0;
        while (director.Recalibrating && frames++ < FilmDirector.RecalibrateMaxFrames + 50)
        {
            perFrame?.Invoke();
            yield return null;
        }
        Assert.IsFalse(director.Recalibrating, "the wait after the change ended");
    }

    [UnityTest]
    public IEnumerator FloorSetAgainMidRun_PausesBlack_ReMeasures_PutsTheHeadBack_AndGoesOn()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        Vector3 before = head.position;
        float yawBefore = WorldYaw(head);
        float clock = timeline.Time;
        // The change shows in the head in the same frame as its event (the worse order).
        ShiftTrackingOrigin(0.12f, new Vector3(-0.6f, 0f, 0.4f), 70f);
        director.TrackingOriginChanged();
        Assert.IsTrue(director.Paused, "paused at once");
        Assert.AreEqual(FilmDirector.PauseReason.TrackingOrigin, director.PauseReasons);
        Assert.AreEqual(1f, fader.Level, 1e-4f, "black while the head is measured again");
        int frames = 0;
        float heldClock = float.NaN;
        yield return WaitForRecalibration(() => { frames++; heldClock = timeline.Time; });
        Assert.AreEqual(clock, heldClock, 1e-5f, "the clock held through the wait");
        Assert.GreaterOrEqual(frames, FilmDirector.RecalibrateMinFrames - 1, "waited for a steady head");
        Assert.IsFalse(director.Paused, "going on");
        Assert.AreEqual(1, director.Recalibrations);
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(before)), 1e-3f, "the head is back where it was on the slab");
        Assert.AreEqual(0f, Mathf.DeltaAngle(yawBefore, WorldYaw(head)), 0.1f, "looking the same way in the world");
        Assert.AreEqual(1.77f, director.StartHeadHeight, 1e-3f, "the new height measured");
        Assert.AreEqual(0f, placement.Lift, 1e-4f, "standing: no lift");
        Assert.AreEqual(startSpot.position.y + 1.77f, head.position.y, 1e-3f, "the slab top is the real floor again");
        Assert.AreEqual(Speed, Time.timeScale, 1e-4f, "time scale restored");
        yield return RunUntil(clock + settings.resumeFadeTime * 1.5f);
        Assert.Greater(timeline.Time, clock, "the clock runs on");
        Assert.Less(fader.Level, 0.01f, "open again, and the stay-in-place spot moved with the origin (no dim)");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
    }

    [UnityTest]
    public IEnumerator FloorRaisedMidRun_UnderTheSeatedHeight_LiftsToStandingEyeHeight()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        Assert.AreEqual(0f, placement.Lift, 1e-4f);
        director.TrackingOriginChanged();
        ShiftTrackingOrigin(-0.45f, Vector3.zero, 0f);
        yield return WaitForRecalibration();
        Assert.AreEqual(1.20f, director.StartHeadHeight, 1e-3f);
        Assert.AreEqual(settings.standingEyeHeight - 1.20f, placement.Lift, 1e-3f, "seated now: lifted as at the start");
        Assert.AreEqual(startSpot.position.y + settings.standingEyeHeight, head.position.y, 1e-3f);
    }

    [UnityTest]
    public IEnumerator TrackingOriginChange_InIdle_OnlyStartsTheMeasurementsAgain()
    {
        for (int i = 0; i < 30; i++) yield return null;   // 1.7 s of game time: still Idle (it starts at 3 s)
        Assert.Greater(director.IdleStill, 0.5f);
        director.TrackingOriginChanged();
        Assert.IsFalse(director.Paused, "nothing to pause in Idle");
        Assert.IsFalse(director.Recalibrating);
        Assert.AreEqual(0f, director.IdleStill, "stillness counted again");
        ShiftTrackingOrigin(0.1f, Vector3.zero, 0f);
        yield return WaitForRun();
        Assert.AreEqual(1.75f, director.StartHeadHeight, 1e-3f, "the start measured the new height only");
    }

    [UnityTest]
    public IEnumerator FloorSetFromTheSystemMenu_IsMeasuredOnlyAfterTheMenuCloses_AndAMovingHeadWaits()
    {
        yield return WaitForRun();
        yield return RunUntil(10f);
        Vector3 before = head.position;
        director.FocusLost();
        director.TrackingOriginChanged();
        ShiftTrackingOrigin(-0.08f, new Vector3(0.3f, 0f, 0f), -40f);
        for (int i = 0; i < FilmDirector.RecalibrateMaxFrames + 20; i++) yield return null;
        Assert.IsTrue(director.Recalibrating, "no measuring while the menu is open");
        director.FocusAcquired();
        Assert.IsTrue(director.Paused, "still black: the head is not measured yet");
        // A moving head keeps the wait going.
        for (int i = 0; i < 60; i++)
        {
            head.localPosition += new Vector3(0.01f, 0f, 0f);
            yield return null;
        }
        Assert.IsTrue(director.Recalibrating, "waiting for a steady head");
        head.localPosition -= new Vector3(0.6f, 0f, 0f);
        yield return WaitForRecalibration();
        Assert.IsFalse(director.Paused);
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current, "back within the window: the run goes on");
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(before)), 1e-3f, "the head is back where it was");
        Assert.AreEqual(startSpot.position.y + 1.57f, head.position.y, 1e-3f);
    }

    [UnityTest]
    public IEnumerator FloorLoweredFromTheMenu_TheHeadJumpsBeforeTheEvent_ThePoseFromBeforeTheMenuPutsItBack()
    {
        // The order of the headset run of 2026-12-20: focus lost, the head jumps while the menu is open, focus back,
        // and the event only some frames later (0.10 s, 7 frames at 72 fps; here more than the pose history).
        yield return WaitForRun();
        yield return RunUntil(10f);
        Vector3 before = head.position;
        float yawBefore = WorldYaw(head);
        director.FocusLost();
        for (int i = 0; i < 5; i++) yield return null;
        ShiftTrackingOrigin(0.3f, new Vector3(0.5f, 0f, -0.3f), 35f);
        for (int i = 0; i < 10; i++) yield return null;
        director.FocusAcquired();
        Assert.IsFalse(director.Paused, "the menu closed: the run goes on");
        for (int i = 0; i < 10; i++) yield return null;
        director.TrackingOriginChanged();
        yield return WaitForRecalibration();
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(before)), 1e-3f, "the head is back where it was before the menu");
        Assert.AreEqual(0f, Mathf.DeltaAngle(yawBefore, WorldYaw(head)), 0.1f, "looking the same way as before the menu");
        Assert.AreEqual(1.95f, director.StartHeadHeight, 1e-3f, "the new height measured");
        Assert.AreEqual(startSpot.position.y + 1.95f, head.position.y, 1e-3f, "the slab top is the real floor");
        Assert.AreEqual(FilmDirector.Phase.Running, director.Current);
    }

    [UnityTest]
    public IEnumerator AfterTheMenu_WithNoChange_ThePoseHistoryIsLiveAgain()
    {
        // The menu closed and no change came: once the hold is over a later recentre takes the pose of just before it.
        yield return WaitForRun();
        yield return RunUntil(10f);
        director.FocusLost();
        yield return null;
        director.FocusAcquired();
        for (int i = 0; i < FilmDirector.PoseHoldAfterAway + 10; i++) yield return null;
        head.localPosition += new Vector3(0.2f, 0f, 0.1f);
        for (int i = 0; i < 10; i++) yield return null;
        Vector3 before = head.position;
        ShiftTrackingOrigin(0f, new Vector3(-0.4f, 0f, 0.2f), -25f);
        director.TrackingOriginChanged();
        yield return WaitForRecalibration();
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(before)), 1e-3f, "back where it was just before the change, not before the menu");
    }

    [UnityTest]
    public IEnumerator TrackingOriginChange_DuringTheFall_GoesBlack_AndContinuesToTheBedroom()
    {
        yield return WaitForRun();
        yield return RunUntil(Cue("kick") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Falling, director.Current);
        director.TrackingOriginChanged();
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current, "black at once");
        Assert.AreEqual(0f, placement.Drop, 1e-4f);
        ShiftTrackingOrigin(0.05f, new Vector3(0.2f, 0f, 0f), 30f);
        yield return WaitForRecalibration();
        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current);
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(bedSpot.position)), 1e-3f, "placed on the bed afresh");
    }

    [UnityTest]
    public IEnumerator TrackingOriginChange_InTheBedroom_KeepsTheHeadWhereItWas()
    {
        yield return WaitForRun();
        yield return RunUntil(Cue("wake") + 1f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current);
        Vector3 before = head.position;
        float yawBefore = WorldYaw(head);
        director.TrackingOriginChanged();
        ShiftTrackingOrigin(-0.3f, new Vector3(0.5f, 0f, -0.2f), 120f);
        yield return WaitForRecalibration();
        Assert.AreEqual(0f, Vector3.Distance(head.position, before), 1e-3f, "sitting up on the bed where it was, at its height");
        Assert.AreEqual(0f, Mathf.DeltaAngle(yawBefore, WorldYaw(head)), 0.1f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current);
    }

    [UnityTest]
    public IEnumerator Boots_StandOnThePlankTop_AndDropWithTheRigFromTheKick()
    {
        yield return WaitForRun();
        yield return RunUntil(Cue("sway"));
        float top = plank.TopAt(feet.transform.position);
        string where = $"feet {feet.transform.position}, head {head.position}, plank {plank.transform.position} {plank.transform.lossyScale}, drop {placement.Drop}";
        Assert.AreEqual(top, feet.transform.position.y, 0.005f, "on the plank's top face, not inside it: " + where);
        var bootRenderer = bootLeft.gameObject.AddComponent<MeshRenderer>();
        Assert.IsTrue(bootRenderer.enabled, "boots shown on the plank");
        yield return RunUntil(Cue("kick") + 0.1f);
        Assert.Greater(placement.Drop, 0f, "falling");
        Assert.IsTrue(feet.Hidden, "the legs go with the kick");
        Assert.IsFalse(bootRenderer.enabled);
        // A test coroutine resumes after Update and before LateUpdate: the boots shown now were placed from the rig
        // of the frame before, so compare with that rig height after one more frame.
        float rigY = rig.position.y;
        yield return null;
        Assert.AreEqual(rigY, feet.transform.position.y, 1e-3f, "the boots go down with the rig at once");
    }

    [UnityTest]
    public IEnumerator HeadsetOff_AfterTheKick_GoesBlack_AndContinuesToTheBedroom()
    {
        yield return WaitForRun();
        yield return RunUntil(Cue("kick") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Falling, director.Current);
        director.HeadsetRemoved();
        Assert.AreEqual(FilmDirector.Phase.Black, director.Current, "black at once");
        Assert.AreEqual(0f, placement.Drop, 1e-4f, "drop reset unseen");
        Assert.IsFalse(feet.Hidden, "legs back, unseen in the black");
        director.HeadsetPutOn(3f);
        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(FilmDirector.Phase.Bedroom, director.Current);
        Assert.IsTrue(feet.InBed, "in pyjamas in the bed");
    }

    [UnityTest]
    public IEnumerator TrainerControls_CycleVariantsInIdle_AndRestartMidRun()
    {
        var trainer = root.AddComponent<TrainerControls>();
        trainer.Director = director;
        trainer.Fader = fader;
        yield return null;
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current);
        settings.fallVariant = FallVariant.A;
        settings.vertigoVariant = VertigoVariant.Stretch;
        trainer.Tick(0.02f, false, true, false, false);
        Assert.AreEqual(FallVariant.B, settings.fallVariant);
        trainer.Tick(0.02f, false, false, true, false);
        Assert.AreEqual(VertigoVariant.Drop, settings.vertigoVariant);
        StringAssert.Contains("B", trainer.Notice);
        StringAssert.Contains(trainer.Notice, fader.FilmText, "shown on the Idle text");
        settings.fallVariant = FallVariant.A;
        trainer.Tick(0.02f, false, false, false, true);
        Assert.AreNotEqual(FilmDirector.Phase.Idle, director.Current, "the trigger starts the run");
        yield return RunUntil(Cue("plank"));
        trainer.Tick(0.02f, false, true, false, false);
        Assert.AreEqual(FallVariant.A, settings.fallVariant, "no variant change during a run");
        trainer.Tick(1.0f, true, false, false, false);
        Assert.AreNotEqual(FilmDirector.Phase.Idle, director.Current, "a short press does nothing");
        trainer.Tick(0.6f, true, false, false, false);
        Assert.AreEqual(FilmDirector.Phase.Idle, director.Current, "held 1.5 s: restart");
        Object.Destroy(trainer);
    }

    [UnityTest]
    public IEnumerator LeavingTheSpot_DimsTheView_WithStayInPlace()
    {
        yield return WaitForRun();
        yield return RunUntil(8f);
        Assert.Less(fader.Level, 0.01f);
        head.localPosition += head.parent.InverseTransformDirection(Vector3.right) * 0.7f;
        yield return RunUntil(10f);
        Assert.Greater(fader.Level, 0.8f, "dimmed");
        Assert.AreEqual(Strings.StayInPlace, fader.ShownText);
        head.localPosition -= head.parent.InverseTransformDirection(Vector3.right) * 0.7f;
        yield return RunUntil(12f);
        Assert.Less(fader.Level, 0.01f, "clear again once back");
        Assert.AreEqual("", fader.ShownText);
    }

    [UnityTest]
    public IEnumerator FilmAudio_PlankStress_FollowsTheSway_VoicesAreNeverDoubled_AndTheCutSilencesTheSite()
    {
        var events = new List<(AudioClip clip, float time)>();
        filmAudio.OneShotStarted += (clip, time) => events.Add((clip, time));
        yield return WaitForRun();
        yield return RunUntil(Cue("intro") + 1f);
        Assert.IsTrue(filmAudio.SiteSound, "the site's sound is on from intro");

        // Through the voices: the voice track is muted while a placed clip speaks, and back for the narrator.
        bool mutedA = false, openBetween = false;
        yield return RunUntil(86f, () =>
        {
            float t = timeline.Time;
            if (t > 82.5f && t < 84f && filmAudio.NarrationLevel == 0f) mutedA = true;
            if (t > 84.4f && t < 85.8f && filmAudio.NarrationLevel == 1f) openBetween = true;
        });
        Assert.IsTrue(mutedA, "voice track muted under inner voice A");
        Assert.IsTrue(openBetween, "the narrator's own line between the voices stays");

        float sway = Cue("sway"), jolt = Cue("jolt"), kick = Cue("kick");
        yield return RunUntil(Cue("cut") + 0.5f);
        var stress = new HashSet<AudioClip>(stressClips);
        foreach (var c in creakClips) stress.Add(c);
        var plankEvents = events.FindAll(e => stress.Contains(e.clip) && e.time >= sway - 0.01f);
        Assert.GreaterOrEqual(plankEvents.Count, 3, "a run of plank stress from sway to kick");
        foreach (var e in plankEvents) Assert.LessOrEqual(e.time, kick + 0.05f, "stops at kick");
        for (int i = 2; i < plankEvents.Count; i++)
        {
            if (plankEvents[i].time >= jolt - 0.01f) break;
            Assert.AreNotSame(plankEvents[i - 1].clip, plankEvents[i].clip, "never the same creak twice in a row");
            Assert.AreNotSame(plankEvents[i - 2].clip, plankEvents[i].clip, "nor one of the last two");
        }
        Assert.IsTrue(events.Exists(e => e.time >= jolt - 0.01f && e.time < jolt + 0.1f && (e.clip == stressClips[2] || e.clip == stressClips[3] || e.clip == stressClips[6])),
            "the heavy stress at the jolt (03, 04 or 07)");
        Assert.IsTrue(events.Exists(e => e.clip.name == "fallRush"), "the rush of the fall at kick");
        Assert.IsFalse(filmAudio.SiteSound, "the cut silences the site");
        int afterCut = events.Count;
        // Her first faint line in the black follows the head (the listener is still 600 m from the bedroom).
        yield return RunUntil(112.5f);
        var woman = filmAudio.VoiceSource(2);
        Assert.IsTrue(woman.isPlaying, "the woman's line plays in the black");
        Assert.AreEqual(1.02f, Vector3.Distance(woman.transform.position, head.position), 0.05f, "1 m left of the head in the black");
        yield return RunUntil(Cue("wake") - 0.5f);
        Assert.AreEqual(afterCut, events.Count, "silence in the black");

        // The woman left of the bed: the voice track is muted under her.
        yield return RunUntil(113f);
        Assert.AreEqual(0f, filmAudio.NarrationLevel, 1e-4f, "voice track muted under the woman");
        // In the bedroom her voice comes from her mouth (user decision 2026-12-23: she is seen, sitting up beside them).
        yield return RunUntil(116f);
        Assert.IsTrue(woman.isPlaying, "still her line");
        Assert.AreEqual(0f, Vector3.Distance(woman.transform.position, partnerMouth.position), 1e-3f, "from her mouth in the bedroom");
        yield return RunUntil(Cue("nightmare") + 3f);
        Assert.AreEqual(1f, filmAudio.NarrationLevel, 1e-4f, "back for Oh, kabusmuş");
        Assert.IsTrue(events.Exists(e => e.clip.name == "heartbeat" && e.time > Cue("nightmare")), "calm heartbeat in the bedroom");
        // The partner stays seated (user decision 2026-12-23): no slippers walking away, no door left ajar.
        Assert.IsFalse(events.Exists(e => e.clip.name == "slippers" || e.clip.name == "doorAjar"), "no slippers, no door");
    }

    [UnityTest]
    public IEnumerator DarkFog_ClosesInFromStepOn_FullAtSway_NoneInTheBedroom()
    {
        settings.vertigoVariant = VertigoVariant.DarkFog;
        yield return WaitForRun();
        yield return RunUntil(Cue("step_on") - 0.1f);
        Assert.AreEqual(0f, effects.Darkness, 1e-4f, "no darkness on the slab");
        float minEndBeforeSway = float.MaxValue, maxDarkBeforeSway = 0f;
        yield return RunUntil(Cue("sway") - 0.1f, () =>
        {
            maxDarkBeforeSway = Mathf.Max(maxDarkBeforeSway, effects.Darkness);
            minEndBeforeSway = Mathf.Min(minEndBeforeSway, RenderSettings.fogEndDistance);
        });
        Assert.AreEqual(settings.darkFogBase, maxDarkBeforeSway, 0.02f, "ramps to the base amount on the plank");
        yield return RunUntil(Cue("kick") - 0.2f);
        Assert.Greater(effects.Darkness, 0.95f, "fully dark by the end of the sway");
        Assert.Less(RenderSettings.fogEndDistance, settings.darkFogEnd + 0.5f, "the fog wall is close");
        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(0f, effects.Darkness, 1e-4f, "none in the bedroom");
    }

    [UnityTest]
    public IEnumerator Section14_IntroFlash_VoicesFog_TremblingLegs_Heartbeat_BedroomLight()
    {
        yield return WaitForRun();
        Quaternion runRotation = rig.rotation;
        float maxRotation = 0f, maxGlow = 0f, maxSurfaceFlash = 0f;
        float maxBootShakeBeforeSway = 0f, maxBootShakeInSway = 0f;
        float maxRumbleBeforeSway = 0f, maxRumbleInSway = 0f;
        float fogEndWhileVoices = float.MaxValue;
        // The boots stand where their last step put them (planted steps, 2026-12-10): shake is measured sideways and
        // along from where the left boot came to stand, while it is not carried or stepping.
        Vector3 bootRest = Vector3.zero;
        bool bootStanding = false;
        System.Action watch = () =>
        {
            float t = timeline.Time;
            maxRotation = Mathf.Max(maxRotation, Quaternion.Angle(rig.rotation, runRotation));
            if (t < Cue("weather")) { maxGlow = Mathf.Max(maxGlow, effects.FogGlow); maxSurfaceFlash = Mathf.Max(maxSurfaceFlash, effects.Flash); }
            bool carried = t > Cue("step_on") && t < Cue("step_on") + 6f || t > Cue("one_more") && t < Cue("one_more") + 5f;
            float shake = 0f;
            if (carried || feet.SteppingFoot >= 0 || feet.WalkWeight > 0f) bootStanding = false;
            else
            {
                var flat = Vector3.ProjectOnPlane(bootLeft.localPosition, Vector3.up);
                if (!bootStanding) { bootRest = flat; bootStanding = true; }
                shake = (flat - bootRest).magnitude;
            }
            if (t < Cue("sway")) { maxBootShakeBeforeSway = Mathf.Max(maxBootShakeBeforeSway, shake); maxRumbleBeforeSway = Mathf.Max(maxRumbleBeforeSway, haptics.Rumble); }
            else if (t < Cue("kick")) { maxBootShakeInSway = Mathf.Max(maxBootShakeInSway, shake); maxRumbleInSway = Mathf.Max(maxRumbleInSway, haptics.Rumble); }
            if (t > Cue("voices") + settings.voicesFogDelay + settings.voicesFogCloseTime + 0.1f && t < Cue("one_more"))
                fogEndWhileVoices = Mathf.Min(fogEndWhileVoices, RenderSettings.fogEndDistance);
        };

        // Intro: eyes opening on the 1.2 s curve, slow at first.
        yield return RunUntil(0.2f, watch);
        Assert.Greater(fader.Level, 0.8f, "eyes still mostly closed after 0.2 s");
        yield return RunUntil(settings.wakeFadeTime + 0.1f, watch);
        Assert.Less(fader.Level, 0.01f, "open after 1.2 s");
        yield return RunUntil(Cue("weather"), watch);
        Assert.Greater(maxGlow, 0.2f, "a distant flash lights the fog");
        Assert.Less(maxSurfaceFlash, 0.3f, "but barely the surfaces");
        Assert.AreEqual(1, sounds.Count(SoundCues.Sound.Thunder), "distant thunder hook after the flash");

        yield return RunUntil(Cue("must_cross") + settings.seagullDelay - 0.2f, watch);
        Assert.IsFalse(seagull.Flying, "the gull waits on the edge");
        yield return RunUntil(Cue("must_cross") + settings.seagullDelay + 1f, watch);
        Assert.IsTrue(seagull.Flying, "the gull takes off at must_cross");
        Assert.Greater(seagull.transform.position.y, -0.01f, "and does not fly down");
        yield return RunUntil(Cue("voices"), watch);
        Assert.IsFalse(seagull.gameObject.activeSelf, "out of sight long before the voices");
        Assert.AreEqual(420f, RenderSettings.fogEndDistance, 0.01f, "fog open before the voices");
        yield return RunUntil(Cue("one_more") - 0.1f, watch);
        Assert.AreEqual(settings.voicesFogEnd, fogEndWhileVoices, 0.01f, "fog closed in around the plank during the voices");
        yield return RunUntil(Cue("one_more") + settings.oneMoreFogOpenTime + 0.2f, watch);
        Assert.AreEqual(420f, RenderSettings.fogEndDistance, 0.01f, "the fog opens again with the step");

        yield return RunUntil(Cue("kick") + 0.2f, watch);
        Assert.Less(maxBootShakeBeforeSway, 1e-4f, "legs still before the sway");
        Assert.Greater(maxBootShakeInSway, 0.002f, "legs tremble in the sway");
        Assert.AreEqual(0f, maxRumbleBeforeSway, 1e-5f);
        Assert.AreEqual(settings.swayRumbleTo, maxRumbleInSway, 0.01f, "rumble grows to its peak");
        Assert.AreEqual(0f, haptics.Rumble, 1e-5f, "rumble stops at the kick");
        Assert.AreEqual(0f, feet.Tremble, 1e-5f, "tremble stops at the kick");
        Assert.Less(maxRotation, 0.01f, "the view never moved");
        var beats = sounds.BeatTimes;
        Assert.Greater(beats.Count, 40, "heartbeat hook from step_on");
        Assert.AreEqual(Cue("step_on"), beats[0], 0.05f);
        float last = beats[beats.Count - 1];
        Assert.Greater(Cue("kick") - last, 0.3f, "a beat of silence before the kick");
        Assert.AreEqual(1, sounds.Count(SoundCues.Sound.GustAtNape));
        Assert.AreEqual(1, sounds.Count(SoundCues.Sound.RainDip));
        Assert.AreEqual(1, sounds.Count(SoundCues.Sound.BootSqueak));
        Assert.AreEqual(2, sounds.Count(SoundCues.Sound.Thunder), "plank thunder too");

        yield return RunUntil(Cue("wake") + 0.2f);
        Assert.AreEqual(1, sounds.Count(SoundCues.Sound.RainOnWindow));
        // The partner stays seated (user decision 2026-12-23): the hallway is lit from the first frame, no fade-up.
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-4f, "hallway lit at the wake-up");
        Assert.Less(bedroom.MorningLevel, 0.5f, "morning light still faint at the wake-up");
        yield return RunUntil(Cue("wake") + 6.3f);
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-4f, "the hallway stays lit");
        yield return RunUntil(Cue("nightmare") + settings.morningLightFadeTime + 0.2f);
        Assert.AreEqual(1f, bedroom.MorningLevel, 1e-4f, "warm morning light at `nightmare`");
        Assert.Greater(sounds.Count(SoundCues.Sound.CalmHeartbeat), 1, "calm heartbeat in the bedroom");
    }

    // ---- Review 2026-12-24 ----

    [UnityTest]
    public IEnumerator ASecondPauseDuringTheResumeFade_OrTheEyesOpening_StillEndsClear()
    {
        yield return WaitForRun();
        // In the eyes' opening at the start.
        yield return RunUntil(0.4f);
        Assert.Greater(fader.FilmLevel, 0.2f, "test: the eyes are still opening");
        director.HeadsetRemoved();
        yield return null;
        director.HeadsetPutOn(2f);
        yield return RunUntil(timeline.Time + settings.resumeFadeTime * 1.5f);
        Assert.Less(fader.Level, 0.01f, "clear after a pause in the eyes' opening");

        // The headset run of 2026-12-20: the menu closes, the fade in starts, and the origin event comes 0.1 s later.
        yield return RunUntil(10f);
        director.FocusLost();
        yield return null;
        director.FocusAcquired();
        yield return RunUntil(timeline.Time + 0.15f);
        Assert.Greater(fader.FilmLevel, 0.5f, "test: the resume fade has just begun");
        director.TrackingOriginChanged();
        yield return WaitForRecalibration();
        yield return RunUntil(timeline.Time + settings.resumeFadeTime * 1.5f);
        Assert.Less(fader.Level, 0.01f, "clear after the second pause");
    }

    [UnityTest]
    public IEnumerator HeavyRain_AfterTheVoicesDuck_ComesBackToItsLowBed_NotToTheSwell()
    {
        yield return WaitForRun();
        yield return RunUntil(Cue("cant_stop") + 3f);
        float light = LoopVolume("RainLight"), heavy = LoopVolume("RainHeavy");
        Assert.Greater(light, 0f, "test: the rain bed plays");
        // The swell's level is 0.8 of the bed, the level it falls back to 0.15.
        Assert.Less(heavy, 0.3f * BedLevel(), "the heavy rain stays low under the sway");
    }

    float LoopVolume(string name)
    {
        foreach (var source in filmAudio.GetComponentsInChildren<AudioSource>(true))
            if (source.name == name) return source.volume;
        Assert.Fail($"no loop {name}");
        return 0f;
    }

    float BedLevel()
    {
        var f = typeof(FilmAudio).GetField("bedLevel", BindingFlags.NonPublic | BindingFlags.Instance);
        return (float)f.GetValue(filmAudio);
    }
}
