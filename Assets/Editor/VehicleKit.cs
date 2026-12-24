// Vehicles made in Blender: one mesh per vehicle (moving near ones: a body and one mesh per axle), one material per vehicle.
// Palette vehicles (Tools/Blender/vehicles.py): UVs point at the centres of 8 px palette cells and every vehicle shares
// the palette material; the palette is read without mipmaps and without compression so no cell bleeds into its
// neighbour. Textured vehicles (Tools/Blender/vehicles_v7.py, the sedans and the taxi): a baked 1024 texture per model
// next to its FBX (<name>.png, alpha = smoothness), shared by the near and the LOD1 mesh, each with its own material in
// Assets/Materials/Site/Vehicles. Used by SiteGreyboxBuilder (traffic) and SiteDetails (parked cars). In the grey-box
// look callers keep their boxes.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class VehicleKit
{
    public const string Folder = "Assets/Models/Vehicles";
    const string PalettePath = Folder + "/VehiclePalette.png";
    const string MaterialPath = "Assets/Materials/Site/VehiclePalette.mat";

    public enum Kind { Hatchback, Sedan, Taxi, Van, BoxTruck }

    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, MaterialPath, "VehiclePalette", 0.35f);

    /// <summary>True when the Blender vehicles are in the project and the textured look is on.</summary>
    public static bool Available => SiteLook.Textured && File.Exists(PalettePath);

    public static void Begin()
    {
        models.Begin();
        wheeledModels.Begin();
        wheelsFile = null;
        textured.Clear();
    }

    /// <summary>The names of every vehicle of a kind, e.g. "Sedan_blue".</summary>
    public static List<string> Names(Kind kind)
    {
        var list = new List<string>();
        foreach (var path in Directory.GetFiles(Folder, kind + "_*.fbx"))
            list.Add(Path.GetFileNameWithoutExtension(path));
        list.Sort();
        return list;
    }

    /// <summary>The cars used for street traffic and parking: hatchbacks, sedans and the taxi. The
    /// vans are the old palette models and looked broken beside them (user feedback 2026-12-24): their files stay, unused.</summary>
    public static List<string> Cars()
    {
        var list = new List<string>();
        list.AddRange(Names(Kind.Hatchback));
        list.AddRange(Names(Kind.Sedan));
        list.AddRange(Names(Kind.Taxi));
        return list;
    }

    public static Mesh Mesh(string name) => models.Mesh(name);
    /// <summary>The far version (1,100 triangles against 2,700: Tools/Blender/vehicle_lods.py), for parked rows, side streets and the main road.</summary>
    public static Mesh FarMesh(string name) => File.Exists($"{Folder}/LOD1/{name}.fbx") ? models.Mesh("LOD1/" + name) : models.Mesh(name);
    /// <summary>The closed shell of 350 triangles for cars 40 m and more away (vehicle_lods.py, loft).</summary>
    public static Mesh FarthestMesh(string name) => File.Exists($"{Folder}/LOD2/{name}.fbx") ? models.Mesh("LOD2/" + name) : FarMesh(name);
    /// <summary>The palette vehicles' shared material (hatchbacks, vans, box trucks).</summary>
    public static Material Material()
    {
        var material = models.Material();
        VehicleReflection.Apply(material);
        return material;
    }

    /// <summary>
    /// The one switch for the vehicles' environment reflection on paint and glass (VehicleReflection; cubemap
    /// Assets/Materials/Site/Generated/VehicleEnvironment.png). false: the next scene build puts every vehicle material
    /// back on the plain Simple Lit Vertigo shader, exactly as before the term existed.
    /// </summary>
    public static bool EnvironmentReflection = true;

    // ---- Wheeled versions (Tools/Blender/vehicle_wheels.py): moving near vehicles only ----
    // The same model split into a body and one mesh per axle (pivot on the axle line), in Wheeled/<name>.fbx, with the
    // axle centres and radii in Wheeled/Wheels.json (Unity axes). The single-mesh FBX above stays the source for parked
    // cars and the far versions; the wheeled body and wheels together are the same loops (positions, UVs, normals) as
    // it, apart from the v7 tyres' flattened ground vertices, which are rounded out (VehicleKitTests checks it).
    public const string WheeledFolder = Folder + "/Wheeled";
    static readonly PaletteModels wheeledModels = new PaletteModels(WheeledFolder, PalettePath, MaterialPath, "VehiclePalette", 0.35f);

    /// <summary>One axle of a wheeled model: its mesh (both wheels, around the axle) and where it sits.</summary>
    public struct Axle
    {
        public string MeshName;
        public Mesh Mesh;
        /// <summary>Axle centre in the vehicle's frame (Unity axes, origin on the ground under the vehicle).</summary>
        public Vector3 Centre;
        /// <summary>Axle height above the ground: the radius the wheel rolls on.</summary>
        public float RollingRadius;
        /// <summary>Outer radius of the tyre mesh.</summary>
        public float TyreRadius;
        /// <summary>Rotational symmetry of the rim (WheelSpin's strobe cap); 0 = none.</summary>
        public int Spokes;
    }

    [System.Serializable] class AxleEntry { public string mesh; public float[] centre; public float tyreRadius; public float rollingRadius; public int spokes; }
    [System.Serializable] class WheeledEntry { public string name; public AxleEntry[] axles; }
    [System.Serializable] class WheelsFile { public WheeledEntry[] models; }
    static WheelsFile wheelsFile;

    static WheeledEntry WheeledEntryFor(string name)
    {
        string json = WheeledFolder + "/Wheels.json";
        if (!File.Exists(json)) return null;
        if (wheelsFile == null) wheelsFile = JsonUtility.FromJson<WheelsFile>(File.ReadAllText(json));
        foreach (var m in wheelsFile.models)
            if (m.name == name) return m;
        return null;
    }

    /// <summary>True when the model has a wheeled version (split FBX and its axles in Wheels.json).</summary>
    public static bool HasWheels(string name) => File.Exists($"{WheeledFolder}/{name}.fbx") && WheeledEntryFor(name) != null;

    /// <summary>The body of the wheeled version, without its wheels.</summary>
    public static Mesh WheeledBody(string name) => wheeledModels.Mesh(name, "Body");

    /// <summary>The axles of the wheeled version, front first; empty if it has none.</summary>
    public static List<Axle> Wheels(string name)
    {
        var list = new List<Axle>();
        var entry = WheeledEntryFor(name);
        if (entry == null || !File.Exists($"{WheeledFolder}/{name}.fbx")) return list;
        foreach (var a in entry.axles)
            list.Add(new Axle
            {
                MeshName = a.mesh, Mesh = wheeledModels.Mesh(name, a.mesh), Centre = new Vector3(a.centre[0], a.centre[1], a.centre[2]),
                RollingRadius = a.rollingRadius, TyreRadius = a.tyreRadius, Spokes = a.spokes,
            });
        return list;
    }

    const string TexturedMaterialFolder = "Assets/Materials/Site/Vehicles";
    static readonly Dictionary<string, Material> textured = new Dictionary<string, Material>();

    /// <summary>
    /// The material for one vehicle: its own baked texture when <name>.png sits next to the FBX, else the shared palette.
    /// Callers that merge meshes batch by material, so parked cars of one model still merge into one renderer.
    /// </summary>
    public static Material Material(string model)
    {
        string texturePath = $"{Folder}/{model}.png";
        if (!File.Exists(texturePath)) return Material();
        if (textured.TryGetValue(model, out var cached) && cached != null) return cached;
        ConfigureTexture(texturePath);
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        string path = $"{TexturedMaterialFolder}/Vehicle_{model}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Directory.CreateDirectory(TexturedMaterialFolder);
            material = new Material(shader) { name = "Vehicle_" + model };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetColor("_BaseColor", Color.white);
        // Same response as the palette vehicles: smoothness from the texture alpha (paint and glass shine, tyres not).
        material.SetColor("_SpecColor", new Color(0.35f, 0.35f, 0.35f, 1f));
        material.SetFloat("_SpecularHighlights", 1f);
        material.SetFloat("_SmoothnessSource", 1f);
        material.EnableKeyword("_SPECULAR_COLOR");
        material.EnableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
        material.SetTexture("_BumpMap", null);
        material.DisableKeyword("_NORMALMAP");
        VehicleReflection.Apply(material);
        EditorUtility.SetDirty(material);
        textured[model] = material;
        return material;
    }

    /// <summary>Baked vehicle textures: mipmapped and trilinear (cars are seen from 5 to 60 m), ASTC 6x6 at 1024 on Quest.</summary>
    static void ConfigureTexture(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) return;
        var android = importer.GetPlatformTextureSettings("Android");
        bool changed = !importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Compressed
            || importer.filterMode != FilterMode.Trilinear || importer.wrapModeU != TextureWrapMode.Clamp
            || importer.wrapModeV != TextureWrapMode.Clamp || importer.alphaIsTransparency || importer.maxTextureSize != 1024
            || !importer.sRGBTexture || importer.alphaSource != TextureImporterAlphaSource.FromInput
            || !android.overridden || android.maxTextureSize != 1024 || android.format != TextureImporterFormat.ASTC_6x6;
        if (!changed) return;
        importer.textureType = TextureImporterType.Default;
        importer.mipmapEnabled = true;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.sRGBTexture = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.wrapModeU = TextureWrapMode.Clamp;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Compressed;
        android.overridden = true;
        android.maxTextureSize = 1024;
        android.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    /// <summary>Logs each vehicle's bounds, so facing and scale can be checked from a batch run.</summary>
    [MenuItem("Working at Height/Log Vehicle Bounds")]
    public static void LogBounds()
    {
        SiteLook.ReadCommandLine();
        Begin();
        foreach (Kind kind in System.Enum.GetValues(typeof(Kind)))
            foreach (var name in Names(kind))
            {
                var mesh = Mesh(name);
                var b = mesh.bounds;
                // Front lights are on the nose: the headlight vertices (palette cell 5,1) tell which end is the front.
                var v = mesh.vertices;
                var uv = mesh.uv;
                float sum = 0f;
                int n = 0;
                for (int i = 0; i < v.Length; i++)
                    if (Mathf.Abs(uv[i].x - 0.6875f) < 0.01f && Mathf.Abs(uv[i].y - 0.625f) < 0.01f) { sum += v[i].z; n++; }
                string front = n == 0 ? "unknown" : (sum / n > 0f ? "+z" : "-z");
                Debug.Log($"[VehicleKit] {name}: {mesh.triangles.Length / 3} tris, bounds min {b.min:F2} max {b.max:F2}, headlights {front}");
            }
        Debug.Log("[VehicleKit] material " + Material().name);
    }
}

