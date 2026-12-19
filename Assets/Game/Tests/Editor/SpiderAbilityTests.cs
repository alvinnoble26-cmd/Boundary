using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SpiderAbilityTests
{
    private const float TestWorldOffset = 10000f;
    private readonly List<GameObject> objects = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        for (int index = 0; index < objects.Count; index++)
            if (objects[index] != null)
                Object.DestroyImmediate(objects[index]);
        objects.Clear();
    }

    [Test]
    public void SurfaceRecoil_IsTwicePreviousStrengthAcrossRange()
    {
        foreach (float distance in new[] { 0f, 8f, SpiderAbility.MaximumRange })
        {
            float previousStrength = Mathf.Lerp(4f, 18f,
                1f - distance / SpiderAbility.MaximumRange) * 3f;
            Assert.That(SpiderAbility.CalculateSurfaceRecoil(Vector3.back, distance).z,
                Is.EqualTo(-previousStrength * 2f).Within(0.001f));
        }
        Assert.That(SpiderAbility.MaximumSurfaceRecoil, Is.EqualTo(108f));
    }

    [Test]
    public void BlackHolePush_UsesMaximumDoubledForceAlongAim()
    {
        Assert.That(SpiderAbility.CalculateBlackHolePush(Vector3.forward * 5f),
            Is.EqualTo(Vector3.forward * 108f));
        Assert.That(SpiderAbility.CalculateBlackHolePush(Vector3.zero), Is.EqualTo(Vector3.zero));
        Assert.That(SpiderAbility.StrikeExtensionAt(SpiderAbility.StrikeExtendSeconds), Is.EqualTo(1f));
    }

    [Test]
    public void MaximumReachIsSixteenUnits()
    {
        Assert.AreEqual(16f, SpiderAbility.MaximumRange, 0.001f);
    }

    [Test]
    public void ClawSweepHitsPlayerColliderWithinSixUnitClawWidth()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CapsuleCollider target = CreateTarget(new Vector3(TestWorldOffset + 3.25f, 0f, 4f));
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out RaycastHit hit);

        Assert.IsTrue(found);
        Assert.AreSame(target, hit.collider);
    }

    [Test]
    public void FlatClawSweepHitsPlayerColliderOnItsPlane()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CapsuleCollider target = CreateTarget(new Vector3(TestWorldOffset, 0f, 4f));
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out RaycastHit hit);

        Assert.IsTrue(found);
        Assert.AreSame(target, hit.collider);
    }

    [Test]
    public void ClawSweepHitsPlayerColliderAlongVisibleClawShellThickness()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CapsuleCollider target = CreateTarget(new Vector3(TestWorldOffset + 2.85f, 0.2f, 4f));
        target.radius = 0.08f;
        target.height = 0.2f;
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out RaycastHit hit);

        Assert.IsTrue(found);
        Assert.AreSame(target, hit.collider);
    }

    [Test]
    public void ClawSweepHitsPlayerColliderAtForwardProngTip()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CapsuleCollider target = CreateTarget(new Vector3(TestWorldOffset, 0f, 14f));
        target.radius = 0.08f;
        target.height = 0.2f;
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out RaycastHit hit);

        Assert.IsTrue(found);
        Assert.AreSame(target, hit.collider);
    }

    [Test]
    public void TentacleContactHitsOpponentTouchingOuterClawProngAwayFromAim()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CapsuleCollider target = CreateTarget(new Vector3(TestWorldOffset - 1.5f, 0f, 4.48f));
        target.radius = 0.08f;
        target.height = 0.2f;
        Physics.SyncTransforms();

        Collider[] overlaps = new Collider[64];
        RaycastHit[] sweepHits = new RaycastHit[32];
        bool found = SpiderAbility.TryFindTentacleContact(origin, Vector3.forward, 0f, 4f,
            0, null, overlaps, sweepHits, out Collider hitCollider, out _, out _);

        Assert.IsTrue(found);
        Assert.AreSame(target, hitCollider);
    }

    [Test]
    public void ClawSweepKeepsWallsInFrontOfPlayerAsNearestHit()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        BoxCollider wall = CreateWall(new Vector3(TestWorldOffset, 0f, 2f));
        CreateTarget(new Vector3(TestWorldOffset, 0f, 4f));
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out RaycastHit hit);

        Assert.IsTrue(found);
        Assert.AreSame(wall, hit.collider);
    }

    [Test]
    public void ClawSweepDoesNotHitPlayerOutsideClawBounds()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0f, 0f);
        CreateTarget(new Vector3(TestWorldOffset + 3.6f, 1.6f, 4f));
        Physics.SyncTransforms();

        RaycastHit[] hits = new RaycastHit[16];
        bool found = SpiderAbility.TryFindClawHit(origin, Vector3.forward, null, hits,
            out _);

        Assert.IsFalse(found);
    }

    [Test]
    public void StrikeActivatesOnlyItsAssignedTentacleOrTentacles()
    {
        Assert.AreEqual(1 << 0, SpiderAbility.TentacleMaskForStrike(1));
        Assert.AreEqual(1 << 1, SpiderAbility.TentacleMaskForStrike(2));
        Assert.AreEqual((1 << 2) | (1 << 3), SpiderAbility.TentacleMaskForStrike(3));
        Assert.AreEqual(0, SpiderAbility.TentacleMaskForStrike(4));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void AnimatedStrikeHitsUpperBodyWithActualPlayerPrefab(int tentacleIndex)
    {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/Player.prefab");
        GameObject caster = Object.Instantiate(prefab);
        GameObject target = Object.Instantiate(prefab);
        objects.Add(caster);
        objects.Add(target);
        // Awake scales the runtime player; EditMode does not run PlayerMovement.Awake.
        caster.transform.localScale = Vector3.one * PlayerMovement.CharacterScale;
        target.transform.localScale = Vector3.one * PlayerMovement.CharacterScale;
        caster.transform.position = new Vector3(TestWorldOffset, 0f, 0f);
        target.transform.position = caster.transform.position + Vector3.forward * 4f;
        SpiderAbility spider = caster.AddComponent<SpiderAbility>();
        Vector3 origin = spider.GetStrikeOrigin(tentacleIndex);
        Physics.SyncTransforms();
        RaycastHit[] hits = new RaycastHit[32];
        Collider[] overlaps = new Collider[64];
        Assert.IsTrue(SpiderAbility.TryFindStrikeHit(origin, Vector3.forward,
            caster.transform, hits, out RaycastHit initialHit));
        float distance = Mathf.Min(SpiderAbility.MaximumRange,
            initialHit.distance + SpiderAbility.ClawForwardContactExtent);

        bool contacted = false;
        float previousDistance = 0f;
        for (int frame = 1; frame <= 34; frame++)
        {
            float activeDistance = distance * SpiderAbility.StrikeExtensionAt(frame / 60f);
            if (SpiderAbility.TryFindTentacleContact(origin, Vector3.forward,
                previousDistance, activeDistance, tentacleIndex, caster.transform,
                overlaps, hits, out Collider contact, out _, out _))
            {
                Assert.AreSame(target.transform, contact.transform.root);
                contacted = true;
                break;
            }
            previousDistance = activeDistance;
        }
        Assert.IsTrue(contacted, "Visible upper-body strike must reach the player's damage collider.");
    }

    [TestCase(0f, 4f)]
    [TestCase(3.8f, 4f)]
    public void PlayerHitRadiusCoversOuterProngAtUpperBodyHeight(float previousDistance, float distance)
    {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/Player.prefab");
        GameObject target = Object.Instantiate(prefab);
        objects.Add(target);
        target.transform.localScale = Vector3.one * PlayerMovement.CharacterScale;
        Vector3 origin = new Vector3(TestWorldOffset, 0.91f, 0f);
        target.transform.position = new Vector3(TestWorldOffset - 1.5f, 0f, 4.48f);
        Physics.SyncTransforms();

        Assert.IsTrue(SpiderAbility.TryFindTentacleContact(origin, Vector3.forward,
            previousDistance, distance, 0, null, new Collider[64], new RaycastHit[32],
            out Collider contact, out _, out _));
        Assert.AreSame(target.transform, contact.transform.root);
    }

    [Test]
    public void PlayerHitRadiusDoesNotInflateSceneryContacts()
    {
        Vector3 origin = new Vector3(TestWorldOffset, 0.91f, 0f);
        CreateTarget(new Vector3(TestWorldOffset, -0.5f, 2f));
        Physics.SyncTransforms();

        Assert.IsFalse(SpiderAbility.TryFindTentacleContact(origin, Vector3.forward,
            0f, 4f, 0, null, new Collider[64], new RaycastHit[32], out _, out _, out _));
    }

    private CapsuleCollider CreateTarget(Vector3 position)
    {
        GameObject target = new GameObject("Spider strike test target");
        objects.Add(target);
        target.transform.position = position;
        return target.AddComponent<CapsuleCollider>();
    }

    private BoxCollider CreateWall(Vector3 position)
    {
        GameObject wall = new GameObject("Spider strike test wall");
        objects.Add(wall);
        wall.transform.position = position;
        BoxCollider collider = wall.AddComponent<BoxCollider>();
        collider.size = new Vector3(2f, 2f, 0.2f);
        return collider;
    }
}
