// Edit mode checks of slice 3, W2 (docs/INTERACTION_PLAN.md, "Build contract, slice 3", "W2: hands, watch, upper body,
// steps in walk mode", "Tests (W2)"), with the supervisor's decisions of 2026-12-16:
//   A. the forearm (0.192 m) reaches the glove's SleeveEnd, not the wrist; test 3 reads "meets the SleeveEnd within 1 cm";
//   B. the torso is stretched from the level eye height, so the shoulders stay put when the head nods;
//   C. the hint arrow for a target nearer than the panel does not point back at the viewer (Slice3NearArrowTests).
// Point 1 and 5 read the built scene (Assets/Scenes/Site.unity) and the FBX files; points 2-4 build stand-ins in code
// around the real components (gloves instantiated from the FBX, so the empties are the art's). Expected values are the
// contract's numbers written out here.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice3BodyTests
{
    const float Dt = 1f / 72f;
    const string HandsFolder = "Assets/Models/Hands/";
    // Contract and decision A numbers.
    const float Upper = 0.30f, Fore = 0.192f, Reach = Upper + Fore, MaxStretch = 1.10f;
    const float SleeveEndBack = 0.078f;
    const float StepThreshold = 0.2f;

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

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    static void SetField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{name}");
        f.SetValue(target, value);
    }

    static GameObject LoadModel(string file)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(HandsFolder + file);
        Assert.IsNotNull(asset, HandsFolder + file);
        return asset;
    }

    static Transform FindDeep(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    /// <summary>A glove root as the scene builder makes it: an empty posed by ControllerHands with the FBX glove under it.</summary>
    Transform GloveRoot(string name, string model)
    {
        var root = new GameObject(name).transform;
        created.Add(root.gameObject);
        var glove = (GameObject)Object.Instantiate(LoadModel(model + ".fbx"), root, false);
        glove.name = model;
        return root;
    }

    /// <summary>Controller gloves with both anchors and the FBX gloves, the controllers held (no tracked hands).</summary>
    ControllerHands MakeHands(out Transform leftAnchor, out Transform rightAnchor)
    {
        var hands = Make<ControllerHands>("ControllerGloves");
        leftAnchor = new GameObject("LeftHandAnchor").transform;
        rightAnchor = new GameObject("RightHandAnchor").transform;
        created.Add(leftAnchor.gameObject);
        created.Add(rightAnchor.gameObject);
        hands.LeftAnchor = leftAnchor;
        hands.RightAnchor = rightAnchor;
        hands.LeftGlove = GloveRoot("LeftControllerGlove", "Glove_Left");
        hands.RightGlove = GloveRoot("RightControllerGlove", "Glove_Right");
        hands.ControllerOverride = _ => true;
        hands.Dressed = true;
        return hands;
    }

    /// <summary>
    /// A body stand-in as built (boots, legs, hips, torso, four sleeves with renderers), a rig and a head in it, the
    /// scene's plank (0.6 m onto each slab), the settings wired (walk mode), and the arms on the given hands.
    /// </summary>
    FeetStandIn MakeBody(out Transform rig, out Transform head, ControllerHands hands = null)
    {
        rig = new GameObject("Rig").transform;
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
        var feet = Make<FeetStandIn>("FeetStandIn");
        foreach (var (name, at) in new[] { ("BootLeft", new Vector3(-0.11f, 0f, 0.02f)), ("BootRight", new Vector3(0.11f, 0f, 0.02f)),
                                           ("LegLeft", Vector3.zero), ("LegRight", Vector3.zero), ("Hips", Vector3.zero), ("Torso", Vector3.zero) })
        {
            var part = new GameObject(name).transform;
            part.SetParent(feet.transform, false);
            part.localPosition = at;
        }
        foreach (var name in new[] { "UpperArmLeft", "ForearmLeft", "UpperArmRight", "ForearmRight" })
        {
            var sleeve = new GameObject(name);
            sleeve.transform.SetParent(feet.transform, false);
            sleeve.AddComponent<MeshFilter>();
            sleeve.AddComponent<MeshRenderer>();
            sleeve.SetActive(false);
        }
        SetField(feet, "head", head);
        SetField(feet, "rig", rig);
        SetField(feet, "plank", plank.transform);
        feet.Settings = settings;
        var arms = feet.gameObject.AddComponent<ArmRig>();
        arms.Hands = hands;
        arms.Settings = settings;
        return feet;
    }

    /// <summary>Puts the eyes where a head turning about its neck pivot has them.</summary>
    static void PoseHead(Transform head, Vector3 neck, Quaternion rotation) =>
        head.SetPositionAndRotation(neck + rotation * new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward), rotation);

    /// <summary>Moves a controller anchor so that its glove's SleeveEnd lands on the given point (anchor rotation kept).</summary>
    static void PutSleeveEnd(ControllerHands hands, Transform anchor, bool right, Vector3 point)
    {
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(hands.TryGetSleeveEnd(right, out Vector3 now), "test: the glove shows");
            anchor.position += point - now;
        }
    }

    static Vector3 SegmentEnd(Transform segment) => segment.position + segment.up * segment.localScale.y;

    // ---- Point 1: the glove models (FBX art against the constants the code keeps) ----

    [Test]
    public void GloveFbx_EmptiesMatchTheConstants_LeftHasAWatchMount_TheTorsoItsShoulders()
    {
        foreach (var name in new[] { "Glove_Left", "Glove_Right" })
        {
            var model = LoadModel(name + ".fbx").transform;
            var sleeveEnd = FindDeep(model, "SleeveEnd");
            Assert.IsNotNull(sleeveEnd, $"{name} has a SleeveEnd");
            Assert.Less(Vector3.Distance(model.InverseTransformPoint(sleeveEnd.position), new Vector3(0f, 0f, -SleeveEndBack)), 1e-3f,
                $"{name}: SleeveEnd 0.078 m behind the wrist on the glove's axis");
            Assert.AreEqual(ControllerHands.SleeveEndBack, SleeveEndBack, 1e-6f, "the arm's end constant");
            var mesh = model.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
            Assert.IsNotNull(mesh, $"{name}: a mesh");
            // Imported in the hand frame itself: no root turn, the fingers along +z, the thumb on -x (right) / +x (left).
            Assert.Less(Quaternion.Angle(model.localRotation, Quaternion.identity), 0.5f, $"{name}: no root rotation on import");
            Assert.AreEqual(Vector3.one, model.localScale, $"{name}: unit scale");
            var meshFilter = model.GetComponentInChildren<MeshFilter>(true);
            Assert.Less(Quaternion.Angle(meshFilter.transform.rotation, model.rotation), 0.5f, $"{name}: the mesh in the root's axes");
            Assert.Greater(mesh.bounds.max.z, 0.10f, $"{name}: the fingers reach forward (+z)");
            Assert.Less(mesh.bounds.min.z, -0.08f, $"{name}: the cuff behind the wrist (-z)");
            if (name == "Glove_Right") Assert.Less(mesh.bounds.min.x, -0.06f, "right glove: the thumb on -x");
            else Assert.Greater(mesh.bounds.max.x, 0.06f, "left glove: the thumb on +x");
            Debug.Log($"[Slice3Body] {name}: {mesh.triangles.Length / 3} triangles, bounds {mesh.bounds.min} .. {mesh.bounds.max}");
        }
        var left = LoadModel("Glove_Left.fbx").transform;
        var mount = FindDeep(left, "WatchMount");
        Assert.IsNotNull(mount, "the left glove has a WatchMount");
        Assert.IsNull(FindDeep(LoadModel("Glove_Right.fbx").transform, "WatchMount"), "only the left glove");
        Assert.Less(Vector3.Distance(left.InverseTransformPoint(mount.position), ControllerHands.WatchMountPosition), 1e-3f, "WatchMount position");
        Quaternion local = Quaternion.Inverse(left.rotation) * mount.rotation;
        Assert.Less(Quaternion.Angle(local, Quaternion.Euler(ControllerHands.WatchMountEuler)), 1f, "WatchMount rotation");
        // The mount is the pose the watch has on a tracked wrist: +x to the fingers (+z), +y out of the back (+y).
        Assert.Greater(Vector3.Dot(local * Vector3.right, Vector3.forward), 0.99f, "watch +x to the fingers");
        Assert.Greater(Vector3.Dot(local * Vector3.up, Vector3.up), 0.99f, "watch +y out of the back of the hand");

        var torso = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Boots/Torso_v4.fbx");
        Assert.IsNotNull(torso, "Torso_v4.fbx");
        foreach (var (name, side) in new[] { ("ShoulderL", -1f), ("ShoulderR", 1f) })
        {
            var shoulder = FindDeep(torso.transform, name);
            Assert.IsNotNull(shoulder, name);
            var expected = new Vector3(side * FeetStandIn.ShoulderMesh.x, FeetStandIn.ShoulderMesh.y, FeetStandIn.ShoulderMesh.z);
            Assert.Less(Vector3.Distance(torso.transform.InverseTransformPoint(shoulder.position), expected), 1e-3f, $"{name} in mesh space");
        }
        // The sleeves: unit length along +y, two slots (jacket, dark lining at the hem) on the forearm.
        foreach (var name in new[] { "UpperArm", "Forearm" })
        {
            var mesh = AssetDatabase.LoadAllAssetsAtPath($"Assets/Models/Boots/{name}.fbx").OfType<Mesh>().FirstOrDefault();
            Assert.IsNotNull(mesh, name);
            var info = new List<string>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var ys = mesh.GetIndices(sub).Select(i => mesh.vertices[i].y).ToArray();
                info.Add($"sub {sub}: {ys.Length / 3} tris, y {ys.Min():0.00}..{ys.Max():0.00}, mean {ys.Average():0.00}");
            }
            Debug.Log($"[Slice3Body] {name}: {mesh.subMeshCount} submeshes; {string.Join("; ", info)}");
            Assert.Greater(mesh.bounds.max.y, 0.95f, $"{name}: reaches y = 1 (unit length)");
        }
        var forearm = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Boots/Forearm.fbx").OfType<Mesh>().First();
        Assert.AreEqual(2, forearm.subMeshCount, "Forearm: jacket and lining");
        Assert.Greater(forearm.GetIndices(1).Select(i => forearm.vertices[i].y).Average(), 0.7f, "slot 1 is the lining at the hem end");
    }

    // ---- Point 2: the watch on the held left controller sits on the glove's WatchMount ----

    [Test]
    public void Watch_OnTheHeldLeftController_StaysWithin5mmOfTheGlovesWatchMount_OverAMovingPath()
    {
        var hands = MakeHands(out var leftAnchor, out _);
        hands.ControllerOverride = right => !right;
        var watchObject = new GameObject("Wristwatch");
        created.Add(watchObject);
        new GameObject("Model").transform.SetParent(watchObject.transform, false);
        var watch = watchObject.AddComponent<Wristwatch>();
        watch.ControllerHands = hands;
        watch.Worn = true;
        var mount = FindDeep(hands.LeftGlove, "WatchMount");
        Assert.IsNotNull(mount, "the scene's left glove carries a WatchMount");

        float worst = 0f, worstAngle = 0f;
        for (int frame = 0; frame < 144; frame++)
        {
            float t = frame * Dt;
            leftAnchor.SetPositionAndRotation(new Vector3(-0.25f + 0.3f * Mathf.Sin(2.1f * t), 1.1f + 0.2f * Mathf.Sin(3.3f * t), 0.3f + 0.15f * t),
                Quaternion.Euler(40f * Mathf.Sin(1.7f * t), 70f * t, 50f * Mathf.Sin(2.6f * t)));
            // Either order of the two scripts: the watch reads the hand frame, not the glove's transform of last frame.
            if (frame % 2 == 0) { Assert.IsTrue(watch.Place(), "placed"); hands.Refresh(); }
            else { hands.Refresh(); Assert.IsTrue(watch.Place(), "placed"); }
            worst = Mathf.Max(worst, Vector3.Distance(watch.transform.position, mount.position));
            worstAngle = Mathf.Max(worstAngle, Quaternion.Angle(watch.transform.rotation, mount.rotation));
        }
        Assert.Less(worst, 0.005f, $"W2 test 2: the watch strays {worst * 1000f:0.0} mm from the WatchMount");
        Assert.Less(worstAngle, 1f, "and turns with it");
        Assert.IsTrue(hands.LeftGlove.gameObject.activeSelf, "the left glove shows");

        // No left controller: no watch on it.
        hands.ControllerOverride = _ => false;
        Assert.IsFalse(watch.Place(), "no hand, no watch");
    }

    [Test]
    public void Watch_OnATrackedLeftHand_SitsOnTheWristAsBefore_TheSamePoseAsTheMount()
    {
        var hands = MakeHands(out var leftAnchor, out _);
        leftAnchor.SetPositionAndRotation(new Vector3(-0.2f, 1.1f, 0.35f), Quaternion.Euler(20f, 30f, -15f));
        var frame = ControllerHands.FrameOnAnchor(leftAnchor, false, hands.WristOffset);
        var watchObject = new GameObject("Wristwatch");
        created.Add(watchObject);
        var watch = watchObject.AddComponent<Wristwatch>();
        watch.HandOverride = () => (true, frame);
        Assert.IsTrue(watch.Place());
        Assert.IsTrue(hands.TryGetWatchMount(out Pose mount));
        Assert.Less(Vector3.Distance(watch.transform.position, mount.position), 0.001f, "the tracked wrist's spot is the mount's spot");
        Assert.Less(Quaternion.Angle(watch.transform.rotation, mount.rotation), 0.5f);
    }

    // ---- Point 3: the arms ----

    [Test]
    public void Arms_ReachTheGlovesSleeveEnd_Within1cm_ElbowDownAndOut_FromTheTorsosShoulders()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.Euler(45f, 0f, 0f));
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        // Held forward and low (gloves.py previews): the wrists 0.45 m under and 0.35 m ahead of the level eye.
        rightAnchor.SetPositionAndRotation(level + new Vector3(0.20f, -0.45f, 0.35f), Quaternion.Euler(25f, -10f, 20f));
        leftAnchor.SetPositionAndRotation(level + new Vector3(-0.20f, -0.45f, 0.35f), Quaternion.Euler(25f, 10f, -20f));
        feet.Follow(Dt);
        hands.Refresh();
        foreach (bool right in new[] { false, true })
        {
            string side = right ? "right" : "left";
            Assert.IsTrue(arms.Shown(right), $"{side} arm shows with its glove");
            var upper = arms.UpperArm(right);
            var fore = arms.Forearm(right);
            Assert.IsTrue(upper.gameObject.activeSelf && fore.gameObject.activeSelf, $"{side} sleeves on");
            var sleeveEnd = FindDeep(right ? hands.RightGlove : hands.LeftGlove, "SleeveEnd");
            float miss = Vector3.Distance(SegmentEnd(fore), sleeveEnd.position);
            Assert.Less(miss, 0.01f, $"W2 test 3 (decision A): the {side} forearm ends {miss * 100f:0.0} cm from the glove's SleeveEnd");
            Assert.Less(Vector3.Distance(upper.position, feet.ShoulderPoint(right)), 1e-4f, $"{side}: the upper arm starts at the shoulder");
            Assert.Less(Vector3.Distance(SegmentEnd(upper), fore.position), 1e-3f, $"{side}: the two sleeves meet at the elbow");
            Assert.AreEqual(Upper, upper.localScale.y, 1e-3f, $"{side}: in reach the upper arm is not stretched");
            Assert.AreEqual(Fore, fore.localScale.y, 1e-3f, $"{side}: nor the forearm");
            // Elbow down and out of the shoulder-to-hand line.
            Vector3 s = feet.ShoulderPoint(right), e = arms.Elbow(right), w = arms.End(right);
            Vector3 off = e - (s + Vector3.Project(e - s, w - s));
            Assert.Less(off.y, 0f, $"{side}: the elbow bends down");
            Assert.Greater(off.x * (right ? 1f : -1f), 0f, $"{side}: and out");
        }
        // The shoulders are the torso's, 0.19 m to each side.
        Assert.AreEqual(0.38f, Vector3.Distance(feet.ShoulderPoint(false), feet.ShoulderPoint(true)), 1e-3f, "shoulder width");
    }

    [Test]
    public void Arms_At115PercentOfReach_EndShort_NoSegmentStretchedOver10Percent()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        PoseHead(head, new Vector3(0f, 1.575f, -0.6f), Quaternion.identity);
        feet.Follow(Dt);
        foreach (float part in new[] { 1.05f, 1.15f })
        {
            Vector3 s = feet.ShoulderPoint(true);
            Vector3 goal = s + new Vector3(0.3f, -0.4f, 0.8f).normalized * Reach * part;
            PutSleeveEnd(hands, rightAnchor, true, goal);
            feet.Follow(Dt);
            var upper = arms.UpperArm(true);
            var fore = arms.Forearm(true);
            Assert.LessOrEqual(upper.localScale.y / Upper, MaxStretch + 1e-3f, $"{part:P0}: the upper arm stretched no more than 10 %");
            Assert.LessOrEqual(fore.localScale.y / Fore, MaxStretch + 1e-3f, $"{part:P0}: the forearm stretched no more than 10 %");
            float miss = Vector3.Distance(SegmentEnd(fore), goal);
            if (part < MaxStretch) Assert.Less(miss, 0.01f, "105 %: stretched, still on the SleeveEnd");
            else
            {
                Assert.Greater(miss, 0.02f, "115 %: the sleeve ends short of the glove (2.5 cm short at 110 %)");
                Assert.Less(Vector3.Angle(SegmentEnd(fore) - s, goal - s), 0.5f, "straight towards the glove");
            }
        }
    }

    [Test]
    public void Arms_HiddenWithTheirGlove_WhenTheGlovesAreOff_AndAfterTheKick_AndFollowATrackedHand()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        PoseHead(head, new Vector3(0f, 1.575f, -0.6f), Quaternion.identity);
        rightAnchor.SetPositionAndRotation(new Vector3(0.2f, 1.2f, -0.25f), Quaternion.Euler(25f, -10f, 20f));
        leftAnchor.SetPositionAndRotation(new Vector3(-0.2f, 1.2f, -0.25f), Quaternion.Euler(25f, 10f, -20f));
        bool Drawn(Transform t) => t.gameObject.activeInHierarchy && t.GetComponent<Renderer>().enabled;
        bool AnyArmDrawn() => new[] { false, true }.Any(r => Drawn(arms.UpperArm(r)) || Drawn(arms.Forearm(r)));

        feet.Follow(Dt);
        Assert.IsTrue(AnyArmDrawn(), "test: the arms show in the dream with the controllers held");
        // Out of the dream: no gloves, no arms.
        hands.Dressed = false;
        feet.Follow(Dt);
        Assert.IsFalse(AnyArmDrawn(), "W2 test 3: arms hidden when the gloves are hidden");
        // The right controller put down: only the left arm.
        hands.Dressed = true;
        hands.ControllerOverride = right => !right;
        feet.Follow(Dt);
        Assert.IsTrue(Drawn(arms.Forearm(false)), "the left arm with its glove");
        Assert.IsFalse(Drawn(arms.UpperArm(true)) || Drawn(arms.Forearm(true)), "no right glove, no right arm");
        // The kick: the body hides, arms included, while the gloves still show.
        hands.ControllerOverride = _ => true;
        feet.Hidden = true;
        feet.Follow(Dt);
        Assert.IsTrue(arms.Shown(true) && arms.Shown(false), "test: the gloves still show");
        Assert.IsFalse(AnyArmDrawn(), "W2 test 3: arms hidden after the kick with the legs and torso");
        feet.Hidden = false;
        feet.Follow(Dt);
        Assert.IsTrue(AnyArmDrawn(), "back in the black");

        // A tracked right hand wins over the controller: the arm reaches 0.078 m back along its forearm from its wrist.
        var wrist = new Vector3(0.18f, 1.15f, -0.3f);
        var tracked = HandFrame.From(wrist, wrist + new Vector3(-0.02f, 0.01f, 0.09f), wrist + new Vector3(0.03f, -0.01f, 0.08f), true);
        hands.TrackedOverride = right => (right, right ? tracked : default);
        feet.Follow(Dt);
        Vector3 expected = tracked.Wrist - tracked.Forward * SleeveEndBack;
        Assert.Less(Vector3.Distance(SegmentEnd(arms.Forearm(true)), expected), 0.01f, "the arm reaches the tracked wrist's SleeveEnd");
    }

    [Test]
    public void Shoulders_StayPut_WhenTheHeadNods_TorsoStretchedFromTheLevelEye_CrouchStillUnderTheEyes()
    {
        var feet = MakeBody(out _, out var head);
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        Vector3 left0 = feet.ShoulderPoint(false), right0 = feet.ShoulderPoint(true);
        // Decision B: at the reference trainee (level eye 1.65 m) the shoulder line is about 0.18 m under the eyes.
        Assert.AreEqual(1.65f - 0.18f, right0.y, 0.01f, "shoulders 0.18 m under the level eyes");
        foreach (float pitch in new[] { 30f, 60f, 88f })
        {
            PoseHead(head, neck, Quaternion.Euler(pitch, 0f, 0f));
            feet.Follow(Dt);
            Assert.Less(Vector3.Distance(feet.ShoulderPoint(false), left0), 0.01f, $"pitch {pitch}: the left shoulder stays");
            Assert.Less(Vector3.Distance(feet.ShoulderPoint(true), right0), 0.01f, $"pitch {pitch}: the right shoulder stays");
        }
        // Crouching (the level eye goes down too): the torso's top stays 0.30 m under the eyes down to a 0.6 m crouch.
        var torso = feet.transform.Find("Torso");
        foreach (float eye in new[] { 1.65f, 1.3f, 1.05f })
        {
            feet.PoseLegs(eye, eye);
            float top = torso.localPosition.y + FeetStandIn.TorsoTop * torso.localScale.y;
            Assert.LessOrEqual(top, eye - FeetStandIn.TorsoClearance + 1e-3f, $"level eye {eye}: the torso under the eyes");
        }
    }

    // ---- Point 4: steps in walk mode ----

    struct WalkLog
    {
        public int steps;
        public List<int> order;
        public float worstPlantedSlide;
    }

    /// <summary>Moves the neck by `velocity` for `seconds` (head level), stepping the body; counts steps and planted-boot slides.</summary>
    static WalkLog Walk(FeetStandIn feet, Transform head, ref Vector3 neck, Vector3 velocity, float seconds, Quaternion look)
    {
        var log = new WalkLog { order = new List<int>() };
        int lastStepping = feet.SteppingFoot;
        Vector3 leftBefore = feet.LeftBoot.position, rightBefore = feet.RightBoot.position;
        int frames = Mathf.RoundToInt(seconds / Dt);
        for (int i = 0; i < frames; i++)
        {
            neck += velocity * Dt;
            PoseHead(head, neck, look);
            feet.Follow(Dt);
            int stepping = feet.SteppingFoot;
            if (stepping >= 0 && stepping != lastStepping) { log.steps++; log.order.Add(stepping); }
            // A boot neither stepping now nor last frame is planted: it must not move along the ground.
            if (stepping != 0 && lastStepping != 0) log.worstPlantedSlide = Mathf.Max(log.worstPlantedSlide, Flat(feet.LeftBoot.position - leftBefore).magnitude);
            if (stepping != 1 && lastStepping != 1) log.worstPlantedSlide = Mathf.Max(log.worstPlantedSlide, Flat(feet.RightBoot.position - rightBefore).magnitude);
            leftBefore = feet.LeftBoot.position;
            rightBefore = feet.RightBoot.position;
            lastStepping = stepping;
        }
        return log;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    [Test]
    public void WalkSteps_HeadAt0point5mPerSecondAlongThePlank_AlternatingSteps_PlantedBootNeverSlides_BootsOnThePlank()
    {
        var feet = MakeBody(out _, out var head);
        Assert.IsTrue(feet.WalkMode, "test: VoiceWaits with the settings wired");
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        var log = Walk(feet, head, ref neck, new Vector3(0f, 0f, 0.5f), 4f, Quaternion.identity);
        Assert.GreaterOrEqual(log.steps, 4, "W2 test 4: real walking makes steps");
        for (int i = 1; i < log.order.Count; i++) Assert.AreNotEqual(log.order[i - 1], log.order[i], $"W2 test 4: steps alternate ({string.Join(",", log.order)})");
        Assert.Less(log.worstPlantedSlide, 0.005f, $"W2 test 4: the planted boot slid {log.worstPlantedSlide * 1000f:0.0} mm in a frame");
        // Neither boot is left far behind the walking body.
        float behind = Mathf.Max(Flat(feet.transform.position - feet.LeftBoot.position).magnitude, Flat(feet.transform.position - feet.RightBoot.position).magnitude);
        Assert.Less(behind, 0.6f, "the boots keep up");

        // Stopping brings both boots under the body, on the plank's top (0.08 m).
        Walk(feet, head, ref neck, Vector3.zero, 2.5f, Quaternion.identity);
        Assert.AreEqual(-1, feet.SteppingFoot, "standing");
        foreach (var (boot, x) in new[] { (feet.LeftBoot, -0.11f), (feet.RightBoot, 0.11f) })
        {
            Vector3 spot = feet.transform.TransformPoint(new Vector3(x, 0f, 0.02f));
            Assert.Less(Flat(boot.position - spot).magnitude, 0.05f, $"{boot.name} back under the body");
            Assert.AreEqual(0.08f, boot.position.y, 0.005f, $"{boot.name} on the plank's top");
        }
    }

    [Test]
    public void WalkSteps_ALeanOf0point15m_MakesNoStep_Walking0point4mSideways_MakesAStep()
    {
        var feet = MakeBody(out _, out var head);
        Vector3 neck = new Vector3(0f, 1.575f, -1.2f);   // on the slab, behind the plank
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        // Leaning out to look down: the head (and the neck) 0.15 m forward over half a second, held, and back.
        var lean = Walk(feet, head, ref neck, new Vector3(0f, 0f, 0.3f), 0.5f, Quaternion.Euler(60f, 0f, 0f));
        lean.steps += Walk(feet, head, ref neck, Vector3.zero, 1.5f, Quaternion.Euler(60f, 0f, 0f)).steps;
        lean.steps += Walk(feet, head, ref neck, new Vector3(0f, 0f, -0.3f), 0.5f, Quaternion.identity).steps;
        lean.steps += Walk(feet, head, ref neck, Vector3.zero, 1.5f, Quaternion.identity).steps;
        Assert.AreEqual(0, lean.steps, "W2 test 4: a lean of 0.15 m makes no step");
        // The same 0.15 m sideways: still none (any direction counts against the 0.2 m support distance).
        var sideLean = Walk(feet, head, ref neck, new Vector3(0.3f, 0f, 0f), 0.5f, Quaternion.identity);
        sideLean.steps += Walk(feet, head, ref neck, Vector3.zero, 1f, Quaternion.identity).steps;
        Assert.AreEqual(0, sideLean.steps, "a sideways lean of 0.15 m makes no step");
        Walk(feet, head, ref neck, new Vector3(-0.3f, 0f, 0f), 0.5f, Quaternion.identity);
        // Walking 0.4 m sideways (to the left, on the slab).
        var side = Walk(feet, head, ref neck, new Vector3(-0.4f, 0f, 0f), 1f, Quaternion.identity);
        side.steps += Walk(feet, head, ref neck, Vector3.zero, 2f, Quaternion.identity).steps;
        Assert.GreaterOrEqual(side.steps, 1, "W2 test 4: walking 0.4 m sideways makes at least one step");
        Assert.Less(side.worstPlantedSlide, 0.005f, "no planted boot slid");
        Assert.Less(Flat(feet.LeftBoot.position - feet.transform.TransformPoint(new Vector3(-0.11f, 0f, 0.02f))).magnitude, 0.05f, "the boots followed");
    }

    [Test]
    public void WalkSteps_TurningInPlace_StepsOnceTheBodyTurnedPast35Degrees_NotBefore()
    {
        var feet = MakeBody(out _, out var head);
        Vector3 neck = new Vector3(0f, 1.575f, -1.2f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        // The head turns 80 degrees: the body follows past its 50 degree head turn, so it faces 30 degrees round: no step.
        int steps = 0;
        int last = -1;
        for (float yaw = 0f; yaw <= 80f; yaw += 1f)
        {
            PoseHead(head, neck, Quaternion.Euler(0f, yaw, 0f));
            feet.Follow(Dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        Assert.AreEqual(0, steps, "the body turned 30 degrees: no step yet");
        // On to 130 degrees: the body faces 80 degrees round, past 35 from the boots: small steps on the spot.
        for (float yaw = 80f; yaw <= 130f; yaw += 1f)
        {
            PoseHead(head, neck, Quaternion.Euler(0f, yaw, 0f));
            feet.Follow(Dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        for (int i = 0; i < 200; i++)
        {
            feet.Follow(Dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        Assert.GreaterOrEqual(steps, 2, "W2.4: turning in place makes steps on the spot");
        float bodyYaw = Vector3.SignedAngle(Vector3.forward, Flat(feet.transform.forward), Vector3.up);
        foreach (var boot in new[] { feet.LeftBoot, feet.RightBoot })
        {
            float bootYaw = Vector3.SignedAngle(Vector3.forward, Flat(boot.forward), Vector3.up);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(bootYaw, bodyYaw)), 12f, $"{boot.name} turned with the body");
        }
        Assert.Less(Flat(feet.transform.position - (feet.LeftBoot.position + feet.RightBoot.position) * 0.5f).magnitude, StepThreshold,
            "the boots stayed under the body: steps on the spot");
        AssertHemsOnTheBoots(feet);
    }

    /// <summary>Each trouser leg's bottom sits 0.13 m up and 0.09 m behind its boot along the boot's own heading.</summary>
    static void AssertHemsOnTheBoots(FeetStandIn feet)
    {
        foreach (var (boot, leg) in new[] { (feet.LeftBoot, feet.transform.Find("LegLeft")), (feet.RightBoot, feet.transform.Find("LegRight")) })
        {
            Vector3 heading = Flat(boot.forward).normalized;
            Vector3 hem = boot.position + Vector3.up * 0.13f - heading * 0.09f;
            Assert.Less(Vector3.Distance(leg.position, hem), 0.005f, $"{leg.name}: the hem on its boot's heel (boot yaw kept)");
        }
    }

    /// <summary>Runs frames with an action before each body step; counts steps and planted-boot slides on the ground.</summary>
    static WalkLog RunFrames(FeetStandIn feet, float seconds, System.Action each, System.Action<WalkLog> afterFrame = null)
    {
        var log = new WalkLog { order = new List<int>() };
        int lastStepping = feet.SteppingFoot;
        Vector3 leftBefore = feet.LeftBoot.position, rightBefore = feet.RightBoot.position;
        for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
        {
            each?.Invoke();
            feet.Follow(Dt);
            int stepping = feet.SteppingFoot;
            if (stepping >= 0 && stepping != lastStepping) { log.steps++; log.order.Add(stepping); }
            if (stepping != 0 && lastStepping != 0) log.worstPlantedSlide = Mathf.Max(log.worstPlantedSlide, Flat(feet.LeftBoot.position - leftBefore).magnitude);
            if (stepping != 1 && lastStepping != 1) log.worstPlantedSlide = Mathf.Max(log.worstPlantedSlide, Flat(feet.RightBoot.position - rightBefore).magnitude);
            leftBefore = feet.LeftBoot.position;
            rightBefore = feet.RightBoot.position;
            lastStepping = stepping;
            afterFrame?.Invoke(log);
        }
        return log;
    }

    static float YawOf(Vector3 v) => Vector3.SignedAngle(Vector3.forward, Flat(v), Vector3.up);

    [Test]
    public void WalkSteps_WithTheRealRigPlacement_StickWalkSmoothTurnReplacementAndFall()
    {
        var feet = MakeBody(out var rig, out var head);
        var startSpot = new GameObject("StartSpot").transform;
        created.Add(startSpot.gameObject);
        startSpot.position = new Vector3(0f, 0f, -1.2f);
        var vignette = Make<ComfortVignette>("Vignette");
        SetField(vignette, "settings", settings);
        var placement = Make<RigPlacement>("Placement");
        SetField(placement, "settings", settings);
        SetField(placement, "rig", rig);
        SetField(placement, "startSpot", startSpot);
        SetField(placement, "head", head);
        SetField(placement, "vignette", vignette);
        SetField(feet, "placement", placement);
        head.localPosition = new Vector3(0.3f, 1.65f, 0.2f);
        head.localRotation = Quaternion.Euler(0f, 25f, 0f);
        placement.PlaceHeadAtStart();
        feet.Follow(Dt);
        Assert.AreEqual(-1, feet.SteppingFoot, "placed: standing");

        // Stick walk (rig moved by AddWalk) at 0.6 m/s along the plank for 4 s: alternating steps, no planted boot slides.
        // About one step a second at this pace (the same cadence as test 4's head walk).
        var walk = RunFrames(feet, 4f, () => placement.AddWalk(Vector3.forward * 0.6f * Dt));
        Debug.Log($"[Slice3Body] stick walk 0.6 m/s for 4 s: {walk.steps} steps ({string.Join(",", walk.order)})");
        Assert.GreaterOrEqual(walk.steps, 4, "the stick walk makes steps");
        for (int i = 1; i < walk.order.Count; i++) Assert.AreNotEqual(walk.order[i - 1], walk.order[i], $"alternating ({string.Join(",", walk.order)})");
        Assert.Less(walk.worstPlantedSlide, 0.005f, "stick walk: the planted boot does not slide");
        RunFrames(feet, 2f, null);

        // Held smooth turn (TurnAboutHead) at 90 degrees/s for 2 s: steps on the spot, boots trail the body only so far.
        float trailing = 0f;
        var turn = RunFrames(feet, 2f, () => placement.TurnAboutHead(90f * Dt), _ =>
        {
            float boots = YawOf(feet.LeftBoot.forward + feet.RightBoot.forward);
            trailing = Mathf.Max(trailing, Mathf.Abs(Mathf.DeltaAngle(boots, YawOf(feet.transform.forward))));
        });
        Debug.Log($"[Slice3Body] smooth turn 90 deg/s: {turn.steps} steps, boots trail the body by at most {trailing:0.0} degrees, " +
                  $"planted slide {turn.worstPlantedSlide * 1000f:0.0} mm");
        Assert.GreaterOrEqual(turn.steps, 3, "turning in place makes steps");
        Assert.Less(turn.worstPlantedSlide, 0.005f, "turning: no planted boot slides");
        Assert.Less(trailing, 75f, "the boots keep up with a held turn");
        RunFrames(feet, 2f, null);
        foreach (var boot in new[] { feet.LeftBoot, feet.RightBoot })
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(YawOf(boot.forward), YawOf(feet.transform.forward))), 12f, $"{boot.name} faces the body's way again");
        AssertHemsOnTheBoots(feet);

        // A re-placement (the next run's start): both boots under the body at once, no step.
        head.localPosition += new Vector3(0.6f, 0f, -0.4f);
        placement.PlaceHeadAtStart();
        feet.Follow(Dt);
        Assert.AreEqual(-1, feet.SteppingFoot, "re-placed: no step");
        foreach (var (boot, x) in new[] { (feet.LeftBoot, -0.11f), (feet.RightBoot, 0.11f) })
            Assert.Less(Flat(boot.position - feet.transform.TransformPoint(new Vector3(x, 0f, 0.02f))).magnitude, 0.01f, $"{boot.name} seated under the body");

        // The fall: the boots go down with the rig.
        placement.SetDrop(2f);
        feet.Follow(Dt);
        Assert.Less(feet.LeftBoot.position.y, -1.9f, "falling: the left boot goes down with the rig");
        Assert.Less(feet.RightBoot.position.y, -1.9f, "and the right");
    }

    [Test]
    public void WalkSteps_OnlyInVoiceWaits_FixedFilmKeepsTheGlideSteps()
    {
        settings.interaction = InteractionModel.FixedFilm;
        var feet = MakeBody(out _, out var head);
        Assert.IsFalse(feet.WalkMode, "FixedFilm: no walk-mode steps");
        Vector3 neck = new Vector3(0f, 1.575f, -1.2f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        // Real walking in FixedFilm is not carrying: the boots stay under the body as before, no step.
        var log = Walk(feet, head, ref neck, new Vector3(0f, 0f, 0.5f), 1.5f, Quaternion.identity);
        Assert.AreEqual(0, log.steps, "FixedFilm: the boots go with the body (glide steps only)");
    }
}

/// <summary>
/// Supervisor decision C (slice 3, W1 follow-up, 2026-12-16): in near mode (the target within 25 degrees of the gaze) a
/// target nearer to the eye than the hint panel (1.5 m: the palm, the watch, the harness) lies behind the arrow, so
/// aiming at it in 3D pointed the arrow back at the viewer. The arrow then takes the off-view rule's direction. Same
/// stand-in film as Slice3UiTests: the voice is brought to its wait for `factory`, the hint shown, and the factory target
/// moved to where the arrow's target has to be.
/// </summary>
public class Slice3NearArrowTests
{
    const float Dt = 1f / 72f;
    const float EyeHeight = 1.65f;
    const float PanelDistance = 1.5f;

    readonly List<Object> created = new List<Object>();
    PrototypeSettings settings;
    CueTable table;
    CueTimeline timeline;
    GuidedActions guided;
    FilmDirector director;
    HintDisplay hint;
    Transform rig, head, factory;

    [SetUp]
    public void SetUp()
    {
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        created.Add(settings);
        table = CueTable.CreateDefault();
        created.Add(table);
        var startSpot = Spot("StartSpot", new Vector3(0f, 0f, -0.6f));
        var plankStart = Spot("PlankStart", Vector3.zero);
        factory = Spot("FactoryTarget", new Vector3(0f, 10f, -100f));
        rig = new GameObject("Rig").transform;
        created.Add(rig.gameObject);
        rig.SetPositionAndRotation(new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 40f, 0f));
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.2f, EyeHeight, -0.3f);

        timeline = Make<CueTimeline>("Timeline");
        timeline.Table = table;
        guided = Make<GuidedActions>("GuidedActions");
        guided.Head = head;
        guided.Rig = rig;
        guided.Settings = settings;
        guided.FactoryTarget = factory;
        var vignette = Make<ComfortVignette>("Vignette");
        SetPrivate(vignette, "settings", settings);
        var placement = Make<RigPlacement>("Placement");
        SetPrivate(placement, "settings", settings);
        SetPrivate(placement, "rig", rig);
        SetPrivate(placement, "startSpot", startSpot);
        SetPrivate(placement, "head", head);
        SetPrivate(placement, "vignette", vignette);
        var fader = Make<ViewFader>("Fader");
        director = Make<FilmDirector>("Director");
        SetPrivate(director, "settings", settings);
        SetPrivate(director, "timeline", timeline);
        SetPrivate(director, "placement", placement);
        SetPrivate(director, "head", head);
        SetPrivate(director, "fader", fader);
        director.Actions = guided;
        var walk = Make<WalkControls>("WalkControls");
        walk.Settings = settings;
        walk.Director = director;
        walk.Placement = placement;
        walk.Vignette = vignette;
        hint = Make<HintDisplay>("HintDisplay");
        hint.Actions = guided;
        hint.Settings = settings;
        hint.Head = head;
        hint.PlankStart = plankStart;
        hint.PlankAxis = startSpot;
        director.GoIdle();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    T Make<T>(string name) where T : Component
    {
        var go = new GameObject(name);
        created.Add(go);
        return go.AddComponent<T>();
    }

    Transform Spot(string name, Vector3 at)
    {
        var go = new GameObject(name);
        created.Add(go);
        go.transform.position = at;
        return go.transform;
    }

    static void SetPrivate(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }

    void Face(float yaw, float pitchUp) => head.rotation = Quaternion.Euler(-pitchUp, yaw, 0f);
    Vector3 OffGaze(float right, float up) => head.rotation * (Quaternion.Euler(-up, right, 0f) * Vector3.forward);

    void ShowFactoryHint()
    {
        director.StartRun();
        Face(0f, 0f);
        int frames = 0;
        while (!(timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue == "factory" && hint.Shown))
        {
            if (frames++ > 40000) Assert.Fail($"the hint for `factory` never showed: the clock is at {timeline.Time:0.00} s");
            timeline.Tick(Dt);
            guided.Step(Dt);
            hint.Step(Dt);
            if (timeline.Holding && guided.HeldAction != null && guided.HeldAction.cue != "factory")
            {
                Assert.IsTrue(guided.CompleteHeldAsAssisted(), $"the trainer ends the wait for `{guided.HeldAction?.cue}`");
                timeline.Tick(0f);
            }
        }
    }

    // The supervisor's case is 0.6 m ahead and 25 degrees down; 25 is the near/off-view boundary itself, so 24 degrees is
    // checked as well with near mode asserted (at exactly 25 either mode may apply; both must pass).
    [TestCase(0f, -25f, 0.6f)]
    [TestCase(0f, -24f, 0.6f)]
    [TestCase(12f, -15f, 0.5f)]
    [TestCase(-10f, 5f, 1.0f)]
    public void TheArrow_ForANearTargetInNearMode_DoesNotPointTowardsTheEye_AndShowsItsWayOnTheViewPlane(float right, float up, float distance)
    {
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + OffGaze(right, up) * distance;
        Assert.Less(distance, PanelDistance, "test: nearer than the panel");
        for (int i = 0; i < 72; i++) hint.Step(Dt);
        Assert.IsTrue(hint.Shown, "the hint shows");
        if (Mathf.Sqrt(right * right + up * up) < 24.5f) Assert.IsFalse(hint.ArrowOffView, "test: near mode");
        Vector3 toEye = head.position - hint.Arrow.position;
        // The rule this replaces aimed from the arrow at the target, which here points towards the eye.
        Assert.Greater(Vector3.Dot((factory.position - hint.Arrow.position).normalized, toEye), 0f,
            "test: aiming at the target in 3D would point towards the eye");
        Assert.LessOrEqual(Vector3.Dot(hint.Arrow.forward, toEye), 0f, "decision C: the arrow has no part pointing towards the eye");
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): the target's way as seen from the arrow (across the line of sight to it), not from the head.
        Vector3 sight = hint.Arrow.position - head.position;
        float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, sight),
            Vector3.ProjectOnPlane(factory.position - hint.Arrow.position, sight));
        Assert.Less(onPlane, 20f, $"decision C: across the line of sight the arrow is {onPlane:0.0} degrees off the target's way from the arrow");
    }

    [Test]
    public void TheArrow_ForAFarTargetInNearMode_StillPointsAtItIn3D()
    {
        ShowFactoryHint();
        Face(0f, 0f);
        factory.position = head.position + OffGaze(10f, -10f) * 3f;
        for (int i = 0; i < 72; i++) hint.Step(Dt);
        Assert.IsFalse(hint.ArrowOffView);
        // near-mode depth tilt clamped (supervisor, 2026-12-16, eye probe): its way on the view plane, at most 30 degrees into the depth.
        float onPlane = Vector3.Angle(Vector3.ProjectOnPlane(hint.Arrow.forward, head.forward), Vector3.ProjectOnPlane(factory.position - hint.Arrow.position, head.forward));
        Assert.Less(onPlane, 10f, $"W1.2 beyond the panel: on the view plane the arrow is {onPlane:0.0} degrees off the target's way");
        float tilt = Mathf.Asin(Mathf.Clamp(Vector3.Dot(hint.Arrow.forward, head.forward), -1f, 1f)) * Mathf.Rad2Deg;
        Assert.LessOrEqual(Mathf.Abs(tilt), 31f, $"the arrow tilts {tilt:0.0} degrees into the depth (at most 30)");
    }
}