/// <summary>
/// Blender construction props (Tools/Blender/site_props.py): brick pallet, cement bags, plywood stack, steel prop,
/// rebar bundle, mortar tub. Same palette scheme as the vehicles.
/// </summary>
public static class PropKit
{
    public const string Folder = "Assets/Models/SiteProps";
    const string PalettePath = Folder + "/PropsPalette.png";
    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, "Assets/Materials/Site/PropsPalette.mat", "PropsPalette", 0.2f);

    public static bool Available => SiteLook.Textured && File.Exists(PalettePath);
    public static void Begin() => models.Begin();
    public static Mesh Mesh(string name) => models.Mesh(name);
    public static Material Material() => models.Material();
}

/// <summary>
/// The scene props from Tools/Blender/scene_props.py (DESIGN 14): site props on the slab (rebar starters, column stub,
/// torn plastic sheet, helmet, mixer, wheelbarrow, hand tools, bucket, blue tarp, hazard tape), the seagull (flying with
/// separate wings Wing_L/Wing_R, and standing) and the bedroom props (chair with the work clothes, alarm clock with its
/// Display quad, wristwatch with its Face quad). Same palette scheme as the vehicles. Cloth strips carry a vertex colour
/// "Wind" (red 0 at the tie, 1 at the free end) for <see cref="WindMaterial"/>.
/// </summary>
public static class ScenePropKit
{
    public const string Folder = "Assets/Models/Props";
    const string PalettePath = Folder + "/ScenePropsPalette.png";
    const string WindPath = "Assets/Materials/Site/ScenePropsWind.mat";
    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, "Assets/Materials/Site/ScenePropsPalette.mat", "ScenePropsPalette", 0.25f);
    static Material wind;

    public static bool Available => SiteLook.Textured && File.Exists(PalettePath);
    public static void Begin()
    {
        models.Begin();
        wind = null;
    }
    public static Mesh Mesh(string name) => models.Mesh(name);
    public static Material Material() => models.Material();
    /// <summary>A copy of the model with its child objects (wings, display quads), every renderer on the palette.</summary>
    public static GameObject Instantiate(string name, Transform parent) => models.Instantiate(name, parent);

    /// <summary>The palette material with the cheap vertex wind (shader keyword _VERTEX_WIND, weight in colour red).</summary>
    public static Material WindMaterial()
    {
        if (wind != null) return wind;
        var palette = Material();
        wind = AssetDatabase.LoadAssetAtPath<Material>(WindPath);
        if (wind == null)
        {
            wind = new Material(palette) { name = "ScenePropsWind" };
            AssetDatabase.CreateAsset(wind, WindPath);
        }
        wind.CopyPropertiesFromMaterial(palette);
        wind.shaderKeywords = palette.shaderKeywords;
        wind.EnableKeyword("_VERTEX_WIND");
        EditorUtility.SetDirty(wind);
        return wind;
    }
}

