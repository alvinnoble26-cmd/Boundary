using NUnit.Framework;
using UnityEngine;

public sealed class VoidAbilityTests
{
    [Test]
    public void DomainShotPushesInOnTheCasterBeforeUnfurling()
    {
        var caster = new Vector3(12, 17, 23);
        Cam.SampleVoidShot(0, caster, Vector3.forward, out var setup, out _, out var setupFov);
        Cam.SampleVoidShot(Cam.VoidImpactTime, caster, Vector3.forward, out var close, out var focus, out var impactFov);
        Cam.SampleVoidShot(1, caster, Vector3.forward, out var wide, out _, out var wideFov);

        Assert.Less(Vector3.Distance(close, caster), Vector3.Distance(setup, caster));
        Assert.Less(impactFov, setupFov);
        Assert.Greater(focus.y, caster.y);
        Assert.Greater(Vector3.Distance(wide, caster), Vector3.Distance(setup, caster));
        Assert.Greater(wideFov, setupFov);
    }

    [Test]
    public void ColiseumSkyFinishesTakingOverAsTheTwoSecondShotEnds()
    {
        Assert.AreEqual(2f, Cam.VoidShotDuration);
        Assert.AreEqual(0f, VoidAbility.SkyTakeoverProgress(0f, true));
        Assert.That(VoidAbility.SkyTakeoverProgress(1f, true), Is.InRange(0.01f, 0.99f));
        Assert.AreEqual(1f, VoidAbility.SkyTakeoverProgress(Cam.VoidShotDuration, true));
        Assert.Less(VoidAbility.SkyTakeoverProgress(Cam.VoidShotDuration, false), 1f);
    }

    [Test]
    public void UsesRequestedTimingAndRadius()
    {
        Assert.AreEqual(45f, VoidAbility.CooldownSeconds, 0.001f);
        Assert.AreEqual(15f, VoidAbility.DurationSeconds, 0.001f);
        Assert.AreEqual(27f, VoidAbility.GravityAcceleration, 0.001f);
        Assert.AreEqual(3f, VoidAbility.DarkTransitionSeconds, 0.001f);
        Assert.AreEqual(15f, VoidAbility.ImmunitySeconds, 0.001f);
        Assert.AreEqual(70f, VoidAbility.GravityRadius, 0.001f);
        Assert.AreEqual(10f, VoidAbility.BlackHoleSpawnDistance, 0.001f);
        Assert.AreEqual(0.5f, BoundaryArenaPresentation.ArenaAmbientLightMultiplier, 0.001f);
        Assert.AreEqual(6f, BoundaryArenaPresentation.VoidWallGlowIntensity, 0.001f);
    }

    [Test]
    public void VoidAddsRestrainedVisibilityLightToCubesAndBlackHoles()
    {
        Assert.AreEqual(4.4f,
            BoundaryHazard.VoidVisibilityLightIntensity(BoundaryHazardKind.Cube), 0.001f);
        Assert.AreEqual(6f,
            BoundaryHazard.VoidVisibilityLightIntensity(BoundaryHazardKind.ArenaBlackHole), 0.001f);
        Assert.AreEqual(6f,
            BoundaryHazard.VoidVisibilityLightIntensity(BoundaryHazardKind.BlackRainSingularity), 0.001f);
        Assert.AreEqual(0f,
            BoundaryHazard.VoidVisibilityLightIntensity(BoundaryHazardKind.Meteor), 0.001f);
        Assert.Less(BoundaryHazard.VoidCubeLightRange,
            BoundaryHazard.VoidBlackHoleLightRange);
    }

    [Test]
    public void OnlyActivatesWhenOpponentHasLessHealth()
    {
        Assert.IsTrue(VoidAbility.CanActivate(80f, 79f));
        Assert.IsFalse(VoidAbility.CanActivate(80f, 80f));
        Assert.IsFalse(VoidAbility.CanActivate(80f, 81f));
    }

    [Test]
    public void PracticeActivationDoesNotRequireOpponent()
    {
        Assert.IsTrue(VoidAbility.CanActivateForMode(true, false, 100f, 0f));
    }

