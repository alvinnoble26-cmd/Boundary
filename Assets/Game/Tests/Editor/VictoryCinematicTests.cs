using System.Reflection;
using NUnit.Framework;
using UnityEngine;


public sealed class VictoryCinematicTests
{
    private static MethodInfo AccentPath => typeof(GameManager).Assembly.GetType("VictoryCinematic")
        .GetMethod("AccentPath", BindingFlags.Static | BindingFlags.NonPublic);

    [TestCase(1136,640,2)]
    [TestCase(2556,1179,3)]
    [TestCase(2048,1536,2)]
    public void OnlyTheOnlineRightNameplateReservesTheNativeReportButton(int width, int height, int pixelsPerPoint)
    {
        var anchor = typeof(GameManager).Assembly.GetType("VictoryCinematic")
            .GetMethod("AnchorNameplate", BindingFlags.Static | BindingFlags.NonPublic);
        var plate = new GameObject("Nameplate",typeof(RectTransform)).GetComponent<RectTransform>();
        try
        {
            float Inset(bool right, bool report)
            {
                anchor.Invoke(null,new object[]{plate,right,report,new Vector2(width,height)});
                return Mathf.Abs(plate.anchoredPosition.x);
            }
            float normal = Inset(false,false);
            Assert.AreEqual(normal,Inset(false,true));
            Assert.AreEqual(normal,Inset(true,false));
            float online = Inset(true,true);
            Assert.Greater(online,52 * pixelsPerPoint);
            Assert.Less(online + 428 * plate.localScale.x,width * .5f);
            Assert.Less(64 * plate.localScale.y,height * .08f);
        }
        finally { Object.DestroyImmediate(plate.gameObject); }
    }

    [TestCase("beard", "Glint")]
    [TestCase("sun_ducker", "Blade")]
    [TestCase("turtle", "Landing")]
    [TestCase("stripes", "Nova")]
    [TestCase("burponaut", "Burponaut")]
    [TestCase("flipshred", "Flipshred")]
    [TestCase("solmolt", "Solmolt")]
    public void RegisteredSkinHasAnImpactSound(string skin, string cue)
    {
        var path = (string)AccentPath.Invoke(null,new object[]{skin});
        Assert.That(path,Is.EqualTo("Boundary/Victory"+cue));
        Assert.That(Resources.Load<AudioClip>(path).length,Is.GreaterThan(.5f));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Sun Ducker")]
    [TestCase("unknown")]
    public void UnresolvedWinnerFallsThroughToResults(string skin)
    {
        Assert.That(AccentPath.Invoke(null, new object[] { skin }), Is.Null);
    }

    [TestCase("burponaut", 6.2f)]
    [TestCase("flipshred", 6f)]
    [TestCase("solmolt", 6.6f)]
    [TestCase("stripes", 0f)]
    [TestCase(null, 0f)]
    public void SpecialVictoryUsesOneMatchingStereoTake(string skin, float expected)
    {
        var duration = typeof(GameManager).Assembly.GetType("CharacterVictoryScene")
            .GetMethod("Duration", BindingFlags.Static | BindingFlags.NonPublic);
        float seconds = (float)duration.Invoke(null, new object[] { skin });
        Assert.That(seconds, Is.EqualTo(expected));
        if (seconds == 0) return;
        string path = (string)AccentPath.Invoke(null, new object[] { skin });
        var take = Resources.Load<AudioClip>(path);
        Assert.That(take.channels, Is.EqualTo(2));
        Assert.That(take.length, Is.EqualTo(seconds).Within(.03f));
    }

    [TestCase("CharacterVictory")]
    [TestCase("VictoryGlider")]
    public void StageShadersAreBundled(string shaderName)
    {
        var shader = Resources.Load<Shader>("Boundary/" + shaderName);
        Assert.That(shader, Is.Not.Null);
        Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
    }

    [TestCase("burponaut", 2.82f)]
    [TestCase("flipshred", 3.74f)]
    [TestCase("solmolt", 4.15f)]
    public void SceneUsesSeparateVisibleArtAndStopsBothCameras(string skin, float moment)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.Ignore("The portrait pass needs a graphics device.");
        var root = new GameObject("Victory test");
        var target = new RenderTexture(480, 270, 24);
        try
        {
            var player = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Items/Models & Prefabs/Player.prefab");
            var image = new GameObject("Film", typeof(RectTransform), typeof(UnityEngine.UI.RawImage))
                .GetComponent<UnityEngine.UI.RawImage>();
            image.transform.SetParent(root.transform, false);
            var type = typeof(GameManager).Assembly.GetType("CharacterVictoryScene");
            var film = root.AddComponent(type);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            type.GetMethod("Initialize",flags).Invoke(film,new object[]{skin,player.transform,target,image});
            type.GetMethod("Pose",flags).Invoke(film,new object[]{moment});
            var actor = root.transform.Find("Victory stage/Victory performer/" + skin);
            Assert.That(actor, Is.Not.Null);
            Assert.That(actor.GetComponentsInChildren<MeshRenderer>(), Is.Not.Empty);
            Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(root.GetComponentsInChildren<BoundaryPlayerState>(true), Is.Empty);
            Assert.That(image.material.GetTexture("_CastTex"), Is.Not.SameAs(target));
            var cameras = root.GetComponentsInChildren<Camera>();
            Assert.That(cameras.Length, Is.EqualTo(2));
            type.GetMethod("StopRendering",flags).Invoke(film,null);
            foreach (var camera in cameras) Assert.That(camera.enabled, Is.False);
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(target); }
    }
}
