using NUnit.Framework;
using UnityEngine;

public sealed class ColiseumCpuRouteTests
{
    private GameObject city;
    private static readonly Vector3 TestOffset = Vector3.up * 7300f;

    [OneTimeSetUp]
    public void BuildPhysicalDecks()
    {
        city = new GameObject("CPU route verification");
        city.transform.position = TestOffset;
        ColiseumMap.Build(city.transform, false);
        Physics.SyncTransforms();
    }

    [OneTimeTearDown]
    public void CleanUp()
    {
        if (city) Object.DestroyImmediate(city);
    }

    [Test]
    public void AnOpponentOnTheMoveIsInterceptedAtTheDestinationBerth()
    {
        for (int stop = 0; stop < ColiseumHoverBus.StopCount; stop++)
        {
            double start = stop * (ColiseumHoverBus.TravelSeconds + ColiseumHoverBus.DwellSeconds);
            for (int car = 0; car < ColiseumHoverBus.OrbitalCarCount; car++)
            {
                int current = (stop + car * ColiseumHoverBus.StopCount / 2) % ColiseumHoverBus.StopCount;
                Assert.AreEqual(ColiseumHoverBus.DockPoint(current), ColiseumCpuRoute.InterceptBerth(car, start + 0.1));
                Assert.AreEqual(ColiseumHoverBus.DockPoint((current + 1) % ColiseumHoverBus.StopCount),
                    ColiseumCpuRoute.InterceptBerth(car, start + ColiseumHoverBus.DwellSeconds + 1));
            }
        }
        double leg = ColiseumHoverBus.ExpressDwellSeconds + ColiseumHoverBus.ExpressTravelSeconds;
        double startWest = 2 * leg - ColiseumHoverBus.ExpressStartPhase;
        int express = ColiseumHoverBus.ExpressCar;
        Assert.AreEqual(ColiseumHoverBus.ExpressDock(false), ColiseumCpuRoute.InterceptBerth(express, startWest + 0.1));
        Assert.AreEqual(ColiseumHoverBus.ExpressDock(true), ColiseumCpuRoute.InterceptBerth(express,
            startWest + ColiseumHoverBus.ExpressDwellSeconds + 1));
        Assert.AreEqual(ColiseumHoverBus.ExpressDock(true), ColiseumCpuRoute.InterceptBerth(express, startWest + leg + 0.1));
        Assert.AreEqual(ColiseumHoverBus.ExpressDock(false), ColiseumCpuRoute.InterceptBerth(express,
            startWest + leg + ColiseumHoverBus.ExpressDwellSeconds + 1));
    }

    [Test]
    public void WestStationApproachRoutesUphillTowardTheBall()
    {
        var lower = new Vector3(-89f, 5.12f, -106.5f);
        var upper = new Vector3(-76f, 8f, -106f);
        Vector3 foot = Vector3.Lerp(lower, upper, .5f);
        var goal = new Vector3(ColiseumLandmarks.Station.x, ColiseumLandmarks.StationFloor, ColiseumLandmarks.Station.z);
        Vector3 next = ColiseumCpuRoute.NextDeckPoint(foot, goal);
        Assert.Greater(next.y, foot.y);
        Assert.Greater(Vector3.Dot((next - foot).normalized, (upper - lower).normalized), .99f);
        Assert.IsTrue(Physics.Raycast(next + TestOffset + Vector3.up * .65f, Vector3.down, out var hit,
            1.3f, 1 << 3, QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(city.transform));
    }

    [TestCase(.31f)]
    [TestCase(.65f)]
    public void BridgeConnectorsReachTheOpeningStarWithoutDescending(float bridgeFraction)
    {
        Vector3 feet = Vector3.Lerp(ColiseumSkybridge.DeckEnd(true), ColiseumSkybridge.DeckEnd(false), bridgeFraction);
        Vector3 goal = ColiseumLandmarks.Station;
        goal.y = ColiseumLandmarks.StationFloor;
        for (int step = 0; step < 180 && Vector3.Distance(feet, goal) > 1f; step++)
        {
            feet = Vector3.MoveTowards(feet, ColiseumCpuRoute.NextDeckPoint(feet, goal), .65f);
            Assert.Greater(feet.y, ColiseumLandmarks.StationFloor - 1f);
        }
        Assert.LessOrEqual(Vector3.Distance(feet, goal), 1f);
    }

    [TestCase("Two terraces")]
    [TestCase("Elevated bridge")]
    [TestCase("Inner switchbacks")]
    [TestCase("Outer switchbacks")]
    [TestCase("Station return")]
    [TestCase("Express maintenance walk")]
    [TestCase("Distant inner monolith")]
    public void WaypointsReachTheChosenDeckOverSupportedTerrain(string route)
    {
        (Vector3 start, Vector3 goal) = route switch
        {
            "Two terraces" => (ColiseumGeometry.Polar(19, 144, 5), ColiseumGeometry.Polar(18, 101, -3)),
            "Elevated bridge" => (Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, 0.12f),
                Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, 0.84f)),
            "Inner switchbacks" => (ColiseumSkybridge.InnerGate, ColiseumSkybridge.StairPoint(true, 5, true)),
            "Outer switchbacks" => (ColiseumSkybridge.OuterGate, ColiseumSkybridge.StairPoint(false, 2, true)),
            "Express maintenance walk" => (ColiseumHoverBus.ExpressDock(false), ColiseumHoverBus.ExpressDock(true)),
            "Station return" => (new Vector3(ColiseumLandmarks.Station.x, ColiseumLandmarks.StationFloor, ColiseumLandmarks.Station.z),
                ColiseumLandmarks.ReturnWalkPoint(ColiseumLandmarks.ReturnWalkCount - 1)),
            _ => (ColiseumGeometry.Polar(10, 187, 12), ColiseumGeometry.Polar(135, 55, -10))
        };
        Vector3 foot = start;
        for (int step = 0; step < 1900 && (foot - goal).sqrMagnitude > 1f; step++)
        {
            Vector3 point = ColiseumCpuRoute.NextDeckPoint(foot, goal);
            Assert.IsTrue((point-foot).sqrMagnitude > 0.0001f, $"{route} stalled at {foot:F2}");
            foot = Vector3.MoveTowards(foot, point, 0.65f);
            Assert.IsTrue(Physics.Raycast(foot + TestOffset + Vector3.up * 0.65f, Vector3.down, out var hit, 1.3f,
                    1 << 3, QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(city.transform),
                $"{route} tried to cross open space at {foot:F2}");
            if (route == "Two terraces")
            {
                float radius = new Vector2(foot.x, foot.z).magnitude;
                if (radius > 112 && radius < 133)
                    Assert.That(Mathf.Abs(foot.x), Is.LessThan(3.8f), "Follow the north radial bridge across the chasm.");
            }
        }
        Assert.LessOrEqual((foot-goal).magnitude, 1f, route + " failed to reach its target");
    }
}