/// <summary>
/// Points 1 and 5 on the built scene (Assets/Scenes/Site.unity, opened read-only, nothing saved): the controller gloves
/// are the FBX models on the gloves' palette, the left one with its WatchMount; the watch is the worn model; the body has
/// Torso_v4, four sleeves and the arm rig; and the new parts' renderer count, which the render budget guard
/// (SiteSceneTests.RenderCost) counts.
/// </summary>
public class Slice3BodySceneTests
{
    [OneTimeSetUp]
    public void OpenScene() => EditorSceneManager.OpenScene("Assets/Scenes/Site.unity", OpenSceneMode.Single);

    static T Field<T>(Object target, string field) where T : Object
    {
        var prop = new SerializedObject(target).FindProperty(field);
        Assert.IsNotNull(prop, $"{target.GetType().Name}.{field} does not exist");
        return prop.objectReferenceValue as T;
    }

    static string MeshPath(Renderer r) => AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>()?.sharedMesh);

    [Test]
    public void TheScenesGloves_AreTheFbxModels_WithTheGlovesPalette_TheLeftHasAWatchMount_TheWatchIsTheWornOne()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var hands = Field<ControllerHands>(director, "controllerGloves");
        Assert.IsNotNull(hands, "FilmDirector.controllerGloves");
        foreach (var (root, model) in new[] { (hands.LeftGlove, "Glove_Left"), (hands.RightGlove, "Glove_Right") })
        {
            Assert.IsNotNull(root, model);
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(1, renderers.Length, $"{root.name}: one renderer (the FBX glove)");
            Assert.AreEqual($"Assets/Models/Hands/{model}.fbx", MeshPath(renderers[0]), $"W2 test 1: {root.name} wears {model}.fbx");
            Assert.AreEqual("GlovesPalette", renderers[0].sharedMaterial?.name, $"W2 test 1: {root.name} has the glove material");
            Assert.IsNotNull(root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "SleeveEnd"), $"{root.name}: SleeveEnd");
        }
        var mount = hands.LeftGlove.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "WatchMount");
        Assert.IsNotNull(mount, "W2 test 1: the left glove has a WatchMount");
        Assert.Less(Vector3.Distance(hands.LeftGlove.InverseTransformPoint(mount.position), ControllerHands.WatchMountPosition), 1e-3f,
            "the mount where ControllerHands puts the watch");

        var watch = Field<Wristwatch>(director, "watch");
        var watchRenderers = watch.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<MeshFilter>() != null).ToArray();
        Assert.IsTrue(watchRenderers.Any(r => MeshPath(r) == "Assets/Models/Hands/Wristwatch_Worn.fbx"), "W2.2: the worn watch model");
        Assert.IsTrue(watchRenderers.All(r => MeshPath(r) == "Assets/Models/Hands/Wristwatch_Worn.fbx"), "no bedside watch on the wrist");
        Assert.IsNotNull(watch.transform.Find("Model"), "the watch keeps its Model child");
    }

    [Test]
    public void TheScenesBody_HasTorsoV4_FourSleeves_AndTheArmRig_TheNewPartsCounted()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var feet = Field<FeetStandIn>(director, "feet");
        Assert.IsNotNull(feet, "FilmDirector.feet");
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset"), feet.Settings,
            "the body reads the interaction model (walk-mode steps)");
        var torso = feet.transform.Find("Torso");
        Assert.IsNotNull(torso, "Torso");
        Assert.AreEqual("Assets/Models/Boots/Torso_v4.fbx", MeshPath(torso.GetComponent<MeshRenderer>()), "the closed torso");
        var arms = feet.GetComponent<ArmRig>();
        Assert.IsNotNull(arms, "ArmRig on the body");
        Assert.AreEqual(Field<ControllerHands>(director, "controllerGloves"), arms.Hands, "the arms read the gloves");
        int sleeveTriangles = 0;
        foreach (var (name, model) in new[] { ("UpperArmLeft", "UpperArm"), ("ForearmLeft", "Forearm"), ("UpperArmRight", "UpperArm"), ("ForearmRight", "Forearm") })
        {
            var sleeve = feet.transform.Find(name);
            Assert.IsNotNull(sleeve, name);
            Assert.IsFalse(sleeve.gameObject.activeSelf, $"{name} saved hidden (shown only with its glove)");
            var r = sleeve.GetComponent<MeshRenderer>();
            Assert.AreEqual($"Assets/Models/Boots/{model}.fbx", MeshPath(r), name);
            Assert.AreEqual("Jacket", r.sharedMaterials[0].name, $"{name}: the jacket");
            if (r.sharedMaterials.Length > 1) Assert.AreEqual("JacketInside", r.sharedMaterials[1].name, $"{name}: the lining");
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) sleeveTriangles += (int)(mesh.GetIndexCount(sub) / 3);
        }
        // Point 5: what the new parts add to the render budget (SiteSceneTests.RenderCost keeps the guard).
        var hands = arms.Hands;
        int gloveRenderers = hands.LeftGlove.GetComponentsInChildren<MeshRenderer>(true).Length + hands.RightGlove.GetComponentsInChildren<MeshRenderer>(true).Length;
        int gloveTriangles = hands.LeftGlove.GetComponentsInChildren<MeshFilter>(true).Concat(hands.RightGlove.GetComponentsInChildren<MeshFilter>(true))
            .Sum(f => f.sharedMesh.triangles.Length / 3);
        var watch = Field<Wristwatch>(director, "watch");
        int watchTriangles = watch.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3);
        int torsoTriangles = torso.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
        Debug.Log($"[Slice3Body] new parts: glove renderers {gloveRenderers} ({gloveTriangles} tris), sleeves 4 ({sleeveTriangles} tris), " +
                  $"torso {torsoTriangles} tris, watch {watchTriangles} tris");
        Assert.AreEqual(2, gloveRenderers, "two glove renderers (the slice 2 primitives were eight)");
    }
}
