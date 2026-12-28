using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class StripesSkinTests
{
    [Test]
    public void FirstIgnitionCatalogIncludesTrailThemeAndRematerialization()
    {
        var catalog = SkinAssetCatalog.Load();
        Assert.NotNull(catalog);
        var feat = typeof(SkinAssetCatalog).GetField("tutorialFeat",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(catalog) as SkinAssetCatalog.FeatCosmetics;
        Assert.NotNull(feat);
        Assert.AreEqual("first_ignition", feat.id);
        Assert.Greater(feat.trailStart.a, 0f);
        Assert.AreEqual(0f, feat.trailEnd.a);
        Assert.Greater(feat.dysonRim.b, feat.dysonRim.r);
        var shader = Resources.Load<Shader>("Boundary/AlienAssembly");
        Assert.NotNull(shader);
        int accent = shader.FindPropertyIndex("_Accent");
        Assert.GreaterOrEqual(accent, 0);
    }

    [Test]
    public void MaterialUsesRequestedTextureAndIsIncludedInRuntimeCatalog()
    {
        SkinAssetCatalog catalog = SkinAssetCatalog.Load();
        Assert.That(catalog, Is.Not.Null);
        Assert.That(catalog.stripesBodyMaterial, Is.Not.Null);
        Texture expected = AssetDatabase.LoadAssetAtPath<Texture2D>(
            "Assets/Items/Models & Prefabs/GameElements/Decimate/Grid Master/Textures/GM-Grid-05.png");
        Assert.That(catalog.stripesBodyMaterial.mainTexture, Is.SameAs(expected));
        Assert.That(catalog.stripesBodyMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
        Assert.That(catalog.stripesBodyMaterial.color, Is.EqualTo(Color.white));
    }

    [TestCase("com.alvin.entropy.skin.stripes", true)]
    [TestCase("com.alvin.entropy.skin.sunducker", true)]
    [TestCase("com.alvin.entropy.skin.turtle", true)]
    [TestCase("unknown", false)]
    public void PurchaseCatalogRecognizesOnlySupportedProducts(string product, bool supported)
    {
        Assert.That(SkinPurchaseManager.IsSupportedProduct(product), Is.EqualTo(supported));
    }

    [Test]
    public void SkinNormalizersPreserveStripesAndExistingIds()
    {
        foreach (System.Type type in new[] { typeof(FirebaseManager), typeof(PlayerAbilities) })
        {
            MethodInfo normalize = type.GetMethod("NormalizeSkinId", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string id in new[] { "stripes", "beard", "sun_ducker", "turtle", "burponaut", "flipshred", "solmolt" })
                Assert.That(normalize.Invoke(null, new object[] { id }), Is.EqualTo(id));
            Assert.That(normalize.Invoke(null, new object[] { "invalid" }), Is.EqualTo("beard"));
        }
    }

    [Test]
    public void ShopContainsStripesWithPriceAndRendersItsRotatablePreview()
    {
        GameObject canvasHost = new GameObject("Stripes shop test", typeof(Canvas));
        Texture2D frame = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            GameObject host = new GameObject("SkinButton");
            host.transform.SetParent(canvasHost.transform, false);
            SkinShopUI shop = host.AddComponent<SkinShopUI>();
            typeof(SkinShopUI).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(shop, null);
            Transform card = canvasHost.transform.Find("SkinsPanel/StripesCard");
            Assert.That(card, Is.Not.Null);
            typeof(SkinShopUI).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(shop, null);
            TMPro.TMP_Text state = card.Find("StateButton").GetComponentInChildren<TMPro.TMP_Text>(true);
            Assert.That(state.text, Is.EqualTo($"{AscentCatalog.Load().Character("stripes").amount:N0} SHARDS"));
            Assert.That(card.Find("Preview/Live3DPreview").GetComponent<SkinPreview3D>(), Is.Not.Null);
            foreach (Camera camera in Resources.FindObjectsOfTypeAll<Camera>())
            {
                if (camera.transform.parent == null || camera.transform.parent.name != "SkinPreviewWorld_stripes")
                    continue;
                var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest {
                    destination = camera.targetTexture
                };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = camera.targetTexture;
                frame = new Texture2D(384, 512, TextureFormat.RGB24, false);
                frame.ReadPixels(new Rect(0, 0, 384, 512), 0, 0);
                frame.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    "Boundary-Stripes-preview.png"), frame.EncodeToPNG());
                Assert.That(camera.targetTexture.IsCreated(), Is.True);
                break;
            }
            Assert.That(frame, Is.Not.Null);
        }
        finally
        {
            RenderTexture.active = previous;
            CharacterSkinTests.DestroyPreviewTree(canvasHost);
            if (frame != null) Object.DestroyImmediate(frame);
        }
    }

    [Test]
    public void StyledCarouselIncludesStripesAndAllowsItsActualButtonToEquip()
    {
        GameObject canvasHost = new GameObject("Stripes carousel test", typeof(Canvas));
        GameObject firebaseHost = new GameObject("Stripes editor preview account");
        FirebaseManager previous = FirebaseManager.I;
        PropertyInfo singleton = typeof(FirebaseManager).GetProperty("I");
        try
        {
            FirebaseManager firebase = firebaseHost.AddComponent<FirebaseManager>();
            singleton.SetValue(null, firebase);
            GameObject host = new GameObject("SkinButton");
            host.transform.SetParent(canvasHost.transform, false);
            SkinShopUI shop = host.AddComponent<SkinShopUI>();
            typeof(SkinShopUI).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(shop, null);
            typeof(SkinShopUI).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(shop, null);
            EZSkinCarousel.EnsureAttached();
            Transform panel = canvasHost.transform.Find("SkinsPanel");
            EZSkinCarousel carousel = panel.GetComponent<EZSkinCarousel>();
            Assert.That(carousel, Is.Not.Null);
            RectTransform stripes = (RectTransform)panel.Find("StripesCard");
            Assert.That(EZSkinCarousel.Owns(stripes), Is.True,
                "All seven cards must be managed by the styling carousel.");
            int dots = 0;
            foreach (Transform child in panel) if (child.name == "EZ Dot") dots++;
            Assert.That(dots, Is.EqualTo(7));
            carousel.Focus(3);
            typeof(EZSkinCarousel).GetField("current", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(carousel, 3f);
            typeof(EZSkinCarousel).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(carousel, null);
            Assert.That(stripes.anchoredPosition.x, Is.EqualTo(0f));
            Assert.That(stripes.GetComponent<CanvasGroup>().interactable, Is.True);
            Assert.That(stripes.Find("EZ Catcher").GetComponent<UnityEngine.UI.Image>().raycastTarget,
                Is.False, "Focused card must pass pointer input through to its price/equip button.");
            UnityEngine.UI.Button button = stripes.Find("StateButton").GetComponent<UnityEngine.UI.Button>();
            Assert.That(button.IsInteractable(), Is.True);
            button.onClick.Invoke();
            Assert.That(firebase.OwnsStripes, Is.False, "Opening checkout must not grant the skin.");
            Assert.That(firebase.SelectedSkin, Is.Not.EqualTo("stripes"));
            firebase.PreviewStripesInEditor();
            typeof(SkinShopUI).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(shop, null);
            Assert.That(firebase.SelectedSkin, Is.EqualTo("stripes"));
            Assert.That(button.GetComponentInChildren<TMPro.TMP_Text>(true).text, Is.EqualTo("EQUIPPED"));
            panel.Find("SkinPrev").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That(typeof(EZSkinCarousel).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(carousel), Is.EqualTo(2));
        }
        finally
        {
            CharacterSkinTests.DestroyPreviewTree(canvasHost);
            Object.DestroyImmediate(firebaseHost);
            singleton.SetValue(null, previous);
        }
    }

    [Test]
    public void UnownedSkinCannotBeEquippedAndEditorPreviewDoesNotPersistPurchase()
    {
        GameObject host = new GameObject("Stripes ownership test");
        try
        {
            FirebaseManager firebase = host.AddComponent<FirebaseManager>();
            Assert.That(firebase.OwnsStripes, Is.False);
            Assert.That(firebase.EquipSkinAsync("stripes").GetAwaiter().GetResult(), Is.False);
            firebase.PreviewStripesInEditor();
            Assert.That(firebase.SelectedSkin, Is.EqualTo("stripes"));
            Assert.That(firebase.EquipSkinAsync("stripes").GetAwaiter().GetResult(), Is.True);
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test]
    public void PlayerUsesTextureAndRestoresDefaultWhenSwitchingBack()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/Player.prefab");
        GameObject player = Object.Instantiate(prefab);
        try
        {
            PlayerAbilities abilities = player.GetComponent<PlayerAbilities>();
            Renderer body = player.transform.Find("Visual/Tilt/Capsule").GetComponent<Renderer>();
            Material original = body.sharedMaterial;
            MethodInfo apply = typeof(PlayerAbilities).GetMethod("ApplySkinVisual",
                BindingFlags.Instance | BindingFlags.NonPublic);
            apply.Invoke(abilities, new object[] { "stripes" });
            Assert.That(body.gameObject.activeSelf, Is.True);
            Assert.That(body.sharedMaterial, Is.EqualTo(SkinAssetCatalog.Load().stripesBodyMaterial));
            apply.Invoke(abilities, new object[] { "beard" });
            Assert.That(body.sharedMaterial, Is.EqualTo(original));
            Assert.That(player.transform.Find("eye").gameObject.activeSelf, Is.True);
        }
        finally { Object.DestroyImmediate(player); }
    }
}
