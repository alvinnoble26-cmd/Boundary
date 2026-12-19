using NUnit.Framework;
using UnityEngine;

public sealed class ImpactJuiceTests
{
    [Test]
    public void GrappleCast_CannotClaimUnrelatedHealthLoss()
    {
        AbilityFeedback.Reset();
        try
        {
            AbilityFeedback.NoteCast(AbilityId.Grapple, true, Vector3.zero);
            System.Reflection.MethodInfo attribute = typeof(AbilityFeedback).GetMethod("TryAttribute",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.That(attribute, Is.Not.Null);
            object[] args = { true, Vector3.zero, null };
            Assert.That((bool)attribute.Invoke(null, args), Is.False);

            AbilityFeedback.NoteCast(AbilityId.Slice, true, Vector3.zero);
            args = new object[] { true, Vector3.zero, null };
            Assert.That((bool)attribute.Invoke(null, args), Is.True,
                "Damaging abilities must still produce attributed hit feedback.");
        }
        finally { AbilityFeedback.Reset(); }
    }

    [Test]
    public void HitStopIsStrongerForBiggerHitsAndOffForNonDamagingAbilities()
    {
        float ring = ImpactJuice.HitStopSeconds(AbilityId.Bullseye, BullseyeAbility.RingDamage);
        float center = ImpactJuice.HitStopSeconds(AbilityId.Bullseye, BullseyeAbility.CenterDamage);
        Assert.That(center, Is.GreaterThan(ring * 1.8f));

        float firstTick = ImpactJuice.HitStopSeconds(AbilityId.Charge, ChargeAbility.FirstTickDamage);
        float secondTick = ImpactJuice.HitStopSeconds(AbilityId.Charge, ChargeAbility.SecondTickDamage);
        Assert.That(secondTick, Is.GreaterThan(firstTick));

        Assert.That(ImpactJuice.HitStopSeconds(AbilityId.Slice, SliceAbility.Damage), Is.GreaterThan(0f));
        Assert.That(ImpactJuice.HitStopSeconds(AbilityId.Void, 0f), Is.Zero);
        Assert.That(ImpactJuice.HitStopSeconds(AbilityId.Base, 0f), Is.Zero);
        Assert.That(ImpactJuice.HitStopSeconds(AbilityId.Teleport, 0f), Is.Zero);
    }

    [Test]
    public void EveryHitStopStaysWithinAFewFrames()
    {
        foreach (AbilityId id in System.Enum.GetValues(typeof(AbilityId)))
        {
            float seconds = ImpactJuice.HitStopSeconds(id, 50f);
            Assert.That(seconds, Is.LessThanOrEqualTo(HitStopDriver.MaximumFreezeSeconds), id.ToString());
        }
    }

    [Test]
    public void HollowBeamOnlyFreezesOnFirstContact()
    {
        Assert.That(ImpactJuice.HitStopRepeatGap(AbilityId.Hollow),
            Is.GreaterThan(HollowAbility.BlastDuration));
        Assert.That(ImpactJuice.HitStopRepeatGap(AbilityId.Slice), Is.LessThan(SliceAbility.CooldownSeconds));
    }

    [Test]
    public void FreezeRequestsOnlyExtendAndAreClamped()
    {
        Assert.That(HitStopDriver.ExtendFreeze(10.2f, 10f, 0.05f), Is.EqualTo(10.2f).Within(0.0001f));
        Assert.That(HitStopDriver.ExtendFreeze(10.02f, 10f, 0.1f), Is.EqualTo(10.1f).Within(0.0001f));
        Assert.That(HitStopDriver.ExtendFreeze(0f, 10f, 5f),
            Is.EqualTo(10f + HitStopDriver.MaximumFreezeSeconds).Within(0.0001f));
    }

    [Test]
    public void FlinchSnapsOutAndReturnsToRest()
    {
        Assert.That(PlayerHitReaction.FlinchEnvelope(0f), Is.Zero);
        Assert.That(PlayerHitReaction.FlinchEnvelope(1f), Is.Zero);
        Assert.That(PlayerHitReaction.FlinchEnvelope(0.18f), Is.EqualTo(1f).Within(0.001f));
        Assert.That(PlayerHitReaction.FlinchEnvelope(0.6f), Is.InRange(0f, 1f));
        Assert.That(PlayerHitReaction.FlinchStrengthForDamage(0f), Is.Zero);
        Assert.That(PlayerHitReaction.FlinchStrengthForDamage(12f),
            Is.GreaterThan(PlayerHitReaction.FlinchStrengthForDamage(0.4f)));
        Assert.That(PlayerHitReaction.FlinchStrengthForDamage(100f), Is.EqualTo(1f));
    }

    [Test]
    public void LightningVariantsZigZagWithPinnedEnds()
    {
        System.Random random = new System.Random(1);
        float[] offsets = JaggedLightning.BuildVariantOffsets(10, random, false);
        Assert.That(offsets[0], Is.Zero);
        Assert.That(offsets[9], Is.Zero);
        int flips = 0;
        for (int index = 2; index < 9; index++)
            if (Mathf.Sign(offsets[index]) != Mathf.Sign(offsets[index - 1]))
                flips++;
        Assert.That(flips, Is.GreaterThanOrEqualTo(3), "corners should alternate for sharp turns");

        float[] loop = JaggedLightning.BuildVariantOffsets(10, new System.Random(1), true);
        Assert.That(loop[0], Is.Not.Zero);
    }

    [Test]
    public void LightningStartsThickAndBrightThenThinsBreaksAndFades()
    {
        JaggedLightning.Lifecycle(0f, out float startWidth, out float startAlpha, out float startBreak);
        JaggedLightning.Lifecycle(0.5f, out float midWidth, out _, out float midBreak);
        JaggedLightning.Lifecycle(1f, out float endWidth, out float endAlpha, out float endBreak);
        Assert.That(startWidth, Is.GreaterThan(midWidth));
        Assert.That(midWidth, Is.GreaterThan(endWidth));
        Assert.That(startAlpha, Is.GreaterThanOrEqualTo(1f));
        Assert.That(endAlpha, Is.Zero.Within(0.0001f));
        Assert.That(startBreak, Is.Zero);
        Assert.That(midBreak, Is.GreaterThan(0f));
        Assert.That(endBreak, Is.EqualTo(1f).Within(0.0001f));
    }

    [Test]
    public void SwipeTailFadesFromTipToTail()
    {
        Assert.That(SliceSwipeArc.TailAlpha(30f, 30f, 60f), Is.EqualTo(1f));
        Assert.That(SliceSwipeArc.TailAlpha(0f, 30f, 60f), Is.InRange(0.01f, 0.99f));
        Assert.That(SliceSwipeArc.TailAlpha(-30f, 30f, 60f), Is.Zero);
        Assert.That(SliceSwipeArc.TailAlpha(40f, 30f, 60f), Is.Zero, "nothing ahead of the sword tip");
        Assert.That(SliceSwipeArc.TipAngle(0f, 0.2f, 68f), Is.EqualTo(-68f));
        Assert.That(SliceSwipeArc.TipAngle(0.2f, 0.2f, 68f), Is.EqualTo(68f));
        Assert.That(SliceSwipeArc.TailDegreesHit, Is.GreaterThan(SliceSwipeArc.TailDegreesMiss));
    }

    [Test]
    public void TeleportOnlyJoltsAPlayerItLandsNextTo()
    {
        Assert.That(TeleportAbility.ShouldJoltNearbyPlayer(Vector3.zero, Vector3.forward * 3f), Is.True);
        Assert.That(TeleportAbility.ShouldJoltNearbyPlayer(Vector3.zero, Vector3.forward * 20f), Is.False);
    }
}

public sealed class AbilityKnockbackTests
{
    [Test]
    public void SliceShovesTheVictimAwayAndBouncesTheAttackerBack()
    {
        Vector3 push = AbilityKnockback.SliceVictim(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 5f));
        Assert.That(push.z, Is.GreaterThan(0f));
        Assert.That(push.y, Is.EqualTo(AbilityKnockback.SliceVictimUp));
        Vector3 recoil = AbilityKnockback.SliceAttacker(Vector3.forward);
        Assert.That(recoil.z, Is.LessThan(0f));
        Assert.That(recoil.magnitude, Is.LessThan(push.magnitude));
    }

