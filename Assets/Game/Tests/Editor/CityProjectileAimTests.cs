using NUnit.Framework;
using UnityEngine;

public sealed class CityProjectileAimTests
{
    private static readonly Vector3 Offset = new Vector3(1200f, 1750f, -2250f);
    private GameObject fixture;

    [SetUp]
    public void SetUp() => fixture = new GameObject("City projectile aim fixtures");

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(fixture);

    private static float Score(Vector3 origin, Vector3 direction, Vector3 body, out bool critical) =>
        CityShotAim.BullseyeScore(Physics.defaultPhysicsScene, Offset + origin, direction, Offset + body, out critical);

    private static bool Exposed(Vector3 origin, Vector3 body) =>
        CityShotAim.HasExposure(Physics.defaultPhysicsScene, Offset + origin, Offset + body);

    private void Wall(Vector3 position, Vector3 size, bool trigger = false)
    {
        var wall = new GameObject("Sightline fixture");
        wall.transform.SetParent(fixture.transform, false);
        wall.layer = 3;
        wall.transform.position = Offset + position;
        var box = wall.AddComponent<BoxCollider>();
        box.size = size;
        box.isTrigger = trigger;
        Physics.SyncTransforms();
    }

    [TestCase(20f, 0.072f)]
    [TestCase(40f, 0.432f)]
    [TestCase(60f, 0.792f)]
    [TestCase(120f, 0.85f)]
    public void RingEdgeMatchesTheVisibleRadiusWhileCriticalHitsStillRequireTheBody(float range, float bonus)
    {
        Vector3 target = Vector3.forward * range;
        Vector3 body = target - Vector3.up * PlayerMovement.ScaleDistance(BullseyeAbility.TargetCenterHeight);
        float radius = CityShotAim.RingRadius(range);
        Assert.That(radius, Is.EqualTo(BullseyeAbility.TargetRadius + bonus).Within(0.001f));
        // Aim from the same camera point at the line on the face-on ring.
        Vector3 innerEdge = target + Vector3.right * (radius - 0.05f);
        Vector3 outerEdge = target + Vector3.right * (radius + 0.07f);
        Assert.That(Score(Vector3.zero, innerEdge, body, out bool critical),
            Is.EqualTo(BullseyeAbility.RingDamage));
        Assert.That(critical, Is.False);
        Assert.That(Score(Vector3.zero, outerEdge, body, out _), Is.Zero);
        Assert.That(Score(Vector3.zero, body, body, out critical),
            Is.EqualTo(BullseyeAbility.CenterDamage));
        Assert.That(critical, Is.True);
        Assert.That(CityShotAim.RingRadius(6f), Is.EqualTo(BullseyeAbility.TargetRadius));
    }

    [Test]
    public void ProtrudingRingCannotGiveAHitOnAFullyCoveredFighter()
    {
        Vector3 body = Vector3.forward * 40f;
        Vector3 ray = BullseyeAbility.TargetCenter(body) + Vector3.right * 2.5f;
        Wall(new Vector3(0, 0, 37), new Vector3(2.2f, 6f, 0.2f));
        Assert.That(Exposed(Vector3.zero, body), Is.False);
        Assert.That(Score(Vector3.zero, ray, body, out bool critical), Is.Zero);
        Assert.That(critical, Is.False);
    }

    [Test]
    public void VisibleEdgeCanScoreWhileARayIntoAdjacentCoverStops()
    {
        Vector3 body = Vector3.forward * 40f;
        Wall(new Vector3(-1.48f, 0, 37), new Vector3(3.2f, 6f, 0.2f));
        Assert.That(Exposed(Vector3.zero, body), Is.True);
        Assert.That(Score(Vector3.zero, body, body, out _), Is.Zero);
        Vector3 shoulder = body + Vector3.right * 0.45f;
        Assert.That(Score(Vector3.zero, shoulder, body, out bool critical),
            Is.EqualTo(BullseyeAbility.CenterDamage));
        Assert.That(critical, Is.True);
    }

    [Test]
    public void OpenTransitSidesAndTriggerVolumesAllowShotsButDecksBlockBothDirections()
    {
        Vector3 body = new Vector3(0, 0, 20);
        Wall(new Vector3(0, -1.5f, 18), new Vector3(6, 0.25f, 8));
        Wall(new Vector3(0, 2.5f, 18), new Vector3(6, 0.25f, 8));
        Wall(new Vector3(0, 0, 16), new Vector3(5, 3, 2), true);
        Assert.That(Score(Vector3.zero, body, body, out _),
            Is.EqualTo(BullseyeAbility.CenterDamage));
        Assert.That(Exposed(body + Vector3.up * 8, body), Is.False);
        Assert.That(Exposed(body + Vector3.down * 8, body), Is.False);
    }

    [TestCase(0f)]
    [TestCase(0.5f)]
    public void MuzzleCannotStartBehindThinCover(float radius)
    {
        Wall(Vector3.forward * 1.1f, new Vector3(5, 5, 0.12f));
        float z = (CityShotAim.ClipLaunch(Physics.defaultPhysicsScene, Offset, Offset + Vector3.forward * 3, radius) - Offset).z;
        Assert.That(z, Is.InRange(0f, 1.04f - radius));
    }

    [Test]
    public void MuzzleAllowsWallRunCameraOffsetButRejectsAnArbitrarySidewaysPeek()
    {
        Vector3 eye = Vector3.up * PlayerMovement.ScaleDistance(0.9f) +
            Vector3.forward * PlayerMovement.ScaleDistance(0.28f);
        Vector3 close = eye + Vector3.right * PlayerMovement.ScaleDistance(0.4f);
        Assert.That(CityShotAim.CameraOrigin(Vector3.zero, Vector3.forward, close), Is.EqualTo(close));
        Vector3 clipped = CityShotAim.CameraOrigin(Vector3.zero, Vector3.forward, eye + Vector3.right * 3.6f);
        Assert.That(Vector3.Distance(clipped, eye), Is.EqualTo(0.65f).Within(0.001f));
    }

    [Test]
    public void CityGravityFreeOrbFollowsTheCrosshairAtEveryPitchAndRange()
    {
        Vector3 eye = new Vector3(6301, 1345, 6280);
        Bounds owner = new Bounds(eye - Vector3.up, new Vector3(1.3f, 2.6f, 1.3f));
        Bounds orb = new Bounds(Vector3.zero, Vector3.one);
        foreach (float pitch in new[] { -55f, 0f, 65f })
        {
            Vector3 aim = Quaternion.Euler(pitch, 24, 0) * Vector3.forward;
            Vector3 start = ProjectileLaunchUtility.CityLaunchCenter(owner, orb, eye, aim);
            Vector3 force = ProjectileLaunchUtility.LaunchForce(aim, 42, 10, true);
            foreach (float range in new[] { 20f, 40f, 60f })
            {
                Vector3 target = eye + range * aim;
                Vector3 intersection = start + force.normalized * Vector3.Dot(target - start, aim);
                Assert.That(Vector3.Distance(intersection, target), Is.LessThan(0.003f));
            }
            Assert.That(ProjectileLaunchUtility.LaunchForce(aim, 42, 10, false),
                Is.EqualTo(aim * 42 + Vector3.up * 10));
        }
    }
}
