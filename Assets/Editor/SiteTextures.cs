// Procedural textures for the textured look, drawn from the Turkish street references
// (C:\Projects\turkey-street-references: FACTS.md files, street-view-notes/NOTES.md):
// grey interlocking "kilit" pavers, painted curbs, orange hollow-brick infill, balcony railings, roller shutters,
// wire-mesh fencing and shop or site signs with Turkish words in a small built-in bitmap font.
// Each texture is written once as a PNG under Assets/Materials/Site/Generated (the version in the file name
// changes when a generator changes) and imported with the Quest settings of SiteLook.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SiteTextures
{
    const string GeneratedFolder = "Assets/Materials/Site/Generated";
    const string PolyHaven = "Assets/ThirdParty/PolyHaven";
    const int Version = 1;

    /// <summary>
    /// The texture for a generator key: "kilit", "curb_redwhite", "brick", "railing", "shutter", "mesh",
    /// or "sign:TEXT:RRGGBB:RRGGBB" (background, then text colour).
    /// </summary>
    public static Texture2D Get(string key)
    {
        Directory.CreateDirectory(GeneratedFolder);
        string safe = key.Replace(':', '_').Replace(' ', '-');
        string path = $"{GeneratedFolder}/gen{Version}_{Ascii(safe)}.png";
        if (!File.Exists(path))
        {
            Texture2D texture = key switch
            {
                "kilit" => Kilit(),
                "curb_redwhite" => CurbStripes(new Color(0.72f, 0.12f, 0.1f), new Color(0.9f, 0.9f, 0.88f)),
                "curb_yellowblack" => CurbStripes(new Color(0.85f, 0.7f, 0.12f), new Color(0.12f, 0.12f, 0.12f)),
                "brick" => Brick(),
                "railing" => Railing(),
                "shutter" => Shutter(),
                "mesh" => WireMesh(),
                "clouds" => Clouds(),
                "tank" => Tank(),
                _ when key.StartsWith("sign:") => Sign(key),
                _ => null,
            };
            if (texture == null)
            {
                Debug.LogError("[SiteTextures] Unknown generator " + key);
                return null;
            }
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer != null)
        {
            bool alpha = key == "mesh";
            bool sign = key.StartsWith("sign:");
            var android = importer.GetPlatformTextureSettings("Android");
            if (!importer.mipmapEnabled || !android.overridden || importer.alphaIsTransparency != alpha
                || importer.wrapMode != (sign ? TextureWrapMode.Clamp : TextureWrapMode.Repeat))
            {
                importer.textureType = TextureImporterType.Default;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = alpha;
                importer.wrapMode = sign ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.anisoLevel = key == "kilit" ? 4 : 1;
                importer.maxTextureSize = 1024;
                android.overridden = true;
                android.maxTextureSize = key == "kilit" ? 1024 : 512;
                android.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static string Ascii(string s)
    {
        var map = new Dictionary<char, char> { { 'Ç', 'C' }, { 'Ğ', 'G' }, { 'İ', 'I' }, { 'Ö', 'O' }, { 'Ş', 'S' }, { 'Ü', 'U' } };
        var chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++) if (map.TryGetValue(chars[i], out var c)) chars[i] = c;
        return new string(chars);
    }

    static Texture2D Photo(string set)
    {
        var photo = new Texture2D(2, 2);
        photo.LoadImage(File.ReadAllBytes(Directory.GetFiles($"{PolyHaven}/{set}", $"{set}_albedo_*.jpg")[0]));
        return photo;
    }

    static Texture2D Finish(Color[] pixels, int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        t.SetPixels(pixels);
        t.Apply();
        return t;
    }

    static float Hash(int x, int y)
    {
        unchecked
        {
            int n = x * 374761393 + y * 668265263;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0xffff) / 65535f;
        }
    }

    /// <summary>
    /// Grey "kilit" interlocking pavers, 1.2 m per repeat: rows of 0.2 m x 0.15 m stones in running bond, the vertical
    /// joints stepped halfway up each row (the double-T outline seen from above), per-stone shade, concrete grain.
    /// FACTS: 10x20 cm double-T, grey in the Marmara region (street-view-notes: Gebze, Izmit).
    /// </summary>
    static Texture2D Kilit()
    {
        const int size = 1024;
        const float metres = 1.2f, stoneW = 0.2f, stoneH = 0.15f, joint = 0.006f, step = 0.025f;
        var grain = Photo("concrete_floor");
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float x = px / (float)size * metres, y = py / (float)size * metres;
                int row = Mathf.FloorToInt(y / stoneH);
                float yIn = y - row * stoneH;
                float shift = (row % 2) * stoneW / 2f + (yIn > stoneH / 2f ? step : 0f);
                float xs = x + shift;
                int col = Mathf.FloorToInt(xs / stoneW);
                float xIn = xs - col * stoneW;
                bool horizontalJoint = yIn < joint;
                bool verticalJoint = xIn < joint;
                // The small horizontal joint where the vertical joint steps, at mid-row.
                bool stepJoint = Mathf.Abs(yIn - stoneH / 2f) < joint / 2f && (xs - Mathf.Floor(xs / stoneW) * stoneW) < step;
                var g = grain.GetPixelBilinear(x / 2f, y / 2f);
                float grainShade = Mathf.Lerp(1f, g.grayscale / 0.45f, 0.35f);
                float stoneShade = 0.9f + Hash(col * 7 + (int)(shift * 1000), row) * 0.18f;
                float b = 0.56f * stoneShade * grainShade;
                // Worn, darker edges on each stone.
                float edge = Mathf.Min(Mathf.Min(xIn, stoneW - xIn), Mathf.Min(yIn, stoneH - yIn));
                if (edge < 0.012f) b *= 0.9f;
                if (horizontalJoint || verticalJoint || stepJoint) b = 0.22f + Hash(px, py) * 0.05f;
                pixels[py * size + px] = new Color(b, b * 0.995f, b * 0.98f, 1f);
            }
        }
        Object.DestroyImmediate(grain);
        return Finish(pixels, size, size);
    }

    /// <summary>Painted curb, 1 m per repeat: a checker of 0.5 m, so the stripes run along a curb on its sides and its top.</summary>
    static Texture2D CurbStripes(Color a, Color b)
    {
        const int size = 256;
        var grain = Photo("concrete_wall_006");
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool first = (x < size / 2) != (y < size / 2);
                var g = grain.GetPixelBilinear(x / (float)size, y / (float)size).grayscale;
                // Worn paint: patches of grey concrete show through.
                bool worn = Hash(x / 6, y / 6) > 0.9f;
                Color c = worn ? new Color(0.6f, 0.6f, 0.58f) : (first ? a : b);
                c *= Mathf.Lerp(1f, g / 0.45f, 0.3f);
                c.a = 1f;
                pixels[y * size + x] = c;
            }
        }
        Object.DestroyImmediate(grain);
        return Finish(pixels, size, size);
    }

    /// <summary>
    /// Orange hollow-brick infill, 1.2 m per repeat: 0.29 m x 0.19 m blocks in running bond with grey mortar
    /// (construction-site FACTS and photos: orange hollow brick on the lower floors).
    /// </summary>
    static Texture2D Brick()
    {
        const int size = 512;
        const float metres = 1.2f, w = 0.3f, h = 0.2f, mortar = 0.012f;
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float x = px / (float)size * metres, y = py / (float)size * metres;
                int row = Mathf.FloorToInt(y / h);
                float xs = x + (row % 2) * w / 2f;
                int col = Mathf.FloorToInt(xs / w);
                float xIn = xs - col * w, yIn = y - row * h;
                Color c;
                if (xIn < mortar || yIn < mortar)
                {
                    float m = 0.62f + Hash(px, py) * 0.08f;
                    c = new Color(m, m * 0.98f, m * 0.94f);
                }
                else
                {
                    float shade = 0.85f + Hash(col, row) * 0.25f;
                    float speck = 0.94f + Hash(px * 3, py * 5) * 0.08f;
                    c = new Color(0.78f, 0.45f, 0.29f) * shade * speck;
                }
                c.a = 1f;
                pixels[py * size + px] = c;
            }
        }
        return Finish(pixels, size, size);
    }

    /// <summary>
    /// Balcony railing, 1 m per repeat, opaque (alpha test is costly on Quest): light metal bars every 0.12 m and a top
    /// rail over the dark balcony behind.
    /// </summary>
    static Texture2D Railing()
    {
        const int size = 256;
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float x = px / (float)size, y = py / (float)size;
                float xb = x % 0.125f;
                bool bar = xb < 0.018f || y > 0.92f || (y > 0.06f && y < 0.1f);
                float shadow = Mathf.Lerp(0.2f, 0.32f, y);
                Color c = bar ? new Color(0.78f, 0.78f, 0.76f) * (0.92f + y * 0.1f) : new Color(shadow, shadow * 0.98f, shadow * 0.96f);
                c.a = 1f;
                pixels[py * size + px] = c;
            }
        }
        return Finish(pixels, size, size);
    }

    /// <summary>Roller shutter (kepenk), 1 m per repeat: 5 cm galvanised slats with a shadow line each.</summary>
    static Texture2D Shutter()
    {
        const int size = 256;
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float y = py / (float)size;
                float s = (y % 0.05f) / 0.05f;
                float b = s < 0.15f ? 0.38f : Mathf.Lerp(0.72f, 0.6f, s);
                b *= 0.95f + Hash(px / 8, py) * 0.08f;
                pixels[py * size + px] = new Color(b, b, b * 1.02f, 1f);
            }
        }
        return Finish(pixels, size, size);
    }

    /// <summary>Smooth noise that tiles: value noise on a lattice of cells x cells, five octaves, about 0..1.</summary>
    static float TilingNoise(float u, float v, int cells, int seed)
    {
        float sum = 0f, weight = 0.5f, total = 0f;
        for (int octave = 0; octave < 5; octave++, cells *= 2, weight *= 0.5f)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0f, 1f, x - x0), fy = Mathf.SmoothStep(0f, 1f, y - y0);
            int o = seed + octave * 131;
            float At(int i, int j) => Hash((i % cells + cells) % cells + o, (j % cells + cells) % cells + o * 3);
            sum += weight * Mathf.Lerp(Mathf.Lerp(At(x0, y0), At(x0 + 1, y0), fx), Mathf.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), fx), fy);
            total += weight;
        }
        return sum / total;
    }

    /// <summary>A closed rain-cloud layer for the sky dome (Sky Clouds shader): soft grey, 0.5 on average.</summary>
    static Texture2D Clouds()
    {
        const int size = 512;
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float u = px / (float)size, v = py / (float)size;
                // The lattice bent by a second noise: torn edges instead of round blots.
                float bend = (TilingNoise(u, v, 3, 7) - 0.5f) * 0.22f;
                float n = TilingNoise(u + bend, v - bend, 4, 41);
                float b = Mathf.Clamp01(0.5f + (n - 0.5f) * 2.1f);
                pixels[py * size + px] = new Color(b, b, b, 1f);
            }
        }
        return Finish(pixels, size, size);
    }

    /// <summary>Painted steel of the water tower, once around: plates with weld seams, rain streaks, rust at the seams.</summary>
    static Texture2D Tank()
    {
        const int width = 512, height = 256;
        var pixels = new Color[width * height];
        for (int py = 0; py < height; py++)
        {
            for (int px = 0; px < width; px++)
            {
                float u = px / (float)width, v = py / (float)height;
                float streak = TilingNoise(u, 0f, 24, 5);
                float below = Mathf.Repeat(1f - v, 0.5f) / 0.5f;   // 0 right under a seam (or the rim), 1 at the next one
                float dirt = Mathf.Clamp01((streak - 0.42f) * 3f) * Mathf.Pow(1f - below, 0.8f) * 0.5f;
                dirt += (TilingNoise(u, v, 6, 17) - 0.5f) * 0.25f + (1f - v) * 0.12f;
                var paint = Color.Lerp(new Color(0.74f, 0.76f, 0.77f), new Color(0.36f, 0.35f, 0.31f), Mathf.Clamp01(dirt));
                float rust = Mathf.Clamp01((TilingNoise(u, 0.3f, 40, 29) - 0.55f) * 5f) * Mathf.Pow(1f - below, 5f);
                paint = Color.Lerp(paint, new Color(0.42f, 0.24f, 0.14f), rust * 0.7f);
                bool seam = Mathf.Repeat(u * 12f, 1f) < 0.03f || Mathf.Abs(v - 0.5f) < 0.006f || v < 0.012f || v > 0.985f;
                if (seam) paint *= 0.72f;
                paint.a = 1f;
                pixels[py * width + px] = paint;
            }
        }
        return Finish(pixels, width, height);
    }

    /// <summary>Welded wire mesh fence panel, 1 m per repeat, alpha cut out: 5 cm x 20 cm grid, green-grey wire.</summary>
    static Texture2D WireMesh()
    {
        const int size = 256;
        var pixels = new Color[size * size];
        for (int py = 0; py < size; py++)
        {
            for (int px = 0; px < size; px++)
            {
                float x = px / (float)size, y = py / (float)size;
                bool wire = (x % 0.05f) < 0.008f || (y % 0.2f) < 0.008f;
                pixels[py * size + px] = wire ? new Color(0.36f, 0.45f, 0.38f, 1f) : new Color(0.36f, 0.45f, 0.38f, 0f);
            }
        }
        return Finish(pixels, size, size);
    }

    // ---------------------------------------------------------------- signs

    /// <summary>A sign board: "sign:TEXT:background:text" with hex colours. 1024 x 256, a thin border, text centred.</summary>
    static Texture2D Sign(string key)
    {
        var parts = key.Split(':');
        string text = parts[1];
        ColorUtility.TryParseHtmlString("#" + parts[2], out var background);
        ColorUtility.TryParseHtmlString("#" + parts[3], out var ink);
        const int w = 1024, h = 256;
        var pixels = new Color[w * h];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = background;
        // Border.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (x < 10 || x >= w - 10 || y < 10 || y >= h - 10) pixels[y * w + x] = Color.Lerp(background, ink, 0.6f);
        // Text: glyphs of 5 x 9 cells (7 body rows, one accent row above and one below), 1 cell spacing.
        int cell = Mathf.Min((w - 80) / Mathf.Max(1, text.Length * 6), (h - 40) / 10);
        int textW = text.Length * 6 * cell - cell, textH = 9 * cell;
        int ox = (w - textW) / 2, oy = (h - textH) / 2;
        for (int i = 0; i < text.Length; i++)
        {
            var rows = Glyph(text[i]);
            if (rows == null) continue;
            for (int r = 0; r < 9; r++)
            {
                for (int c = 0; c < 5; c++)
                {
                    if (rows[r][c] != '#') continue;
                    int x0 = ox + (i * 6 + c) * cell, y0 = oy + (8 - r) * cell;
                    for (int y = y0; y < y0 + cell; y++)
                        for (int x = x0; x < x0 + cell; x++)
                            if (x >= 0 && x < w && y >= 0 && y < h) pixels[y * w + x] = ink;
                }
            }
        }
        // A little weathering.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = pixels[y * w + x] * (0.93f + Hash(x / 4, y / 4) * 0.07f);
                p.a = 1f;
                pixels[y * w + x] = p;
            }
        return Finish(pixels, w, h);
    }

    static readonly Dictionary<char, string[]> Body = new Dictionary<char, string[]>
    {
        { 'A', new[] { " ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" } },
        { 'B', new[] { "#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### " } },
        { 'C', new[] { " ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### " } },
        { 'D', new[] { "#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### " } },
        { 'E', new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####" } },
        { 'F', new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    " } },
        { 'G', new[] { " ### ", "#   #", "#    ", "# ###", "#   #", "#   #", " ### " } },
        { 'H', new[] { "#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" } },
        { 'I', new[] { " ### ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### " } },
        { 'J', new[] { "  ###", "   # ", "   # ", "   # ", "   # ", "#  # ", " ##  " } },
        { 'K', new[] { "#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #" } },
        { 'L', new[] { "#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####" } },
        { 'M', new[] { "#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #" } },
        { 'N', new[] { "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #", "#   #" } },
        { 'O', new[] { " ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " } },
        { 'P', new[] { "#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    " } },
        { 'R', new[] { "#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #" } },
        { 'S', new[] { " ####", "#    ", "#    ", " ### ", "    #", "    #", "#### " } },
        { 'T', new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  " } },
        { 'U', new[] { "#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " } },
        { 'V', new[] { "#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  " } },
        { 'Y', new[] { "#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  " } },
        { 'Z', new[] { "#####", "    #", "   # ", "  #  ", " #   ", "#    ", "#####" } },
        { '.', new[] { "     ", "     ", "     ", "     ", "     ", " ##  ", " ##  " } },
        { '-', new[] { "     ", "     ", "     ", " ### ", "     ", "     ", "     " } },
        { ' ', new[] { "     ", "     ", "     ", "     ", "     ", "     ", "     " } },
    };

    /// <summary>Nine rows: accent row, seven body rows, row below (cedilla). Turkish letters are a base letter plus a mark.</summary>
    static string[] Glyph(char ch)
    {
        string above = "     ", below = "     ";
        char baseChar = ch;
        switch (ch)
        {
            case 'Ç': baseChar = 'C'; below = "  #  "; break;
            case 'Ş': baseChar = 'S'; below = "  #  "; break;
            case 'Ğ': baseChar = 'G'; above = " ### "; break;
            case 'Ö': baseChar = 'O'; above = " # # "; break;
            case 'Ü': baseChar = 'U'; above = " # # "; break;
            case 'İ': baseChar = 'I'; above = "  #  "; break;
        }
        if (!Body.TryGetValue(baseChar, out var body)) return null;
        var rows = new string[9];
        rows[0] = above;
        for (int i = 0; i < 7; i++) rows[i + 1] = body[i];
        rows[8] = below;
        return rows;
    }
}
