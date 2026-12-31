using NUnit.Framework;
using UnityEngine;

public sealed class PlayerOutlinePresentationTests
{
    [Test]
    public void RiftRevealTracksTheWholeHoldAndEndsOnTieLossOrExpiry()
    {
        var rings = new RiftRound { active = true, cyan1 = 9, orange1 = 9 };
        bool Revealed(double now) => PlayerOutlinePresentation.IsRiftHold(rings, rings.endsAt - now);
        rings.Resolve(4);
        Assert.IsFalse(Revealed(4));
        rings.Add(1, 1);
        rings.Resolve(5);
        Assert.IsTrue(Revealed(5));
        Assert.IsTrue(Revealed(15));
        Assert.IsTrue(Revealed(24.999));
        Assert.IsFalse(Revealed(25));
        rings.Add(-1, 1);
        rings.Resolve(15);
        Assert.IsFalse(Revealed(15));
        rings.Add(-2, 1);
        rings.Resolve(16);
        Assert.IsTrue(Revealed(16));
        rings.Take(1);
        rings.Take(-1);
        rings.Resolve(17);
        Assert.IsFalse(Revealed(17));
        rings.Add(1, 7);
        rings.Add(2, 3);
        rings.Resolve(18);
        Assert.IsTrue(Revealed(18));
        rings.active = false;
        Assert.IsFalse(Revealed(18));
        rings.active = true;
        rings.winner = 1;
        Assert.IsFalse(Revealed(18));
    }

    [Test]
    public void VoidRevealOutlineExpandsAndContracts()
    {
        float peakTime = Mathf.PI / (2f * PlayerOutlinePresentation.VoidPulseFrequency);
        float troughTime = 3f * Mathf.PI / (2f * PlayerOutlinePresentation.VoidPulseFrequency);

        Assert.That(PlayerOutlinePresentation.VoidOutlineWidthAt(peakTime),
            Is.EqualTo(PlayerOutlinePresentation.VoidPulseMaximumWidth).Within(0.001f));
        Assert.That(PlayerOutlinePresentation.VoidOutlineWidthAt(troughTime),
            Is.EqualTo(PlayerOutlinePresentation.VoidPulseMinimumWidth).Within(0.001f));
    }
}
