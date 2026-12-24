// Edit mode checks of the trainee awake in the bedroom (user feedback 2026-12-24: he woke in his work clothes, without
// hands and arms): bare hands and pyjama sleeves on a held controller, no gloves, no boots, the legs along the bed under
// the duvet, and everything back in the work clothes for the next run. In the built site scene; nothing is saved.
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class WakeOutfitTests
{
    FeetStandIn feet;
    ControllerHands hands;
    ArmRig arms;
    Transform head, rig, bedSpot;

    [SetUp]
    public void OpenSite()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Site.unity", OpenSceneMode.Single);
        feet = Object.FindFirstObjectByType<FeetStandIn>(FindObjectsInactive.Include);
        hands = Object.FindFirstObjectByType<ControllerHands>(FindObjectsInactive.Include);
        arms = feet.GetComponent<ArmRig>();
        var so = new SerializedObject(feet);
        head = (Transform)so.FindProperty("head").objectReferenceValue;
        rig = (Transform)so.FindProperty("rig").objectReferenceValue;
        bedSpot = GameObject.Find("BedSpot").transform;
        hands.ControllerOverride = _ => true;
        hands.TrackedOverride = _ => (false, default(HandFrame));
        hands.GripOverride = _ => 0f;
    }

    [TearDown]
    public void CloseSite() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

    /// <summary>The bedroom placement for a trainee with this eye height: the head 0.75 m over the mattress.</summary>
    void SitUp(float eyeHeight)
    {
        Vector3 eye = bedSpot.position + Vector3.up * 0.75f;
        rig.SetPositionAndRotation(eye + Vector3.down * eyeHeight, bedSpot.rotation);
        head.SetPositionAndRotation(eye, Quaternion.Euler(40f, 0f, 0f));
        foreach (bool right in new[] { false, true })
            (right ? hands.RightAnchor : hands.LeftAnchor).SetPositionAndRotation(
                eye + new Vector3(right ? 0.2f : -0.2f, -0.4f, 0.36f), Quaternion.Euler(15f, 0f, 0f));
        feet.SitInBed(bedSpot);
        hands.Bare = true;
        hands.Refresh();
        for (int i = 0; i < 30; i++) feet.Follow(1f / 72f);
    }

    static bool Drawn(Transform t) =>
        t.gameObject.activeInHierarchy && t.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff);

    static Material Worn(Transform t) => t.GetComponentsInChildren<Renderer>(true)[0].sharedMaterial;

    [Test]
    public void Awake_BareHandsAndPyjamaSleevesShow_AndNoGloves()
    {
        SitUp(1.65f);
        foreach (bool right in new[] { false, true })
        {
            string side = right ? "right" : "left";
            Assert.IsTrue(Drawn(right ? hands.RightBare : hands.LeftBare), side + " bare hand");
            Assert.IsFalse((right ? hands.RightGlove : hands.LeftGlove).gameObject.activeSelf, side + " glove");
            Assert.AreEqual("HandSkin", Worn(right ? hands.RightBare : hands.LeftBare).name);
            Assert.IsTrue(arms.Shown(right), side + " arm");
            Assert.IsTrue(Drawn(arms.Forearm(right)) && Drawn(arms.UpperArm(right)), side + " sleeve");
            Assert.AreEqual("PyjamasPalette", Worn(arms.Forearm(right)).name);
            Assert.AreEqual("PyjamasPalette", Worn(arms.UpperArm(right)).name);
            Assert.AreEqual(1f, GloveCuff.OpenOf(right ? hands.RightBare : hands.LeftBare), 1e-4f, side + " hand open");
        }
        Assert.AreEqual("PyjamasPalette", Worn(feet.transform.Find("Torso")).name);
        foreach (var part in new[] { "BootLeft", "BootRight", "Hips" })
            Assert.IsFalse(Drawn(feet.transform.Find(part)), part);
    }

    [TestCase(1.5f)]
    [TestCase(1.65f)]
    [TestCase(1.85f)]
    public void Awake_TheLegsLieAlongTheBedUnderTheDuvet(float eyeHeight)
    {
        SitUp(eyeHeight);
        const float duvetTop = 0.07f;   // over the mattress, at the trainee's side (Bed_Double_Partner)
        for (int foot = 0; foot < 2; foot++)
        {
            var skin = feet.Knee(foot).Renderer;
            Assert.IsTrue(skin.enabled);
            Assert.AreEqual("PyjamaTrousers", skin.sharedMaterial.name);
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            var points = mesh.vertices.Select(v => bedSpot.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
            Object.DestroyImmediate(mesh);
            Assert.Less(points.Max(p => p.y), duvetTop, "stays under the duvet");
            Assert.Greater(points.Max(p => p.y), 0.02f, "shows on the mattress in front of the lap");
            Assert.Greater(points.Max(p => p.z), 0.5f, "towards the foot of the bed");
        }
    }

    [Test]
    public void TheNextRun_IsBackInTheWorkClothes()
    {
        var jacket = Worn(feet.transform.Find("Torso"));
        var trousers = Worn(feet.transform.Find("LegLeft"));
        SitUp(1.65f);
        feet.SitInBed(null);
        hands.Dressed = true;
        hands.Refresh();
        feet.Follow(1f / 72f);
        Assert.AreSame(jacket, Worn(feet.transform.Find("Torso")));
        Assert.AreSame(jacket, Worn(arms.Forearm(true)));
        Assert.AreSame(trousers, Worn(feet.transform.Find("LegLeft")));
        Assert.AreSame(trousers, feet.Knee(0).Renderer.sharedMaterial);
        Assert.IsTrue(Drawn(hands.RightGlove) && Drawn(feet.transform.Find("BootLeft")) && Drawn(feet.transform.Find("Hips")));
        Assert.IsFalse(hands.RightBare.gameObject.activeSelf);
    }

    [Test]
    public void TheStreetHasNoOldVans()
    {
        // The old palette vans looked broken beside the other cars (user feedback 2026-12-24).
        var names = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(f => f.sharedMesh != null).Select(f => AssetDatabase.GetAssetPath(f.sharedMesh));
        Assert.IsEmpty(names.Where(p => p.Contains("/Vehicles/") && p.Contains("Van_")).Distinct());
    }
}
