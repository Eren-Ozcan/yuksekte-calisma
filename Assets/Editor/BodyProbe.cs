// Body probe (2026-12-16 headset verdict: the walk-mode steps rock and the wrist breaks): drives the scene's own body
// (Site.unity's FeetStandIn, ArmRig and ControllerHands, opened, never saved) along scripted head paths and the recorded
// head path of the third headset run, and renders third-person strips (side and front, 10 frames each), first-person
// frames 60 degrees down and a wrist strip, with a per-frame metrics CSV.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod BodyProbe.Run
//           -probeLabel before|after -logFile <file> [-probeOnly gait,wrist,high]
// Output: Logs/probe/body/<label>/ (ignored by git).
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BodyProbe
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const int FrameW = 360, FrameH = 480;
    const string Recording = "Logs/playcap/20261216_142929/state.csv";

    static string folder;
    static FeetStandIn feet;
    static ControllerHands hands;
    static ArmRig arms;
    static Transform head;
    static StringBuilder csv;
    static float clock;

    struct HeadPose
    {
        public Vector3 eye;
        public float pitch, yaw, roll;
    }

    /// <summary>A path segment: the head pose at time t (seconds from the segment's start).</summary>
    class Segment
    {
        public string name;
        public float seconds;
        public System.Func<float, HeadPose> pose;
    }

    public static void Run()
    {
        string label = "probe";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-probeLabel") label = args[i + 1];
        folder = Path.Combine("Logs", "probe", "body", label);
        Directory.CreateDirectory(folder);

        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        feet = Object.FindFirstObjectByType<FeetStandIn>(FindObjectsInactive.Include);
        hands = Object.FindFirstObjectByType<ControllerHands>(FindObjectsInactive.Include);
        arms = feet != null ? feet.GetComponent<ArmRig>() : null;
        head = feet != null ? new SerializedObject(feet).FindProperty("head").objectReferenceValue as Transform : null;
        if (feet == null || hands == null || arms == null || head == null)
        {
            Debug.LogError("[BodyProbe] no body, hands, arms or head in Site.unity");
            return;
        }
        // Walk mode on a copy of the settings (the asset is not touched).
        var settings = Object.Instantiate(feet.Settings);
        settings.interaction = InteractionModel.VoiceWaits;
        feet.Settings = settings;
        arms.Settings = settings;
        if (!feet.WalkMode) { Debug.LogError("[BodyProbe] not in walk mode"); return; }
        hands.ControllerOverride = _ => true;
        hands.Dressed = true;

        // Warm-up render (shaders still compiling on the first one).
        Render(new Vector3(0f, EyeHeight, -0.6f), Quaternion.Euler(30f, 0f, 0f), 64, 64);

        csv = new StringBuilder("seg,t,head_x,head_y,head_z,pitch,yaw,hip_x,hip_z,body_yaw,left_x,left_z,right_x,right_z,left_local_x,right_local_x," +
                                "stepping,leg_left,leg_right,boot_left_y,boot_right_y," + GaitHeader + "\n");
        string only = null;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-probeOnly") only = args[i + 1];
        if (only == null || only.Contains("gait"))
        {
            var segments = Scripted().Concat(new[] { Sway(), Recorded() }).Where(s => s != null).ToList();
            foreach (var seg in segments) RunSegment(seg);
            File.WriteAllText(Path.Combine(folder, "metrics.csv"), csv.ToString());
        }
        if (only == null || only.Contains("wrist")) WristStrip();
        if (only == null || only.Contains("high")) HighStrip();
        if (only == null || only.Contains("sweep")) SweepStrip();
        if (only == null || only.Contains("face")) FaceStrip();
        Debug.Log("[BodyProbe] Done: " + Path.GetFullPath(folder));
    }

    // ---- The arm's join to the glove (user feedback 2026-12-20: "the sleeve comes out of place") ----

    struct ArmStats
    {
        public float flex, side, cuffTurn, cuffBone, kink, gap, hemFromWrist, push, elbowPush, eyeUpper, eyeFore;
    }

    /// <summary>
    /// The sleeve's join to the glove on one side, as the eye sees it: the wrist's bend; the cuff's turn (asked, and the
    /// cuff bone's actual turn); the kink at the hem (angle between the forearm sleeve's axis and the glove cuff's axis);
    /// the gap from the sleeve's end to the cuff's axis segment (SleeveEnd back by the cuff slide); the hem's distance
    /// from the wrist; how far the eye clearance moved the sleeve's end and the elbow (against the same solve without
    /// eyes); each segment's nearest distance to either eye.
    /// </summary>
    static ArmStats Stats(bool right)
    {
        var s = new ArmStats();
        Vector2 bend = arms.Wrist(right);
        s.flex = bend.x;
        s.side = bend.y;
        s.cuffTurn = Quaternion.Angle(Quaternion.identity, hands.CuffTurn(right));
        var glove = right ? hands.RightGlove : hands.LeftGlove;
        var skin = glove != null ? glove.GetComponent<GloveCuff>() : null;
        s.cuffBone = skin != null && skin.Cuff != null ? Quaternion.Angle(Quaternion.identity, skin.Cuff.localRotation) : -1f;
        if (!hands.TryGetWrist(right, out Vector3 wrist, out Quaternion gloveRotation)) return s;
        Vector3 cuffAxis = gloveRotation * hands.CuffTurn(right) * Vector3.forward;
        Vector3 end = arms.End(right), elbow = arms.Elbow(right);
        s.kink = Vector3.Angle(end - elbow, cuffAxis);
        Vector3 sleeveEnd = wrist - cuffAxis * ControllerHands.SleeveEndBack;
        s.gap = ArmRig.SegmentDistance(end, sleeveEnd - cuffAxis * arms.Settings.armCuffSlide, sleeveEnd);
        s.hemFromWrist = Vector3.Distance(end, wrist);
        // The same solve without the eyes.
        float roll = 0f, scale = 1f;
        ArmRig.SolveHand(feet.ShoulderPoint(right), wrist, gloveRotation, feet.transform, right, arms.Settings, ref roll, ref scale,
            Dt, out _, out Vector3 freeElbow, out Vector3 freeEnd, false);
        s.push = Vector3.Distance(freeEnd, end);
        s.elbowPush = Vector3.Distance(freeElbow, elbow);
        s.eyeUpper = s.eyeFore = float.MaxValue;
        foreach (float k in new[] { -ArmRig.EyeHalfSpacing, ArmRig.EyeHalfSpacing })
        {
            Vector3 eyeAt = head.position + head.right * k;
            s.eyeUpper = Mathf.Min(s.eyeUpper, ArmRig.SegmentDistance(eyeAt, arms.Root(right), elbow));
            s.eyeFore = Mathf.Min(s.eyeFore, ArmRig.SegmentDistance(eyeAt, elbow, end));
        }
        return s;
    }

    static string StatsCsv(ArmStats s)
    {
        var c = CultureInfo.InvariantCulture;
        return string.Join(",", s.flex.ToString("0", c), s.side.ToString("0", c), s.cuffTurn.ToString("0", c), s.cuffBone.ToString("0", c),
            s.kink.ToString("0", c), (s.gap * 100f).ToString("0.0", c), (s.hemFromWrist * 100f).ToString("0.0", c),
            (s.push * 100f).ToString("0.0", c), (s.elbowPush * 100f).ToString("0.0", c), s.eyeUpper.ToString("0.000", c), s.eyeFore.ToString("0.000", c));
    }

    const string StatsHeader = "flex,side,cuff_turn,cuff_bone,hem_kink,gap_cm,hem_wrist_cm,eye_push_cm,eye_elbow_cm,eye_upper_m,eye_fore_m";

    /// <summary>
    /// Both hands raised at the face, fingers up (user feedback 2026-12-20: the wrists look broken and the sleeve comes off
    /// the cuff): palms facing each other, facing out (hands up) and facing the face, near and farther, the head level and
    /// 35 degrees down. Per pose an eye frame and a close view of each wrist from outside; per arm the join's numbers
    /// (face.csv).
    /// </summary>
    static void FaceStrip()
    {
        var poses = new (string name, Vector3 at, Vector3 euler)[]
        {
            ("palms in", new Vector3(0.10f, -0.08f, 0.28f), new Vector3(-80f, -10f, 0f)),
            ("palms out", new Vector3(0.14f, -0.06f, 0.30f), new Vector3(-80f, 0f, 90f)),
            ("palms to face", new Vector3(0.10f, -0.10f, 0.28f), new Vector3(-80f, 0f, -90f)),
            ("sweep face key", new Vector3(0.10f, -0.08f, 0.28f), new Vector3(-60f, -30f, 0f)),
            ("palms in, far", new Vector3(0.12f, -0.05f, 0.40f), new Vector3(-75f, -10f, 0f)),
            ("palms in, close", new Vector3(0.09f, -0.10f, 0.22f), new Vector3(-85f, -10f, 0f)),
        };
        var c = CultureInfo.InvariantCulture;
        var log = new StringBuilder("pose,pitch,arm," + StatsHeader + ",cuff_tail_off_axis_m\n");
        var eyeFrames = new List<Texture2D>();
        var staleFrames = new List<Texture2D>();
        var closeFrames = new List<Texture2D>();
        foreach (float pitch in new[] { 0f, 35f })
        {
            var p = new HeadPose { eye = new Vector3(0f, EyeHeight, -0.6f), pitch = pitch, yaw = 0f };
            for (int i = 0; i < 108; i++) Step(p, 0f);
            Vector3 level = p.eye;
            foreach (var (name, at, euler) in poses)
            {
                foreach (bool right in new[] { false, true })
                {
                    float x = right ? 1f : -1f;
                    Vector3 wrist = level + new Vector3(at.x * x, at.y, at.z);
                    Quaternion rotation = Quaternion.Euler(euler.x, euler.y * x, euler.z * x);
                    Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
                    Vector3 offset = new Vector3(hands.WristOffset.x * x, hands.WristOffset.y, hands.WristOffset.z);
                    anchor.SetPositionAndRotation(wrist - rotation * offset, rotation);
                }
                PoseHead(p);
                hands.Refresh();
                for (int i = 0; i < 40; i++) feet.Follow(Dt);
                foreach (bool right in new[] { false, true })
                    log.Append(string.Join(",", name, pitch.ToString("0", c), right ? "right" : "left", StatsCsv(Stats(right)),
                        CuffTailOffAxis(right).ToString("0.000", c))).Append('\n');
                eyeFrames.Add(Render3rd(head.position, head.rotation, FrameW, FrameH, 90f, $"face {name} pitch {pitch:0}", EyeNear));
                bakeSkins = false;
                try { staleFrames.Add(Render3rd(head.position, head.rotation, FrameW, FrameH, 90f, $"face {name} pitch {pitch:0} stale skin", EyeNear)); }
                finally { bakeSkins = true; }
                foreach (bool right in new[] { false, true })
                {
                    // The join as the eye sees it, magnified (from the eye, 40 degrees), and from the side of the forearm,
                    // square to it and to the eye's line.
                    Vector3 hem = arms.End(right);
                    closeFrames.Add(Render3rd(head.position, Quaternion.LookRotation(hem - head.position, head.up), FrameW / 2, FrameH / 2,
                        40f, $"face {name} {(right ? "right" : "left")} eye zoom", EyeNear));
                    Vector3 axis = (hem - arms.Elbow(right)).normalized;
                    Vector3 square = Vector3.Cross(axis, hem - head.position).normalized;
                    if (Vector3.Dot(square, feet.transform.right * (right ? 1f : -1f)) < 0f) square = -square;
                    Vector3 from = hem + square * 0.4f;
                    closeFrames.Add(Render3rd(from, Quaternion.LookRotation(hem - from, Vector3.up), FrameW / 2, FrameH / 2, 40f,
                        $"face {name} {(right ? "right" : "left")} side"));
                }
            }
        }
        SaveStrip(eyeFrames, "face_eye");
        SaveStrip(staleFrames, "face_eye_stale");
        SaveStrip(closeFrames, "face_close");
        File.WriteAllText(Path.Combine(folder, "face.csv"), log.ToString());
        Debug.Log("[BodyProbe] face\n" + log);
    }

    // ---- Head paths ----

    /// <summary>A walking head's natural sway: sideways about 3 cm at the stride rate, bob 1.5 cm, small yaw and roll.</summary>
    static HeadPose Sway(HeadPose p, float t, float amount)
    {
        Quaternion yawFrame = Quaternion.Euler(0f, p.yaw, 0f);
        p.eye += yawFrame * new Vector3(0.03f * Mathf.Sin(2f * Mathf.PI * 0.9f * t), 0.015f * Mathf.Sin(2f * Mathf.PI * 1.8f * t), 0f) * amount;
        p.yaw += 3f * Mathf.Sin(2f * Mathf.PI * 0.9f * t + 0.6f) * amount;
        p.roll += 2f * Mathf.Sin(2f * Mathf.PI * 0.9f * t + 1.2f) * amount;
        return p;
    }

    static IEnumerable<Segment> Scripted()
    {
        // Walk 2 m forward along the plank at 0.5 m/s, looking 50 degrees down, with the sway; then stop.
        Vector3 start = new Vector3(0f, EyeHeight, 0.2f);
        yield return new Segment
        {
            name = "walk", seconds = 6f,
            pose = t =>
            {
                float walkT = Mathf.Clamp(t - 0.5f, 0f, 4f);
                float moving = t > 0.5f && t < 4.5f ? 1f : 0f;
                var p = new HeadPose { eye = start + Vector3.forward * 0.5f * walkT, pitch = 50f, yaw = 0f };
                return Sway(p, t, moving);
            }
        };
        // Stand at the end, turn 90 degrees right in place over 2 s, hold, then side-step 0.4 m to the left (along the new
        // heading's left) at 0.3 m/s, hold. On the slab (z = -1.5), so the turn and the side-step are not over the gap.
        Vector3 spot = new Vector3(0f, EyeHeight, -1.5f);
        yield return new Segment
        {
            name = "turn_side", seconds = 7.5f,
            pose = t =>
            {
                float yaw = 90f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.5f) / 2f));
                float side = 0.4f * Mathf.Clamp01((t - 3.5f) / (0.4f / 0.3f));
                Vector3 left = Quaternion.Euler(0f, yaw, 0f) * Vector3.left;
                var p = new HeadPose { eye = spot + left * side, pitch = 45f, yaw = yaw };
                return Sway(p, t, t > 3.5f && t < 4.85f ? 0.5f : 0f);
            }
        };
        // A real gait (user verdict 2026-12-20): set off over 0.6 s, 0.6 m/s for 3.5 s, slow down over 0.6 s and stand; the
        // head bobs 2.4 cm (peak to peak) once per step of 0.35 m, lowest at each heel strike (every 0.35 m travelled),
        // and sways 2 cm to the stance side once per stride. Steps are the bob's minima.
        Vector3 plankStart = new Vector3(0f, EyeHeight, 0.2f);
        yield return new Segment { name = "walk_real", seconds = 7.5f, pose = t => Gait(plankStart, 0f, 1f, 50f, t, 0.5f, 0.6f, 3.5f, 0.6f, 0.35f) };
        // The same looking almost straight down at the boots (75 degrees), slower (0.4 m/s, 0.3 m steps).
        yield return new Segment { name = "lookdown", seconds = 7f, pose = t => Gait(plankStart, 0f, 1f, 75f, t, 0.5f, 0.4f, 3.5f, 0.6f, 0.30f) };
        // Walking backwards 1 m on the slab at 0.35 m/s (0.3 m steps), looking 45 degrees down.
        yield return new Segment { name = "backward", seconds = 6.5f, pose = t => Gait(new Vector3(0f, EyeHeight, -0.7f), 0f, -1f, 45f, t, 0.5f, 0.35f, 2.2f, 0.6f, 0.30f) };
        // A fast turn: the trainee turns 180 degrees in 0.8 s, holds 2.2 s, and turns back as fast (on the slab, 40 degrees
        // down), the eyes swinging round the body's axis 0.12 m behind them.
        yield return new Segment
        {
            name = "turn180", seconds = 6.5f,
            pose = t =>
            {
                float yaw = 180f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.5f) / 0.8f)) - 180f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 3.5f) / 0.8f));
                Vector3 axis = spot - new Vector3(0f, 0f, 0.12f);
                return new HeadPose { eye = axis + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, 0.12f), pitch = 40f, yaw = yaw };
            }
        };
    }

    /// <summary>
    /// A head walking from `start` along its yaw (`way` 1 forward, -1 backwards): still for `wait` s, speed easing up to
    /// `speed` over `ramp` s, held for `cruise` s, easing down over `ramp` s. The level eye bobs 1.2 cm about its height,
    /// lowest at each multiple of `stepLength` travelled (heel strike), scaled by the speed; it sways 2 cm sideways once per
    /// two steps, toward the stance foot.
    /// </summary>
    static HeadPose Gait(Vector3 start, float yaw, float way, float pitch, float t, float wait, float speed, float cruise, float ramp, float stepLength)
    {
        float d = GaitDistance(t - wait, speed, ramp, cruise);
        float v = GaitSpeed(t - wait, speed, ramp, cruise) / speed;
        Quaternion level = Quaternion.Euler(0f, yaw, 0f);
        float phase = 2f * Mathf.PI * d / stepLength;
        Vector3 eye = start + level * new Vector3(0.02f * v * Mathf.Sin(phase * 0.5f), -0.012f * v * Mathf.Cos(phase), way * d);
        return new HeadPose { eye = eye, pitch = pitch, yaw = yaw + 2f * v * Mathf.Sin(phase * 0.5f + 0.6f), roll = 1.5f * v * Mathf.Sin(phase * 0.5f + 1.2f) };
    }

    static float GaitSpeed(float t, float vmax, float ramp, float cruise)
    {
        if (t <= 0f) return 0f;
        if (t < ramp) return vmax * 0.5f * (1f - Mathf.Cos(Mathf.PI * t / ramp));
        if (t < ramp + cruise) return vmax;
        float u = t - ramp - cruise;
        return u < ramp ? vmax * 0.5f * (1f + Mathf.Cos(Mathf.PI * u / ramp)) : 0f;
    }

    static float GaitDistance(float t, float vmax, float ramp, float cruise)
    {
        if (t <= 0f) return 0f;
        float rampDistance = vmax * ramp * 0.5f;
        if (t < ramp) return vmax * (t * 0.5f - ramp / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * t / ramp));
        if (t < ramp + cruise) return rampDistance + vmax * (t - ramp);
        float u = Mathf.Min(t - ramp - cruise, ramp);
        return rampDistance + vmax * cruise + vmax * (u * 0.5f + ramp / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * u / ramp));
    }

    /// <summary>
    /// Standing on the plank at s = 0.6 looking down, the head swaying 0.18 m to each side at 0.4 Hz with glances of 40
    /// degrees (the headset run at 140-150 s did this): the hips should stay over the boots, no steps.
    /// </summary>
    static Segment Sway()
    {
        Vector3 spot = new Vector3(0f, EyeHeight, 0.6f);
        return new Segment
        {
            name = "sway", seconds = 10f,
            pose = t => new HeadPose { eye = spot + Vector3.right * 0.18f * Mathf.Sin(2f * Mathf.PI * 0.4f * t), pitch = 60f, yaw = 40f * Mathf.Sin(2f * Mathf.PI * 0.15f * t) }
        };
    }

    /// <summary>The headset run's head path, wall 150-180 s (state.csv, 2 Hz, rounded; yaw interpolated the short way).</summary>
    static Segment Recorded()
    {
        if (!File.Exists(Recording)) { Debug.LogWarning("[BodyProbe] no recording " + Recording); return null; }
        var c = CultureInfo.InvariantCulture;
        var rows = new List<(float t, Vector3 eye, float pitch, float yaw)>();
        foreach (var line in File.ReadLines(Recording).Skip(1))
        {
            var f = line.Split(',');
            if (f.Length < 11 || f[2] != "Running") continue;
            float wall = float.Parse(f[0], c);
            if (wall < 150f || wall > 180.3f) continue;
            rows.Add((wall, new Vector3(float.Parse(f[6], c), float.Parse(f[7], c), float.Parse(f[8], c)), float.Parse(f[9], c), float.Parse(f[10], c)));
        }
        if (rows.Count < 2) return null;
        float t0 = rows[0].t;
        return new Segment
        {
            name = "recorded", seconds = rows[rows.Count - 1].t - t0,
            pose = t =>
            {
                float wall = t0 + t;
                int i = 0;
                while (i < rows.Count - 2 && rows[i + 1].t < wall) i++;
                var a = rows[i];
                var b = rows[i + 1];
                float u = Mathf.Clamp01((wall - a.t) / Mathf.Max(1e-3f, b.t - a.t));
                // Smooth between the 2 Hz samples (a cubic ease) so the replay has no velocity steps of its own.
                float k = u * u * (3f - 2f * u);
                return new HeadPose { eye = Vector3.Lerp(a.eye, b.eye, k), pitch = Mathf.Lerp(a.pitch, b.pitch, k), yaw = Mathf.LerpAngle(a.yaw, b.yaw, k) };
            }
        };
    }

    // ---- Driving the body ----

    static void PoseHead(HeadPose p)
    {
        head.SetPositionAndRotation(p.eye, Quaternion.Euler(p.pitch, p.yaw, p.roll));
    }

    /// <summary>Controllers held low and forward, in the frame of the head's level heading (they go with the trainee).</summary>
    static void PoseHands(HeadPose p, float t)
    {
        Quaternion level = Quaternion.Euler(0f, p.yaw, 0f);
        Vector3 eye = p.eye;
        foreach (bool right in new[] { false, true })
        {
            float x = right ? 1f : -1f;
            float swing = 0.03f * Mathf.Sin(2f * Mathf.PI * 0.9f * t + (right ? 0f : Mathf.PI));
            Vector3 wrist = eye + level * new Vector3(0.21f * x, -0.55f, 0.28f + swing);
            Quaternion rotation = level * Quaternion.Euler(30f, -12f * x, 25f * x);
            Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
            Vector3 offset = new Vector3(hands.WristOffset.x * x, hands.WristOffset.y, hands.WristOffset.z);
            anchor.SetPositionAndRotation(wrist - rotation * offset, rotation);
        }
    }

    static void Step(HeadPose p, float t)
    {
        PoseHead(p);
        PoseHands(p, t);
        hands.Refresh();
        feet.Follow(Dt);
    }

    static void RunSegment(Segment seg)
    {
        int frames = Mathf.RoundToInt(seg.seconds / Dt);
        var shots = new HashSet<int>(Enumerable.Range(0, 10).Select(i => Mathf.RoundToInt((i + 0.5f) / 10f * frames)));
        var fpShots = new HashSet<int>(Enumerable.Range(0, 5).Select(i => Mathf.RoundToInt((i + 0.5f) / 5f * frames)));
        var side = new List<Texture2D>();
        var front = new List<Texture2D>();
        var fp = new List<Texture2D>();
        var fpHead = new List<Texture2D>();
        // Settle standing at the first pose for 1.5 s (no shots).
        var first = seg.pose(0f);
        for (int i = 0; i < 108; i++) Step(first, 0f);
        ResetGait();
        Transform legLeft = feet.transform.Find("LegLeft"), legRight = feet.transform.Find("LegRight");
        var c = CultureInfo.InvariantCulture;
        for (int i = 0; i < frames; i++)
        {
            float t = i * Dt;
            var p = seg.pose(t);
            Step(p, t);
            clock += Dt;
            Vector3 hip = feet.transform.position;
            Vector3 l = feet.LeftBoot.position, r = feet.RightBoot.position;
            float bodyYaw = Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(feet.transform.forward, Vector3.up), Vector3.up);
            csv.Append(string.Join(",", seg.name, t.ToString("0.000", c), p.eye.x.ToString("0.000", c), p.eye.y.ToString("0.000", c),
                p.eye.z.ToString("0.000", c), p.pitch.ToString("0.0", c), p.yaw.ToString("0.0", c), hip.x.ToString("0.000", c),
                hip.z.ToString("0.000", c), bodyYaw.ToString("0.0", c), l.x.ToString("0.000", c), l.z.ToString("0.000", c),
                r.x.ToString("0.000", c), r.z.ToString("0.000", c), feet.transform.InverseTransformPoint(l).x.ToString("0.000", c),
                feet.transform.InverseTransformPoint(r).x.ToString("0.000", c), feet.SteppingFoot,
                (legLeft != null ? legLeft.localScale.y : 0f).ToString("0.000", c), (legRight != null ? legRight.localScale.y : 0f).ToString("0.000", c),
                l.y.ToString("0.000", c), r.y.ToString("0.000", c), GaitCsv(p))).Append('\n');
            if (shots.Contains(i))
            {
                // World-fixed views centred on the hips: the side from +x looking along -x, the front from ahead looking back.
                Vector3 centre = new Vector3(hip.x, 0.9f, hip.z);
                side.Add(Render3rd(centre + new Vector3(2.6f, 0.25f, 0f), Quaternion.LookRotation(Vector3.left + Vector3.down * 0.08f), FrameW, FrameH, 40f, $"{seg.name} {t:0.0}s"));
                front.Add(Render3rd(centre + new Vector3(0f, 0.25f, 2.6f), Quaternion.LookRotation(Vector3.back + Vector3.down * 0.08f), FrameW, FrameH, 40f, $"{seg.name} {t:0.0}s"));
            }
            if (fpShots.Contains(i))
            {
                Quaternion look = Quaternion.Euler(60f, p.yaw, 0f);
                fp.Add(Render3rd(head.position, look, FrameW, FrameH, 90f, $"{seg.name} {t:0.0}s eye 60 down"));
                fpHead.Add(Render3rd(head.position, head.rotation, FrameW, FrameH, 96f, $"{seg.name} {t:0.0}s eye where the head looks", EyeNear));
            }
        }
        SaveStrip(side, $"{seg.name}_side");
        SaveStrip(front, $"{seg.name}_front");
        SaveStrip(fp, $"{seg.name}_eye60");
        SaveStrip(fpHead, $"{seg.name}_eyehead");
    }

    // ---- Gait metrics (user headset verdict 2026-12-20: stick legs, boots lagging, wrong step rhythm, torso in view) ----

    const string GaitHeader = "neck_y,travel_speed,travel_x,travel_z,hip_neck_along,boot_mid_along,rear_trail,front_lead,torso_ahead,torso_vis60,torso_vis_head,knee_left,knee_right,bob_locked,bob_low";
    static Vector3 lastNeckFlat, travel;
    static bool gaitStarted;
    static List<(Transform t, Vector3[] v)> torsoMeshes;

    static void ResetGait() { gaitStarted = false; travel = Vector3.zero; }

    /// <summary>The torso's and the hips' mesh vertices (read once; the editor reads meshes not marked readable).</summary>
    static List<(Transform t, Vector3[] v)> TorsoMeshes()
    {
        if (torsoMeshes != null) return torsoMeshes;
        torsoMeshes = new List<(Transform, Vector3[])>();
        foreach (var name in new[] { "Torso", "Hips" })
        {
            var part = feet.transform.Find(name);
            var mesh = part != null ? part.GetComponent<MeshFilter>()?.sharedMesh : null;
            if (mesh != null) torsoMeshes.Add((part, mesh.vertices));
        }
        return torsoMeshes;
    }

    /// <summary>Vertices of the torso and the hips inside a view (vertical fov, aspect w/h), from the eye.</summary>
    static int InView(Vector3 eye, Quaternion look, float vfov, float aspect)
    {
        float ty = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), tx = ty * aspect;
        Quaternion inv = Quaternion.Inverse(look);
        int n = 0;
        foreach (var (t, verts) in TorsoMeshes())
        {
            var m = t.localToWorldMatrix;
            foreach (var v in verts)
            {
                Vector3 q = inv * (m.MultiplyPoint3x4(v) - eye);
                if (q.z > EyeNear && Mathf.Abs(q.y) < q.z * ty && Mathf.Abs(q.x) < q.z * tx) n++;
            }
        }
        return n;
    }

    /// <summary>
    /// Per frame: the level eye's height (the neck's, a nod left out: the bob), the head's travel (smoothed 0.25 s), the hips
    /// against the point under the neck along the head's level heading, the boots against the hips along the travel (their
    /// middle, the rear one, the front one), how far the torso's or hips' foremost vertex is ahead of the eye along the head's
    /// level heading, how many torso and hips vertices the eye sees looking 60 degrees down (the probe's eye frames) and
    /// looking where the head looks (Quest 2's field, about 96 x 96 degrees), and each knee's bend, degrees.
    /// </summary>
    static string GaitCsv(HeadPose p)
    {
        var c = CultureInfo.InvariantCulture;
        Vector3 neck = head.position - head.forward * FeetStandIn.NeckToEyeForward - head.up * FeetStandIn.NeckToEyeUp;
        Vector3 neckFlat = new Vector3(neck.x, 0f, neck.z);
        if (!gaitStarted) { lastNeckFlat = neckFlat; gaitStarted = true; }
        travel = Vector3.Lerp(travel, (neckFlat - lastNeckFlat) / Dt, 1f - Mathf.Exp(-Dt / 0.25f));
        lastNeckFlat = neckFlat;
        Vector3 heading = FeetStandIn.HeadYawForward(head.forward, head.up);
        float speed = travel.magnitude;
        Vector3 way = speed > 0.05f ? travel / speed : heading;
        Vector3 hip = feet.transform.position;
        hip.y = 0f;
        float hipNeck = Vector3.Dot(hip - neckFlat, heading);
        Vector3 l = feet.LeftBoot.position, r = feet.RightBoot.position;
        l.y = r.y = 0f;
        float la = Vector3.Dot(l - hip, way), ra = Vector3.Dot(r - hip, way);
        float ahead = float.MinValue;
        foreach (var (t, verts) in TorsoMeshes())
        {
            var m = t.localToWorldMatrix;
            foreach (var v in verts) ahead = Mathf.Max(ahead, Vector3.Dot(m.MultiplyPoint3x4(v) - head.position, heading));
        }
        int vis60 = InView(head.position, Quaternion.Euler(60f, p.yaw, 0f), 90f, (float)FrameW / FrameH);
        int visHead = InView(head.position, head.rotation, 96f, 1f);
        return string.Join(",", neck.y.ToString("0.0000", c), speed.ToString("0.000", c), way.x.ToString("0.000", c), way.z.ToString("0.000", c),
            hipNeck.ToString("0.000", c), ((la + ra) * 0.5f).ToString("0.000", c), Mathf.Min(la, ra).ToString("0.000", c),
            Mathf.Max(la, ra).ToString("0.000", c), ahead.ToString("0.000", c), vis60, visHead,
            KneeBend("Left").ToString("0.0", c), KneeBend("Right").ToString("0.0", c), feet.BobLocked ? 1 : 0,
            (feet.LastBobLow - feet.GaitClock).ToString("0.000", c));
    }

    /// <summary>A knee's bend, degrees (0: the leg straight; the shin and thigh bones' up axes), 0 without knee bones.</summary>
    static float KneeBend(string side)
    {
        Transform shin = feet.transform.Find("Leg" + side + "Shin"), thigh = feet.transform.Find("Leg" + side + "Thigh");
        return shin != null && thigh != null ? Vector3.Angle(shin.up, thigh.up) : 0f;
    }

    // ---- Wrist ----

    /// <summary>
    /// The arm against ten hand poses (standing at the start spot, head 35 degrees down): first-person frames, a close
    /// side view of the right arm, and per pose the wrist's bend (flexion and side bend, from the forearm's line to the
    /// glove's axis) and the gap from the sleeve's end to the glove's SleeveEnd.
    /// </summary>
    static void WristStrip()
    {
        var p = new HeadPose { eye = new Vector3(0f, EyeHeight, -0.6f), pitch = 35f, yaw = 0f };
        for (int i = 0; i < 108; i++) Step(p, 0f);
        Vector3 level = p.eye;
        // Right wrist pose relative to the level eye (position) and Euler (pitch, yaw, roll) of the glove frame.
        var poses = new (string name, Vector3 at, Vector3 euler)[]
        {
            ("neutral low", new Vector3(0.20f, -0.50f, 0.32f), new Vector3(25f, -10f, 20f)),
            ("palm down", new Vector3(0.20f, -0.45f, 0.35f), new Vector3(15f, -5f, 90f)),
            ("palm up", new Vector3(0.18f, -0.45f, 0.35f), new Vector3(15f, -5f, -80f)),
            ("fingers up", new Vector3(0.22f, -0.35f, 0.30f), new Vector3(-60f, 0f, 0f)),
            ("fingers in", new Vector3(0.15f, -0.40f, 0.35f), new Vector3(10f, -70f, 10f)),
            ("fingers down", new Vector3(0.24f, -0.60f, 0.20f), new Vector3(70f, 0f, 0f)),
            ("watch glance", new Vector3(0.08f, -0.32f, 0.32f), new Vector3(10f, -80f, 80f)),
            ("reach 125%", new Vector3(0.25f, -0.25f, 0.62f), new Vector3(10f, -5f, 10f)),
            ("reach side", new Vector3(0.62f, -0.30f, 0.15f), new Vector3(10f, 70f, 10f)),
            ("near chest", new Vector3(0.12f, -0.42f, 0.18f), new Vector3(0f, -40f, 30f)),
        };
        var eyeFrames = new List<Texture2D>();
        var sideFrames = new List<Texture2D>();
        Debug.Log($"[BodyProbe] wrist start: hips {feet.transform.position} yaw {feet.transform.eulerAngles.y:0.0} head {head.position} shoulder R {feet.ShoulderPoint(true)} L {feet.ShoulderPoint(false)}");
        var log = new StringBuilder("pose,flex,side,twist_hand,gap_cm,shoulder_to_sleeve_end,elbow_x,elbow_y,elbow_z\n");
        var c = CultureInfo.InvariantCulture;
        foreach (var (name, at, euler) in poses)
        {
            foreach (bool right in new[] { false, true })
            {
                float x = right ? 1f : -1f;
                Vector3 wrist = level + new Vector3(at.x * x, at.y, at.z);
                Quaternion rotation = Quaternion.Euler(euler.x, euler.y * x, euler.z * x);
                Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
                Vector3 offset = new Vector3(hands.WristOffset.x * x, hands.WristOffset.y, hands.WristOffset.z);
                anchor.SetPositionAndRotation(wrist - rotation * offset, rotation);
            }
            PoseHead(p);
            hands.Refresh();
            for (int i = 0; i < 30; i++) feet.Follow(Dt);
            hands.TryGetFrame(true, out HandFrame frame);
            Quaternion glove = ControllerHands.GloveRotation(frame);
            Vector3 sleeveEnd = frame.Wrist - frame.Forward * ControllerHands.SleeveEndBack;
            Vector3 fore = arms.End(true) - arms.Elbow(true);
            Vector3 local = Quaternion.Inverse(glove) * fore.normalized;
            float flex = Mathf.Atan2(local.y, local.z) * Mathf.Rad2Deg, sideBend = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float gap = Vector3.Distance(arms.End(true), sleeveEnd);
            float reach = Vector3.Distance(feet.ShoulderPoint(true), sleeveEnd);
            Vector3 e = arms.Elbow(true);
            log.Append(string.Join(",", name, flex.ToString("0", c), sideBend.ToString("0", c), "", (gap * 100f).ToString("0.0", c),
                reach.ToString("0.000", c), e.x.ToString("0.00", c), e.y.ToString("0.00", c), e.z.ToString("0.00", c))).Append('\n');
            eyeFrames.Add(Render3rd(head.position, head.rotation, FrameW, FrameH, 90f, $"{name} flex {flex:0} side {sideBend:0} gap {gap * 100f:0.0}cm"));
            Vector3 shoulder = feet.ShoulderPoint(true);
            sideFrames.Add(Render3rd(shoulder + new Vector3(1.1f, 0.05f, 0.25f), Quaternion.LookRotation(new Vector3(-1f, -0.15f, 0f)), FrameW, FrameH, 50f, name));
        }
        SaveStrip(eyeFrames, "wrist_eye");
        SaveStrip(sideFrames, "wrist_side");
        File.WriteAllText(Path.Combine(folder, "wrist.csv"), log.ToString());
        Debug.Log("[BodyProbe] wrist\n" + log);
    }

    // ---- A moving hand (user feedback 2026-12-19: "the arms fold strangely") ----

    /// <summary>
    /// The right hand (the left mirrored) through the film's hand moves at 72 Hz, eased between key poses relative to the
    /// level eye (head still, 35 degrees down): hanging, the controller grip, palm down, palm up, a reach down to the
    /// pallets, lifting the harness to look at it, a hand at the face, a watch glance, a hand across the body, the grip
    /// again. Per frame the elbows' speed against the hands' (sweep.csv); every 0.4 s a frame from the front right
    /// (sweep_front) and from the eye (sweep_eye). The largest elbow speed and the frames over 1 m/s go to the log.
    /// </summary>
    static void SweepStrip()
    {
        var p = new HeadPose { eye = new Vector3(0f, EyeHeight, -0.6f), pitch = 35f, yaw = 0f };
        for (int i = 0; i < 108; i++) Step(p, 0f);
        Vector3 level = p.eye;
        var keys = new (float t, string name, Vector3 at, Vector3 euler)[]
        {
            (0.0f, "hanging", new Vector3(0.22f, -0.78f, 0.02f), new Vector3(80f, 0f, 10f)),
            (1.0f, "grip", new Vector3(0.20f, -0.50f, 0.30f), new Vector3(25f, -10f, 20f)),
            (2.0f, "palm down", new Vector3(0.20f, -0.50f, 0.30f), new Vector3(15f, -5f, 90f)),
            (2.8f, "palm up", new Vector3(0.20f, -0.50f, 0.30f), new Vector3(15f, -5f, -80f)),
            (3.8f, "reach pallets", new Vector3(0.35f, -0.85f, 0.45f), new Vector3(60f, 10f, 0f)),
            (4.8f, "lift to look", new Vector3(0.15f, -0.30f, 0.40f), new Vector3(-20f, -20f, 0f)),
            (5.8f, "at the face", new Vector3(0.10f, -0.08f, 0.28f), new Vector3(-60f, -30f, 0f)),
            (6.8f, "watch glance", new Vector3(0.08f, -0.32f, 0.32f), new Vector3(10f, -80f, 80f)),
            (7.8f, "across", new Vector3(-0.10f, -0.40f, 0.30f), new Vector3(10f, -60f, 20f)),
            (8.8f, "grip", new Vector3(0.20f, -0.50f, 0.30f), new Vector3(25f, -10f, 20f)),
        };
        var c = CultureInfo.InvariantCulture;
        var log = new StringBuilder("t,key,hand_speed_r,elbow_speed_r,hand_speed_l,elbow_speed_l,elbow_r_x,elbow_r_y,elbow_r_z,wrist_flex_r,wrist_side_r," +
                                    string.Join(",", StatsHeader.Split(',').Select(h => h + "_r")) + "," +
                                    string.Join(",", StatsHeader.Split(',').Select(h => h + "_l")) + "\n");
        var front = new List<Texture2D>();
        var eyeView = new List<Texture2D>();
        int frames = Mathf.RoundToInt(keys[keys.Length - 1].t / Dt);
        Vector3[] lastHand = new Vector3[2], lastElbow = new Vector3[2];
        float worst = 0f, worstAt = 0f;
        int fast = 0;
        for (int f = 0; f <= frames; f++)
        {
            float t = f * Dt;
            int k = 0;
            while (k < keys.Length - 2 && keys[k + 1].t <= t) k++;
            var a = keys[k];
            var b = keys[k + 1];
            float u = Mathf.Clamp01((t - a.t) / (b.t - a.t));
            u = u * u * (3f - 2f * u);
            Vector3 at = Vector3.Lerp(a.at, b.at, u);
            Quaternion turn = Quaternion.Slerp(Quaternion.Euler(a.euler), Quaternion.Euler(b.euler), u);
            Vector3 e = turn.eulerAngles;
            foreach (bool right in new[] { false, true })
            {
                float x = right ? 1f : -1f;
                Vector3 wrist = level + new Vector3(at.x * x, at.y, at.z);
                Quaternion rotation = Quaternion.Euler(e.x, e.y * x, e.z * x);
                Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
                Vector3 offset = new Vector3(hands.WristOffset.x * x, hands.WristOffset.y, hands.WristOffset.z);
                anchor.SetPositionAndRotation(wrist - rotation * offset, rotation);
            }
            PoseHead(p);
            hands.Refresh();
            feet.Follow(Dt);
            float[] handSpeed = new float[2], elbowSpeed = new float[2];
            for (int i = 0; i < 2; i++)
            {
                bool right = i == 1;
                Vector3 hand = arms.Target(right), elbowNow = arms.Elbow(right);
                if (f > 0)
                {
                    handSpeed[i] = Vector3.Distance(hand, lastHand[i]) / Dt;
                    elbowSpeed[i] = Vector3.Distance(elbowNow, lastElbow[i]) / Dt;
                    if (elbowSpeed[i] > worst) { worst = elbowSpeed[i]; worstAt = t; }
                    if (elbowSpeed[i] > 1f) fast++;
                }
                lastHand[i] = hand;
                lastElbow[i] = elbowNow;
            }
            Vector3 er = arms.Elbow(true);
            log.Append(string.Join(",", t.ToString("0.000", c), a.name, handSpeed[1].ToString("0.00", c), elbowSpeed[1].ToString("0.00", c),
                handSpeed[0].ToString("0.00", c), elbowSpeed[0].ToString("0.00", c), er.x.ToString("0.000", c), er.y.ToString("0.000", c),
                er.z.ToString("0.000", c), arms.Wrist(true).x.ToString("0", c), arms.Wrist(true).y.ToString("0", c),
                StatsCsv(Stats(true)), StatsCsv(Stats(false)))).Append('\n');
            if (f % Mathf.RoundToInt(0.4f / Dt) == 0)
            {
                string caption = $"t {t:0.0} {(u < 0.5f ? a.name : b.name)}";
                Vector3 shoulder = feet.ShoulderPoint(true);
                front.Add(Render3rd(shoulder + new Vector3(0.75f, 0.1f, 0.85f), Quaternion.LookRotation(new Vector3(-0.75f, -0.35f, -0.65f)), FrameW, FrameH, 55f, caption));
                eyeView.Add(Render3rd(head.position, head.rotation, FrameW, FrameH, 90f, caption, EyeNear));
            }
        }
        SaveStrip(front, "sweep_front");
        SaveStrip(eyeView, "sweep_eye");
        File.WriteAllText(Path.Combine(folder, "sweep.csv"), log.ToString());
        Debug.Log($"[BodyProbe] sweep: fastest elbow {worst:0.00} m/s at {worstAt:0.00} s, elbow frames over 1 m/s {fast}");
    }

    // ---- Hand above the head, arm far to the side ----

    // The headset's eye camera (CenterEyeAnchor) clips here: body geometry nearer than that is cut open.
    const float EyeNear = RigPlacement.EyeNearClip;

    /// <summary>
    /// Hand poses above the head and at full side reach (harness frames 2026-12-17: a thin dark blade crossed the view):
    /// per pose an eye frame (the headset's near plane, RigPlacement.EyeNearClip), the same frame with only the body and the gloves, and per
    /// body renderer the pixels it covers alone and its nearest vertex to the eye.
    /// </summary>
    static void HighStrip()
    {
        var p = new HeadPose { eye = new Vector3(0f, EyeHeight, -0.6f), pitch = 0f, yaw = 0f };
        for (int i = 0; i < 108; i++) Step(p, 0f);
        Vector3 level = p.eye;
        // Right wrist relative to the level eye and the glove frame's Euler; the left hand mirrored.
        var poses = new (string name, Vector3 at, Vector3 euler)[]
        {
            ("up ahead", new Vector3(0.10f, 0.30f, 0.45f), new Vector3(-30f, 0f, 0f)),
            ("up left (harness swing)", new Vector3(-0.20f, 0.35f, 0.45f), new Vector3(-30f, -20f, 0f)),
            ("overhead", new Vector3(0.10f, 0.45f, 0.15f), new Vector3(-80f, 0f, 0f)),
            ("overhead back", new Vector3(0.15f, 0.40f, -0.05f), new Vector3(-90f, 0f, 0f)),
            ("across the face", new Vector3(-0.15f, 0.05f, 0.25f), new Vector3(0f, -60f, 0f)),
            ("side far", new Vector3(0.65f, -0.10f, 0.05f), new Vector3(0f, 80f, 0f)),
            ("side far high", new Vector3(0.55f, 0.20f, 0.00f), new Vector3(-30f, 80f, 0f)),
            ("side level", new Vector3(0.60f, 0.00f, 0.20f), new Vector3(0f, 60f, 0f)),
            ("side back", new Vector3(0.50f, -0.20f, -0.25f), new Vector3(0f, 110f, 0f)),
        };
        var eyeFrames = new List<Texture2D>();
        var lookFrames = new List<Texture2D>();
        var bodyFrames = new List<Texture2D>();
        var log = new StringBuilder("pose,view,renderer,pixels,nearest_m,within_near\n");
        var c = CultureInfo.InvariantCulture;
        var bodyRenderers = feet.GetComponentsInChildren<MeshRenderer>(true).ToList();
        foreach (var (name, at, euler) in poses)
        {
            foreach (bool right in new[] { false, true })
            {
                float x = right ? 1f : -1f;
                Vector3 wrist = level + new Vector3(at.x * x, at.y, at.z);
                Quaternion rotation = Quaternion.Euler(euler.x, euler.y * x, euler.z * x);
                Transform anchor = right ? hands.RightAnchor : hands.LeftAnchor;
                Vector3 offset = new Vector3(hands.WristOffset.x * x, hands.WristOffset.y, hands.WristOffset.z);
                anchor.SetPositionAndRotation(wrist - rotation * offset, rotation);
            }
            PoseHead(p);
            hands.Refresh();
            for (int i = 0; i < 60; i++) feet.Follow(Dt);
            Vector3 handAt = level + new Vector3(at.x, at.y, at.z);
            var views = new[] { ("level", head.rotation), ("at hand", Quaternion.LookRotation(handAt - head.position)) };
            foreach (var (view, look) in views)
            {
                var frame = Render3rd(head.position, look, FrameW, FrameH, 90f, $"{name} ({view})", EyeNear);
                if (view == "level") eyeFrames.Add(frame); else lookFrames.Add(frame);
                foreach (var r in bodyRenderers)
                {
                    if (!r.gameObject.activeInHierarchy || !r.enabled) continue;
                    int pixels = CoveredPixels(new List<Renderer> { r }, head.position, look);
                    float nearest = Nearest(r, head.position, out int within);
                    if (pixels > 0 || within > 0 || nearest < 0.2f)
                        log.Append(string.Join(",", name, view, r.name, pixels, nearest.ToString("0.000", c), within)).Append('\n');
                }
            }
            bodyFrames.Add(RenderOnly(bodyRenderers.Cast<Renderer>().Concat(GloveRenderers()).ToList(), head.position,
                Quaternion.LookRotation(handAt - head.position), out _));
        }
        SaveStrip(eyeFrames, "high_eye");
        SaveStrip(lookFrames, "high_eye_at_hand");
        SaveStrip(bodyFrames, "high_body_only");
        File.WriteAllText(Path.Combine(folder, "high.csv"), log.ToString());
        Debug.Log("[BodyProbe] high\n" + log);
    }

    static IEnumerable<Renderer> GloveRenderers()
    {
        foreach (var g in new[] { hands.LeftGlove, hands.RightGlove })
            if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>()) yield return r;
    }

    /// <summary>Nearest vertex of a renderer's mesh to the eye, metres, and how many lie inside the eye's near plane.</summary>
    static float Nearest(MeshRenderer r, Vector3 eye, out int within)
    {
        within = 0;
        var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null) return float.MaxValue;   // the editor reads meshes that are not marked readable
        var m = r.localToWorldMatrix;
        float best = float.MaxValue;
        foreach (var v in mesh.vertices)
        {
            float d = Vector3.Distance(m.MultiplyPoint3x4(v), eye);
            if (d < EyeNear) within++;
            if (d < best) best = d;
        }
        return best;
    }

    static readonly Color Key = new Color(1f, 0f, 1f);

    /// <summary>Only these renderers, on a magenta background (the headset's near plane).</summary>
    static Texture2D RenderOnly(List<Renderer> only, Vector3 position, Quaternion rotation, out int covered)
    {
        var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(r => r.enabled).ToList();
        var keep = new HashSet<Renderer>(only);
        foreach (var r in all) if (!keep.Contains(r)) r.enabled = false;
        Texture2D tex;
        try { tex = Render(position, rotation, FrameW, FrameH, 90f, null, EyeNear, Key); }
        finally { foreach (var r in all) r.enabled = true; }
        covered = 0;
        foreach (var px in tex.GetPixels32())
            if (Mathf.Abs(px.r - 255) + px.g + Mathf.Abs(px.b - 255) > 30) covered++;
        return tex;
    }

    static int CoveredPixels(List<Renderer> only, Vector3 position, Quaternion rotation)
    {
        var tex = RenderOnly(only, position, rotation, out int covered);
        Object.DestroyImmediate(tex);
        return covered;
    }

    // ---- Rendering ----

    static List<Renderer> clutter;

    /// <summary>
    /// Third-person views: the moving props (vans, the truck under the plank, people, birds), placed where the builder left
    /// them, stand in front of the side camera; every non-static renderer that is not the body, the hands or the plank
    /// is switched off for these views and back on after.
    /// </summary>
    static void HideClutter(bool hide)
    {
        if (clutter == null)
        {
            var keep = new HashSet<Transform>();
            foreach (var root in new[] { feet.transform, hands.transform, hands.LeftGlove, hands.RightGlove })
                if (root != null) foreach (var t in root.GetComponentsInChildren<Transform>(true)) keep.Add(t);
            var watch = Object.FindFirstObjectByType<Wristwatch>(FindObjectsInactive.Include);
            if (watch != null) foreach (var t in watch.GetComponentsInChildren<Transform>(true)) keep.Add(t);
            clutter = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r.enabled && !keep.Contains(r.transform) && !r.gameObject.isStatic && r.GetComponent<PlankMotion>() == null).ToList();
        }
        foreach (var r in clutter) if (r != null) r.enabled = !hide;
    }

    static Texture2D Render3rd(Vector3 position, Quaternion rotation, int width, int height, float fov, string caption, float near = 0.03f)
    {
        HideClutter(true);
        try { return Render(position, rotation, width, height, fov, caption, near); }
        finally { HideClutter(false); }
    }

    /// <summary>
    /// Off for the stale comparison frames: skinned meshes are drawn as they were last skinned by the player loop.
    /// A batch-mode editor method runs no player loop, so no SkinnedMeshRenderer is re-skinned between the probe's
    /// renders (the glove cuffs, GloveCuff, drew unturned: probe frames up to cuff4, 2026-12-20). In the game
    /// PostLateUpdate.UpdateAllSkinnedMeshes skins them after every LateUpdate, so the probe draws each skinned renderer
    /// from a CPU bake of its current bones instead (the same pose the headset shows).
    /// </summary>
    static bool bakeSkins = true;

    static Texture2D Render(Vector3 position, Quaternion rotation, int width, int height, float fov = 90f, string caption = null,
        float near = 0.03f, Color? background = null)
    {
        if (!bakeSkins) return RenderNow(position, rotation, width, height, fov, caption, near, background);
        var baked = new List<(SkinnedMeshRenderer skin, GameObject copy, Mesh mesh)>();
        foreach (var skin in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!skin.enabled || skin.sharedMesh == null) continue;
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            var copy = new GameObject("BodyProbeBaked");
            copy.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
            copy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = copy.AddComponent<MeshRenderer>();
            r.sharedMaterials = skin.sharedMaterials;
            r.shadowCastingMode = skin.shadowCastingMode;
            r.receiveShadows = skin.receiveShadows;
            skin.enabled = false;
            baked.Add((skin, copy, mesh));
        }
        try { return RenderNow(position, rotation, width, height, fov, caption, near, background); }
        finally
        {
            foreach (var (skin, copy, mesh) in baked)
            {
                skin.enabled = true;
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(mesh);
            }
        }
    }

    /// <summary>
    /// The glove cuff's tail as skinned now (CPU bake): its vertices past SleeveEnd + 2 cm (inside the sleeve), their
    /// largest distance from the forearm sleeve's axis line, metres. The sleeve's hem lip is 0.035 m round its axis.
    /// </summary>
    static float CuffTailOffAxis(bool right)
    {
        var glove = right ? hands.RightGlove : hands.LeftGlove;
        if (glove == null) return -1f;
        Vector3 a = arms.Elbow(right), b = arms.End(right);
        Vector3 axis = (b - a).normalized;
        float worst = -1f;
        foreach (var skin in glove.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (skin.sharedMesh == null || skin.sharedMesh.bindposes.Length == 0) continue;
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            Matrix4x4 toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            Matrix4x4 toGlove = skin.sharedMesh.bindposes[0];
            Vector3[] rest = skin.sharedMesh.vertices, now = mesh.vertices;
            for (int v = 0; v < rest.Length && v < now.Length; v++)
            {
                if (toGlove.MultiplyPoint3x4(rest[v]).z > -ControllerHands.SleeveEndBack - 0.02f) continue;
                Vector3 p = toWorld.MultiplyPoint3x4(now[v]);
                worst = Mathf.Max(worst, Vector3.Cross(p - a, axis).magnitude);
            }
            Object.DestroyImmediate(mesh);
        }
        return worst;
    }

    static Texture2D RenderNow(Vector3 position, Quaternion rotation, int width, int height, float fov, string caption,
        float near, Color? background)
    {
        var go = new GameObject("BodyProbeCamera");
        var camera = go.AddComponent<Camera>();
        go.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = fov;
        camera.nearClipPlane = near;
        camera.farClipPlane = 300f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = background ?? RenderSettings.fogColor;
        var rt = new RenderTexture(width, height, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        camera.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
        if (caption != null) Debug.Log($"[BodyProbe] frame: {caption}");
        return texture;
    }

    /// <summary>Frames side by side with a 4 px dark gap, one PNG.</summary>
    static void SaveStrip(List<Texture2D> frames, string name)
    {
        if (frames.Count == 0) return;
        int gap = 4;
        int w = frames.Sum(f => f.width) + gap * (frames.Count - 1), h = frames.Max(f => f.height);
        var strip = new Texture2D(w, h, TextureFormat.RGB24, false);
        var fill = Enumerable.Repeat(new Color32(20, 20, 20, 255), w * h).ToArray();
        strip.SetPixels32(fill);
        int x = 0;
        foreach (var f in frames)
        {
            strip.SetPixels(x, 0, f.width, f.height, f.GetPixels());
            x += f.width + gap;
            Object.DestroyImmediate(f);
        }
        strip.Apply();
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), strip.EncodeToPNG());
        Object.DestroyImmediate(strip);
    }
}
