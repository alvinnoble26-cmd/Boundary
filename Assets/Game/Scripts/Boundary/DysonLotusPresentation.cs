using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Local animation only. The round owns scoring and objective motion.</summary>
internal sealed class DysonLotusPresentation
{
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int Layer = Shader.PropertyToID("_Layer");
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static readonly int ParticleTexture = Shader.PropertyToID("_BaseMap");
    private static readonly Color Solar = new(3.4f, 1.58f, .34f, 1f);
    private static readonly Color Violet = new(2f, .46f, 5.3f, 1f);
    private static readonly List<ParticleSystemVertexStream> ParticleStreams = new()
    {
        ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
    };
    private readonly Transform primary, secondary, core, corona;
    private readonly Vector3 primaryScale, secondaryScale, coreScale, coronaScale;
    private readonly Transform[] rings;
    private readonly Quaternion[] rest = new Quaternion[3];
    private readonly Quaternion[] orbitPlanes = new Quaternion[3];
    private readonly Vector3[] axes = new Vector3[3];
    private readonly float[] angles = new float[3];
    private readonly Transform root;
    private readonly LineRenderer beam;
    private readonly LineRenderer[] orbitTraces = new LineRenderer[3];
    private readonly ParticleSystem flare, sparks;
    private readonly Material particleMaterial;
    private readonly ParticleSystem.Particle[] orbit = new ParticleSystem.Particle[18];
    private readonly MaterialPropertyBlock properties = new();
    private readonly List<(Renderer renderer, int slot, bool violet)> accents = new();
    private Color? previousFeat;
    private bool previousIgnition;
    private float previousPulse = -1f;

    public static DysonLotusPresentation Create(Transform parent, bool pedestal)
    {
        var prefab = Resources.Load<GameObject>("Boundary/AlienDysonLotus");
        if (!prefab) return null;
        return new DysonLotusPresentation(Object.Instantiate(prefab, parent).transform, pedestal);
    }