/// <summary>
/// The harness and the pallet stack it lies on, from Tools/Blender/harness.py (DESIGN 5: start spot, right-hand side,
/// hip height; 6 `harness`, `dirty`). One 512 px atlas, alpha = smoothness. The stack is static and lightmapped; the
/// harness is lit by probes, since it is meant to be picked up later. Metres, pivots: stack at its bottom centre (top
/// at <see cref="StackTop"/>), harness on the stack's top surface with the draped straps hanging down its +z face.
/// </summary>
public static class HarnessKit
{
    public const string Folder = "Assets/Models/Harness";
    const string AtlasPath = Folder + "/HarnessAtlas.png";
    /// <summary>Top of PalletStack above its pivot (6 euro pallets), metres.</summary>
    public const float StackTop = 0.864f;
    /// <summary>Where the harness lies in the stack's frame (blender-assets: the straps then meet the +z face).</summary>
    public static readonly Vector3 HarnessOnStack = new Vector3(0f, StackTop, 0.10f);
    static readonly PaletteModels models = new PaletteModels(Folder, AtlasPath, "Assets/Materials/Site/HarnessAtlas.mat", "HarnessAtlas", 0.2f,
        atlas: true, lightmapped: true, repeatV: true);

    /// <summary>Harness v3 (Tools/Blender/harness.py --tag v3): the heap on the pallets and the held, skinned harness.</summary>
    public const string Resting = "Harness_Resting", Held = "Harness_Held";

