using NUnit.Framework;
using UnityEngine;

public sealed class CityCombatImpactTests
{
    [Test]
    public void RepelReflectsAnIncomingShotOnceAtTheRadiusAndDoublesItsSpeed()
    {
        var from=Vector3.left*12;
        Assert.IsTrue(CityCombatImpact.ReflectSegment(from,Vector3.right*54,8,Vector3.zero,7,
            out var position,out var velocity));
        Assert.That(position.x,Is.EqualTo(-7f).Within(0.001f));
        Assert.That(velocity.x,Is.EqualTo(-108f).Within(0.001f));
        Assert.IsFalse(CityCombatImpact.ReflectSegment(position,velocity,7,Vector3.zero,7,out _,out _));
        Assert.IsFalse(CityCombatImpact.ReflectSegment(from,Vector3.right*54,4,Vector3.zero,7,out _,out _));
        Assert.IsFalse(CityCombatImpact.ReflectSegment(from+Vector3.up*8,Vector3.right*54,30,Vector3.zero,7,out _,out _));
    }

    [Test]
    public void WallSlamRequiresClosingSpeedAndSubstantialNormalImpact()
    {
        Assert.IsFalse(CityCombatImpact.IsSlam(9,Vector3.right,Vector3.left));
        Assert.IsFalse(CityCombatImpact.IsSlam(40,Vector3.forward,Vector3.left));
        Assert.IsFalse(CityCombatImpact.IsSlam(30,Vector3.right,Vector3.right));
        Assert.IsTrue(CityCombatImpact.IsSlam(20,Vector3.right,Vector3.left));
        Assert.IsTrue(CityCombatImpact.IsSlam(24,Vector3.down,Vector3.up));
        Assert.AreEqual(15,CityCombatImpact.SlamDamage);
    }

    [Test]
    public void ConfirmedHitstopStaysWithinFortyToEightyMilliseconds()
    {
        Assert.AreEqual(0.04f,CityCombatImpact.Hitstop(-1));
        Assert.That(CityCombatImpact.Hitstop(0.5f),Is.EqualTo(0.06f).Within(0.0001f));
        Assert.AreEqual(0.08f,CityCombatImpact.Hitstop(2));
    }
    [TestCase(-1f, 85f, 1f)]
    [TestCase(42.5f, 85f, .5f)]
    [TestCase(85f, 85f, 0f)]
    [TestCase(100f, 85f, 0f)]
    [TestCase(0f, 0f, 0f)]
    public void AnimeImpactFallsOffWithinItsPresentationRange(float distance, float range, float expected)
    {
        Assert.AreEqual(expected, AnimeImpactRig.DistanceWeight(distance, range));
    }
}
