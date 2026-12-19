using NUnit.Framework;
using UnityEngine;

public class CityCombatKitTests
{
    [Test]
    public void AirBrakeRequiresACommittedFallAndPreservesTheFightersSteering()
    {
        Assert.IsFalse(PlayerMovement.IsCommittedCityFall(6f));
        Assert.IsFalse(PlayerMovement.IsCommittedCityFall(-7.99f));
        Assert.IsFalse(PlayerMovement.IsCommittedCityFall(float.NaN));
        Assert.IsFalse(PlayerMovement.IsCommittedCityFall(float.NegativeInfinity));
        Assert.IsTrue(PlayerMovement.IsCommittedCityFall(-8f));
        var caught = PlayerMovement.CityAirBrakeVelocity(new Vector3(6f, -25f, -4f));
        Assert.AreEqual(new Vector3(6f, PlayerMovement.CityAirBrakeRiseSpeed, -4f), caught);
    }

    [Test]
    public void DomainChargeComesFromActualCombatAndCapsAtForty()
    {
        Assert.AreEqual(10f,CityCombatKit.EarnCharge(0,10,true,false));
        Assert.AreEqual(6.5f,CityCombatKit.EarnCharge(0,10,false,false));
        Assert.AreEqual(15f,CityCombatKit.EarnCharge(0,10,true,true));
        Assert.AreEqual(40f,CityCombatKit.EarnCharge(35,20,true,false));
        Assert.AreEqual(10f,CityCombatKit.EarnCharge(10,-5,true,true));
        Assert.AreEqual(4f,CityCombatKit.Cooldown(8,true,false));
        Assert.AreEqual(2.8f,CityCombatKit.Cooldown(8,true,true),0.001f);
    }

    [Test]
    public void ClashesRequireFacingAttacksWithinMeleeReachAndOnSameFloor()
    {
        Vector3 front=Vector3.forward*6;
        Assert.IsTrue(CityCombatKit.CanClash(Vector3.zero,Vector3.forward,front,Vector3.back));
        Assert.IsFalse(CityCombatKit.CanClash(Vector3.zero,Vector3.forward,front,Vector3.forward));
        Assert.IsFalse(CityCombatKit.CanClash(Vector3.zero,Vector3.forward,front+Vector3.up*6,Vector3.back));
        Assert.IsFalse(CityCombatKit.CanClash(Vector3.zero,Vector3.forward,front*2,Vector3.back));
    }

    [Test]
    public void FlyingShearSweepsAcrossTravelWithoutHittingAdjacentFloors()
    {
        Vector3 from=Vector3.forward*6, to=Vector3.forward*12;
        Assert.IsTrue(CityCombatKit.WaveContains(Vector3.forward*8+Vector3.right*2,from,to));
        Assert.IsFalse(CityCombatKit.WaveContains(Vector3.forward*8+Vector3.up*3,from,to));
        Assert.IsFalse(CityCombatKit.WaveContains(Vector3.forward*20,from,to));
    }

    [Test]
    public void ImpactFlashKeepsTheCenterOfTheSightlineReadable()
    {
        var overlay = new GameObject("Flash geometry", typeof(RectTransform), typeof(CityImpactFlash));
        try
        {
            var flash = overlay.GetComponent<CityImpactFlash>();
            flash.rectTransform.sizeDelta = new Vector2(900f, 400f);
            flash.color = Color.white;
            using (var mesh = new UnityEngine.UI.VertexHelper())
            {
                typeof(CityImpactFlash).GetMethod("OnPopulateMesh",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null, new[] { typeof(UnityEngine.UI.VertexHelper) }, null).Invoke(flash, new object[] { mesh });
                Assert.AreEqual(8, mesh.currentVertCount);
                var outside = new UIVertex();
                var inside = new UIVertex();
                mesh.PopulateUIVertex(ref outside, 0);
                mesh.PopulateUIVertex(ref inside, 4);
                Assert.AreEqual(255, outside.color.a);
                Assert.AreEqual(51, inside.color.a);
                Assert.Less(inside.position.magnitude, outside.position.magnitude);
            }
        }
        finally { Object.DestroyImmediate(overlay); }
    }

    [Test]
    public void RivalMarkerStaysAtLastVisiblePointUntilItFades()
    {
        var sighting = new CityLastSighting();
        var balcony = new Vector3(7, 6, 11);
        sighting.Sample(false, Vector3.one, 1f);
        Assert.AreEqual(0f, sighting.Opacity(1f));
        sighting.Sample(true, balcony, 2f);
        Assert.AreEqual(0f, sighting.Opacity(2f));
        Assert.IsFalse(sighting.ShowDistantCue(5f));
        Assert.IsTrue(sighting.ShowDistantCue(40f));
        Assert.IsFalse(sighting.ShowDistantCue(90f));
        sighting.Sample(false, Vector3.up * 30f, 2.1f);
        Assert.AreEqual(balcony, sighting.Position);
        Assert.IsFalse(sighting.ShowDistantCue(40f));
        Assert.AreEqual(0.5f, sighting.Opacity(3f), 0.001f);
        Assert.AreEqual(0f, sighting.Opacity(4f));
        sighting.Sample(true, Vector3.right * 10f, 4.1f);
        Assert.AreEqual(Vector3.right * 10f, sighting.Position);
        Assert.AreEqual(0f, sighting.Opacity(4.1f));
    }

    [Test]
    public void ShearHitsExposedOpponentAndCanCrossAnOpenedBreach()
    {
        Vector3 from = new Vector3(7100f, 200f, 0f);
        Vector3 to = from + Vector3.forward * 2f;
        Vector3 target = to + Vector3.right * 1.25f;
        var cover = new GameObject("wave cover");
        try
        {
            cover.layer = 3;
            cover.transform.position = (from + target) * 0.5f;
            var box = cover.AddComponent<BoxCollider>();
            box.size = new Vector3(5f, 4f, 0.25f);
            Physics.SyncTransforms();
            Assert.IsFalse(CityCombatKit.WaveCanReach(target, from, to, 1 << 3));
            box.enabled = false;
            Assert.IsTrue(CityCombatKit.WaveCanReach(target, from, to, 1 << 3));
        }
        finally { Object.DestroyImmediate(cover); }
    }

    [Test]
    public void SpringAndThreeSpiderHitsHaveDistinctVerticalDirections()
    {
        Vector3 launch=CityCombatKit.SpringVelocity(Vector3.forward);
        Assert.That(launch.y,Is.GreaterThan(0));
        Assert.That(launch.z,Is.GreaterThan(0));
        Assert.That(CityCombatKit.SpiderVelocity(1).y,Is.Positive);
        Assert.That(CityCombatKit.SpiderVelocity(2).y,Is.Positive);
        Assert.That(CityCombatKit.SpiderVelocity(3).y,Is.Negative);
    }

    [Test]
    public void BaseOnlyScreensUpwardShotsWithinTheActualPlatformFootprint()
    {
        Assert.IsTrue(CityCombatKit.BaseIntercepts(Vector3.zero,Vector3.down*2,Vector3.up));
        Assert.IsFalse(CityCombatKit.BaseIntercepts(Vector3.zero,Vector3.up,Vector3.down*2));
        Assert.IsFalse(CityCombatKit.BaseIntercepts(Vector3.zero,Vector3.down+Vector3.right*10,Vector3.up+Vector3.right*10));
        Assert.IsFalse(CityCombatKit.BaseIntercepts(Vector3.zero,Vector3.down,Vector3.down+Vector3.forward));
    }
}