    [Test]
    public void HorizontalShovesStayUnderTheMovementSpeedClamp()
    {
        float clamp = PlayerMovement.DefaultMaxSpeed;
        Assert.That(AbilityKnockback.SliceVictimHorizontal, Is.LessThan(clamp));
        Assert.That(AbilityKnockback.BullseyeCenterHorizontal, Is.LessThan(clamp));
        Assert.That(AbilityKnockback.ChargeSecondTickHorizontal, Is.LessThan(clamp));
    }

    [Test]
    public void BullseyeCenterHitPushesHarderThanRingHit()
    {
        Vector3 center = AbilityKnockback.Bullseye(Vector3.right, true);
        Vector3 ring = AbilityKnockback.Bullseye(Vector3.right, false);
        Assert.That(center.x, Is.GreaterThan(ring.x));
        Assert.That(ring.x, Is.GreaterThan(0f));
    }

    [Test]
    public void ChargePushesRadiallyAndTheFinalTickIsStronger()
    {
        Vector3 first = AbilityKnockback.Charge(Vector3.zero, new Vector3(4f, 0f, 0f), false);
        Vector3 final = AbilityKnockback.Charge(Vector3.zero, new Vector3(4f, 0f, 0f), true);
        Assert.That(first.x, Is.GreaterThan(0f));
        Assert.That(final.x, Is.GreaterThan(first.x));
        Vector3 far = AbilityKnockback.Charge(Vector3.zero, new Vector3(14f, 0f, 0f), true);
        Assert.That(far.x, Is.LessThan(final.x), "weaker at the edge of the blast");
        Vector3 overhead = AbilityKnockback.Charge(Vector3.zero, Vector3.up * 2f, false);
        Assert.That(float.IsNaN(overhead.x), Is.False);
    }
}

public sealed class PlayerHitReactionTests
{
    [Test]
    public void ContinuousDamageIsAPulseNotAStrobe()
    {
        Assert.That(PlayerHitReaction.IsDamageStreamTick(0.4f), Is.True);
        Assert.That(PlayerHitReaction.IsDamageStreamTick(SliceAbility.Damage), Is.False);
        Assert.That(PlayerHitReaction.IsDamageStreamTick(0f), Is.False);
        // At most ~3 flashes a second for a stream (photosensitivity guidance).
        Assert.That(1f / PlayerHitReaction.StreamFlashRepeatGap, Is.LessThanOrEqualTo(3f));
    }
}

public sealed class HitStopParticlesTests
{
    [Test]
    public void RegistryIgnoresNullsAndStaysBounded()
    {
        HitStopParticles.Clear();
        HitStopParticles.Register((ParticleSystem)null);
        HitStopParticles.Register((GameObject)null);
        Assert.That(HitStopParticles.Count, Is.Zero);
        Assert.That(HitStopParticles.PruneDestroyed(), Is.Zero);
        Assert.That(HitStopParticles.Capacity, Is.LessThanOrEqualTo(160));
    }
}
