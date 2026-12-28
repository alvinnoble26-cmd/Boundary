using System.IO;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class CharacterSkinTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    [TestCase("first", "first", 8, 8, true)]
    [TestCase("first", "first", 7, 8, false)]
    [TestCase("first", "second", 8, 8, false)]
    [TestCase("first", null, 8, 8, false)]
    [TestCase(null, null, 8, 8, false)]
    public void SkinSelectionOnlyAcceptsTheCurrentAccountAndEquip(string owner, string active,
        int request, int latest, bool expected)
    {
        var current = typeof(FirebaseManager).GetMethod("CurrentSkinRequest", Static);
        Assert.AreEqual(expected, current.Invoke(null, new object[] { owner, active, request, latest }));
    }

    [Test]
    public void OriginalSkinsRequireTheExactAuthenticatedSeatEntitlement()
    {
        var validate = typeof(ColiseumAdmission).GetMethod("SkinForSeat", Static);
        string[] roster = { "beard|turtle|stripes", "beard|solmolt", "beard|sun_ducker", "beard" };
        object For(int seat, string id, int capacity = 4) =>
            validate.Invoke(null, new object[] { roster, capacity, seat, id });
        Assert.AreEqual("turtle", For(0, "turtle"));
        Assert.AreEqual("solmolt", For(1, "solmolt"));
        Assert.AreEqual("sun_ducker", For(2, "sun_ducker"));
        Assert.AreEqual("beard", For(3, "sun_ducker"));
        Assert.AreEqual("beard", For(0, "solmolt"));
        Assert.AreEqual("beard", For(0, "turtle#epic-1"));
        Assert.AreEqual("beard", For(0, "stripes", 2));
        Assert.AreEqual("beard", For(-1, "turtle"));
    }

    [Test]
    public void AscentLooksUseSignedSeatsAndOnlyConfirmedLocalPracticeInventory()
    {
        var seat = typeof(ColiseumAdmission).GetMethod("LookForSeat", Static);
        string[] roster = { "emote-2", "pose-2", "epic-1", "" };
        for (int i = 0; i < roster.Length; i++)
            Assert.AreEqual(roster[i], seat.Invoke(null, new object[] { roster, 4, i }));
        Assert.AreEqual("", seat.Invoke(null, new object[] { roster, 2, 1 }));
        Assert.AreEqual("", seat.Invoke(null, new object[] { roster, 4, -1 }));
        Assert.AreEqual("pose-1", seat.Invoke(null, new object[] { new[]{"", "pose-1"}, 2, 1 }));
        const string full="rare-1|road-100|road-150|road-200";
        Assert.AreEqual(full,seat.Invoke(null,new object[]{new[]{full,""},2,0}));
        foreach(var malformed in new[]{"trail-2|road-100","emote-1|emote-2","banner-1|missing","road-100|road-5"})
            Assert.AreEqual("",seat.Invoke(null,new object[]{new[]{malformed,""},2,0}));
        var local = typeof(ColiseumAdmission).GetMethod("PracticeLook", Static);
        var type = typeof(AscentCatalog).Assembly.GetType("AscentProgress");
        var account = System.Activator.CreateInstance(type);
        type.GetField("owned").SetValue(account, new[]{"pose-1", "road-10", "invalid"});
        type.GetField("equipped").SetValue(account, "pose-1");
        Assert.AreEqual("pose-1", local.Invoke(null, new object[] { account, true, false }));
        Assert.AreEqual("", local.Invoke(null, new object[] { account, false, false }));
        Assert.AreEqual("", local.Invoke(null, new object[] { account, true, true }));
        Assert.AreEqual("", local.Invoke(null, new object[] { null, true, false }));
        foreach (var rejected in new[]{"emote-1", "road-10", "invalid", ""})
        {
            type.GetField("equipped").SetValue(account, rejected);
            Assert.AreEqual("", local.Invoke(null, new object[] { account, true, false }));
        }
    }

    // EditMode skips MonoBehaviour teardown. The preview worlds are hidden, separate
    // roots and otherwise keep their cameras bound when the next test enters PlayMode.
    internal static void DestroyPreviewTree(GameObject root)
    {
        var release = typeof(SkinPreview3D).GetMethod("OnDestroy", Instance);
        foreach (var preview in root.GetComponentsInChildren<SkinPreview3D>(true))
            release.Invoke(preview, null);
        Object.DestroyImmediate(root);
    }

    [TestCase("Burponaut", 4)]
    [TestCase("Flipshred", 5)]
    [TestCase("Solmolt", 6)]
    public void LocalizedShopMapsProductAndRendersPreview(string name, int index)
    {
        string id = name.ToLowerInvariant();
        string product = "com.alvin.entropy.skin." + id;
        Assert.That(SkinPurchaseManager.IsSupportedProduct(product), Is.True);
        Assert.AreEqual(id, typeof(SkinAssetCatalog).GetMethod("SkinForProduct", Static).Invoke(null, new object[]{product}));
        var root = new GameObject("Skin test canvas", typeof(Canvas));
        var account = new GameObject("Preview account");
        var singleton = typeof(FirebaseManager).GetProperty("I");
        var previous = FirebaseManager.I;
        var prior = RenderTexture.active;
        Texture2D pixels = null;
        try
        {
            var firebase = account.AddComponent<FirebaseManager>();
            singleton.SetValue(null, firebase);
            Assert.IsFalse(firebase.EquipSkinAsync(id).GetAwaiter().GetResult());
            var host = new GameObject("SkinButton");
            host.transform.SetParent(root.transform, false);
            var shop = host.AddComponent<SkinShopUI>();
            typeof(SkinShopUI).GetMethod("Awake", Instance).Invoke(shop, null);
            typeof(SkinShopUI).GetMethod("Refresh", Instance).Invoke(shop, null);
            EZSkinCarousel.EnsureAttached();
            var panel = root.transform.Find("SkinsPanel");
            panel.gameObject.SetActive(true);
            var carousel = panel.GetComponent<EZSkinCarousel>();
            carousel.Focus(index);
            typeof(EZSkinCarousel).GetField("current", Instance).SetValue(carousel, (float)index);
            typeof(EZSkinCarousel).GetMethod("Update", Instance).Invoke(carousel, null);
            var card = (RectTransform)panel.Find(name + "Card");
            Assert.AreEqual(0f, card.anchoredPosition.x);
            Assert.IsFalse(card.Find("EZ Catcher").GetComponent<Image>().raycastTarget);
            var button = card.Find("StateButton").GetComponent<Button>();
            var status = button.GetComponentInChildren<TMP_Text>(true);
            var offer = AscentCatalog.Load().Character(id);
            Assert.Greater(offer.amount, 0);
            Assert.AreEqual($"{offer.amount:N0} SHARDS" +
                (id == "solmolt" ? $"\nFREE AT {50000:N0} T" : ""), status.text);
            Assert.IsTrue(button.IsInteractable());
            var view = card.GetComponentInChildren<SkinPreview3D>(true);
            // EditMode does not run the MonoBehaviour activation callbacks.
            typeof(SkinPreview3D).GetMethod("OnEnable", Instance).Invoke(view, null);
            var camera = (Camera)typeof(SkinPreview3D).GetField("previewCamera", Instance).GetValue(view);
            var pivot = camera.transform.parent.Find("RotatableSkin");
            Assert.NotNull(pivot.Find(id + "/Body/Form"), "The FBX must render, not the Beard fallback.");
            var texture = camera.targetTexture;
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest {destination = texture});
            RenderTexture.active = texture;
            pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
            pixels.Apply();
            string output = System.Environment.GetEnvironmentVariable("ENTROPY_SKIN_PREVIEWS");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, id + "-unity.png"), pixels.EncodeToPNG());
            }
            int visible = 0, magenta = 0;
            foreach (var pixel in pixels.GetPixels32())
            {
                if (pixel.r > 65 || pixel.g > 65 || pixel.b > 85) visible++;
                if (pixel.r > 245 && pixel.g < 12 && pixel.b > 245) magenta++;
            }
            Assert.Greater(visible, texture.width * texture.height / 25);
            Assert.Less(magenta, 50);
            // An unowned card can show a checkout, but cannot grant the skin.
            button.onClick.Invoke();
            Assert.AreNotEqual(id, firebase.SelectedSkin);
            Assert.IsFalse(firebase.EquipSkinAsync(id).GetAwaiter().GetResult());
            var inventory = (System.Collections.Generic.HashSet<string>)typeof(FirebaseManager)
                .GetField("ownedSkins", Instance).GetValue(firebase);
            inventory.Add(id);
            typeof(SkinShopUI).GetMethod("Refresh", Instance).Invoke(shop, null);
            Assert.AreEqual("OWNED", status.text);
            // Simulate a local entitlement without contacting a production account.
            typeof(FirebaseManager).GetMethod("PreviewSkinInEditor", Instance | BindingFlags.Public)
                .Invoke(firebase, new object[]{id});
            typeof(SkinShopUI).GetMethod("Refresh", Instance).Invoke(shop, null);
            Assert.AreEqual(id, firebase.SelectedSkin);
            Assert.AreEqual("EQUIPPED", status.text);
            Assert.IsTrue(firebase.EquipSkinAsync(id).GetAwaiter().GetResult());
        }
        finally
        {
            RenderTexture.active = prior;
            if (pixels) Object.DestroyImmediate(pixels);
            DestroyPreviewTree(root);
            Object.DestroyImmediate(account);
            singleton.SetValue(null, previous);
        }
    }

    [Test]
    public void SwappingAndRedeliveringVisualsPreservesOneBodyAndOriginalColliders()
    {
        var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/Player.prefab"));
        try
        {
            var kit = player.GetComponent<PlayerAbilities>();
            var apply = typeof(PlayerAbilities).GetMethod("ApplySkinVisual", Instance);
            Transform tilt = player.transform.Find("Visual/Tilt");
            int before = player.GetComponentsInChildren<Collider>(true).Length;
            foreach (string id in new[] {"burponaut", "burponaut", "flipshred", "solmolt"})
            {
                apply.Invoke(kit, new object[]{id});
                int visible = 0;
                foreach (Transform child in tilt)
                    if (child.name == "EquippedSkin" && child.gameObject.activeSelf) visible++;
                Assert.AreEqual(1, visible);
                Assert.IsFalse(tilt.Find("Capsule").gameObject.activeSelf);
                Assert.IsFalse(player.transform.Find("eye").gameObject.activeSelf);
                Assert.AreEqual(before, player.GetComponentsInChildren<Collider>(true).Length);
                Assert.IsTrue(tilt.Find("EquippedSkin").GetComponentsInChildren<MeshRenderer>(true).Length > 3);
            }
            apply.Invoke(kit, new object[]{"beard"});
            Assert.IsTrue(tilt.Find("Capsule").gameObject.activeSelf);
            Assert.IsTrue(player.transform.Find("eye").gameObject.activeSelf);
            Assert.IsFalse(tilt.Find("EquippedSkin"));
        }
        finally { Object.DestroyImmediate(player); }
    }

    [TestCase(false, false, 0, 0, 0, 2)]
    [TestCase(true, false, 1, 0, 0, 0)]
    [TestCase(true, true, -1, 1, 0, 1)]
    [TestCase(true, false, -1, 0, 1, 2)]
    [TestCase(true, true, 1, 1, 0, 2)]
    [TestCase(true, false, 1, 0, 1, 0)]
    public void MothUnlocksWithPossessionAndOwnTeamGoals(bool starBall, bool caught, int side,
        int cyan, int orange, int expected)
    {
        var snapshot = new StarMatchState {cyanScore = cyan, orangeScore = orange};
        var result = typeof(PlayerAbilities).GetMethod("WingStage", Static)
            .Invoke(null, new object[] {starBall, caught, side, snapshot});
        Assert.AreEqual(expected, result);
    }
}