    public static bool Available => File.Exists(AtlasPath) && File.Exists(Folder + "/" + Resting + ".fbx")
        && File.Exists(Folder + "/" + Held + ".fbx") && File.Exists(Folder + "/PalletStack.fbx");
    public static void Begin() => models.Begin();
    public static GameObject Instantiate(string name, Transform parent)
    {
        // Bake Axis Conversion off for the heap too: its GripPoint must match the held model's frame (see InstantiateHeld).
        if (AssetImporter.GetAtPath(Folder + "/" + name + ".fbx") is ModelImporter importer && importer.bakeAxisConversion)
        {
            importer.bakeAxisConversion = false;
            importer.SaveAndReimport();
        }
        return models.Instantiate(name, parent);
    }

    /// <summary>
    /// The held harness: a skinned mesh (Harness_Held: GripPoint at the dorsal D-ring, 14 strap bones under Root). Its
    /// importer is a Generic rig without an avatar (Animation Type None would drop the skin and leave a plain mesh), no
    /// animation, scale 1, Bake Axis Conversion off (on, it turned the model 180 degrees about y and mirrored the bone
    /// names' sides; off, the axes match the art report: back faces -z, ShoulderL at +x). Then the palette's settings.
    /// </summary>
    public static GameObject InstantiateHeld(Transform parent)
    {
        string path = Folder + "/" + Held + ".fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new System.InvalidOperationException("Not a model: " + path);
        bool changed = importer.animationType != ModelImporterAnimationType.Generic || importer.avatarSetup != ModelImporterAvatarSetup.NoAvatar
            || importer.importAnimation || importer.bakeAxisConversion || importer.materialImportMode != ModelImporterMaterialImportMode.None
            || importer.importCameras || importer.importLights || !importer.generateSecondaryUV || !importer.isReadable
            || importer.importNormals != ModelImporterNormals.Import || !Mathf.Approximately(importer.globalScale, 1f);
        if (changed)
        {
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = false;
            importer.bakeAxisConversion = false;
            importer.globalScale = 1f;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.isReadable = true;
            // Same as the kit's other models (PaletteModels.ConfigureModel would otherwise reset the rig to None).
            importer.generateSecondaryUV = true;
            importer.SaveAndReimport();
        }
        return models.Instantiate(Held, parent);
    }
}

/// <summary>
/// The trainee's work gloves and worn wristwatch from Tools/Blender/gloves.py (build contract slice 3, W2.1/W2.2):
/// Glove_Left / Glove_Right (origin at the wrist joint, +z to the fingers, +y out of the back of the hand; empties
/// SleeveEnd on both and WatchMount on the left, kept by <see cref="Instantiate"/>) on their own palette
/// (GlovesPalette.png, 8 px cells, alpha = smoothness: wet dirty grey), and Wristwatch_Worn (the bedside watch's case and
/// face on a closed strap; its Face child) on the scene props' palette, as the bedside watch. Same palette scheme as the
/// vehicles: no mipmaps, no compression. Moving pieces, lit by probes (no lightmap UVs). The jacket sleeves and the torso
/// are body parts like the boots (Assets/Models/Boots, loaded by the scene builder).
/// </summary>
public static class GlovesKit
{
    public const string Folder = "Assets/Models/Hands";
    const string PalettePath = Folder + "/GlovesPalette.png";
    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, "Assets/Materials/Site/GlovesPalette.mat", "GlovesPalette", 0.2f);

    public static bool Available => SiteLook.Textured && File.Exists(PalettePath)
                                    && File.Exists(Folder + "/Glove_Left.fbx") && File.Exists(Folder + "/Glove_Right.fbx");
    // Awake in the bedroom (Tools/Blender/wake_outfit.py): bare hands in the gloves' frame on their own skin texture, and
    // the jacket's palette in pyjama cloth for the same torso and sleeves.
    static readonly PaletteModels bare = new PaletteModels(Folder, Folder + "/HandSkin.png", "Assets/Materials/Site/HandSkin.mat", "HandSkin", 0.15f,
        atlas: true, androidMaxSize: 512);
    static readonly PaletteModels pyjamas = new PaletteModels(Folder, Folder + "/PyjamasPalette.png", "Assets/Materials/Site/PyjamasPalette.mat",
        "PyjamasPalette", 0.1f);
    public static bool WakeAvailable => Available && File.Exists(Folder + "/PyjamasPalette.png") && File.Exists(Folder + "/HandSkin.png")
                                        && File.Exists(Folder + "/Hand_Left.fbx") && File.Exists(Folder + "/Hand_Right.fbx");
    /// <summary>wake_outfit.py CLOTH: the trousers match the palette.</summary>
    public static readonly Color PyjamaCloth = new Color(0.60f, 0.75f, 0.97f);
    public static Material Pyjamas() => pyjamas.Material();
    public static GameObject InstantiateBare(string name, Transform parent) => bare.Instantiate(name, parent);
    public static bool WatchAvailable => ScenePropKit.Available && File.Exists(Folder + "/Wristwatch_Worn.fbx");
    public static void Begin()
    {
        models.Begin();
        bare.Begin();
        pyjamas.Begin();
    }
    public static Material Material() => models.Material();
    /// <summary>A copy of a glove with its empties, on the gloves' palette.</summary>
    public static GameObject Instantiate(string name, Transform parent) => models.Instantiate(name, parent);

    /// <summary>The worn wristwatch with its Face child, every renderer on the scene props' palette (as the bedside watch).</summary>
    public static GameObject InstantiateWatch(Transform parent)
    {
        var go = models.Instantiate("Wristwatch_Worn", parent);
        var palette = ScenePropKit.Material();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = palette;
        return go;
    }
}