    [Test]
    public void MultiplayerStillRequiresDamagedOpponent()
    {
        Assert.IsFalse(VoidAbility.CanActivateForMode(false, false, 100f, 0f));
        Assert.IsFalse(VoidAbility.CanActivateForMode(false, true, 60f, 60f));
        Assert.IsTrue(VoidAbility.CanActivateForMode(false, true, 61f, 60f));
    }

    [Test]
    public void EnemyHighlightIsRestrictedToVoidCasterView()
    {
        Assert.IsTrue(VoidAbility.ShouldShowEnemyHighlight(true, true));
        Assert.IsFalse(VoidAbility.ShouldShowEnemyHighlight(false, true));
        Assert.IsFalse(VoidAbility.ShouldShowEnemyHighlight(true, false));
    }

    [Test]
    public void ReadinessHighlightAppearsOnlyWhenBothRequirementsAreMet()
    {
        Assert.IsFalse(VoidAbility.ShouldHighlightReadiness(true, false));
        Assert.IsFalse(VoidAbility.ShouldHighlightReadiness(false, true));
        Assert.IsTrue(VoidAbility.ShouldHighlightReadiness(true, true));
        Assert.IsFalse(VoidAbility.ShouldHighlightReadiness(false, false));
    }

    [Test]
    public void EnemyOutlineBrightensForOneSecondThenFadesOutForHalfASecond()
    {
        Assert.AreEqual(1f, VoidAbility.EnemyOutlineBrightenSeconds, 0.001f);
        Assert.AreEqual(0.5f, VoidAbility.EnemyOutlineFadeSeconds, 0.001f);

        Color start = VoidAbility.EnemyOutlineColor(0f);
        Color middleRise = VoidAbility.EnemyOutlineColor(0.5f);
        Color peak = VoidAbility.EnemyOutlineColor(1f);
        Color middleFade = VoidAbility.EnemyOutlineColor(1.25f);
        Color nearlyGone = VoidAbility.EnemyOutlineColor(1.4999f);
        Color repeatedRise = VoidAbility.EnemyOutlineColor(2f);

        Assert.Greater(middleRise.r, start.r);
        Assert.Greater(peak.r, middleRise.r);
        Assert.AreEqual(1f, peak.a, 0.001f);
        Assert.Less(middleFade.r, peak.r);
        Assert.Less(middleFade.a, peak.a);
        Assert.Less(nearlyGone.a, 0.001f);
        Assert.AreEqual(middleRise.r, repeatedRise.r, 0.001f);
        Assert.AreEqual(middleRise.a, repeatedRise.a, 0.001f);
    }

    [Test]
    public void AppliesRequestedSpeedModifiers()
    {
        Assert.AreEqual(1.3f, VoidAbility.CasterSpeedMultiplier, 0.001f);
        Assert.AreEqual(0.75f, VoidAbility.OpponentSpeedMultiplier, 0.001f);
    }

    [Test]
    public void GravityFallsToZeroAtSeventyUnits()
    {
        Assert.AreEqual(1f, VoidAbility.GravityFalloff(0f), 0.001f);
        Assert.AreEqual(0.5f, VoidAbility.GravityFalloff(35f), 0.001f);
        Assert.AreEqual(0f, VoidAbility.GravityFalloff(70f), 0.001f);
        Assert.AreEqual(0f, VoidAbility.GravityFalloff(90f), 0.001f);
    }

    [Test]
    public void GravityPullIsNoticeableButAllowsCounterMovement()
    {
        Vector3 velocityChange = VoidAbility.GravityVelocityChange(Vector3.forward * 35f, 0.1f);

        Assert.AreEqual(1.35f, velocityChange.magnitude, 0.001f);
        Assert.AreEqual(Vector3.zero,
            VoidAbility.GravityVelocityChange(Vector3.forward * 70f, 0.1f));
    }

    [Test]
    public void BlackHoleSpawnsTenUnitsAheadOnTheGroundPlane()
    {
        Vector3 position = VoidAbility.GetBlackHoleGroundPosition(new Vector3(3f, 2f, 4f),
            new Vector3(0f, 5f, 1f));

        Assert.AreEqual(new Vector3(3f, 2f, 14f), position);
    }
}
