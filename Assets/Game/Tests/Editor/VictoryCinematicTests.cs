using System.Reflection;
using NUnit.Framework;
using UnityEngine;


public sealed class VictoryCinematicTests
{
    private static MethodInfo AccentPath => typeof(GameManager).Assembly.GetType("VictoryCinematic")
        .GetMethod("AccentPath", BindingFlags.Static | BindingFlags.NonPublic);

    [TestCase("beard", "Glint")]
    [TestCase("sun_ducker", "Blade")]
    [TestCase("turtle", "Landing")]
    [TestCase("stripes", "Nova")]
    public void RegisteredSkinHasAnImpactSound(string skin, string cue)
    {
        var path = (string)AccentPath.Invoke(null,new object[]{skin});
        Assert.That(path,Is.EqualTo("Boundary/Victory"+cue));
        Assert.That(Resources.Load<AudioClip>(path).length,Is.GreaterThan(.5f));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Sun Ducker")]
    [TestCase("unknown")]
    public void UnresolvedWinnerFallsThroughToResults(string skin)
    {
        Assert.That(AccentPath.Invoke(null, new object[] { skin }), Is.Null);
    }
}
