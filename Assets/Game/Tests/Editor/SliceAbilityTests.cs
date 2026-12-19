using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class SliceAbilityTests
{
    [Test]
    public void UsesRequestedBalanceAndPresentationTiming()
    {
        Assert.That(SliceAbility.CooldownSeconds, Is.EqualTo(1f));
        Assert.That(SliceAbility.Damage, Is.EqualTo(10f));
        Assert.That(SliceAbility.Radius, Is.EqualTo(10f));
        Assert.That(SliceAbility.ArcDegrees, Is.EqualTo(120f));
        Assert.That(SliceAbility.SwingDuration, Is.EqualTo(0.1f));
        Assert.That(SliceImpactInversionFlash.Duration, Is.EqualTo(0.2f));
        Assert.That(SliceAirFracture.FullyVisibleSeconds, Is.EqualTo(3f));
        Assert.That(SliceAirFracture.LifetimeSeconds, Is.EqualTo(3.35f).Within(0.0001f));
    }

    [Test]
    public void ForwardArcIncludesEdgeAndRejectsBehindTarget()
    {
        Vector3 edge = Quaternion.Euler(0f, 60f, 0f) * Vector3.forward * 10f;
        Assert.That(SliceAbility.IsInSlash(Vector3.zero, Vector3.forward, edge), Is.True);
        Assert.That(SliceAbility.IsInSlash(Vector3.zero, Vector3.forward, Vector3.back), Is.False);
        Assert.That(SliceAbility.IsInSlash(Vector3.zero, Vector3.forward, Vector3.forward * 10.01f), Is.False);
    }

    [Test]
    public void ReconstructedFractureUsesOnlyItsRemainingLifetime()
    {
        Assert.That(SliceAirFracture.RemainingLifetime(1.25f), Is.EqualTo(2.1f).Within(0.001f));
        Assert.That(SliceAirFracture.RemainingLifetime(4f), Is.Zero);
        Assert.That(SliceAirFracture.RemainingLifetime(-1f), Is.EqualTo(3.35f).Within(0.001f));
    }

    [Test]
    public void CameraReferenceResolvesSiblingCamera()
    {
        GameObject root = new GameObject("Slice camera reference test");
        try
        {
            GameObject pivot = new GameObject("Controller");
            pivot.transform.SetParent(root.transform);
            Cam controller = pivot.AddComponent<Cam>();
            GameObject view = new GameObject("Sibling Camera");
            view.transform.SetParent(root.transform);
            Camera camera = view.AddComponent<Camera>();
            controller.cam = camera.transform;
            Assert.That(controller.GetComponentInChildren<Camera>(), Is.Null);
            Assert.That(controller.GameplayCamera, Is.SameAs(camera));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ImpactPlatesRenderWhiteThenBlackWithVisibleBurstInk()
    {
        if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset) ||
            !SettingsMenu.ScreenFlashesEnabled)
            Assert.Ignore("Requires the Editor URP graphics context with screen flashes enabled.");

        GameObject host = new GameObject("Slice impact render test");
        RenderTexture output = new RenderTexture(320, 180, 24);
        Texture2D frame = new Texture2D(320, 180, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            host.layer = 30;
            Camera camera = host.AddComponent<Camera>();
            camera.cullingMask = 1 << 30;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 10f;
            camera.fieldOfView = 80f;
            camera.aspect = 320f / 180f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.15f, 0.15f, 0.15f, 1f);
            camera.GetUniversalAdditionalCameraData().requiresColorOption = CameraOverrideOption.On;
            SliceImpactInversionFlash effect = SliceImpactInversionFlash.Show(camera,
                new Vector2(0.5f, 0.5f), 47);
            Assert.That(effect, Is.Not.Null);
            UniversalRenderPipeline.SingleCameraRequest request =
                new UniversalRenderPipeline.SingleCameraRequest { destination = output };

            effect.ApplyFrame(0.02f);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = output;
            frame.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            frame.Apply();
            Assert.That(frame.GetPixel(160, 90).grayscale, Is.GreaterThan(0.9f), "White silhouette plate");
            int darkPixels = 0;
            int redPixels = 0;
            foreach (Color pixel in frame.GetPixels())
            {
                if (pixel.grayscale < 0.08f) darkPixels++;
                if (pixel.r > 0.6f && pixel.g < 0.5f && pixel.b < 0.4f) redPixels++;
            }
            Assert.That(darkPixels, Is.GreaterThan(500), "Sharp black burst wedges must actually render");
            Assert.That(redPixels, Is.GreaterThan(200), "Red burst accents must actually render");

            GameObject actor = new GameObject("Test opponent");
            actor.transform.SetParent(host.transform, false);
            actor.transform.localPosition = Vector3.forward * 4f;
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Visual";
            body.layer = 30;
            body.transform.SetParent(actor.transform, false);
            body.transform.localScale = Vector3.one * 0.75f;
            PlayerHitReaction reaction = PlayerHitReaction.For(actor.transform);
            reaction.FlashSilhouette(SliceImpactInversionFlash.Duration);
            reaction.ApplySliceImpactFrame(0.02f);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = output;
            frame.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            frame.Apply();
            Assert.That(frame.GetPixel(160, 90).grayscale, Is.LessThan(0.05f), "Black actor cutout over white plate");
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "Boundary-SliceImpact-white.png"), frame.EncodeToPNG());

            effect.ApplyFrame(0.075f);
            reaction.ApplySliceImpactFrame(0.075f);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = output;
            frame.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            frame.Apply();
            Assert.That(frame.GetPixel(160, 90).grayscale, Is.GreaterThan(0.9f), "White actor cutout over black plate");
            Assert.That(SliceImpactInversionFlash.IsInvertedPhase(0.075f), Is.True);
            Assert.That(SliceImpactInversionFlash.IsInvertedPhase(0.12f), Is.False);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "Boundary-SliceImpact-black.png"), frame.EncodeToPNG());

            actor.SetActive(false);
            effect.ApplyFrame(0.115f);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = output;
            frame.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            frame.Apply();
            float invertedCenter = frame.GetPixel(160, 90).grayscale;
            effect.ApplyFrame(SliceImpactInversionFlash.Duration);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = output;
            frame.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
            frame.Apply();
            Assert.That(invertedCenter, Is.GreaterThan(frame.GetPixel(160, 90).grayscale + 0.2f),
                "Scene inversion must be visible before the effect restores the scene");
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(output);
            Object.DestroyImmediate(frame);
        }
    }
}