/// <summary>
/// The bedroom kit from Tools/Blender/bedroom_kit.py (DESIGN 6.4, 14: wake): bed, nightstand, wardrobe, interior door
/// and its frame, window frame with a "Glass" child, curtains (vertex colour "Wind" in red), rug, slippers, framed
/// picture, ceiling lamp. Same palette scheme as the vehicles. The pieces are static and lightmapped (the morning beam
/// through the curtain gap is baked), so Unity generates their lightmap UVs on import.
/// </summary>
public static class BedroomKit
{
    public const string Folder = "Assets/Models/Bedroom";
    const string PalettePath = Folder + "/BedroomPalette.png";
    const string WindPath = "Assets/Materials/Site/BedroomCurtainDraft.mat";
    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, "Assets/Materials/Site/BedroomPalette.mat", "BedroomPalette", 0.2f,
        lightmapped: true);
    static Material draft;

    public static bool Available => SiteLook.Textured && File.Exists(PalettePath);
    public static void Begin()
    {
        models.Begin();
        draft = null;
    }
    public static Mesh Mesh(string name) => models.Mesh(name);
    public static Material Material() => models.Material();
    public static GameObject Instantiate(string name, Transform parent) => models.Instantiate(name, parent);

    /// <summary>The palette with a tenth of the outdoor vertex wind (_VERTEX_WIND_SOFT): an indoor draft on the curtains.</summary>
    public static Material DraftMaterial()
    {
        if (draft != null) return draft;
        var palette = Material();
        draft = AssetDatabase.LoadAssetAtPath<Material>(WindPath);
        if (draft == null)
        {
            draft = new Material(palette) { name = "BedroomCurtainDraft" };
            AssetDatabase.CreateAsset(draft, WindPath);
        }
        draft.CopyPropertiesFromMaterial(palette);
        draft.shaderKeywords = palette.shaderKeywords;
        draft.EnableKeyword("_VERTEX_WIND_SOFT");
        EditorUtility.SetDirty(draft);
        return draft;
    }

    const string RugTexturePath = Folder + "/Rug.png";
    const string RugMaterialPath = "Assets/Materials/Site/BedroomRug.mat";

    /// <summary>The rug's own textured material (Rug.png, not the palette): sRGB, opaque, nearly matt wool.</summary>
    public static Material RugMaterial()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(RugTexturePath);
        if (importer == null) return Material();
        if (!importer.sRGBTexture || !importer.mipmapEnabled || importer.alphaSource != TextureImporterAlphaSource.None
            || importer.maxTextureSize != 1024 || importer.wrapMode != TextureWrapMode.Clamp)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.maxTextureSize = 1024;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        var material = AssetDatabase.LoadAssetAtPath<Material>(RugMaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "BedroomRug" };
            AssetDatabase.CreateAsset(material, RugMaterialPath);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(RugTexturePath));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0.05f);
        material.SetColor("_SpecColor", new Color(0.05f, 0.05f, 0.05f, 0.05f));
        material.SetFloat("_SmoothnessSource", 0f);
        material.SetFloat("_SpecularHighlights", 1f);
        material.EnableKeyword("_SPECULAR_COLOR");
        material.DisableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
        material.DisableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>Logs each piece's children and bounds (model space), so sizes, pivots and facing can be checked in batch.</summary>
    [MenuItem("Working at Height/Log Bedroom Kit Bounds")]
    public static void LogBounds()
    {
        SiteLook.ReadCommandLine();
        Begin();
        foreach (var path in Directory.GetFiles(Folder, "*.fbx"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var go = Instantiate(name, null);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var b = f.GetComponent<Renderer>().bounds;
                var m = f.sharedMesh;
                bool colours = m.colors != null && m.colors.Length > 0;
                Debug.Log($"[BedroomKit] {name}/{f.name}: {m.triangles.Length / 3} tris, local {f.transform.localPosition:F3} rot {f.transform.localEulerAngles:F0} "
                    + $"scale {f.transform.lossyScale:F3}, world bounds min {b.min:F3} max {b.max:F3}, colours {colours}, uv2 {m.uv2 != null && m.uv2.Length > 0}");
            }
            if (name == "Bed_Double" || name == "Bed_Double_Partner")
            {
                // The trainee's pillow: the highest point near its centre.
                float top = 0f;
                foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
                    foreach (var v in f.sharedMesh.vertices)
                    {
                        var w = f.transform.TransformPoint(v);
                        if (Mathf.Abs(w.x - 0.4f) < 0.15f && Mathf.Abs(w.z + 0.73f) < 0.12f) top = Mathf.Max(top, w.y);
                    }
                Debug.Log($"[BedroomKit] trainee pillow top y {top:F3}");
            }
            Object.DestroyImmediate(go);
        }
    }
}

