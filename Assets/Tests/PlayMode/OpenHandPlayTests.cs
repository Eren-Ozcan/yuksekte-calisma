// Play mode check of the controller gloves' open hand (2026-12-24) on the real frame loop: ControllerHands eases each
// glove's "Open" blend shape in LateUpdate, open by default, closed in about 0.1 s while the grip button is squeezed or
// the hand holds the harness, open again on release. The glove is a stand-in skinned mesh with an "Open" shape; the
// grip and the harness through the test hooks (no headset).
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class OpenHandPlayTests
{
    readonly List<Object> created = new List<Object>();

    // No EmptySceneFixture (as VoiceLeadsTests): with it the run hung, alone and in the full suite (2026-12-24). The
    // objects here are self-contained, so a Site left loaded by an earlier fixture does not matter.
    [SetUp]
    public void SetUp()
    {
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var o in created) if (o != null) Object.Destroy(o);
        created.Clear();
    }

    Transform StandInGlove(string name)
    {
        var root = new GameObject(name).transform;
        created.Add(root.gameObject);
        var model = new GameObject("Model");
        model.transform.SetParent(root, false);
        var mesh = new Mesh { name = name + "Mesh" };
        mesh.vertices = new[] { Vector3.zero, new Vector3(0f, 0f, 0.1f), new Vector3(0.02f, 0f, 0.05f) };
        mesh.triangles = new[] { 0, 1, 2 };
        mesh.AddBlendShapeFrame(GloveCuff.OpenShape, 100f, new[] { Vector3.zero, new Vector3(0f, 0f, 0.07f), Vector3.zero }, null, null);
        created.Add(mesh);
        var skin = model.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = mesh;
        return root;
    }

    [UnityTest]
    public IEnumerator TheGlovesOpenByDefault_CloseWithTheGripOrTheHarness_AndOpenAgain()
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
        hands.LeftGlove = StandInGlove("LeftControllerGlove");
        hands.RightGlove = StandInGlove("RightControllerGlove");
        hands.ControllerOverride = _ => true;
        hands.TrackedOverride = _ => (false, default(HandFrame));
        float grip = 0f;
        bool holdingLeft = false;
        hands.GripOverride = right => right ? grip : 0f;
        hands.HoldingOverride = right => !right && holdingLeft;
        hands.Dressed = true;

        yield return new WaitForSeconds(0.1f);
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.RightGlove), 1e-3f, "right: open by default");
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.LeftGlove), 1e-3f, "left: open by default");

        grip = 1f;
        float start = Time.time, realStart = Time.realtimeSinceStartup;
        while (GloveCuff.OpenOf(hands.RightGlove) > 0f && Time.realtimeSinceStartup - realStart < 2f) yield return null;
        float took = Time.time - start;
        Debug.Log($"[OpenHand] the right glove closed in {took:0.000} s");
        Assert.AreEqual(0f, GloveCuff.OpenOf(hands.RightGlove), 1e-3f, "right: closed with the grip squeezed");
        Assert.Less(took, 0.3f, $"closed in {took:0.000} s");
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.LeftGlove), 1e-3f, "left: still open");

        holdingLeft = true;
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(0f, GloveCuff.OpenOf(hands.LeftGlove), 1e-3f, "left: closed while it holds the harness");

        grip = 0f;
        holdingLeft = false;
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.RightGlove), 1e-3f, "right: open again on release");
        Assert.AreEqual(1f, GloveCuff.OpenOf(hands.LeftGlove), 1e-3f, "left: open again after letting go");
    }
}
