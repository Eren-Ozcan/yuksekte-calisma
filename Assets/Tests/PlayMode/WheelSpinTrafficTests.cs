// Turning wheels in real traffic (StreetTraffic route mode, frame by frame): the turn of each frame is the distance the
// car drove that frame divided by the rolling radius, and nothing while it stands for a person in its path.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class WheelSpinTrafficTests
{
    readonly List<Object> created = new List<Object>();

    [UnitySetUp]
    public IEnumerator SetUp() => EmptySceneFixture.Enter(nameof(WheelSpinTrafficTests));

    [UnityTest]
    public IEnumerator Wheels_TurnByTheDistanceDriven_AndStandWhileTheCarYields()
    {
        Time.captureDeltaTime = 1f / 72f;
        const float radius = 0.305f;
        var settings = ScriptableObject.CreateInstance<PrototypeSettings>();
        settings.carSpeedMin = settings.carSpeedMax = 7f;   // 23 degrees a frame: under the strobe cap
        created.Add(settings);
        var road = new GameObject("Road");
        // Far from the origin as well (it ran in a leftover Site before EmptySceneFixture; kept as a second guard).
        road.transform.position = new Vector3(5000f, 0f, 5000f);
        road.SetActive(false);
        created.Add(road);
        var car = new GameObject("Car").transform;
        car.SetParent(road.transform, false);
        var front = new GameObject("WheelsFront").transform;
        front.SetParent(car, false);
        front.localPosition = new Vector3(0f, radius, 1.3f);
        var spin = car.gameObject.AddComponent<WheelSpin>();
        spin.Configure(new[] { front }, new[] { radius }, 5);
        car.gameObject.SetActive(false);   // pooled: off until spawned
        var traffic = road.AddComponent<StreetTraffic>();
        Set(traffic, "settings", settings);
        Set(traffic, "cars", new List<Transform> { car });
        Set(traffic, "routes", new List<StreetTraffic.Route> { new StreetTraffic.Route { points = new[] { Vector3.zero, new Vector3(0f, 0f, 200f) } } });
        Set(traffic, "intervalMin", 0f);
        Set(traffic, "intervalMax", 0f);
        // A person who steps out 3 m in front of the car after 5 s and stays 3 s: the car stands at once (StreetTraffic
        // stops dead within 4 m of a person in its path), then drives on.
        var person = new GameObject("Person");
        created.Add(person);
        person.AddComponent<TrafficYield>();
        person.SetActive(false);
        road.SetActive(true);

        // The pooled car is off until StreetTraffic spawns it (within half a second).
        for (int wait = 0; wait < 72 * 2 && !car.gameObject.activeSelf; wait++) yield return null;
        Assert.IsTrue(car.gameObject.activeSelf, "the car was spawned");
        int moving = 0, standing = 0;
        float worst = 0f;
        Vector3 last = car.position;
        float lastAngle = spin.Angle(0);
        // A coroutine resumes after every Update and before LateUpdate: the angle read in a frame is the one WheelSpin set
        // in the previous frame's LateUpdate, for the travel of the previous frame. So each frame's turn is compared
        // with the travel of the frame before.
        float previousDriven = 0f;
        bool previousValid = false;
        for (int frame = 0; frame < 72 * 12 && car.gameObject.activeSelf; frame++)
        {
            if (frame == 72 * 5)
            {
                person.transform.position = car.position + car.forward * 3f;
                person.SetActive(true);
            }
            if (frame == 72 * 8) person.SetActive(false);
            yield return null;   // StreetTraffic.Update has moved the car; WheelSpin.LateUpdate follows
            float turned = Mathf.DeltaAngle(lastAngle, spin.Angle(0)) * Mathf.Deg2Rad * radius;
            if (previousValid)
            {
                worst = Mathf.Max(worst, Mathf.Abs(turned - previousDriven));
                if (previousDriven > 1e-4f) moving++;
                else
                {
                    standing++;
                    Assert.AreEqual(0f, turned, 0f, $"frame {frame - 1}: the car stood, so did its wheels");
                }
            }
            float driven = Vector3.Dot(car.position - last, car.forward);
            previousValid = (car.position - last).magnitude < WheelSpin.TeleportDistance;
            previousDriven = driven;
            last = car.position;
            lastAngle = spin.Angle(0);
        }
        Assert.Greater(moving, 72 * 8, "the car drove for eight of the nine free seconds");
        Assert.Greater(standing, 72 * 2, "and stood for the person for seconds");
        Assert.Less(worst, 1e-4f, "turn x radius = distance driven, every frame");
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        foreach (var o in created) if (o != null) Object.Destroy(o);
        created.Clear();
    }

    static void Set(object target, string field, object value)
    {
        var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"{target.GetType().Name}.{field}");
        f.SetValue(target, value);
    }
}
