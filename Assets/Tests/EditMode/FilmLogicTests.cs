// Edit mode checks of the film's pure logic against DESIGN 11-14: the cue table, the timeline clock, the fall drop,
// the vertigo ramp, the plank's motion amplitudes, the lightning envelope, the feet's steps, and the section 14
// additions (eyes-opening fade, distant flash in the fog, voices fog, trembling legs, rumble, heartbeat, bedroom light).
// No scene and no frames: every component is stepped by hand.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class FilmLogicTests
{
    const float Dt = 1f / 72f;
    PrototypeSettings settings;
    readonly List<Object> created = new List<Object>();

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        settings.vertigoVariant = VertigoVariant.Stretch;   // the distortion path (the default is DarkFog)
        settings.interaction = InteractionModel.FixedFilm;  // these tests describe the fixed film (the default is VoiceWaits)
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) Object.DestroyImmediate(o);
        created.Clear();
        Shader.SetGlobalFloat(VertigoEffect.ScaleId, 1f);
        Shader.SetGlobalFloat(SceneEffects.FlashId, 0f);
        ResetVertigoGlobals();
    }

    T Make<T>() where T : Component
    {
        var go = new GameObject(typeof(T).Name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    // ---- Cue table and timeline (DESIGN 11, 13.4) ----

    [Test]
    public void CueTable_IsInTimeOrder_FromIntroToEnd()
    {
        var cues = CueTable.Defaults;
        Assert.AreEqual("intro", cues[0].name);
        Assert.AreEqual(0f, cues[0].time);
        Assert.AreEqual("end", cues[cues.Length - 1].name);
        for (int i = 1; i < cues.Length; i++)
        {
            Assert.GreaterOrEqual(cues[i].time, cues[i - 1].time, $"{cues[i].name} after {cues[i - 1].name}");
        }
        var table = CueTable.CreateDefault();
        created.Add(table);
        foreach (var name in new[] { "harness", "plank", "step_on", "nobody", "slippery", "one_more", "sway", "jolt", "kick", "cut", "black", "wake", "end" })
        {
            Assert.IsFalse(float.IsNaN(table.TimeOf(name)), $"cue {name} the director reacts to");
        }
    }

    [Test]
    public void KickAndCut_KeepTheirOffsetsFromJolt()
    {
        var table = CueTable.CreateDefault();
        created.Add(table);
        float jolt = table.TimeOf("jolt");
        Assert.AreEqual(1.8f, table.TimeOf("kick") - jolt, 1e-3f, "kick = jolt + 1.8 s (audit 2026-12-09: 108.4)");
        Assert.AreEqual(2.7f, table.TimeOf("cut") - jolt, 1e-3f, "cut = jolt + 2.7 s (audit 2026-12-09: 109.3)");
        Assert.AreEqual(table.TimeOf("cut"), table.TimeOf("black"), 1e-3f, "black starts at the cut");
    }

    CueTimeline MakeTimeline(List<string> fired, List<float> firedAt)
    {
        var timeline = Make<CueTimeline>();
        var table = CueTable.CreateDefault();
        created.Add(table);
        timeline.Table = table;
        timeline.CueFired += cue => { fired.Add(cue); firedAt.Add(timeline.Time); };
        return timeline;
    }

    [Test]
    public void Timeline_FiresEveryCueOnce_InOrder_AtItsTime()
    {
        var fired = new List<string>();
        var at = new List<float>();
        var timeline = MakeTimeline(fired, at);
        timeline.Play();
        for (float t = 0f; t < 130f; t += Dt) timeline.AdvanceTo(t);

        Assert.AreEqual(CueTable.Defaults.Length, fired.Count, "every cue once");
        for (int i = 0; i < fired.Count; i++)
        {
            Assert.AreEqual(CueTable.Defaults[i].name, fired[i]);
            Assert.AreEqual(CueTable.Defaults[i].time, at[i], 1e-4f, $"{fired[i]} fires at its own time, never late");
        }
    }

    [Test]
    public void Timeline_NeverWaits_OneBigStepFiresEverything()
    {
        var fired = new List<string>();
        var timeline = MakeTimeline(fired, new List<float>());
        timeline.Play();
        timeline.AdvanceTo(200f);
        Assert.AreEqual(CueTable.Defaults.Length, fired.Count);
        Assert.AreEqual(200f, timeline.Time, 1e-4f);
    }

    [Test]
    public void Timeline_NeverGoesBackwards()
    {
        var timeline = MakeTimeline(new List<string>(), new List<float>());
        timeline.Play();
        timeline.AdvanceTo(50f);
        timeline.AdvanceTo(20f);
        Assert.AreEqual(50f, timeline.Time, 1e-4f);
    }

    [Test]
    public void Timeline_DelayedActions_RunOnTheSameClock_BetweenTheCues()
    {
        var fired = new List<string>();
        var at = new List<float>();
        var timeline = MakeTimeline(fired, at);
        timeline.CueFired += cue =>
        {
            if (cue == "step_on") timeline.Schedule(settings.glide1Delay, () => { fired.Add("glide1"); at.Add(timeline.Time); });
            if (cue == "nobody") timeline.Schedule(settings.pedestrianDelay, () => { fired.Add("pedestrian"); at.Add(timeline.Time); });
        };
        timeline.Play();
        for (float t = 0f; t < 130f; t += 0.5f) timeline.AdvanceTo(t);

        int glide = fired.IndexOf("glide1");
        Assert.AreEqual(fired.IndexOf("step_on") + 1, glide, "glide 1 right after step_on");
        Assert.AreEqual(50.8f + 1.5f, at[glide], 1e-4f);
        int pedestrian = fired.IndexOf("pedestrian");
        Assert.AreEqual(56.6f + 12f, at[pedestrian], 1e-4f);
        Assert.Less(pedestrian, fired.IndexOf("slippery"), "the pedestrian comes before slippery");
    }

    [Test]
    public void Timeline_Stop_DropsPendingActions()
    {
        var timeline = MakeTimeline(new List<string>(), new List<float>());
        bool ran = false;
        timeline.Play();
        timeline.Schedule(5f, () => ran = true);
        timeline.Stop();
        timeline.Play();
        timeline.AdvanceTo(10f);
        Assert.IsFalse(ran);
    }

    // ---- Gates: the voice waits (docs/INTERACTION_PLAN.md, build contract slice 1) ----

    [Test]
    public void Timeline_Gate_Closed_StopsTheClockAtItsTime_AfterEverythingDueThere()
    {
        var fired = new List<string>();
        var timeline = MakeTimeline(fired, new List<float>());
        bool open = false, ranAtGate = false, ranAfter = false;
        timeline.Play();
        timeline.AddGate(13.9f, () => open);          // on the `factory` cue's own time
        timeline.At(13.9f, () => ranAtGate = true);
        timeline.At(14f, () => ranAfter = true);
        timeline.AdvanceTo(200f);

        Assert.IsTrue(timeline.Holding);
        Assert.AreEqual(13.9f, timeline.Time, 1e-5f, "the clock stops exactly at the gate");
        Assert.AreEqual("factory", fired[fired.Count - 1], "the cue at the gate's time fired first");
        Assert.IsTrue(ranAtGate, "and the delayed action due there");
        Assert.IsFalse(ranAfter);

        for (int i = 0; i < 10; i++) timeline.Tick(Dt);
        Assert.AreEqual(13.9f, timeline.Time, 1e-5f, "the clock stands still in a hold");
        Assert.AreEqual(10 * Dt, timeline.HeldFor, 1e-4f);
        Assert.AreEqual(10 * Dt, timeline.TotalHeld, 1e-4f);
        timeline.AdvanceTo(200f);
        Assert.AreEqual(13.9f, timeline.Time, 1e-5f, "AdvanceTo obeys the gate too");

        open = true;
        timeline.Tick(Dt);
        Assert.IsFalse(timeline.Holding);
        Assert.AreEqual(0f, timeline.HeldFor);
        Assert.AreEqual(13.9f + Dt, timeline.Time, 1e-4f, "on from the gate's time");
        Assert.AreEqual(10 * Dt, timeline.TotalHeld, 1e-4f, "the frame that opens it adds nothing");
        timeline.AdvanceTo(200f);
        Assert.IsTrue(ranAfter);
        Assert.AreEqual(CueTable.Defaults.Length, fired.Count, "nothing skipped, nothing twice");
    }

    [Test]
    public void Timeline_Gate_Open_CostsNothing()
    {
        var fired = new List<string>();
        var timeline = MakeTimeline(fired, new List<float>());
        timeline.Play();
        timeline.AddGate(30f, () => true);
        timeline.AddGate(20f, () => true);
        timeline.AdvanceTo(200f);
        Assert.IsFalse(timeline.Holding);
        Assert.AreEqual(0f, timeline.TotalHeld);
        Assert.AreEqual(200f, timeline.Time, 1e-4f);
        Assert.AreEqual(CueTable.Defaults.Length, fired.Count);
    }

    [Test]
    public void Timeline_Gate_PauseStopsTheHoldTimer_AndPlayAndStopClearGates()
    {
        var timeline = MakeTimeline(new List<string>(), new List<float>());
        timeline.Play();
        timeline.AddGate(10f, () => false);
        timeline.AdvanceTo(50f);
        timeline.Tick(1f);
        Assert.AreEqual(1f, timeline.HeldFor, 1e-5f);

        timeline.Pause();
        timeline.Tick(5f);
        Assert.AreEqual(1f, timeline.HeldFor, 1e-5f, "a pause is not waiting time");
        timeline.Resume();
        Assert.IsTrue(timeline.Holding, "resuming from a pause does not end the hold");
        timeline.Tick(1f);
        Assert.AreEqual(2f, timeline.HeldFor, 1e-5f);
        Assert.AreEqual(10f, timeline.Time, 1e-5f);

        timeline.Stop();
        Assert.IsFalse(timeline.Holding);
        Assert.AreEqual(0f, timeline.TotalHeld);
        timeline.Play();
        timeline.AdvanceTo(50f);
        Assert.AreEqual(50f, timeline.Time, 1e-4f, "the gate went with the run");
        Assert.AreEqual(0f, timeline.TotalHeld);
    }

    // ---- Fall (DESIGN 13.4) ----

    [Test]
    public void FallA_IsFreeFall_AndTheStreetNeverArrives()
    {
        var table = CueTable.CreateDefault();
        created.Add(table);
        float t = table.TimeOf("cut") - table.TimeOf("kick");
        float drop = FilmDirector.DropAt(settings, FallVariant.A, t);
        Assert.AreEqual(0.5f * 9.8f * 0.9f * 0.9f, drop, 1e-3f, "drop = 1/2 g t^2, about 4 m at the cut");
        Assert.AreEqual(0f, FilmDirector.DropAt(settings, FallVariant.A, 0f), "no drop before the kick");
        // No ease-in: already 4.9 cm after 0.1 s.
        Assert.AreEqual(0.049f, FilmDirector.DropAt(settings, FallVariant.A, 0.1f), 1e-3f);
        // Tall trainee and short one: the eye stays at least 3 m above the street at the cut.
        foreach (float eye in new[] { 1.4f, 1.65f, 1.95f })
        {
            Assert.GreaterOrEqual(settings.slabHeight + eye - drop, 3f, $"eye {eye} m");
        }
    }

    [Test]
    public void FallB_HasNoDrop_FallC_SinksSixtyCentimetres()
    {
        Assert.AreEqual(0f, FilmDirector.DropAt(settings, FallVariant.B, 0.5f));
        Assert.AreEqual(0.3f, FilmDirector.DropAt(settings, FallVariant.C, settings.variantCSinkTime / 2f), 1e-3f);
        Assert.AreEqual(0.6f, FilmDirector.DropAt(settings, FallVariant.C, settings.variantCSinkTime), 1e-4f);
        Assert.AreEqual(0.6f, FilmDirector.DropAt(settings, FallVariant.C, 10f), 1e-4f, "stops at 0.6 m");
    }

    // ---- Vertigo (DESIGN 12.6) ----

    VertigoEffect MakeVertigo()
    {
        var v = Make<VertigoEffect>();
        v.Settings = settings;
        v.ResetEffect();
        return v;
    }

    static void Run(VertigoEffect v, float seconds, float pitch, bool onPlank)
    {
        for (float t = 0f; t < seconds - 1e-4f; t += Dt) v.Step(Dt, pitch, onPlank);
    }

    [Test]
    public void Vertigo_RampsTo1point6_In2point5s_WhenLookingDownOnThePlank()
    {
        var v = MakeVertigo();
        Run(v, 1.25f, 60f, true);
        Assert.AreEqual(1.3f, v.Scale, 0.01f, "half way after half the ramp");
        Run(v, 1.25f, 60f, true);
        Assert.AreEqual(1.6f, v.Scale, 0.01f);
        Run(v, 2f, 60f, true);
        Assert.AreEqual(1.6f, v.Scale, 1e-4f, "stays at the peak");
        Assert.AreEqual(1.6f, Shader.GetGlobalFloat(VertigoEffect.ScaleId), 1e-4f, "drives the site shader");
    }

    [Test]
    public void Vertigo_Holds_Between30And45Degrees_Releases_Above30_In4s()
    {
        var v = MakeVertigo();
        Run(v, 2.5f, 60f, true);
        Run(v, 1f, 38f, true);
        Assert.AreEqual(1.6f, v.Scale, 0.01f, "38 degrees: still engaged (hysteresis)");
        Run(v, 2f, 20f, true);
        Assert.AreEqual(1.3f, v.Scale, 0.01f, "half way back after 2 s");
        Run(v, 2f, 20f, true);
        Assert.AreEqual(1f, v.Scale, 0.01f);
    }

    [Test]
    public void Vertigo_NeedsThePlank_And40DegreesIsNotEnough()
    {
        var v = MakeVertigo();
        Run(v, 3f, 70f, false);
        Assert.AreEqual(1f, v.Scale, 1e-4f, "on the slab: no stretch");
        Run(v, 3f, 40f, true);
        Assert.AreEqual(1f, v.Scale, 1e-4f, "40 degrees down: below the threshold");
    }

    [Test]
    public void Vertigo_FreezesAtKick_AndStrengthZeroTurnsItOff()
    {
        var v = MakeVertigo();
        Run(v, 1f, 60f, true);
        float frozen = v.Scale;
        v.Freeze();
        Run(v, 3f, 0f, true);
        Assert.AreEqual(frozen, v.Scale, 1e-5f, "frozen value kept");

        settings.vertigoStrength = 0f;
        var off = MakeVertigo();
        Run(off, 4f, 80f, true);
        Assert.AreEqual(1f, off.Scale, 1e-5f);

        settings.vertigoStrength = 0.5f;
        var half = MakeVertigo();
        Run(half, 4f, 80f, true);
        Assert.AreEqual(1.3f, half.Scale, 1e-3f);
    }

    // ---- Vertigo variants (package 8) ----

    VertigoEffect MakeVariant(VertigoVariant variant)
    {
        settings.vertigoVariant = variant;
        Shader.SetGlobalVector(VertigoEffect.AreaId, new Vector4(0f, settings.gapWidth / 2f, settings.vertigoAreaInner, settings.vertigoAreaOuter));
        var v = MakeVertigo();
        for (float t = 0f; t < 2.5f - 1e-4f; t += Dt) v.Step(Dt, 60f, true, new Vector3(0f, 1.73f, 3f));
        return v;
    }

    static void ResetVertigoGlobals()
    {
        foreach (var id in new[] { VertigoEffect.DropId, VertigoEffect.WidenId }) Shader.SetGlobalFloat(id, 0f);
        Shader.SetGlobalVector(VertigoEffect.EyeId, Vector4.zero);
        Shader.SetGlobalFloat(VertigoEffect.ScaleId, 1f);
    }

    [Test]
    public void VertigoDrop_MovesTheStreetDown5m_Rigidly_AndLeavesTheTopSlabAlone()
    {
        var v = MakeVariant(VertigoVariant.Drop);
        Assert.AreEqual(1f, v.Progress, 1e-3f);
        Assert.AreEqual(1f, v.Scale, 1e-5f, "no stretch");
        var street = new Vector3(1f, -9f, 3f);
        var car = new Vector3(1f, -7.5f, 3f);
        Assert.AreEqual(-14f, VertigoEffect.Deform(street).y, 1e-3f, "9 m reads as 14 m");
        Assert.AreEqual(1.5f, VertigoEffect.Deform(car).y - VertigoEffect.Deform(street).y, 1e-3f, "rigid: heights kept");
        Assert.AreEqual(street.x, VertigoEffect.Deform(street).x, 1e-4f, "straight down");
        Assert.AreEqual(-0.25f, VertigoEffect.Deform(new Vector3(0f, -0.25f, 0f)).y, 1e-5f, "the top slab's underside stays");
        Assert.AreEqual(Vector3.one, VertigoEffect.Deform(Vector3.one), "above the slab plane: untouched");
    }

    [Test]
    public void VertigoDolly_DropsTheStreet_ButKeepsItsAngularSize()
    {
        MakeVariant(VertigoVariant.DollyZoom);
        var eye = new Vector3(0f, 1.73f, 3f);
        foreach (var p in new[] { new Vector3(3f, -9f, 3f), new Vector3(-2f, -9f, 6f), new Vector3(0f, -9f, 0.5f) })
        {
            var q = VertigoEffect.Deform(p);
            Assert.Less(q.y, -13.5f, $"{p}: the street went down");
            Assert.Greater(Vector3.Angle(p - eye, q - eye), -1f);
            Assert.Less(Vector3.Angle(p - eye, q - eye), 1.5f, $"{p}: seen in almost the same direction");
        }
        // A wall's vertical edge stays straight: three points on it stay on one line.
        Vector3 a = VertigoEffect.Deform(new Vector3(4f, -1f, 0f)), b = VertigoEffect.Deform(new Vector3(4f, -5f, 0f)), c = VertigoEffect.Deform(new Vector3(4f, -9f, 0f));
        Assert.Less(Vector3.Cross(b - a, c - a).magnitude / ((c - a).magnitude * (c - a).magnitude), 1e-3f, "no bending");
    }

    [Test]
    public void VertigoNone_DoesNothing()
    {
        var v = MakeVariant(VertigoVariant.None);
        Assert.AreEqual(1f, v.Progress, 1e-3f, "still tracks the gaze");
        var p = new Vector3(2f, -9f, 3f);
        Assert.AreEqual(p, VertigoEffect.Deform(p));
    }

    [Test]
    public void VertigoCycle_SkipsTheRemovedBlurSway()
    {
        var seen = new List<VertigoVariant>();
        var v = VertigoVariant.Stretch;
        for (int i = 0; i < 5; i++) { seen.Add(v); v = PrototypeSettings.NextVertigo(v); }
        CollectionAssert.AreEqual(new[] { VertigoVariant.Stretch, VertigoVariant.Drop, VertigoVariant.DollyZoom, VertigoVariant.None, VertigoVariant.DarkFog }, seen);
        Assert.AreEqual(VertigoVariant.Stretch, v, "wraps round");
        Assert.AreEqual(4, (int)VertigoVariant.None, "saved value unchanged");
    }

    [Test]
    public void Feet_StandOnThePlankTop_NotInsideIt_AndDropWithTheFall()
    {
        var plank = new GameObject("Plank").transform;
        try
        {
            plank.position = new Vector3(0f, 0.04f, 3f);   // 8 cm thick, lying on the slab (y = 0)
            var bounds = new Bounds(Vector3.zero, new Vector3(0.4f, 0.08f, 7.2f));
            Assert.AreEqual(0.08f, FeetStandIn.SurfaceY(plank, bounds, new Vector3(0f, 1f, 3f), 0f), 1e-4f, "on the plank");
            Assert.AreEqual(0f, FeetStandIn.SurfaceY(plank, bounds, new Vector3(0f, 1f, -1f), 0f), 1e-4f, "on the slab behind it");
            Assert.AreEqual(0.08f, FeetStandIn.SurfaceY(plank, bounds, new Vector3(0.3f, 1f, 3f), 0f), 1e-4f, "a lean: one boot still on it");
            Assert.AreEqual(0f, FeetStandIn.SurfaceY(plank, bounds, new Vector3(0.5f, 1f, 3f), 0f), 1e-4f, "beside it");
            Assert.AreEqual(-2f, FeetStandIn.SurfaceY(plank, bounds, new Vector3(0f, 1f, 3f), -2f), 1e-4f, "falling: the boots go with the rig");
            plank.rotation = Quaternion.Euler(0f, 0f, 6f);  // the kick's rock: the top under a point off-centre tilts
            Assert.Greater(FeetStandIn.SurfaceY(plank, bounds, new Vector3(0.1f, 0.1f, 3f), 0f), 0.08f, "follows the rock");
            Assert.AreEqual(0f, FeetStandIn.SurfaceY(null, bounds, Vector3.zero, 0f), 1e-4f, "no plank");
        }
        finally { Object.DestroyImmediate(plank.gameObject); }
    }

    [Test]
    public void MasterLimiter_RaisesQuietAudio_AndHoldsPeaksUnderTheCeiling()
    {
        var go = new GameObject("Listener");
        try
        {
            var limiter = go.AddComponent<MasterLimiter>();
            limiter.GainDb = 6f;
            var quiet = new float[512];
            for (int i = 0; i < quiet.Length; i++) quiet[i] = 0.1f * Mathf.Sin(i * 0.1f);
            limiter.Process(quiet, 2);
            Assert.AreEqual(0.1f * Mathf.Sin(10 * 0.1f) * 1.995f, quiet[10], 1e-3f, "+6 dB on quiet audio");
            var loud = new float[512];
            for (int i = 0; i < loud.Length; i++) loud[i] = 0.9f * Mathf.Sin(i * 0.1f);
            limiter.Process(loud, 2);
            float ceiling = Mathf.Pow(10f, -1f / 20f);
            foreach (var v in loud) Assert.LessOrEqual(Mathf.Abs(v), ceiling + 1e-4f, "under -1 dBFS");
            Assert.Less(limiter.ReadMinGain(), 1f, "it limited");
        }
        finally { Object.DestroyImmediate(go); }
    }

    // ---- Plank (DESIGN 13.3, 13.4) ----

    PlankMotion MakePlank()
    {
        var p = Make<PlankMotion>();
        p.Settings = settings;
        p.ResetPlank();
        return p;
    }

    static (float side, float down, float rock) Peak(PlankMotion p, float seconds)
    {
        float side = 0f, down = 0f, rock = 0f;
        for (float t = 0f; t < seconds; t += Dt)
        {
            p.Step(Dt);
            side = Mathf.Max(side, Mathf.Abs(p.Side));
            down = Mathf.Max(down, p.Down);
            rock = Mathf.Max(rock, Mathf.Abs(p.Rock));
        }
        return (side, down, rock);
    }

    [Test]
    public void Plank_Dips_1point5_Then_3Centimetres_AndMovesOnlyItself()
    {
        var p = MakePlank();
        Vector3 rest = p.transform.position;
        p.Dip(settings.stepOnDip);
        Peak(p, 1f);
        Assert.AreEqual(0.015f, p.Down, 1e-4f);
        Assert.AreEqual(rest.y, p.transform.position.y, 1e-4f, "it bends; the transform stays at rest");
        p.Dip(settings.oneMoreDip);
        Peak(p, 1f);
        Assert.AreEqual(0.03f, p.Down, 1e-4f);
    }

    [Test]
    public void Plank_Bends_UnderTheTrainee_ItsEndsStayOnTheSlabs()
    {
        float half = settings.gapWidth / 2f;
        Assert.AreEqual(1f, PlankMotion.BendWeight(0.5f, 0.5f, half), 1e-5f, "full under the load");
        Assert.AreEqual(0f, PlankMotion.BendWeight(-half, 0.5f, half), 1e-5f, "nothing at the near slab edge");
        Assert.AreEqual(0f, PlankMotion.BendWeight(half, 0.5f, half), 1e-5f, "nothing at the far slab edge");
        Assert.AreEqual(0f, PlankMotion.BendWeight(half + 0.3f, 0.5f, half), 1e-5f, "nothing on the slab");
        float near = PlankMotion.BendWeight(-half + 0.1f, -half - 1f, half);
        Assert.Greater(near, 0f, "a load on the slab still bends the span a little near it");
        Assert.LessOrEqual(near, 1f);

        var p = MakePlank();
        var load = new GameObject("Head").transform;
        created.Add(load.gameObject);
        load.position = p.transform.position + Vector3.up * 1.6f;
        p.Load = load;
        float restTop = p.TopAt(p.transform.position);
        p.Dip(0.03f);
        Peak(p, 1f);
        Assert.AreEqual(restTop - 0.03f, p.TopAt(p.transform.position), 1e-4f, "the top dips under the trainee");
        var onSlab = p.transform.position + p.transform.forward * (half + 0.2f);
        Assert.AreEqual(restTop, p.TopAt(onSlab), 1e-4f, "the end on the slab stays");
    }

    [Test]
    public void Plank_GustDrift_1Centimetre_AndReturns()
    {
        var p = MakePlank();
        p.Drift();
        var peak = Peak(p, 1f);
        Assert.AreEqual(0.01f, peak.side, 5e-4f);
        Assert.AreEqual(0f, p.Side, 1e-4f, "back after 0.6 s");
    }

    [Test]
    public void Plank_Slip_3CentimetresIn0point12s_ThenSettles()
    {
        var p = MakePlank();
        p.Slip();
        var fast = Peak(p, 0.125f);
        Assert.AreEqual(0.03f, fast.side, 1e-3f, "full jump within 0.12 s");
        Peak(p, 0.6f);
        Assert.AreEqual(settings.slipResidual, p.Side, 1e-4f, "settled");
    }

    [Test]
    public void Plank_Sway_GrowsFrom1To5cm_RockUpTo4Degrees()
    {
        var p = MakePlank();
        p.StartSway(2.7f);
        var early = Peak(p, 0.9f);
        Assert.LessOrEqual(early.side, 0.03f, "small at first");
        var late = Peak(p, 1.8f);
        Assert.LessOrEqual(late.side, settings.swaySideTo + 1e-4f);
        Assert.Greater(late.side, 0.035f, "near 5 cm by the jolt");
        Assert.LessOrEqual(late.rock, settings.rockTo + 1e-3f);
        Assert.Greater(late.rock, 2.5f);
    }

    [Test]
    public void Plank_Jolt_8cmSideways_4cmDown_In0point1s()
    {
        var p = MakePlank();
        p.Jolt();
        Peak(p, 0.1f + Dt);
        Assert.AreEqual(0.08f, p.Side, 1e-4f);
        Assert.AreEqual(0.04f, p.Down, 1e-4f);
    }

    [Test]
    public void Plank_Kick_SnapsSideways_ButNeverFalls_ResetBringsItBack()
    {
        var p = MakePlank();
        Vector3 rest = p.transform.position;
        p.Kick();
        Peak(p, 0.1f + Dt);
        Assert.AreEqual(settings.kickSide, p.Side, 1e-4f, "snapped sideways in 0.1 s");
        Assert.AreEqual(settings.kickRock, p.Rock, 1e-3f);
        Peak(p, 5f);
        Assert.IsTrue(p.gameObject.activeSelf, "the plank stays (user decision 2026-12-07)");
        Assert.AreEqual(rest.y, p.transform.position.y, 1e-4f, "it does not fall");
        Assert.AreEqual(settings.kickSide, p.Side, 1e-4f, "and holds");
        p.ResetPlank();
        Assert.AreEqual(rest, p.transform.position);
    }

    [Test]
    public void Plank_VariantC_Tips25Degrees_In1point5s()
    {
        var p = MakePlank();
        p.Tip();
        Peak(p, 1.6f);
        Assert.AreEqual(25f, p.Rock, 0.01f);
    }

    // ---- Lightning, feet ----

    [Test]
    public void Lightning_SingleAndDoubleFlash()
    {
        Assert.AreEqual(1f, SceneEffects.FlashAt(0.04f, false, 0.25f), 1e-4f, "peak after 40 ms");
        Assert.Less(SceneEffects.FlashAt(0.6f, false, 0.25f), 0.02f, "gone after 0.6 s");
        float between = SceneEffects.FlashAt(0.2f, true, 0.25f);
        float second = SceneEffects.FlashAt(0.29f, true, 0.25f);
        Assert.Greater(second, between * 2f, "the double flash lights up again");
    }

    [Test]
    public void Fall_SlipsOffThePlanksSide_BeforeTheEyesReachItsTop()
    {
        Assert.AreEqual(0f, RigPlacement.FallSlip(0f), 1e-5f);
        // The eyes stand 1.65 m over the plank top; the head must be clear of the 0.2 m half width plus itself.
        Assert.Greater(RigPlacement.FallSlip(1.2f), 0.45f, "clear of the plank before the eyes pass its top");
        Assert.Greater(RigPlacement.FallSlip(0.6f), RigPlacement.FallSlip(0.3f), "slips further as it drops");
    }

    [Test]
    public void Feet_BodyFacing_SteadyWhenLookingStraightDown()
    {
        // Looking straight down the top of the head points forward: the body faces forward, not backward.
        var down = Quaternion.Euler(89.9f, 0f, 0f);
        Vector3 f = FeetStandIn.HeadYawForward(down * Vector3.forward, down * Vector3.up);
        Assert.Greater(f.z, 0.99f);
        var up = Quaternion.Euler(-89.9f, 0f, 0f);
        Assert.Greater(FeetStandIn.HeadYawForward(up * Vector3.forward, up * Vector3.up).z, 0.99f);
        // A head trembling about straight down (user, 2026-12-11: the body swung round by 90 degrees) turns the
        // heading no further than the head itself turns.
        foreach (float pitch in new[] { 88f, 90f, 92f })
        foreach (float roll in new[] { -2f, 2f })
        {
            var q = Quaternion.Euler(pitch, 0f, roll);
            Assert.Less(Vector3.Angle(Vector3.forward, FeetStandIn.HeadYawForward(q * Vector3.forward, q * Vector3.up)), 3f);
        }
    }

    [Test]
    public void Feet_StepInTurns_WhileCarried_AndStandStillOtherwise()
    {
        var feet = Make<FeetStandIn>();
        var left = new GameObject("BootLeft").transform;
        var right = new GameObject("BootRight").transform;
        left.SetParent(feet.transform, false);
        right.SetParent(feet.transform, false);
        left.localPosition = new Vector3(-0.11f, 0.06f, 0.02f);
        right.localPosition = new Vector3(0.11f, 0.06f, 0.02f);

        float maxApart = 0f, maxLift = 0f;
        int bothUp = 0;
        for (float t = 0f; t < 2f; t += Dt)
        {
            feet.StepFeet(settings.glideSpeed, Dt);
            if (left.localPosition.y > 0.061f && right.localPosition.y > 0.061f) bothUp++;
            maxApart = Mathf.Max(maxApart, Mathf.Abs(left.localPosition.z - right.localPosition.z));
            maxLift = Mathf.Max(maxLift, Mathf.Max(left.localPosition.y, right.localPosition.y) - 0.06f);
        }
        Assert.Greater(maxApart, 0.2f, "one boot ahead of the other");
        Assert.Greater(maxLift, 0.04f, "the stepping foot lifts");
        Assert.AreEqual(0, bothUp, "one boot at a time: the other stays planted");
        for (float t = 0f; t < 3f; t += Dt) feet.StepFeet(0f, Dt);
        Assert.AreEqual(0.02f, left.localPosition.z, 0.031f, "stopped: both boots back under the body");
        Assert.AreEqual(0.02f, right.localPosition.z, 0.031f);
        Assert.AreEqual(0.06f, left.localPosition.y, 1e-4f, "both down");
        Assert.AreEqual(0.06f, right.localPosition.y, 1e-4f);
        Assert.AreEqual(-1, feet.SteppingFoot);
    }

    [Test]
    public void Traffic_StopsForAPersonInItsPath_NotForOneBesideOrBehind()
    {
        var car = new GameObject("Car").transform;
        created.Add(car.gameObject);
        var person = Make<TrafficYield>();
        void At(float x, float z) => person.transform.position = new Vector3(x, 0f, z);
        At(0f, 30f);
        Assert.AreEqual(1f, StreetTraffic.YieldFactor(car), 1e-4f, "far ahead: full speed");
        At(0f, 8f);
        Assert.AreEqual(0.5f, StreetTraffic.YieldFactor(car), 1e-3f, "slowing");
        At(0.5f, 3f);
        Assert.AreEqual(0f, StreetTraffic.YieldFactor(car), 1e-4f, "stands in front of the person");
        At(0f, -0.5f);
        Assert.AreEqual(0f, StreetTraffic.YieldFactor(car), 1e-4f, "never rolls on through someone at the bonnet");
        At(3f, 3f);
        Assert.AreEqual(1f, StreetTraffic.YieldFactor(car), 1e-4f, "on the sidewalk beside the car");
        At(0f, -5f);
        Assert.AreEqual(1f, StreetTraffic.YieldFactor(car), 1e-4f, "behind");
    }

    [Test]
    public void Legs_RunFromEachBootToTheHips_AndFollowTheStep()
    {
        var feet = Make<FeetStandIn>();
        Transform Part(string name, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(feet.transform, false);
            t.localPosition = at;
            return t;
        }
        var left = Part("BootLeft", new Vector3(-0.11f, 0f, 0.02f));
        Part("BootRight", new Vector3(0.11f, 0f, 0.02f));
        var legLeft = Part("LegLeft", Vector3.zero);
        Part("LegRight", Vector3.zero);
        var hips = Part("Hips", Vector3.zero);
        var torso = Part("Torso", Vector3.zero);

        feet.PoseLegs(1.7f);
        float hipY = FeetStandIn.HipHeight(1.7f);
        Assert.AreEqual(0.935f, hipY, 1e-3f, "hips at 55 % of the eye height");
        Assert.AreEqual(hipY, hips.localPosition.y, 1e-4f);
        Assert.AreEqual(hipY, torso.localPosition.y, 1e-4f, "the torso stands on the hips");
        float torsoTop = hipY + FeetStandIn.TorsoTop * torso.localScale.y;
        Assert.AreEqual(1.7f - FeetStandIn.TorsoClearance, torsoTop, 1e-3f, "its top stays under the eyes");
        Vector3 top = legLeft.localPosition + legLeft.localRotation * Vector3.up * legLeft.localScale.y;
        Assert.AreEqual(hipY, top.y, 1e-3f, "the leg reaches the hip joint");
        Assert.AreEqual(-0.10f, top.x, 1e-3f);
        Assert.AreEqual(left.localPosition.x, legLeft.localPosition.x, 1e-4f, "the leg starts at its boot");

        // A step forward: the leg's bottom moves with the boot, its top stays at the hip.
        left.localPosition += new Vector3(0f, 0.05f, 0.2f);
        feet.PoseLegs(1.7f);
        Assert.AreEqual(left.localPosition.z - 0.09f, legLeft.localPosition.z, 1e-4f);
        top = legLeft.localPosition + legLeft.localRotation * Vector3.up * legLeft.localScale.y;
        Assert.AreEqual(hipY, top.y, 1e-3f);
        Assert.AreEqual(0.495f, FeetStandIn.HipHeight(0.9f), 1e-4f, "the hips go down with a crouch");
        Assert.AreEqual(0.35f, FeetStandIn.HipHeight(0.4f), 1e-4f, "never below 0.35 m");
    }
    // ---- Body under real head motion and the fall past the plank (headset-free review 2026-12-13) ----

    static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
                                        System.Reflection.BindingFlags.Public).SetValue(target, value);

    /// <summary>A stand-in body with boots, legs, hips and torso, a rig and a head in it, and the scene's plank.</summary>
    FeetStandIn MakeBody(out Transform rig, out Transform head, out PlankMotion plank)
    {
        var rigObject = new GameObject("Rig");
        created.Add(rigObject);
        rig = rigObject.transform;
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.transform.position = new Vector3(0f, 0.04f, 3f);      // as built: 0.6 m onto each slab
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;
        plank.Load = head;
        plank.ResetPlank();
        var feet = Make<FeetStandIn>();
        foreach (var (name, at) in new[] { ("BootLeft", new Vector3(-0.11f, 0f, 0.02f)), ("BootRight", new Vector3(0.11f, 0f, 0.02f)),
                                           ("LegLeft", Vector3.zero), ("LegRight", Vector3.zero), ("Hips", Vector3.zero), ("Torso", Vector3.zero) })
        {
            var part = new GameObject(name).transform;
            part.SetParent(feet.transform, false);
            part.localPosition = at;
        }
        SetField(feet, "head", head);
        SetField(feet, "rig", rig);
        SetField(feet, "plank", plank.transform);
        return feet;
    }

    /// <summary>Puts the eyes where a head turning about its neck pivot has them (pivot world position, head rotation).</summary>
    static void PoseHead(Transform head, Vector3 neck, Quaternion rotation) =>
        head.SetPositionAndRotation(neck + rotation * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), rotation);

    [Test]
    public void Feet_Heading_HasNoJump_WhenATiltedHeadLooksUpAndDown()
    {
        foreach (float roll in new[] { -20f, -15f, 15f, 20f })
        {
            Vector3 last = Vector3.zero;
            for (float pitch = -60f; pitch <= 120f; pitch += 0.5f)
            {
                var q = Quaternion.Euler(pitch, 30f, roll);
                Vector3 f = FeetStandIn.HeadYawForward(q * Vector3.forward, q * Vector3.up);
                Assert.AreEqual(0f, f.y, 1e-5f);
                if (last != Vector3.zero) Assert.Less(Vector3.Angle(last, f), 2f, $"roll {roll}, pitch {pitch}");
                last = f;
            }
        }
    }

    [Test]
    public void Feet_BodyTurnsBackToTheSceneAxis_AfterAGlanceAside()
    {
        var feet = Make<FeetStandIn>();
        feet.BodyForward(Vector3.forward, Dt);
        // A glance over the shoulder drags the body, but never further than the head turn allows.
        for (float yaw = 0f; yaw <= 90f; yaw += 1f)
        {
            Vector3 look = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Assert.LessOrEqual(Vector3.Angle(feet.BodyForward(look, Dt), look), 50.5f);
        }
        // Looking ahead again: the body comes back to face along the plank within two seconds.
        Vector3 body = Vector3.zero;
        for (float t = 0f; t < 2f; t += Dt) body = feet.BodyForward(Vector3.forward, Dt);
        Assert.Less(Vector3.Angle(body, Vector3.forward), 1f, "boots along the plank again");
    }

    [Test]
    public void Feet_BodyFacesTheHead_AfterTheRigIsPlacedAnew()
    {
        var feet = MakeBody(out var rig, out var head, out _);
        // The trainee turned 120 degrees in the room while the film was idle: the body was dragged along.
        head.localPosition = new Vector3(0f, 1.65f, 3f);
        head.localRotation = Quaternion.Euler(0f, 120f, 0f);
        feet.Follow(Dt);
        // The film starts: the rig is turned so that the head faces along the plank (RigPlacement.PlaceHeadAtStart).
        rig.rotation = Quaternion.Euler(0f, -120f, 0f);
        head.position = new Vector3(0f, 1.65f, 3f);
        feet.Follow(Dt);
        Assert.Less(Vector3.Angle(feet.transform.forward, Vector3.forward), 5f, "boots along the plank, not 50 degrees across it");
    }

    [Test]
    public void Feet_BodyStaysPut_WhenTheHeadNodsAndTurns()
    {
        var feet = MakeBody(out _, out var head, out _);
        var hips = feet.transform.Find("Hips");
        Vector3 neck = new Vector3(0f, 1.575f, 3f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        Vector3 root = feet.transform.position;
        float hipY = hips.position.y;
        foreach (float pitch in new[] { 30f, 60f, 88f })
        foreach (float yaw in new[] { -45f, 0f, 45f })
        {
            PoseHead(head, neck, Quaternion.Euler(pitch, yaw, 0f));
            feet.Follow(Dt);
            Assert.Less(Vector3.Distance(root, feet.transform.position), 0.01f, $"root slid at pitch {pitch}, yaw {yaw}");
            Assert.Less(Mathf.Abs(hips.position.y - hipY), 0.02f, $"hips sank at pitch {pitch}");
        }
    }

    [Test]
    public void Feet_StandOnTheSlab_AtThePlanksEnd_AndBesideIt()
    {
        var feet = MakeBody(out _, out var head, out var plank);
        // The start spot is the plank's near end: the boots stand on the concrete, their toes at the plank.
        PoseHead(head, new Vector3(0f, 1.575f, -0.6f - FeetStandIn.NeckToEyeForward), Quaternion.identity);
        feet.Follow(Dt);
        Assert.Less(feet.LeftBoot.position.y, 0.02f, "not hovering at the plank's height");
        Assert.Less(feet.RightBoot.position.y, 0.02f);
        float before = feet.LeftBoot.position.y;
        head.position += Vector3.back * 0.04f;
        feet.Follow(Dt);
        Assert.Less(Mathf.Abs(feet.LeftBoot.position.y - before), 0.01f, "no pop on a small sway backwards");
        // On the plank the boots stand on its top; half a metre beside it they do not.
        PoseHead(head, new Vector3(0f, 1.655f, 3f), Quaternion.identity);
        feet.Follow(Dt);
        Assert.AreEqual(0.08f, feet.LeftBoot.position.y, 0.005f, "on the plank's top");
        var bounds = plank.RestBounds;
        Assert.AreEqual(0.5f, bounds.extents.x, 1e-4f, "the plank's own width (mesh units), not the widened culling box");
        PoseHead(head, new Vector3(0.46f, 1.655f, -0.3f), Quaternion.identity);
        feet.Follow(Dt);
        Assert.Less(feet.transform.position.y, 0.005f, "beside the plank on the slab");
    }

    [Test]
    public void Torso_StaysUnderTheEyes_WhenCrouching()
    {
        foreach (float eye in new[] { 1.7f, 1.2f, 1.0f, 0.85f })
        {
            float hipY = FeetStandIn.HipHeight(eye);
            float top = hipY + FeetStandIn.TorsoTop * FeetStandIn.TorsoScale(eye, hipY);
            Assert.LessOrEqual(top, eye - FeetStandIn.TorsoClearance + 1e-3f, $"eye height {eye}");
        }
    }

    [Test]
    public void Fall_PassesWellClearOfTheKickedPlank_WhicheverWayTheTraineeLeans()
    {
        foreach (float eyeHeight in new[] { 1.65f, 0.9f })
        foreach (float lean in new[] { -0.3f, 0f, 0.2f, 0.4f })
        {
            var plank = Make<PlankMotion>();
            plank.Settings = settings;
            plank.transform.position = new Vector3(0f, 0.04f, 3f);
            // The film's plank events up to the kick: slip, sway, jolt (1.8 s before the kick).
            plank.Slip();
            for (float t = 0f; t < 20f; t += Dt) plank.Step(Dt);
            plank.StartSway(2.7f);
            for (float t = 0f; t < 2.7f; t += Dt) plank.Step(Dt);
            plank.Jolt();
            for (float t = 0f; t < 1.8f; t += Dt) plank.Step(Dt);
            float side = RigPlacement.FallSideFor(lean, plank.Side + settings.kickSide);
            plank.Kick();
            float nearest = float.MaxValue;
            for (float t = 0f; t <= 0.9f; t += Dt)
            {
                plank.Step(Dt);
                float drop = FilmDirector.DropAt(settings, FallVariant.A, t);
                var eye = new Vector2(lean + side * RigPlacement.FallSlip(drop), eyeHeight - drop);
                // The plank's cross-section: 0.4 x 0.08 m, moved by its side, down and rock.
                Vector2 d = eye - new Vector2(plank.Side, 0.04f - plank.Down);
                float a = -plank.Rock * Mathf.Deg2Rad;
                var inPlank = new Vector2(d.x * Mathf.Cos(a) - d.y * Mathf.Sin(a), d.x * Mathf.Sin(a) + d.y * Mathf.Cos(a));
                var outside = new Vector2(Mathf.Max(0f, Mathf.Abs(inPlank.x) - 0.2f), Mathf.Max(0f, Mathf.Abs(inPlank.y) - 0.04f));
                nearest = Mathf.Min(nearest, outside.magnitude);
            }
            Assert.Greater(nearest, 0.2f, $"eye height {eyeHeight}, lean {lean}: the eyes pass {nearest:0.00} m from the plank");
        }
    }

    [Test]
    public void BedroomPlacement_FacesTheBed_WhenTheHeadHangsDownAndTilted()
    {
        var placement = Make<RigPlacement>();
        var rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        var head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, 1.2f, 0.1f);
        // Looking down after the fall with the head tilted to one side: tilt first, then the nod about the ear axis.
        head.localRotation = Quaternion.Euler(0f, 0f, 10f) * Quaternion.Euler(80f, 0f, 0f);
        var spot = new GameObject("Spot").transform;
        created.Add(spot.gameObject);
        spot.SetPositionAndRotation(new Vector3(5f, 0f, 5f), Quaternion.Euler(0f, 90f, 0f));
        SetField(placement, "rig", rig);
        SetField(placement, "head", head);
        SetField(placement, "startSpot", spot);
        placement.PlaceHeadAt(spot, 1.2f);
        Vector3 facing = FeetStandIn.HeadYawForward(head.forward, head.up);
        Assert.Less(Vector3.Angle(facing, spot.forward), 12f, "the bed is in front of the trainee, not 45 degrees off");
    }

    // ---- Section 14 additions ----

    [Test]
    public void EyesOpen_StartsSlowly_AndEndsFullyOpen()
    {
        Assert.AreEqual(0f, ViewFader.EyesOpen(0f), 1e-5f);
        Assert.AreEqual(1f, ViewFader.EyesOpen(1f), 1e-5f);
        Assert.Less(ViewFader.EyesOpen(0.2f), 0.2f, "a slow first glimpse");
        float last = 0f;
        for (float u = 0f; u <= 1f; u += 0.05f)
        {
            float v = ViewFader.EyesOpen(u);
            Assert.GreaterOrEqual(v, last - 1e-6f, "never closes again while opening");
            last = v;
        }
        // The intro and the bedroom share the fade: same seconds, same curve.
        var fader = Make<ViewFader>();
        fader.Set(1f);
        fader.OpenEyes(settings.wakeFadeTime);
        fader.Step(settings.wakeFadeTime * 0.25f);
        Assert.AreEqual(1f - ViewFader.EyesOpen(0.25f), fader.FilmLevel, 1e-4f);
        fader.Step(settings.wakeFadeTime);
        Assert.AreEqual(0f, fader.FilmLevel, 1e-5f, "open after 1.2 s");
    }

    [Test]
    public void DistantFlash_GlowsInTheFog_ButBarelyLightsTheSurfaces()
    {
        var effects = Make<SceneEffects>();
        effects.Settings = settings;
        Color fogBefore = RenderSettings.fogColor;
        try
        {
            effects.ResetEffects();
            float maxSurface = 0f, maxGlow = 0f;
            effects.Lightning(false, settings.introFlashSurface);
            for (float t = 0f; t < 1.5f; t += Dt)
            {
                effects.Step(Dt);
                maxSurface = Mathf.Max(maxSurface, effects.Flash);
                maxGlow = Mathf.Max(maxGlow, effects.FogGlow);
            }
            Assert.AreEqual(settings.lightningFogGlow, maxGlow, 0.02f, "the haze lights up fully");
            Assert.Less(maxSurface, 0.2f * settings.lightningStrength, "a distant flash barely reaches the surfaces");
            Assert.AreEqual(0f, effects.FogGlow, 1e-5f, "gone after the flash");
            Assert.AreEqual(fogBefore, RenderSettings.fogColor, "fog colour back");

            // A near flash lights the surfaces fully.
            maxSurface = 0f;
            effects.Lightning(true);
            for (float t = 0f; t < 1.5f; t += Dt) { effects.Step(Dt); maxSurface = Mathf.Max(maxSurface, effects.Flash); }
            Assert.AreEqual(settings.lightningStrength, maxSurface, 0.05f);
        }
        finally
        {
            RenderSettings.fogColor = fogBefore;
        }
    }

    [Test]
    public void VoicesFog_ClosesAroundThePlank_AndOpensAgain_WithoutTouchingTheCamera()
    {
        float start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
        Color colour = RenderSettings.fogColor;
        try
        {
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 420f;
            var effects = Make<SceneEffects>();
            effects.Settings = settings;
            effects.ResetEffects();
            // Closed: the street below (about 11 m from the eyes at s 0.5) stays mostly clear; the OSB (70 m+) and the
            // city are gone.
            Assert.Less(settings.voicesFogStart, 11f);
            Assert.Less((11f - settings.voicesFogStart) / (settings.voicesFogEnd - settings.voicesFogStart), 0.3f, "street below mostly clear");
            Assert.Less(settings.voicesFogEnd, 60f, "the OSB fades out");

            effects.CloseFog(settings.voicesFogCloseTime);
            effects.Step(settings.voicesFogCloseTime * 0.5f);
            Assert.That(RenderSettings.fogEndDistance, Is.InRange(settings.voicesFogEnd + 1f, 419f), "closing over time, not at once");
            effects.Step(settings.voicesFogCloseTime * 0.5f + Dt);
            Assert.AreEqual(1f, effects.FogClosed, 1e-4f);
            Assert.AreEqual(settings.voicesFogStart, RenderSettings.fogStartDistance, 1e-3f);
            Assert.AreEqual(settings.voicesFogEnd, RenderSettings.fogEndDistance, 1e-3f);

            effects.OpenFog(settings.oneMoreFogOpenTime);
            effects.Step(settings.oneMoreFogOpenTime + Dt);
            Assert.AreEqual(40f, RenderSettings.fogStartDistance, 1e-3f, "open again: the scene's own fog");
            Assert.AreEqual(420f, RenderSettings.fogEndDistance, 1e-3f);

            var d = SceneEffects.FogDistances(0.5f, new Vector2(40f, 420f), new Vector2(7f, 24f));
            Assert.AreEqual(222f, d.y, 1e-3f, "eased halfway");
        }
        finally
        {
            RenderSettings.fogStartDistance = start;
            RenderSettings.fogEndDistance = end;
            RenderSettings.fogColor = colour;
        }
    }

    [Test]
    public void Legs_Tremble_OnlyTheBootsMove_WithinAFewMillimetres()
    {
        var feet = Make<FeetStandIn>();
        var left = new GameObject("BootLeft").transform;
        var right = new GameObject("BootRight").transform;
        left.SetParent(feet.transform, false);
        right.SetParent(feet.transform, false);
        left.localPosition = new Vector3(-0.11f, 0f, 0.02f);
        right.localPosition = new Vector3(0.11f, 0f, 0.02f);
        Vector3 root = feet.transform.position;

        float maxMove = 0f, maxApartChange = 0f, minY = 0f;
        feet.Tremble = 1f;
        for (float t = 0f; t < 2f; t += Dt)
        {
            feet.StepFeet(0f, Dt);
            feet.ApplyTremble(Dt);
            maxMove = Mathf.Max(maxMove, (left.localPosition - new Vector3(-0.11f, 0f, 0.02f)).magnitude);
            minY = Mathf.Min(minY, Mathf.Min(left.localPosition.y, right.localPosition.y));
            maxApartChange = Mathf.Max(maxApartChange, Mathf.Abs((right.localPosition - left.localPosition).x - 0.22f));
        }
        Assert.Greater(maxMove, 0.002f, "the boots shake");
        Assert.Less(maxMove, 0.012f, "a tremble, not a step");
        Assert.Greater(maxApartChange, 0.001f, "each boot on its own track");
        Assert.GreaterOrEqual(minY, 0f, "never into the plank");
        Assert.AreEqual(root, feet.transform.position, "the stand-in itself stays under the head");

        feet.Tremble = 0f;
        feet.StepFeet(0f, Dt);
        feet.ApplyTremble(Dt);
        Assert.AreEqual(new Vector3(-0.11f, 0f, 0.02f), left.localPosition, "still again");

        Assert.AreEqual(0f, FilmDirector.SwayWeight(103.9f, 103.9f, 106.6f), 1e-5f);
        Assert.AreEqual(0.5f, FilmDirector.SwayWeight(105.25f, 103.9f, 106.6f), 1e-4f);
        Assert.AreEqual(1f, FilmDirector.SwayWeight(108f, 103.9f, 106.6f), 1e-5f, "held after jolt until kick");
    }

    [Test]
    public void Haptics_StrongerChannelWins_PulseEnds_StopAllSilences()
    {
        var haptics = Make<ControllerHaptics>();
        haptics.Settings = settings;
        haptics.SetRumble(0.2f);
        haptics.Pulse(0.6f, 0.12f);
        haptics.Step(0.05f);
        Assert.AreEqual(0.6f, haptics.Amplitude, 1e-5f, "the pulse is stronger");
        haptics.Step(0.1f);
        Assert.AreEqual(0.2f, haptics.Amplitude, 1e-5f, "back to the rumble after the pulse");
        haptics.StopAll();
        Assert.AreEqual(0f, haptics.Amplitude, 1e-5f);
        Assert.IsFalse(ControllerHaptics.ControllerHeld, "no controller in the editor");
    }

    [Test]
    public void Heartbeat_SpeedsUpWithTheSway_AndFallsSilentOneBeatBeforeKick()
    {
        var table = CueTable.CreateDefault();
        created.Add(table);
        float stepOn = table.TimeOf("step_on"), sway = table.TimeOf("sway"), jolt = table.TimeOf("jolt"), kick = table.TimeOf("kick");
        var sounds = Make<SoundCues>();
        sounds.StartPlankHeartbeat(stepOn, t => SoundCues.PlankHeartRate(settings, t, sway, jolt), kick);
        for (float t = stepOn; t < kick + 3f; t += Dt) sounds.Tick(t);
        var beats = sounds.BeatTimes;
        Assert.Greater(beats.Count, 50, "beats from step_on to the kick");
        Assert.AreEqual(stepOn, beats[0], 1e-4f, "starts at step_on");
        Assert.AreEqual(60f / settings.heartRatePlank, beats[1] - beats[0], 1e-3f, "steady before the sway");
        float last = beats[beats.Count - 1];
        float lastInterval = last - beats[beats.Count - 2];
        Assert.Less(lastInterval, 60f / settings.heartRatePlank - 0.1f, "faster with the sway");
        float rateAtLast = SoundCues.PlankHeartRate(settings, last, sway, jolt);
        Assert.LessOrEqual(last + 60f / rateAtLast, kick + 1e-4f, "the beat at the kick stays silent");
        Assert.Less(kick - last, 2f * 60f / rateAtLast, "silent for one beat only");
        Assert.IsFalse(sounds.HeartbeatRunning, "stopped before the kick");

        sounds.StartCalmHeartbeat(table.TimeOf("nightmare"), settings.heartRateBedroom);
        sounds.Tick(table.TimeOf("nightmare") + 5f);
        Assert.AreEqual(5, sounds.Count(SoundCues.Sound.CalmHeartbeat), "slow and calm in the bedroom");
    }

    [Test]
    public void Bedroom_MorningLightAtNightmare_HallwayLitFromTheStart()
    {
        // The partner stays seated (user decision 2026-12-23): the hallway light is on from the fade-in, never fading.
        var bedroom = Make<BedroomEffects>();
        bedroom.ResetBedroom();
        Assert.Less(bedroom.MorningLevel, 0.5f, "faint at the fade-in");
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-5f, "hallway lit at the fade-in");
        bedroom.MorningLight(settings.morningLightFadeTime);
        bedroom.Step(settings.morningLightFadeTime * 0.5f);
        Assert.That(bedroom.MorningLevel, Is.InRange(0.5f, 0.95f), "comes up over time");
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-5f, "the hallway does not fade");
        bedroom.Step(settings.morningLightFadeTime);
        Assert.AreEqual(1f, bedroom.MorningLevel, 1e-4f);
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-4f);
        bedroom.ResetBedroom();
        Assert.AreEqual(1f, bedroom.HallwayLevel, 1e-5f);
    }

    [Test]
    public void Wake_NoSlippersWalkAway_ThePartnerStaysSeated()
    {
        // User decision 2026-12-23: she is seen sitting up in bed and stays there; the slippers cue is gone from the
        // film (the clip asset is kept), and with it the door left ajar.
        Assert.AreEqual(-1, System.Array.IndexOf(System.Enum.GetNames(typeof(SoundCues.Sound)), "SlippersAway"), "no slippers cue");
        Assert.IsNull(typeof(SoundCues).GetMethod("SlippersAway"), "nothing can raise it");
        foreach (var field in new[] { "slippers", "doorAjar" })
            Assert.IsNull(typeof(FilmAudio).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
                $"FilmAudio.{field} is gone, so the clip is never played");
        foreach (var clip in new[] { "sfx_slippers_walk_away", "sfx_door_left_ajar" })
            Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/Sfx/{clip}.wav"), $"{clip}: the recording is kept");
    }
    // ---- Hand moments and placeholders (DESIGN 11.3, 14: palm, watch, must_cross) ----

    /// <summary>A right or left hand, palm facing the given way, fingers ahead (+z): wrist, index and little knuckles.</summary>
    static HandFrame Hand(bool right, bool palmUp)
    {
        // Palm down: for the right hand the index is on the left (-x); turning the palm up mirrors that.
        float indexSide = (right ? -1f : 1f) * (palmUp ? -1f : 1f);
        var wrist = new Vector3(0.2f, 1.2f, 0.3f);
        return HandFrame.From(wrist, wrist + new Vector3(0.025f * indexSide, 0f, 0.09f), wrist + new Vector3(-0.035f * indexSide, 0f, 0.08f), right);
    }

    [Test]
    public void HandFrame_PalmNormal_FollowsTheJoints_ForBothHands()
    {
        Assert.Greater(Hand(true, true).PalmNormal.y, 0.99f, "right palm up");
        Assert.Less(Hand(true, false).PalmNormal.y, -0.99f, "right palm down");
        Assert.Greater(Hand(false, true).PalmNormal.y, 0.99f, "left palm up");
        Assert.Less(Hand(false, false).PalmNormal.y, -0.99f, "left palm down");
        Assert.IsTrue(Hand(true, true).PalmUp(50f));
        Assert.IsFalse(Hand(true, false).PalmUp(50f));
        Assert.Greater(Hand(true, true).Forward.z, 0.99f, "forward to the fingers");
    }

    [Test]
    public void Wristwatch_SitsOnTheBackOfTheLeftWrist_ReadingTowardsTheFingers()
    {
        var hand = Hand(false, false);   // left hand, palm down: the back of the hand faces up
        var pose = Wristwatch.PoseOnWrist(hand, 0.035f, 0.022f);
        Assert.Greater((pose.rotation * Vector3.up).y, 0.99f, "face out of the back of the hand");
        Assert.Greater((pose.rotation * Vector3.right).z, 0.99f, "digits read towards the fingers");
        Assert.Less(pose.position.z, hand.Wrist.z, "on the forearm side of the wrist joint");
        Assert.Greater(pose.position.y, hand.Wrist.y, "on the back of the wrist");
        // The little finger is on the -x side of a left hand with the palm down: the text's up points there.
        Assert.Less((pose.rotation * Vector3.forward).x, -0.99f);
    }

    [Test]
    public void PalmRain_OnlyInItsWindow_OnlyWithThePalmUpFor0point3s()
    {
        var palm = Make<PalmRain>();
        palm.Settings = settings;
        bool up = true, tracked = true;
        palm.HandOverride = () => (tracked, Hand(true, up));
        for (int i = 0; i < 72; i++) palm.Step(Dt);
        Assert.IsFalse(palm.Raining, "nothing before `palm`");
        Assert.AreEqual(0, palm.DropsLanded);

        palm.OpenWindow();
        for (int i = 0; i < 18; i++) palm.Step(Dt);
        Assert.IsFalse(palm.Raining, "0.25 s is not yet a held palm");
        for (int i = 0; i < 72; i++) palm.Step(Dt);
        Assert.IsTrue(palm.Raining);
        Assert.Greater(palm.DropsLanded, 3, "drops land on the palm");

        up = false;
        palm.Step(Dt);
        Assert.IsFalse(palm.Raining, "palm turned down: no drops");
        up = true;
        tracked = false;
        for (int i = 0; i < 72; i++) palm.Step(Dt);
        Assert.IsFalse(palm.Raining, "hand not tracked: no response");

        tracked = true;
        palm.CloseWindow();
        int landed = palm.DropsLanded;
        for (int i = 0; i < 72; i++) palm.Step(Dt);
        Assert.AreEqual(landed, palm.DropsLanded, "after the window nothing happens");
    }

    [Test]
    public void Seagull_TakesOff_ClimbsAcrossTheGap_ThenHides_AndResets()
    {
        var gull = Make<Seagull>();
        gull.transform.position = new Vector3(-1.5f, 0f, -0.16f);
        Vector3 perch = gull.Perch;
        gull.Step(1f);
        Assert.AreEqual(perch, gull.transform.position, "stands until its moment");
        gull.TakeOff();
        float lastZ = perch.z, lowest = float.MaxValue;
        for (int i = 0; i < 72 * 6; i++)
        {
            gull.Step(Dt);
            if (!gull.gameObject.activeSelf) break;
            Assert.GreaterOrEqual(gull.transform.position.z, lastZ - 1e-4f, "always away, towards the OSB");
            lastZ = gull.transform.position.z;
            lowest = Mathf.Min(lowest, gull.transform.position.y);
        }
        Assert.GreaterOrEqual(lowest, perch.y - 1e-3f, "never down");
        Assert.Greater(lastZ, 40f, "far across the gap");
        for (int i = 0; i < 72 * 3; i++) gull.Step(Dt);
        Assert.IsFalse(gull.gameObject.activeSelf, "out of sight, then hidden");
        gull.ResetBird();
        Assert.IsTrue(gull.gameObject.activeSelf);
        Assert.AreEqual(perch, gull.transform.position, "back on the edge at Idle");
    }

    [Test]
    public void Haptics_ADropOnTheRightPalm_BuzzesOnlyTheRight_AndNeverCutsAPulseOnBothShort()
    {
        const OVRInput.Controller left = OVRInput.Controller.LTouch, right = OVRInput.Controller.RTouch;
        var haptics = Make<ControllerHaptics>();
        haptics.Settings = settings;
        haptics.Pulse(0.25f, 0.03f, right);
        Assert.AreEqual(0.25f, haptics.AmplitudeOn(right), 1e-5f);
        Assert.AreEqual(0f, haptics.AmplitudeOn(left), 1e-5f, "the left hand feels nothing");
        haptics.Step(0.05f);
        haptics.SetRumble(0.1f);
        haptics.Pulse(0.6f, 0.12f);
        haptics.Pulse(0.6f, 0.03f, right);
        Assert.AreEqual(0.6f, haptics.AmplitudeOn(left), 1e-5f, "a slip on both goes on");
        haptics.Step(0.2f);
        Assert.AreEqual(0.1f, haptics.AmplitudeOn(left), 1e-5f, "the rumble is on both");
        Assert.AreEqual(0.1f, haptics.AmplitudeOn(right), 1e-5f);
    }
}