    private DysonLotusPresentation(Transform root, bool pedestal)
    {
        this.root = root;
        primary = root.Find("Lotus_Petals_Primary");
        secondary = root.Find("Lotus_Petals_Secondary");
        core = root.Find("Solar_Core_Inner");
        corona = root.Find("Solar_Core_Corona");
        primaryScale = primary.localScale;
        secondaryScale = secondary.localScale;
        coreScale = core.localScale;
        coronaScale = corona.localScale;
        rings = new[] { root.Find("Gyro_Ring_Equatorial"), root.Find("Gyro_Ring_DiagA"), root.Find("Gyro_Ring_DiagB") };
        root.Find("Base_Emitter_Pedestal").gameObject.SetActive(pedestal);
        for (int i = 0; i < rings.Length; i++)
        {
            rest[i] = rings[i].localRotation;
            Vector3 size = rings[i].GetComponent<MeshFilter>().sharedMesh.bounds.size;
            Vector3 meshNormal = size.y < size.x && size.y < size.z ? Vector3.up :
                size.z < size.x ? Vector3.forward : Vector3.right;
            axes[i] = rest[i] * meshNormal;
            orbitPlanes[i] = Quaternion.FromToRotation(Vector3.up, axes[i]);
        }

        SetSolarLayer(core, 4f);
        SetSolarLayer(corona, 2f);
        var coronaRenderer = corona.GetComponent<Renderer>();
        coronaRenderer.sortingOrder = 1;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                bool violet = materials[i].name == "Mat_Dyson_OrbitalViolet";
                if (violet || materials[i].name == "Mat_Dyson_GoldTrim")
                    accents.Add((renderer, i, violet));
            }
        }

        var beamObject = new GameObject("Dyson vertical plasma axis");
        beamObject.transform.SetParent(root, false);
        beam = beamObject.AddComponent<LineRenderer>();
        beam.useWorldSpace = false;
        beam.positionCount = 2;
        beam.SetPosition(0, Vector3.down * (pedestal ? 4.6f : 4.45f));
        beam.SetPosition(1, Vector3.up * 5.25f);
        beam.sharedMaterial = ImpactJuice.CreateLineMaterial(beamObject);
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.receiveShadows = false;
        beam.sortingOrder = 2;
        for (int i = 0; i < orbitTraces.Length; i++)
        {
            var traceObject = new GameObject("Dyson orbital energy trace");
            traceObject.transform.SetParent(root, false);
            var trace = orbitTraces[i] = traceObject.AddComponent<LineRenderer>();
            trace.useWorldSpace = false;
            trace.loop = true;
            trace.positionCount = 64;
            trace.widthMultiplier = .044f;
            trace.sharedMaterial = beam.sharedMaterial;
            trace.shadowCastingMode = ShadowCastingMode.Off;
            trace.receiveShadows = false;
            for (int point = 0; point < trace.positionCount; point++)
            {
                float radians = point * (2f * Mathf.PI / trace.positionCount);
                trace.SetPosition(point, orbitPlanes[i] *
                    new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * (4.175f + i * .14f));
            }
        }

        particleMaterial = Resources.Load<Material>("Boundary/Mat_Dyson_Particles");
        flare = CreateParticles("Dyson solar corona particles", 28);
        var emission = flare.emission;
        emission.rateOverTime = 24f;
        var shape = flare.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .76f;
        var velocity = flare.velocityOverLifetime;
        velocity.enabled = true;
        velocity.orbitalY = .9f;
        flare.Play();

        sparks = CreateParticles("Dyson orbital sparks", orbit.Length);
        sparks.Play();
        for (int i = 0; i < orbit.Length; i++)
        {
            orbit[i].startLifetime = 1f;
            orbit[i].remainingLifetime = 1f;
            orbit[i].startSize = i % 2 == 0 ? .19f : .11f;
            orbit[i].startColor = i % 2 == 0 ? new Color32(241, 151, 255, 255) : new Color32(255, 194, 68, 255);
        }
    }

    private void SetSolarLayer(Transform part, float layer)
    {
        properties.Clear();
        properties.SetFloat(Layer, layer);
        part.GetComponent<Renderer>().SetPropertyBlock(properties);
    }

    private ParticleSystem CreateParticles(string label, int limit)
    {
        var obj = new GameObject(label);
        obj.transform.SetParent(root, false);
        var particles = obj.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.useUnscaledTime = true;
        main.maxParticles = limit;
        main.startLifetime = .62f;
        main.startSpeed = .27f;
        main.startSize = new ParticleSystem.MinMaxCurve(.07f, .19f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .41f, .02f), new Color(1f, .89f, .43f));
        main.cullingMode = ParticleSystemCullingMode.Pause;
        var emission = particles.emission;
        emission.rateOverTime = 0f;
        var shape = particles.shape;
        shape.enabled = false;
        var renderer = obj.GetComponent<ParticleSystemRenderer>();
        var glow = ImpactJuice.GlowMaterial();
        renderer.sharedMaterial = particleMaterial ? particleMaterial : glow;
        if (particleMaterial)
        {
            renderer.SetActiveVertexStreams(ParticleStreams);
            properties.Clear();
            properties.SetTexture(ParticleTexture, glow.mainTexture);
            renderer.SetPropertyBlock(properties);
        }
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return particles;
    }

    public void Render(float delta, double time, bool ignition, float age, Color? feat)
    {
        float swell = ignition ? Mathf.Max(
            Mathf.Sin(Mathf.Clamp01(age / StarMatchState.IgnitionEnd) * Mathf.PI),
            .58f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StarMatchState.IgnitionEnd, StarMatchState.SiphonStart, age))) : 0f;
        float pulse = 1f + .035f * Mathf.Sin((float)(time % 60d) * 3f);
        primary.localScale = primaryScale * (1f - .12f * swell);
        secondary.localScale = secondaryScale * (1f - .12f * swell);
        core.localScale = coreScale * (pulse - .23f * swell);
        corona.localScale = coronaScale * (pulse + .22f * swell);

        for (int i = 0; i < rings.Length; i++)
        {
            angles[i] = Mathf.Repeat(angles[i] + (i == 1 ? -1f : 1f) *
                (13f + i * 4f + (ignition ? 220f : 0f)) * delta, 360f);
            Quaternion spin = Quaternion.AngleAxis(angles[i], axes[i]);
            rings[i].localRotation = spin * rest[i];
            for (int n = 0; n < 6; n++)
            {
                int index = i * 6 + n;
                float radians = n * Mathf.PI / 3f + angles[i] * Mathf.Deg2Rad;
                orbit[index].position = orbitPlanes[i] * new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * (4.12f + i * .14f);
                orbit[index].remainingLifetime = 1f;
            }
        }
        sparks.SetParticles(orbit, orbit.Length);

        if (previousFeat == feat && previousIgnition == ignition &&
            Mathf.Abs(previousPulse - swell) < .035f) return;
        previousFeat = feat;
        previousIgnition = ignition;
        previousPulse = swell;
        Color accent = feat ?? Violet;
        Color gold = feat ?? Solar;
        properties.Clear();
        properties.SetColor(Tint, Color.Lerp(gold, accent, swell));
        beam.SetPropertyBlock(properties);
        beam.widthMultiplier = .053f + .16f * swell;
        properties.SetColor(Tint, Color.Lerp(accent, gold, swell * .45f));
        foreach (var trace in orbitTraces) trace.SetPropertyBlock(properties);
        foreach (var item in accents)
        {
            properties.Clear();
            properties.SetColor(Emission, Color.Lerp(item.violet ? accent : gold * .10f,
                accent * (1f + swell * 2f), swell * .8f));
            item.renderer.SetPropertyBlock(properties, item.slot);
        }
        var emission = flare.emission;
        emission.rateOverTime = 24f + 34f * swell;
    }
}
