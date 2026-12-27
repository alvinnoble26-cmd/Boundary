using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ColiseumAudioTests
{
    [TestCase(nameof(ColiseumAudio.structureShatter), "sfx_tile_fracture_impact")]
    [TestCase(nameof(ColiseumAudio.debrisScatter), "sfx_medium_chunk_scatter")]
    [TestCase(nameof(ColiseumAudio.debrisImpact), "sfx_hero_slab_land")]
    [TestCase(nameof(ColiseumAudio.echoActivate), "sfx_echo_activate")]
    [TestCase(nameof(ColiseumAudio.echoRecall), "sfx_echo_recall")]
    [TestCase(nameof(ColiseumAudio.echoExpire), "sfx_echo_expire")]
    [TestCase(nameof(ColiseumAudio.wormholeArrival), "sfx_wormhole_arrival")]
    [TestCase(nameof(ColiseumAudio.polePlant), "sfx_magnetar_pole")]
    [TestCase(nameof(ColiseumAudio.poleSurge), "sfx_magnetar_surge")]
    [TestCase(nameof(ColiseumAudio.sliceSwing), "sfx_ability_slice")]
    [TestCase(nameof(ColiseumAudio.gravityWellRelease), "sfx_gravity_well_release")]
    [TestCase(nameof(ColiseumAudio.platformBank), "sfx_spatial_platform_bank")]
    [TestCase(nameof(ColiseumAudio.dwarfCollapse), "sfx_white_dwarf_collapse")]
    [TestCase(nameof(ColiseumAudio.jetCharge), "sfx_accretion_jet_charge")]
    [TestCase(nameof(ColiseumAudio.jetImpact), "sfx_accretion_jet_impact")]
    [TestCase(nameof(ColiseumAudio.dysonScore), "sfx_dyson_score")]
    public void BankLoadsGeneratedClip(string field, string assetName)
    {
        Assert.That(ColiseumAudio.Bank, Is.Not.Null);
        var bank = new SerializedObject(ColiseumAudio.Bank);
        var clip = bank.FindProperty(field).objectReferenceValue as AudioClip;
        Assert.That(clip, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo($"Assets/SFX/{assetName}.mp3"));
        Assert.That(clip.samples, Is.Positive);
        Assert.That(clip.channels, Is.EqualTo(1));
    }

    [Test]
    public void EliminationUsesAMonoImpactWithAShortTail()
    {
        var clip = Resources.Load<AudioClip>("Boundary/DeathImpact");
        Assert.IsNotNull(clip);
        Assert.AreEqual(1, clip.channels);
        Assert.That(clip.length, Is.InRange(1f, 2f));
    }

    [TestCase("DashRush")]
    [TestCase("SliceCut")]
    [TestCase("SliceWave")]
    public void MovementAndSwordCuesAreShortSpatialClips(string name)
    {
        var clip = Resources.Load<AudioClip>("Boundary/" + name);
        Assert.IsNotNull(clip);
        Assert.AreEqual(1, clip.channels);
        Assert.That(clip.length, Is.InRange(.2f, .6f));
    }

    [Test]
    public void JetChargeClipLastsThroughTheFuse()
    {
        Assert.That(ColiseumAudio.Bank.jetCharge.length,
            Is.GreaterThanOrEqualTo(ColiseumCosmicAbility.Lifetime(AbilityId.AccretionJet)));
    }
}