/// <summary>
/// Blender people (Tools/Blender/people.py): standing figures and the walker with the red umbrella (body and two legs
/// with their origin at the hip). Same palette scheme as the vehicles.
/// </summary>
public static class PeopleKit
{
    public const string Folder = "Assets/Models/People";
    const string PalettePath = Folder + "/PeoplePalette.png";
    // The people texture is an atlas of real textures (skin, cloth, hair), not flat cells, so it gets mipmaps.
    static readonly PaletteModels models = new PaletteModels(Folder, PalettePath, "Assets/Materials/Site/PeoplePalette.mat", "PeoplePalette", 0.15f, atlas: true);

    public static readonly string[] Standing =
    {
        "Man_Standing_Brown", "Man_Phone_Black", "Woman_Umbrella_Beige", "Woman_Standing_Red", "Man_Standing_Green",
        "Man_Suit_Umbrella", "Man_Sweater_Cap", "Woman_Suit_Umbrella", "Man_Polo_Phone",
    };

    /// <summary>Sidewalk walkers: each is a body and two legs cut at the hip (name_Body, name_LegL, name_LegR).</summary>
    public static readonly string[] Walkers = { "PedA", "PedB", "PedC", "PedD" };

    [System.Serializable] class Leg { public string name; public float[] hip; }
    [System.Serializable] class PeopleFile { public Leg[] legs; }
    static PeopleFile file;

    /// <summary>
    /// Hip joint of a leg model in the figure's own space (Unity axes), from People.json written by people_mpfb.py.
    /// </summary>
    public static Vector3 Hip(string legName)
    {
        if (file == null) file = JsonUtility.FromJson<PeopleFile>(File.ReadAllText(Folder + "/People.json"));
        foreach (var leg in file.legs)
            if (leg.name == legName) return new Vector3(leg.hip[0], leg.hip[1], leg.hip[2]);
        throw new System.InvalidOperationException("No hip for " + legName + " in People.json");
    }

    public static bool Available => SiteLook.Textured && File.Exists(PalettePath);
    public static void Begin()
    {
        models.Begin();
        file = null;
    }
    public static Mesh Mesh(string name) => models.Mesh(name);
    /// <summary>The far version (about 550 triangles instead of 1800), for sidewalks away from the plank.</summary>
    public static Mesh FarMesh(string name) => File.Exists($"{Folder}/LOD1/{name}.fbx") ? models.Mesh("LOD1/" + name) : models.Mesh(name);
    public static Material Material() => models.Material();
}

/// <summary>
/// The trainee's partner sitting up in her half of the bed (Tools/Blender/partner_mpfb.py; DESIGN 6.4, 14: wake; user
/// decision 2026-12-23: she is seen, sitting up with her legs under the duvet, and stays seated). One static, posed mesh
/// on its own atlas (skin, knit, hair; alpha is smoothness, as in the other kits), modelled in the Bed_Double_Partner
/// frame: it goes under the Bed at local position 0, rotation 0. Partner.json carries her mouth for the voice.
/// </summary>
public static class PartnerKit
{
    public const string Folder = "Assets/Models/Partner";
    public const string Model = "Partner_SittingOnBed";
    /// <summary>The bed variant with the duvet over her legs (bedroom kit palette), replacing Bed_Double.</summary>
    public const string Bed = "Bed_Double_Partner";
    const string AtlasPath = Folder + "/PartnerAtlas.png";
    /// <summary>Her atlas's largest size on the Quest (ASTC 6x6).</summary>
    public const int QuestAtlasSize = 2048;
    /// <summary>
    /// Comparison only (-partnerLightmap on the command line): bake her into the lightmap instead of lighting her by the
    /// light probes. The game uses the probes.
    /// </summary>
    public static readonly bool Lightmapped = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-partnerLightmap") >= 0;
    static readonly PaletteModels models = new PaletteModels(Folder, AtlasPath, "Assets/Materials/Site/PartnerAtlas.mat", "PartnerAtlas", 0.15f,
        atlas: true, lightmapped: Lightmapped, androidMaxSize: QuestAtlasSize);
    public const string AtlasAsset = AtlasPath;

