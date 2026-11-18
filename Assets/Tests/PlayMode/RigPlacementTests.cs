// Play mode tests of RigPlacement (DESIGN 12): placement of the head on the start spot, the film-mode glides,
// and the invariants that protect comfort (no rotation, no vertical drift, speed cap, short ease).
// Uses a stand-in rig built from empty transforms, so no headset and no XR runtime are needed.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class RigPlacementTests
{
    const float Dt = 1f / 72f; // Quest 2 frame time
    GameObject root;
    Transform rig, head, startSpot;
    RigPlacement placement;
    PrototypeSettings settings;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Time.captureDeltaTime = Dt;
        settings = ScriptableObject.CreateInstance<PrototypeSettings>();

        root = new GameObject("TestRoot");
        startSpot = new GameObject("StartSpot").transform;
        startSpot.SetParent(root.transform);
        startSpot.SetPositionAndRotation(new Vector3(0f, 0f, -settings.startToEdge), Quaternion.identity);

        rig = new GameObject("Rig").transform;
        rig.SetParent(root.transform);
        rig.SetPositionAndRotation(new Vector3(5f, 0f, 3f), Quaternion.Euler(0f, 70f, 0f));
        // Head somewhere in the play space, turned 30 degrees, as a real headset would report it.
        head = new GameObject("Head").transform;
        head.SetParent(rig, false);
        head.localPosition = new Vector3(0.3f, 1.62f, -0.2f);
        head.localRotation = Quaternion.Euler(10f, 30f, 0f);

        var systems = new GameObject("Systems");
        systems.SetActive(false);
        systems.transform.SetParent(root.transform);
        placement = systems.AddComponent<RigPlacement>();
        Set("settings", settings);
        Set("rig", rig);
        Set("startSpot", startSpot);
        Set("head", head);
        systems.SetActive(true);
        yield return null; // Start runs
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        Object.Destroy(root);
        Object.Destroy(settings);
    }

    void Set(string field, Object value)
    {
        var f = typeof(RigPlacement).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, field);
        f.SetValue(placement, value);
    }

    Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    [Test]
    public void Start_PutsTheHeadOnTheStartSpot_FacingThePlank()
    {
        Assert.AreEqual(0f, Vector3.Distance(Flat(head.position), Flat(startSpot.position)), 1e-3f, "head over the start spot");
        Assert.AreEqual(0f, Vector3.Angle(Flat(head.forward), startSpot.forward), 0.1f, "head yaw along the plank");
        Assert.AreEqual(1.62f, head.position.y, 1e-3f, "real eye height kept");
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 1e-3f, "s at the start spot");
        Assert.AreEqual(0f, placement.HeadD, 1e-3f, "d at the start spot");
    }

    // Records the head along the play axis each frame of one glide.
    IEnumerator Glide(float targetS, List<Vector3> heads, List<Quaternion> rigRotations)
    {
        bool done = false;
        Assert.IsTrue(placement.StartAdvance(RigPlacement.Motion.Glide, targetS, settings.glideSpeed, () => done = true), "glide started");
        heads.Add(head.position);
        rigRotations.Add(rig.rotation);
        int guard = 0;
        while (!done && guard++ < 72 * 20)
        {
            yield return null;
            heads.Add(head.position);
            rigRotations.Add(rig.rotation);
        }
        Assert.IsTrue(done, "glide finished");
    }

    [UnityTest]
    public IEnumerator Glides_ReachTheirTargets_WithinComfortLimits()
    {
        foreach (float target in new[] { settings.glide1Target, settings.glide2Target })
        {
            var heads = new List<Vector3>();
            var rotations = new List<Quaternion>();
            float startS = placement.HeadS;
            yield return Glide(target, heads, rotations);

            Assert.AreEqual(target, placement.HeadS, 2e-3f, $"reaches s = {target}");
            Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion, "motion cleared");

            float maxSpeed = 0f, firstStep = -1f;
            for (int i = 1; i < heads.Count; i++)
            {
                Vector3 step = heads[i] - heads[i - 1];
                float speed = Vector3.Dot(step, startSpot.forward) / Dt;
                if (firstStep < 0f && speed > 0f) firstStep = speed;
                maxSpeed = Mathf.Max(maxSpeed, speed);
                Assert.GreaterOrEqual(speed, -1e-4f, $"never moves backwards (frame {i})");
                Assert.AreEqual(0f, step.y, 1e-5f, $"no vertical drift (frame {i})");
                Assert.AreEqual(0f, Vector3.Dot(step, startSpot.right), 1e-5f, $"no sideways drift (frame {i})");
                Assert.AreEqual(0f, Quaternion.Angle(rotations[0], rotations[i]), 1e-3f, $"rig never rotates (frame {i})");
            }
            Assert.LessOrEqual(maxSpeed, settings.glideSpeed * 1.01f, "speed cap");
            Assert.Greater(maxSpeed, settings.glideSpeed * 0.95f, "reaches cruise speed");
            Assert.Less(firstStep, settings.glideSpeed * 0.5f, "eases in rather than jumping to full speed");

            float distance = target - startS;
            float expected = distance / settings.glideSpeed + settings.motionEase;
            float actual = (heads.Count - 1) * Dt;
            Assert.AreEqual(expected, actual, 3f * Dt, $"duration of the glide to s = {target}");
            TestContext.WriteLine($"[Glide] s {startS:F2} -> {target:F2}: {actual:F2} s, peak {maxSpeed:F3} m/s, first frame {firstStep:F3} m/s");
        }
    }

    [UnityTest]
    public IEnumerator SecondMotion_IsRefused_WhileOneRuns()
    {
        Assert.IsTrue(placement.StartAdvance(RigPlacement.Motion.Glide, settings.glide1Target, settings.glideSpeed));
        yield return null;
        Assert.IsFalse(placement.StartAdvance(RigPlacement.Motion.Glide, settings.glide2Target, settings.glideSpeed));
        Assert.AreEqual(RigPlacement.Motion.Glide, placement.CurrentMotion);
    }

    [UnityTest]
    public IEnumerator Glide_ToWhereTheHeadAlreadyIs_IsRefused()
    {
        Assert.IsFalse(placement.StartAdvance(RigPlacement.Motion.Glide, placement.HeadS, settings.glideSpeed));
        yield return null;
        Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion);
    }

    [UnityTest]
    public IEnumerator ResetAll_MidGlide_ReturnsToTheStartSpot_AndStops()
    {
        placement.StartAdvance(RigPlacement.Motion.Glide, settings.glide2Target, settings.glideSpeed);
        for (int i = 0; i < 72; i++) yield return null;
        Assert.Greater(placement.HeadS, -settings.startToEdge + 0.1f, "moved before the reset");

        placement.ResetAll();
        Assert.AreEqual(RigPlacement.Motion.None, placement.CurrentMotion);
        Assert.AreEqual(0f, placement.Advance, 1e-6f);
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 1e-3f, "back at the start spot");

        for (int i = 0; i < 36; i++) yield return null;
        Assert.AreEqual(-settings.startToEdge, placement.HeadS, 1e-3f, "the stopped glide does not continue");
    }

    [UnityTest]
    public IEnumerator SetLift_RaisesTheHead_WithoutMovingItAlongThePlank()
    {
        float y = head.position.y, s = placement.HeadS;
        placement.SetLift(0.3f);
        yield return null;
        Assert.AreEqual(y + 0.3f, head.position.y, 1e-4f);
        Assert.AreEqual(s, placement.HeadS, 1e-4f);
    }
}
