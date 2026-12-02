// Vehicle environment reflection (VehicleReflection): the vehicle shader compiles and keeps the plain shader's forward
// pass, the scene's vehicles (and nothing else) use it with the captured cubemap, and the cubemap is small on Quest.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class VehicleReflectionTests
{
    const string PlainPath = "Assets/Shaders/SimpleLitVertigo.shader";
    const string VehiclePath = "Assets/Shaders/SimpleLitVertigoVehicle.shader";
    // The editor assembly is not visible from the tests: VehicleReflection's constants, repeated.
    const string VehicleShaderName = "WorkingAtHeight/Simple Lit Vertigo Vehicle";
    const string CubemapPath = "Assets/Materials/Site/Generated/VehicleEnvironment.png";
    const string CubeProperty = "_VehicleEnvCube";
    const string SitePath = "Assets/Scenes/Site.unity";

    /// <summary>on, the switch, read by reflection.</summary>
    static bool SwitchOn()
    {
        var type = System.Type.GetType("VehicleKit, Assembly-CSharp-Editor");
        Assert.IsNotNull(type, "VehicleKit");
        var field = type.GetField("EnvironmentReflection", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.IsNotNull(field, "on");
        return (bool)field.GetValue(null);
    }

    /// <summary>The #pragma and #include lines of the ForwardLit pass, in order.</summary>
    static List<string> ForwardDirectives(string path)
    {
        var lines = File.ReadAllLines(path);
        int start = System.Array.FindIndex(lines, l => l.Contains("Name \"ForwardLit\""));
        Assert.GreaterOrEqual(start, 0, path + " has a ForwardLit pass");
        var list = new List<string>();
        for (int i = start; i < lines.Length && !lines[i].Contains("ENDHLSL"); i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("#pragma") || t.StartsWith("#include")) list.Add(t);
        }
        return list;
    }

    [Test]
    public void VehicleShader_Compiles_AndKeepsThePlainForwardPass()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(VehiclePath);
        Assert.IsNotNull(shader);
        Assert.AreEqual(VehicleShaderName, shader.name);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "vehicle shader has errors");
        Assert.IsFalse(ShaderUtil.ShaderHasError(AssetDatabase.LoadAssetAtPath<Shader>(PlainPath)), "plain shader has errors");
        CollectionAssert.AreEqual(ForwardDirectives(PlainPath), ForwardDirectives(VehiclePath),
            "the vehicle shader's ForwardLit pragmas and includes must match the plain shader's (copy the change over)");
        // Shadows, depth, depth normals, meta and motion vectors are the plain shader's own passes (UsePass): every pass
        // of the plain shader but Universal2D must be there, by light mode.
        var plain = AssetDatabase.LoadAssetAtPath<Shader>(PlainPath);
        var modes = new List<string>();
        for (int i = 0; i < plain.passCount; i++)
        {
            string mode = plain.FindPassTagValue(i, new UnityEngine.Rendering.ShaderTagId("LightMode")).name;
            if (mode != "Universal2D") modes.Add(mode);
        }
        var vehicleModes = new List<string>();
        for (int i = 0; i < shader.passCount; i++) vehicleModes.Add(shader.FindPassTagValue(i, new UnityEngine.Rendering.ShaderTagId("LightMode")).name);
        CollectionAssert.AreEquivalent(modes, vehicleModes, "vehicle shader passes by light mode");
    }

    [Test]
    public void SceneVehicles_UseTheReflectingShader_AndNothingElseDoes()
    {
        EditorSceneManager.OpenScene(SitePath, OpenSceneMode.Single);
        bool on = SwitchOn();
        var vehicleShader = Shader.Find(VehicleShaderName);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
        Assert.IsNotNull(cube, "captured cubemap");
        var vehicleMaterials = new HashSet<Material>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                bool isVehicle = m.name == "VehiclePalette" || m.name.StartsWith("Vehicle_");
                if (on)
                    Assert.AreEqual(isVehicle, m.shader == vehicleShader, $"{m.name} on {r.name}: shader {m.shader.name}");
                else
                    Assert.AreNotEqual(vehicleShader, m.shader, $"{m.name} on {r.name}: switch off, plain shader expected");
                if (isVehicle) vehicleMaterials.Add(m);
            }
        Assert.Greater(vehicleMaterials.Count, 1, "vehicle materials in the scene");
        if (on)
            foreach (var m in vehicleMaterials)
                Assert.AreEqual(cube, m.GetTexture(CubeProperty), m.name + " cubemap");
    }

    [Test]
    public void Cubemap_IsSmall_AndCompressedOnQuest()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(CubemapPath);
        Assert.IsNotNull(importer);
        Assert.AreEqual(TextureImporterShape.TextureCube, importer.textureShape);
        var android = importer.GetPlatformTextureSettings("Android");
        Assert.IsTrue(android.overridden);
        Assert.AreEqual(TextureImporterFormat.ASTC_6x6, android.format);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
        Assert.LessOrEqual(cube.width, 128, "face size");
        Assert.Greater(cube.mipmapCount, 1, "glossy mips");
    }
}
