// The built Site scene played eight times over in one session by the staged trainee of the headset test (DeviceAutoRun):
// every fall variant, the early fall, a restart in the middle, the trainer's escape for every wait and overlapping pauses,
// one after the other, so what one run leaves behind would show in the next. The narration is off the clock.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class DeviceAutoRunTests
{
    readonly List<string> lines = new List<string>();

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= Read;
        Time.timeScale = 1f;
        Time.captureDeltaTime = 0f;
    }

    void Read(string message, string stack, LogType type)
    {
        if (message.StartsWith("[AutoRun]") || type == LogType.Exception || type == LogType.Error) lines.Add(message);
    }

    [UnityTest, Timeout(1800000)]
    public IEnumerator EightRunsInOneSession_EveryPlanAndFall_AllReachIdle_EveryActionDoneByTheStagedTrainee()
    {
        Time.captureDeltaTime = 1f / 72f;
        Time.timeScale = 4f;
        SceneManager.LoadScene("Site");
        yield return null;
        yield return null;
        var director = Object.FindFirstObjectByType<FilmDirector>();
        Assert.IsNotNull(director, "FilmDirector in the Site scene");
        Assert.AreEqual(InteractionModel.VoiceWaits, director.Settings.interaction, "the scene plays the VoiceWaits film");
        director.UserPresent = () => true;
        director.Timeline.Narration = null;
        Application.logMessageReceived += Read;

        var driver = new GameObject("DeviceAutoRun").AddComponent<DeviceAutoRun>();
        driver.Runs = DeviceAutoRun.Cycle.Length;
        while (!driver.Done) yield return null;

        string log = string.Join("\n", lines);
        Assert.AreEqual(0, driver.Stuck, "no run got stuck:\n" + log);
        Assert.AreEqual(DeviceAutoRun.Cycle.Length, driver.Finished, "every run came back to Idle:\n" + log);
        Assert.IsFalse(log.Contains("NOT DONE"), "every action was done by the staged trainee:\n" + log);
        Assert.IsTrue(log.Contains("early fell True"), "the early-fall run fell early:\n" + log);
        Assert.IsTrue(log.Contains("planned restart True"), "the restart run was restarted:\n" + log);
        Object.Destroy(driver.gameObject);
    }
}
