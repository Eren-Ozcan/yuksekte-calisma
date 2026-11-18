// Guards on the tunable numbers in Assets/Settings/PrototypeSettings.asset against the limits in DESIGN 5 and 12.
using NUnit.Framework;
using UnityEditor;

public class PrototypeSettingsTests
{
    PrototypeSettings s;

    [OneTimeSetUp]
    public void Load()
    {
        s = AssetDatabase.LoadAssetAtPath<PrototypeSettings>("Assets/Settings/PrototypeSettings.asset");
        Assert.IsNotNull(s);
    }

    [Test]
    public void Glides_EndOnThePlank_InOrder()
    {
        Assert.Greater(s.glide1Target, 0f, "first glide ends past the edge");
        Assert.Greater(s.glide2Target, s.glide1Target, "second glide goes further");
        Assert.Less(s.glide2Target, s.gapWidth, "second glide stays over the gap");
    }

    [Test]
    public void Motion_StaysGentle()
    {
        Assert.LessOrEqual(s.motionEase, 0.2f, "DESIGN 12.4: ease no longer than 0.2 s");
        Assert.LessOrEqual(s.glideSpeed, s.forcedAdvanceMaxSpeed, "glide no faster than the forced-advance cap");
        Assert.Greater(s.glideSpeed, 0f);
    }

    [Test]
    public void Plank_IsLongerThanTheGap()
    {
        Assert.Greater(s.plankLength, s.gapWidth + 0.4f, "at least 20 cm bearing at each end");
    }

    [Test]
    public void Vignette_ClosesWhileMoving_AndIsOpenOtherwise()
    {
        Assert.Less(s.vignetteFovMoving, s.vignetteFovIdle);
        Assert.Greater(s.vignetteFovMoving, 30f, "not a tunnel");
    }

    [Test]
    public void Traffic_RangesAreValid()
    {
        Assert.LessOrEqual(s.carIntervalMin, s.carIntervalMax);
        Assert.LessOrEqual(s.carSpeedMin, s.carSpeedMax);
    }
}
