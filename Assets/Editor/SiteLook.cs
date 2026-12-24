// The site's look: grey-box (flat colours) or textured (CC0 photo textures from Poly Haven, generated facades).
// Used by SiteGreyboxBuilder. Choose with the command-line argument "-siteLook greybox|textured" (default: textured),
// so the headset check can compare both looks (docs/PLAN.md D-006).
//
// Textured boxes get generated meshes with world-scale UVs (1 UV unit = 1 m), so a texture never stretches with the
// box size; each material's tiling sets how many metres one texture repeat covers. Meshes are cached by size.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SiteLook
{
    public enum Look { Greybox, Textured }

    const string GreyboxFolder = "Assets/Materials/Greybox";
    const string TexturedFolder = "Assets/Materials/Site";
    const string GeneratedFolder = "Assets/Materials/Site/Generated";
    const string PolyHaven = "Assets/ThirdParty/PolyHaven";
    const float Bay = 3f; // facade bay and storey: 3 m x 3 m per window tile

    public static Look Current { get; private set; } = Look.Textured;
    public static bool Textured => Current == Look.Textured;

    static readonly Dictionary<Vector3Int, Mesh> boxMeshes = new Dictionary<Vector3Int, Mesh>();
    static readonly Dictionary<Vector3Int, Mesh> wholeBayMeshes = new Dictionary<Vector3Int, Mesh>();

    /// <summary>Reads "-siteLook" from the command line; call once at the start of a build.</summary>
    public static void ReadCommandLine()
    {
        Current = Look.Textured;
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-siteLook" && args[i + 1].ToLowerInvariant() == "greybox") Current = Look.Greybox;
        }
        boxMeshes.Clear();
        wholeBayMeshes.Clear();
        Debug.Log("[SiteLook] Look: " + Current);
    }

    // ---------------------------------------------------------------- materials

    /// <summary>One surface of the textured look: texture set, metres per texture repeat, tint, normal map on or off.</summary>
    struct Surface
    {
        public string Set;          // Poly Haven set name, or "facade:<colour name>" for a generated facade
        public float Metres;        // metres covered by one texture repeat
        public Color Tint;
        public bool Normal;         // normal maps only on surfaces near the trainee (Quest 2 budget)
        public float Smoothness;
        public float Desaturate;    // 0 keeps the photo's colour, 1 makes it grey (tint then colours it)
        public bool AlphaClip;      // cut-out (wire mesh); avoided elsewhere, alpha test costs on Quest
        public Surface(string set, float metres, Color tint, bool normal, float smoothness = 0.12f, float desaturate = 0f, bool alphaClip = false)
        { Set = set; Metres = metres; Tint = tint; Normal = normal; Smoothness = smoothness; Desaturate = desaturate; AlphaClip = alphaClip; }
    }

    // Material names stay the same in both looks, so tests that look for "Asphalt" keep their meaning.
    static readonly Dictionary<string, Surface> Surfaces = new Dictionary<string, Surface>
    {
        // Fresh cast concrete is light grey: the photo's brown is taken out and the tint brightens it.
        { "Concrete", new Surface("concrete_wall_006", 3f, new Color(1.25f, 1.24f, 1.2f), true, 0.12f, 0.9f) },
        { "ConcreteDark", new Surface("concrete_wall_006", 2f, new Color(1.05f, 1.04f, 1.01f), true, 0.12f, 0.9f) },
        { "WetPlank", new Surface("fine_grained_wood", 2f, new Color(0.85f, 0.77f, 0.66f), true, 0.5f) },
        { "Asphalt", new Surface("aerial_asphalt_01", 6f, new Color(0.62f, 0.61f, 0.6f), true, 0.3f, 0.7f) },
        // Grey "kilit" interlocking pavers, generated (turkey-street-references sidewalk-road FACTS, Marmara: grey).
        { "Pavement", new Surface("gen:kilit", 1.2f, Color.white, false) },
        { "Curb", new Surface("concrete_wall_006", 2f, new Color(1.3f, 1.3f, 1.27f), false, 0.12f, 0.9f) },
        { "CurbRedWhite", new Surface("gen:curb_redwhite", 1f, Color.white, false) },
        { "CurbYellowBlack", new Surface("gen:curb_yellowblack", 1f, Color.white, false) },
        { "Brick", new Surface("gen:brick", 1.2f, Color.white, false) },
        { "BalconyRailing", new Surface("gen:railing", 1f, Color.white, false) },
        { "Shutter", new Surface("gen:shutter", 1f, Color.white, false, 0.35f) },
        { "FenceMesh", new Surface("gen:mesh", 1f, Color.white, false, 0.2f, 0f, alphaClip: true) },
        { "PoleConcrete", new Surface("concrete_wall_006", 2f, new Color(1.15f, 1.15f, 1.12f), false, 0.12f, 0.9f) },
        { "Hoarding", new Surface("box_profile_metal_sheet", 2f, new Color(0.35f, 0.5f, 0.75f), false, 0.3f, 1f) },
        { "Plywood", new Surface("fine_grained_wood", 1.25f, new Color(1.2f, 0.95f, 0.45f), false, 0.3f, 0.6f) },
        { "Ground", new Surface("concrete_floor", 10f, new Color(0.85f, 0.85f, 0.84f), false, 0.12f, 0.85f) },
        // Red-brown Marseille tiles (street-view-notes: #A8483A), a little darker than the photo.
        { "RoofTile", new Surface("clay_roof_tiles_02", 3f, new Color(0.86f, 0.68f, 0.62f), false) },
        { "CityBeige", new Surface("facade:beige", Bay, Color.white, false) },
        { "CityGrey", new Surface("facade:grey", Bay, Color.white, false) },
        { "CityPink", new Surface("facade:pink", Bay, Color.white, false) },
        { "CityWhite", new Surface("facade:white", Bay, Color.white, false) },
        // Hall walls: a 12 m x 18 m wall section rendered in Blender (Tools/Blender/osb_tiles.py) with cladding ribs,
        // a loading door, a personnel door, a downpipe and a ribbon window; the photo sheet if the render is missing.
        { "OsbCladdingWhite", new Surface("osb:white", 12f, Color.white, false, 0.25f) },
        { "OsbCladdingGrey", new Surface("osb:grey", 12f, Color.white, false, 0.25f) },
        { "OsbCladdingBlueGrey", new Surface("osb:bluegrey", 12f, Color.white, false, 0.25f) },
        // Office blocks and chimneys keep the plain profiled sheet (no loading doors on them).
        { "OsbOfficeBlueGrey", new Surface("box_profile_metal_sheet", 3f, new Color(0.8f, 0.9f, 1.05f), false, 0.25f, 1f) },
        { "OsbChimneyGrey", new Surface("box_profile_metal_sheet", 3f, new Color(1.05f, 1.08f, 1.1f), false, 0.25f, 1f) },
        { "WaterTower", new Surface("gen:tank", 1f, Color.white, false, 0.25f) },
        { "OsbRoofBlue", new Surface("box_profile_metal_sheet", 4f, new Color(0.42f, 0.62f, 1f), false, 0.3f, 1f) },
        { "OsbRoofGrey", new Surface("box_profile_metal_sheet", 4f, new Color(0.78f, 0.8f, 0.84f), false, 0.3f, 1f) },
    };

    static readonly Dictionary<string, Color> FacadeColours = new Dictionary<string, Color>
    {
        // Street View survey (turkey-street-references/street-view-notes): dirty pastel render; cream, salmon/pink,
        // grey-blue and beige are the most common.
        { "beige", new Color(0.8f, 0.72f, 0.6f) },
        { "grey", new Color(0.66f, 0.7f, 0.76f) },
        { "pink", new Color(0.88f, 0.66f, 0.58f) },
        { "white", new Color(0.9f, 0.88f, 0.8f) },
    };

    /// <summary>The material for a name. Grey-box: flat colour. Textured: a mapped surface, or the flat colour if unmapped.</summary>
    public static Material Mat(string name, Color color, float smoothness)
    {
        bool textured = Textured && Surfaces.ContainsKey(name);
        string folder = Textured ? TexturedFolder : GreyboxFolder;
        Directory.CreateDirectory(folder);
        string path = $"{folder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        // Simple Lit with the vertigo stretch (Assets/Shaders/SimpleLitVertigo.shader, DESIGN 12.6).
        var shader = Shader.Find("WorkingAtHeight/Simple Lit Vertigo") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        if (!textured)
        {
            material.SetTexture("_BaseMap", null);
            material.SetTexture("_BumpMap", null);
            material.DisableKeyword("_NORMALMAP");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            SetAlphaClip(material, false);
            EditorUtility.SetDirty(material);
            return material;
        }

        var s = Surfaces[name];
        Texture2D albedo;
        Texture2D normal = null;
        Vector2 tilingScale = new Vector2(1f / s.Metres, 1f / s.Metres);
        if (s.Set.StartsWith("facade:"))
        {
            albedo = FacadeTexture(s.Set.Substring("facade:".Length));
        }
        else if (s.Set.StartsWith("osb:"))
        {
            string rendered = $"{GeneratedFolder}/Osb_{s.Set.Substring(4)}.png";
            if (File.Exists(rendered))
            {
                ConfigureImporter(rendered, false);
                albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(rendered);
                tilingScale = new Vector2(1f / 12f, 1f / 18f);   // the tile is 12 m wide and 18 m tall
            }
            else
            {
                albedo = DesaturatedTexture("box_profile_metal_sheet", 1f);
                tilingScale = new Vector2(1f / 3f, 1f / 3f);
            }
        }
        else if (s.Set.StartsWith("gen:"))
        {
            albedo = SiteTextures.Get(s.Set.Substring("gen:".Length));
        }
        else
        {
            albedo = s.Desaturate > 0f ? DesaturatedTexture(s.Set, s.Desaturate) : LoadTexture(s.Set, "albedo");
            if (s.Normal) normal = LoadTexture(s.Set, "normal");
        }
        material.SetTexture("_BaseMap", albedo);
        material.SetTextureScale("_BaseMap", tilingScale);
        material.SetColor("_BaseColor", s.Tint);
        material.SetFloat("_Smoothness", s.Smoothness);
        if (normal != null)
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }
        else
        {
            material.SetTexture("_BumpMap", null);
            material.DisableKeyword("_NORMALMAP");
        }
        SetAlphaClip(material, s.AlphaClip);
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>
    /// A lit shop window rendered in Blender (Tools/Blender/shop_tiles.py), or null if the render is missing. The image
    /// is also a soft emission, so shops read as lit in the rain; the emission stays out of the light bake.
    /// </summary>
    public static Material ShopWindowMat(string kind)
    {
        string texPath = $"{GeneratedFolder}/Shop_{kind}.png";
        if (!Textured || !File.Exists(texPath)) return null;
        ConfigureImporter(texPath, false);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        var material = Mat("ShopWindow_" + kind, Color.white, 0.85f);
        material.SetTexture("_BaseMap", tex);
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f));
        material.SetTexture("_EmissionMap", tex);
        material.SetColor("_EmissionColor", new Color(0.55f, 0.52f, 0.47f));
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>A sign board: a generated text texture stretched over the board's front (UVs set by the caller).</summary>
    public static Material SignMat(string name, string text, string backgroundHex, string inkHex)
    {
        ColorUtility.TryParseHtmlString("#" + backgroundHex, out var background);
        if (!Textured) return Mat(name, background, 0.3f);
        var material = Mat(name, Color.white, 0.3f);
        material.SetTexture("_BaseMap", SiteTextures.Get($"sign:{text}:{backgroundHex}:{inkHex}"));
        material.SetTextureScale("_BaseMap", Vector2.one);
        EditorUtility.SetDirty(material);
        return material;
    }

    public const string SignFolder = "Assets/Textures/Signs";

    [System.Serializable] public class SignEntry { public string word; public string file; public string board; public string accent; }
    [System.Serializable] class SignList { public SignEntry[] signs; }

    /// <summary>The rendered shop signs (Tools/signs.py), or null when they are missing or the look is grey-box.</summary>
    public static SignEntry[] ShopSigns()
    {
        string path = SignFolder + "/signs.json";
        if (!Textured || !File.Exists(path)) return null;
        return JsonUtility.FromJson<SignList>(File.ReadAllText(path)).signs;
    }

    /// <summary>The material for a rendered sign face: clamped, mipmapped, 2048 wide on Quest.</summary>
    public static Material SignFaceMat(SignEntry sign)
    {
        string texPath = $"{SignFolder}/{sign.file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        if (importer != null)
        {
            var android = importer.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.maxTextureSize != 2048 || importer.wrapMode != TextureWrapMode.Clamp
                || importer.npotScale != TextureImporterNPOTScale.None)
            {
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = 4096;
                android.overridden = true;
                android.maxTextureSize = 2048;
                android.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
        }
        var material = Mat("SignFace_" + Path.GetFileNameWithoutExtension(sign.file), Color.white, 0.3f);
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        material.SetTextureScale("_BaseMap", Vector2.one);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void SetAlphaClip(Material material, bool on)
    {
        material.SetFloat("_AlphaClip", on ? 1f : 0f);
        material.SetFloat("_Cutoff", 0.5f);
        if (on) material.EnableKeyword("_ALPHATEST_ON"); else material.DisableKeyword("_ALPHATEST_ON");
        material.SetOverrideTag("RenderType", on ? "TransparentCutout" : "Opaque");
        material.renderQueue = on ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;
    }

    static Texture2D LoadTexture(string set, string kind)
    {
        string folder = $"{PolyHaven}/{set}";
        foreach (var file in Directory.GetFiles(folder, $"{set}_{kind}_*.jpg"))
        {
            string path = file.Replace('\\', '/');
            ConfigureImporter(path, kind == "normal");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null) return texture;
        }
        Debug.LogError($"[SiteLook] Missing texture {set} {kind} in {folder}");
        return null;
    }

    /// <summary>
    /// The set's albedo with its colour pulled towards grey and its brightness normalised to a mean of 0.5,
    /// so the material tint decides the final colour. Written once to the generated folder.
    /// </summary>
    static Texture2D DesaturatedTexture(string set, float amount)
    {
        Directory.CreateDirectory(GeneratedFolder);
        string path = $"{GeneratedFolder}/{set}_grey{Mathf.RoundToInt(amount * 100)}.png";
        if (!File.Exists(path))
        {
            string source = Directory.GetFiles($"{PolyHaven}/{set}", $"{set}_albedo_*.jpg")[0];
            var photo = new Texture2D(2, 2);
            photo.LoadImage(File.ReadAllBytes(source));
            var pixels = photo.GetPixels();
            float mean = 0f;
            foreach (var c in pixels) mean += c.grayscale;
            mean /= pixels.Length;
            float gain = 0.5f / Mathf.Max(mean, 0.01f);
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                float grey = c.grayscale;
                var mixed = Color.Lerp(c, new Color(grey, grey, grey), amount) * gain;
                mixed.a = 1f;
                pixels[i] = mixed;
            }
            var output = new Texture2D(photo.width, photo.height, TextureFormat.RGBA32, true);
            output.SetPixels(pixels);
            output.Apply();
            File.WriteAllBytes(path, output.EncodeToPNG());
            Object.DestroyImmediate(output);
            Object.DestroyImmediate(photo);
            AssetDatabase.ImportAsset(path);
        }
        ConfigureImporter(path, false);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Import settings for Quest: mipmaps, ASTC on Android, normal maps as normal maps, 1K except the plank and slabs.</summary>
    static void ConfigureImporter(string path, bool normalMap)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) return;
        bool near = path.Contains("fine_grained_wood") || path.Contains("concrete_floor") || path.Contains("concrete_wall_006");
        int max = near ? 2048 : 1024;
        bool grazing = path.Contains("asphalt") || path.Contains("pavement") || path.Contains("concrete_floor");
        var android = importer.GetPlatformTextureSettings("Android");
        bool changed = importer.textureType != (normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default)
            || !importer.mipmapEnabled || importer.anisoLevel != (grazing ? 4 : 1)
            || !android.overridden || android.maxTextureSize != max || android.format != TextureImporterFormat.ASTC_6x6;
        if (!changed) return;
        importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = grazing ? 4 : 1;
        importer.maxTextureSize = max;
        android.overridden = true;
        android.maxTextureSize = max;
        android.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    /// <summary>
    /// A 3 m x 3 m facade tile: coloured plaster (from the grey plaster photo), one window with a white frame, a mullion,
    /// a sill, a dirt streak under the sill and a slab band at floor level. Generated once per colour.
    /// </summary>
    static Texture2D FacadeTexture(string colourName)
    {
        Directory.CreateDirectory(GeneratedFolder);
        // Rendered in Blender from a real 3D bay (Tools/Blender/facade_tiles.py): same layout, with reveal shadows,
        // a lowered roller shutter, sash frames, a net curtain and rain streaks. Used when present.
        string rendered = $"{GeneratedFolder}/Facade3_{colourName}.png";
        if (File.Exists(rendered))
        {
            ConfigureImporter(rendered, false);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(rendered);
        }
        string path = $"{GeneratedFolder}/Facade2_{colourName}.png";
        if (!File.Exists(path))
        {
            const int size = 512;
            const float pxPerMetre = size / Bay;
            var plaster = new Texture2D(2, 2);
            plaster.LoadImage(File.ReadAllBytes($"{PolyHaven}/grey_plaster_02/grey_plaster_02_albedo_1k.jpg"));
            Color colour = FacadeColours[colourName];
            float plasterMean = 0.55f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float mx = x / pxPerMetre, my = y / pxPerMetre;   // metres inside the tile, y up from the floor
                    // Plaster photo at 1.5 m per repeat, its brightness variation applied to the facade colour.
                    var p = plaster.GetPixelBilinear(mx / 3f, my / 3f);
                    float shade = Mathf.Lerp(1f, Mathf.Clamp((p.r + p.g + p.b) / 3f / plasterMean, 0.75f, 1.2f), 0.45f);
                    Color c = colour * shade;
                    // Slab band at floor level in a contrasting, lighter paint (street-view-notes: coloured slab bands).
                    if (my < 0.25f) c = Color.Lerp(c, new Color(0.93f, 0.91f, 0.86f) * shade, 0.75f);
                    // Roller shutter box above the window (panjur kutusu), white PVC.
                    if (mx > 0.85f && mx < 2.15f && my >= 2.4f && my < 2.6f) c = new Color(0.88f, 0.88f, 0.86f) * (my < 2.43f ? 0.8f : 1f);
                    // Dirt streak below the sill.
                    if (mx > 0.85f && mx < 2.15f && my > 0.3f && my < 0.82f) c *= Mathf.Lerp(0.85f, 1f, (0.82f - my) / 0.52f);
                    // Sill.
                    if (mx > 0.78f && mx < 2.22f && my >= 0.82f && my < 0.9f) c = new Color(0.78f, 0.77f, 0.74f);
                    // Window: frame, glass, mullion.
                    if (mx > 0.85f && mx < 2.15f && my >= 0.9f && my < 2.4f)
                    {
                        bool frame = mx < 0.92f || mx > 2.08f || my < 0.97f || my > 2.33f || Mathf.Abs(mx - 1.5f) < 0.03f;
                        if (frame)
                        {
                            c = new Color(0.86f, 0.86f, 0.84f);
                        }
                        else
                        {
                            float t = (my - 0.97f) / 1.36f;
                            c = Color.Lerp(new Color(0.1f, 0.12f, 0.15f), new Color(0.3f, 0.34f, 0.39f), t * 0.8f + (mx < 1.5f ? 0.1f : 0f));
                        }
                    }
                    c.a = 1f;
                    pixels[y * size + x] = c;
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(plaster);
            AssetDatabase.ImportAsset(path);
        }
        ConfigureImporter(path, false);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------------------------------------------------------------- meshes

    /// <summary>
    /// A box mesh of the given size, centred on its origin, with UVs in metres. Side faces: u runs along the face
    /// (right as seen from outside), v up from the bottom edge. Top and bottom: u along x, v along z.
    /// Along u, the leftover beyond whole 3 m bays is split between both ends, so windows sit centred on a wall.
    /// With wholeBays (window facades), side faces instead stretch u so the wall holds a whole number of bays: a
    /// leftover over ~1.7 m would otherwise leave a cut window at each end, and two attached blocks' half windows met
    /// at the shared wall as one window spanning both buildings (user feedback 2026-12-07).
    /// </summary>
    public static Mesh BoxMesh(Vector3 size, bool wholeBays = false) => BoxMesh(size, wholeBays, null);

    /// <summary>
    /// A box whose UVs are world coordinates in metres when <paramref name="anchor"/> (the box's world centre) is
    /// given, so neighbouring pieces of the same paving or asphalt continue one pattern across their joints (user
    /// feedback 2026-12-10: the sidewalk joints showed). Not cached: each piece has its own UVs.
    /// </summary>
    public static Mesh BoxMesh(Vector3 size, bool wholeBays, Vector3? anchor) => BoxMesh(size, wholeBays, anchor, 1);

    /// <summary>
    /// As above, with the faces along z cut into <paramref name="zSegments"/> strips, so the mesh can bend along its
    /// length (the plank, PlankMotion). Not cached when cut.
    /// </summary>
    public static Mesh BoxMesh(Vector3 size, bool wholeBays, Vector3? anchor, int zSegments)
    {
        var key = Vector3Int.RoundToInt(size * 100f);
        var cache = wholeBays ? wholeBayMeshes : boxMeshes;
        zSegments = Mathf.Max(1, zSegments);
        bool cacheable = anchor == null && zSegments == 1;
        if (cacheable && cache.TryGetValue(key, out var cached) && cached != null) return cached;

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        Vector3 half = size / 2f;
        Vector3[] faceNormals = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.up, Vector3.down };
        foreach (var n in faceNormals)
        {
            bool side = n.y == 0f;
            Vector3 up = side ? Vector3.up : Vector3.forward;
            Vector3 right = Vector3.Cross(n, up);
            float width = Mathf.Abs(Vector3.Dot(size, right));
            float height = Mathf.Abs(Vector3.Dot(size, up));
            float depth = Mathf.Abs(Vector3.Dot(half, n));
            float uStart = -(width % Bay) / 2f;
            float uLength = width;
            if (wholeBays && side)
            {
                uStart = 0f;
                uLength = Mathf.Max(1, Mathf.Round(width / Bay)) * Bay;
            }
            float vStart = side ? 0f : -(height % Bay) / 2f;
            int baseIndex = vertices.Count;
            // A grid of (na + 1) x (nb + 1) vertices: a runs left to right, b bottom to top; the axis along z is cut.
            int na = Mathf.Abs(right.z) > 0.5f ? zSegments : 1;
            int nb = Mathf.Abs(up.z) > 0.5f ? zSegments : 1;
            for (int j = 0; j <= nb; j++)
            {
                for (int i = 0; i <= na; i++)
                {
                    float a = (float)i / na;   // 0 left, 1 right
                    float b = (float)j / nb;   // 0 bottom, 1 top
                    Vector3 p = n * depth + right * (a - 0.5f) * width + up * (b - 0.5f) * height;
                    vertices.Add(p);
                    normals.Add(n);
                    if (anchor is Vector3 c)
                        uvs.Add(new Vector2(Vector3.Dot(p + c, right), Vector3.Dot(p + c, up)));
                    else
                        uvs.Add(new Vector2(uStart + a * uLength, vStart + b * height));
                }
            }
            // Each cell's corners: 0 bottom-left, 1 bottom-right, 2 top-right, 3 top-left; clockwise seen from outside.
            for (int j = 0; j < nb; j++)
            {
                for (int i = 0; i < na; i++)
                {
                    int c0 = baseIndex + j * (na + 1) + i, c1 = c0 + 1, c3 = c0 + na + 1, c2 = c3 + 1;
                    triangles.AddRange(new[] { c0, c3, c2, c0, c2, c1 });
                }
            }
        }
        var mesh = new Mesh { name = $"Box_{size.x:0.##}x{size.y:0.##}x{size.z:0.##}" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        // Lightmap UVs (uv2): the metre UVs overlap and run past 0-1, so the lightmapper needs its own set.
        Unwrapping.GenerateSecondaryUVSet(mesh);
        if (cacheable) cache[key] = mesh;
        return mesh;
    }
}
