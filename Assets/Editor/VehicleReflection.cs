// Cheap environment reflection for the vehicles' paint and glass (gap study 2026-12-18, section 2.1: without it the
// glass renders near black and roofs one flat value). The vehicle materials use WorkingAtHeight/Simple Lit Vertigo
// Vehicle, which adds one sample of a small static cubemap with Fresnel to the plain shader's forward pass. Nothing else
// in the scene changes: no skybox, no reflection probe, no Lighting-settings environment.
// The one switch is VehicleKit.EnvironmentReflection; off, the next scene build puts the vehicles back on the plain shader.
// A batch run can override it with -vehicleReflection off (e.g. -executeMethod Pipeline.Scene -vehicleReflection off).
// The cubemap is captured once from the street (Capture) and kept as an asset; rerun Capture after a big change to the
// street or the lighting:
//   Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod VehicleReflection.Capture -logFile Logs/VehicleReflection.log
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class VehicleReflection
{
    public const string ShaderName = "WorkingAtHeight/Simple Lit Vertigo Vehicle";
    public const string PlainShaderName = "WorkingAtHeight/Simple Lit Vertigo";
    public const string CubemapPath = "Assets/Materials/Site/Generated/VehicleEnvironment.png";
    public const string CubeProperty = "_VehicleEnvCube";

    /// <summary>Cubemap face size in pixels (128: about 3 degrees a texel; paint samples mip 1-2 anyway).</summary>
    public const int FaceSize = 128;
    /// <summary>
    /// Where the street is captured from: the middle of the plank street (z = gapWidth / 2 = 3, between the two frames)
    /// under the trainee, at roof height. The cars nearest the eye drive and park here; the main-road cars, farther
    /// off, reflect the same narrow street, which is too small to tell at their distance.
    /// </summary>
    public static readonly Vector3 CapturePoint = new Vector3(0f, -7.7f, 3f);
    // Overcast sky (sRGB): the fog colour at the horizon, about three times brighter (linear) at the zenith.
    static readonly Color Zenith = new Color(0.82f, 0.85f, 0.89f);

    /// <summary>
    /// Puts a vehicle material on the reflecting shader with the captured cubemap when the switch is on and the cubemap
    /// exists; otherwise on the plain shader, with the cubemap entry removed so the material is as it was before.
    /// </summary>
    public static void Apply(Material material)
    {
        if (material == null) return;
        ReadCommandLine();
        // URP SimpleLit reads _SpecularHighlights as SimpleLitGUI.SpecularSource: 0 = specular colour, 1 = no specular.
        // The vehicle builders wrote 1 meaning "on", so URP's material validation stripped _SPECULAR_COLOR and
        // _GLOSSINESS_FROM_BASE_ALPHA on save and vehicles never had a highlight (found 2026-12-18). Vehicles only: the
        // other palettes keep their look until it is checked for them.
        // With smoothness from the base alpha, URP's validation copies _Smoothness into _BaseColor.a (seen 2026-12-18:
        // 0.5, which halved surfaceData.alpha and switched the reflection term off). 1 keeps the texture's alpha as is.
        material.SetFloat("_Smoothness", 1f);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_SpecularHighlights", 0f);
        material.EnableKeyword("_SPECULAR_COLOR");
        material.EnableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
        var shader = Shader.Find(ShaderName);
        if (VehicleKit.EnvironmentReflection && cube != null && shader != null)
        {
            if (material.shader != shader) material.shader = shader;
            material.SetTexture(CubeProperty, cube);
        }
        else
        {
            var plain = Shader.Find(PlainShaderName);
            if (material.shader != plain) material.shader = plain;
            RemoveSavedTexture(material, CubeProperty);
            if (VehicleKit.EnvironmentReflection && cube == null && !warnedMissing)
            {
                warnedMissing = true;
                Debug.LogWarning("[VehicleReflection] No cubemap at " + CubemapPath + ": vehicles stay on the plain shader. Run VehicleReflection.Capture.");
            }
        }
        EditorUtility.SetDirty(material);
    }

    static bool warnedMissing, commandLineRead;

    /// <summary>A batch run may override the switch with -vehicleReflection off|on (for A/B builds; the default stays in VehicleKit).</summary>
    static void ReadCommandLine()
    {
        if (commandLineRead) return;
        commandLineRead = true;
        var args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "-vehicleReflection");
        if (at < 0 || at + 1 >= args.Length) return;
        VehicleKit.EnvironmentReflection = args[at + 1].ToLowerInvariant() != "off";
        Debug.Log("[VehicleReflection] -vehicleReflection " + args[at + 1] + ": switch " + (VehicleKit.EnvironmentReflection ? "on" : "off"));
    }

    /// <summary>Unity keeps a property the material's current shader no longer has; drop it.</summary>
    static void RemoveSavedTexture(Material material, string name)
    {
        var so = new SerializedObject(material);
        var textures = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (textures == null) return;
        for (int i = textures.arraySize - 1; i >= 0; i--)
            if (textures.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == name)
                textures.DeleteArrayElementAtIndex(i);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// Renders the street around <see cref="CapturePoint"/> into the six faces of a cubemap (vehicles and their
    /// shadows hidden), replaces the empty background with an overcast sky gradient, and writes a 6 x 1 strip
    /// (+X, -X, +Y, -Y, +Z, -Z) imported as a cubemap with glossy (specular) mips. Opens Site.unity; does not save it.
    /// </summary>
    public static void Capture()
    {
        EditorSceneManager.OpenScene(SiteGreyboxBuilder.ScenePath, OpenSceneMode.Single);
        var hidden = new List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var m = r.sharedMaterial;
            if (!r.enabled || m == null) continue;
            if (m.name.StartsWith("Vehicle") || m.name.StartsWith("CarShadow")) { r.enabled = false; hidden.Add(r); }
        }
        const int render = FaceSize * 2;   // rendered at twice the size and box-filtered down
        var faces = new (Vector3 forward, Vector3 up)[]
        {
            (Vector3.right, Vector3.up), (Vector3.left, Vector3.up), (Vector3.up, Vector3.back),
            (Vector3.down, Vector3.forward), (Vector3.forward, Vector3.up), (Vector3.back, Vector3.up),
        };
        var strip = new Texture2D(FaceSize * 6, FaceSize, TextureFormat.RGB24, false);
        Color horizon = RenderSettings.fogColor;
        Color sentinel = new Color(1f, 0f, 1f);
        int skyTexels = 0;
        try
        {
            RenderFace(CapturePoint, Quaternion.identity, render, sentinel);   // warm-up: shaders may still be compiling
            for (int f = 0; f < 6; f++)
            {
                var rotation = Quaternion.LookRotation(faces[f].forward, faces[f].up);
                var pixels = RenderFace(CapturePoint, rotation, render, sentinel);
                for (int y = 0; y < FaceSize; y++)
                    for (int x = 0; x < FaceSize; x++)
                    {
                        Color sum = Color.black;
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++)
                            {
                                int sx = x * 2 + dx, sy = y * 2 + dy;
                                Color c = pixels[sy * render + sx];
                                if (c.r > 0.9f && c.g < 0.1f && c.b > 0.9f)
                                {
                                    // Background: the sky in this pixel's direction (rows run bottom-up, as rendered).
                                    float u = (sx + 0.5f) / render * 2f - 1f, v = (sy + 0.5f) / render * 2f - 1f;
                                    Vector3 dir = (rotation * new Vector3(u, v, 1f)).normalized;
                                    c = Color.Lerp(horizon, Zenith, Mathf.Sqrt(Mathf.Clamp01(dir.y)));
                                    skyTexels++;
                                }
                                sum += c;
                            }
                        strip.SetPixel(f * FaceSize + x, y, sum * 0.25f);
                    }
            }
        }
        finally
        {
            foreach (var r in hidden) if (r != null) r.enabled = true;
        }
        strip.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(CubemapPath));
        File.WriteAllBytes(CubemapPath, strip.EncodeToPNG());
        Object.DestroyImmediate(strip);
        AssetDatabase.ImportAsset(CubemapPath, ImportAssetOptions.ForceUpdate);
        ConfigureCubemap();
        Debug.Log($"[VehicleReflection] Captured {CubemapPath} from {CapturePoint}: 6 x {FaceSize} px, {hidden.Count} vehicle renderers hidden, " +
                  $"{skyTexels * 100f / (6f * render * render):0.0} % sky");
    }

    static Color[] RenderFace(Vector3 position, Quaternion rotation, int size, Color background)
    {
        var go = new GameObject("CubeCaptureCamera");
        var camera = go.AddComponent<Camera>();
        go.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = 90f;
        camera.aspect = 1f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 450f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = background;
        var rt = new RenderTexture(size, size, 24);
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        var pixels = texture.GetPixels();
        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
        return pixels;
    }

    /// <summary>Cubemap import: glossy mips, trilinear, ASTC 6x6 on Quest like the other site textures.</summary>
    public static void ConfigureCubemap()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(CubemapPath);
        if (importer == null) return;
        importer.textureType = TextureImporterType.Default;
        importer.textureShape = TextureImporterShape.TextureCube;
        importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
        importer.SetTextureSettings(settings);
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 1024;   // the strip is 768 wide; a smaller limit would shrink it before the faces are cut
        importer.textureCompression = TextureImporterCompression.Compressed;
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 1024;
        android.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    /// <summary>
    /// Cost of the term, logged as [VehicleReflection] lines: the forward pass program (all stages) of the vehicle keyword set
    /// compiled for Vulkan / Android with the plain and the vehicle shader (program size and texture bindings; an
    /// editor proxy, not a Quest GPU timing), and the cubemap's size on Quest (computed from its ASTC import).
    /// </summary>
    public static void LogCost()
    {
        // The vehicle materials' own keywords as saved (URP's validation strips the specular ones, see the shader) plus
        // the scene's linear fog.
        var keywordList = new List<string> { "FOG_LINEAR" };
        var palette = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Site/VehiclePalette.mat");
        if (palette != null) keywordList.AddRange(palette.shaderKeywords);
        string[] keywords = keywordList.ToArray();
        foreach (var name in new[] { PlainShaderName, ShaderName })
        {
            var shader = Shader.Find(name);
            if (shader == null) { Debug.LogError("[VehicleReflection] No shader " + name); continue; }
            var data = ShaderUtil.GetShaderData(shader);
            var sub = data.GetSerializedSubshader(0);
            ShaderData.Pass forward = null;
            for (int p = 0; p < sub.PassCount; p++)
                if (sub.GetPass(p).Name == "ForwardLit") { forward = sub.GetPass(p); break; }
            if (forward == null) { Debug.LogError("[VehicleReflection] No ForwardLit pass in " + name); continue; }
            // The Quest's single-pass stereo (multiview) variant must compile too.
            var stereoKeywords = new List<string>(keywords) { "STEREO_MULTIVIEW_ON" }.ToArray();
            var stereo = forward.CompileVariant(ShaderType.Vertex, stereoKeywords, ShaderCompilerPlatform.Vulkan, BuildTarget.Android);
            Debug.Log($"[VehicleReflection] cost {name} ForwardLit with STEREO_MULTIVIEW_ON: compiled {stereo.Success}, {stereo.ShaderData?.Length ?? 0} bytes");
            if (!stereo.Success) foreach (var m in stereo.Messages) Debug.LogError($"[VehicleReflection] {name} stereo: {m.message}");
            // On Vulkan the Vertex program holds every stage.
            var info = forward.CompileVariant(ShaderType.Vertex, keywords, ShaderCompilerPlatform.Vulkan, BuildTarget.Android);
            if (!info.Success)
            {
                foreach (var m in info.Messages) Debug.LogError($"[VehicleReflection] {name}: {m.message}");
                continue;
            }
            // The blob is Unity's packed program (no plain SPIR-V module to count instructions in): its size is the proxy.
            Debug.Log($"[VehicleReflection] cost {name} ForwardLit (Vulkan, Android, keywords {string.Join(" ", keywords)}): " +
                      $"{info.ShaderData.Length} bytes, {info.TextureBindings.Length} texture bindings");
        }
        // Player variants: the last APK (2026-12-17) shipped 512 ForwardLit variants of the plain shader. The vehicle
        // shader adds the multi_compile variants of its material keyword sets only; count the sets to estimate it.
        var plainSets = new HashSet<string>();
        var vehicleSets = new HashSet<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m == null || m.shader == null) continue;
            var keys = new List<string>(m.shaderKeywords);
            keys.Sort();
            string set = string.Join(" ", keys);
            if (m.shader.name == PlainShaderName) plainSets.Add(set);
            else if (m.shader.name == ShaderName) vehicleSets.Add(set);
        }
        Debug.Log($"[VehicleReflection] cost keyword sets under Assets/Materials: plain shader {plainSets.Count}, vehicle shader {vehicleSets.Count} " +
                  $"({string.Join(" | ", vehicleSets)}); the vehicle set is also used on the plain shader: {plainSets.Overlaps(vehicleSets)}");
        var importer = (TextureImporter)AssetImporter.GetAtPath(CubemapPath);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
        if (importer != null && cube != null)
        {
            var android = importer.GetPlatformTextureSettings("Android");
            // ASTC 6x6: 16 bytes per 6 x 6 block, every mip of every face.
            long bytes = 0;
            for (int s = cube.width; s >= 1; s /= 2) bytes += 6L * ((s + 5) / 6) * ((s + 5) / 6) * 16;
            Debug.Log($"[VehicleReflection] cost cubemap {cube.width} px a face, {cube.mipmapCount} mips; Android {android.format}: {bytes / 1024f:0.0} KB " +
                      $"(computed); editor copy {cube.format}: {UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(cube) / 1024f:0.0} KB");
        }
    }

    /// <summary>
    /// Re-applies the switch to every vehicle material and saves them, without rebuilding the scene (the scene's
    /// renderers keep pointing at the same material assets). -vehicleReflection off|on overrides the switch for this run.
    /// -executeMethod VehicleReflection.ApplyToMaterials [-vehicleReflection off]
    /// </summary>
    public static void ApplyToMaterials()
    {
        ReadCommandLine();
        VehicleKit.Begin();
        var done = new HashSet<Material>();
        foreach (VehicleKit.Kind kind in System.Enum.GetValues(typeof(VehicleKit.Kind)))
            foreach (var model in VehicleKit.Names(kind))
                done.Add(VehicleKit.Material(model));
        done.Add(VehicleKit.Material());
        AssetDatabase.SaveAssets();
        Debug.Log($"[VehicleReflection] switch {(VehicleKit.EnvironmentReflection ? "on" : "off")}: {done.Count} vehicle materials re-applied and saved");
    }

    [MenuItem("Working at Height/Vehicle Reflection Cost")]
    public static void Measure() => LogCost();
}
