// Play mode fixtures that load Site.unity leave it loaded for the fixtures after them (the runner does not unload a
// scene a test loaded). StreetTraffic and TrafficYield keep static registries of every enabled instance, and their gap
// and yield rules ignore height, so a test road built near the origin shared its lane with the Site's street traffic
// 9 m below it and its people: StreetTrafficTests failed now and then with only one car on its route (2026-12-22:
// logged inside the leftover Site, 10 StreetTraffic and 4 TrafficYield live). Fixtures that build their own world
// start from an empty scene with this.
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

public static class EmptySceneFixture
{
    /// <summary>Makes a new empty scene active and unloads every other loaded scene; yield it from a UnitySetUp.</summary>
    public static IEnumerator Enter(string name)
    {
        var empty = SceneManager.CreateScene($"{name}_{System.DateTime.Now.Ticks}");
        SceneManager.SetActiveScene(empty);
        var others = new List<Scene>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene != empty && scene.isLoaded) others.Add(scene);
        }
        foreach (var scene in others) yield return SceneManager.UnloadSceneAsync(scene);
        yield return null;
    }
}
