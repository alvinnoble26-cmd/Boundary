using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class VoidAbility : MonoBehaviour, IAbility
{
    public const float CooldownSeconds = 45f;
    public const float DurationSeconds = 15f;
    public const float DarkTransitionSeconds = 3f;
    public const float ImmunitySeconds = DurationSeconds;
    public const float GravityRadius = 70f;
    public const float GravityAcceleration = 27f;
    public const float BlackHoleHeight = 12f;
    public const float BlackHoleSpawnDistance = 10f;
    public const float CasterSpeedMultiplier = 1.3f;
    public const float OpponentSpeedMultiplier = 0.75f;
    public const float EnemyOutlineBrightenSeconds = 1f;
    public const float EnemyOutlineFadeSeconds = 0.5f;
    public const float EnemyOutlineMinimumBrightness = 1.8f;
    public const float EnemyOutlineMaximumBrightness = 11.25f;
    public const float SlashIntervalSeconds = 0.55f;
    public const float SlashLifetimeSeconds = 2.2f;

    private static readonly Color ColdWhite = new Color(7f, 8f, 10f, 1f);
    private static readonly Color VoidBlue = new Color(1.1f, 2.4f, 7f, 1f);
    private static readonly Color VoidViolet = new Color(4.5f, 1.2f, 7f, 1f);

    private static readonly List<LightSnapshot> lights = new List<LightSnapshot>();
    private readonly List<SlashBurst> slashBursts = new List<SlashBurst>();
    private readonly RaycastHit[] splashSurfaceHits = new RaycastHit[32];
    private Coroutine presentation;
    private GameObject presentationRoot;
    private Transform expansion;
    private VolumeProfile volumeProfile;
    private Material brightMaterial;
    private Material darkMaterial;
    private Material domeMaterial;
    private LineRenderer[] rings;
    private LineRenderer[] tendrils;
    private Transform starfield;
    private Material starMaterial;
    public const int StarCount = 900;
    private readonly List<PlayerMovement> modifiedLocalMovements = new List<PlayerMovement>(2);
    private Transform enemyHighlight;
    private BoundaryPlayerState highlightedOpponent;
    private PlayerOutlinePresentation enemyOutlinePresenter;
    private int speedModifierId;
    private static AmbientMode previousAmbientMode;
    private static Color previousAmbientLight;
    private static Color previousAmbientSky;
    private static Color previousAmbientEquator;
    private static Color previousAmbientGround;
    private static bool previousFog;
    private static Color previousFogColor;
    private static float previousFogDensity;
    private static bool renderStateCaptured;
    private static int renderStateUsers;
    private bool hasRenderStateLease;

    private struct LightSnapshot
    {
        public Light light;
        public float intensity;
    }

    private sealed class SlashBurst
    {
        public GameObject root;
        public LineRenderer[] lines;
        public LineRenderer[] glows;
        public Vector3[][][] variants;
        public float[] baseWidths;
        public Light light;
        public float startedAt;
        public int lastVariant;
    }

    private const int SlashVariantCount = 3;
    private const float PullStreamRate = 46f;
    private LineRenderer photonRing;
    private SpriteRenderer coreGlow;
    private ParticleSystem pullStream;
    private BoundaryPlayerState pulledOpponent;
    private float pullStreamCarry;

    public AbilityId Id => AbilityId.Void;
    public float CooldownDuration => CooldownSeconds;
    public void Activate() { }

    public static bool CanActivate(float casterHealth, float opponentHealth)
    {
        return BoundaryPlayerState.HasVoidHealthAdvantage(casterHealth, opponentHealth);
    }

    public static bool CanActivateForMode(bool practiceMode, bool hasOpponent,
        float casterHealth, float opponentHealth)
    {
        return practiceMode || (hasOpponent && CanActivate(casterHealth, opponentHealth));
    }

    public static bool ShouldShowEnemyHighlight(bool presentationOwnedByCaster, bool hasOpponent)
    {
        return presentationOwnedByCaster && hasOpponent;
    }

    public static bool ShouldHighlightReadiness(bool cooldownReady, bool hasHealthAdvantage)
    {
        return cooldownReady && hasHealthAdvantage;
    }

    public static Color EnemyOutlineColor(float elapsed)
    {
        float cycleDuration = EnemyOutlineBrightenSeconds + EnemyOutlineFadeSeconds;
        float phase = Mathf.Repeat(Mathf.Max(0f, elapsed), cycleDuration);
        if (phase < EnemyOutlineBrightenSeconds)
        {
            float rise = Mathf.SmoothStep(0f, 1f, phase / EnemyOutlineBrightenSeconds);
            float brightness = Mathf.Lerp(EnemyOutlineMinimumBrightness,
                EnemyOutlineMaximumBrightness, rise);
            return new Color(brightness, 0.01f, 0.005f, 1f);
        }

        float fade = Mathf.SmoothStep(0f, 1f,
            (phase - EnemyOutlineBrightenSeconds) / EnemyOutlineFadeSeconds);
        float fadingBrightness = Mathf.Lerp(EnemyOutlineMaximumBrightness,
            EnemyOutlineMinimumBrightness, fade);
        return new Color(fadingBrightness, 0.01f, 0.005f, 1f - fade);
    }

    public static float GravityFalloff(float distance)
    {
        return Mathf.Clamp01(1f - Mathf.Max(0f, distance) / GravityRadius);
    }

    public static Vector3 GravityVelocityChange(Vector3 delta, float elapsed)
    {
        float distance = delta.magnitude;
        if (distance <= 0.05f || distance >= GravityRadius || elapsed <= 0f)
            return Vector3.zero;
        return delta.normalized * GravityAcceleration * GravityFalloff(distance) * elapsed;
    }

    public static Vector3 GetBlackHoleGroundPosition(Vector3 casterPosition, Vector3 aimDirection)
    {
        Vector3 flatDirection = Vector3.ProjectOnPlane(aimDirection, Vector3.up);
        if (flatDirection.sqrMagnitude < 0.0001f)
            flatDirection = Vector3.forward;
        return casterPosition + flatDirection.normalized * BlackHoleSpawnDistance;
    }

    public void BeginPresentation(Vector3 groundPosition, int seed, bool showEnemyHighlight,
        float elapsed = 0f)
    {
        if (Application.isBatchMode)
            return;

        StopPresentation(false);
        presentation = StartCoroutine(PlayPresentation(groundPosition, seed,
            showEnemyHighlight, Mathf.Max(0f, elapsed)));
    }

    private IEnumerator PlayPresentation(Vector3 groundPosition, int seed,
        bool showEnemyHighlight, float elapsedAtStart)
    {
        presentationRoot = new GameObject("Void Domain Presentation");
        Vector3 blackHolePosition = groundPosition + Vector3.up * BlackHoleHeight;
        CreateDomainVolume(presentationRoot.transform, showEnemyHighlight);
        CaptureAndDarkenWorld();
        CreateBlackHole(presentationRoot.transform, blackHolePosition);
        if (ColiseumMap.Selected && elapsedAtStart < Cam.VoidShotDuration)
            CreateExpansion(presentationRoot.transform, transform.position);
        CreateStarfield(presentationRoot.transform);
        if (showEnemyHighlight)
            CreateEnemyHighlight(presentationRoot.transform);
        if (!BoundarySkyline.Enabled) ApplyLocalSpeedModifier();
        CreatePullStream(presentationRoot.transform);
        if (elapsedAtStart < 0.5f)
            PlayCastJuice(blackHolePosition);

        SfxManager.PlayVoidStart(blackHolePosition);
        SfxManager.StartVoidLoop(blackHolePosition);
        RequestLocalFeedback();

        System.Random random = new System.Random(seed);
        // Only the opening can advance during its own hold. An existing
        // domain keeps its remaining lifetime through a score or another cast.
        float intro = ColiseumMap.Selected ? Cam.VoidShotDuration : 0f;
        float elapsed = elapsedAtStart;
        bool entryPending = elapsedAtStart < intro;
        float nextSlashAt = elapsed >= DarkTransitionSeconds ? elapsed + SlashIntervalSeconds : DarkTransitionSeconds;
        while (elapsed < DurationSeconds + intro)
        {
            if ((BoundarySkyline.Enabled && BoundaryMatchController.Instance?.PhaseBreakFrozen == true) ||
                (BoundaryMatchController.GameplayPaused && elapsed >= intro))
            {
                yield return null;
                continue;
            }
            if (entryPending && elapsed >= intro) { entryPending = false; SfxManager.Cue(Fx.Cross,.34f); }
            SampleExpansion(elapsed);
            UpdateLighting(elapsed);
            UpdateBlackHole(elapsed);
            UpdatePullStream(blackHolePosition);
            UpdateStarfield(elapsed);
            UpdateEnemyHighlight(elapsed);
            if (elapsed >= nextSlashAt)
            {
                SpawnSlashBurst(ResolveArenaCenter(groundPosition), random);
                nextSlashAt += SlashIntervalSeconds;
            }
            UpdateSlashBursts();
            yield return null;
            elapsed += elapsed < intro || !ColiseumMap.Selected ? Time.unscaledDeltaTime : Time.deltaTime;
        }

        SfxManager.PlayVoidEnd(blackHolePosition);
        StopPresentation(true);
    }

    private void CreateExpansion(Transform parent, Vector3 position)
    {
        expansion = new GameObject("Void Domain Expanding Horizon").transform;
        expansion.SetParent(parent);
        expansion.position = position + Vector3.up * .25f;
        expansion.localScale = Vector3.one * .1f;

        var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shell.name = "Dark matter dome";
        shell.GetComponent<Collider>().enabled = false;
        Destroy(shell.GetComponent<Collider>());
        var renderer = shell.GetComponent<Renderer>();
        domeMaterial = CreateMaterial(new Color(.12f, .055f, .28f, .24f), true);
        renderer.sharedMaterial = domeMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        shell.transform.SetParent(expansion, false);
        shell.transform.localScale = Vector3.one * 1.94f;
        // Geometry is built once. Each frame scales the same shell and three arcs together.
        const int segments = 32;
        for (int ringIndex = 0; ringIndex < 3; ringIndex++)
        {
            var arc = new GameObject("Geometric gravity ring", typeof(LineRenderer)).GetComponent<LineRenderer>();
            arc.transform.SetParent(expansion, false);
            arc.transform.localRotation = Quaternion.Euler(0, ringIndex * 60f, 0);
            arc.useWorldSpace = false;
            arc.loop = ringIndex == 0;
            arc.positionCount = segments;
            arc.sharedMaterial = brightMaterial;
            arc.startColor = arc.endColor = ringIndex == 0 ? VoidViolet : VoidBlue;
            arc.widthMultiplier = ringIndex == 0 ? .095f : .055f;
            for (int i = 0; i < segments; i++)
            {
                float angle = ringIndex == 0 ? i * 2f * Mathf.PI / segments : i * Mathf.PI / (segments - 1);
                arc.SetPosition(i, ringIndex == 0
                    ? new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle))
                    : new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f));
            }
        }
        expansion.gameObject.SetActive(false);
    }

    private void SampleExpansion(float elapsed)
    {
        if (!expansion || elapsed < Cam.VoidExpansionTime) return;
        float progress = Mathf.InverseLerp(Cam.VoidExpansionTime, Cam.VoidShotDuration, elapsed);
        if (progress == 1f)
        {
            Destroy(expansion.gameObject);
            expansion = null;
            return;
        }
        if (!expansion.gameObject.activeSelf) expansion.gameObject.SetActive(true);
        expansion.localScale = Vector3.one * Mathf.Lerp(.12f, GravityRadius, progress * progress);
    }

    private void CreateDomainVolume(Transform parent, bool casterView)
    {
        Volume volume = parent.gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 900f;
        volume.weight = 1f;
        volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.profile = volumeProfile;

        ColorAdjustments color = volumeProfile.Add<ColorAdjustments>(true);
        color.postExposure.Override(ColiseumMap.Selected ? (casterView ? -0.3f : -0.95f) : BoundarySkyline.Enabled ? -4.2f : -2.5f);
        color.contrast.Override(32f);
        color.saturation.Override(-82f);
        color.colorFilter.Override(ColiseumMap.Selected ? new Color(0.83f,0.88f,1f) : new Color(0.3f, 0.36f, 0.52f, 1f));
        Vignette vignette = volumeProfile.Add<Vignette>(true);
        vignette.color.Override(Color.black);
        vignette.intensity.Override(0.52f);
        vignette.smoothness.Override(0.82f);
        Bloom bloom = volumeProfile.Add<Bloom>(true);
        bloom.intensity.Override(1.2f);
        bloom.threshold.Override(0.35f);
    }

    private void CaptureAndDarkenWorld()
    {
        if (hasRenderStateLease)
            return;
        hasRenderStateLease = true;
        renderStateUsers++;
        if (renderStateUsers > 1)
            return;

        previousAmbientMode = RenderSettings.ambientMode;
        previousAmbientLight = RenderSettings.ambientLight;
        previousAmbientSky = RenderSettings.ambientSkyColor;
        previousAmbientEquator = RenderSettings.ambientEquatorColor;
        previousAmbientGround = RenderSettings.ambientGroundColor;
        previousFog = RenderSettings.fog;
        previousFogColor = RenderSettings.fogColor;
        previousFogDensity = RenderSettings.fogDensity;
        renderStateCaptured = true;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.006f, 0.008f, 0.018f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.004f, 0.006f, 0.015f);
        RenderSettings.fogDensity = Mathf.Max(previousFogDensity, 0.012f);
        BoundaryHazard.SetDarknessGlowForAll(true);
        BoundaryArenaPresentation.Instance?.SetVoidWallGlow(true);

        lights.Clear();
        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (Light sceneLight in sceneLights)
        {
            if (sceneLight == null || sceneLight.transform.IsChildOf(presentationRoot.transform))
                continue;
            lights.Add(new LightSnapshot { light = sceneLight, intensity = sceneLight.intensity });
            sceneLight.intensity *= 0.04f;
        }
    }

    private void UpdateLighting(float elapsed)
    {
        float darkness01 = Mathf.Clamp01(elapsed / DarkTransitionSeconds);
        float lightFactor = elapsed < DarkTransitionSeconds
            ? Mathf.Lerp(0.04f, 0.015f, darkness01)
            : Mathf.Lerp(0.34f, 0.68f, Mathf.Clamp01((elapsed - DarkTransitionSeconds) / 0.55f));
        if (ColiseumMap.Selected) lightFactor = Mathf.Lerp(1f, 0.78f, darkness01);
        for (int index = 0; index < lights.Count; index++)
        {
            LightSnapshot snapshot = lights[index];
            if (snapshot.light != null)
                snapshot.light.intensity = snapshot.intensity * lightFactor;
        }
    }

    private void CreateBlackHole(Transform parent, Vector3 position)
    {
        Transform blackHole = new GameObject("Void Fantasy Black Hole").transform;
        blackHole.SetParent(parent, false);
        blackHole.position = position;
        brightMaterial = CreateMaterial(Color.white, true);
        darkMaterial = CreateMaterial(new Color(0.003f, 0.002f, 0.008f, 1f), false);

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "Void Event Horizon";
        core.transform.SetParent(blackHole, false);
        core.transform.localScale = Vector3.one * 8.2f;
        Destroy(core.GetComponent<Collider>());
        core.GetComponent<Renderer>().sharedMaterial = darkMaterial;

        rings = new LineRenderer[6];
        for (int index = 0; index < rings.Length; index++)
        {
            GameObject ringObject = new GameObject("Void Lensing Ring", typeof(LineRenderer));
            ringObject.transform.SetParent(blackHole, false);
            LineRenderer ring = ringObject.GetComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = 96;
            ring.widthMultiplier = 0.22f + index * 0.09f;
            ring.numCornerVertices = 3;
            ring.sharedMaterial = brightMaterial;
            Color color = index % 3 == 0 ? ColdWhite : index % 3 == 1 ? VoidBlue : VoidViolet;
            ring.startColor = ring.endColor = color;
            rings[index] = ring;
        }

        tendrils = new LineRenderer[9];
        for (int index = 0; index < tendrils.Length; index++)
        {
            GameObject tendrilObject = new GameObject("Void Gravity Tendril", typeof(LineRenderer));
            tendrilObject.transform.SetParent(blackHole, false);
            LineRenderer tendril = tendrilObject.GetComponent<LineRenderer>();
            tendril.useWorldSpace = false;
            tendril.positionCount = 18;
            tendril.widthMultiplier = 0.055f;
            tendril.sharedMaterial = brightMaterial;
            tendril.startColor = new Color(0.7f, 0.78f, 1f, 0.72f);
            tendril.endColor = new Color(0.12f, 0.02f, 0.2f, 0f);
            tendrils[index] = tendril;
        }

        CreateBlackParticles(blackHole, darkMaterial);
        CreateHaloLight(blackHole);
        CreateVisibleCore(blackHole);
        UpdateBlackHole(0f);
    }

    /// <summary>
    /// A bright camera-facing photon ring hugging the event horizon plus a soft
    /// violet glow behind it, so the black core reads clearly once the world
    /// has gone dark instead of vanishing into the sky.
    /// </summary>
    private void CreateVisibleCore(Transform blackHole)
    {
        GameObject glowObject = new GameObject("Void Core Glow");
        glowObject.transform.SetParent(blackHole, false);
        coreGlow = glowObject.AddComponent<SpriteRenderer>();
        coreGlow.sprite = ImpactJuice.SoftDotSprite();
        coreGlow.sharedMaterial = ImpactJuice.GlowMaterial();
        coreGlow.color = new Color(2.2f, 1.1f, 4.2f, 0.85f);
        coreGlow.sortingOrder = -10;

        GameObject ringObject = new GameObject("Void Photon Ring");
        ringObject.transform.SetParent(blackHole, false);
        photonRing = ringObject.AddComponent<LineRenderer>();
        photonRing.useWorldSpace = false;
        photonRing.loop = true;
        photonRing.positionCount = 72;
        photonRing.numCornerVertices = 2;
        photonRing.sharedMaterial = ImpactJuice.GlowLineMaterial();
        photonRing.startColor = photonRing.endColor = new Color(6f, 6.5f, 9f, 1f);
        photonRing.shadowCastingMode = ShadowCastingMode.Off;
        photonRing.receiveShadows = false;
    }

    private void UpdateVisibleCore(float elapsed, float reveal)
    {
        if (photonRing == null)
            return;
        Camera camera = Camera.main;
        Transform hole = photonRing.transform.parent;
        if (camera != null && hole != null)
        {
            Quaternion facing = Quaternion.LookRotation(hole.position - camera.transform.position);
            photonRing.transform.rotation = facing;
            if (coreGlow != null)
                coreGlow.transform.rotation = facing;
        }

        float radius = 4.25f * reveal;
        float shimmer = 1f + Mathf.Sin(elapsed * 9f) * 0.04f;
        for (int point = 0; point < photonRing.positionCount; point++)
        {
            float angle = point / (float)photonRing.positionCount * Mathf.PI * 2f;
            float wobble = Mathf.Sin(angle * 5f + elapsed * 3.1f) * 0.06f;
            photonRing.SetPosition(point, new Vector3(Mathf.Cos(angle) * (radius + wobble),
                Mathf.Sin(angle) * (radius + wobble), 0f));
        }
        photonRing.widthMultiplier = 0.55f * reveal * shimmer;
        if (coreGlow != null)
            coreGlow.transform.localScale = Vector3.one * (14f * reveal * shimmer);
    }

    /// <summary>The punchy cast moment: flash, a few frozen frames, and a burst at the singularity.</summary>
    private void PlayCastJuice(Vector3 blackHolePosition)
    {
        ImpactJuice.ScreenFlash(new Color(0.85f, 0.8f, 1f, 1f), 0.45f, 0.22f);
        ImpactJuice.HitStop(0.08f);
        ImpactJuice.Burst(blackHolePosition, new Color(3f, 3f, 4.5f, 1f), 22f, 0.5f, 120f);

        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        if (caster == null || !BoundaryPlayerState.TryGetOpponent(caster, out BoundaryPlayerState opponent) ||
            opponent == null)
            return;

        // The opponent lurches toward the singularity as the pull grabs them.
        Vector3 opponentPosition = opponent.transform.position;
        Vector3 pull = blackHolePosition - opponentPosition;
        ImpactJuice.FlashAndFlinch(opponent.transform, opponentPosition - pull, 1f, 0.16f);
        if (PlayerHitReaction.IsHiddenFromLocalCamera(opponent.transform))
        {
            // This client IS the opponent: a violet flash and a heavier jolt.
            ImpactJuice.ScreenFlash(new Color(0.55f, 0.25f, 1f, 1f), 0.5f, 0.35f);
            ImpactJuice.LocalShake(0.4f, 0.16f);
        }
    }

    /// <summary>Particles streaming off the opponent toward the black hole: the pull made visible.</summary>
    private void CreatePullStream(Transform parent)
    {
        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        pulledOpponent = null;
        pullStreamCarry = 0f;
        if (caster == null || !BoundaryPlayerState.TryGetOpponent(caster, out pulledOpponent))
            return;

        GameObject host = new GameObject("Void Pull Stream", typeof(ParticleSystem));
        host.transform.SetParent(parent, false);
        pullStream = host.GetComponent<ParticleSystem>();
        pullStream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = pullStream.main;
        main.loop = true;
        main.playOnAwake = false;
        main.maxParticles = 220;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0f;
        ParticleSystem.EmissionModule emission = pullStream.emission;
        emission.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = pullStream.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.1f)));
        ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = ImpactJuice.GlowMaterial();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.08f;
        renderer.lengthScale = 1.5f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        pullStream.Play();
        ImpactJuice.RegisterForHitStop(host);
    }

    private void UpdatePullStream(Vector3 blackHolePosition)
    {
        if (pullStream == null || pulledOpponent == null)
            return;
        Vector3 from = pulledOpponent.transform.position + Vector3.up * PlayerMovement.StandingCenterHeight * 0.7f;
        Vector3 toHole = blackHolePosition - from;
        float distance = toHole.magnitude;
        if (distance < 1f || distance >= GravityRadius)
            return;

        pullStreamCarry += PullStreamRate * Mathf.Lerp(0.6f, 1.4f, GravityFalloff(distance)) * Time.deltaTime;
        int count = Mathf.FloorToInt(pullStreamCarry);
        pullStreamCarry -= count;
        float speed = Mathf.Max(12f, distance / 0.9f);
        Vector3 direction = toHole / distance;
        for (int index = 0; index < count; index++)
        {
            Vector3 jitter = Random.insideUnitSphere * PlayerMovement.ScaleDistance(0.45f);
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams
            {
                position = from + jitter,
                velocity = direction * speed + jitter * 2f,
                startLifetime = distance / speed * 0.92f,
                startSize = Random.Range(0.06f, 0.16f),
                startColor = Random.value < 0.3f
                    ? new Color(3f, 3f, 4f, 1f)
                    : new Color(1.2f, 0.6f, 3.6f, 0.9f)
            };
            pullStream.Emit(particle, 1);
        }
    }

    // A dome of stars around the camera that fades in as the world goes dark,
    // so the Void sky reads as deep space. Cosmetic and local to each client.
    private void CreateStarfield(Transform parent)
    {
        Camera camera = Camera.main;
        float distance = camera != null ? Mathf.Min(camera.farClipPlane * 0.85f, 800f) : 600f;

        GameObject starObject = new GameObject("Void Starfield Sky", typeof(ParticleSystem));
        starfield = starObject.transform;
        starfield.SetParent(parent, false);
        ParticleSystem stars = starObject.GetComponent<ParticleSystem>();
        stars.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = stars.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startSpeed = 0f;
        main.maxParticles = StarCount;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        ParticleSystem.EmissionModule emission = stars.emission;
        emission.enabled = false;
        ParticleSystemRenderer renderer = stars.GetComponent<ParticleSystemRenderer>();
        starMaterial = CreateMaterial(new Color(1f, 1f, 1f, 0f), true);
        renderer.sharedMaterial = starMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortingOrder = -100;

        System.Random random = new System.Random(71993);
        for (int index = 0; index < StarCount; index++)
        {
            // Uniform points on a sphere, biased to the upper sky.
            float y = Mathf.Lerp(-0.25f, 1f, (float)random.NextDouble());
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            Vector3 direction = new Vector3(Mathf.Cos(angle) * ring, y, Mathf.Sin(angle) * ring);
            float roll = (float)random.NextDouble();
            float size = distance * (roll > 0.97f ? 0.0075f : Mathf.Lerp(0.0018f, 0.0042f, roll));
            float brightness = roll > 0.97f ? 14f : Mathf.Lerp(3f, 9f, roll);
            Color tint = roll > 0.85f
                ? new Color(0.7f, 0.8f, 1f)
                : roll < 0.08f ? new Color(1f, 0.85f, 0.7f) : Color.white;
            ParticleSystem.EmitParams star = new ParticleSystem.EmitParams
            {
                position = direction * distance,
                startSize = size,
                startColor = new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, 1f),
                startLifetime = DurationSeconds + 5f
            };
            stars.Emit(star, 1);
        }
        stars.Pause();
        UpdateStarfield(0f);
    }

    private void UpdateStarfield(float elapsed)
    {
        if (starfield == null)
            return;
        Camera camera = Camera.main;
        if (camera != null)
            starfield.position = camera.transform.position;

        float fadeIn = SkyTakeoverProgress(elapsed, ColiseumMap.Selected);
        float fadeOut = Mathf.Clamp01(DurationSeconds + (ColiseumMap.Selected ? Cam.VoidShotDuration : 0f) - elapsed);
        float twinkle = 0.85f + 0.15f * Mathf.Sin(elapsed * 2.3f);
        if (starMaterial != null)
        {
            Color color = new Color(1f, 1f, 1f, fadeIn * fadeOut * twinkle);
            starMaterial.SetColor("_Color", color);
            starMaterial.SetColor("_BaseColor", color);
        }
    }

    public static float SkyTakeoverProgress(float elapsed, bool coliseum)
    {
        float duration = coliseum ? Cam.VoidShotDuration : DarkTransitionSeconds;
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
    }

    private void CreateEnemyHighlight(Transform parent)
    {
        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        if (caster == null || !BoundaryPlayerState.TryGetOpponent(caster, out highlightedOpponent) ||
            highlightedOpponent == null)
            return;

        enemyHighlight = new GameObject("Void Enemy Highlight").transform;
        enemyHighlight.SetParent(parent, false);
        ApplyEnemyOutline(highlightedOpponent.transform);
        UpdateEnemyHighlight(0f);
    }

    private void ApplyEnemyOutline(Transform opponentRoot)
    {
        RestoreEnemyOutline();
        enemyOutlinePresenter = opponentRoot.GetComponent<PlayerOutlinePresentation>() ??
            opponentRoot.gameObject.AddComponent<PlayerOutlinePresentation>();
        enemyOutlinePresenter.Refresh();
        enemyOutlinePresenter.SetVoidReveal(true);
    }

    private void RestoreEnemyOutline()
    {
        if (enemyOutlinePresenter != null)
            enemyOutlinePresenter.SetVoidReveal(false);
        enemyOutlinePresenter = null;
    }

    private void UpdateEnemyHighlight(float elapsed)
    {
        if (enemyHighlight == null || highlightedOpponent == null)
            return;

        enemyHighlight.position = highlightedOpponent.transform.position +
            Vector3.up * PlayerMovement.StandingCenterHeight;
        enemyOutlinePresenter?.SetVoidRevealColor(EnemyOutlineColor(elapsed));
    }

    private static void CreateBlackParticles(Transform parent, Material material)
    {
        GameObject particleObject = new GameObject("Orbiting Black Matter", typeof(ParticleSystem));
        particleObject.transform.SetParent(parent, false);
        ParticleSystem particles = particleObject.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(-5.5f, -2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.75f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0f, 0f, 0f, 0.94f), new Color(0.08f, 0.025f, 0.12f, 0.98f));
        main.maxParticles = 240;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 58f;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 14f;
        shape.radiusThickness = 0.85f;
        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        particles.Play();
    }

    private static void CreateHaloLight(Transform parent)
    {
        GameObject lightObject = new GameObject("Void Photon Halo", typeof(Light));
        lightObject.transform.SetParent(parent, false);
        Light light = lightObject.GetComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.52f, 0.63f, 1f);
        light.range = 165f;
        light.intensity = 140f;
        light.shadows = LightShadows.None;
    }

    private void UpdateBlackHole(float elapsed)
    {
        if (rings == null)
            return;
        float reveal = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.7f));
        UpdateVisibleCore(elapsed, reveal);
        for (int ringIndex = 0; ringIndex < rings.Length; ringIndex++)
        {
            LineRenderer ring = rings[ringIndex];
            if (ring == null)
                continue;
            float radius = (4.6f + ringIndex * 0.68f) * reveal;
            float phase = elapsed * (0.7f + ringIndex * 0.16f) * (ringIndex % 2 == 0 ? 1f : -1f);
            for (int point = 0; point < ring.positionCount; point++)
            {
                float angle = point / (float)ring.positionCount * Mathf.PI * 2f + phase;
                float turbulence = Mathf.Sin(angle * (3f + ringIndex % 3) + elapsed * 2.1f) * 0.24f;
                ring.SetPosition(point, new Vector3(
                    Mathf.Cos(angle) * (radius + turbulence),
                    Mathf.Sin(angle * 2f + ringIndex) * (0.22f + ringIndex * 0.055f),
                    Mathf.Sin(angle) * (radius + turbulence) * 0.58f));
            }
        }

        for (int tendrilIndex = 0; tendrils != null && tendrilIndex < tendrils.Length; tendrilIndex++)
        {
            LineRenderer tendril = tendrils[tendrilIndex];
            float baseAngle = tendrilIndex / (float)tendrils.Length * Mathf.PI * 2f + elapsed * 0.22f;
            for (int point = 0; point < tendril.positionCount; point++)
            {
                float t = point / (float)(tendril.positionCount - 1);
                float radius = Mathf.Lerp(4.2f, 16f, t);
                float angle = baseAngle + t * 1.8f + Mathf.Sin(elapsed * 1.7f + t * 7f) * 0.14f;
                tendril.SetPosition(point, new Vector3(Mathf.Cos(angle) * radius,
                    Mathf.Sin(t * Mathf.PI) * 2.2f - t * 1.4f,
                    Mathf.Sin(angle) * radius * 0.62f));
            }
        }
    }

    private void SpawnSlashBurst(Vector3 arenaCenter, System.Random random)
    {
        float playableRadius = BoundaryArenaPresentation.Instance != null
            ? Mathf.Max(18f, BoundaryArenaPresentation.Instance.AuthoredPlayableRadius * 0.82f)
            : 26f;
        ResolveSplashSurface(arenaCenter, playableRadius, random,
            out Vector3 position, out Vector3 surfaceNormal);
        GameObject root = new GameObject("Void White Slash Splash");
        root.transform.SetParent(presentationRoot.transform, false);
        root.transform.SetPositionAndRotation(position + surfaceNormal * 0.14f,
            Quaternion.LookRotation(surfaceNormal, ResolveSurfaceUp(surfaceNormal)) *
            Quaternion.Euler(0f, 0f, (float)random.NextDouble() * 360f));

        Light slashLight = root.AddComponent<Light>();
        slashLight.type = LightType.Point;
        slashLight.color = new Color(0.78f, 0.88f, 1f);
        slashLight.range = 36f;
        slashLight.intensity = 32f;
        slashLight.shadows = LightShadows.None;

        int style = random.Next(0, 4);
        int count = 5 + random.Next(0, 8);
        LineRenderer[] lines = new LineRenderer[count];
        LineRenderer[] glows = new LineRenderer[count];
        Vector3[][][] variants = new Vector3[count][][];
        float[] baseWidths = new float[count];
        for (int index = 0; index < count; index++)
        {
            GameObject lineObject = new GameObject("White Ink Slash", typeof(LineRenderer));
            lineObject.transform.SetParent(root.transform, false);
            LineRenderer line = lineObject.GetComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 7;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.18f, 1f),
                new Keyframe(0.72f, 0.65f), new Keyframe(1f, 0f));
            line.widthMultiplier = 0.38f + (float)random.NextDouble() * 1.05f;
            line.sharedMaterial = brightMaterial;
            line.startColor = line.endColor = ColdWhite;
            float length = 8f + (float)random.NextDouble() * 24f;
            float verticalOffset = (index - count * 0.5f) *
                (0.5f + (float)random.NextDouble() * 1.15f);
            float lineAngle = style == 1
                ? index / (float)count * Mathf.PI * 2f + (float)random.NextDouble() * 0.35f
                : ((float)random.NextDouble() - 0.5f) * (style == 0 ? 0.5f : 2.5f);
            Vector2 direction = new Vector2(Mathf.Cos(lineAngle), Mathf.Sin(lineAngle));
            Vector2 tangent = new Vector2(-direction.y, direction.x);
            Vector2 origin = style == 1
                ? Vector2.zero
                : tangent * verticalOffset + new Vector2(
                    ((float)random.NextDouble() - 0.5f) * 4f,
                    ((float)random.NextDouble() - 0.5f) * 4f);
            // Lightning recipe: pre-draw a few jagged versions of this slash
            // (sharp alternating corners) and swap between them every 2 frames.
            Vector3[][] lineVariants = new Vector3[SlashVariantCount][];
            float curveAmount = (float)random.NextDouble() * (style == 2 ? 5f : 2f);
            float jitterAmount = style == 3 ? 2.2f : 0.7f;
            for (int variant = 0; variant < SlashVariantCount; variant++)
            {
                lineVariants[variant] = new Vector3[line.positionCount];
                float sign = random.NextDouble() < 0.5 ? -1f : 1f;
                for (int point = 0; point < line.positionCount; point++)
                {
                    float t = point / (float)(line.positionCount - 1);
                    float centeredT = style == 1 ? t : t - 0.5f;
                    float curve = Mathf.Sin(t * Mathf.PI) * curveAmount;
                    sign = -sign;
                    float zigzag = sign * (0.35f + (float)random.NextDouble() * 0.65f) *
                        jitterAmount * 0.6f * Mathf.Sin(t * Mathf.PI);
                    Vector2 point2 = origin + direction * (centeredT * length) +
                        tangent * (curve + zigzag);
                    lineVariants[variant][point] = new Vector3(point2.x, point2.y,
                        Mathf.Sin(t * Mathf.PI) * 0.035f);
                }
            }
            line.SetPositions(lineVariants[0]);
            variants[index] = lineVariants;
            baseWidths[index] = line.widthMultiplier;

            GameObject glowObject = new GameObject("White Ink Slash Glow", typeof(LineRenderer));
            glowObject.transform.SetParent(root.transform, false);
            LineRenderer glowLine = glowObject.GetComponent<LineRenderer>();
            glowLine.useWorldSpace = false;
            glowLine.positionCount = line.positionCount;
            glowLine.widthCurve = line.widthCurve;
            glowLine.widthMultiplier = line.widthMultiplier * 3.4f;
            glowLine.sharedMaterial = ImpactJuice.GlowLineMaterial();
            glowLine.startColor = glowLine.endColor = new Color(VoidBlue.r, VoidBlue.g, VoidBlue.b, 0.3f);
            glowLine.SetPositions(lineVariants[0]);
            glows[index] = glowLine;
            lines[index] = line;
        }

        slashBursts.Add(new SlashBurst
        {
            root = root,
            lines = lines,
            glows = glows,
            variants = variants,
            baseWidths = baseWidths,
            light = slashLight,
            startedAt = Time.time,
            lastVariant = 0
        });
        SfxManager.PlayVoidSlash(root.transform.position);
    }

    private void ResolveSplashSurface(Vector3 arenaCenter, float playableRadius,
        System.Random random, out Vector3 position, out Vector3 normal)
    {
        Camera localCamera = Camera.main;
        if (localCamera != null)
        {
            Ray visibleSurfaceRay = localCamera.ViewportPointToRay(new Vector3(
                0.12f + (float)random.NextDouble() * 0.76f,
                0.10f + (float)random.NextDouble() * 0.58f,
                0f));
            if (TryFindSplashSurface(visibleSurfaceRay.origin, visibleSurfaceRay.direction,
                    120f, out position, out normal))
                return;

            Vector3 cameraForward = Vector3.ProjectOnPlane(localCamera.transform.forward, Vector3.up);
            if (cameraForward.sqrMagnitude < 0.01f)
                cameraForward = Vector3.forward;
            cameraForward.Normalize();
            Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward);
            Vector3 visibleFloorSample = localCamera.transform.position +
                cameraForward * (7f + (float)random.NextDouble() * 20f) +
                cameraRight * (-9f + (float)random.NextDouble() * 18f);
            if (TryFindSplashSurface(visibleFloorSample + Vector3.up * 35f, Vector3.down,
                    80f, out position, out normal))
                return;
        }

        bool requestWall = random.NextDouble() < 0.42;
        float angle = (float)random.NextDouble() * Mathf.PI * 2f;
        Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        if (requestWall)
        {
            Vector3 origin = arenaCenter + Vector3.up *
                (2f + (float)random.NextDouble() * 11f);
            if (TryFindSplashSurface(origin, radial, playableRadius * 1.5f,
                    out position, out normal))
                return;
        }

        float radius = Mathf.Sqrt((float)random.NextDouble()) * playableRadius;
        Vector3 floorSample = arenaCenter + radial * radius;
        if (TryFindSplashSurface(floorSample + Vector3.up * 55f, Vector3.down, 110f,
                out position, out normal))
            return;

        position = floorSample + Vector3.up * 0.1f;
        normal = Vector3.up;
    }

    private bool TryFindSplashSurface(Vector3 origin, Vector3 direction, float distance,
        out Vector3 position, out Vector3 normal)
    {
        int hitCount = Physics.RaycastNonAlloc(origin, direction, splashSurfaceHits,
            distance, ~0, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.MaxValue;
        RaycastHit nearest = default;
        bool found = false;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit hit = splashSurfaceHits[index];
            Collider collider = hit.collider;
            if (collider == null || hit.distance >= nearestDistance ||
                collider.GetComponentInParent<PlayerMovement>() != null ||
                collider.GetComponentInParent<BoundaryHazard>() != null ||
                collider.GetComponentInParent<NetworkProjectilePhysics>() != null)
                continue;
            nearest = hit;
            nearestDistance = hit.distance;
            found = true;
        }

        position = found ? nearest.point : Vector3.zero;
        normal = found && nearest.normal.sqrMagnitude > 0.001f
            ? nearest.normal.normalized
            : Vector3.up;
        return found;
    }

    private static Vector3 ResolveSurfaceUp(Vector3 normal)
    {
        return Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.92f
            ? Vector3.forward
            : Vector3.up;
    }

    private void UpdateSlashBursts()
    {
        for (int index = slashBursts.Count - 1; index >= 0; index--)
        {
            SlashBurst burst = slashBursts[index];
            float age = Time.time - burst.startedAt;
            if (age >= SlashLifetimeSeconds || burst.root == null)
            {
                if (burst.root != null)
                    Destroy(burst.root);
                slashBursts.RemoveAt(index);
                continue;
            }
            float scale = Mathf.SmoothStep(0.15f, 1f, Mathf.Clamp01(age / 0.16f));
            burst.root.transform.localScale = Vector3.one * scale;
            float alpha = 1f - Mathf.Clamp01((age - 0.72f) /
                (SlashLifetimeSeconds - 0.72f));
            if (burst.light != null)
                burst.light.intensity = 32f * alpha * Mathf.Clamp01(age / 0.08f);
            // Start thick and bright with a quick flash, then thin out and fade.
            JaggedLightning.Lifecycle(age / SlashLifetimeSeconds, out float widthScale,
                out float lifeAlpha, out _);
            int variant = (Time.frameCount / JaggedLightning.FramesPerVariant) % SlashVariantCount;
            bool swap = variant != burst.lastVariant;
            burst.lastVariant = variant;
            for (int lineIndex = 0; lineIndex < burst.lines.Length; lineIndex++)
            {
                LineRenderer line = burst.lines[lineIndex];
                if (line == null)
                    continue;
                line.startColor = line.endColor = new Color(
                    ColdWhite.r, ColdWhite.g, ColdWhite.b, alpha);
                float width = burst.baseWidths != null ? burst.baseWidths[lineIndex] : line.widthMultiplier;
                line.widthMultiplier = width * widthScale;
                if (swap && burst.variants != null)
                    line.SetPositions(burst.variants[lineIndex][variant]);

                LineRenderer glowLine = burst.glows != null ? burst.glows[lineIndex] : null;
                if (glowLine == null)
                    continue;
                glowLine.widthMultiplier = width * 3.4f * Mathf.Lerp(1f, widthScale, 0.5f);
                glowLine.startColor = glowLine.endColor =
                    new Color(VoidBlue.r, VoidBlue.g, VoidBlue.b, 0.3f * alpha * Mathf.Min(1f, lifeAlpha));
                if (swap && burst.variants != null)
                    glowLine.SetPositions(burst.variants[lineIndex][variant]);
            }
        }
    }

    private void ApplyLocalSpeedModifier()
    {
        var source = GetComponent<BoundaryPlayerState>();
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        foreach (PlayerMovement player in players)
        {
            if (!player.HasSimulationAuthority)
                continue;
            if (source && source.IsAlly(player.GetComponent<BoundaryPlayerState>())) continue;
            modifiedLocalMovements.Add(player);
            speedModifierId = GetInstanceID();
            bool caster = player.transform.root == transform.root;
            player.SetExternalSpeedMultiplier(speedModifierId,
                caster ? CasterSpeedMultiplier : OpponentSpeedMultiplier);
        }
    }

    private static Vector3 ResolveArenaCenter(Vector3 fallback)
    {
        BoundaryMatchController match = BoundaryMatchController.Instance;
        return match != null ? match.ArenaCenter : fallback;
    }

    private static Material CreateMaterial(Color color, bool bright)
    {
        Shader shader = Shader.Find(bright ? "Sprites/Default" : "Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        Material material = new Material(shader) { name = bright ? "Void Luminous Material" : "Void Black Material" };
        material.SetColor("_Color", color);
        material.SetColor("_BaseColor", color);
        return material;
    }

    private static void RequestLocalFeedback()
    {
        Cam.FindLocalOwner()?.RequestVoidShake();
#if UNITY_IOS || UNITY_ANDROID
        Handheld.Vibrate();
#endif
    }

    public void EndDomainPresentation() => StopPresentation(false);

    private void StopPresentation(bool completed)
    {
        if (!completed && presentation != null)
            StopCoroutine(presentation);
        presentation = null;
        if (!BoundarySkyline.Enabled || renderStateUsers <= (hasRenderStateLease ? 1 : 0))
            SfxManager.StopVoidLoop();

        foreach (PlayerMovement movement in modifiedLocalMovements)
            if (movement != null) movement.RemoveExternalSpeedMultiplier(speedModifierId);
        modifiedLocalMovements.Clear();
        RestoreEnemyOutline();
        enemyHighlight = null;
        highlightedOpponent = null;

        if (hasRenderStateLease)
        {
            hasRenderStateLease = false;
            renderStateUsers = Mathf.Max(0, renderStateUsers - 1);
        }

        if (renderStateUsers == 0)
        {
            for (int index = 0; index < lights.Count; index++)
            {
                LightSnapshot snapshot = lights[index];
                if (snapshot.light != null)
                    snapshot.light.intensity = snapshot.intensity;
            }
            lights.Clear();

            if (renderStateCaptured)
            {
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
                RenderSettings.ambientSkyColor = previousAmbientSky;
                RenderSettings.ambientEquatorColor = previousAmbientEquator;
                RenderSettings.ambientGroundColor = previousAmbientGround;
                RenderSettings.fog = previousFog;
                RenderSettings.fogColor = previousFogColor;
                RenderSettings.fogDensity = previousFogDensity;
                renderStateCaptured = false;
            }
            BoundaryHazard.SetDarknessGlowForAll(false);
            BoundaryArenaPresentation.Instance?.SetVoidWallGlow(false);
        }

        slashBursts.Clear();
        if (presentationRoot != null)
            Destroy(presentationRoot);
        presentationRoot = null;
        if (volumeProfile != null)
            Destroy(volumeProfile);
        volumeProfile = null;
        if (brightMaterial != null)
            Destroy(brightMaterial);
        if (darkMaterial != null)
            Destroy(darkMaterial);
        if (domeMaterial != null)
            Destroy(domeMaterial);
        domeMaterial = null;
        brightMaterial = null;
        darkMaterial = null;
        rings = null;
        tendrils = null;
        photonRing = null;
        coreGlow = null;
        pullStream = null;
        pulledOpponent = null;
        if (starMaterial != null)
            Destroy(starMaterial);
        starMaterial = null;
        starfield = null;
    }

    private void OnDisable()
    {
        StopPresentation(false);
    }
}
