using NUnit.Framework;
using UnityEngine;

public sealed class BullseyeAbilityTests
{
    [Test]
    public void UsesRequestedCooldownAndDamageBands()
    {
        Assert.That(BullseyeAbility.CooldownSeconds, Is.EqualTo(2f));
        // Bands are normalized against BullseyeAbility.TargetRadius (the ring's own drawn
        // radius) as of the fix that made hit detection match the on-screen reticle -
        // CenterRadius=0.30, RingRadius=1.0 (previously 0.60/3.0 when this was normalized
        // against whichever collider the shot happened to hit instead of a fixed target).
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(0f), Is.EqualTo(12f));
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(0.30f), Is.EqualTo(12f));
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(0.31f), Is.EqualTo(7f));
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(1f), Is.EqualTo(7f));
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(1.01f), Is.Zero);
    }

    [Test]
    public void TargetOffsetNormalizesAgainstFixedTargetRadius()
    {
        // NormalizedTargetOffset now scores against a caller-supplied centre/radius (the
        // ring's own centre and drawn radius) instead of the struck collider's bounds, so
        // the result depends on the shot alone, not on which of the player's several
        // overlapping colliders happened to be hit.
        Vector3 targetCenter = Vector3.zero;
        const float targetRadius = 2f;
        Assert.That(BullseyeAbility.NormalizedTargetOffset(
                new Vector3(0f, 1f, -1f), targetCenter, targetRadius, Vector3.forward),
            Is.EqualTo(0.5f).Within(0.001f));
    }

    [Test]
    public void TargetCenterTracksScaledPlayerGeometry()
    {
        Vector3 playerPosition = new Vector3(2f, 3f, 4f);
        Assert.That(BullseyeAbility.TargetCenter(playerPosition), Is.EqualTo(
            playerPosition + Vector3.up *
            PlayerMovement.ScaleDistance(BullseyeAbility.TargetCenterHeight)));
    }

    [Test]
    public void ReticleCancelsPlayerRootScaleSoWorldRadiusMatchesHitRadius()
    {
        float localCompensation = BullseyeTargetPresentation.SafeReciprocal(
            PlayerMovement.CharacterScale);
        float renderedWorldRadius = BullseyeTargetPresentation.OuterRingRadius *
            localCompensation * PlayerMovement.CharacterScale;
        Assert.That(renderedWorldRadius, Is.EqualTo(BullseyeAbility.TargetRadius).Within(0.001f));
    }

    [Test]
    public void InnerRingMatchesCenterDamageBoundary()
    {
        Assert.That(BullseyeTargetPresentation.InnerRingRadius,
            Is.EqualTo(BullseyeAbility.TargetRadius * BullseyeAbility.CenterRadius)
                .Within(0.001f));
        Assert.That(BullseyeAbility.DamageForNormalizedTargetOffset(
            BullseyeTargetPresentation.InnerRingRadius / BullseyeAbility.TargetRadius),
            Is.EqualTo(BullseyeAbility.CenterDamage));
    }

    [TestCase(5f)]
    [TestCase(30f)]
    [TestCase(100f)]
    [TestCase(250f)]
    public void AimingAtHighlightedBodyCenterDealsTwelveAtAnyDistance(float distance)
    {
        Vector3 player = new Vector3(0f, 0f, distance);
        Vector3 origin = new Vector3(0f, 1.6f, 0f);
        Vector3 direction = (player - origin).normalized;
        Assert.That(BullseyeAbility.DamageForAim(origin, direction, player, out bool center),
            Is.EqualTo(12f));
        Assert.That(center, Is.True);
        // The old raised-circle rule downgraded this visibly centered body shot.
        Assert.That(BullseyeAbility.NormalizedTargetOffset(origin,
            BullseyeAbility.TargetCenter(player), BullseyeAbility.TargetRadius, direction),
            Is.GreaterThan(BullseyeAbility.CenterRadius));
    }

    [TestCase(0.9f)]
    [TestCase(0f)]
    [TestCase(-0.9f)]
    public void UpperTorsoAndLowerBodyAreInsideTheHighlightedCenter(float height)
    {
        Vector3 player = Vector3.forward * 100f;
        Vector3 origin = Vector3.up * height;
        Assert.That(BullseyeAbility.DamageForAim(origin, Vector3.forward, player, out bool center),
            Is.EqualTo(12f));
        Assert.That(center, Is.True);
    }

    [TestCase(0.64f, 12f, true)]
    [TestCase(0.7f, 7f, false)]
    [TestCase(1.4f, 7f, false)]
    [TestCase(4f, 0f, false)]
    public void BodyEdgeOuterRingAndMissRemainDistinct(float horizontalOffset, float damage, bool center)
    {
        Vector3 player = Vector3.forward * 100f;
        Assert.That(BullseyeAbility.DamageForAim(Vector3.right * horizontalOffset,
            Vector3.forward, player, out bool actualCenter), Is.EqualTo(damage));
        Assert.That(actualCenter, Is.EqualTo(center));
    }

    [Test]
    public void OriginalRingCenterStillDealsCenterDamage()
    {
        Vector3 player = Vector3.forward * 100f;
        Vector3 origin = Vector3.up * 1.6f;
        Assert.That(BullseyeAbility.DamageForAim(origin,
            BullseyeAbility.TargetCenter(player) - origin, player, out bool center), Is.EqualTo(12f));
        Assert.That(center, Is.True);
    }

    [Test]
    public void AimRejectsTargetBehindShooterAndInvalidDirection()
    {
        Assert.That(BullseyeAbility.DamageForAim(Vector3.zero, Vector3.forward,
            Vector3.back * 30f, out _), Is.Zero);
        Assert.That(BullseyeAbility.DamageForAim(Vector3.zero, Vector3.zero,
            Vector3.forward * 30f, out _), Is.Zero);
        Assert.That(BullseyeAbility.DamageForAim(Vector3.zero, new Vector3(float.NaN, 0f, 1f),
            Vector3.forward * 30f, out _), Is.Zero);
    }

    [Test]
    public void ConfirmedCenterBranchCallsDragonAndOuterRingBranchDoesNot()
    {
        // Guard the explicit confirmed-hit route: generic health-drop audio is
        // intentionally disabled for Bullseye, so it cannot deliver this cue.
        string source = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath,
            "Game/Scripts/AbilitiesRegistry/PlayerAbilities.cs"));
        int start = source.IndexOf("private void NotifyBullseyeAttacker(", System.StringComparison.Ordinal);
        int end = source.IndexOf("private void PlayBullseyeAttackerImpact(", start,
            System.StringComparison.Ordinal);
        string confirmed = source.Substring(start, end - start);
        int centerStart = confirmed.IndexOf("if (centerHit)", System.StringComparison.Ordinal);
        int ringStart = confirmed.IndexOf("else", centerStart, System.StringComparison.Ordinal);
        string center = confirmed.Substring(centerStart, ringStart - centerStart);
        string ring = confirmed.Substring(ringStart);
        StringAssert.Contains("AbilitySfx.PlayBullseyeCenterDealt();", center);
        StringAssert.DoesNotContain("PlayBullseyeCenterDealt", ring);
        StringAssert.Contains("bullseyeRingHitClip", ring);
        Assert.That(confirmed.Split(new[] { "AbilitySfx.PlayBullseyeCenterDealt();" },
            System.StringSplitOptions.None).Length - 1, Is.EqualTo(1));
    }

    [TestCase("bullseyeThrowClip", "BullseyeKnifeThrow.wav")]
    [TestCase("bullseyeDragonHitClip", "BullseyeDragonHit.mp3")]
    public void PlayerPrefabReferencesTheAuthoredClip(string field, string filename)
    {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/Player.prefab");
        var serialized = new UnityEditor.SerializedObject(prefab.GetComponent<PlayerAbilities>());
        AudioClip expected = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Game/Audio/Abilities/Bullseye/" + filename);
        Assert.That(expected, Is.Not.Null);
        Assert.That(serialized.FindProperty(field).objectReferenceValue,
            Is.EqualTo(expected));
    }

    [Test]
    public void KnifeTipFacesItsTravelDirection()
    {
        Vector3 direction = new Vector3(0.2f, 0.35f, 0.9f).normalized;
        Quaternion rotation = BullseyeAbility.KnifeRotationForDirection(direction);

        Assert.That(Vector3.Angle(rotation * Vector3.up, direction), Is.LessThan(0.001f));
    }

    [Test]
    public void CrosshairShotStartsAtCameraAndPassesThroughCrosshairAimPoint()
    {
        Vector3 cameraPosition = new Vector3(0f, 1.6f, 0f);
        Vector3 cameraForward = new Vector3(0.1f, -0.05f, 1f).normalized;
        Vector3 handPosition = new Vector3(0.55f, 1.1f, 0.7f);
        Vector3 aimPoint = cameraPosition + cameraForward * 30f;

        BullseyeAbility.ResolveCrosshairShot(cameraPosition, cameraForward,
            handPosition, Vector3.forward, out Vector3 origin, out Vector3 direction);

        Assert.That(origin, Is.EqualTo(cameraPosition));
        Assert.That(Vector3.Cross(aimPoint - origin, direction).magnitude,
            Is.LessThan(0.0001f));
    }

    [Test]
    public void CrosshairShotDoesNotUseOffsetHandOrigin()
    {
        Vector3 cameraPosition = new Vector3(0f, 1.6f, 0f);
        Vector3 handPosition = new Vector3(0.55f, 1.1f, 0.7f);

        BullseyeAbility.ResolveCrosshairShot(cameraPosition, Vector3.forward,
            handPosition, Vector3.forward, out Vector3 origin, out _);

        Assert.That(origin, Is.Not.EqualTo(handPosition));
        Assert.That(origin, Is.EqualTo(cameraPosition));
    }
}
