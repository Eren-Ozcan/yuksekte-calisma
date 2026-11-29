// Edit mode checks of the walk-mode gait after the user's headset verdict of 2026-12-20 (walking for real, looking down):
//   1. the legs looked like sticks (no knee): each leg is now skinned to a thigh and a shin (LegKnee);
//   2. the boots caught up from behind: the hips trailed the neck by 0.2 m in a steady walk, the boots with them;
//   3. the step count and rhythm did not match the real steps: the boots now step to the head's bob, else at the cadence
//      of a person walking at that speed, with no extra steps after stopping beyond one settle step;
//   4. the torso came in front of the eyes: the hips stood up to 0.2 m ahead of the neck stepping back.
// Stand-in bodies built in code around the real FeetStandIn (the scene's plank size, the real Leg.fbx mesh for the knee).
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class Slice4GaitTests
{
    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();   // VoiceWaits by default
        created.Add(settings);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    static void SetField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{name}");
        f.SetValue(target, value);
    }

    static Mesh LegMesh()
    {
        var mesh = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Boots/Leg.fbx").OfType<Mesh>().FirstOrDefault();
        Assert.IsNotNull(mesh, "Assets/Models/Boots/Leg.fbx has a mesh");
        return mesh;
    }

    /// <summary>A body as built (boots, legs, hips, torso), the plank as built, a rig and a head; legs with the real mesh when asked.</summary>
    FeetStandIn MakeBody(out Transform head, bool legMeshes = false)
    {
        var rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        var plankObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        created.Add(plankObject);
        plankObject.transform.position = new Vector3(0f, 0.04f, 3f);
        plankObject.transform.localScale = new Vector3(0.4f, 0.08f, 7.2f);
        var plank = plankObject.AddComponent<PlankMotion>();
        plank.Settings = settings;
        plank.Load = head;
        plank.ResetPlank();
        var body = new GameObject("FeetStandIn");
        created.Add(body);
        // The parts first (Awake looks them up).
        foreach (var (name, at) in new[] { ("BootLeft", new Vector3(-0.11f, 0f, 0.02f)), ("BootRight", new Vector3(0.11f, 0f, 0.02f)),
                                           ("LegLeft", Vector3.zero), ("LegRight", Vector3.zero), ("Hips", Vector3.zero), ("Torso", Vector3.zero) })
        {
            var part = new GameObject(name).transform;
            part.SetParent(body.transform, false);
            part.localPosition = at;
            if (legMeshes && name.StartsWith("Leg"))
            {
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = LegMesh();
                var r = part.gameObject.AddComponent<MeshRenderer>();
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                created.Add(m);
                r.sharedMaterial = m;
            }
        }
        var feet = body.AddComponent<FeetStandIn>();
        SetField(feet, "head", head);
        SetField(feet, "rig", rig);
        SetField(feet, "plank", plank.transform);
        feet.Settings = settings;
        return feet;
    }

    static void PoseHead(Transform head, Vector3 neck, Quaternion rotation) =>
        head.SetPositionAndRotation(neck + rotation * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), rotation);

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>A walking speed profile: still for `wait`, easing up over `ramp`, held `cruise`, easing down over `ramp`.</summary>
    static float Distance(float t, float wait, float speed, float ramp, float cruise)
    {
        t -= wait;
        if (t <= 0f) return 0f;
        float rampDistance = speed * ramp * 0.5f;
        if (t < ramp) return speed * (t * 0.5f - ramp / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * t / ramp));
        if (t < ramp + cruise) return rampDistance + speed * (t - ramp);
        float u = Mathf.Min(t - ramp - cruise, ramp);
        return rampDistance + speed * cruise + speed * (u * 0.5f + ramp / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * u / ramp));
    }

    class GaitRun
    {
        public readonly List<float> lifts = new List<float>(), landings = new List<float>(), lows = new List<float>();
        public readonly List<int> order = new List<int>();
        public float firstLockAt = -1f, stopAt, worstHipsBehindNeck, worstHipsBehindSettingOff, meanBootsVsHips, worstReach, worstHipsAhead;
        public int liftsAfterStop;
    }

    /// <summary>
    /// Walks the head along the plank (+z, from s = 0.2, looking 50 degrees down) with a real gait's bob: lowest (heel
    /// strike) at every `step` metres travelled, `bob` metres deep about the mean (scaled by the speed), and a 2 cm sway
    /// to the stance side once per two steps. Records lifts, landings, the true heel strikes, the hips against the point
    /// under the neck and the boots against the hips.
    /// </summary>
    static GaitRun Walk(FeetStandIn feet, Transform head, float dt, float speed, float cruise, float step, float bob, float pitch = 50f)
    {
        const float wait = 0.5f, ramp = 0.6f;
        var run = new GaitRun { stopAt = wait + 2f * ramp + cruise };
        Vector3 start = new Vector3(0f, 1.575f, 0.2f);
        Quaternion look = Quaternion.Euler(pitch, 0f, 0f);
        for (float t = 0f; t < 1.5f; t += dt) { PoseHead(head, start, look); feet.Follow(dt); }
        int last = feet.SteppingFoot;
        float lastD = 0f, bootsSum = 0f;
        int bootsN = 0;
        for (float t = 0f; t < run.stopAt + 2.5f; t += dt)
        {
            float d = Distance(t, wait, speed, ramp, cruise);
            float v = (d - lastD) / dt;
            float k = Mathf.Clamp01(v / speed);
            // A heel strike at every multiple of `step`: the head is lowest there.
            if (k > 0.2f && Mathf.FloorToInt(d / step) > Mathf.FloorToInt(lastD / step)) run.lows.Add(t);
            lastD = d;
            float phase = 2f * Mathf.PI * d / step;
            Vector3 neck = start + new Vector3(0.02f * k * Mathf.Sin(phase * 0.5f), -bob * k * Mathf.Cos(phase), d);
            PoseHead(head, neck, look);
            feet.Follow(dt);
            int stepping = feet.SteppingFoot;
            if (stepping >= 0 && stepping != last)
            {
                run.lifts.Add(t);
                run.order.Add(stepping);
                if (t > run.stopAt) run.liftsAfterStop++;
            }
            if (last >= 0 && stepping != last) run.landings.Add(t);
            last = stepping;
            if (run.firstLockAt < 0f && feet.BobLocked) run.firstLockAt = t;
            Vector3 hips = Flat(feet.transform.position);
            float alongNeck = Vector3.Dot(hips - Flat(neck), Vector3.forward);
            // Steady walking: from 1 s after the speed is up (setting off, the hips wait for a lean's reach, 0.155 m, before
            // they go: a lean to look down makes no step) to the slowing down.
            if (t > wait + ramp + 1f && t < run.stopAt - ramp)
            {
                run.worstHipsBehindNeck = Mathf.Max(run.worstHipsBehindNeck, -alongNeck);
                bootsSum += Vector3.Dot(Flat(feet.LeftBoot.position + feet.RightBoot.position) * 0.5f - hips, Vector3.forward);
                bootsN++;
            }
            run.worstHipsAhead = Mathf.Max(run.worstHipsAhead, alongNeck);
            run.worstHipsBehindSettingOff = Mathf.Max(run.worstHipsBehindSettingOff, -alongNeck);
            foreach (var boot in new[] { feet.LeftBoot, feet.RightBoot })
                run.worstReach = Mathf.Max(run.worstReach, Flat(boot.position - feet.transform.position).magnitude);
        }
        run.meanBootsVsHips = bootsN > 0 ? bootsSum / bootsN : 0f;
        return run;
    }

    // ---- 1. Knees ----

    [Test]
    public void KneeSolve_BentForwardAtRest_StraightensSmoothlyAtFullReach_NeverBackwards_NoSnap()
    {
        Vector3 hip = new Vector3(0f, 0.9f, 0f);
        float rest = 0.77f, total = rest * LegKnee.RestSlack;
        float thigh = total * (1f - LegKnee.KneeAt), shin = total * LegKnee.KneeAt;
        float Bend(float chord, out Vector3 knee, out float stretch)
        {
            Vector3 hem = hip + Vector3.down * chord;
            knee = LegKnee.SolveKnee(hip, hem, Vector3.forward, thigh, shin, out stretch);
            return Vector3.Angle(knee - hem, hip - knee);
        }
        float atRest = Bend(rest, out Vector3 restKnee, out _);
        Assert.That(atRest, Is.InRange(5f, 20f), $"standing, the knee is softly bent ({atRest:0.0} degrees)");
        Assert.Greater(restKnee.z, 0.005f, "the knee bends forward (along the boot's heading)");
        float lifted = Bend(rest - 0.06f, out _, out _);
        Assert.Greater(lifted, 30f, $"a boot lifted 6 cm bends the knee clearly ({lifted:0.0} degrees)");
        // A sweep of the reach from a deep bend to past full length: the bend only falls, never jumps, the knee always in
        // front of the hip-hem line, the segments keep their lengths (times the stretch), the stretch at most a few percent.
        float lastBend = Bend(0.449f, out _, out _);
        for (float chord = 0.45f; chord <= total * 1.04f; chord += 0.001f)
        {
            float bend = Bend(chord, out Vector3 knee, out float stretch);
            Assert.LessOrEqual(bend, lastBend + 1e-3f, $"chord {chord:0.000}: the knee straightens as the reach grows");
            Assert.Less(lastBend - bend, 3f, $"chord {chord:0.000}: no snap ({lastBend:0.0} to {bend:0.0} degrees in 1 mm)");
            Assert.GreaterOrEqual(knee.z, -1e-4f, $"chord {chord:0.000}: never bent backwards");
            Vector3 hem = hip + Vector3.down * chord;
            Assert.AreEqual(shin * stretch, Vector3.Distance(knee, hem), 1e-3f, "the shin keeps its length");
            Assert.AreEqual(thigh * stretch, Vector3.Distance(knee, hip), 1e-3f, "the thigh keeps its length");
            Assert.Less(stretch, 1.05f, "the leg stretches at most a little");
            lastBend = bend;
        }
        Assert.Less(lastBend, 2f, "at full reach the leg is straight (the soft limit's last degree or two fade out past it)");
    }

    [Test]
    public void Legs_TheRealLegMeshIsSkinnedToAThighAndAShin_TheKneeBendsWhenTheBootLifts_TheStraightLegStaysOff()
    {
        var feet = MakeBody(out var head, legMeshes: true);
        Vector3 neck = new Vector3(0f, 1.575f, -1.2f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(1f / 72f);
        var knee = feet.Knee(0);
        Assert.IsNotNull(knee, "the leg with a mesh gets a knee");
        var source = feet.transform.Find("LegLeft").GetComponent<MeshRenderer>();
        Assert.IsTrue(source.forceRenderingOff, "the straight leg is not drawn");
        Assert.IsTrue(knee.Renderer.enabled, "the skinned leg is drawn");
        // Hidden and shown again (the kick to the black and back): the straight leg stays off.
        feet.Hidden = true;
        Assert.IsFalse(knee.Renderer.enabled, "hidden with the body");
        feet.Hidden = false;
        Assert.IsTrue(knee.Renderer.enabled && source.forceRenderingOff, "shown again, only the skinned leg");

        // The skin: the hem ring at the hem point over the boot, the top at the hip joint, the knee's ring forward of the
        // hem-hip line once the boot is lifted (the leg's chord shortens).
        var left = feet.LeftBoot;
        Mesh Bake()
        {
            var baked = new Mesh();
            knee.Renderer.BakeMesh(baked, true);
            return baked;
        }
        Transform leg = feet.transform.Find("LegLeft");
        Vector3 hem = leg.position, hip = leg.position + leg.up * leg.localScale.y;
        Mesh rest = Bake();
        Vector3[] restVerts = rest.vertices, unit = knee.Renderer.sharedMesh.vertices;
        Matrix4x4 toWorld = knee.Renderer.transform.localToWorldMatrix;
        for (int i = 0; i < unit.Length; i++)
        {
            Vector3 w = toWorld.MultiplyPoint3x4(restVerts[i]);
            if (unit[i].y < 0.01f) Assert.Less(Vector3.Distance(Flat(w), Flat(hem)), 0.12f, "a hem vertex sits round the hem point");
            if (unit[i].y > 0.99f) Assert.AreEqual(hip.y, w.y, 0.05f, "a top vertex sits at the hip joint's height");
        }
        Object.DestroyImmediate(rest);
        Assert.That(feet.KneeBend(0), Is.InRange(5f, 20f), $"standing, the knee softly bent ({feet.KneeBend(0):0.0})");

        // Lift the left boot 8 cm (as in a swing) and pose the legs: the knee bends more and its ring moves forward.
        left.position += Vector3.up * 0.08f;
        feet.PoseLegs(1.65f);
        Assert.Greater(feet.KneeBend(0), 35f, $"a lifted boot bends the knee ({feet.KneeBend(0):0.0} degrees)");
        Mesh bent = Bake();
        Vector3[] bentVerts = bent.vertices;
        hem = leg.position;
        hip = leg.position + leg.up * leg.localScale.y;
        Vector3 line = (hip - hem).normalized;
        float kneeFront = float.MinValue;
        for (int i = 0; i < unit.Length; i++)
        {
            if (Mathf.Abs(unit[i].y - LegKnee.KneeAt) > 0.01f) continue;
            Vector3 w = toWorld.MultiplyPoint3x4(bentVerts[i]);
            Vector3 off = Vector3.ProjectOnPlane(w - hem, line);
            kneeFront = Mathf.Max(kneeFront, Vector3.Dot(off, feet.transform.forward));
        }
        Object.DestroyImmediate(bent);
        Assert.Greater(kneeFront, 0.12f, $"the knee stands forward of the hem-hip line ({kneeFront:0.000} m to its front)");
    }

    // ---- 2-3. Steps to the trainee's rhythm, the boots keeping up ----

    [TestCase(72f)]
    [TestCase(30f)]
    public void Gait_WalkingWithAHeadBob_OneStepPerBob_LandingOnTheBobsLow_AtMostOneStepAfterStopping(float fps)
    {
        float dt = 1f / fps;
        var feet = MakeBody(out var head);
        // 0.6 m/s with 0.35 m steps (1.7 steps a second), the head bobbing 1.2 cm about its mean.
        var run = Walk(feet, head, dt, 0.6f, 3.5f, 0.35f, 0.012f);
        Debug.Log($"[Slice4Gait] bob walk {fps} fps: {run.lifts.Count} steps for {run.lows.Count} heel strikes, locked at {run.firstLockAt:0.00} s, " +
                  $"after stop {run.liftsAfterStop}, hips behind the neck {run.worstHipsBehindNeck:0.000}, boots vs hips {run.meanBootsVsHips:+0.000;-0.000}, " +
                  $"reach {run.worstReach:0.000}, lifts {string.Join(" ", run.lifts.Select(t => t.ToString("0.00")))}, lows {string.Join(" ", run.lows.Select(t => t.ToString("0.00")))}");
        Assert.GreaterOrEqual(run.firstLockAt, 0f, "the gait locks onto the head's bob");
        Assert.Less(run.firstLockAt, 2.5f, "within the first few steps");
        Assert.LessOrEqual(Mathf.Abs(run.lifts.Count - run.lows.Count), 2, $"one step per heel strike ({run.lifts.Count} steps, {run.lows.Count} strikes)");
        for (int i = 1; i < run.order.Count; i++) Assert.AreNotEqual(run.order[i - 1], run.order[i], $"steps alternate ({string.Join(",", run.order)})");
        // Once locked, each landing comes at a heel strike (the bob's low), within 0.1 s (a sixth of a step).
        int timed = 0;
        foreach (float landing in run.landings.Where(l => l > run.firstLockAt + 0.3f && l < run.stopAt - 0.6f))
        {
            float nearest = run.lows.OrderBy(l => Mathf.Abs(l - landing)).First();
            Assert.Less(Mathf.Abs(landing - nearest), 0.1f, $"a landing at {landing:0.00} s, the nearest heel strike at {nearest:0.00} s");
            timed++;
        }
        Assert.GreaterOrEqual(timed, 3, "several landings timed to the bob");
        Assert.LessOrEqual(run.liftsAfterStop, 1, $"at most one settle step after stopping ({run.liftsAfterStop})");
        Assert.AreEqual(-1, feet.SteppingFoot, "standing");
        // The boots keep up: the hips go with the neck (4 cm behind it walking, walkLeanWalk), the boots around the hips.
        Assert.Less(run.worstHipsBehindNeck, 0.10f, $"walking, the hips never trail the neck by more than 0.1 m ({run.worstHipsBehindNeck:0.000})");
        Assert.Less(run.worstHipsBehindSettingOff, 0.30f, $"setting off, at most 0.3 m ({run.worstHipsBehindSettingOff:0.000})");
        Assert.That(run.meanBootsVsHips, Is.InRange(-0.05f, 0.05f), $"on average the boots are under the hips, not behind ({run.meanBootsVsHips:0.000})");
        Assert.Less(run.worstReach, 0.33f, "no long diagonal");
    }

    [Test]
    public void Gait_WalkingWithoutABob_StepsAtAWalkersCadence_NotAShuffle()
    {
        var feet = MakeBody(out var head);
        // 0.5 m/s, no bob (the stick walk, a smooth glide of the head): about 1.4 steps a second, as a person at that speed.
        var run = Walk(feet, head, 1f / 72f, 0.5f, 4f, 0.35f, 0f);
        float moving = run.stopAt - 0.5f;
        float rate = run.lifts.Count(t => t < run.stopAt) / moving;
        Debug.Log($"[Slice4Gait] no bob 0.5 m/s: {run.lifts.Count} steps ({rate:0.00} a second while moving), after stop {run.liftsAfterStop}, " +
                  $"hips behind the neck {run.worstHipsBehindNeck:0.000}, boots vs hips {run.meanBootsVsHips:+0.000;-0.000}");
        Assert.IsFalse(feet.BobLocked, "no bob, no lock");
        Assert.That(rate, Is.InRange(1.0f, 1.9f), $"a walker's cadence ({rate:0.00} steps a second; the old rule shuffled at about 2.9)");
        Assert.LessOrEqual(run.liftsAfterStop, 1, "at most one settle step after stopping");
        Assert.Less(run.worstHipsBehindNeck, 0.10f, "the hips go with the neck");
        Assert.That(run.meanBootsVsHips, Is.InRange(-0.05f, 0.05f), "the boots are under the hips on average");
    }

    [Test]
    public void Gait_AStandingSwayWithItsArcsBob_AndGlances_MakesNoStep()
    {
        var feet = MakeBody(out var head);
        Vector3 spot = new Vector3(0f, 1.575f, 0.6f);
        float dt = 1f / 72f;
        for (float t = 0f; t < 1.5f; t += dt) { PoseHead(head, spot, Quaternion.Euler(60f, 0f, 0f)); feet.Follow(dt); }
        int steps = 0, last = -1;
        // The headset run's sway (0.18 m each way at 0.4 Hz, glances of 40 degrees), with the head dipping 1.5 cm at each
        // side as it swings on its arc (twice the sway's rate): a bob-like rhythm, but no walking.
        for (float t = 0f; t < 10f; t += dt)
        {
            float x = 0.18f * Mathf.Sin(2f * Mathf.PI * 0.4f * t);
            Vector3 neck = spot + new Vector3(x, -0.015f * (x / 0.18f) * (x / 0.18f), 0f);
            PoseHead(head, neck, Quaternion.Euler(60f, 40f * Mathf.Sin(2f * Mathf.PI * 0.15f * t), 0f));
            feet.Follow(dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        Assert.AreEqual(0, steps, "a sway in place makes no step");
        Assert.IsFalse(feet.BobLocked, "and is not taken for a gait");
    }

    // ---- 4. The torso never in front ----

    [Test]
    public void Torso_WalkingBackwardsAndStopping_TheHipsNeverStandAheadOfTheNeck_TheShouldersStayBehindTheEyes()
    {
        var feet = MakeBody(out var head);
        float dt = 1f / 72f;
        Vector3 start = new Vector3(0f, 1.575f, -0.7f);
        Quaternion look = Quaternion.Euler(45f, 0f, 0f);
        for (float t = 0f; t < 1.5f; t += dt) { PoseHead(head, start, look); feet.Follow(dt); }
        float ShoulderAhead() => Mathf.Max(Vector3.Dot(feet.ShoulderPoint(false) - head.position, Vector3.forward),
                                           Vector3.Dot(feet.ShoulderPoint(true) - head.position, Vector3.forward));
        float standing = ShoulderAhead();
        float worstHips = float.MinValue, worstShoulder = float.MinValue;
        int steps = 0, last = -1;
        // Backwards 1 m at 0.35 m/s (0.3 m steps with a bob), then standing 2.5 s.
        for (float t = 0f; t < 6f; t += dt)
        {
            float d = Distance(t, 0.3f, 0.35f, 0.6f, 2.3f);
            Vector3 neck = start + new Vector3(0f, -0.01f * Mathf.Cos(2f * Mathf.PI * d / 0.3f), -d);
            PoseHead(head, neck, look);
            feet.Follow(dt);
            worstHips = Mathf.Max(worstHips, Vector3.Dot(Flat(feet.transform.position - neck), Vector3.forward));
            worstShoulder = Mathf.Max(worstShoulder, ShoulderAhead());
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        Debug.Log($"[Slice4Gait] backwards: hips ahead of the neck at most {worstHips:0.000} m, shoulders {worstShoulder - standing:+0.000;-0.000} m past standing, {steps} steps");
        // The root stands 0.04 m behind the neck (backOffset less NeckToEyeForward), the hips at most 0.03 m ahead of it.
        Assert.Less(worstHips, 0.0f, $"the hips never stand ahead of the neck ({worstHips:0.000} m)");
        Assert.Less(worstShoulder - standing, 0.03f, "the shoulders come no further forward than standing, give or take 3 cm");
        Assert.GreaterOrEqual(steps, 2, "walking back makes steps");
    }
}