    [System.Serializable] class PartnerFile { public float[] mouth_bed_unity; }

    public static bool Available => SiteLook.Textured && File.Exists(AtlasPath) && File.Exists($"{Folder}/{Model}.fbx")
        && File.Exists($"{BedroomKit.Folder}/{Bed}.fbx");
    public static void Begin() => models.Begin();
    public static Mesh Mesh() => models.Mesh(Model);
    public static Material Material() => models.Material();

    /// <summary>Her mouth in the bed's local space (Unity axes), from Partner.json written by partner_mpfb.py.</summary>
    public static Vector3 Mouth()
    {
        var file = JsonUtility.FromJson<PartnerFile>(File.ReadAllText(Folder + "/Partner.json"));
        var m = file.mouth_bed_unity;
        if (m == null || m.Length != 3) throw new System.InvalidOperationException("No mouth_bed_unity in Partner.json");
        return new Vector3(m[0], m[1], m[2]);
    }
}

/// <summary>
/// Street trees from Tools/Blender/trees.py: billboard-cloud crowns from Poly Haven scans (CC0) and a poplar, all on one
/// RGBA atlas. Alpha is leaf coverage: the material clips at 0.5 and draws both sides of each card.
/// </summary>
public static class TreeKit
{
    public const string Folder = "Assets/Models/Trees";
    const string AtlasPath = Folder + "/TreesAtlas.png";
    const string MaterialPath = "Assets/Materials/Site/TreesAtlas.mat";
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    static Material material;

    public static readonly string[] StreetTrees = { "StreetTree_A", "StreetTree_B" };

    public static bool Available => SiteLook.Textured && File.Exists(AtlasPath);

    public static void Begin()
    {
        meshes.Clear();
        material = null;
    }

    public static Mesh Mesh(string name)
    {
        if (meshes.TryGetValue(name, out var cached)) return cached;
        string path = $"{Folder}/{name}.fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (importer.materialImportMode != ModelImporterMaterialImportMode.None || !importer.isReadable)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = true;
            importer.generateSecondaryUV = false;
            importer.SaveAndReimport();
        }
        Mesh mesh = null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Mesh m) { mesh = m; break; }
        meshes[name] = mesh ?? throw new System.InvalidOperationException("No mesh in " + path);
        return mesh;
    }

    public static Material Material()
    {
        if (material != null) return material;
        var importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
        var android = importer != null ? importer.GetPlatformTextureSettings("Android") : null;
        // Quest: ASTC 6x6 at most 2048. The nearest tree is about 20 m from the eye: 2048 still gives 68-90 px/m where
        // the headset needs about 50, and the 4096 import shipped at 21.3 MB (apk_build.log 2026-12-08).
        if (importer != null && (!importer.mipmapEnabled || !importer.mipMapsPreserveCoverage || importer.alphaIsTransparency == false
            || importer.maxTextureSize != 4096 || !android.overridden || android.maxTextureSize != 2048
            || android.format != TextureImporterFormat.ASTC_6x6))
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            // Colour already bleeds into the clear texels (trees.py), and this keeps edges clean when filtered.
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            // Without this the crowns thin out with distance: lower mips lose alpha coverage under the cutoff.
            importer.mipMapsPreserveCoverage = true;
            importer.alphaTestReferenceValue = 0.5f;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.maxTextureSize = 4096;
            android.overridden = true;
            android.maxTextureSize = 2048;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
            material = new Material(shader) { name = "TreesAtlas" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath));
        // Brighter than the scans: near-black crowns hid the light from above that their bent normals catch.
        material.SetColor("_BaseColor", new Color(1.6f, 1.6f, 1.45f));
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.EnableKeyword("_ALPHATEST_ON");
        material.SetFloat("_Cull", 0f);   // cards are seen from both sides
        material.SetOverrideTag("RenderType", "TransparentCutout");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        material.SetColor("_SpecColor", new Color(0.04f, 0.04f, 0.04f, 1f));
        material.SetFloat("_Smoothness", 0.2f);
        material.SetFloat("_SmoothnessSource", 0f);
        material.DisableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
        EditorUtility.SetDirty(material);
        return material;
    }
}

/// <summary>Models that share one palette texture: UVs at cell centres, alpha is smoothness.</summary>
public class PaletteModels
{
    readonly string folder, palettePath, materialPath, materialName;
    readonly float specular;
    readonly bool atlas;
    readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    Material material;

    readonly bool lightmapped;

    // Atlases whose texture repeats along v (the harness webbing is laid out in metres along the strap, v up to about 3.7).
    readonly bool repeatV;

    // Largest size of an atlas on the Quest (Android override, ASTC 6x6).
    readonly int androidMaxSize;

    public PaletteModels(string folder, string palettePath, string materialPath, string materialName, float specular, bool atlas = false,
        bool lightmapped = false, bool repeatV = false, int androidMaxSize = 2048)
    {
        this.androidMaxSize = androidMaxSize;
        this.repeatV = repeatV;
        this.lightmapped = lightmapped;
        this.atlas = atlas;
        this.folder = folder;
        this.palettePath = palettePath;
        this.materialPath = materialPath;
        this.materialName = materialName;
        this.specular = specular;
    }

