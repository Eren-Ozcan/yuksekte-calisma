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
                                "stepping,leg_left,leg_right,boot_left_y,boot_right_y\n");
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
        Debug.Log("[BodyProbe] Done: " + Path.GetFullPath(folder));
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
        // Settle standing at the first pose for 1.5 s (no shots).
        var first = seg.pose(0f);
        for (int i = 0; i < 108; i++) Step(first, 0f);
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
                l.y.ToString("0.000", c), r.y.ToString("0.000", c))).Append('\n');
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
            }
        }
        SaveStrip(side, $"{seg.name}_side");
        SaveStrip(front, $"{seg.name}_front");
        SaveStrip(fp, $"{seg.name}_eye60");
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

    static Texture2D Render(Vector3 position, Quaternion rotation, int width, int height, float fov = 90f, string caption = null,
        float near = 0.03f, Color? background = null)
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
