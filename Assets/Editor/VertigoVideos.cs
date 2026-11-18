// Renders the vertigo variants (package 8) as frame sequences for the comparison videos: one fixed camera path on
// the middle of the plank (look ahead, tilt down past 45 degrees, hold, lift), the same for every variant, on a fixed
// 30 fps time step, with VertigoEffect stepped by hand. Tools/pipeline.sh video encodes the frames with ffmpeg into
// Logs/video/vertigo_<letter>_<name>.mp4.
// Run with: Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod VertigoVideos.Run
// RunDarkFog renders the DarkFog variant and the same look-around path without it (darkfog_on, darkfog_off).
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class VertigoVideos
{
    const string OutputFolder = "Logs/video";
    const int Width = 1280, Height = 720, Fps = 30;
    const float Seconds = 14f;
    const float VerticalFov = 75f;   // about the Quest's per-eye vertical field
    const float EyeHeight = 1.65f;
    const float PlankZ = 3f;         // the middle of the plank (the gap is 6 m)

    public static readonly (VertigoVariant variant, string file)[] Variants =
    {
        (VertigoVariant.Stretch, "vertigo_a_stretch"),
        (VertigoVariant.Drop, "vertigo_b_drop"),
        (VertigoVariant.DollyZoom, "vertigo_c_dolly"),
        (VertigoVariant.None, "vertigo_e_none"),
    };

    /// <summary>
    /// The camera's gaze below the horizon at time t, degrees: ahead (10) for 1.5 s, down to 65 over 2 s, held 6 s,
    /// up to 25 (above the 30-degree release) over 1.5 s, held to the end so the way back shows.
    /// </summary>
    public static float Pitch(float t)
    {
        float Ease(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
        if (t < 1.5f) return 10f;
        if (t < 3.5f) return Mathf.Lerp(10f, 65f, Ease(1.5f, 3.5f, t));
        if (t < 9.5f) return 65f;
        if (t < 11f) return Mathf.Lerp(65f, 25f, Ease(9.5f, 11f, t));
        return 25f;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Random.InitState(1234);
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        var vertigo = Object.FindFirstObjectByType<VertigoEffect>();
        if (vertigo == null) { Debug.LogError("[VertigoVideos] No VertigoEffect in the scene."); return; }
        var settings = vertigo.Settings;
        var original = settings.vertigoVariant;
        Shader.SetGlobalVector(VertigoEffect.AreaId, new Vector4(0f, settings.gapWidth / 2f, settings.vertigoAreaInner, settings.vertigoAreaOuter));
        vertigo.WidenCullingBounds();

        // Plank top under the eye; the boots and legs stand there, as the trainee would see them.
        float plankTop = settings.plankThickness;
        Vector3 eye = new Vector3(0f, plankTop + EyeHeight, PlankZ);
        var feet = Object.FindFirstObjectByType<FeetStandIn>();
        if (feet != null)
        {
            feet.transform.SetPositionAndRotation(new Vector3(0f, plankTop, PlankZ - 0.12f), Quaternion.identity);
            feet.PoseLegs(EyeHeight);
        }

        var go = new GameObject("VertigoVideoCamera");
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = VerticalFov;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 450f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = RenderSettings.fogColor;
        var rt = new RenderTexture(Width, Height, 24);
        camera.targetTexture = rt;
        var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        go.transform.SetPositionAndRotation(eye, Quaternion.Euler(10f, 0f, 0f));
        camera.Render();   // warm-up: shaders still compiling on the first render

        try
        {
            foreach (var (variant, file) in Variants)
            {
                settings.vertigoVariant = variant;
                vertigo.ResetEffect();
                string folder = Path.Combine(OutputFolder, "frames_" + file);
                if (Directory.Exists(folder)) foreach (var old in Directory.GetFiles(folder, "f*.png")) File.Delete(old);
                Directory.CreateDirectory(folder);
                int frames = Mathf.RoundToInt(Seconds * Fps);
                float peak = 0f;
                for (int i = 0; i < frames; i++)
                {
                    float t = i / (float)Fps;
                    float pitch = Pitch(t);
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, 0f, 0f));
                    vertigo.Step(1f / Fps, pitch, true, eye);
                    peak = Mathf.Max(peak, vertigo.Progress);
                    camera.Render();
                    RenderTexture.active = rt;
                    texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    texture.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(folder, $"f{i:0000}.png"), texture.EncodeToPNG());
                    if (i % 60 == 0)
                        Debug.Log($"[VertigoVideos] {file} t {t:0.0} pitch {pitch:0} progress {vertigo.Progress:0.00} street y {VertigoEffect.Deform(new Vector3(0f, -9f, PlankZ)).y:0.00} street x8 {VertigoEffect.Deform(new Vector3(8f, -9f, PlankZ)).x:0.00}");
                }
                Debug.Log($"[VertigoVideos] {file}: {frames} frames, peak progress {peak:0.00}");
            }
        }
        finally
        {
            settings.vertigoVariant = original;
            vertigo.ResetEffect();
            camera.targetTexture = null;
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
        Debug.Log("[VertigoVideos] Done: " + Path.GetFullPath(OutputFolder));
    }

    /// <summary>Look-around path for the dark fog, (pitch, yaw) at time t: ahead, down, left, right, back, down.</summary>
    static (float pitch, float yaw) LookAround(float t)
    {
        (float t, float pitch, float yaw)[] keys =
        {
            (0f, 10f, 0f), (2f, 10f, 0f), (4f, 65f, 0f), (7f, 65f, 0f), (9f, 15f, -70f), (11f, 15f, 70f),
            (13.5f, 10f, 160f), (16f, 10f, 0f), (18f, 65f, 0f), (21f, 65f, 0f),
        };
        for (int i = 1; i < keys.Length; i++)
        {
            if (t > keys[i].t) continue;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(keys[i - 1].t, keys[i].t, t));
            return (Mathf.Lerp(keys[i - 1].pitch, keys[i].pitch, u), Mathf.Lerp(keys[i - 1].yaw, keys[i].yaw, u));
        }
        return (keys[keys.Length - 1].pitch, keys[keys.Length - 1].yaw);
    }

    public static void RunDarkFog()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        Random.InitState(1234);
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None)) traffic.Prewarm();
        var effects = Object.FindFirstObjectByType<SceneEffects>();
        if (effects == null || effects.Settings == null) { Debug.LogError("[VertigoVideos] No SceneEffects with settings."); return; }
        var settings = effects.Settings;
        float plankTop = settings.plankThickness;
        Vector3 eye = new Vector3(0f, plankTop + EyeHeight, PlankZ);
        var feet = Object.FindFirstObjectByType<FeetStandIn>();
        if (feet != null)
        {
            feet.transform.SetPositionAndRotation(new Vector3(0f, plankTop, PlankZ - 0.12f), Quaternion.identity);
            feet.PoseLegs(EyeHeight);
        }
        var go = new GameObject("DarkFogVideoCamera");
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = VerticalFov;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 450f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        var rt = new RenderTexture(Width, Height, 24);
        camera.targetTexture = rt;
        var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        effects.ResetEffects();
        camera.backgroundColor = RenderSettings.fogColor;
        go.transform.SetPositionAndRotation(eye, Quaternion.Euler(10f, 0f, 0f));
        camera.Render();
        const float seconds = 21f, bpm = 110f;
        try
        {
            foreach (bool on in new[] { true, false })
            {
                string file = on ? "darkfog_on" : "darkfog_off";
                string folder = Path.Combine(OutputFolder, "frames_" + file);
                if (Directory.Exists(folder)) foreach (var old in Directory.GetFiles(folder, "f*.png")) File.Delete(old);
                Directory.CreateDirectory(folder);
                int frames = Mathf.RoundToInt(seconds * Fps);
                for (int i = 0; i < frames; i++)
                {
                    float t = i / (float)Fps;
                    var (pitch, yaw) = LookAround(t);
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                    // Dark over the first 5 s (in the film: from `step_on` to `jolt`), the heartbeat at 110 bpm.
                    float amount = on ? Mathf.SmoothStep(0f, 1f, t / 5f) : 0f;
                    float sinceBeat = t % (60f / bpm);
                    float pulse = SceneEffects.BeatPulse(sinceBeat, settings.darkFogPulseAttack, settings.darkFogPulseRelease);
                    effects.SetDarkness(amount, pulse * amount);
                    camera.backgroundColor = RenderSettings.fogColor;
                    camera.Render();
                    RenderTexture.active = rt;
                    texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    texture.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(folder, $"f{i:0000}.png"), texture.EncodeToPNG());
                }
                Debug.Log($"[VertigoVideos] {file}: {frames} frames");
            }
        }
        finally
        {
            effects.SetDarkness(0f, 0f);
            camera.targetTexture = null;
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
        Debug.Log("[VertigoVideos] Done: " + Path.GetFullPath(OutputFolder));
    }
}