    public void Begin()
    {
        meshes.Clear();
        material = null;
    }

    public Mesh Mesh(string name)
    {
        if (meshes.TryGetValue(name, out var cached)) return cached;
        string path = $"{folder}/{name}.fbx";
        ConfigureModel(path, lightmapped);
        Mesh mesh = null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Mesh m) { mesh = m; break; }
        if (mesh == null) throw new System.InvalidOperationException("No mesh in " + path);
        meshes[name] = mesh;
        return mesh;
    }

    /// <summary>The mesh of one named object in the model (models with several objects, e.g. a wheeled vehicle).</summary>
    public Mesh Mesh(string name, string meshName)
    {
        string key = name + "/" + meshName;
        if (meshes.TryGetValue(key, out var cached)) return cached;
        string path = $"{folder}/{name}.fbx";
        ConfigureModel(path, lightmapped);
        Mesh mesh = null;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Mesh m && m.name == meshName) { mesh = m; break; }
        if (mesh == null) throw new System.InvalidOperationException($"No mesh {meshName} in {path}");
        meshes[key] = mesh;
        return mesh;
    }

    /// <summary>
    /// A plain copy (not a prefab instance) of the model under the parent, its children kept by name, every renderer on
    /// the palette material. For models Unity must move parts of; single meshes go through <see cref="Mesh"/>.
    /// </summary>
    public GameObject Instantiate(string name, Transform parent)
    {
        string path = $"{folder}/{name}.fbx";
        ConfigureModel(path, lightmapped);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) throw new System.InvalidOperationException("No model at " + path);
        var go = Object.Instantiate(asset, parent, false);
        go.name = name;
        var palette = Material();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = palette;
        return go;
    }

    public Material Material()
    {
        if (material != null) return material;
        ConfigurePalette();
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo");
        material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(materialPath));
            material = new Material(shader) { name = materialName };
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath));
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetColor("_BaseColor", Color.white);
        // Smoothness comes from the palette alpha (wet paint and glass shine, rubber does not).
        material.SetColor("_SpecColor", new Color(specular, specular, specular, 1f));
        material.SetFloat("_SpecularHighlights", 1f);
        material.SetFloat("_SmoothnessSource", 1f);
        material.EnableKeyword("_SPECULAR_COLOR");
        material.EnableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
        material.SetTexture("_BumpMap", null);
        material.DisableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(material);
        return material;
    }

    void ConfigurePalette()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(palettePath);
        if (importer == null) return;
        var android = importer.GetPlatformTextureSettings("Android");
        if (atlas)
        {
            // Texture atlas with padded cells: mipmaps keep distant figures from shimmering; compression is fine.
            var wrapV = repeatV ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            // Quest: ASTC 6x6 at most 2048, like the other site textures. Without the override the 4096 atlases shipped
            // at 21.3 MB each (apk_build.log 2026-12-08); the trainee is never close enough to sample the 4096 level.
            bool atlasChanged = !importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Compressed
                || importer.filterMode != FilterMode.Trilinear || importer.wrapModeU != TextureWrapMode.Clamp
                || importer.wrapModeV != wrapV || importer.alphaIsTransparency || importer.maxTextureSize != 4096
                || !android.overridden || android.maxTextureSize != androidMaxSize || android.format != TextureImporterFormat.ASTC_6x6;
            if (!atlasChanged) return;
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.sRGBTexture = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapModeU = TextureWrapMode.Clamp;
            importer.wrapModeV = wrapV;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Compressed;
            android.overridden = true;
            android.maxTextureSize = androidMaxSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            return;
        }
        bool changed = importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed
            || importer.filterMode != FilterMode.Bilinear || importer.wrapMode != TextureWrapMode.Clamp
            || importer.alphaIsTransparency || android.overridden;
        if (!changed) return;
        // No mipmaps and no compression: a cell never bleeds into its neighbour.
        importer.textureType = TextureImporterType.Default;
        importer.mipmapEnabled = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.sRGBTexture = true;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        android.overridden = false;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    static void ConfigureModel(string path, bool lightmapped)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new System.InvalidOperationException("Not a model: " + path);
        bool changed = importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation
            || importer.importCameras || importer.importLights || importer.generateSecondaryUV != lightmapped || !importer.isReadable
            || importer.importNormals != ModelImporterNormals.Import;
        if (!changed) return;
        // Blender's normals are kept (the LOD1 cars carry custom normals; calculated ones bring the faceting back).
        importer.importNormals = ModelImporterNormals.Import;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importCameras = false;
        importer.importLights = false;
        importer.isReadable = true;
        // Merged meshes are unwrapped together; moving ones use light probes; single static pieces get their own.
        importer.generateSecondaryUV = lightmapped;
        importer.SaveAndReimport();
    }
}
