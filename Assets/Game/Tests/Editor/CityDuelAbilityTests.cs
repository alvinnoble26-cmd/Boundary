using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class CityDuelAbilityTests
{
    private bool previousMetropolis;

    [SetUp]
    public void UseLegacyLoadoutRules()
    {
        previousMetropolis = ColiseumMap.PreviousMetropolisFixture;
        ColiseumMap.PreviousMetropolisFixture = true;
    }

    [TearDown]
    public void RestoreMapSelection() => ColiseumMap.PreviousMetropolisFixture = previousMetropolis;

    private static readonly AbilityId[] RetiredIds = { (AbilityId)14, (AbilityId)15, (AbilityId)16 };

    private sealed class TestAbility : IAbility
    {
        public AbilityId Id { get; }
        public float CooldownDuration => 1f;
        public TestAbility(AbilityId id) => Id = id;
        public void Activate() => Assert.Fail("A loadout check must never cast an ability.");
    }

    [Test]
    public void ReservedIdsHaveNoCastRegistrationOrFeedback()
    {
        var root = new GameObject("Ability registry");
        try
        {
            var registry = root.AddComponent<AbilityRegistry>();
            foreach (AbilityId id in RetiredIds)
            {
                Assert.IsFalse(LoadoutManager.IsAbilityEnabled(id));
                registry.Register(new TestAbility(id));
                Assert.IsFalse(registry.TryGet(id, out _));
                Assert.AreEqual(AbilityFeedbackCatalog.Unattributed, AbilityFeedbackCatalog.Get(id));
            }
            registry.Register(new TestAbility(AbilityId.Spider));
            Assert.IsTrue(registry.TryGet(AbilityId.Spider, out _));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SavedLoadoutDropsRetiredIdsAndPreservesSlotOrder()
    {
        var root = new GameObject("Saved loadout");
        try
        {
            var loadout = root.AddComponent<LoadoutManager>();
            loadout.selectedAbilities.AddRange(new[] { RetiredIds[0], AbilityId.Slice, RetiredIds[1] });
            CollectionAssert.AreEqual(new[] { AbilityId.Slice }, loadout.GetSelectedAbilities());
            loadout.Toggle(AbilityId.Dash);
            loadout.Toggle(AbilityId.Spider);
            foreach (AbilityId id in RetiredIds) loadout.Toggle(id);
            CollectionAssert.AreEqual(new[] { AbilityId.Slice, AbilityId.Dash, AbilityId.Spider },
                loadout.GetSelectedAbilities(), "A retired selection cannot evict an equipped ability.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ServerRejectsOldLoadoutWithoutDisturbingEquippedSlots()
    {
        var root = new GameObject("Authoritative loadout");
        root.SetActive(false);
        try
        {
            var registry = root.AddComponent<AbilityRegistry>();
            var player = root.AddComponent<PlayerAbilities>();
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(PlayerAbilities).GetField("registry", instance).SetValue(player, registry);
            MethodInfo apply = typeof(PlayerAbilities).GetMethod("TryApplyAuthoritativeLoadout", instance);
            var original = new[] { AbilityId.Base, AbilityId.Dash, AbilityId.Spider };
            foreach (AbilityId id in original) registry.Register(new TestAbility(id));
            Assert.IsTrue((bool)apply.Invoke(player, new object[] { original }));
            foreach (AbilityId id in RetiredIds)
            {
                var stale = new[] { AbilityId.Slice, id, AbilityId.Teleport };
                registry.Register(new TestAbility(AbilityId.Slice));
                registry.Register(new TestAbility(AbilityId.Teleport));
                Assert.IsFalse((bool)apply.Invoke(player, new object[] { stale }));
                Assert.IsFalse(player.HasEquippedAbility(id));
            }
            foreach (AbilityId id in original) Assert.IsTrue(player.HasEquippedAbility(id));
        }
        finally { Object.DestroyImmediate(root); }
    }
}
