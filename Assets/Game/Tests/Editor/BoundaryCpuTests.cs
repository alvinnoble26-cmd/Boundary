using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class BoundaryCpuTests
{
    [Test]
    public void FindMatchDuelNamesAreDistinctAndSkillIncreasesToTheCap()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var name = (Func<int, string>)typeof(BoundaryCpuRules).GetMethod("DuelName", flags).CreateDelegate(typeof(Func<int, string>));
        var skill = (Func<int, float>)typeof(BoundaryCpuRules).GetMethod("DuelSkill", flags).CreateDelegate(typeof(Func<int, float>));
        var names = new HashSet<string>();
        for (int i=0; i<5000; i++)
        {
            Assert.IsTrue(names.Add(name(i)));
            StringAssert.DoesNotContain("CPU", name(i));
        }
        Assert.IsNull(name(-1));
        Assert.IsNull(name(5000));
        Assert.AreEqual(-1f, skill(-1));
        Assert.GreaterOrEqual(skill(0), .6f);
        for (int i=1000; i<=50000; i+=1000) Assert.Greater(skill(i), skill(i-1000));
        Assert.AreEqual(1f, skill(50000));
        Assert.AreEqual(1f, skill(60000));
    }

    [TestCase(1, 2)]
    [TestCase(-1, -2)]
    public void TeamRolesAgreeOnOneCollectorEvenAtEqualRange(int first, int second)
    {
        Assert.IsTrue(BoundaryCpuRules.IsPrimaryCollector(first, second, 18f, 18f));
        Assert.IsFalse(BoundaryCpuRules.IsPrimaryCollector(second, first, 18f, 18f));
        Assert.IsTrue(BoundaryCpuRules.IsPrimaryCollector(second, first, 12f, 18f));
        Assert.IsFalse(BoundaryCpuRules.IsPrimaryCollector(first, second, 18f, 12f));
        Assert.IsTrue(BoundaryCpuRules.IsPrimaryCollector(first, -second, 18f, 12f));
    }

    [Test]
    public void LaunchChoiceCanPreferALongerLaneAwayFromTheDefender()
    {
        float contested = BoundaryCpuRules.LaunchCost(2f, 1f, 0f, 2f);
        float open = BoundaryCpuRules.LaunchCost(6f, 1.2f, 0f, 20f);
        Assert.Less(open, contested);
        Assert.Greater(BoundaryCpuRules.LaunchCost(6f, 1.2f, 2f, 20f), open);
    }

    [Test]
    public void AirBrakePlannerRequiresAReachableSurfaceInsideTheJumpArc()
    {
        Vector3 velocity = PlayerMovement.CityAirBrakeVelocity(Vector3.down * 13f);
        Assert.True(BoundaryCpuRules.AirBrakeCanReach(new Vector3(5,-2,0), velocity, -25f, 90f, 12f, out _));
        Assert.False(BoundaryCpuRules.AirBrakeCanReach(new Vector3(45,-2,0), velocity, -25f, 90f, 12f, out _));
        Assert.False(BoundaryCpuRules.AirBrakeCanReach(new Vector3(0,8,0), velocity, -25f, 90f, 12f, out _));
    }

    [Test]
    public void CityPilotBrakesWhenFullPlayerSpeedWouldOvershootANarrowLanding()
    {
        Vector3 fast = Vector3.forward * 23.4f + Vector3.down * 7f;
        Vector3 stick = BoundaryCpuRules.CitySteeringStick(Vector3.forward, 10f, fast, 90f);
        Assert.Less(stick.z, -0.9f);
        Assert.AreEqual(0f, stick.y);
        Assert.Greater(BoundaryCpuRules.CitySteeringStick(Vector3.forward, 10f, Vector3.zero, 90f).z, 0f);
    }

    [Test]
    public void RecoveryUsesCurrentFallSpeedAndWorldGravity()
    {
        Assert.That(BoundaryCpuRules.FallTime(12.5f, 0f, -25f), Is.EqualTo(1f).Within(0.001f));
        float falling = BoundaryCpuRules.FallTime(12.5f, -10f, -25f);
        Assert.That(10f * falling + 12.5f * falling * falling, Is.EqualTo(12.5f).Within(0.001f));
        Assert.Less(falling, 1f);
    }

    [Test]
    public void CityFloorProbeReadsOccupiedStoreyUnderAnOverheadDeck()
    {
        Vector3 floor = new Vector3(800, 0, 800);
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject upper = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            ground.transform.position = floor + Vector3.down * 0.5f;
            upper.transform.position = ground.transform.position + Vector3.up * 6f;
            Physics.SyncTransforms();
            Vector3 root = floor + Vector3.up * PlayerMovement.StandingCenterHeight;
            Assert.IsTrue(Physics.Raycast(root + Vector3.up * BoundaryCpuRules.CityFloorProbeLift,
                Vector3.down, out var selected, 16f));
            Assert.AreEqual(ground.GetComponent<Collider>(), selected.collider);
            Assert.IsTrue(Physics.Raycast(root + Vector3.up * 10f, Vector3.down, out var old, 35f));
            Assert.AreEqual(upper.GetComponent<Collider>(), old.collider);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(ground);
            UnityEngine.Object.DestroyImmediate(upper);
        }
    }

    [Test]
    public void CityPilotPursuesAcrossTheEndGalleryInsteadOfWalkingIntoTheLightwell()
    {
        Vector3 height = Vector3.up * PlayerMovement.StandingCenterHeight;
        Vector3 direction = BoundaryCpuCityRoute.Waypoint(height + Vector3.left * 16.5f,
            height + Vector3.right * 16.5f, 6f, false, Vector3.right, 1f);
        Assert.Greater(direction.z, 0.9f);
        Assert.Less(Mathf.Abs(direction.x), 0.1f);
    }

    [Test]
    public void CityPilotFollowsTheMidLevelJumpLaneToTheNextSector()
    {
        Vector3 height = Vector3.up * PlayerMovement.StandingCenterHeight;
        Vector3 direction = BoundaryCpuCityRoute.Waypoint(height + Vector3.right * 26f,
            height + Vector3.right * 56f, 6f, false, Vector3.forward, -1f);
        Assert.Greater(direction.x, 0.95f);
    }

    [Test]
    public void PracticeDummySkinSelectionIsDeterministicAndUsesSupportedSkins()
    {
        string[] expected = { "beard", "turtle", "sun_ducker" };
        for (int seed = 0; seed < 50; seed++)
        {
            Assert.Contains(BoundaryPracticeDummy.SkinForSeed(seed), expected);
            Assert.AreEqual(BoundaryPracticeDummy.SkinForSeed(seed), BoundaryPracticeDummy.SkinForSeed(seed));
        }
    }

    [Test]
    public void RandomLoadoutsAlwaysContainThreeDistinctEnabledAbilities()
    {
        HashSet<AbilityId> coverage = new HashSet<AbilityId>();
        for (int seed = 0; seed < 500; seed++)
        {
            AbilityId[] loadout = BoundaryCpuRules.RandomLoadout(seed);
            Assert.AreEqual(3, loadout.Length);
            Assert.AreEqual(3, new HashSet<AbilityId>(loadout).Count);
            foreach (AbilityId id in loadout)
            {
                Assert.IsTrue(LoadoutManager.IsSelectable(id));
                coverage.Add(id);
            }
        }
        foreach (AbilityId id in Enum.GetValues(typeof(AbilityId)))
            Assert.AreEqual(LoadoutManager.IsSelectable(id), coverage.Contains(id), id.ToString());
    }

    [Test]
    public void SeedReproducesLoadout()
    {
        CollectionAssert.AreEqual(BoundaryCpuRules.RandomLoadout(42), BoundaryCpuRules.RandomLoadout(42));
    }

    [Test]
    public void LoadoutMaskIgnoresSlotOrder()
    {
        AbilityId[] first = { AbilityId.Dash, AbilityId.Teleport, AbilityId.Slice };
        AbilityId[] second = { AbilityId.Slice, AbilityId.Dash, AbilityId.Teleport };
        Assert.AreEqual(BoundaryCpuRules.LoadoutMask(first), BoundaryCpuRules.LoadoutMask(second));
    }

    [Test]
    public void AimInterceptsCrossingTarget()
    {
        Vector3 target = new Vector3(0f, 0f, 30f);
        Vector3 velocity = Vector3.right * 7f;
        Vector3 aim = BoundaryCpuRules.LeadTarget(Vector3.zero, target, velocity, 40f);
        float flightTime = aim.magnitude / 40f;
        Assert.Less(Vector3.Distance(aim, target + velocity * flightTime), 0.01f);
    }

    [Test]
    public void AimAccountsForChargeWindup()
    {
        Vector3 target = new Vector3(0f, 0f, 20f);
        Vector3 velocity = Vector3.right * 7f;
        Vector3 aim = BoundaryCpuRules.LeadTarget(Vector3.zero, target, velocity,
            ChargeAbility.ProjectileSpeed, ChargeAbility.ChargeSeconds);
        Assert.Less(Vector3.Distance(aim, target + velocity *
            (ChargeAbility.ChargeSeconds + aim.magnitude / ChargeAbility.ProjectileSpeed)), 0.01f);
    }

    [Test]
    public void ImpossibleInterceptStillProducesFiniteBoundedAim()
    {
        Vector3 aim = BoundaryCpuRules.LeadTarget(Vector3.zero, Vector3.forward * 10f,
            Vector3.forward * 70f, 20f);
        Assert.IsFalse(float.IsNaN(aim.z));
        Assert.LessOrEqual(aim.magnitude, 150f);
    }

    [Test]
    public void DodgeDirectionReducesIncomingProjectileDanger()
    {
        float standing = BoundaryCpuRules.MovingThreat(Vector3.zero, Vector3.zero,
            Vector3.forward * 10f, Vector3.back * 20f, 2f, 1f);
        float dodging = BoundaryCpuRules.MovingThreat(Vector3.zero, Vector3.right * 7f,
            Vector3.forward * 10f, Vector3.back * 20f, 2f, 1f);
        Assert.Greater(standing, 0.9f);
        Assert.Less(dodging, standing);
        Assert.AreEqual(0f, BoundaryCpuRules.MovingThreat(Vector3.zero, Vector3.zero,
            Vector3.forward * 10f, Vector3.forward * 20f, 2f, 1f));
    }

    [Test]
    public void RetreatBeginsBeforeRingCollapse()
    {
        Assert.AreEqual(101f, BoundaryCpuRules.SafeRadius(106f, 68f, 30f, 7f));
        Assert.Less(BoundaryCpuRules.SafeRadius(106f, 68f, 6f, 7f), 101f);
        Assert.AreEqual(63f, BoundaryCpuRules.SafeRadius(106f, 68f, 0f, 7f));
    }

    [Test]
    public void CpuVoidUsesCompetitiveHealthRule()
    {
        Assert.IsFalse(BoundaryCpuRules.ShouldUseVoid(100f, 100f, true));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseVoid(50f, 60f, true));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseVoid(100f, 50f, false));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseVoid(100f, 0f, true));
        Assert.IsTrue(BoundaryCpuRules.ShouldUseVoid(61f, 60f, true));
    }

    [Test]
    public void CpuSavesBaseForFallingWithoutANearbyLanding()
    {
        Assert.IsTrue(BoundaryCpuRules.ShouldUseBase(false, false, -5f, false));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseBase(false, false, -5f, false, usedSinceArenaLanding: true));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseBase(false, false, -5f, true));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseBase(false, false, 5f, false));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseBase(true, false, -5f, false));
        Assert.IsFalse(BoundaryCpuRules.ShouldUseBase(false, true, -5f, false));
    }

    [Test]
    public void CpuClosesDistanceAndBreaksOutOfLateralMovement()
    {
        Assert.AreEqual(Vector3.forward, BoundaryCpuRules.CombatHeading(Vector3.forward, 25f, 10f, 1f, 0f, true));
        Assert.Greater(BoundaryCpuRules.CombatHeading(Vector3.forward, 10f, 10f, 1f, 0f, true).x, 0f);
        Assert.AreEqual(Vector3.forward, BoundaryCpuRules.CombatHeading(Vector3.forward, 10f, 10f, 1f, 1f, true));
        Assert.AreEqual(Vector3.back, BoundaryCpuRules.CombatHeading(Vector3.forward, 8f, 10f, 1f, 3f, true));
        Assert.AreEqual(Vector3.zero, BoundaryCpuRules.CombatHeading(Vector3.forward, 10f, 10f, 1f, 3f, true));
        Assert.Less(BoundaryCpuRules.CombatHeading(Vector3.forward, 10f, 10f, 1f, 3.7f, true).x, 0f);
        Assert.AreEqual(Vector3.zero, BoundaryCpuRules.CombatHeading(Vector3.forward, 10f, 10f, 1f, 0f, false));
    }

    [Test]
    public void RandomLoadoutChangesWhenSeedWouldRepeatPreviousTrio()
    {
        int previous = BoundaryCpuRules.LoadoutMask(BoundaryCpuRules.RandomLoadout(42));
        Assert.AreNotEqual(previous, BoundaryCpuRules.LoadoutMask(BoundaryCpuRules.RandomLoadout(42, previous)));
    }

    [Test]
    public void CpuMarkerAloneDoesNotGrantAuthorityWithoutServer()
    {
        GameObject player = new GameObject("CPU authority test");
        try
        {
            PlayerMovement movement = player.AddComponent<PlayerMovement>();
            movement.ConfigureCpuControl();
            Assert.IsTrue(movement.IsCpuControlled);
            Assert.IsFalse(movement.HasSimulationAuthority);
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }
}
