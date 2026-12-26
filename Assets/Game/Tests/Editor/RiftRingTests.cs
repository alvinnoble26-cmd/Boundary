#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using NUnit.Framework;
using UnityEngine;

public sealed class RiftRingTests
{
    [Test]
    public void TenRequiresAnUninterruptedLeadAndElevenBreaksTheTie()
    {
        var s = new RiftRound();
        s.Add(1,9);
        s.Resolve(1);
        Assert.Zero(s.leader);
        s.Add(1,1);
        s.Resolve(3);
        Assert.AreEqual(13,s.endsAt);
        s.Add(-1,10);
        s.Resolve(13);
        Assert.Zero(s.leader);
        Assert.Zero(s.winner);
        Assert.Zero(s.endsAt);
        s.Add(-1,1);
        s.Resolve(14);
        Assert.AreEqual(-1,s.leader);
        s.Add(-1,1);
        s.Resolve(20);
        Assert.AreEqual(24,s.endsAt);
        s.Resolve(23.999);
        Assert.Zero(s.winner);
        s.Resolve(24);
        Assert.AreEqual(-1,s.winner);
        s.Add(1,10);
        Assert.Zero(s.Take(-1));
        Assert.AreEqual(10,s.Cyan);
        Assert.AreEqual(12,s.Orange);
    }

    [TestCase(1)]
    [TestCase(-1)]
    public void DeathRemovesOnlyTheFallenPlayersShare(int side)
    {
        var s = new RiftRound();
        s.Add(side,3);
        s.Add(side*2,7);
        s.Resolve(20);
        Assert.AreEqual(side,s.leader);
        int count=s.Take(side*2);
        Assert.AreEqual(7,count);
        Assert.Zero(s.Take(side*2));
        s.Resolve(29.99);
        Assert.Zero(s.leader);
        Assert.AreEqual(3,s.Count(side));
        s.Add(-side,6);
        s.Transfer(count,-side,-side*2);
        Assert.AreEqual(9,s.Count(-side));
        Assert.AreEqual(4,s.Count(-side*2));
        s.Resolve(30);
        Assert.AreEqual(-side,s.leader);
        Assert.AreEqual(40,s.endsAt);
    }

    [TestCase(8,3,7,3,4)]
    [TestCase(0,1,9,5,4)]
    [TestCase(2,3,6,3,3)]
    public void VoidSplitsEvenlyAndGivesOddRingToSmallerCarrier(int first,int second,int count,int addA,int addB)
    {
        var s = new RiftRound();
        s.Add(1,first); s.Add(2,second); s.Transfer(count,1,2);
        Assert.AreEqual(first+addA,s.cyan1);
        Assert.AreEqual(second+addB,s.cyan2);
    }

    [Test] public void ResolveVictoryAfterProcessingTheFullTick()
    {
        var s=new RiftRound { cyan1=11, orange1=10, orange2=1 };
        s.Take(-2);
        s.Resolve(5);
        s.Resolve(15,finish:false);
        Assert.Zero(s.winner);
        s.Add(-1,1);
        s.Resolve(15);
        Assert.Zero(s.winner);
        Assert.Zero(s.leader);
    }

    [Test] public void SoleOpponentReceivesEverything()
    {
        var s = new RiftRound();
        s.Add(-1,9);
        s.Transfer(s.Take(-1),1,0);
        Assert.AreEqual(9,s.Cyan);
        Assert.Zero(s.Orange);
    }

    [Test] public void TwentyDistinctSitesAcrossTheThreePromenades()
    {
        var sites=new System.Collections.Generic.HashSet<Vector3>();
        for(int i=0;i<RiftRound.SiteCount;i++) {
            var p=RiftRound.DeckPoint(i);
            Assert.IsTrue(StarMatchState.InArena(p));
            Assert.IsTrue(sites.Add(p));
        }
        Assert.AreEqual(20,sites.Count);
    }

    [Test] public void RingVisualAndFourCuesAreImported()
    {
        var shader=Resources.Load<Shader>("Boundary/RiftRing");
        Assert.NotNull(shader);
        Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(shader));
        foreach (string suffix in new[]{"Collect","Spill","Beacon","Tick"})
        {
            var clip=Resources.Load<AudioClip>("Boundary/Ring"+suffix);
            Assert.IsNotNull(clip,suffix);
            Assert.Greater(clip.length,.3f);
        }
    }
}
#endif
