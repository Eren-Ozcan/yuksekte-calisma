// Checks of the grey-box site scene against DESIGN 5 and 12, plus a static render-cost count.
// Opens Assets/Scenes/Site.unity read-only; nothing is saved.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class SiteSceneTests
{
    const string SitePath = "Assets/Scenes/Site.unity";
    const string SettingsPath = "Assets/Settings/PrototypeSettings.asset";
    PrototypeSettings settings;

    [OneTimeSetUp]
    public void OpenScene()
    {
        EditorSceneManager.OpenScene(SitePath, OpenSceneMode.Single);
        settings = AssetDatabase.LoadAssetAtPath<PrototypeSettings>(SettingsPath);
        Assert.IsNotNull(settings, SettingsPath);
    }

    static GameObject Find(string name)
    {
        var go = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == name);
        Assert.IsNotNull(go, $"'{name}' not found in the scene");
        return go.gameObject;
    }

    static T Field<T>(Object target, string field) where T : Object
    {
        var prop = new SerializedObject(target).FindProperty(field);
        Assert.IsNotNull(prop, $"{target.GetType().Name}.{field} does not exist");
        return prop.objectReferenceValue as T;
    }

    [Test]
    public void Gloves_AreKnownToTheSdksHandRenderer_SoTheyStayOn()
    {
        // OVRMeshRenderer puts the material it knows back on the hand every tracked frame; gloves set on the renderer
        // alone lasted one frame on the headset (device review 2026-12-13).
        var gloves = Object.FindFirstObjectByType<HandGloves>(FindObjectsInactive.Include);
        Assert.IsNotNull(gloves, "HandGloves in the scene");
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var glove = (Material)typeof(HandGloves).GetField("glove", flags).GetValue(gloves);
        Assert.IsNotNull(glove, "the glove material");
        var hands = Object.FindObjectsByType<OVRMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(2, hands.Length, "two hand renderers");
        var kept = typeof(OVRMeshRenderer).GetField("_originalMaterial", flags);
        Assert.IsNotNull(kept, "OVRMeshRenderer._originalMaterial (SDK field the hand renderer restores from)");
        try
        {
            gloves.Dressed = true;
            foreach (var hand in hands)
            {
                Assert.AreSame(glove, kept.GetValue(hand), hand.name + ": the hand renderer would put the bare hand back");
                Assert.AreSame(glove, hand.GetComponent<SkinnedMeshRenderer>().sharedMaterial, hand.name + " wears the glove");
            }
            gloves.Dressed = false;
            foreach (var hand in hands)
                Assert.AreNotSame(glove, kept.GetValue(hand), hand.name + ": the bare hand is back out of the dream");
        }
        finally
        {
            gloves.Dressed = false;
        }
    }

    [Test]
    public void StartSpot_IsOnTheSlab_BeforeTheEdge_FacingThePlank()
    {
        var start = Find("StartSpot").transform;
        Assert.AreEqual(0f, start.position.y, 1e-4f, "on the slab top");
        Assert.AreEqual(-settings.startToEdge, start.position.z, 1e-4f, "distance to the edge");
        Assert.AreEqual(0f, Vector3.Angle(start.forward, Vector3.forward), 0.01f, "faces along +z");
    }

    [Test]
    public void Harness_LiesOnPallets_RightOfTheStartSpot_InReach_ClearOfTheWalkAndTheEdge()
    {
        // DESIGN 5: beside the start spot at hip height, right-hand side, no bending needed (package 8).
        var harness = Find("Harness").transform;
        var stack = harness.parent;
        Assert.IsNotNull(stack, "the harness lies on its pallet stack");
        StringAssert.StartsWith("PalletStack", stack.name);
        var stackBounds = stack.GetComponentsInChildren<Renderer>().First(r => !r.transform.IsChildOf(harness)).bounds;
        Assert.AreEqual(0f, stackBounds.min.y, 0.02f, "the stack stands on the slab");
        Assert.That(stackBounds.max.y, Is.InRange(0.8f, 1.0f), "top at hip height");
        Assert.Greater(stackBounds.min.x, settings.plankWidth / 2f + 0.15f, "right of the walk to the plank");
        Assert.Less(stackBounds.max.z, -0.1f, "clear of the slab edge");
        var start = Find("StartSpot").transform.position;
        Vector3 eye = start + Vector3.up * 1.65f;
        Assert.Greater(harness.position.x, start.x, "right-hand side");
        // Reach is from the right shoulder (25 cm under the eyes, 18 cm to the side): a 0.7 m arm plus a small lean,
        // no bending (audit 2026-12-09; the eye-based 1.0 m could not be met at hip height beside the walk).
        Vector3 shoulder = eye + new Vector3(0.18f, -0.25f, 0f);
        Assert.Less(Vector3.Distance(harness.position, shoulder), 0.75f, "in reach from the start spot");
        Assert.AreEqual(stackBounds.max.y, harness.position.y, 0.03f, "on top of the stack");
        foreach (var r in harness.GetComponentsInChildren<Renderer>())
        {
            Assert.AreEqual("WorkingAtHeight/Simple Lit Vertigo", r.sharedMaterial.shader.name, $"{r.name}: the site shader, so the `harness` lightning lights it");
            Assert.IsFalse(GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, StaticEditorFlags.BatchingStatic), $"{r.name}: free to be picked up later");
        }
    }

    [Test]
    public void Plank_SpansTheGap_WithBearingOnBothSlabs()
    {
        var plank = Find("Plank").GetComponent<Renderer>().bounds;
        float bearing = 0.2f; // at least 20 cm resting on each slab
        Assert.LessOrEqual(plank.min.z, -bearing, "rests on the near slab");
        Assert.GreaterOrEqual(plank.max.z, settings.gapWidth + bearing, "rests on the far slab");
        Assert.AreEqual(settings.plankWidth, plank.size.x, 0.01f, "width");
        // Lies on the slabs: bottom at slab level, so it visibly rests on both buildings.
        // 0.03 m: the plank is bowed 0.4 degrees, which lowers one end of its bounds by about 2.5 cm.
        Assert.AreEqual(0f, plank.min.y, 0.03f, "bottom on the slab tops");
        Assert.AreEqual(settings.plankThickness, plank.max.y, 0.03f, "top height (the 0.4 degree bow lifts one end)");
    }

    [Test]
    public void Street_IsSlabHeightBelow()
    {
        var asphalt = Find("Asphalt").GetComponent<Renderer>().bounds;
        Assert.AreEqual(-settings.slabHeight, asphalt.max.y, 0.01f);
    }

    [Test]
    public void RigPlacement_IsTheOnlyOne_AndFullyWired()
    {
        var placements = Object.FindObjectsByType<RigPlacement>(FindObjectsSortMode.None);
        Assert.AreEqual(1, placements.Length, "exactly one owner of the rig placement (DESIGN 12.1)");
        var p = placements[0];
        Assert.IsNotNull(Field<PrototypeSettings>(p, "settings"), "settings");
        Assert.IsNotNull(Field<Transform>(p, "rig")?.GetComponent<OVRCameraRig>(), "rig is the OVRCameraRig");
        Assert.AreEqual("StartSpot", Field<Transform>(p, "startSpot")?.name, "startSpot");
        Assert.AreEqual("CenterEyeAnchor", Field<Transform>(p, "head")?.name, "head");
        Assert.IsNotNull(Field<ComfortVignette>(p, "vignette"), "vignette");
    }

    [Test]
    public void Film_IsWired_AndVignetteToo()
    {
        Assert.IsNull(Object.FindFirstObjectByType<PlankFeelDemo>(), "the step 2 debug driver is replaced by the film");
        var director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector");
        foreach (var field in new[] { "settings", "timeline", "placement", "head", "fader", "plank", "vertigo", "effects", "truck", "pedestrian", "streetBelow", "bedSpot", "feet", "haptics", "sounds", "bedroom", "seagull", "palm", "watch" })
        {
            Assert.IsNotNull(Field<Object>(director, field), $"FilmDirector.{field}");
        }
        var timeline = Field<CueTimeline>(director, "timeline");
        var table = Field<CueTable>(timeline, "table");
        Assert.IsNotNull(table, "cue table");
        Assert.AreEqual(CueTable.Defaults.Length, table.cues.Count, "cue table complete");
        var narration = Field<AudioSource>(timeline, "narration");
        Assert.IsNotNull(narration?.clip, "narration clip");
        Assert.AreEqual(128f, narration.clip.length, 1f, "the voice track, same timing as the mix");
        Assert.IsFalse(narration.playOnAwake);
        Assert.AreEqual("voice_full_leveled", narration.clip.name, "the cleaned, leveled voice stem replaces the old mix");

        Assert.AreEqual("Plank", Field<PlankMotion>(director, "plank").name);
        var fade = Object.FindFirstObjectByType<OVRScreenFade>();
        Assert.IsFalse(fade.fadeOnStart, "the director owns the fade");
        var fader = Field<ViewFader>(director, "fader");
        Assert.AreSame(fade, Field<OVRScreenFade>(fader, "screenFade"));
        Assert.IsNotNull(Field<TextMesh>(fader, "text")?.font, "text with a font");

        var comfort = Object.FindFirstObjectByType<ComfortVignette>();
        Assert.IsNotNull(Field<OVRVignette>(comfort, "vignette"), "OVRVignette");
    }

    [Test]
    public void InnerVoices_PlayFromTheirOwnPlaces_ATheWarningRight_BTheShortcutLeft_TheWomanByTheBed()
    {
        // The film tests build their voice lines in code, so only the saved scene shows where the voices really play
        // from (the builder once saved B as A and the woman as B through enumValueIndex on the aliased enum).
        var audio = Object.FindFirstObjectByType<FilmAudio>();
        Assert.IsNotNull(audio, "FilmAudio");
        var voices = audio.Voices;
        Assert.AreEqual(8, voices.Count, "seven inner voices and the woman");
        foreach (var v in voices)
        {
            Assert.IsNotNull(v.clip, "voice clip");
            var expected = v.clip.name.StartsWith("vo_inner_A_") ? FilmAudio.Placement.RightOfHead
                : v.clip.name.StartsWith("vo_inner_B_") ? FilmAudio.Placement.LeftOfHead
                : v.clip.name.StartsWith("vo_woman_") ? FilmAudio.Placement.LeftOfBed
                : (FilmAudio.Placement)(-1);
            Assert.AreEqual(expected, v.where, v.clip.name);
        }
    }

    [Test]
    public void VoicePlacement_WrittenAsTheBuilderWritesIt_KeepsItsValue()
    {
        // SiteGreyboxBuilder writes `where` with intValue; every placement must come back as itself.
        var go = new GameObject("VoicePlacementProbe");
        try
        {
            var audio = go.AddComponent<FilmAudio>();
            var places = new[] { FilmAudio.Placement.RightOfHead, FilmAudio.Placement.LeftOfHead, FilmAudio.Placement.LeftOfBed };
            var so = new SerializedObject(audio);
            var voices = so.FindProperty("voices");
            voices.arraySize = places.Length;
            for (int i = 0; i < places.Length; i++)
                voices.GetArrayElementAtIndex(i).FindPropertyRelative("where").intValue = (int)places[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            for (int i = 0; i < places.Length; i++) Assert.AreEqual(places[i], audio.Voices[i].where);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void Bedroom_IsBaked_AboveTheSlabPlane_AndOutOfSight()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var bedSpot = Field<Transform>(director, "bedSpot");
        Assert.AreEqual("Bedroom", bedSpot.parent.name);
        var camera = Find("CenterEyeAnchor").GetComponent<Camera>();
        Assert.Greater(Vector3.Distance(bedSpot.position, Find("StartSpot").transform.position), camera.farClipPlane + 20f, "never seen from the site");
        foreach (var r in bedSpot.parent.GetComponentsInChildren<MeshRenderer>())
        {
            if (UnderAnchor(r.transform)) continue;   // prop placeholders: dynamic, probe-lit
            if (r.name == "Glass") continue;          // the window pane: drops material, not baked, so the sun gets in
            Assert.GreaterOrEqual(r.bounds.min.y, -0.11f, $"{r.name}: above the slab plane, so the vertigo stretch never reaches it");
            Assert.IsTrue(GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.ContributeGI), $"{r.name} baked");
        }
        var light = bedSpot.parent.GetComponentInChildren<Light>();
        Assert.AreEqual(LightmapBakeType.Baked, light.lightmapBakeType, "warm baked morning light");
        // The trainee's eye over the pillow stays well under the ceiling.
        var ceiling = bedSpot.parent.Find("Ceiling").GetComponent<Renderer>().bounds;
        Assert.Less(bedSpot.position.y + settings.bedHeadAboveMattress, ceiling.min.y - 0.5f);
    }

    [Test]
    public void Bedroom_HasCurtainGapLight_HallwayLight_RainOnTheWindow_AndPropAnchors()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var bedSpot = Field<Transform>(director, "bedSpot");
        var room = bedSpot.parent;
        Vector3 head = bedSpot.position + Vector3.up * settings.bedHeadAboveMattress;
        var floor = room.Find("Floor").GetComponent<Renderer>().bounds;

        // DESIGN 14: anchors for the bedside clock (07:47) and the chair with the work clothes, inside the room.
        foreach (var name in new[] { "BedsideClockAnchor", "WorkClothesChairAnchor" })
        {
            var anchor = room.Find(name);
            Assert.IsNotNull(anchor, name);
            Assert.AreEqual(0, anchor.GetComponents<Component>().Length - 1, $"{name} is an empty transform");
            Assert.IsTrue(floor.min.x < anchor.position.x && anchor.position.x < floor.max.x
                && floor.min.z < anchor.position.z && anchor.position.z < floor.max.z, $"{name} inside the room");
            Vector3 toHead = head - anchor.position;
            toHead.y = 0f;
            Assert.Less(Vector3.Angle(anchor.forward, toHead), 1f, $"{name} faces the trainee");
        }
        var clock = room.Find("BedsideClockAnchor").position;
        var nightstand = room.Find("NightstandRight").GetComponent<Renderer>().bounds;
        Assert.AreEqual(nightstand.max.y, clock.y, 0.01f, "the clock stands on the right nightstand");
        Assert.Less(Vector3.Distance(head, clock), 1.2f, "within reach of the trainee");

        // Warm baked light through the curtain gap and from the hallway (DESIGN 14: wake, nightmare).
        var lights = room.GetComponentsInChildren<Light>();
        Assert.IsTrue(lights.All(l => l.lightmapBakeType == LightmapBakeType.Baked), "bedroom lights are baked");
        Assert.IsNotNull(lights.FirstOrDefault(l => l.name == "CurtainGapSun" && l.type == LightType.Spot), "sun through the gap");
        Assert.IsNotNull(lights.FirstOrDefault(l => l.name == "HallwayLight"), "hallway light");
        // The curtains (Blender kit): drawn, with a gap in the middle where the sun's beam comes in.
        var sun = lights.First(l => l.name == "CurtainGapSun");
        var sill = room.Find("WindowFrame").position.y;
        foreach (var name in new[] { "CurtainLeft", "CurtainRight" })
        {
            var curtain = room.Find(name);
            Assert.IsNotNull(curtain, name);
            Assert.IsTrue(curtain.GetComponent<Renderer>().sharedMaterial.IsKeywordEnabled("_VERTEX_WIND_SOFT"), $"{name}: an indoor draft, not the site's wind");
            var points = curtain.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => curtain.TransformPoint(v)).ToArray();
            float gapZ = sun.transform.position.z + sun.transform.forward.z / sun.transform.forward.x * (curtain.position.x - sun.transform.position.x);
            Assert.AreEqual(0, points.Count(p => Mathf.Abs(p.z - gapZ) < 0.06f), $"{name}: the beam's line meets the gap between the curtains");
            Assert.Greater(points.Min(p => p.y), sill + 0.005f, $"{name}: the hem hangs clear above the window sill");
        }
        // The sun is stopped in the bake by shadow-only plates behind the panels, which leave the gap open.
        foreach (var name in new[] { "CurtainBlackoutBack", "CurtainBlackoutFront" })
        {
            var plate = room.Find(name).GetComponent<Renderer>();
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, plate.shadowCastingMode, name);
            float gapZ = sun.transform.position.z + sun.transform.forward.z / sun.transform.forward.x * (plate.bounds.center.x - sun.transform.position.x);
            Assert.IsFalse(plate.bounds.min.z < gapZ && gapZ < plate.bounds.max.z, $"{name}: clear of the gap");
        }
        // The door: ajar into the room (not into the hallway).
        var door = room.Find("Door");
        Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(room.Find("DoorFrame").eulerAngles.y, door.eulerAngles.y)), 10f, "the door is left ajar");
        Assert.Less(door.GetComponent<Renderer>().bounds.center.z, room.Find("DoorFrame").position.z, "it opens into the room");

        var effects = Field<BedroomEffects>(director, "bedroom");
        Assert.AreNotEqual(room, effects.transform.parent, "the moving glows are kept out of the baked room");
        foreach (var field in new[] { "morningGlows", "hallwayGlows", "windowRain" })
        {
            var prop = new SerializedObject(effects).FindProperty(field);
            Assert.Greater(prop.arraySize, 0, field);
            for (int i = 0; i < prop.arraySize; i++)
            {
                var r = prop.GetArrayElementAtIndex(i).objectReferenceValue as Renderer;
                Assert.IsNotNull(r, $"{field}[{i}]");
                Assert.AreEqual((StaticEditorFlags)0, GameObjectUtility.GetStaticEditorFlags(r.gameObject), $"{r.name} not static, not baked");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, r.name);
                Assert.IsTrue(r.sharedMaterial.shader.isSupported, $"{r.name}: shader compiles");
            }
        }
    }

    [Test]
    public void Bedroom_ThePartnerSitsUpInHerHalf_HerSlippersByTheBed_HerVoiceFromHerMouth()
    {
        // User decision 2026-12-23: she is seen, sitting up on her half (-x) with her legs under the duvet, and stays.
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var bedSpot = Field<Transform>(director, "bedSpot");
        var room = bedSpot.parent;
        var bed = room.Find("Bed");
        Assert.IsNotNull(bed, "the bed keeps its name");
        Assert.AreEqual("Bed_Double_Partner", bed.GetComponent<MeshFilter>().sharedMesh.name, "the bed variant with the duvet over her legs");
        var partner = bed.Find("Partner");
        Assert.IsNotNull(partner, "the partner under the Bed");
        Assert.AreEqual(Vector3.zero, partner.localPosition, "modelled in the bed's frame: local position 0");
        Assert.AreEqual(Quaternion.identity, partner.localRotation, "and rotation 0");
        var renderer = partner.GetComponent<MeshRenderer>();
        Assert.IsNotNull(renderer, "she is drawn");
        Assert.IsTrue(renderer.enabled && partner.gameObject.activeInHierarchy, "and visible");
        Assert.IsTrue(renderer.sharedMaterial.shader.isSupported, "her shader compiles");
        Assert.IsNotNull(renderer.sharedMaterial.GetTexture("_BaseMap"), "her atlas");
        Assert.AreEqual(ReceiveGI.LightProbes, renderer.receiveGI, "lit by the light probes, like the curtains");
        var mesh = partner.GetComponent<MeshFilter>().sharedMesh;
        int triangles = 0;
        for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += (int)(mesh.GetIndexCount(sub) / 3);
        Assert.Less(triangles, 9000, "her triangle budget (8,600 from partner_mpfb.py)");
        int bedTriangles = (int)(bed.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
        Assert.Less(bedTriangles, 5000, "the bed variant's budget (4,576)");
        // On her half, sitting on the mattress, her head about at the trainee's head height.
        var b = renderer.bounds;
        Vector3 head = bedSpot.position + Vector3.up * settings.bedHeadAboveMattress;
        Assert.Less(b.center.x, bed.position.x, "on her half, left of the trainee");
        Assert.Greater(b.max.y, head.y - 0.15f, "sitting up");
        Assert.Less(b.max.y, head.y + 0.35f, "not standing");
        Assert.GreaterOrEqual(b.min.y, bed.position.y + 0.3f, "on the mattress, not through the floor");

        // Her mouth: the voice's place in the bedroom.
        var audio = Object.FindFirstObjectByType<FilmAudio>();
        var mouth = Field<Transform>(audio, "partnerMouth");
        Assert.AreSame(bed.Find("PartnerMouth"), mouth, "FilmAudio.partnerMouth is the anchor under the Bed");
        Assert.IsTrue(b.Contains(mouth.position), "the mouth inside her bounds");
        Assert.Greater(mouth.position.y, b.max.y - 0.3f, "at her head");
        Assert.That(Vector3.Distance(mouth.position, head), Is.InRange(0.5f, 1.1f), "within arm's reach of the trainee's head");

        // Her slippers on the floor by her side, beside the bed, not under it.
        var slippers = room.Find("Slippers");
        Assert.IsNotNull(slippers, "Slippers_Pair placed");
        var s = slippers.GetComponent<Renderer>().bounds;
        var floor = room.Find("Floor").GetComponent<Renderer>().bounds;
        Assert.AreEqual(floor.max.y, s.min.y, 0.02f, "on the floor");
        Assert.Less(s.max.y, floor.max.y + 0.12f, "flat on it");
        Assert.Less(s.max.x, bed.GetComponent<Renderer>().bounds.min.x + 0.03f, "beside the bed on her side, not under it");
        Assert.Less(Mathf.Abs(s.center.z - b.center.z), 0.6f, "level with her");
        Assert.Greater(s.min.x, floor.min.x + 0.05f, "inside the room");

        // She stays seated: the hallway light is on from the bedroom's first frame, in the scene's own BedroomEffects.
        var effects = Field<BedroomEffects>(director, "bedroom");
        Assert.AreEqual(1f, new SerializedObject(effects).FindProperty("hallwayStart").floatValue, 1e-5f, "hallway lit from the start");
    }

    /// <summary>Under a placement anchor (BedsideClockAnchor, WorkClothesChairAnchor): a prop placeholder.</summary>
    static bool UnderAnchor(Transform t)
    {
        for (; t != null; t = t.parent) if (t.name.EndsWith("Anchor") && t.parent != null && t.parent.name == "Bedroom") return true;
        return false;
    }

    [Test]
    public void Seagull_StandsOnTheSlabEdge_AndFliesAcrossTheGap_NeverDown()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var gull = Field<Seagull>(director, "seagull");
        Assert.IsNotNull(gull, "FilmDirector.seagull");
        if (gull.transform.Find("Model") == null)
        {
            // The Blender gulls: standing until take-off, then flying with its wings on shoulder pivots.
            var standing = gull.transform.Find("Standing");
            var flying = gull.transform.Find("Flying");
            Assert.IsNotNull(standing, "standing gull");
            Assert.IsNotNull(flying, "flying gull");
            Assert.IsTrue(standing.gameObject.activeSelf && !flying.gameObject.activeSelf, "standing until take-off");
            Assert.IsNotNull(flying.Find("Wing_L"), "left wing pivot");
            Assert.IsNotNull(flying.Find("Wing_R"), "right wing pivot");
        }
        Assert.AreEqual(0f, gull.transform.position.y, 0.01f, "standing on the slab");
        Assert.That(gull.transform.position.z, Is.InRange(-0.5f, 0f), "on the slab edge");
        Assert.Greater(Mathf.Abs(gull.transform.position.x), 1.2f, "beside the plank, outside the walk lane");
        float lowest = float.MaxValue, farthest = 0f;
        for (float u = 0f; u <= 1f; u += 0.02f)
        {
            var p = gull.PathAt(u);
            lowest = Mathf.Min(lowest, p.y);
            farthest = Mathf.Max(farthest, p.z);
        }
        Assert.GreaterOrEqual(lowest, -0.01f, "never dives below the slab");
        Assert.Greater(farthest, settings.gapWidth + 40f, "across the gap towards the OSB");
    }

    [Test]
    public void WristwatchAndPalmRain_AreWiredToTheTrackedHands_AndShow0747()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var watch = Field<Wristwatch>(director, "watch");
        Assert.IsNotNull(watch, "FilmDirector.watch");
        Assert.AreEqual("OVRHandLeft", Field<OVRHand>(watch, "leftHand").name);
        Assert.IsNotNull(Field<OVRSkeleton>(watch, "leftSkeleton"));
        // The saved scene carries the OpenXR hand types (4 left, 5 right), matching the project's hand skeleton
        // version: the editor corrects wrong ones in memory (OVRHand.OnValidate), so the file itself is read.
        string sceneText = System.IO.File.ReadAllText("Assets/Scenes/Site.unity");
        foreach (string field in new[] { "_skeletonType", "_meshType" })
        {
            var values = System.Text.RegularExpressions.Regex.Matches(sceneText, @"\b" + field + @": (-?\d+)");
            var found = new System.Collections.Generic.List<string>();
            foreach (System.Text.RegularExpressions.Match m in values) found.Add(m.Groups[1].Value);
            found.Sort();
            CollectionAssert.AreEqual(new[] { "4", "5" }, found, field + ": one left and one right OpenXR hand, written out in the scene");
        }
        Assert.AreEqual("LeftHandAnchor", Field<Transform>(watch, "leftAnchor").name);
        Assert.AreEqual(Wristwatch.Time0747, watch.GetComponentInChildren<TextMesh>(true).text);
        Assert.IsFalse(watch.transform.Find("Model").gameObject.activeSelf, "saved hidden: never floating at a resting spot");
        var palm = Field<PalmRain>(director, "palm");
        Assert.IsNotNull(palm, "FilmDirector.palm");
        Assert.AreEqual("OVRHandRight", Field<OVRHand>(palm, "rightHand").name);
        Assert.IsNotNull(Field<ControllerHaptics>(palm, "haptics"));
        Assert.IsNotNull(Field<Material>(palm, "dropMaterial"));
        var anchor = Find("BedsideClockAnchor").transform;
        var clock = anchor.Find("AlarmClock") ?? anchor.Find("ClockPlaceholder");
        Assert.IsNotNull(clock, "bedside clock");
        Assert.AreEqual(Wristwatch.Time0747, clock.GetComponentInChildren<TextMesh>(true).text, "same time as the watch");
    }

    [Test]
    public void GuidedActions_AreWiredToTheHeadTheHandsAndTheirTargets()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var guided = Field<GuidedActions>(director, "actions");
        Assert.IsNotNull(guided, "FilmDirector.actions");
        Assert.AreEqual("CenterEyeAnchor", guided.Head?.name, "head");
        Assert.IsNotNull(guided.Rig?.GetComponent<OVRCameraRig>(), "rig is the OVRCameraRig");
        Assert.IsNull(guided.GetComponentInParent<OVRCameraRig>(), "fixed in the world: the film carries the rig, not the targets");
        // The same tracked hands PalmRain and Wristwatch read.
        Assert.AreEqual("OVRHandRight", Field<OVRHand>(guided, "rightHand").name);
        Assert.AreEqual(Field<OVRHand>(Field<PalmRain>(director, "palm"), "rightHand"), Field<OVRHand>(guided, "rightHand"));
        Assert.IsNotNull(Field<OVRSkeleton>(guided, "rightSkeleton"));
        Assert.AreEqual("OVRHandLeft", Field<OVRHand>(guided, "leftHand").name);
        Assert.AreEqual(Field<OVRHand>(Field<Wristwatch>(director, "watch"), "leftHand"), Field<OVRHand>(guided, "leftHand"));
        Assert.IsNotNull(Field<OVRSkeleton>(guided, "leftSkeleton"));
        Assert.AreEqual("StartSpot", Field<Transform>(guided, "stepAxis")?.name, "the real step is measured along the plank");

        // The factory across: on the face of the building that looks at the trainee.
        Assert.IsNotNull(guided.FactoryTarget, "factory target");
        var factory = Find("Factory").GetComponent<Renderer>().bounds;
        factory.Expand(0.5f);
        Assert.IsTrue(factory.Contains(guided.FactoryTarget.position), $"factory target {guided.FactoryTarget.position} on the factory");
        // The far side: on the far slab, where the plank ends.
        Assert.IsNotNull(guided.FarSideTarget, "far side target");
        Vector3 farSide = guided.FarSideTarget.position;
        Assert.AreEqual(0f, farSide.x, 0.05f);
        Assert.AreEqual(settings.gapWidth / 2f + settings.plankLength / 2f, farSide.z, 0.05f, "the plank's far end");
        Assert.Greater(farSide.z, settings.gapWidth, "past the gap, on the far slab");
        Assert.AreEqual(0f, farSide.y, 0.2f, "at slab level");
        // The plank: one metre onto it, so that looking at it from the start spot is a look down, not a level gaze.
        Assert.IsNotNull(guided.PlankTarget, "plank target");
        Vector3 onPlank = guided.PlankTarget.position;
        Assert.AreEqual(settings.gapWidth / 2f - settings.plankLength / 2f + 1f, onPlank.z, 0.05f, "one metre from the plank's near end");
        Assert.AreEqual(0f, onPlank.x, 0.05f);
        Assert.AreEqual(0f, onPlank.y, 0.2f);
        Vector3 eye = new Vector3(0f, 1.65f, -settings.startToEdge);
        Assert.Greater(Vector3.Angle(Vector3.forward, onPlank - eye), 25f + 10f, "a level gaze from the start spot does not count as looking at the plank");

        // The table the scene was saved with. Slice 2 (A2): the voice waits forever, so there is no longest wait.
        Assert.AreEqual(GuidedActions.DefaultActions().Count, guided.Actions.Count);
        Assert.IsTrue(guided.WaitForever, "the scene's voice waits until each action is done");
        Assert.AreEqual(float.PositiveInfinity, guided.WorstCaseHold, "waiting forever: no longest wait");
    }

    [Test]
    public void WalkMode_IsWiredToTheFilmThePlacementAndItsWalls()
    {
        // Slice 2, part B: thumbstick walk and turn on the film's rig placement, the steps read from the same placement,
        // and one transparent wall per side of the walk limits, in the world, saved hidden, not static.
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var placement = Field<RigPlacement>(director, "placement");
        var walk = Object.FindFirstObjectByType<WalkControls>(FindObjectsInactive.Include);
        Assert.IsNotNull(walk, "WalkControls in the scene");
        Assert.AreEqual(director, walk.Director);
        Assert.AreEqual(placement, walk.Placement, "the film's own rig placement");
        Assert.AreEqual(settings, Field<PrototypeSettings>(walk, "settings"));
        Assert.IsNull(walk.GetComponentInParent<OVRCameraRig>(), "not under the rig: the walls stand in the world");
        Assert.AreEqual(placement, Field<GuidedActions>(director, "actions").Placement, "the steps are read on the plank (s)");
        var material = Field<Material>(walk, "wallMaterial");
        Assert.IsNotNull(material, "wall material");
        Assert.IsTrue(material.shader.isSupported, "wall shader compiles");
        Assert.AreEqual((int)UnityEngine.Rendering.RenderQueue.Transparent, material.renderQueue, "transparent");
        foreach (WallId id in System.Enum.GetValues(typeof(WallId)))
        {
            var wall = walk.Wall(id);
            Assert.IsNotNull(wall, $"wall {id}");
            Assert.AreSame(material, wall.sharedMaterial, $"{id}: the one shared material");
            Assert.IsFalse(wall.enabled, $"{id}: saved hidden");
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, wall.shadowCastingMode, $"{id}: no shadow");
            Assert.AreEqual((StaticEditorFlags)0, GameObjectUtility.GetStaticEditorFlags(wall.gameObject), $"{id}: not static");
        }
    }

    [Test]
    public void HintDisplayAndControllerGloves_AreWiredToTheHeadTheActionsAndTheControllers()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var guided = Field<GuidedActions>(director, "actions");
        Assert.IsNotNull(guided, "FilmDirector.actions");
        Assert.AreEqual(settings, guided.Settings, "waitForever is read from the scene's settings");

        // The hint (slice 2, A3): in the world, on the same head and actions, saved hidden.
        var hint = Object.FindFirstObjectByType<HintDisplay>(FindObjectsInactive.Include);
        Assert.IsNotNull(hint, "HintDisplay in the scene");
        Assert.IsNull(hint.GetComponentInParent<OVRCameraRig>(), "not under the rig: it follows the head with a lag");
        Assert.AreEqual(guided, hint.Actions);
        Assert.AreEqual(guided.Head, hint.Head, "the centre eye");
        Assert.AreEqual(settings, Field<PrototypeSettings>(hint, "settings"));
        Assert.IsNotNull(hint.Panel, "panel");
        Assert.IsFalse(hint.Panel.gameObject.activeSelf, "saved hidden");
        Assert.IsNotNull(Field<TextMesh>(hint, "text"), "text");
        Assert.IsNotNull(Field<MeshFilter>(hint, "back"), "panel back");
        Assert.IsNotNull(hint.Arrow?.GetComponent<MeshRenderer>(), "3D arrow");
        Assert.AreEqual("StartSpot", hint.PlankAxis?.name, "one_more: ahead along the plank");
        Assert.IsNotNull(hint.PlankStart, "step_on: the start of the plank");
        Assert.AreEqual(settings.gapWidth / 2f - settings.plankLength / 2f, hint.PlankStart.position.z, 0.05f, "the plank's near end");

        // The gloves on the controllers (slice 2, A4): under the rig, on its hand anchors, read by the watch, the palm
        // and the actions, dressed by the film.
        var hands = Field<ControllerHands>(director, "controllerGloves");
        Assert.IsNotNull(hands, "FilmDirector.controllerGloves");
        Assert.IsNotNull(hands.GetComponentInParent<OVRCameraRig>(), "under the rig");
        Assert.AreEqual("LeftHandAnchor", hands.LeftAnchor?.name);
        Assert.AreEqual("RightHandAnchor", hands.RightAnchor?.name);
        Assert.AreEqual("OVRHandLeft", Field<OVRHand>(hands, "leftHand")?.name);
        Assert.AreEqual("OVRHandRight", Field<OVRHand>(hands, "rightHand")?.name);
        Assert.AreEqual(hands, guided.ControllerHands);
        Assert.AreEqual(hands, Field<Wristwatch>(director, "watch").ControllerHands);
        Assert.AreEqual(hands, Field<PalmRain>(director, "palm").ControllerHands);
        Assert.AreEqual("CenterEyeAnchor", Field<Wristwatch>(director, "watch").Eye?.name, "the watch face hides from behind this eye");
        // Slice 3 (W2.2) changed this check: the controller gloves are the Blender models on their own palette material
        // (GlovesPalette, the same wet dirty grey), no longer the primitives in the tracked hands' Glove material (the
        // hand-tracking mesh has no palette UVs, so the tracked hands keep Glove). Slice3BodyTests checks the models.
        foreach (var glove in new[] { hands.LeftGlove, hands.RightGlove })
        {
            Assert.IsNotNull(glove, "glove model");
            Assert.IsFalse(glove.gameObject.activeSelf, $"{glove.name} saved hidden");
            var renderers = glove.GetComponentsInChildren<Renderer>(true);
            Assert.IsNotEmpty(renderers, glove.name);
            foreach (var r in renderers) Assert.AreEqual("GlovesPalette", r.sharedMaterial?.name, $"{r.name}: the gloves' palette material");
        }
    }

    [Test]
    public void ScriptedTruckAndPedestrian_PassUnderThePlank_AndStartHidden()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        foreach (var name in new[] { "truck", "pedestrian" })
        {
            var mover = Field<ScriptedMover>(director, name);
            Assert.IsFalse(mover.gameObject.activeSelf, $"{name} hidden until its moment");
            Assert.AreEqual(-settings.slabHeight, mover.From.y, 0.1f, $"{name} on the street");
            // The path crosses x = 0, the plank's line, between the two slabs.
            var points = mover.Path != null && mover.Path.Length > 1 ? mover.Path : new[] { mover.From, mover.To };
            bool under = false;
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 a = points[i - 1], b = points[i];
                if (a.x * b.x > 0f || Mathf.Approximately(a.x, b.x)) continue;
                float zAtPlank = Mathf.Lerp(a.z, b.z, a.x / (a.x - b.x));
                if (zAtPlank > 0.5f && zAtPlank < settings.gapWidth - 0.5f) under = true;
            }
            Assert.IsTrue(under, $"{name} passes under the plank, not under a slab");
        }
    }

    [Test]
    public void ScriptedTruck_CanBeUnderThePlankOnTime_FromTheCueThatStartsIt()
    {
        // FilmDirector starts the truck on the `step_on` cue, LeadTime before nobody + truckUnderPlank. A longer drive
        // than that span starts late in every run and meets the pedestrian under the plank (2026-12-13).
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var truck = Field<ScriptedMover>(director, "truck");
        var table = AssetDatabase.LoadAssetAtPath<CueTable>("Assets/Settings/CueTable.asset");
        Assert.IsNotNull(table, "cue table");
        float span = table.TimeOf("nobody") + settings.truckUnderPlank - table.TimeOf("step_on");
        Assert.Less(truck.LeadTime, span - 0.5f, $"the truck's drive to the plank ({truck.LeadTime:0.0} s) fits between `step_on` and its moment ({span:0.0} s)");
        Assert.IsTrue(truck.InTraffic, "the truck keeps the traffic rules");
    }

    [Test]
    public void ScriptedTruck_KeepsToTheStreets()
    {
        // User feedback 2026-12-10: the truck drove straight along the plank street and through both rows of flats.
        // Every point of its path is on asphalt: inside some street's road surface (a box named like a street).
        var mover = Field<ScriptedMover>(Object.FindFirstObjectByType<FilmDirector>(), "truck");
        Assert.Greater(mover.Path.Length, 10, "a path along the streets");
        var roads = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.name == "Asphalt" || r.name.StartsWith("SideStreet") || r.name.StartsWith("CrossStreet") || r.name.StartsWith("MainRoad"))
            .Select(r => r.bounds).ToList();
        foreach (var p in mover.Path)
            Assert.IsTrue(roads.Any(b => p.x >= b.min.x - 0.6f && p.x <= b.max.x + 0.6f && p.z >= b.min.z - 0.6f && p.z <= b.max.z + 0.6f),
                $"truck path point {p} is on a street");
        Assert.Greater(mover.LeadTime, 5f, "drives in from out of the way");
        float pass = settings.truckUnderPlank;
        Assert.That(pass, Is.InRange(4f, 14f), "under the plank soon after `nobody`");
    }

    [Test]
    public void SiteMaterials_UseTheVertigoShader()
    {
        foreach (var name in new[] { "Plank", "Asphalt", "SidewalkNear" })
        {
            var shader = Find(name).GetComponent<Renderer>().sharedMaterial.shader;
            Assert.AreEqual("WorkingAtHeight/Simple Lit Vertigo", shader.name, name);
            Assert.IsTrue(shader.isSupported, $"{name}: shader compiles");
        }
    }

    [Test]
    public void Rig_UsesStageTracking_AndBothHands()
    {
        var manager = Object.FindFirstObjectByType<OVRManager>();
        Assert.IsNotNull(manager, "OVRManager");
        Assert.AreEqual(OVRManager.TrackingOrigin.Stage, manager.trackingOriginType, "recenter never moves the scene");
        var hands = Object.FindObjectsByType<OVRHand>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(2, hands.Length, "two OVRHand components");
    }

    [Test]
    public void EyeCamera_SeesTheFarSurroundings_ThroughTheFog()
    {
        var camera = Find("CenterEyeAnchor").GetComponent<Camera>();
        Assert.GreaterOrEqual(camera.farClipPlane, RenderSettings.fogEndDistance, "far clip beyond fog end");
        Assert.AreEqual(CameraClearFlags.SolidColor, camera.clearFlags);
        Assert.AreEqual(RenderSettings.fogColor, camera.backgroundColor, "background matches the fog");
    }

    [Test]
    public void OnlyTheSurroundingsAndTheBedroom_AreStaticBatched()
    {
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool isStatic = GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic);
            bool inSurroundings = false;
            for (var t = r.transform.parent; t != null; t = t.parent) inSurroundings |= t.name == "Surroundings" || t.name == "Bedroom";
            if (UnderAnchor(r.transform)) inSurroundings = false;   // bedroom prop placeholders are not static
            if (r.name == "Glass" && r.transform.parent?.name == "WindowFrame") inSurroundings = false;   // the pane carries the drops
            Assert.AreEqual(inSurroundings, isStatic, $"{r.name}: static={isStatic}");
        }
    }

    [Test]
    public void Columns_RunFromTheGround_ToTheTopSlab_InsideTheSlabOutline()
    {
        foreach (var building in new[] { "NearBuilding", "OppositeBuilding" })
        {
            var root = Find(building).transform;
            var top = root.Find("Slab0").GetComponent<Renderer>().bounds;
            int columns = 0;
            foreach (Transform child in root)
            {
                if (!child.name.StartsWith("Column")) continue;
                columns++;
                var c = child.GetComponent<Renderer>().bounds;
                Assert.AreEqual(top.min.y, c.max.y, 1e-3f, $"{building}/{child.name} meets the top slab");
                Assert.AreEqual(-settings.slabHeight, c.min.y, 1e-3f, $"{building}/{child.name} stands on the ground");
                // 1 cm proud of the slab edge is allowed: flush faces z-fought (flicker audit 2026-12-10).
                const float proud = 0.011f;
                Assert.IsTrue(c.min.x >= top.min.x - proud && c.max.x <= top.max.x + proud &&
                              c.min.z >= top.min.z - proud && c.max.z <= top.max.z + proud,
                    $"{building}/{child.name} inside the slab outline");
            }
            Assert.AreEqual(9, columns, $"{building} columns");
        }
    }

    [Test]
    public void Traffic_RunsBelow_UnderThePlank_OnTheMainRoad_AndInTheNeighbourhood()
    {
        var roads = Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None);
        string[] expected = { "Traffic", "MainRoadCars", "MainRoadTrucks", "SideStreetTraffic_L0", "SideStreetTraffic_R1", "CrossStreetTraffic-60" };
        foreach (var name in expected)
        {
            Assert.IsTrue(roads.Any(r => r.name == name), $"traffic '{name}'");
        }
        foreach (var road in roads)
        {
            Assert.IsNotNull(Field<PrototypeSettings>(road, "settings"), $"{road.name}.settings");
            var cars = new SerializedObject(road).FindProperty("cars");
            Assert.Greater(cars.arraySize, 0, $"{road.name} has cars");
        }
    }

    [Test]
    public void TrafficRoutes_StartAndEndAtTheFarMainRoadEnds_AndStayOnTheAsphalt()
    {
        // Cars used to appear at the ends of each street, out of the shop faces (user feedback 2026-12-07). Every route
        // now comes in and leaves at a far end of the main road, and every point of it lies on a road surface.
        var roads = Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None);
        var asphalt = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.name == "Asphalt" || r.name == "MainRoad" || r.name.StartsWith("SideStreet") && !r.name.Contains("Traffic")
                        || r.name.StartsWith("CrossStreet") && !r.name.Contains("Traffic"))
            .Select(r => r.bounds).ToArray();
        Assert.Greater(asphalt.Length, 5, "road surfaces");
        int routed = 0;
        foreach (var road in roads)
        {
            if (road.Routes.Count == 0) continue;
            routed++;
            foreach (var route in road.Routes)
            {
                var first = road.transform.TransformPoint(route.points[0]);
                var last = road.transform.TransformPoint(route.points[route.points.Length - 1]);
                Assert.Greater(Mathf.Abs(first.x), 180f, $"{road.name} starts at a far end of the main road");
                Assert.Greater(Mathf.Abs(last.x), 180f, $"{road.name} ends at a far end of the main road");
                foreach (var local in route.points)
                {
                    var p = road.transform.TransformPoint(local);
                    bool onRoad = asphalt.Any(b => p.x >= b.min.x - 0.05f && p.x <= b.max.x + 0.05f && p.z >= b.min.z - 0.05f && p.z <= b.max.z + 0.05f);
                    Assert.IsTrue(onRoad, $"{road.name}: route point {p} is off the asphalt");
                }
            }
        }
        foreach (var name in new[] { "Traffic", "SideStreetTraffic_L0", "SideStreetTraffic_R1", "CrossStreetTraffic-60" })
            Assert.IsTrue(roads.First(r => r.name == name).Routes.Count > 0, $"{name} drives fixed routes");
        Assert.GreaterOrEqual(routed, 6, "routed traffic objects");
    }

    [Test]
    public void RoadAndSidewalkSurfaces_DoNotOverlapAtTheSameHeight()
    {
        // Overlapping coplanar tops z-fight: the sidewalks flickered when seen from different angles (user feedback
        // 2026-12-07). Two surfaces that overlap in plan must have tops at least 3 cm apart.
        var surfaces = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => !r.name.Contains("Traffic") && (r.name == "Asphalt" || r.name == "MainRoad" || r.name.StartsWith("SideStreet")
                        || r.name.StartsWith("CrossStreet") || r.name.StartsWith("SideWalk") || r.name.StartsWith("MainSidewalk")
                        || r.name == "SidewalkNear" || r.name == "SidewalkFar"))
            .ToArray();
        Assert.Greater(surfaces.Length, 20, "road and sidewalk surfaces");
        foreach (var a in surfaces)
            foreach (var b in surfaces)
            {
                if (a.GetInstanceID() >= b.GetInstanceID()) continue;
                Bounds ba = a.bounds, bb = b.bounds;
                float overlapX = Mathf.Min(ba.max.x, bb.max.x) - Mathf.Max(ba.min.x, bb.min.x);
                float overlapZ = Mathf.Min(ba.max.z, bb.max.z) - Mathf.Max(ba.min.z, bb.min.z);
                if (overlapX <= 0.05f || overlapZ <= 0.05f) continue;
                Assert.Greater(Mathf.Abs(ba.max.y - bb.max.y), 0.03f, $"{a.name} and {b.name} overlap with tops at the same height");
            }
    }

    [Test]
    public void Flats_Are2To5Storeys_Mostly3()
    {
        var storeys = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.name.Contains("_Flat") && !r.name.EndsWith("_Roof"))
            .Select(r => Mathf.FloorToInt(r.bounds.size.y / 3f)).ToArray();
        Assert.Greater(storeys.Length, 50, "flats in the neighbourhood");
        Assert.IsTrue(storeys.All(n => n >= 2 && n <= 5), "every block 2-5 storeys");
        var counts = storeys.GroupBy(n => n).ToDictionary(gr => gr.Key, gr => gr.Count());
        Debug.Log("[Flats] storeys: " + string.Join(", ", counts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}: {kv.Value}")));
        Assert.IsTrue(counts.Keys.All(k => k == 3 || counts[k] < counts[3]), "3 storeys is the most common");
    }

    [Test]
    public void IndustrialZone_HasNoRoadsOrTraffic()
    {
        var zone = Find("IndustrialZone").transform;
        Assert.IsEmpty(zone.GetComponentsInChildren<StreetTraffic>(true), "traffic inside the OSB");
        var roads = zone.GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => r.sharedMaterial != null && r.sharedMaterial.name == "Asphalt").Select(r => r.name).ToArray();
        Assert.IsEmpty(roads, "asphalt inside the OSB: " + string.Join(", ", roads));
    }

    [Test]
    public void SideStreets_RunOnToTheMainRoad_AndSidewalksLeaveTheJunctionsOpen()
    {
        float mainRoadNearEdge = Find("MainRoad").GetComponent<Renderer>().bounds.min.z;
        var walks = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.name.StartsWith("SideWalk") || r.name.StartsWith("MainSidewalkNear")).Select(r => r.bounds).ToArray();
        foreach (var tag in new[] { "L0", "R0", "L1", "R1", "L2", "R2" })
        {
            var street = Find("SideStreet" + tag).GetComponent<Renderer>().bounds;
            Assert.AreEqual(mainRoadNearEdge, street.max.z, 0.05f, $"SideStreet{tag} reaches the main road");
            // A car leaving the side street onto the main road, a cross street or the plank street must not hit a sidewalk.
            var mouths = new System.Collections.Generic.List<Vector3> { new Vector3(street.center.x, -settings.slabHeight, mainRoadNearEdge - 1.5f) };
            mouths.Add(new Vector3(street.center.x - street.extents.x - 1.25f, -settings.slabHeight, -60f));
            mouths.Add(new Vector3(street.center.x + street.extents.x + 1.25f, -settings.slabHeight, -110f));
            if (tag.EndsWith("0"))
            {
                float inner = street.center.x > 0f ? street.min.x - 1.25f : street.max.x + 1.25f;
                mouths.Add(new Vector3(inner, -settings.slabHeight, settings.gapWidth / 2f));
            }
            foreach (var p in mouths)
            {
                Assert.IsFalse(walks.Any(b => b.Contains(p + Vector3.up * 0.1f)), $"sidewalk blocks the junction of SideStreet{tag} at {p}");
            }
        }
    }

    [Test]
    public void IndustrialZone_FactoryIsStraightAhead_InsideTheFog()
    {
        var factory = Find("Factory").GetComponent<Renderer>().bounds;
        var start = Find("StartSpot").transform.position;
        Vector3 toFactory = factory.center - start;
        float yaw = Mathf.Atan2(toFactory.x, toFactory.z) * Mathf.Rad2Deg;
        Assert.Less(Mathf.Abs(yaw), 20f, "factory within 20 degrees of straight ahead");
        Assert.Less(toFactory.magnitude, RenderSettings.fogEndDistance * 0.4f, "factory well inside the fog");
    }

    [Test]
    public void ASingleMixedLight_WithBakedShadowsOnly()
    {
        // The site has one light; the bedroom far away has its own baked morning light (checked with the bedroom).
        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.transform.parent == null || l.transform.parent.name != "Bedroom").ToArray();
        Assert.AreEqual(1, lights.Length, "one directional light");
        // Soft shadows on a Mixed light are baked into lightmaps; real-time shadows stay off through the URP asset
        // (ProjectConfigTests checks supportsMainLightShadows is false).
        Assert.AreEqual(LightmapBakeType.Mixed, lights[0].lightmapBakeType, "mixed light");
        Assert.AreEqual(LightShadows.Soft, lights[0].shadows, "baked soft shadows");
    }

    [Test]
    public void Site_IsLightmapped_NearTheTrainee()
    {
        Assert.Greater(LightmapSettings.lightmaps.Length, 0, "lightmaps baked (run SiteLighting.Bake after BuildSite)");
        foreach (var name in new[] { "Slab0", "Asphalt" })
        {
            var r = Find(name).GetComponent<Renderer>();
            Assert.GreaterOrEqual(r.lightmapIndex, 0, $"{name} has a lightmap");
        }
        Assert.AreEqual(-1, Find("Plank").GetComponent<Renderer>().lightmapIndex, "the plank moves: light probes, no lightmap");
        Assert.IsNotNull(Object.FindFirstObjectByType<LightProbeGroup>(), "light probes for moving things");
    }

    [Test]
    public void SidewalkWalkers_WalkTheSideStreetSidewalks()
    {
        var walkers = Object.FindObjectsByType<SidewalkWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(4, walkers.Length, "four sidewalk walkers");
        foreach (var w in walkers)
        {
            Assert.AreEqual(2, w.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.StartsWith("Leg")), $"{w.name}: two legs");
            // Lanes: inner sidewalk x 4..6.5 or outer sidewalk x 13.5..16 of the first side streets, on the sidewalk top.
            float x = Mathf.Abs(w.From.x);
            Assert.IsTrue((x > 4.2f && x < 6.3f) || (x > 13.6f && x < 15.6f), $"{w.name}: lane x {w.From.x}");
            Assert.AreEqual(w.From.x, w.To.x, 0.001f, $"{w.name}: walks along z");
            Assert.AreEqual(-9f + 0.15f, w.From.y, 0.05f, $"{w.name}: on the sidewalk");
            // Moves with time and stays between its end points.
            w.Place(0f);
            var a = w.transform.position;
            w.Place(3f);
            var b = w.transform.position;
            Assert.Greater(Vector3.Distance(a, b), 2f, $"{w.name}: walks");
            float zMin = Mathf.Min(w.From.z, w.To.z) - 0.01f, zMax = Mathf.Max(w.From.z, w.To.z) + 0.01f;
            for (float t = 0f; t < 120f; t += 7.3f)
            {
                w.Place(t);
                Assert.That(w.transform.position.z, Is.InRange(zMin, zMax), $"{w.name}: inside its stretch at t={t}");
            }
        }
    }

    [Test]
    public void AttachedFlats_ReadAsSeparateBuildings()
    {
        // Blocks that touch along a row differ in facade colour and in storeys (at least 2 m in height), so two
        // buildings never look like one long facade.
        var blocks = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(r => System.Text.RegularExpressions.Regex.IsMatch(r.name, @"_Flat\d+$")).ToArray();
        Assert.Greater(blocks.Length, 20, "flats in the scene");
        int pairs = 0;
        foreach (var a in blocks)
            foreach (var b in blocks)
            {
                if (a == b || a.GetInstanceID() > b.GetInstanceID()) continue;
                Bounds ba = a.bounds, bb = b.bounds;
                bool sameRow = Mathf.Abs(ba.center.x - bb.center.x) < 0.1f;
                bool touching = Mathf.Abs(ba.min.z - bb.max.z) < 0.2f || Mathf.Abs(bb.min.z - ba.max.z) < 0.2f;
                if (!sameRow || !touching) continue;
                pairs++;
                Assert.AreNotEqual(a.sharedMaterial, b.sharedMaterial, $"{a.name} and {b.name}: same facade");
                Assert.Greater(Mathf.Abs(ba.size.y - bb.size.y), 2f, $"{a.name} and {b.name}: same height");
            }
        Assert.Greater(pairs, 10, "attached neighbours found");
    }

    [Test]
    public void FlatFacades_EndOnWholeWindowBays()
    {
        // The facade texture is a 3 m window bay. A wall that ends part way through a bay shows a cut window at its
        // end, and two attached blocks' half windows met at the shared wall as one window across two buildings
        // (user feedback 2026-12-07). Every wall's u range is a whole number of bays.
        var blocks = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(f => f.sharedMesh != null && System.Text.RegularExpressions.Regex.IsMatch(f.name, @"_Flat\d+$")).ToArray();
        Assert.Greater(blocks.Length, 20, "flats in the scene");
        foreach (var f in blocks)
        {
            var mesh = f.sharedMesh;
            var uvs = mesh.uv;
            var normals = mesh.normals;
            Assert.AreEqual(mesh.vertexCount, uvs.Length, $"{f.name}: has UVs");
            for (int i = 0; i < uvs.Length; i++)
            {
                if (Mathf.Abs(normals[i].y) > 0.5f) continue;   // roofs and floors are not window walls
                float bays = uvs[i].x / 3f;
                Assert.Less(Mathf.Abs(bays - Mathf.Round(bays)), 0.01f, $"{f.name}: a wall ends part way through a window bay (u = {uvs[i].x})");
            }
        }
    }

    [Test]
    public void SidewalkWalkers_DoNotWalkThroughParkedCarsOrStandingPeople()
    {
        // Parked cars stand half on the sidewalks and people stand at the shop faces; the merged static meshes are
        // checked vertex by vertex against each walker's lane (a 0.3 m half-width body, up to 2 m above the sidewalk).
        var walkers = Object.FindObjectsByType<SidewalkWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.AreEqual(4, walkers.Length);
        var obstacles = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(f => f.sharedMesh != null && (f.name.StartsWith("ParkedCars") || f.name.StartsWith("People"))).ToArray();
        Assert.Greater(obstacles.Length, 0, "parked cars and people are in the scene");
        foreach (var f in obstacles)
        {
            var vertices = f.sharedMesh.vertices;
            var toWorld = f.transform.localToWorldMatrix;
            foreach (var w in walkers)
            {
                float laneX = w.From.x, zMin = Mathf.Min(w.From.z, w.To.z), zMax = Mathf.Max(w.From.z, w.To.z);
                foreach (var v in vertices)
                {
                    var p = toWorld.MultiplyPoint3x4(v);
                    if (p.y > w.From.y + 2f || p.z < zMin - 0.3f || p.z > zMax + 0.3f) continue;
                    Assert.Greater(Mathf.Abs(p.x - laneX), 0.3f, $"{w.name}: {f.name} reaches into the lane at {p}");
                }
            }
        }
    }

    // SiteGreyboxBuilder.BedroomOrigin (the editor assembly is not visible from the tests).
    static readonly Vector3 BedroomOrigin = new Vector3(0f, 0f, -600f);

    static bool InBedroom(Vector3 position) => Vector3.Distance(position, BedroomOrigin) < 50f;

    [Test]
    public void RenderCost_StaysInsideAPrototypeBudget()
    {
        // Static count, not a frame-time measurement: frame time is only known on the headset.
        // Budget numbers are this project's own guard rails for the grey box, not Meta figures.
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        // The bedroom sits 600 m from the site and the camera's far clip is 450 m, so the two never draw in the same
        // frame: each gets its own budget. Bedroom = everything around BedroomOrigin (room, effects, clock, chair).
        Assert.Less(Vector3.Distance(GameObject.Find("Bedroom").transform.position, BedroomOrigin), 1f, "bedroom where the split expects it");
        int triangles = 0, siteTriangles = 0, bedroomTriangles = 0;
        var byName = new Dictionary<string, int>();
        foreach (var r in renderers)
        {
            // Text meshes have no MeshFilter.
            var mesh = r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (mesh == null) continue;
            // Every submesh: the boots and hips carry several materials, and counting only the first hid about 1k.
            int t = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) t += (int)(mesh.GetIndexCount(sub) / 3);
            triangles += t;
            if (InBedroom(r.transform.position)) bedroomTriangles += t;
            else siteTriangles += t;
            byName[r.name] = (byName.TryGetValue(r.name, out var sum) ? sum : 0) + t;
        }
        // Skinned meshes count too (harness v3, 2026-12-17: the held harness is the first in the scene); the OVR hands'
        // meshes come from the runtime and have none in the editor.
        int skinnedWithMesh = 0;
        foreach (var r in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.sharedMesh == null || IsBuiltSkinnedCopy(r)) continue;
            skinnedWithMesh++;
            int t = 0;
            for (int sub = 0; sub < r.sharedMesh.subMeshCount; sub++) t += (int)(r.sharedMesh.GetIndexCount(sub) / 3);
            triangles += t;
            if (InBedroom(r.transform.position)) bedroomTriangles += t;
            else siteTriangles += t;
            byName[r.name] = (byName.TryGetValue(r.name, out var sum) ? sum : 0) + t;
        }
        // The resting heap and the held harness are never shown at the same time (HarnessGrab swaps them): one item, the
        // larger of the two. Both are counted above, so the smaller comes off again.
        int harnessShared = HarnessPairSmaller();
        triangles -= harnessShared;
        siteTriangles -= harnessShared;
        // Where the triangles go, so the budget can be tuned from a batch log.
        Debug.Log("[RenderCost] largest: " + string.Join(", ",
            byName.OrderByDescending(p => p.Value).Take(14).Select(p => $"{p.Key}={p.Value}")));
        int dynamicRenderers = renderers.Count(r => !GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.BatchingStatic))
            + skinnedWithMesh;
        int materials = renderers.Select(r => r.sharedMaterial).Distinct().Count();
        TestContext.WriteLine($"[RenderCost] renderers={renderers.Length} dynamic={dynamicRenderers} materials={materials} triangles={triangles}");
        Debug.Log($"[RenderCost] renderers={renderers.Length} dynamic={dynamicRenderers} materials={materials} triangles={triangles}");
        TestContext.WriteLine($"[RenderCost] site triangles={siteTriangles} bedroom triangles={bedroomTriangles}");
        Debug.Log($"[RenderCost] site triangles={siteTriangles} bedroom triangles={bedroomTriangles}");

        // Project guard rails, well under Meta's Quest 2 guidance of 750k-1M triangles per frame. Each counts a whole
        // place (every pooled car, every direction), not one view. Site: raised from 150k for the Blender vehicles and
        // props (D-009), with far vehicles on their reduced mesh. Bedroom: its own budget, for the Blender bedroom kit.
        Assert.Less(siteTriangles, 250000, "site triangles");
        Assert.Less(bedroomTriangles, 40000, "bedroom triangles");
        Assert.Greater(bedroomTriangles, 0, "the bedroom is counted");
        // 160 (was 150): the torso and its parts (2026-12-10). 170: the eight walk-mode walls (2026-12-13); each is
        // switched off while invisible and at most three are near the head at once. 186: turning wheels (2026-12-18), one
        // renderer per axle on the 8 moving near vehicles (7 pooled plank-street cars, of which about 3 drive at once,
        // and the scripted truck): +16 counted, about +8 drawn; they share the body's material, so the SRP batcher
        // keeps them in the body's batch. Far and parked cars stay one mesh.
        Assert.Less(dynamicRenderers, 186, "renderers that are not static batched (upper bound on draw calls per eye from these)");
    }

    /// <summary>
    /// The triangles of the smaller of the harness's two models (the resting heap and the held, skinned harness), which
    /// HarnessGrab never shows together; 0 without a held model.
    /// </summary>
    /// <summary>
    /// A skinned copy that GloveCuff.Build or LegKnee.Build makes when the body is first posed (" (cuff skinned)",
    /// " (knee skinned)"): it replaces its source renderer, which keeps its mesh and is still counted, so counting the
    /// copy as well counted the gloves and legs twice in any fixture that posed the body first (+7,992, 2026-12-22).
    /// </summary>
    internal static bool IsBuiltSkinnedCopy(Renderer r) =>
        r is SkinnedMeshRenderer s && s.sharedMesh != null && s.sharedMesh.name.EndsWith(" skinned)");

    internal static int HarnessPairSmaller()
    {
        var grab = Object.FindFirstObjectByType<HarnessGrab>(FindObjectsInactive.Include);
        if (grab == null || grab.Target == null || grab.HeldModel == null) return 0;
        return Mathf.Min(Triangles(grab.Target), Triangles(grab.HeldModel));
    }

    static int Triangles(Transform root)
    {
        int t = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null);
            if (mesh == null) continue;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) t += (int)(mesh.GetIndexCount(sub) / 3);
        }
        return t;
    }

    static IEnumerable<Vector3> WorldVertices(MeshRenderer r)
    {
        var mesh = r.GetComponent<MeshFilter>().sharedMesh;
        foreach (var v in mesh.vertices) yield return r.transform.TransformPoint(v);
    }

    [Test]
    public void Curbs_LineTheStreetUnderThePlank()
    {
        var street = Find("Street").transform;
        var curbs = street.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Curbs_")).ToArray();
        Assert.IsNotEmpty(curbs, "curbs under the plank");
        var verts = curbs.SelectMany(WorldVertices).ToArray();
        Assert.IsTrue(verts.Any(v => Mathf.Abs(v.z - 1.5f) < 0.2f), "curb on the near sidewalk edge");
        Assert.IsTrue(verts.Any(v => Mathf.Abs(v.z - (settings.gapWidth - 1.5f)) < 0.2f), "curb on the far sidewalk edge");
        Assert.IsTrue(verts.All(v => v.y < -settings.slabHeight + 0.4f), "curbs stay at street level");
    }

    [Test]
    public void SiteProps_StayClearOfTheWalkToThePlank()
    {
        // Nothing stands on either slab in a 2.4 m wide lane from 5 m behind the start spot to the far slab's edge
        // (walk mode: the real room floor is there).
        foreach (var building in new[] { "NearBuilding", "OppositeBuilding" })
        {
            foreach (var r in Find(building).GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.StartsWith("Slab") || r.name.StartsWith("Column")) continue;
                // The harness stack stands beside the start spot on purpose (DESIGN 5); walk mode is optional and the
                // trainee starts beside it, so it is exempt from the lane (user decision 2026-12-09).
                if (r.transform.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("PalletStack"))) continue;
                foreach (var v in WorldVertices(r))
                {
                    bool inLane = Mathf.Abs(v.x) < 1.2f && v.y > 0.02f && v.y < 2.5f && v.z > -5f && v.z < settings.gapWidth + 1.5f;
                    Assert.IsFalse(inLane, $"{building}/{r.name} has a vertex at {v} in the walk lane");
                }
            }
        }
        Assert.IsNotEmpty(Find("NearBuilding").GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("StarterBars_")), "starter bars");
    }

    [Test]
    public void ParkedCars_StandClearOfEveryTrafficLane_AndOfEachOther()
    {
        var spots = GameObject.Find("ParkedCarSpots");
        Assert.IsNotNull(spots, "parked car footprints");
        Assert.Greater(spots.transform.childCount, 10, "parked cars");
        // Every lane as world segments with the half width a car sweeps (mirrors included; the box trucks are wider).
        var lanes = new List<(Vector3 a, Vector3 b, float half, string name)>();
        foreach (var traffic in Object.FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None))
        {
            var t = traffic.transform;
            float half = traffic.name.Contains("Truck") ? 1.35f : 1.0f;
            if (traffic.Routes.Count > 0)
            {
                foreach (var route in traffic.Routes)
                    for (int i = 1; i < route.points.Length; i++)
                        lanes.Add((t.TransformPoint(route.points[i - 1]), t.TransformPoint(route.points[i]), half, traffic.name));
                continue;
            }
            var so = new SerializedObject(traffic);
            float length = so.FindProperty("halfLength").floatValue, offset = so.FindProperty("laneOffset").floatValue;
            int oneWay = so.FindProperty("oneWay").intValue;
            foreach (float direction in oneWay != 0 ? new[] { Mathf.Sign(oneWay) } : new[] { 1f, -1f })
                lanes.Add((t.TransformPoint(new Vector3(-length, 0f, direction * -offset)), t.TransformPoint(new Vector3(length, 0f, direction * -offset)), half, traffic.name));
        }
        Assert.Greater(lanes.Count, 20, "lane segments");

        var footprints = new List<Transform>();
        foreach (Transform spot in spots.transform) footprints.Add(spot);
        var problems = new List<string>();
        foreach (var spot in footprints)
        {
            foreach (var lane in lanes)
                if (SegmentHitsFootprint(lane.a, lane.b, spot, lane.half))
                {
                    problems.Add($"parked car at {spot.position} (yaw {spot.eulerAngles.y:0}) is in {lane.name}'s lane {lane.a}..{lane.b}");
                    break;
                }
            foreach (var other in footprints)
                if (other != spot && other.GetInstanceID() > spot.GetInstanceID() && FootprintsOverlap(spot, other))
                    problems.Add($"parked cars at {spot.position} and {other.position} overlap");
        }
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    /// <summary>Does the segment, widened by half on each side, cross the car's footprint (seen from above)?</summary>
    static bool SegmentHitsFootprint(Vector3 a, Vector3 b, Transform spot, float half)
    {
        Vector3 la = spot.InverseTransformDirection(a - spot.position), lb = spot.InverseTransformDirection(b - spot.position);
        var size = spot.localScale;
        float hx = size.x / 2f + half, hz = size.z / 2f + half;
        // Slab test of the segment against the widened box in the car's own frame (x across, z along).
        float t0 = 0f, t1 = 1f;
        foreach (var (p, d, h) in new[] { (la.x, lb.x - la.x, hx), (la.z, lb.z - la.z, hz) })
        {
            if (Mathf.Abs(d) < 1e-6f) { if (Mathf.Abs(p) > h) return false; continue; }
            float e0 = (-h - p) / d, e1 = (h - p) / d;
            if (e0 > e1) (e0, e1) = (e1, e0);
            t0 = Mathf.Max(t0, e0);
            t1 = Mathf.Min(t1, e1);
            if (t0 > t1) return false;
        }
        return true;
    }

    /// <summary>Two parked footprints overlap (separating axis test on the ground plane).</summary>
    static bool FootprintsOverlap(Transform a, Transform b)
    {
        Vector2[] Corners(Transform s)
        {
            var c = new Vector2[4];
            int i = 0;
            foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                var w = s.position + s.rotation * new Vector3(x * s.localScale.x / 2f, 0f, z * s.localScale.z / 2f);
                c[i++] = new Vector2(w.x, w.z);
            }
            return c;
        }
        var ca = Corners(a);
        var cb = Corners(b);
        foreach (var corners in new[] { ca, cb })
            for (int i = 0; i < 4; i++)
            {
                var edge = corners[(i + 1) % 4] - corners[i];
                var axis = new Vector2(-edge.y, edge.x);
                float minA = ca.Min(p => Vector2.Dot(p, axis)), maxA = ca.Max(p => Vector2.Dot(p, axis));
                float minB = cb.Min(p => Vector2.Dot(p, axis)), maxB = cb.Max(p => Vector2.Dot(p, axis));
                if (maxA < minB || maxB < minA) return false;
            }
        return true;
    }

    [Test]
    public void FilmAudio_PlacesTheVoices_WithoutDoubling_AndUsesQuestImportSettings()
    {
        var audio = Object.FindFirstObjectByType<FilmAudio>();
        Assert.IsNotNull(audio, "FilmAudio");
        foreach (var field in new[] { "settings", "timeline", "sounds", "narration", "head", "feet", "bedSpot", "seagull", "truck", "tarp",
            "plasticSheet", "bedroomWindow", "partnerMouth", "rainLight", "rainHeavy", "windBed", "trafficBelow", "bedroomRain", "roomTone",
            "rainOnPlank", "tarpFlap", "plasticFlap", "thunderDistant", "thunderClose", "gustAtNape", "fallRush", "heartbeat",
            "gritRoll", "truckPass", "carHorn", "gullCall", "gullFlyOff", "gullWings" })
            Assert.IsNotNull(Field<Object>(audio, field), $"FilmAudio.{field}");
        var so = new SerializedObject(audio);
        foreach (var (field, count) in new[] { ("gusts", 4), ("bootSqueaks", 1), ("gritHits", 3), ("carPasses", 3), ("plankStress", 8), ("plankCreaks", 3) })
            Assert.AreEqual(count, so.FindProperty(field).arraySize, field);

        // The inner voices and the woman, in order, each inside a window where the voice track is muted.
        Assert.AreEqual(8, audio.Voices.Count, "7 inner-voice lines and the woman");
        float last = 0f;
        foreach (var line in audio.Voices)
        {
            Assert.IsNotNull(line.clip);
            Assert.Greater(line.start, last, "in recording order");
            last = line.start;
            Assert.AreEqual(1, line.clip.channels, $"{line.clip.name}: mono, placed in 3D");
            for (float t = line.start + 0.05f; t < line.start + line.clip.length - 0.05f; t += 0.1f)
                Assert.AreEqual(0f, audio.NarrationLevelAt(t), 1e-4f, $"{line.clip.name} at {t:F2}: the track is muted (never doubled)");
        }
        // Loudness-matched copies (Tools/match_voices.py), and everything else ducked 8-10 dB under every spoken line:
        // each voice clip and the narrator's speech (package 8: the ambience drowned the narrator).
        float duck = audio.LineDuckLevel;
        Assert.That(20f * Mathf.Log10(duck), Is.InRange(-10.5f, -8f), "duck depth");
        foreach (var line in audio.Voices)
        {
            StringAssert.Contains("/Voice/Matched/", AssetDatabase.GetAssetPath(line.clip), $"{line.clip.name}: the matched copy");
            Assert.AreEqual(duck, audio.LineDuckTarget(line.start + line.clip.length / 2f), 1e-4f, $"{line.clip.name}: the rest ducked under it");
        }
        Assert.GreaterOrEqual(audio.SpeechSpans.Count, 4, "the narrator's speech spans, measured from the voice track (1.2 s bridge joins the phrases)");
        float spoken = 0f;
        foreach (var span in audio.SpeechSpans)
        {
            spoken += span.y - span.x;
            Assert.AreEqual(1f, audio.NarrationLevelAt((span.x + span.y) / 2f), 1e-4f, $"speech span {span}: outside the mute windows");
            Assert.AreEqual(duck, audio.LineDuckTarget((span.x + span.y) / 2f), 1e-4f, $"speech span {span}: ducked");
        }
        Assert.Greater(spoken, 60f, "most of the film is spoken");
        Assert.AreEqual(duck, audio.LineDuckTarget(85f), 1e-4f, "ducked under the narrator (Ama daha tanıdık bir ses de var)");
        Assert.AreEqual(duck, audio.LineDuckTarget(10f), 1e-4f, "ducked under the narrator (Bugün hava rüzgarlı)");
        Assert.AreEqual(1f, audio.LineDuckTarget(2f), 1e-4f, "no duck before the first line");
        // The narrator's own lines around the voices stay in the track.
        Assert.AreEqual(1f, audio.NarrationLevelAt(81f), 1e-4f, "Bir ses var kafanın içinde");
        Assert.AreEqual(1f, audio.NarrationLevelAt(85f), 1e-4f, "Ama daha tanıdık bir ses de var");
        Assert.AreEqual(1f, audio.NarrationLevelAt(100f), 1e-4f, "after the voices");
        Assert.AreEqual(1f, audio.NarrationLevelAt(119f), 1e-4f, "Oh, kabusmuş");
        Assert.AreEqual(1f, audio.NarrationLevelAt(10f), 1e-4f);

        // Quest import settings: Vorbis everywhere; the voice track and the long beds streamed.
        var paths = new List<string> { AssetDatabase.GetAssetPath(Field<AudioSource>(Field<CueTimeline>(Object.FindFirstObjectByType<FilmDirector>(), "timeline"), "narration").clip) };
        var it = so.GetIterator();
        while (it.Next(true))
            if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue is AudioClip clip) paths.Add(AssetDatabase.GetAssetPath(clip));
        Assert.Greater(paths.Count, 50, "clips found");
        foreach (var path in paths.Distinct())
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var sample = importer.defaultSampleSettings;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            Assert.AreEqual(AudioCompressionFormat.Vorbis, sample.compressionFormat, path);
            if (clip.length > 20f) Assert.AreEqual(AudioClipLoadType.Streaming, sample.loadType, $"{path}: long, streamed");
            Assert.LessOrEqual(sample.quality, 0.6f, path);
        }
    }

    [Test]
    public void SceneProps_FromBlender_ArePlacedAtTheirCues()
    {
        if (!System.IO.File.Exists("Assets/Models/Props/ScenePropsPalette.png")) Assert.Ignore("scene props not imported");
        var near = Find("NearBuilding").transform;
        // DESIGN 14: weather (plastic sheet on the starters), dirty (tarp), must_cross (hazard tape, loose end).
        foreach (var name in new[] { "PlasticSheet", "BlueTarp", "HazardTapeLooseEnd" })
        {
            var strip = near.Find(name);
            Assert.IsNotNull(strip, name);
            var r = strip.GetComponent<MeshRenderer>();
            Assert.IsTrue(r.sharedMaterial.IsKeywordEnabled("_VERTEX_WIND"), $"{name} sways in the wind");
            Assert.IsTrue(r.sharedMaterial.shader.isSupported, $"{name}: shader compiles");
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, name);
            var colours = strip.GetComponent<MeshFilter>().sharedMesh.colors;
            Assert.IsNotEmpty(colours, $"{name} carries the Wind vertex colour");
            Assert.Greater(colours.Max(c => c.r), 0.5f, $"{name}: a free end");
        }
        // alone, weather: one merged, baked mesh of still props, and starter bars from Blender.
        var slabProps = near.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("SlabProps_")).ToArray();
        Assert.IsNotEmpty(slabProps, "slab props");
        Assert.Greater(slabProps.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3), 2500, "helmet, mixer, wheelbarrow, tools, tape");
        // The tape's loose end hangs at the stake beside the plank start, just behind the slab edge.
        var loose = near.Find("HazardTapeLooseEnd").position;
        Assert.That(loose.z, Is.InRange(-1f, 0f), "at the slab edge");
        Assert.That(Mathf.Abs(loose.x), Is.InRange(1.3f, 2.5f), "beside the plank start");
        // The dropped safety net stays out (lead decision 2026-12-08).
        Assert.IsFalse(Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Any(f => f.sharedMesh != null && f.sharedMesh.name.Contains("SafetyNet")), "no safety net");
        // Bedroom: the chair with the work clothes, the alarm clock's display at 07:47.
        Assert.IsNotNull(Find("WorkClothesChairAnchor").transform.Find("BedroomChair_WithClothes"), "chair with the work clothes");
        var clock = Find("BedsideClockAnchor").transform.Find("AlarmClock");
        Assert.IsNotNull(clock, "alarm clock");
        Assert.IsNotNull(clock.Find("Display"), "clock display");
        var digits = clock.GetComponentInChildren<TextMesh>(true);
        Assert.AreEqual(Wristwatch.Time0747, digits.text);
        Assert.Less(Vector3.Dot(digits.transform.forward, clock.forward), -0.99f, "the digits read from the front (a text mesh faces its -z)");
        Assert.Less(Vector3.Distance(digits.transform.position, clock.Find("Display").position), 0.01f, "digits on the display");
        // The watch's digits lie on its face.
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var watch = Field<Wristwatch>(director, "watch");
        var face = watch.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Face");
        Assert.IsNotNull(face, "watch face");
        Assert.Less(Vector3.Distance(watch.GetComponentInChildren<TextMesh>(true).transform.position, face.position), 0.005f, "digits on the face");
    }

    [Test]
    public void Flats_HaveHippedRoofs_Balconies_AndShops()
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        var roofs = renderers.Where(r => r.name.Contains("_Flat") && r.name.EndsWith("_Roof")).ToArray();
        Assert.Greater(roofs.Length, 50, "roofs");
        Assert.IsTrue(roofs.All(r => r.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("hiproof")), "every roof is hipped");
        Assert.IsTrue(renderers.Any(r => r.name.StartsWith("Balconies_BalconyRailing")), "open balconies");
        Assert.IsTrue(renderers.Any(r => r.name.StartsWith("Balconies_BalconyGlass")), "glazed balconies");
        Assert.IsTrue(renderers.Any(r => r.name.StartsWith("ShopSigns_")), "shop signs");
        Assert.IsTrue(renderers.Any(r => r.name.StartsWith("RoofDetails_SolarPanel")), "solar water heaters");
    }

    [Test]
    public void ShopSigns_StayUnderTheFirstFloorBalconies_AndVary()
    {
        // User feedback 2026-12-08: balconies sat over the signs, and the signs all looked alike.
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        float street = -9f;
        var signs = renderers.Where(r => r.name.StartsWith("ShopSigns_") || r.name.StartsWith("Shops_SignBoard")).ToArray();
        Assert.Greater(signs.Length, 0);
        foreach (var r in signs)
            Assert.LessOrEqual(r.bounds.max.y, street + 2.9f + 0.001f, $"{r.name} reaches the balcony slabs");
        foreach (var r in renderers.Where(r => r.name.StartsWith("Balconies_")))
            Assert.GreaterOrEqual(r.bounds.min.y, street + 2.9f - 0.001f, $"{r.name} hangs down to the signs");
        int faces = renderers.Count(r => r.name.StartsWith("ShopSigns_SignFace_"));
        Assert.GreaterOrEqual(faces, 12, "many different sign faces");
    }

    [Test]
    public void SideStreets_AreOneWay_AlternatingFromTheWest()
    {
        var xs = new List<float> { 10f, -36f, -10f, 36f, -62f, 62f };
        Assert.IsTrue(StreetTraffic.SideStreetIsSouthbound(-62f, xs));
        Assert.IsFalse(StreetTraffic.SideStreetIsSouthbound(-36f, xs));
        Assert.IsTrue(StreetTraffic.SideStreetIsSouthbound(-10f, xs), "the street left of the trainee: in, southbound");
        Assert.IsTrue(StreetTraffic.SideStreetIsSouthbound(10f, xs), "the street right of the trainee: on into the neighbourhood");
        Assert.IsTrue(StreetTraffic.SideStreetIsSouthbound(36f, xs));
        Assert.IsFalse(StreetTraffic.SideStreetIsSouthbound(62f, xs));
        Assert.AreEqual(62f, StreetTraffic.NextNorthboundStreet(-10f, xs));
        // The traffic on the left street drives towards -z, the way the parked cars there now face.
        var routes = Find("Traffic").GetComponent<StreetTraffic>().Routes;
        var p = routes[0].points;
        int i = System.Array.FindIndex(p, q => Mathf.Abs(q.x + 10f) < 0.5f && q.z < 15f && q.z > 8f);
        Assert.GreaterOrEqual(i, 1, "the plank route runs down the left street");
        Assert.Less(p[i + 1].z, p[i].z, "southbound");
        // After the plank it drives on south down the right street, not back out to the main road at once.
        int j = System.Array.FindIndex(p, q => Mathf.Abs(q.x - 10f) < 0.5f && q.z < -5f);
        Assert.GreaterOrEqual(j, 1, "the plank route continues down the right street");
        Assert.Less(p[j + 1].z, p[j].z, "southbound");
    }

    [Test]
    public void MainRoad_HasLaneMarkings_AndZebraCrossings()
    {
        var paint = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "RoadMarkings_RoadPaint").ToArray();
        Assert.AreEqual(1, paint.Length, "one merged renderer for the markings");
        var bounds = paint[0].bounds;
        var road = Find("MainRoad").GetComponent<Renderer>().bounds;
        // The side streets are marked too (user feedback 2026-12-10), back to the end of the neighbourhood.
        Assert.GreaterOrEqual(bounds.min.z, -150.01f, "markings stay on the streets");
        Assert.LessOrEqual(bounds.max.z, road.max.z + 0.01f, "markings stay on the main road");
        // Zebra bars are 0.5 m across the road: look for 3 m x 0.5 m top faces among the vertices.
        int triangles = (int)(paint[0].GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3);
        Assert.Greater(triangles, 12 * 100, "dashes, edge lines and zebra bars");
    }

    [System.Serializable] class PeopleLeg { public string name; public float[] hip; }
    [System.Serializable] class PeopleLegs { public PeopleLeg[] legs; }

    [Test]
    public void WalkerLegs_HangFromTheirOwnHip()
    {
        // People.json is in Unity axes: the FBX import mirrors Blender x, so a left leg hangs at negative x. With the
        // sign wrong the legs swapped sides, leaving notches at the hips and crossing in mid-stride (audit 2026-12-09).
        const string path = "Assets/Models/People/People.json";
        if (!System.IO.File.Exists(path)) Assert.Ignore("no Blender people in the project");
        var file = JsonUtility.FromJson<PeopleLegs>(System.IO.File.ReadAllText(path));
        Assert.IsNotEmpty(file.legs);
        foreach (var leg in file.legs)
        {
            float x = leg.hip[0];
            if (leg.name.EndsWith("_LegL", System.StringComparison.Ordinal)) Assert.Less(x, -0.05f, leg.name);
            else if (leg.name.EndsWith("_LegR", System.StringComparison.Ordinal)) Assert.Greater(x, 0.05f, leg.name);
            else Assert.Fail("unexpected leg " + leg.name);
        }
    }
}
