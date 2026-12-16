// Edit mode checks of slice 3, W2 (docs/INTERACTION_PLAN.md, "Build contract, slice 3", "W2: hands, watch, upper body,
// steps in walk mode", "Tests (W2)"), with the supervisor's decisions of 2026-12-16:
//   A. the forearm (0.192 m) reaches the glove's SleeveEnd, not the wrist; test 3 reads "meets the SleeveEnd within 1 cm";
//   B. the torso is stretched from the level eye height, so the shoulders stay put when the head nods;
//   C. the hint arrow for a target nearer than the panel does not point back at the viewer (Slice3NearArrowTests).
// Point 1 and 5 read the built scene (Assets/Scenes/Site.unity) and the FBX files; points 2-4 build stand-ins in code
// around the real components (gloves instantiated from the FBX, so the empties are the art's). Expected values are the
// contract's numbers written out here.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class Slice3BodyTests
{
    const float Dt = 1f / 72f;
    const string HandsFolder = "Assets/Models/Hands/";
    // Contract and decision A numbers.
    // MaxStretch 1.15 since the headset verdict of 2026-12-16 (was 1.10).
    const float Upper = 0.30f, Fore = 0.192f, Reach = Upper + Fore, MaxStretch = 1.15f;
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
            var meshFilter = model.GetComponentInChildren<MeshFilter>(true);
            var mesh = meshFilter?.sharedMesh;
            Assert.IsNotNull(mesh, $"{name}: a mesh");
            // The open hand (2026-12-24): a blend shape on the same mesh (GloveCuff's skinned copy draws it).
            Assert.GreaterOrEqual(mesh.GetBlendShapeIndex(GloveCuff.OpenShape), 0, $"{name}: the open hand's blend shape");
            // Imported in the hand frame itself: no root turn, the fingers along +z, the thumb on -x (right) / +x (left).
            Assert.Less(Quaternion.Angle(model.localRotation, Quaternion.identity), 0.5f, $"{name}: no root rotation on import");
            Assert.AreEqual(Vector3.one, model.localScale, $"{name}: unit scale");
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

        var torso = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Boots/Torso_v5.fbx");
        Assert.IsNotNull(torso, "Torso_v5.fbx");
        foreach (var (name, side) in new[] { ("ShoulderL", -1f), ("ShoulderR", 1f) })
        {
            var shoulder = FindDeep(torso.transform, name);
            Assert.IsNotNull(shoulder, name);
            var expected = new Vector3(side * FeetStandIn.ShoulderMesh.x, FeetStandIn.ShoulderMesh.y, FeetStandIn.ShoulderMesh.z);
            Assert.Less(Vector3.Distance(torso.transform.InverseTransformPoint(shoulder.position), expected), 1e-3f, $"{name} in mesh space");
        }
        // The sleeves: unit length along +y. Since the v8 kit (2026-12-17) one slot, the gloves' palette, for the whole
        // upper body: the hem's inside closes in jacket cloth (v7's second slot, a dark lining, read as a hollow tube).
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
        foreach (var path in new[] { "Assets/Models/Boots/UpperArm.fbx", "Assets/Models/Boots/Forearm.fbx", "Assets/Models/Boots/Torso_v5.fbx" })
        {
            var mesh = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().First();
            Assert.AreEqual(1, mesh.subMeshCount, $"{path}: one material slot (the kit's palette)");
            Assert.IsTrue(mesh.uv != null && mesh.uv.Length == mesh.vertexCount, $"{path}: palette UVs");
        }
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
            // The shoulder end moves only for a hand past the reach (ArmRig.SolveHand; it also gave way for the wrist's limits
            // from 2026-12-16 to 2026-12-19).
            Assert.Less(Vector3.Distance(upper.position, feet.ShoulderPoint(right)), 0.01f, $"{side}: the upper arm starts at the shoulder");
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

    // Changed with the headset verdict of 2026-12-16 (the sleeve's hem hung open away from the glove): 105 % and 115 % of
    // the reach now still meet the glove (shoulder slide, hem slide along the cuff, up to 15 % stretch); the sleeve ends
    // short only beyond ArmRig.ReachLimit.
    [Test]
    public void Arms_At115PercentOfReach_StillMeetTheGlove_BeyondTheReachLimitEndShort_NoSegmentStretchedOver15Percent()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        PoseHead(head, new Vector3(0f, 1.575f, -0.6f), Quaternion.identity);
        feet.Follow(Dt);
        float limit = ArmRig.ReachLimit(settings);
        foreach (float distance in new[] { 1.05f * Reach, 1.15f * Reach, limit - 0.01f, limit + 0.05f })
        {
            Vector3 s = feet.ShoulderPoint(true);
            Vector3 goal = s + new Vector3(0.3f, -0.4f, 0.8f).normalized * distance;
            PutSleeveEnd(hands, rightAnchor, true, goal);
            feet.Follow(Dt);
            var upper = arms.UpperArm(true);
            var fore = arms.Forearm(true);
            Assert.LessOrEqual(upper.localScale.y / Upper, MaxStretch + 1e-3f, $"{distance:0.000} m: the upper arm stretched no more than 15 %");
            Assert.LessOrEqual(fore.localScale.y / Fore, MaxStretch + 1e-3f, $"{distance:0.000} m: the forearm stretched no more than 15 %");
            float gap = CuffGap(hands, true, SegmentEnd(fore));
            if (distance < limit) Assert.Less(gap, 0.002f, $"{distance:0.000} m (limit {limit:0.000}): the sleeve meets the glove's cuff, {gap * 100f:0.0} cm off");
            else
            {
                Assert.Greater(Vector3.Distance(SegmentEnd(fore), goal), 0.02f, "beyond the reach limit: the sleeve ends short of the glove");
                Assert.Less(Vector3.Angle(SegmentEnd(fore) - arms.Root(true), goal - arms.Root(true)), 0.5f, "straight towards the glove");
            }
        }
    }

    /// <summary>
    /// How far the sleeve's end is from the glove's cuff: the stretch of the glove's axis from its SleeveEnd back by the
    /// cuff slide (the hem may sit anywhere on it and still cover the cuff).
    /// </summary>
    float CuffGap(ControllerHands hands, bool right, Vector3 hem)
    {
        Assert.IsTrue(hands.TryGetSleeveEnd(right, out Vector3 end, out Quaternion glove), "test: the glove shows");
        Vector3 back = end - glove * Vector3.forward * settings.armCuffSlide;
        Vector3 ab = end - back;
        float t = Mathf.Clamp01(Vector3.Dot(hem - back, ab) / Mathf.Max(1e-10f, ab.sqrMagnitude));
        return Vector3.Distance(hem, back + ab * t);
    }

    // ---- Headset verdict 2026-12-16: the arm follows the hand (wrist within its limits) ----
    // Since 2026-12-19 ("the arms fold strangely") the elbow comes from where the hand is (ArmRig.SwivelAngle) and turns
    // only to bring a wrist past its limits back, at most 90 degrees from there: the limits are a soft goal. A hand turned
    // far in (the watch glance) keeps up to SoftWristOver past the side limit rather than swinging the elbow up and out.
    const float SoftWristOver = 12f;


    [TestCase("held low", 0.20f, -0.50f, 0.32f, 25f, -10f, 20f)]
    [TestCase("palm down", 0.20f, -0.45f, 0.35f, 15f, -5f, 90f)]
    [TestCase("palm up", 0.18f, -0.45f, 0.35f, 15f, -5f, -80f)]
    [TestCase("fingers in", 0.15f, -0.40f, 0.35f, 10f, -60f, 10f)]
    [TestCase("fingers down", 0.24f, -0.60f, 0.20f, 70f, 0f, 0f)]
    [TestCase("watch glance", 0.08f, -0.32f, 0.32f, 10f, -80f, 80f)]
    [TestCase("reach to the side", 0.62f, -0.30f, 0.15f, 10f, 70f, 10f)]
    [TestCase("near the chest", 0.12f, -0.42f, 0.18f, 0f, -40f, 30f)]
    [TestCase("reaching far", 0.25f, -0.25f, 0.55f, 10f, -5f, 10f)]
    public void Arms_FollowTheHand_TheWristStaysWithin60And25Degrees_TheSleeveMeetsTheGlove(string pose, float x, float y, float z,
        float pitch, float yaw, float roll)
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.Euler(35f, 0f, 0f));
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        foreach (bool right in new[] { false, true })
        {
            float side = right ? 1f : -1f;
            Transform anchor = right ? rightAnchor : leftAnchor;
            Quaternion rotation = Quaternion.Euler(pitch, yaw * side, roll * side);
            Vector3 offset = new Vector3(hands.WristOffset.x * side, hands.WristOffset.y, hands.WristOffset.z);
            anchor.SetPositionAndRotation(level + new Vector3(x * side, y, z) - rotation * offset, rotation);
        }
        for (int i = 0; i < 30; i++) feet.Follow(Dt);
        foreach (bool right in new[] { false, true })
        {
            string which = $"{pose}, {(right ? "right" : "left")}";
            Vector2 wrist = arms.Wrist(right);
            Assert.LessOrEqual(Mathf.Abs(wrist.x), settings.armWristFlex + 2f, $"{which}: wrist flexion {wrist.x:0} degrees");
            Assert.LessOrEqual(Mathf.Abs(wrist.y), settings.armWristSide + SoftWristOver, $"{which}: wrist side bend {wrist.y:0} degrees");
            float gap = CuffGap(hands, right, arms.End(right));
            Debug.Log($"[Slice3Body] follow the hand: {which}: wrist flex {wrist.x:0}, side {wrist.y:0}, the elbow turned {arms.Turn(right):0} degrees for the wrist");
            Assert.Less(gap, 0.002f, $"{which}: the sleeve meets the glove ({gap * 100f:0.0} cm off)");
            Assert.LessOrEqual(Vector3.Distance(arms.Root(right), feet.ShoulderPoint(right)), settings.armShoulderReach + 1e-3f,
                $"{which}: the shoulder gives way at most armShoulderReach");
        }
    }

    // ---- User feedback 2026-12-20: hands raised at the face, "the wrists look broken", "the sleeve comes out of place" ----

    /// <summary>The kink at the sleeve's hem: the forearm sleeve's axis against the glove cuff's axis (turned by SetCuff), degrees.</summary>
    static float HemKink(ControllerHands hands, ArmRig arms, bool right)
    {
        Assert.IsTrue(hands.TryGetWrist(right, out _, out Quaternion glove), "test: the glove shows");
        var fore = arms.Forearm(right);
        return Vector3.Angle(SegmentEnd(fore) - fore.position, glove * hands.CuffTurn(right) * Vector3.forward);
    }

    static void HoldBoth(ControllerHands hands, Transform leftAnchor, Transform rightAnchor, Vector3 level, Vector3 at, Vector3 euler)
    {
        foreach (bool right in new[] { false, true })
        {
            float side = right ? 1f : -1f;
            Quaternion rotation = Quaternion.Euler(euler.x, euler.y * side, euler.z * side);
            Vector3 offset = new Vector3(hands.WristOffset.x * side, hands.WristOffset.y, hands.WristOffset.z);
            (right ? rightAnchor : leftAnchor).SetPositionAndRotation(level + new Vector3(at.x * side, at.y, at.z) - rotation * offset, rotation);
        }
    }

    // Both hands raised 0.22-0.40 m in front of the eyes, fingers up (BodyProbe face strip). Before 2026-12-20 the elbow
    // stayed out at the side level with the hand (VRArmIK drops it only for a hand nearer the shoulder than 0.6 of the
    // arm; here the shoulder is 0.13 m behind the eyes), and the eye saw the forearm come in flat under an upright hand.
    // Now the elbow drops under the hand (ArmRig.FaceDrop) and the shoulder comes forward (ArmRig.FaceProtraction): the
    // forearm rises steeply, the wrist bends less, and the sleeve's hem stays in line with the glove's cuff. Two heads:
    // level, and 35 degrees down with the eyes where they were (as in the film and BodyProbe: the neck moves back and up,
    // so the shoulders sit 7 cm higher against the eyes and the hands are relatively higher).
    [TestCase("palms in", 0.10f, -0.08f, 0.28f, -80f, -10f, 0f, 27f, 55f)]
    [TestCase("palms out", 0.14f, -0.06f, 0.30f, -80f, 0f, 90f, 27f, 55f)]
    [TestCase("palms to the face", 0.10f, -0.10f, 0.28f, -80f, 0f, -90f, 27f, 55f)]
    [TestCase("the film's face pose", 0.10f, -0.08f, 0.28f, -60f, -30f, 0f, 27f, 55f)]
    [TestCase("close", 0.09f, -0.10f, 0.22f, -85f, -10f, 0f, 27f, 55f)]
    [TestCase("farther", 0.12f, -0.05f, 0.40f, -75f, -10f, 0f, 42f, 33f)]
    public void Arms_HandsRaisedAtTheFace_TheElbowsDropUnderThem_TheWristNearlyStraight_TheHemInLineWithTheCuff(string pose,
        float x, float y, float z, float pitch, float yaw, float roll, float maxBend, float minRise)
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        foreach (bool headDown in new[] { false, true })
        {
            if (headDown) head.SetPositionAndRotation(level, Quaternion.Euler(35f, 0f, 0f));
            else PoseHead(head, neck, Quaternion.identity);
            HoldBoth(hands, leftAnchor, rightAnchor, level, new Vector3(x, y, z), new Vector3(pitch, yaw, roll));
            for (int i = 0; i < 60; i++) feet.Follow(Dt);
            foreach (bool right in new[] { false, true })
            {
                string which = $"{pose}, {(headDown ? "head 35 down" : "head level")}, {(right ? "right" : "left")}";
                Assert.IsTrue(hands.TryGetWrist(right, out Vector3 wrist, out _));
                Vector3 forearm = wrist - arms.Elbow(right);
                float rise = Mathf.Asin(Mathf.Clamp(forearm.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                float outward = (arms.Elbow(right).x - wrist.x) * (right ? 1f : -1f);
                float bend = arms.Wrist(right).magnitude;
                float kink = HemKink(hands, arms, right);
                Debug.Log($"[Slice3Body] face: {which}: forearm rises {rise:0} degrees, elbow {outward * 100f:0.0} cm outside the wrist, " +
                          $"wrist bend {bend:0} degrees (flex {arms.Wrist(right).x:0}, side {arms.Wrist(right).y:0}), hem kink {kink:0.0} degrees, " +
                          $"face weight {ArmRig.FaceWeight(FaceLocal(feet, right, wrist)):0.00}, turned {arms.Turn(right):0} degrees, shoulder moved {Vector3.Distance(arms.Root(right), feet.ShoulderPoint(right)) * 100f:0.0} cm");
                Assert.Greater(rise, minRise, $"{which}: the forearm rises {rise:0} degrees (the elbow under the hand)");
                Assert.Less(outward, FaceElbowOut, $"{which}: the elbow {outward * 100f:0.0} cm outside the wrist");
                Assert.Less(bend, maxBend, $"{which}: the wrist bends {bend:0} degrees");
                Assert.Less(kink, 1f, $"{which}: the sleeve's hem meets the cuff at {kink:0.0} degrees");
                Assert.Less(CuffGap(hands, right, arms.End(right)), 0.002f, $"{which}: the hem sits on the cuff");
                Assert.LessOrEqual(Vector3.Distance(arms.Root(right), feet.ShoulderPoint(right)), settings.armShoulderReach + 1e-3f,
                    $"{which}: the shoulder moves at most armShoulderReach");
            }
        }
    }

    // Calibrated 2026-12-20 on the poses above (the log lines). Without ArmRig.FaceDrop and FaceProtraction (checked with
    // them set to 0, head level) the forearms rose 47-59 degrees, the elbows sat 10-12.6 cm outside the wrists and the
    // wrists bent 29-32 degrees.
    // "farther" (0.40 m ahead) is near the arm's reach, where the elbow has little room: it keeps a looser bound
    // (head 35 down: the forearm rises 37 degrees, the wrist bends 38; BodyProbe side bend 47-48 before 2026-12-20).
    const float FaceElbowOut = 0.09f;

    /// <summary>The wrist in the shoulder's frame as ArmRig.SolveHand reads it (x outward, y up, z forward, in arm lengths).</summary>
    static Vector3 FaceLocal(FeetStandIn feet, bool right, Vector3 wrist)
    {
        Vector3 off = wrist - feet.ShoulderPoint(right);
        var b = feet.transform;
        return new Vector3((right ? 1f : -1f) * Vector3.Dot(off, b.right), Vector3.Dot(off, b.up), Vector3.Dot(off, b.forward)) /
               (Upper + Fore + SleeveEndBack);
    }

    [Test]
    public void ArmRig_FaceWeight_IsOneAtTheFace_NoneForTheGripHangingOverheadOrBehind()
    {
        // Shoulder frame, arm lengths: (x outward, y up, z forward).
        Assert.AreEqual(1f, ArmRig.FaceWeight(new Vector3(-0.15f, 0.12f, 0.70f)), 0.02f, "a hand raised in front of the face");
        Assert.AreEqual(0f, ArmRig.FaceWeight(new Vector3(0.02f, -0.68f, 0.70f)), 1e-4f, "the controller grip, low ahead");
        Assert.AreEqual(0f, ArmRig.FaceWeight(new Vector3(0.05f, -1.0f, 0.05f)), 1e-4f, "hanging");
        Assert.AreEqual(0f, ArmRig.FaceWeight(new Vector3(-0.15f, 0.98f, 0.49f)), 1e-4f, "overhead");
        Assert.AreEqual(0f, ArmRig.FaceWeight(new Vector3(0.2f, 0.1f, -0.2f)), 1e-4f, "beside or behind the shoulder");
        Assert.AreEqual(0f, ArmRig.FaceWeight(new Vector3(0.1f, 0.1f, 1.15f)), 1e-4f, "reaching far ahead");
    }

    const int QuickFrames = 4;

    // The elbow held back by its rate limit (ArmRig.ElbowStep) must not leave the sleeve at an angle to the cuff: before
    // 2026-12-20 the forearm ran from the held elbow to the hem solved for the elbow it was catching up with.
    [Test]
    public void Arms_AHandFlippedQuickly_WhileTheElbowCatchesUp_TheHemStaysInLineWithTheCuff()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.Euler(35f, 0f, 0f));
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        var keys = new[] { (new Vector3(0.20f, -0.50f, 0.30f), new Vector3(15f, -5f, 90f)), (new Vector3(0.20f, -0.50f, 0.30f), new Vector3(15f, -5f, -80f)),
                           (new Vector3(0.15f, -0.40f, 0.35f), new Vector3(10f, -70f, 10f)), (new Vector3(0.10f, -0.08f, 0.28f), new Vector3(-60f, -30f, 0f)),
                           (new Vector3(0.20f, -0.50f, 0.30f), new Vector3(25f, -10f, 20f)) };
        HoldBoth(hands, leftAnchor, rightAnchor, level, keys[0].Item1, keys[0].Item2);
        for (int i = 0; i < 40; i++) feet.Follow(Dt);
        float worstKink = 0f, worstStep = 0f;
        string where = "";
        Vector3 last = arms.Elbow(true);
        for (int k = 0; k < keys.Length - 1; k++)
            for (int i = 1; i <= QuickFrames; i++)   // each move in 4 frames (0.06 s): faster than the elbow may follow
            {
                float u = i / (float)QuickFrames;
                Vector3 at = Vector3.Lerp(keys[k].Item1, keys[k + 1].Item1, u);
                Quaternion turn = Quaternion.Slerp(Quaternion.Euler(keys[k].Item2), Quaternion.Euler(keys[k + 1].Item2), u);
                HoldBoth(hands, leftAnchor, rightAnchor, level, at, turn.eulerAngles);
                feet.Follow(Dt);
                worstStep = Mathf.Max(worstStep, Vector3.Distance(arms.Elbow(true), last));
                last = arms.Elbow(true);
                foreach (bool right in new[] { false, true })
                {
                    float kink = HemKink(hands, arms, right);
                    if (kink > worstKink) { worstKink = kink; where = $"move {k} frame {i} {(right ? "right" : "left")}"; }
                }
            }
        Debug.Log($"[Slice3Body] quick flips: hem kink at most {worstKink:0.00} degrees ({where}), elbow step at most {worstStep * 100f:0.0} cm");
        Assert.Less(worstKink, 1f, $"the sleeve's hem meets the cuff in line ({worstKink:0.0} degrees at {where})");
    }

    // Harness frames 2026-12-17: with the hand up and to the left a thin dark blade crossed the view; it was the upper arm
    // passing 4.5 cm from the eye, cut open by the headset's near plane (CenterEyeAnchor, 0.10 m). No sleeve vertex may
    // come within 0.12 m of the eye, and no torso vertex within the near plane, for hands above the head and far out.
    [TestCase("up ahead", 0.10f, 0.30f, 0.45f, -30f, 0f, 0f)]
    [TestCase("up and across (harness swing)", -0.20f, 0.35f, 0.45f, -30f, -20f, 0f)]
    [TestCase("overhead", 0.10f, 0.45f, 0.15f, -80f, 0f, 0f)]
    [TestCase("overhead, behind", 0.15f, 0.40f, -0.05f, -90f, 0f, 0f)]
    [TestCase("across the face", -0.15f, 0.05f, 0.25f, 0f, -60f, 0f)]
    [TestCase("far to the side", 0.65f, -0.10f, 0.05f, 0f, 80f, 0f)]
    [TestCase("far to the side, high", 0.55f, 0.20f, 0.00f, -30f, 80f, 0f)]
    [TestCase("far to the side, behind", 0.50f, -0.20f, -0.25f, 0f, 110f, 0f)]
    public void Arms_HandAboveTheHeadOrFarOut_NoBodyInsideEitherEyesNearPlane_SleeveOnTheGloveWithinReach(string pose, float x,
        float y, float z, float pitch, float yaw, float roll)
    {
        const float EyeNear = RigPlacement.EyeNearClip;
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var upperMesh = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Boots/UpperArm.fbx").OfType<Mesh>().First();
        var foreMesh = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Boots/Forearm.fbx").OfType<Mesh>().First();
        var torsoMesh = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Boots/Torso_v5.fbx").OfType<Mesh>().First();
        Debug.Log($"[Slice3Body] sleeve radius: upper arm {upperMesh.vertices.Max(v => new Vector2(v.x, v.z).magnitude):0.000} m, forearm {foreMesh.vertices.Max(v => new Vector2(v.x, v.z).magnitude):0.000} m");
        foreach (var (name, mesh) in new[] { ("UpperArmLeft", upperMesh), ("ForearmLeft", foreMesh), ("UpperArmRight", upperMesh), ("ForearmRight", foreMesh) })
            feet.transform.Find(name).GetComponent<MeshFilter>().sharedMesh = mesh;
        var torso = feet.transform.Find("Torso");
        torso.gameObject.AddComponent<MeshFilter>().sharedMesh = torsoMesh;
        torso.gameObject.AddComponent<MeshRenderer>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        var failures = new List<string>();
        foreach (float headPitch in new[] { 0f, -25f })
        {
            PoseHead(head, neck, Quaternion.Euler(headPitch, 0f, 0f));
            Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
            foreach (bool right in new[] { false, true })
            {
                float side = right ? 1f : -1f;
                Transform anchor = right ? rightAnchor : leftAnchor;
                Quaternion rotation = Quaternion.Euler(pitch, yaw * side, roll * side);
                Vector3 offset = new Vector3(hands.WristOffset.x * side, hands.WristOffset.y, hands.WristOffset.z);
                anchor.SetPositionAndRotation(level + new Vector3(x * side, y, z) - rotation * offset, rotation);
            }
            for (int i = 0; i < 60; i++) feet.Follow(Dt);
            Vector3 eye = head.position;
            float Nearest(Transform part)
            {
                var m = part.localToWorldMatrix;
                return part.GetComponent<MeshFilter>().sharedMesh.vertices.Min(v => Vector3.Distance(m.MultiplyPoint3x4(v), eye));
            }
            var report = new List<string>();
            foreach (var name in new[] { "UpperArmLeft", "ForearmLeft", "UpperArmRight", "ForearmRight" })
            {
                var part = feet.transform.Find(name);
                Assert.IsTrue(part.gameObject.activeSelf, $"{pose}: {name} shows");
                float nearest = Nearest(part);
                report.Add($"{name} {nearest:0.000}");
            }
            float torsoNearest = Nearest(torso);
            report.Add($"torso {torsoNearest:0.000}");
            // Each eye of the headset (ArmRig.EyeHalfSpacing either side of the centre) clips at view depth EyeNear over its
            // whole view (Quest 3 about 110 by 96 degrees each eye): no body vertex may lie in front of an eye nearer than
            // that inside the near plane's rectangle (the blade in the harness frames of 2026-12-17 was such a cut).
            int InsideEyeNearPlane(Transform part, float withinDegrees)
            {
                var m = part.localToWorldMatrix;
                float halfWidth = EyeNear * Mathf.Tan(56f * Mathf.Deg2Rad), halfHeight = EyeNear * Mathf.Tan(50f * Mathf.Deg2Rad);
                int count = 0;
                foreach (float eyeSide in new[] { -ArmRig.EyeHalfSpacing, ArmRig.EyeHalfSpacing })
                {
                    Vector3 eyeAt = eye + head.right * eyeSide;
                    foreach (var v in part.GetComponent<MeshFilter>().sharedMesh.vertices)
                    {
                        Vector3 view = Quaternion.Inverse(head.rotation) * (m.MultiplyPoint3x4(v) - eyeAt);
                        if (view.z > 0f && view.z < EyeNear && Mathf.Abs(view.x) < halfWidth && Mathf.Abs(view.y) < halfHeight &&
                            Vector3.Angle(Vector3.forward, view) < withinDegrees) count++;
                    }
                }
                return count;
            }
            var arms = feet.GetComponent<ArmRig>();
            foreach (bool right in new[] { false, true })
            {
                // The hem may slide back along the glove's cuff (armCuffSlide): that is still on the glove.
                Assert.IsTrue(hands.TryGetSleeveEnd(right, out var sleeveEnd, out var gloveRotation));
                float gap = ArmRig.SegmentDistance(arms.End(right), sleeveEnd - gloveRotation * Vector3.forward * settings.armCuffSlide, sleeveEnd);
                float reach = Vector3.Distance(feet.ShoulderPoint(right), arms.Target(right)) / ArmRig.ReachLimit(settings);
                report.Add($"{(right ? "right" : "left")} sleeve end to glove {gap:0.000} m at {reach:0.00} of the reach limit");
                // Within reach the sleeve stays on the glove: the arm moves off the eyes, it does not end short.
                if (reach < 0.97f && gap > 0.005f) failures.Add($"{pose}, head pitch {headPitch}: the {(right ? "right" : "left")} sleeve ends {gap:0.000} m from the glove");
            }
            foreach (var name in new[] { "UpperArmLeft", "ForearmLeft", "UpperArmRight", "ForearmRight", "Torso" })
            {
                int inside = InsideEyeNearPlane(feet.transform.Find(name), 90f);
                if (inside > 0)
                {
                    report.Add($"{name} vertices in an eye's near plane: {inside}");
                    failures.Add($"{pose}, head pitch {headPitch}: {inside} {name} vertices inside an eye's near plane");
                }
            }
            Assert.GreaterOrEqual(torsoNearest, EyeNear, $"{pose}, head pitch {headPitch}: the torso {torsoNearest:0.000} m from the eye");
            Debug.Log($"[Slice3Body] eye clearance, {pose}, head pitch {headPitch}: " + string.Join(", ", report) +
                      $"; right shoulder {feet.ShoulderPoint(true) - eye} from the eye");
        }
        Assert.IsEmpty(failures, string.Join("; ", failures));
    }

    [Test]
    public void Arms_HandRisingUpAcrossTheFaceAndOut_TheArmNeverJumps_AndKeepsOffTheEye()
    {
        // The arm turning off the eye (ArmRig.EyeClearance) must not pop as the hand crosses into and out of it: the
        // right hand goes from held low, up across the face to the harness-swing spot (out of reach), then far right.
        var hands = MakeHands(out _, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.identity);
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        var path = new[] { (new Vector3(0.20f, -0.50f, 0.32f), new Vector3(25f, -10f, 20f)), (new Vector3(-0.15f, 0.05f, 0.25f), new Vector3(0f, -60f, 0f)),
                           (new Vector3(-0.20f, 0.35f, 0.45f), new Vector3(-30f, -20f, 0f)), (new Vector3(0.10f, 0.45f, 0.15f), new Vector3(-80f, 0f, 0f)),
                           (new Vector3(0.65f, -0.10f, 0.05f), new Vector3(0f, 80f, 0f)) };
        float worstElbow = 0f, worstEnd = 0f, nearest = float.MaxValue, nearestFore = float.MaxValue, worstFore = 0f, worstHand = 0f;
        Vector3 lastTarget = Vector3.zero;
        var legGap = new float[path.Length - 1];
        string where = "";
        Vector3 lastElbow = Vector3.zero, lastEnd = Vector3.zero;
        bool first = true;
        for (int leg = 0; leg < path.Length - 1; leg++)
            for (int i = 0; i <= 72; i++)
            {
                float k = Mathf.SmoothStep(0f, 1f, i / 72f);
                Vector3 at = Vector3.Lerp(path[leg].Item1, path[leg + 1].Item1, k);
                Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(path[leg].Item2), Quaternion.Euler(path[leg + 1].Item2), k);
                rightAnchor.SetPositionAndRotation(level + at - rotation * hands.WristOffset, rotation);
                feet.Follow(Dt);
                Vector3 elbow = arms.Elbow(true), end = arms.End(true);
                if (!first)
                {
                    if (Vector3.Distance(elbow, lastElbow) > worstElbow) { worstElbow = Vector3.Distance(elbow, lastElbow); where = $"leg {leg} step {i}"; }
                    worstEnd = Mathf.Max(worstEnd, Vector3.Distance(end, lastEnd));
                    worstHand = Mathf.Max(worstHand, Vector3.Distance(arms.Target(true), lastTarget));
                }
                lastTarget = arms.Target(true);
                worstFore = Mathf.Max(worstFore, Vector3.Distance(elbow, end) / settings.armFore);
                legGap[leg] = Mathf.Max(legGap[leg], Vector3.Distance(end, arms.Target(true)));
                first = false;
                lastElbow = elbow;
                lastEnd = end;
                foreach (float side in new[] { -ArmRig.EyeHalfSpacing, ArmRig.EyeHalfSpacing })
                {
                    nearest = Mathf.Min(nearest, ArmRig.SegmentDistance(head.position + head.right * side, arms.Root(true), elbow));
                    nearestFore = Mathf.Min(nearestFore, ArmRig.SegmentDistance(head.position + head.right * side, elbow, Vector3.Lerp(elbow, end, 0.6f)));
                }
            }
        Debug.Log($"[Slice3Body] up across the face: elbow moves at most {worstElbow * 100f:0.00} cm a frame ({where}), sleeve end " +
                  $"{worstEnd * 100f:0.00} cm, hand {worstHand * 100f:0.00} cm, forearm at most {worstFore:0.00} of its length, " +
                  $"upper arm axis at least {nearest:0.000} m from either eye, the forearm's clear part {nearestFore:0.000} m; sleeve end to glove at most per leg " +
                  string.Join(", ", legGap.Select(g => g.ToString("0.000"))));
        // The elbow moves at most 2 cm (or 1.5 times the hand's move) a frame on its own (ArmRig.ElbowStep), plus what the
        // shoulder end moves (it also moves off the eyes, ArmRig.EyeShift); before 2026-12-17 it jumped up to 8.7 cm here.
        // The sleeve's end may move more where the arm, out of reach, turns off the eyes (it is then off the glove anyway).
        Assert.Less(worstElbow, 0.035f, $"the elbow never jumps ({worstElbow * 100f:0.00} cm in one frame at {where})");
        Assert.Less(worstEnd, 0.06f, $"the sleeve's end never jumps ({worstEnd * 100f:0.00} cm in one frame)");
        Assert.LessOrEqual(worstFore, 1f + settings.armStretch + 0.03f, "the forearm sleeve is never stretched past its limit");
        Assert.GreaterOrEqual(nearest, ArmRig.EyeClearance - 0.005f, "the upper arm keeps off both eyes");
    }

    [Test]
    public void Arms_HandTurningAndSlidingNearFullReach_TheElbowNeverJumps()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        PoseHead(head, new Vector3(0f, 1.575f, -0.6f), Quaternion.Euler(35f, 0f, 0f));
        for (int i = 0; i < 30; i++) feet.Follow(Dt);
        Vector3 shoulder = feet.ShoulderPoint(true);
        Vector3 way = new Vector3(0.05f, -0.55f, 0.83f).normalized;
        Vector3 offset = hands.WristOffset;
        float worst = 0f;
        string where = "";
        Vector3 last = Vector3.zero;
        bool first = true;
        void Hold(float distance, float yaw, string what)
        {
            Quaternion rotation = Quaternion.Euler(10f, yaw, 10f);
            rightAnchor.SetPositionAndRotation(shoulder + way * distance - rotation * offset, rotation);
            feet.Follow(Dt);
            Vector3 elbow = arms.Elbow(true);
            if (!first && Vector3.Distance(elbow, last) > worst) { worst = Vector3.Distance(elbow, last); where = what; }
            first = false;
            last = elbow;
        }
        // The hand turns inwards 0 to -70 degrees over 1 s at 0.50 m, then slides out to 0.60 m over 1 s,
        // turns back at 0.60 m and slides in to 0.40 m.
        for (int i = 0; i <= 72; i++) Hold(0.50f, -70f * i / 72f, $"turn {-70f * i / 72f:0} deg");
        for (int i = 0; i <= 72; i++) Hold(Mathf.Lerp(0.50f, 0.60f, i / 72f), -70f, $"slide {Mathf.Lerp(0.50f, 0.60f, i / 72f):0.000} m");
        for (int i = 0; i <= 72; i++) Hold(0.60f, -70f + 70f * i / 72f, $"turn back at 0.60 m {-70f + 70f * i / 72f:0} deg");
        for (int i = 0; i <= 72; i++) Hold(Mathf.Lerp(0.60f, 0.40f, i / 72f), 0f, $"slide back {Mathf.Lerp(0.60f, 0.40f, i / 72f):0.000} m");
        Debug.Log($"[Slice3Body] elbow: largest move in one frame {worst * 100f:0.00} cm ({where})");
        Assert.Less(worst, 0.015f, $"the elbow jumped {worst * 100f:0.0} cm in one frame ({where})");
    }

    // ---- "An elbow can do a 360" (user, headset run 2026-12-20; that run had the solver before 06845ab) ----
    // The hands go through the moves most likely to swing the elbow round the shoulder-wrist line, at 72 Hz, both arms:
    // the hand rolled two full turns each way in place (the film's poses, a hand bent at the wrist twirled about the arm,
    // the arm straight up, forward, down and back), small circles about those lines, big circles over and under the
    // shoulder and across the front, sweeps close in at shoulder height, quick flicks, tracking lost and found. The
    // elbow's swivel about the shoulder-wrist line is read against a direction that is never along that line in the
    // motion and unwrapped frame by frame, so a full turn reads 360 degrees; frames with the elbow within 1.5 cm of the
    // line (a straight arm) are not read. Each motion runs twice: through the body (FeetStandIn.Follow, ArmRig.Pose with
    // its rate limit: what the eye sees) and through ArmRig.SolveHand alone (no rate limit), whose largest swivel jump in
    // one frame shows a flip the rate limit only stretches over many frames. Per-frame values: Logs/elbow_spin.csv (with ELBOW_SPIN_CSV=1).

    sealed class SpinMotion
    {
        public string Name;
        public int Frames;
        // The right hand at frame f: the wrist from the right shoulder (metres, the body's axes, x outward), the right
        // anchor's rotation in the body's axes, the controller tracked. The left hand mirrored.
        public System.Func<int, (Vector3 at, Quaternion rotation, bool tracked)> Sample;
        // A direction (shoulder frame) never along the shoulder-wrist line in this motion: the swivel is read from it.
        public Vector3 Reference;
        public bool RollOnly;          // the wrist stays put, only the hand turns
        // The most the swivel may swing from its start, degrees: 180 for a hand only rolling (the elbow stays on its side
        // of the arm), 320 for a bent hand twirled about the arm, which drags the elbow along its whole range and back
        // (ArmRig's ElbowLow to ElbowHigh, 300 degrees), and short of a full turn for any other motion.
        public float MostSwing = 330f;
        public bool Smooth = true;     // no hand jumps, no tracking loss
    }

    struct SpinStats
    {
        public float excursion, net, worstStep, worstJump, returnGap, worstOver, worstTurn;
        public int over15, overRule;
        public string stepAt, jumpAt;
    }

    const float SpinRollTurns = 2f, SpinRollSpeed = 240f, SpinReach = 0.42f;
    const int SpinHold = 36;

    static Quaternion MirrorX(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);
    static Vector3 MirrorX(Vector3 v) => new Vector3(-v.x, v.y, v.z);

    /// <summary>A unit direction square to `axis`: the body axis least along it, made square to it.</summary>
    static Vector3 Across(Vector3 axis)
    {
        axis.Normalize();
        Vector3 pick = Mathf.Abs(axis.x) < 0.6f ? Vector3.right : Vector3.up;
        return Vector3.ProjectOnPlane(pick, axis).normalized;
    }

    /// <summary>The roll at frame f, degrees: 0 up to +turns, back to 0, down to -turns, back to 0, at `speed` deg/s.</summary>
    static float RollAt(int f, float turns, float speed, out int frames)
    {
        int leg = Mathf.RoundToInt(turns * 360f / speed / Dt);
        frames = 4 * leg;
        if (f >= frames) return 0f;
        float u = (f % leg) / (float)leg, top = turns * 360f;
        switch (f / leg)
        {
            case 0: return top * u;
            case 1: return top * (1f - u);
            case 2: return -top * u;
            default: return -top * (1f - u);
        }
    }

    static List<SpinMotion> SpinMotions(Vector3 shoulderFromEye)
    {
        var list = new List<SpinMotion>();
        RollAt(0, SpinRollTurns, SpinRollSpeed, out int rollFrames);
        float Roll(int f) => RollAt(f, SpinRollTurns, SpinRollSpeed, out _);
        // 1. The hand rolled in place about the fingers' line at the film's hand poses (eye-relative, as BodyProbe's sweep).
        foreach (var (name, eyeAt, euler) in new[]
                 {
                     ("hanging", new Vector3(0.22f, -0.78f, 0.02f), new Vector3(80f, 0f, 10f)),
                     ("grip", new Vector3(0.20f, -0.50f, 0.30f), new Vector3(25f, -10f, 20f)),
                     ("at the face", new Vector3(0.10f, -0.08f, 0.28f), new Vector3(-60f, -30f, 0f)),
                     ("overhead", new Vector3(0.10f, 0.45f, 0.15f), new Vector3(-80f, 0f, 0f)),
                     ("behind the back", new Vector3(0.10f, -0.75f, -0.40f), new Vector3(120f, 0f, 0f)),
                     ("across the body", new Vector3(-0.10f, -0.40f, 0.30f), new Vector3(10f, -60f, 20f)),
                 })
        {
            Vector3 at = eyeAt - shoulderFromEye;
            Quaternion b = Quaternion.Euler(euler);
            list.Add(new SpinMotion { Name = "roll, " + name, Frames = rollFrames, RollOnly = true, MostSwing = 180f, Reference = Across(at),
                Sample = f => (at, b * Quaternion.AngleAxis(Roll(f), Vector3.forward), true) });
        }
        // 2. A hand bent 70 degrees at the wrist, twirled about the shoulder-wrist line (a controller swung round).
        foreach (var (name, eyeAt) in new[] { ("grip", new Vector3(0.20f, -0.50f, 0.30f)), ("at the face", new Vector3(0.10f, -0.08f, 0.28f)) })
        {
            Vector3 at = eyeAt - shoulderFromEye, d = at.normalized, p = Across(d);
            Quaternion b = Quaternion.LookRotation(Quaternion.AngleAxis(70f, p) * d, d);
            list.Add(new SpinMotion { Name = "twirl, bent wrist, " + name, Frames = rollFrames, RollOnly = true, MostSwing = 320f, Reference = p,
                Sample = f => (at, Quaternion.AngleAxis(Roll(f), d) * b, true) });
        }
        // 3. The arm along a line (SpinReach from the shoulder, the elbow bent): the hand rolled in place, then small circles
        //    (3 and 8 cm) about the line, two turns each way. "Up, a little forward" is the solver's "up" about the arm
        //    (ArmRig.SolveHand, up + 0.25 forward); "behind and low" its fixed elbow for a hand near the shoulder (NearElbow).
        foreach (var (name, line) in new[]
                 {
                     ("straight up", new Vector3(0f, 1f, 0f)), ("up, a little forward", new Vector3(0f, 1f, 0.25f)),
                     ("straight forward", new Vector3(0f, 0f, 1f)), ("straight down", new Vector3(0f, -1f, 0f)),
                     ("backward", new Vector3(0f, -0.3f, -1f)), ("behind and low", new Vector3(0.3f, -1f, -2f)),
                 })
        {
            Vector3 d = line.normalized, p = Across(d), q = Vector3.Cross(d, p);
            list.Add(new SpinMotion { Name = "roll, arm " + name, Frames = rollFrames, RollOnly = true, MostSwing = 180f, Reference = p,
                Sample = f => (d * SpinReach, Quaternion.LookRotation(d, p) * Quaternion.AngleAxis(Roll(f), Vector3.forward), true) });
            foreach (float radius in new[] { 0.03f, 0.08f })
            {
                const int Turn = 144;   // 2 s a turn
                float tilt = Mathf.Atan2(radius, SpinReach);
                list.Add(new SpinMotion { Name = $"circle {radius * 100f:0} cm, arm {name}", Frames = 4 * Turn, Reference = p,
                    Sample = f =>
                    {
                        float turn = f < 2 * Turn ? f / (float)Turn : 4f - f / (float)Turn;   // two turns, then back
                        float psi = turn * 2f * Mathf.PI;
                        Vector3 dir = Mathf.Cos(tilt) * d + Mathf.Sin(tilt) * (Mathf.Cos(psi) * p + Mathf.Sin(psi) * q);
                        return (dir * SpinReach, Quaternion.LookRotation(dir, p), true);
                    } });
            }
        }
        // 4. Over and under the shoulder: the hand swung from behind the back (30 degrees behind hanging straight down) down,
        //    forward, up and over to behind the head (20 degrees past straight up) and back, twice, 4 s a swing, in the
        //    shoulder's plane and 4 and 12 cm out of it (a full loop on through straight back is out of any arm's reach);
        //    and a circle across the front (out, up, across, down) 0.15 m ahead, two loops each way, 4 s a loop.
        const int Loop = 288;
        float LoopAngle(int f) => (f < 2 * Loop ? f / (float)Loop : 4f - f / (float)Loop) * 2f * Mathf.PI;
        foreach (float outward in new[] { 0f, 0.04f, 0.12f })
            list.Add(new SpinMotion { Name = $"over and under the shoulder, {outward * 100f:0} cm out", Frames = 2 * Loop, Reference = Vector3.right,
                Sample = f =>
                {
                    // Elevation from forward towards up: -120 (behind the back) to 110 (behind the head) and back.
                    float e = (-5f - 115f * Mathf.Cos(2f * Mathf.PI * f / Loop)) * Mathf.Deg2Rad;
                    Vector3 radial = new Vector3(0f, Mathf.Sin(e), Mathf.Cos(e));
                    return (new Vector3(outward, 0f, 0f) + radial * SpinReach, Quaternion.LookRotation(radial, Vector3.Cross(radial, Vector3.right)), true);
                } });
        // (Read from up: a direction along the loop's own middle line, forward, would read a full turn per loop for an
        // elbow that stays put below the arm, its own undefined line being inside the loop.)
        list.Add(new SpinMotion { Name = "across the front, out up across down", Frames = 4 * Loop, Reference = Vector3.up,
            Sample = f =>
            {
                float a = LoopAngle(f);
                Vector3 at = new Vector3(0.35f * Mathf.Cos(a), 0.35f * Mathf.Sin(a), 0.15f);
                return (at, Quaternion.LookRotation(at.normalized, Vector3.forward), true);
            } });
        // 5. Close in at shoulder height (where the near-shoulder elbow fades in, VRArmIK's correction): front, out, behind
        //    and back, 0.25 m from the shoulder, at four heights; two sweeps of 3 s.
        foreach (float height in new[] { 0.03f, -0.02f, -0.06f, -0.12f })
            list.Add(new SpinMotion { Name = $"close sweep front to back, {height * 100f:0} cm", Frames = 432, Reference = Vector3.up,
                Sample = f =>
                {
                    float beta = 75f * (1f - Mathf.Cos(2f * Mathf.PI * f / 216f)) * Mathf.Deg2Rad;
                    Vector3 radial = new Vector3(Mathf.Sin(beta), 0f, Mathf.Cos(beta));
                    return (radial * 0.25f + Vector3.up * height, Quaternion.LookRotation(radial, Vector3.up), true);
                } });
        // 6. Quick flicks from the grip: 0.3 m out and up with a quarter roll in 4 frames and back, three times; then the
        //    hand flicked half a turn each way in 6 frames.
        Vector3 grip = new Vector3(0.20f, -0.50f, 0.30f) - shoulderFromEye;
        Quaternion gripTurn = Quaternion.Euler(25f, -10f, 20f);
        var flicks = new List<(Vector3 at, Quaternion rotation)>();
        void Hold(Vector3 at, Quaternion r, int n) { for (int i = 0; i < n; i++) flicks.Add((at, r)); }
        void Move(Vector3 from, Quaternion fromTurn, Vector3 to, Quaternion toTurn, int n)
        {
            for (int i = 1; i <= n; i++) flicks.Add((Vector3.Lerp(from, to, i / (float)n), Quaternion.Slerp(fromTurn, toTurn, i / (float)n)));
        }
        Vector3 flung = grip + new Vector3(0.25f, 0.15f, 0.05f);
        Quaternion flungTurn = gripTurn * Quaternion.AngleAxis(90f, Vector3.forward);
        Hold(grip, gripTurn, 1);
        for (int k = 0; k < 3; k++)
        {
            Move(grip, gripTurn, flung, flungTurn, 4); Hold(flung, flungTurn, 20);
            Move(flung, flungTurn, grip, gripTurn, 4); Hold(grip, gripTurn, 20);
        }
        foreach (float half in new[] { 180f, -180f })
            for (int leg = 0; leg < 2; leg++)
            {
                for (int i = 1; i <= 6; i++)
                {
                    float u = leg == 0 ? i / 6f : 1f - i / 6f;
                    flicks.Add((grip, gripTurn * Quaternion.AngleAxis(half * u, Vector3.forward)));
                }
                Hold(grip, gripTurn * Quaternion.AngleAxis(leg == 0 ? half : 0f, Vector3.forward), 20);
            }
        list.Add(new SpinMotion { Name = "quick flicks", Frames = flicks.Count - 1, Reference = Vector3.right, Smooth = false,
            Sample = f => { var s = flicks[Mathf.Min(f, flicks.Count - 1)]; return (s.at, s.rotation, true); } });
        // 7. Tracking lost and found: the grip, lost for 0.5 s while the hand goes overhead, found there, lost again and
        //    found at the grip; then the hand popping 13 cm away and back while tracked, six times.
        Vector3 high = new Vector3(0.10f, 0.45f, 0.15f) - shoulderFromEye;
        Quaternion highTurn = Quaternion.Euler(-80f, 0f, 0f);
        list.Add(new SpinMotion { Name = "tracking lost and found", Frames = 72 + 36 + 72 + 36 + 72, Reference = Vector3.right, Smooth = false,
            Sample = f =>
            {
                if (f < 72) return (grip, gripTurn, true);
                if (f < 108) return (Vector3.Lerp(grip, high, (f - 72) / 36f), Quaternion.Slerp(gripTurn, highTurn, (f - 72) / 36f), false);
                if (f < 180) return (high, highTurn, true);
                if (f < 216) return (Vector3.Lerp(high, grip, (f - 180) / 36f), Quaternion.Slerp(highTurn, gripTurn, (f - 180) / 36f), false);
                return (grip, gripTurn, true);
            } });
        Vector3 popped = grip + new Vector3(0.10f, 0.08f, 0.02f);
        list.Add(new SpinMotion { Name = "tracking pops", Frames = 12 * 36, Reference = Vector3.right, Smooth = false,
            Sample = f => ((f / 36) % 2 == 1 ? popped : grip, gripTurn, true) });
        return list;
    }

    /// <summary>
    /// One motion through the body (`raw` false: FeetStandIn.Follow, so ArmRig.Pose with its rate limit) or through
    /// ArmRig.SolveHand alone (`raw` true, the body settled and held), both arms; appends a CSV row per arm and frame.
    /// </summary>
    SpinStats[] RunSpin(SpinMotion m, bool raw, FeetStandIn feet, ControllerHands hands, Transform leftAnchor, Transform rightAnchor,
        Transform head, StringBuilder csv)
    {
        var arms = feet.GetComponent<ArmRig>();
        var c = CultureInfo.InvariantCulture;
        bool tracked = true;
        hands.ControllerOverride = _ => tracked;
        void Place(int f)
        {
            var s = m.Sample(f);
            tracked = s.tracked;
            Quaternion body = feet.transform.rotation;
            foreach (bool right in new[] { false, true })
            {
                float side = right ? 1f : -1f;
                Quaternion rotation = body * (right ? s.rotation : MirrorX(s.rotation));
                Vector3 wrist = feet.ShoulderPoint(right) + body * (right ? s.at : MirrorX(s.at));
                Vector3 offset = new Vector3(hands.WristOffset.x * side, hands.WristOffset.y, hands.WristOffset.z);
                (right ? rightAnchor : leftAnchor).SetPositionAndRotation(wrist - rotation * offset, rotation);
            }
        }
        Place(0);
        for (int i = 0; i < 60; i++) feet.Follow(Dt);
        var stats = new SpinStats[2];
        var rollDelta = new float[2];
        var elbowState = new float[2];
        var scale = new[] { 1f, 1f };
        var was = new bool[2];
        var lastElbow = new Vector3[2];
        var lastHand = new Vector3[2];
        var lastRoot = new Vector3[2];
        var startElbow = new Vector3[2];
        var lastAngle = new float?[2];
        var turned = new float[2];
        int total = m.Frames + SpinHold;
        string level = raw ? "solve" : "pose", name = m.Name.Replace(",", ";");
        for (int f = 0; f <= total; f++)
        {
            Place(Mathf.Min(f, m.Frames));
            if (!raw) feet.Follow(Dt);
            for (int i = 0; i < 2; i++)
            {
                bool right = i == 1;
                Vector3 root = default, elbow = default, hand = default, wrist = default;
                bool shown;
                float turn = 0f;
                if (raw)
                {
                    shown = hands.TryGetWrist(right, out wrist, out Quaternion glove);
                    if (shown)
                        ArmRig.SolveHand(feet.ShoulderPoint(right), wrist, glove, feet.transform, right, settings, ref rollDelta[i], ref scale[i], Dt,
                            out root, out elbow, out _, ref elbowState[i], out turn, was[i], head.position, head.right * ArmRig.EyeHalfSpacing);
                    hand = wrist;
                }
                else
                {
                    shown = arms.Shown(right) && hands.TryGetWrist(right, out wrist, out _);
                    root = arms.Root(right);
                    elbow = arms.Elbow(right);
                    hand = wrist;
                    turn = arms.Turn(right);
                }
                if (!shown) { was[i] = false; continue; }
                Vector3 axis = (wrist - root).normalized;
                Vector3 reference = feet.transform.rotation * (right ? m.Reference : MirrorX(m.Reference));
                Vector3 across = Vector3.ProjectOnPlane(elbow - root, axis);
                float radius = across.magnitude;
                // Mirrored for the left arm, so both read the same for mirrored poses.
                float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(reference, axis), across, axis) * (right ? 1f : -1f);
                float jump = 0f;
                if (radius > 0.015f)
                {
                    if (lastAngle[i].HasValue) { jump = Mathf.DeltaAngle(lastAngle[i].Value, angle); turned[i] += jump; }
                    lastAngle[i] = angle;
                }
                float step = 0f, handStep = 0f, rootStep = 0f;
                bool exempt = !was[i];
                if (was[i])
                {
                    step = Vector3.Distance(elbow, lastElbow[i]);
                    handStep = Vector3.Distance(hand, lastHand[i]);
                    rootStep = Vector3.Distance(root, lastRoot[i]);
                    if (handStep >= 0.03f) exempt = true;   // a jump or a flick: ArmRig.Pose follows it at once (HandJump)
                }
                if (f == 0) startElbow[i] = elbow;
                var s = stats[i];
                s.excursion = Mathf.Max(s.excursion, Mathf.Abs(turned[i]));
                s.worstTurn = Mathf.Max(s.worstTurn, Mathf.Abs(turn));
                if (!exempt && radius > 0.03f && Mathf.Abs(jump) > Mathf.Abs(s.worstJump)) { s.worstJump = jump; s.jumpAt = $"frame {f}"; }
                if (!exempt)
                {
                    if (step > s.worstStep) { s.worstStep = step; s.stepAt = $"frame {f}"; }
                    if (step > 0.015f) s.over15++;
                    // ArmRig.Pose's rule: at most ElbowStep (2 cm) or 1.5 times the hand's move a frame, plus what the
                    // shoulder end moves (it is drawn to the hand and off the eyes), and the upper arm kept at its length.
                    float allowed = Mathf.Max(0.02f, 1.5f * handStep) + 2f * rootStep + 0.003f;
                    if (step > allowed) { s.overRule++; s.worstOver = Mathf.Max(s.worstOver, step - allowed); }
                }
                if (f == total) { s.net = turned[i]; s.returnGap = Vector3.Distance(elbow, startElbow[i]); }
                stats[i] = s;
                csv.Append(level).Append(',').Append(name).Append(',').Append(right ? "right" : "left").Append(',').Append(f).Append(',')
                   .Append(turned[i].ToString("0.0", c)).Append(',').Append((radius * 100f).ToString("0.00", c)).Append(',')
                   .Append((step * 100f).ToString("0.00", c)).Append(',').Append((handStep * 100f).ToString("0.00", c)).Append(',')
                   .Append((rootStep * 100f).ToString("0.00", c)).Append(',').Append(exempt ? 1 : 0).Append(',')
                   .Append(turn.ToString("0.0", c)).Append(',').Append(angle.ToString("0.0", c)).Append('\n');
                lastElbow[i] = elbow;
                lastHand[i] = hand;
                lastRoot[i] = root;
                was[i] = true;
            }
        }
        return stats;
    }

    [Test]
    public void Arms_TheElbowNeverSpinsRoundTheArm_UnderRollsCirclesFlicksAndTrackingLoss()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.Euler(35f, 0f, 0f));
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        HoldBoth(hands, leftAnchor, rightAnchor, level, new Vector3(0.20f, -0.50f, 0.30f), new Vector3(25f, -10f, 20f));
        for (int i = 0; i < 60; i++) feet.Follow(Dt);
        Vector3 shoulderFromEye = Quaternion.Inverse(feet.transform.rotation) * (feet.ShoulderPoint(true) - level);
        Debug.Log($"[ElbowSpin] Time.deltaTime in edit mode {Time.deltaTime:0.0000} s (ArmRig.Pose eases the hand's roll by it); " +
                  $"the right shoulder from the level eye {shoulderFromEye.x:0.000}, {shoulderFromEye.y:0.000}, {shoulderFromEye.z:0.000}");
        var csv = new StringBuilder("level,case,arm,frame,swivel_deg,radius_cm,elbow_step_cm,hand_step_cm,root_step_cm,exempt,turn_deg,angle_deg\n");
        var failures = new List<string>();
        foreach (var m in SpinMotions(shoulderFromEye))
            foreach (bool raw in new[] { false, true })
            {
                var stats = RunSpin(m, raw, feet, hands, leftAnchor, rightAnchor, head, csv);
                for (int i = 0; i < 2; i++)
                {
                    var s = stats[i];
                    string which = $"{(raw ? "solve" : "pose")} | {m.Name} | {(i == 1 ? "right" : "left")}";
                    Debug.Log($"[ElbowSpin] {which}: swivel excursion {s.excursion:0} deg, net {s.net:0} deg, largest jump {s.worstJump:0} deg ({s.jumpAt}), " +
                              $"elbow step at most {s.worstStep * 100f:0.00} cm ({s.stepAt}), frames over 1.5 cm {s.over15}, over the rate rule {s.overRule} " +
                              $"(by {s.worstOver * 100f:0.00} cm), return gap {s.returnGap * 100f:0.0} cm, wrist turn at most {s.worstTurn:0} deg");
                    // A full turn ends 360 degrees round; a hand only turning keeps the elbow on its side of the arm.
                    if (Mathf.Abs(s.net) > 60f) failures.Add($"{which}: the elbow ends {s.net:0} degrees round the arm from its start");
                    if (s.excursion > m.MostSwing) failures.Add($"{which}: the elbow swings {s.excursion:0} degrees round the arm (at most {m.MostSwing:0})");
                    if (raw)
                    {
                        if (m.Smooth && Mathf.Abs(s.worstJump) > 45f) failures.Add($"{which}: the solve flips the elbow {s.worstJump:0} degrees in one frame ({s.jumpAt})");
                    }
                    else
                    {
                        if (s.overRule > 0) failures.Add($"{which}: the elbow moves faster than ArmRig.Pose allows in {s.overRule} frames (by up to {s.worstOver * 100f:0.00} cm)");
                        if (s.returnGap > 0.02f) failures.Add($"{which}: the hand back where it started, the elbow {s.returnGap * 100f:0.0} cm from where it was");
                    }
                }
            }
        // The per-frame log is about 8 MB: written only on request (environment variable ELBOW_SPIN_CSV=1).
        if (System.Environment.GetEnvironmentVariable("ELBOW_SPIN_CSV") == "1")
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "elbow_spin.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, csv.ToString());
            Debug.Log($"[ElbowSpin] per-frame log {path}");
        }
        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    // "Up" about the arm (ArmRig.ArmUp): square to the arm and turning smoothly with it for every arm direction except
    // near its two poles (behind the head and straight back, out of reach), and the old up + 0.25 forward for an arm in
    // front from hanging to a little above horizontal or reaching out to the side, where the swivel was tuned.
    [Test]
    public void ArmRig_ArmUp_IsSquareToEveryArmAwayFromItsPoles_SmoothAndTheOldUpInFront()
    {
        Vector3 Pole(float elevation) => new Vector3(0f, Mathf.Sin(elevation * Mathf.Deg2Rad), Mathf.Cos(elevation * Mathf.Deg2Rad));
        Vector3[] poles = { Pole(ArmRig.UpPoleHigh), Pole(ArmRig.UpPoleLow) };
        Vector3 Reference(Vector3 a) => Vector3.ProjectOnPlane(ArmRig.ArmUp(a, Vector3.up, Vector3.forward), a);
        Vector3 oldUp = new Vector3(0f, 1f, 0.25f).normalized;
        float leastSquare = 1f, worstTurn = 0f, worstOld = 0f;
        string turnAt = "";
        const float Step = 2f, PoleClear = 35f;
        // Out of any arm's reach: near the poles, or pointing back from 30 degrees under the horizontal upwards.
        bool OutOfReach(Vector3 a) => poles.Min(p => Vector3.Angle(a, p)) < PoleClear || (a.z < -0.5f && a.y > -0.5f);
        for (float lat = -88f; lat <= 88f; lat += Step)
            for (float lon = -180f; lon < 180f; lon += Step)
            {
                // Latitude towards the body's side (x), longitude round the middle plane from forward towards up.
                Vector3 Dir(float la, float lo) => new Vector3(Mathf.Sin(la * Mathf.Deg2Rad),
                    Mathf.Cos(la * Mathf.Deg2Rad) * Mathf.Sin(lo * Mathf.Deg2Rad), Mathf.Cos(la * Mathf.Deg2Rad) * Mathf.Cos(lo * Mathf.Deg2Rad));
                Vector3 a = Dir(lat, lon);
                if (OutOfReach(a)) continue;
                Vector3 r = Reference(a);
                leastSquare = Mathf.Min(leastSquare, r.magnitude);
                foreach (var (dl, dn) in new[] { (Step, 0f), (0f, Step) })
                {
                    Vector3 b = Dir(lat + dl, lon + dn);
                    if (OutOfReach(b)) continue;
                    // Compared about a common axis: b's reference carried onto a's plane.
                    float turn = Vector3.Angle(r, Vector3.ProjectOnPlane(Reference(b), a));
                    if (turn > worstTurn) { worstTurn = turn; turnAt = $"latitude {lat}, longitude {lon}"; }
                }
                float elevation = lon, inPlane = Mathf.Cos(lat * Mathf.Deg2Rad);
                if ((elevation >= -64f && elevation <= 36f) || inPlane < 0.6f)
                    worstOld = Mathf.Max(worstOld, Vector3.Angle(r, Vector3.ProjectOnPlane(oldUp, a)));
            }
        Debug.Log($"[Slice3Body] arm up: square part at least {leastSquare:0.00}, largest turn between neighbours {Step} degrees apart {worstTurn:0.0} " +
                  $"degrees ({turnAt}), off the old up in front {worstOld:0.000} degrees");
        Assert.Greater(leastSquare, 0.25f, "\"up\" is never close to along an arm within reach");
        // The fastest turn is for a hand behind the head (up, back and in, 40 degrees from the high pole): 12.6 degrees
        // between neighbours 2 degrees apart (2026-12-20).
        Assert.Less(worstTurn, 15f, $"\"up\" turns smoothly with the arm ({worstTurn:0.0} degrees at {turnAt})");
        Assert.Less(worstOld, 0.01f, "the old up + 0.25 forward for an arm in front or out to the side");
        // The old one's undefined lines, an arm overhead 14 degrees in front of straight up and hanging 14 behind: defined now.
        Assert.Greater(Reference(oldUp).magnitude, 0.45f, "an arm along up + 0.25 forward");
        Assert.Greater(Reference(-oldUp).magnitude, 0.45f, "an arm along its opposite");
    }

    // BodyProbe's sweep, t 1.0-2.8 s: the hand at the grip turns palm down, then palm up, without moving (2026-12-20:
    // the elbow's path 0.047 m on the scene's body). The elbow follows the hand's roll only a little.
    [Test]
    public void Arms_PureHandRoll_GripToPalmDownToPalmUp_TheElbowPathStaysShort()
    {
        var hands = MakeHands(out var leftAnchor, out var rightAnchor);
        var feet = MakeBody(out _, out var head, hands);
        var arms = feet.GetComponent<ArmRig>();
        Vector3 neck = new Vector3(0f, 1.575f, -0.6f);
        PoseHead(head, neck, Quaternion.Euler(35f, 0f, 0f));
        Vector3 level = neck + new Vector3(0f, FeetStandIn.NeckToEyeUp, FeetStandIn.NeckToEyeForward);
        Vector3 at = new Vector3(0.20f, -0.50f, 0.30f);
        var keys = new[] { (1.0f, new Vector3(25f, -10f, 20f)), (2.0f, new Vector3(15f, -5f, 90f)), (2.8f, new Vector3(15f, -5f, -80f)) };
        HoldBoth(hands, leftAnchor, rightAnchor, level, at, keys[0].Item2);
        for (int i = 0; i < 108; i++) feet.Follow(Dt);
        var path = new float[2];
        var last = new[] { arms.Elbow(false), arms.Elbow(true) };
        for (int f = Mathf.RoundToInt(1.0f / Dt) + 1; f <= Mathf.RoundToInt(2.8f / Dt); f++)
        {
            float t = f * Dt;
            int k = t < keys[1].Item1 ? 0 : 1;
            float u = Mathf.Clamp01((t - keys[k].Item1) / (keys[k + 1].Item1 - keys[k].Item1));
            u = u * u * (3f - 2f * u);
            HoldBoth(hands, leftAnchor, rightAnchor, level, at, Quaternion.Slerp(Quaternion.Euler(keys[k].Item2), Quaternion.Euler(keys[k + 1].Item2), u).eulerAngles);
            feet.Follow(Dt);
            for (int i = 0; i < 2; i++)
            {
                path[i] += Vector3.Distance(arms.Elbow(i == 1), last[i]);
                last[i] = arms.Elbow(i == 1);
            }
        }
        Debug.Log($"[Slice3Body] pure hand roll grip, palm down, palm up: elbow path right {path[1]:0.000} m, left {path[0]:0.000} m");
        Assert.Less(Mathf.Max(path[0], path[1]), RollPathMost, $"the elbow's path while the hand only turns (right {path[1]:0.000} m, left {path[0]:0.000} m)");
    }

    // The stand-in body here (head pitched about the neck, not BodyProbe's fixed eye) gives 0.116 m both before and after
    // the elbow-spin fixes of 2026-12-20; the bound guards that, not BodyProbe's 0.047 m on the scene's body.
    const float RollPathMost = 0.125f;

    [Test]
    public void ArmRig_WristBend_IsZeroAlongTheHand_AndReadsFlexionAndSideBend()
    {
        Quaternion glove = Quaternion.Euler(20f, 30f, 10f);
        Assert.Less(ArmRig.WristBend(glove * Vector3.forward, glove).magnitude, 1e-3f, "a forearm along the hand: no bend");
        Vector2 flexed = ArmRig.WristBend(glove * Quaternion.AngleAxis(-40f, Vector3.right) * Vector3.forward, glove);
        Assert.AreEqual(40f, Mathf.Abs(flexed.x), 0.1f, "40 degrees about the glove's x: flexion");
        Assert.AreEqual(0f, flexed.y, 0.1f);
        Vector2 sideways = ArmRig.WristBend(glove * Quaternion.AngleAxis(20f, Vector3.up) * Vector3.forward, glove);
        Assert.AreEqual(20f, Mathf.Abs(sideways.y), 0.1f, "20 degrees about the glove's y: side bend");
        Assert.AreEqual(0f, sideways.x, 0.1f);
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

        // A tracked right hand wins over the controller: the arm reaches 0.078 m back from its wrist along the forearm
        // (since 2026-12-19 the arm aims at the wrist and the cuff follows the forearm).
        var wrist = new Vector3(0.18f, 1.15f, -0.3f);
        var tracked = HandFrame.From(wrist, wrist + new Vector3(-0.02f, 0.01f, 0.09f), wrist + new Vector3(0.03f, -0.01f, 0.08f), true);
        hands.TrackedOverride = right => (right, right ? tracked : default);
        feet.Follow(Dt);
        Assert.IsTrue(hands.TryGetSleeveEnd(true, out Vector3 expected), "test: the tracked hand's SleeveEnd");
        Assert.AreEqual(SleeveEndBack, Vector3.Distance(expected, tracked.Wrist), 1e-4f, "SleeveEnd is SleeveEndBack behind the wrist");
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
        // 0.06 since 2026-12-17 (was 0.05): settle steps now aim under the body point, which the hips follow to within
        // a couple of centimetres.
        Assert.Less(Flat(feet.LeftBoot.position - feet.transform.TransformPoint(new Vector3(-0.11f, 0f, 0.02f))).magnitude, 0.06f, "the boots followed");
    }

    [Test]
    public void WalkSteps_TurningInPlace_BootsPivotAlong_NeverMoreThan25DegreesBehind()
    {
        var feet = MakeBody(out _, out var head);
        Vector3 neck = new Vector3(0f, 1.575f, -1.2f);
        PoseHead(head, neck, Quaternion.identity);
        feet.Follow(Dt);
        // Changed 2026-12-17 (supervisor review of the headset verdict): the boots pivot along with a turning body and never
        // lag more than about 25 degrees, so the old "no step before the body has turned 35 degrees" no longer holds; the
        // head turning 80 degrees at 72 degrees/s turns the body about 30 degrees and the boots keep up.
        int steps = 0;
        int last = -1;
        float worstLag = 0f;
        void Lag()
        {
            float boots = YawOf(feet.LeftBoot.forward + feet.RightBoot.forward);
            worstLag = Mathf.Max(worstLag, Mathf.Abs(Mathf.DeltaAngle(boots, YawOf(feet.transform.forward))));
        }
        for (float yaw = 0f; yaw <= 80f; yaw += 1f)
        {
            PoseHead(head, neck, Quaternion.Euler(0f, yaw, 0f));
            feet.Follow(Dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
            Lag();
        }
        Assert.LessOrEqual(worstLag, 25f, $"the boots keep within 25 degrees of the turning body ({worstLag:0.0})");
        // On to 130 degrees: small steps on the spot, still within 25 degrees.
        for (float yaw = 80f; yaw <= 130f; yaw += 1f)
        {
            PoseHead(head, neck, Quaternion.Euler(0f, yaw, 0f));
            feet.Follow(Dt);
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
            Lag();
        }
        Assert.LessOrEqual(worstLag, 25f, $"the boots keep within 25 degrees of the turning body ({worstLag:0.0})");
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
        // 25 degrees since the supervisor review of 2026-12-17 (was 75: the boots trailed a held stick turn by 59).
        Assert.Less(trailing, 25f, "the boots keep up with a held turn");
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

    // ---- Headset verdict 2026-12-16: the steps rocked side to side, crossed and stretched into long diagonals ----

    /// <summary>A planted boot's sideways place in the hips' frame (negative: left of the midline).</summary>
    static float SideOf(FeetStandIn feet, Transform boot) => feet.transform.InverseTransformPoint(boot.position).x;

    [TestCase(72f)]
    [TestCase(30f)]
    public void WalkBody_StraightAlongThePlankWithHeadSway_HipsSwayUnder2cm_FeetUnderTheBody_NeverCrossing(float fps)
    {
        float dt = 1f / fps;
        var feet = MakeBody(out _, out var head);
        Vector3 start = new Vector3(0f, 1.575f, 0.2f);
        Quaternion Look(float t) => Quaternion.Euler(50f, 3f * Mathf.Sin(2f * Mathf.PI * 0.9f * t + 0.6f), 2f * Mathf.Sin(2f * Mathf.PI * 0.9f * t + 1.2f));
        for (float t = 0f; t < 1.5f; t += dt) { PoseHead(head, start, Look(0f)); feet.Follow(dt); }
        float worstSway = 0f, worstReach = 0f, worstLeft = -1f, worstRight = 1f, worstOffPlank = 0f;
        var order = new List<int>();
        int last = feet.SteppingFoot;
        for (float t = 0f; t < 4f; t += dt)
        {
            // Walking 0.5 m/s with a real head's sway (3 cm sideways at the stride rate) and bob (1.5 cm), a little yaw and roll.
            Vector3 neck = start + new Vector3(0.03f * Mathf.Sin(2f * Mathf.PI * 0.9f * t), 0.015f * Mathf.Sin(2f * Mathf.PI * 1.8f * t), 0.5f * t);
            PoseHead(head, neck, Look(t));
            feet.Follow(dt);
            int stepping = feet.SteppingFoot;
            if (stepping >= 0 && stepping != last) order.Add(stepping);
            last = stepping;
            if (t > 1f) worstSway = Mathf.Max(worstSway, Mathf.Abs(feet.transform.position.x));
            foreach (var boot in new[] { feet.LeftBoot, feet.RightBoot })
            {
                worstReach = Mathf.Max(worstReach, Flat(boot.position - feet.transform.position).magnitude);
                if (boot.position.y < 0.09f) worstOffPlank = Mathf.Max(worstOffPlank, Mathf.Abs(boot.position.x) - 0.145f);
            }
            worstLeft = Mathf.Max(worstLeft, SideOf(feet, feet.LeftBoot));
            worstRight = Mathf.Min(worstRight, SideOf(feet, feet.RightBoot));
        }
        Debug.Log($"[Slice3Body] walk {fps} fps: hip sway {worstSway * 100f:0.0} cm, boot reach {worstReach:0.00} m, sides {worstLeft:0.000} / {worstRight:0.000}, steps {string.Join(",", order)}");
        Assert.Less(worstSway, 0.02f, $"the hips sway {worstSway * 100f:0.0} cm sideways while walking straight (under 2 cm)");
        Assert.Less(worstLeft, 0f, "the left boot never crosses the body's midline");
        Assert.Greater(worstRight, 0f, "the right boot never crosses the body's midline");
        // 0.33 since the supervisor review of 2026-12-17 (the first step left the other boot 0.35 m behind).
        Assert.Less(worstReach, 0.33f, $"no long diagonal: a boot {worstReach:0.00} m from the hips at most");
        Assert.LessOrEqual(worstOffPlank, 1e-3f, "planted boots stay on the plank's top (0.4 m wide)");
        Assert.GreaterOrEqual(order.Count, 5, "walking 2 m makes steps");
        for (int i = 1; i < order.Count; i++) Assert.AreNotEqual(order[i - 1], order[i], $"steps alternate ({string.Join(",", order)})");
        // Stopping: both boots side by side under the hips.
        Vector3 end = start + new Vector3(0f, 0f, 2f);
        for (float t = 0f; t < 2.5f; t += dt) { PoseHead(head, end, Look(0f)); feet.Follow(dt); }
        Debug.Log($"[Slice3Body] stopped: stepping {feet.SteppingFoot}, hips {feet.transform.position}, L {feet.LeftBoot.position}, R {feet.RightBoot.position}, body point {feet.BodyPoint}");
        Assert.AreEqual(-1, feet.SteppingFoot, "standing");
        Assert.Less(Flat(feet.transform.position - feet.BodyPoint).magnitude, 0.04f, "the hips settle centred under the body (no back lean)");
        Assert.Less(Mathf.Abs(feet.transform.InverseTransformPoint(feet.LeftBoot.position).z - feet.transform.InverseTransformPoint(feet.RightBoot.position).z), 0.08f,
            "the boots settle side by side (each within walkStepSettle, 0.04 m, of its spot)");
        foreach (var (boot, x) in new[] { (feet.LeftBoot, -0.11f), (feet.RightBoot, 0.11f) })
            Assert.Less(Flat(boot.position - feet.transform.TransformPoint(new Vector3(x, 0f, 0.02f))).magnitude, 0.05f, $"{boot.name} under the hips");
    }

    [TestCase(72f)]
    [TestCase(30f)]
    public void WalkBody_TurnInPlace_SideStep_AndAStandingSway_FeetNeverCrossTheMidline_SwayMakesNoFlailing(float fps)
    {
        float dt = 1f / fps;
        var feet = MakeBody(out _, out var head);
        Vector3 spot = new Vector3(0f, 1.575f, -1.5f);
        float worstLeft = -1f, worstRight = 1f;
        int steps = 0, last = -1;
        string phase = "stand", whereLeft = "", whereRight = "";
        float clock = 0f;
        void Frame(Vector3 neck, Quaternion look)
        {
            PoseHead(head, neck, look);
            feet.Follow(dt);
            clock += dt;
            float l = SideOf(feet, feet.LeftBoot), r = SideOf(feet, feet.RightBoot);
            if (l > worstLeft) { worstLeft = l; whereLeft = $"{phase} at {clock:0.00} s, stepping {feet.SteppingFoot}"; }
            if (r < worstRight) { worstRight = r; whereRight = $"{phase} at {clock:0.00} s, stepping {feet.SteppingFoot}"; }
            if (feet.SteppingFoot >= 0 && feet.SteppingFoot != last) steps++;
            last = feet.SteppingFoot;
        }
        for (float t = 0f; t < 1.5f; t += dt) Frame(spot, Quaternion.Euler(45f, 0f, 0f));
        // Turn 90 degrees right in place over 2 s, hold.
        phase = "turn";
        for (float t = 0f; t < 3.5f; t += dt) Frame(spot, Quaternion.Euler(45f, 90f * Mathf.SmoothStep(0f, 1f, t / 2f), 0f));
        Assert.Greater(steps, 0, "turning 90 degrees in place makes steps");
        // Side-step 0.4 m to the left (world +z for a body facing +x) at 0.3 m/s, hold.
        phase = "side-step";
        for (float t = 0f; t < 3f; t += dt) Frame(spot + Vector3.forward * Mathf.Min(0.4f, 0.3f * t), Quaternion.Euler(45f, 90f, 0f));
        Vector3 to = spot + Vector3.forward * 0.4f;
        Assert.Less(Flat((feet.LeftBoot.position + feet.RightBoot.position) * 0.5f - to).magnitude, 0.25f, "the side-step brought the boots along");
        Assert.Less(worstLeft, 0f, $"turn and side-step: the left boot stays left of the midline ({worstLeft:0.000}, {whereLeft})");
        Assert.Greater(worstRight, 0f, $"turn and side-step: the right boot stays right of the midline ({worstRight:0.000}, {whereRight})");

        // Standing and looking down, the head swaying 0.18 m to each side (as in the headset run at 140-150 s) with glances
        // of 40 degrees: the hips stay over the boots, the torso leans; no flailing.
        for (float t = 0f; t < 2f; t += dt) Frame(to, Quaternion.Euler(60f, 90f, 0f));
        phase = "sway";
        int before = steps;
        Vector3 across = Vector3.forward;
        for (float t = 0f; t < 10f; t += dt)
            Frame(to + across * 0.18f * Mathf.Sin(2f * Mathf.PI * 0.4f * t), Quaternion.Euler(60f, 90f + 40f * Mathf.Sin(2f * Mathf.PI * 0.15f * t), 0f));
        int swaySteps = steps - before;
        Debug.Log($"[Slice3Body] turn/side/sway {fps} fps: sides {worstLeft:0.000} / {worstRight:0.000}, sway steps {swaySteps}");
        Assert.LessOrEqual(swaySteps, 2, $"a head swaying 0.18 m each way for 10 s made {swaySteps} steps");
        Assert.Less(worstLeft, 0f, $"the left boot never crossed the midline ({worstLeft:0.000}, {whereLeft})");
        Assert.Greater(worstRight, 0f, $"the right boot never crossed the midline ({worstRight:0.000}, {whereRight})");
    }

    [TestCase(72f)]
    [TestCase(30f)]
    public void WalkBody_QuickHeadTurnThenWalkingOn_TheBodyComesRoundWithin0point8s(float fps)
    {
        float dt = 1f / fps;
        var feet = MakeBody(out _, out var head);
        Vector3 spot = new Vector3(0f, 1.575f, 0.2f);
        for (float t = 0f; t < 1.5f; t += dt) { PoseHead(head, spot, Quaternion.Euler(45f, 0f, 0f)); feet.Follow(dt); }
        // The head turns 90 degrees right in 0.3 s, then the trainee walks off that way (+x) at 0.5 m/s.
        for (float t = 0f; t < 0.3f; t += dt) { PoseHead(head, spot, Quaternion.Euler(45f, 90f * t / 0.3f, 0f)); feet.Follow(dt); }
        float caughtAt = -1f;
        for (float t = 0f; t < 2f; t += dt)
        {
            PoseHead(head, spot + Vector3.right * 0.5f * t, Quaternion.Euler(45f, 90f, 0f));
            feet.Follow(dt);
            float off = Mathf.Abs(Mathf.DeltaAngle(YawOf(feet.transform.forward), 90f));
            if (caughtAt < 0f && off < 15f) caughtAt = t;
        }
        Debug.Log($"[Slice3Body] quick turn then walk {fps} fps: body within 15 degrees after {caughtAt:0.00} s");
        Assert.GreaterOrEqual(caughtAt, 0f, "the body comes round to the way the trainee walks");
        Assert.LessOrEqual(caughtAt, 0.8f, $"within 0.8 s of walking on ({caughtAt:0.00} s)");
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
/// Torso_v5, four sleeves and the arm rig; and the new parts' renderer count, which the render budget guard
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

    static string MeshPath(Renderer r) => AssetDatabase.GetAssetPath(
        r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh);

    // The glove's renderer as the scene saves it (GloveCuff's skinned copy is made only at run time).
    static Renderer[] GloveRenderers(Transform root) =>
        root.GetComponentsInChildren<Renderer>(true).Where(r => !SiteSceneTests.IsBuiltSkinnedCopy(r)).ToArray();

    [Test]
    public void TheScenesGloves_AreTheFbxModels_WithTheGlovesPalette_TheLeftHasAWatchMount_TheWatchIsTheWornOne()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var hands = Field<ControllerHands>(director, "controllerGloves");
        Assert.IsNotNull(hands, "FilmDirector.controllerGloves");
        foreach (var (root, model) in new[] { (hands.LeftGlove, "Glove_Left"), (hands.RightGlove, "Glove_Right") })
        {
            Assert.IsNotNull(root, model);
            var renderers = GloveRenderers(root);
            Assert.AreEqual(1, renderers.Length, $"{root.name}: one renderer (the FBX glove)");
            var gloveMesh = renderers[0] is SkinnedMeshRenderer skin ? skin.sharedMesh : renderers[0].GetComponent<MeshFilter>()?.sharedMesh;
            Assert.GreaterOrEqual(gloveMesh.GetBlendShapeIndex(GloveCuff.OpenShape), 0, $"{root.name}: the open hand's blend shape");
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
    public void TheScenesControllerGloves_ReadTheHarness_AndCloseOverAboutATenthOfASecond()
    {
        // The open hand (2026-12-24): a hand holding the harness keeps its glove closed, so the gloves read the harness.
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var hands = Field<ControllerHands>(director, "controllerGloves");
        var harness = Object.FindFirstObjectByType<HarnessGrab>(FindObjectsInactive.Include);
        Assert.IsNotNull(harness, "the scene's HarnessGrab");
        Assert.AreEqual(harness, Field<HarnessGrab>(hands, "harness"), "ControllerHands.harness");
        Assert.That(hands.HandCloseTime, Is.InRange(0.08f, 0.12f), "open to closed in about 0.1 s");
    }

    [Test]
    public void TheScenesBody_HasTorsoV5_FourSleeves_AndTheArmRig_TheNewPartsCounted()
    {
        var director = Object.FindFirstObjectByType<FilmDirector>();
        var feet = Field<FeetStandIn>(director, "feet");
        Assert.IsNotNull(feet, "FilmDirector.feet");
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset"), feet.Settings,
            "the body reads the interaction model (walk-mode steps)");
        var torso = feet.transform.Find("Torso");
        Assert.IsNotNull(torso, "Torso");
        Assert.AreEqual("Assets/Models/Boots/Torso_v5.fbx", MeshPath(torso.GetComponent<MeshRenderer>()), "the jacket torso (v8 kit)");
        Assert.AreEqual("GlovesPalette", torso.GetComponent<MeshRenderer>().sharedMaterial.name, "the torso on the kit's palette");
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
            Assert.AreEqual(1, r.sharedMaterials.Length, $"{name}: one slot");
            Assert.AreEqual("GlovesPalette", r.sharedMaterials[0].name, $"{name}: the kit's palette (v8: no Jacket materials)");
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            for (int sub = 0; sub < mesh.subMeshCount; sub++) sleeveTriangles += (int)(mesh.GetIndexCount(sub) / 3);
        }
        // Point 5: what the new parts add to the render budget (SiteSceneTests.RenderCost keeps the guard).
        var hands = arms.Hands;
        var gloveParts = GloveRenderers(hands.LeftGlove).Concat(GloveRenderers(hands.RightGlove)).ToArray();
        int gloveRenderers = gloveParts.Length;
        int gloveTriangles = gloveParts.Sum(r => (r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh).triangles.Length / 3);
        var watch = Field<Wristwatch>(director, "watch");
        int watchTriangles = watch.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3);
        int torsoTriangles = torso.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
        Debug.Log($"[Slice3Body] new parts: glove renderers {gloveRenderers} ({gloveTriangles} tris), sleeves 4 ({sleeveTriangles} tris), " +
                  $"torso {torsoTriangles} tris, watch {watchTriangles} tris");
        Assert.AreEqual(2, gloveRenderers, "two glove renderers (the slice 2 primitives were eight)");
    }
}
