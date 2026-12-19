#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static partial class ColiseumPlayScenarios
{
    private const int ProfileWidth = 1280;
    private const int ProfileHeight = 720;
    private const int SamplesPerView = 24;

    [Serializable]
    private class ViewMeasurement
    {
        public string view;
        public int frustumRendererCount;
        public double submitCpuP50ms, submitCpuP95ms;
        public double renderAndReadbackP50ms, renderAndReadbackP95ms;
        public double editorFrameP50ms, editorFrameP95ms;
        public double editorBatchP50, editorBatchP95;
    }

    [Serializable]
    private class ViewProfile
    {
        public string editorVersion, platform, hardware, cpu, graphicsApi, gpu, units, scene, toneMapping;
        public int width, height, samplesPerView, activeRenderers;
        public float urpRenderScale, effectivePostExposure, effectiveBloom;
        public bool atmosphereActive;
        public ViewMeasurement[] views;
    }

    // Invoked by the camera capture, using the same assembled map, lighting and SRP cameras.
    private static IEnumerator ProfileCityView(Camera camera, Transform city, string directory)
    {
        // URP adopts the supplied texture's format for its own color buffer. Match the gameplay
        // camera's HDR precision here so neon reaches bloom and tone mapping before SDR encoding.
        var target = RenderTexture.GetTemporary(ProfileWidth, ProfileHeight, 24,
            RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear);
        var display = RenderTexture.GetTemporary(ProfileWidth, ProfileHeight, 0,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        var request = new RenderPipeline.StandardRequest { destination = target };
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        var renderers = city.GetComponentsInChildren<Renderer>();
        var atmosphere = city.GetComponentInChildren<Volume>(true);
        var profile = new ViewProfile
        {
            editorVersion = Application.unityVersion, platform = Application.platform.ToString(),
            scene = city.gameObject.scene.name, atmosphereActive = atmosphere && atmosphere.isActiveAndEnabled,
            hardware = SystemInfo.deviceModel, cpu = SystemInfo.processorType,
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(), gpu = SystemInfo.graphicsDeviceName,
            width = ProfileWidth, height = ProfileHeight, samplesPerView = SamplesPerView,
            activeRenderers = Array.FindAll(renderers, r => r.enabled).Length,
            urpRenderScale = pipeline ? pipeline.renderScale : 1,
            units = "Editor measurements in milliseconds. Submit = synchronous CPU submission to an HDR camera. RenderAndReadback includes the display copy, GPU completion and a 1-pixel synchronous transfer. EditorFrame includes the test runner, other cameras and the deliberate GPU wait. Batches cover the whole Editor frame (-1 if unavailable).",
            views = new ViewMeasurement[2]
        };
        var cpu = new double[SamplesPerView];
        var render = new double[SamplesPerView];
        var frame = new double[SamplesPerView];
        var batches = new double[SamplesPerView];
        var planes = new Plane[6];
        var pixel = new Rect(0, 0, 1, 1);
        double ticksToMs = 1000d / Stopwatch.Frequency;
        var counter = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
        try
        {
            Assert.IsTrue(RenderPipeline.SupportsRenderRequest(camera, request));
            for (int v = 0; v < profile.views.Length; v++)
            {
                Vector3 eye = v == 0 ? new Vector3(-37, 58, -264) : P(45, 190, 12 + Eye);
                Vector3 focus = v == 0 ? new Vector3(-37, 20, -104) : P(225, 20, -26);
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                camera.fieldOfView = v == 0 ? 48 : Cam.DefaultFirstPersonFieldOfView;
                camera.aspect = ProfileWidth / (float)ProfileHeight;
                GeometryUtility.CalculateFrustumPlanes(camera, planes);
                int visible = 0;
                foreach (var renderer in renderers)
                    if (renderer.enabled && GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) visible++;
                for (int i = -4; i < SamplesPerView; i++)
                {
                    long before = Stopwatch.GetTimestamp();
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    long submitted = Stopwatch.GetTimestamp();
                    if (v == 0 && i == -4)
                    {
                        // StandardRequest refreshes this camera's volume stack as the normal URP base camera does.
                        var grading = VolumeManager.instance.stack;
                        profile.effectivePostExposure = grading.GetComponent<ColorAdjustments>().postExposure.value;
                        profile.effectiveBloom = grading.GetComponent<Bloom>().intensity.value;
                        profile.toneMapping = grading.GetComponent<Tonemapping>().mode.value.ToString();
                    }
                    var previous = RenderTexture.active;
                    try
                    {
                        Graphics.Blit(target, display);
                        RenderTexture.active = display;
                        probe.ReadPixels(pixel, 0, 0, false);
                    }
                    finally { RenderTexture.active = previous; }
                    long completed = Stopwatch.GetTimestamp();
                    yield return null;
                    if (i < 0) continue;
                    cpu[i] = (submitted - before) * ticksToMs;
                    render[i] = (completed - before) * ticksToMs;
                    frame[i] = (Stopwatch.GetTimestamp() - before) * ticksToMs;
                    batches[i] = counter.Valid && counter.Count > 0 ? counter.LastValue : -1;
                }
                Array.Sort(cpu); Array.Sort(render); Array.Sort(frame); Array.Sort(batches);
                int mid = Mathf.CeilToInt(SamplesPerView * 0.5f) - 1;
                int high = Mathf.CeilToInt(SamplesPerView * 0.95f) - 1;
                profile.views[v] = new ViewMeasurement
                {
                    view = v == 0 ? "Landmark overview" : "Outer to core, first person",
                    frustumRendererCount = visible,
                    submitCpuP50ms = cpu[mid], submitCpuP95ms = cpu[high],
                    renderAndReadbackP50ms = render[mid], renderAndReadbackP95ms = render[high],
                    editorFrameP50ms = frame[mid], editorFrameP95ms = frame[high],
                    editorBatchP50 = batches[mid], editorBatchP95 = batches[high]
                };
            }
            string path = Path.Combine(directory, "mobile-resolution-editor-profile.json");
            File.WriteAllText(path, JsonUtility.ToJson(profile, true));
            UnityEngine.Debug.Log("[Coliseum view profile] " + path);
        }
        finally
        {
            counter.Dispose();
            UnityEngine.Object.Destroy(probe);
            RenderTexture.ReleaseTemporary(display);
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
#endif
