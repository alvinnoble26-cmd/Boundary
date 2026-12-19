using NUnit.Framework;
using UnityEngine;

public sealed class BoundaryPlayerStateTests
{
    [TestCase(true, false, true, TestName = "CPU player receives impulse locally")]
    [TestCase(false, true, true, TestName = "Listen host owner receives impulse locally")]
    [TestCase(false, false, false, TestName = "Remote owner receives impulse through target RPC")]
    public void SelectsImpulseDeliveryPath(bool isCpu, bool isOwner, bool expectedLocal)
    {
        Assert.AreEqual(expectedLocal,
            BoundaryPlayerState.ShouldApplyImpulseLocally(isCpu, isOwner));
    }

    [Test]
    public void SoulBarsAbsorbOverkillAndResetAtExactBoundaries()
    {
        float health = SoulStockRules.MaxHealth;
        Assert.That(health, Is.EqualTo(135f));
        Assert.That(SoulStockRules.Bars(health), Is.EqualTo(3));
        health = SoulStockRules.ApplyHit(health, 44.5f);
        Assert.That(SoulStockRules.CurrentBar(health), Is.EqualTo(0.5f));
        health = SoulStockRules.ApplyHit(health, 200f);
        Assert.That(health, Is.EqualTo(90f));
        Assert.That(SoulStockRules.CurrentBar(health), Is.EqualTo(45f));
        health = SoulStockRules.ApplyHit(health, 45f);
        Assert.That(SoulStockRules.Bars(health), Is.EqualTo(1));
        health = SoulStockRules.ApplyHit(health, 500f);
        Assert.That(health, Is.Zero);
        Assert.That(SoulStockRules.CurrentBar(health), Is.Zero);
        Assert.That(SoulStockRules.ApplyHit(health, -100f), Is.Zero);
    }

    [TestCase(3, BoundaryPhase.Waiting, 0, false)]
    [TestCase(3, BoundaryPhase.OuterRing, 1, false)]
    [TestCase(2, BoundaryPhase.OuterRing, 2, false)]
    [TestCase(2, BoundaryPhase.MiddleRing, 2, false)]
    [TestCase(3, BoundaryPhase.InnerRing, 2, true)]
    [TestCase(2, BoundaryPhase.InnerRing, 2, true)]
    [TestCase(1, BoundaryPhase.OuterRing, 3, false)]
    [TestCase(1, BoundaryPhase.InnerRing, 3, false)]
    public void StocksAndRingGateEscalations(int bars, BoundaryPhase phase, int expectedAct, bool escalate)
    {
        int act = SoulStockRules.Act(bars, phase);
        Assert.That(act, Is.EqualTo(expectedAct));
        Assert.That(SoulStockRules.EscalationsAllowed(act, phase), Is.EqualTo(escalate));
    }

    [Test]
    public void CityUsesOnlyItsThreeEscalationsAndShortPhases()
    {
        Assert.That(SoulStockRules.Escalation(0), Is.EqualTo(BoundaryDisaster.FractureLines));
        Assert.That(SoulStockRules.Escalation(1), Is.EqualTo(BoundaryDisaster.OrbitalStrike));
        Assert.That(SoulStockRules.Escalation(2), Is.EqualTo(BoundaryDisaster.CubeStorm));
        Assert.That(SoulStockRules.Escalation(3), Is.EqualTo(BoundaryDisaster.FractureLines));
        Assert.That(SoulStockRules.OuterSeconds, Is.InRange(35f, 40f));
        Assert.That(SoulStockRules.MiddleSeconds, Is.InRange(35f, 40f));
        Assert.That(SoulStockRules.FreezeSeconds, Is.EqualTo(0.4f));
    }

    [Test]
    public void CityMovementAcceptsNormalizedControlsAndRejectsInvalidNumbers()
    {
        Assert.IsTrue(PlayerMovement.IsValidCityInput(Vector2.zero, 0));
        Assert.IsTrue(PlayerMovement.IsValidCityInput(Vector2.one, 359.9f));
        Assert.IsFalse(PlayerMovement.IsValidCityInput(new Vector2(float.NaN, 0), 0));
        Assert.IsFalse(PlayerMovement.IsValidCityInput(new Vector2(0, 20), 1));
        Assert.IsFalse(PlayerMovement.IsValidCityInput(Vector2.zero, float.PositiveInfinity));
        Assert.IsFalse(PlayerMovement.IsValidCityInput(Vector2.zero, 8000f));
        Assert.That(PlayerMovement.CityInputTimeout, Is.GreaterThan(3 * PlayerMovement.CityInputInterval));
    }

    [TestCase(1, 0, true)]
    [TestCase(4, 4, false)]
    [TestCase(3, 4, false)]
    [TestCase(0, 65535, true)]
    [TestCase(65535, 0, false)]
    public void CityMovementOnlyAdvancesNewInputsAndJumpEdges(int incoming, int previous, bool expected)
    {
        Assert.AreEqual(expected, PlayerMovement.IsNewCitySequence((ushort)incoming, (ushort)previous));
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [Test]
    public void CityLimitsServerTransformOverrideToThePlayer()
    {
        Assert.IsTrue(typeof(PurrNet.IServerSimulatedTransform).IsAssignableFrom(typeof(PlayerMovement)));
        Assert.IsFalse(typeof(PurrNet.IServerSimulatedTransform).IsAssignableFrom(typeof(BoundaryHazard)));
    }
#endif
}
