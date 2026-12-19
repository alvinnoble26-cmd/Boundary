#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

public sealed class DomainOverthrowRuleTests
{
    [Test]
    public void ContestFreezesCaptureAndASecondFighterMustNeutralizeBeforeOwning()
    {
        var pillar = new ResonancePillarState();
        for (int i = 0; i < 20; i++) pillar.Step(true, false);
        Assert.AreEqual(1, pillar.owner);
        pillar.Step(true, true);
        Assert.IsTrue(pillar.contested);
        Assert.AreEqual(20, pillar.progress);
        for (int i = 0; i < 20; i++) pillar.Step(false, true);
        Assert.AreEqual(0, pillar.owner);
        for (int i = 0; i < 20; i++) pillar.Step(false, true);
        Assert.AreEqual(-1, pillar.owner);
        pillar.Step(false, false);
        Assert.AreEqual(-1, pillar.owner);
    }

    [TestCase(995, 5, 0, false, 1)]
    [TestCase(5, 0, 5, false, -1)]
    [TestCase(500, 500, 500, false, 2)]
    [TestCase(990, 10, 0, true, 2)]
    [TestCase(999, 1, 2, false, 0)]
    [TestCase(1, 2, 1, true, 0)]
    public void ResolveGrossClaimsBeforeClamping(int meter, int cyan, int orange, bool overlap, int expected)
    {
        Assert.AreEqual(expected, DomainOverthrowRules.Resolve(ref meter, cyan, orange, overlap));
    }

    [Test]
    public void BridgeCaptureIsEquidistantFromBothStartingFighters()
    {
        var site=DomainOverthrowRules.LocalPillar(1);
        Assert.AreEqual(Vector3.Distance(site,ColiseumMap.Spawn(true)),Vector3.Distance(site,ColiseumMap.Spawn(false)),0.12f);
    }

    [Test]
    public void CooldownRatesComposeAndVerticalFloorsDoNotContest()
    {
        Assert.AreEqual(2.5f, DomainOverthrowRules.RecoveryRate(true,true));
        Assert.AreEqual(1f, DomainOverthrowRules.RecoveryRate(false,false));
        Assert.IsFalse(DomainOverthrowRules.Inside(Vector3.up * 6f, Vector3.zero));
    }
}
#endif
