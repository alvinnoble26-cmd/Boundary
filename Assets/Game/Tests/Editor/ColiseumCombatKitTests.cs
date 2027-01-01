#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ColiseumCombatKitTests
{
    [TestCase(AbilityId.Magnetar, 4f)]
    [TestCase(AbilityId.AccretionJet, 3f)]
    public void CosmicFieldCooldownMatchesTuning(AbilityId id, float seconds)
    {
        var ability = ColiseumCosmicAbility.Tactical.Single(entry => entry.Id == id);
        Assert.That(ability.CooldownDuration, Is.EqualTo(seconds));
    }

    [Test]
    public void CosmicFieldRadiiCoverTheirExpandedEdges()
    {
        Assert.That(ColiseumCosmicAbility.MagnetarHitRadius, Is.EqualTo(8f));
        Vector3 end = Vector3.forward * 20f;
        Assert.LessOrEqual(CosmicFieldRules.SegmentDistance(end + Vector3.forward*8f, Vector3.zero, end),
            ColiseumCosmicAbility.MagnetarHitRadius);
        Assert.Greater(CosmicFieldRules.SegmentDistance(end*.5f + Vector3.right*8.01f, Vector3.zero, end),
            ColiseumCosmicAbility.MagnetarHitRadius);
        Assert.That(ColiseumCosmicAbility.MagnetarStarRadius, Is.EqualTo(8.4f));
        Assert.That(CityFractureRules.JetRadius, Is.EqualTo(10f));
        Assert.That(CityFractureRules.IsInsideJetRadius(new Vector3(10f, 30f, 0f)), Is.True);
        Assert.That(CityFractureRules.IsInsideJetRadius(new Vector3(10.01f, 30f, 0f)), Is.False);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Jet, new Vector3(9f, 30f, 0f),
            Vector3.down, 0f), Is.GreaterThan(0f));
    }

    [Test]
    public void ThreePermanentMovesAndTenDistinctTacticals()
    {
        Assert.That(ColiseumMap.Selected, Is.True);
        var all = (AbilityId[])Enum.GetValues(typeof(AbilityId));
        Assert.That(all.Where(LoadoutManager.IsBaseMove), Is.EquivalentTo(
            new[] { AbilityId.Dash, AbilityId.Grapple, AbilityId.Slice }));
        Assert.That(all.Count(LoadoutManager.IsSelectable), Is.EqualTo(10));
        Assert.That(LoadoutManager.IsSelectable(AbilityId.RepelThrow), Is.False);
        Assert.That(LoadoutManager.IsSelectable(AbilityId.Echo), Is.True);
        Assert.That(LoadoutManager.IsSelectable(AbilityId.Charge), Is.True);
        Assert.That(LoadoutManager.IsSelectable(AbilityId.WhiteDwarf), Is.False);
        Assert.That((int)AbilityId.Echo, Is.EqualTo(24));
        Assert.That((int)AbilityId.WhiteDwarf, Is.EqualTo(23));
        Assert.That((int)AbilityId.Charge, Is.EqualTo(10));
        Assert.That((int)AbilityId.Pulsar, Is.EqualTo(17));
        Assert.That((int)AbilityId.AccretionJet, Is.EqualTo(22));
        Assert.That(LoadoutManager.IsSelectable(AbilityId.Bullseye), Is.False);
        Assert.That(LoadoutManager.IsSelectable(AbilityId.Spider), Is.False);
    }

    [Test]
    public void ColiseumFiltersCachedLegacySlotsWithoutRewritingThem()
    {
        var root = new GameObject("Loadout test");
        try
        {
            var loadout = root.AddComponent<LoadoutManager>();
            loadout.selectedAbilities.AddRange(new[] { AbilityId.Slice, AbilityId.Spider, AbilityId.WhiteDwarf, AbilityId.BlackThrow });
            Assert.That(loadout.GetSelectedAbilities(), Is.EqualTo(new[] { AbilityId.BlackThrow }));
            loadout.Toggle(AbilityId.Pulsar);
            Assert.That(loadout.IsSelected(AbilityId.Pulsar), Is.False);
            loadout.Clear();
            Assert.That(loadout.GetSelectedAbilities(), Is.Empty);
            Assert.That(loadout.selectedAbilities, Has.Count.EqualTo(4));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [Test]
    public void ActualPlayerPrefabRetainsLegacyDashTuning()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
        var dash = prefab.GetComponent<DashAbility>();
        Assert.That(new SerializedObject(dash).FindProperty("duration").floatValue, Is.EqualTo(0.38f).Within(0.001f));
    }
}
#endif
