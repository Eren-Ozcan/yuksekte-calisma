// Edit mode checks of the controller gloves' open hand (user request 2026-12-24: "the fingers open while the hand holds
// nothing"): the FBX gloves carry the blend shape "Open" (Tools/Blender/gloves_v8.py --open-key), GloveCuff's skinned copy
// keeps it and its bounds cover the open fingers, ControllerHands opens the glove by default, closes it with the grip
// button and while that hand holds the harness, and the cuff still turns onto the forearm. Gloves instantiated from the
// FBX files under stand-in roots, as Slice3BodyTests does; the grip and the harness through the test hooks.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class OpenHandTests
{
    const float Dt = 1f / 72f;
    const string HandsFolder = "Assets/Models/Hands/";

    readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
        created.Clear();
    }

    Transform GloveRoot(string name, string model)
    {
        var root = new GameObject(name).transform;
        created.Add(root.gameObject);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(HandsFolder + model + ".fbx");
        Assert.IsNotNull(asset, HandsFolder + model + ".fbx");
        var glove = (GameObject)Object.Instantiate(asset, root, false);
        glove.name = model;
        return root;
    }

    /// <summary>Controller gloves with both anchors and the FBX gloves, both controllers held, the dream on.</summary>
    ControllerHands MakeHands()
    {
        var go = new GameObject("ControllerGloves");
        created.Add(go);
        var hands = go.AddComponent<ControllerHands>();
        foreach (bool right in new[] { false, true })
        {
            var anchor = new GameObject(right ? "RightHandAnchor" : "LeftHandAnchor").transform;
            created.Add(anchor.gameObject);
            anchor.position = new Vector3(right ? 0.2f : -0.2f, 1.2f, 0.35f);
            if (right) hands.RightAnchor = anchor; else hands.LeftAnchor = anchor;
        }
        hands.LeftGlove = GloveRoot("LeftControllerGlove", "Glove_Left");
        hands.RightGlove = GloveRoot("RightControllerGlove", "Glove_Right");
        hands.ControllerOverride = _ => true;
        hands.TrackedOverride = _ => (false, default(HandFrame));
        hands.GripOverride = _ => 0f;
        hands.HoldingOverride = _ => false;
        hands.Dressed = true;
        return hands;
    }

    static Transform Glove(ControllerHands hands, bool right) => right ? hands.RightGlove : hands.LeftGlove;

    /// <summary>Builds GloveCuff on a side (as the arm does every frame, SetCuff), the cuff turned by this many degrees.</summary>
    static GloveCuff BuildCuff(ControllerHands hands, bool right, float turnDegrees = 0f)
    {
        Transform glove = Glove(hands, right);
        Vector3 forearm = glove.rotation * (Quaternion.Euler(turnDegrees, 0f, 0f) * Vector3.forward);
        hands.SetCuff(right, forearm, glove.rotation);
        var skin = glove.GetComponent<GloveCuff>();
        Assert.IsNotNull(skin, "GloveCuff on the glove root");
        return skin;
    }

    static SkinnedMeshRenderer BuiltCopy(Transform glove) =>
        glove.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(SiteSceneTests.IsBuiltSkinnedCopy);

    /// <summary>The glove's mesh as drawn now (the skinned copy baked), in the glove root's space.</summary>
    static Vector3[] Drawn(Transform glove)
    {
        var skin = BuiltCopy(glove);
        var mesh = new Mesh();
        skin.BakeMesh(mesh, true);
        var points = mesh.vertices.Select(v => glove.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
        Object.DestroyImmediate(mesh);
        return points;
    }

    static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;

    [Test]
    public void TheFbxGloves_HaveTheOpenBlendShape_OnTheirOneMesh()
    {
        foreach (var model in new[] { "Glove_Left", "Glove_Right" })
        {
            var mesh = AssetDatabase.LoadAllAssetsAtPath(HandsFolder + model + ".fbx").OfType<Mesh>().Single();
            int shape = mesh.GetBlendShapeIndex(GloveCuff.OpenShape);
            TestContext.WriteLine($"[OpenHand] {model}: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, " +
                                  $"{mesh.blendShapeCount} blend shapes, Open at {shape}");
            Assert.GreaterOrEqual(shape, 0, $"{model}: the Open blend shape (gloves_v8.py --open-key)");
            Assert.AreEqual(1, mesh.GetBlendShapeFrameCount(shape), $"{model}: one frame");
            Assert.AreEqual(3472, mesh.triangles.Length / 3, $"{model}: the v8 glove's triangles, open or closed");
        }
    }

    [Test]
    public void BothGloves_KeepTheOpenShape_AfterGloveCuffBuilds_TheirBoundsCoverTheOpenFingers()
    {
        var hands = MakeHands();
        hands.Refresh(Dt);
        foreach (bool right in new[] { false, true })
        {
            Transform glove = Glove(hands, right);
            BuildCuff(hands, right);
            var source = glove.GetComponentsInChildren<Renderer>(true).Single(r => !SiteSceneTests.IsBuiltSkinnedCopy(r));
            Assert.GreaterOrEqual(MeshOf(source).GetBlendShapeIndex(GloveCuff.OpenShape), 0, $"{glove.name}: the FBX glove has the Open shape");
            var copy = BuiltCopy(glove);
            Assert.IsFalse(source.enabled, $"{glove.name}: the source hides behind its skinned copy");
            Assert.IsTrue(copy.enabled, $"{glove.name}: the skinned copy draws");
            int shape = copy.sharedMesh.GetBlendShapeIndex(GloveCuff.OpenShape);
            Assert.GreaterOrEqual(shape, 0, $"{glove.name}: the skinned copy keeps the Open shape");
            Assert.AreEqual(2, copy.bones.Length, $"{glove.name}: hand and cuff bones");
            Assert.AreEqual(copy.sharedMesh.vertexCount, MeshOf(source).vertexCount, $"{glove.name}: same vertices");
            Assert.AreEqual(100f, copy.GetBlendShapeWeight(shape), 0.01f, $"{glove.name}: the copy open (ControllerHands' weight)");

            // The open fingers, in the root bone's space, inside the bounds the copy draws with.
            var mesh = copy.sharedMesh;
            var deltas = new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(shape, mesh.GetBlendShapeFrameCount(shape) - 1, deltas, null, null);
            Matrix4x4 toGlove = mesh.bindposes[0];
            var vertices = mesh.vertices;
            Bounds bounds = copy.localBounds;
            float furthest = float.MinValue, thumb = 0f;
            for (int v = 0; v < vertices.Length; v++)
            {
                Vector3 p = toGlove.MultiplyPoint3x4(vertices[v] + deltas[v]);
                Assert.IsTrue(bounds.Contains(p) || bounds.SqrDistance(p) < 1e-8f, $"{glove.name}: open vertex {v} at {p} outside the bounds {bounds}");
                furthest = Mathf.Max(furthest, p.z);
                thumb = right ? Mathf.Min(thumb, p.x) : Mathf.Max(thumb, p.x);
            }
            Assert.Greater(furthest, 0.17f, $"{glove.name}: the open fingers reach about 18 cm ahead of the wrist");
            Assert.Greater(Mathf.Abs(thumb), 0.075f, $"{glove.name}: the open thumb out to the side");
            Assert.Greater(bounds.max.z, 0.17f, $"{glove.name}: bounds forward");
        }
    }

    [Test]
    public void ByDefault_BothGlovesAreOpen()
    {
        var hands = MakeHands();
        hands.GripOverride = null;       // no OVRManager in edit mode: the grip reads as released
        hands.HoldingOverride = null;    // no harness wired
        for (int i = 0; i < 10; i++) hands.Refresh(Dt);
        foreach (bool right in new[] { false, true })
        {
            Assert.AreEqual(1f, hands.OpenAmount(right), 1e-4f, $"{(right ? "right" : "left")}: open");
            Assert.AreEqual(1f, GloveCuff.OpenOf(Glove(hands, right)), 1e-4f, $"{(right ? "right" : "left")}: the glove's Open weight");
        }
    }

    [Test]
    public void TheGripButton_ClosesThatGlove_OverAboutATenthOfASecond_AndHalfwayForAHalfSqueeze()
    {
        var hands = MakeHands();
        Assert.That(hands.HandCloseTime, Is.InRange(0.08f, 0.12f), "the close time");
        hands.Refresh(Dt);
        float squeezeRight = 1f;
        hands.GripOverride = right => right ? squeezeRight : 0f;
        int frames = 0;
        while (hands.OpenAmount(true) > 0f && frames < 72) { hands.Refresh(Dt); frames++; }
        float seconds = frames * Dt;
        Assert.That(seconds, Is.InRange(0.07f, 0.13f), $"closed in {seconds:0.000} s");
        Assert.AreEqual(0f, GloveCuff.OpenOf(hands.RightGlove), 1e-4f, "the right glove: the fist");
        Assert.AreEqual(1f, hands.OpenAmount(false), 1e-4f, "the left glove stays open");
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.LeftGlove), 1e-4f, "the left glove's weight");
        // Eased: after one frame it has moved only part of the way.
        squeezeRight = 0.5f;
        hands.Refresh(Dt);
        Assert.That(hands.OpenAmount(true), Is.InRange(0.05f, 0.25f), "one frame on: on its way, not jumped");
        for (int i = 0; i < 36; i++) hands.Refresh(Dt);
        Assert.AreEqual(0.5f, hands.OpenAmount(true), 1e-4f, "half squeezed: half open");
        squeezeRight = 0f;
        for (int i = 0; i < 36; i++) hands.Refresh(Dt);
        Assert.AreEqual(1f, hands.OpenAmount(true), 1e-4f, "released: open again");
    }

    [Test]
    public void HoldingTheHarness_ClosesThatSideOnly_WhateverTheGrip()
    {
        var hands = MakeHands();
        bool holdingRight = true;
        hands.HoldingOverride = right => right && holdingRight;
        for (int i = 0; i < 36; i++) hands.Refresh(Dt);
        Assert.AreEqual(0f, hands.OpenAmount(true), 1e-4f, "the right hand holds the harness: closed");
        Assert.AreEqual(1f, hands.OpenAmount(false), 1e-4f, "the left hand holds nothing: open");
        Assert.AreEqual(0f, GloveCuff.OpenOf(hands.RightGlove), 1e-4f, "the right glove's weight");
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.LeftGlove), 1e-4f, "the left glove's weight");
        holdingRight = false;
        for (int i = 0; i < 36; i++) hands.Refresh(Dt);
        Assert.AreEqual(1f, hands.OpenAmount(true), 1e-4f, "let go: open again");
        // The default path reads HarnessGrab.Held and HeldInRight: with no harness wired nothing is held.
        hands.HoldingOverride = null;
        Assert.AreEqual(1f, hands.OpenTarget(true), 1e-4f, "no harness wired: not holding");
    }

    [Test]
    public void TheOpenAndClosedHands_AreDrawnThroughTheCuffsSkin_AndTheCuffStillTurns()
    {
        var hands = MakeHands();
        hands.Refresh(Dt);
        const float turn = 30f;
        var skin = BuildCuff(hands, true, turn);
        Transform glove = hands.RightGlove;
        Assert.AreEqual(turn, Quaternion.Angle(Quaternion.identity, skin.Cuff.localRotation), 0.5f, "the cuff bone turned onto the forearm");
        var sleeveEnd = glove.GetComponentsInChildren<Transform>(true).First(t => t.name == "SleeveEnd");
        Assert.AreEqual(skin.Cuff, sleeveEnd.parent, "SleeveEnd rides on the cuff");

        hands.Refresh(Dt);
        var open = Drawn(glove);
        hands.GripOverride = right => 1f;
        for (int i = 0; i < 36; i++) hands.Refresh(Dt);
        var closed = Drawn(glove);
        float openReach = open.Max(p => p.z), closedReach = closed.Max(p => p.z);
        Assert.Greater(openReach, 0.17f, $"open: the fingers reach {openReach:0.000} m ahead");
        Assert.Less(closedReach, 0.13f, $"closed: the fist ends at {closedReach:0.000} m");

        // The cuff's end follows the turned forearm in both poses: the points behind SleeveEnd lie along the cuff's axis.
        Vector3 axis = skin.Cuff.localRotation * Vector3.forward;
        foreach (var (pose, points) in new[] { ("open", open), ("closed", closed) })
        {
            var tail = points.Where(p => Vector3.Dot(p, axis) < -ControllerHands.SleeveEndBack - 0.01f).ToArray();
            Assert.IsNotEmpty(tail, $"{pose}: the cuff's end");
            float offAxis = tail.Max(p => Vector3.Cross(p, axis).magnitude);
            Assert.Less(offAxis, 0.045f, $"{pose}: the cuff's end round the turned forearm ({offAxis:0.000} m off its axis)");
            float unturned = tail.Max(p => new Vector2(p.x, p.y).magnitude);
            Assert.Greater(unturned, offAxis + 0.01f, $"{pose}: the cuff's end has left the hand's line");
        }
    }
}
