using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared, client-only "game feel" helpers used by every ability: presentation
/// hit-stop, white body flash, flinch, sparks, bursts, lingering aftermath,
/// screen flashes and trails.
///
/// Authority rules: nothing in this file changes physics, health, cooldowns,
/// Time.timeScale or network state, and every entry point is a no-op in batch
/// mode, so the dedicated server never runs any of it. Hit-stop freezes what
/// each client sees (player visuals, local camera pose, animators and particles)
/// for a few frames; the simulation underneath keeps running and the visuals
/// catch up when the freeze releases.
/// </summary>
public static class ImpactJuice
{
    public static readonly Color HotWhite = new Color(2.4f, 2.4f, 2.4f, 1f);

    private static Material sharedGlowMaterial;
    private static Texture2D softDotTexture;
    private static readonly Dictionary<int, float> LastHitStopAt = new Dictionary<int, float>();

    public static bool Enabled => !Application.isBatchMode;

    // ------------------------------------------------------------------ hit-stop

    /// <summary>
    /// How long a confirmed hit freezes the picture, by ability and damage.
    /// Pure so it can be unit tested; 0 means no freeze.
    /// </summary>
    public static float HitStopSeconds(AbilityId id, float damage)
    {
        switch (id)
        {
            case AbilityId.Slice:
                return 0.1f;
            case AbilityId.Bullseye:
                // The RPC notice arrives with no amount; the replicated health
                // drop then upgrades a center hit to the longer freeze.
                return damage >= BullseyeAbility.CenterDamage - 0.5f ? 0.11f : 0.05f;
            case AbilityId.Charge:
                return damage >= ChargeAbility.SecondTickDamage - 0.5f ? 0.09f : 0.05f;
            case AbilityId.Hollow:
                return 0.05f;
            case AbilityId.Void:
            case AbilityId.Grapple:
            case AbilityId.Teleport:
            case AbilityId.Base:
                return 0f;
            default:
                return damage > 0f ? 0.04f : 0f;
        }
    }

    /// <summary>
    /// Minimum gap between two hit-stops from the same ability. Hollow's beam
    /// reports damage every physics step, so it only freezes on first contact.
    /// </summary>
    public static float HitStopRepeatGap(AbilityId id)
    {
        return id == AbilityId.Hollow ? HollowAbility.BlastDuration + 0.25f : 0.12f;
    }

    /// <summary>
    /// Called by <see cref="AbilityFeedback"/> for every confirmed hit on both
    /// the attacker's and the victim's client.
    /// </summary>
    public static void OnConfirmedHit(AbilityId id, bool victimIsLocalPlayer, float damage) =>
        OnConfirmedHit(id, victimIsLocalPlayer, damage, null);

    internal static void OnConfirmedHit(AbilityId id, bool victimIsLocalPlayer, float damage, Vector3? contact)
    {
        if (!Enabled)
            return;

        // Slice's observer presentation owns the contact timeline on both
        // clients. Health replication must not schedule a second freeze.
        if (id == AbilityId.Slice)
            return;

        float seconds = HitStopSeconds(id, damage);
        if (seconds > 0f)
        {
            int key = (int)id;
            float now = Time.unscaledTime;
            bool upgrade = HitStopDriver.IsFrozen && seconds > HitStopDriver.CurrentRequest;
            if (upgrade || !LastHitStopAt.TryGetValue(key, out float last) ||
                now - last >= HitStopRepeatGap(id))
            {
                LastHitStopAt[key] = now;
                if (ColiseumMap.Selected && contact.HasValue && Cam.FindLocalOwner() is Cam camera &&
                    camera.isOwner && camera.GameplayCamera)
                    AnimeImpactRig.Present(camera, contact.Value, .6f, seconds, 9f);
                else
                    HitStop(seconds);
            }
        }

        if (!victimIsLocalPlayer || damage <= 0f)
            return;

        bool bigHit = (id == AbilityId.Bullseye && damage >= BullseyeAbility.CenterDamage - 0.5f) ||
            (id == AbilityId.Charge && damage >= ChargeAbility.SecondTickDamage - 0.5f);
        if (bigHit)
        {
            LocalShake(0.32f, 0.12f);
            ScreenFlash(new Color(1f, 1f, 1f, 1f), 0.32f, 0.16f);
        }
        else if (id == AbilityId.Bullseye || id == AbilityId.Charge)
        {
            ScreenFlash(new Color(1f, 1f, 1f, 1f), 0.18f, 0.1f);
        }
    }

    /// <summary>Lets a hit-stop freeze an ability's own particle effect.</summary>
    // A cinematic impact can hold the tracked camera sample on its own clock.
    internal static float DysonImpactOffset(float secondsAfterImpact, out float heldSeconds)
    {
        heldSeconds = 0f;
        if (!SettingsMenu.ScreenShakeEnabled || secondsAfterImpact < 0f) return 0f;
        heldSeconds = Mathf.Min(.048f, secondsAfterImpact);
        float shakeAge = secondsAfterImpact - heldSeconds;
        float decay = 1f - Mathf.InverseLerp(0f, .19f, shakeAge);
        return Mathf.Sin(shakeAge * 66f) * decay * .95f;
    }

    public static void RegisterForHitStop(GameObject effectRoot)
    {
        if (Enabled)
            HitStopParticles.Register(effectRoot);
    }

    /// <summary>Freezes player visuals, animators and particles for a few frames.</summary>
    public static void HitStop(float seconds)
    {
        if (Enabled && seconds > 0f)
            HitStopDriver.Request(seconds);
    }

    /// <summary>Shakes this client's own camera, respecting the screen shake setting.</summary>
    public static void LocalShake(float duration, float strength)
    {
        if (!Enabled)
            return;
        Cam.FindLocalOwner()?.RequestImpactShake(duration, strength);
    }

    /// <summary>The root transform of the player this client controls, if any.</summary>
    public static Transform LocalPlayerRoot()
    {
        Cam local = Cam.FindLocalOwner();
        if (local == null)
            return null;
        PlayerMovement movement = local.GetComponentInParent<PlayerMovement>();
        return movement != null ? movement.transform : local.transform.root;
    }

    // ------------------------------------------------------------------ body reactions

    /// <summary>Flashes a (non-local) player's body white and makes it flinch away from a point.</summary>
    public static void FlashAndFlinch(Transform playerRoot, Vector3 awayFrom, float strength,
        float flashSeconds = 0.09f)
    {
        if (!Enabled || playerRoot == null)
            return;
        PlayerHitReaction reaction = PlayerHitReaction.For(playerRoot);
        if (reaction == null)
            return;
        reaction.Flash(flashSeconds, Mathf.Clamp01(0.45f + strength * 0.55f));
        Vector3 away = playerRoot.position - awayFrom;
        reaction.Flinch(away, strength);
    }

    /// <summary>Lingering embers or electric crackle that follow a player's body.</summary>
    public static void Aftermath(Transform playerRoot, Color primary, Color secondary,
        float seconds, bool electric)
    {
        if (!Enabled || playerRoot == null || PlayerHitReaction.IsHiddenFromLocalCamera(playerRoot))
            return;
        PlayerAftermathFx.Attach(playerRoot, primary, secondary, seconds, electric);
    }

    // ------------------------------------------------------------------ world effects

    /// <summary>A one-shot spray of stretched spark particles.</summary>
    public static ParticleSystem Sparks(Vector3 position, Vector3 direction, Color primary,
        Color secondary, int count, float speed, float spreadDegrees, float size = 0.07f,
        float lifetime = 0.35f)
    {
        if (!Enabled || count <= 0)
            return null;

        GameObject host = new GameObject("Impact Sparks", typeof(ParticleSystem));
        Vector3 forward = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
        host.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward,
            Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up));
        ParticleSystem particles = host.GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.55f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startColor = new ParticleSystem.MinMaxGradient(primary, secondary);
        main.gravityModifier = 0.6f;
        main.maxParticles = Mathf.Max(8, count);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        ParticleSystem.ShapeModule shape = particles.shape;
        if (spreadDegrees >= 179f)
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = Mathf.Clamp(spreadDegrees * 0.5f, 1f, 89f);
            shape.radius = 0.04f;
        }

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = GlowMaterial();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.045f;
        renderer.lengthScale = 1.6f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        particles.Play();
        HitStopParticles.Register(particles);
        Object.Destroy(host, lifetime + 0.4f);
        return particles;
    }

    /// <summary>An expanding ring, a soft core flash and a point light pulse.</summary>
    public static void Burst(Vector3 position, Color color, float radius, float duration,
        float lightIntensity, bool faceCamera = true)
    {
        if (!Enabled)
            return;
        ImpactBurstFx.Spawn(position, color, radius, duration, lightIntensity, faceCamera,
            Vector3.up);
    }

    /// <summary>A flat expanding ring lying on a surface with the given normal.</summary>
    public static void GroundBurst(Vector3 position, Vector3 normal, Color color, float radius,
        float duration, float lightIntensity)
    {
        if (!Enabled)
            return;
        ImpactBurstFx.Spawn(position, color, radius, duration, lightIntensity, false,
            normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up);
    }

    /// <summary>A bright streak between two points that thins out and fades.</summary>
    public static void Streak(Vector3 from, Vector3 to, Color core, Color glow, float width,
        float duration)
    {
        if (!Enabled || (to - from).sqrMagnitude < 0.01f)
            return;
        ImpactStreakFx.Spawn(from, to, core, glow, width, duration);
    }

    /// <summary>Short, sharp radial lines for a confirmed Slice impact.</summary>
    public static void SliceBurstLines(Vector3 position, int seed)
    {
        if (!Enabled)
            return;

        Camera camera = Camera.main;
        Vector3 right = camera != null ? camera.transform.right : Vector3.right;
        Vector3 up = camera != null ? camera.transform.up : Vector3.up;
        const int spikeCount = 12;
        Color ember = new Color(2.5f, 0.18f, 0.06f, 0.95f);
        Color white = new Color(2.6f, 2.5f, 2.8f, 1f);
        for (int index = 0; index < spikeCount; index++)
        {
            float phase = index / (float)spikeCount * Mathf.PI * 2f;
            float jitter = Mathf.Sin(seed * 0.071f + index * 4.13f) * 0.12f;
            float angle = phase + jitter;
            Vector3 radial = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)).normalized;
            float length = 1.1f + 1.2f * Mathf.Abs(Mathf.Sin(seed * 0.037f + index * 2.41f));
            float inner = 0.08f + (index % 2) * 0.06f;
            Color ink = index % 4 == 0 ? white : (index % 3 == 0 ? Color.black : ember);
            ImpactStreakFx.Spawn(position + radial * inner, position + radial * length,
                ink, ember, index % 2 == 0 ? 0.055f : 0.038f, 0.18f);
        }
    }

    /// <summary>Adds a tapered comet trail to a moving presentation object.</summary>
    public static TrailRenderer AddTrail(GameObject target, Color head, Color tail, float width,
        float time, float minVertexDistance = 0.05f)
    {
        if (!Enabled || target == null)
            return null;

        GameObject trailObject = new GameObject("Comet Trail");
        trailObject.transform.SetParent(target.transform, false);
        TrailRenderer trail = trailObject.AddComponent<TrailRenderer>();
        trail.time = time;
        trail.minVertexDistance = minVertexDistance;
        trail.widthMultiplier = width;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.25f, 0.7f),
            new Keyframe(1f, 0f));
        trail.sharedMaterial = GlowLineMaterial();
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 1f) },
            new[] { new GradientAlphaKey(head.a, 0f), new GradientAlphaKey(tail.a * 0.6f, 0.4f),
                new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;
        trail.numCapVertices = 4;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        return trail;
    }

    /// <summary>
    /// A brief full-screen colour flash on this client. Respects the
    /// "Screen Flashes" setting (separate from screen shake).
    /// </summary>
    public static void ScreenFlash(Color color, float peakAlpha, float duration)
    {
        if (!Enabled || !SettingsMenu.ScreenFlashesEnabled)
            return;
        ScreenFlashOverlay.Flash(color, peakAlpha, duration);
    }

    // ------------------------------------------------------------------ shared assets

    /// <summary>
    /// One shared unlit, alpha-blended material (Sprites/Default, which every
    /// build includes). HDR vertex colours above 1 bloom like the existing
    /// ability effects. Never destroyed; it is shared by every juice effect.
    /// </summary>
    public static Material GlowMaterial()
    {
        if (sharedGlowMaterial != null)
            return sharedGlowMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        sharedGlowMaterial = new Material(shader) { name = "Impact Juice Glow (Runtime)" };
        sharedGlowMaterial.mainTexture = SoftDotTexture();
        return sharedGlowMaterial;
    }

    /// <summary>A plain white line material with no texture, for crisp lines.</summary>
    public static Material CreateLineMaterial(GameObject owner)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        Material material = new Material(shader) { name = "Impact Juice Line (Runtime)" };
        return owner != null ? AbilityRuntimeMaterialOwner.Track(owner, material) : material;
    }

    private static Material sharedGlowLineMaterial;
    private static Texture2D softBandTexture;

    /// <summary>
    /// Shared material for glow lines and trails: soft across the line's
    /// width, uniform along its length (LineRenderer/TrailRenderer map U along
    /// the length and V across it).
    /// </summary>
    public static Material GlowLineMaterial()
    {
        if (sharedGlowLineMaterial != null)
            return sharedGlowLineMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (softBandTexture == null)
        {
            const int height = 32;
            softBandTexture = new Texture2D(4, height, TextureFormat.RGBA32, false)
            {
                name = "Impact Juice Soft Band",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < height; y++)
            {
                float v = Mathf.Abs(y / (height - 1f) * 2f - 1f);
                float alpha = Mathf.Clamp01(1f - v);
                alpha = alpha * alpha * (3f - 2f * alpha);
                for (int x = 0; x < 4; x++)
                    softBandTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            softBandTexture.Apply(false, true);
        }
        sharedGlowLineMaterial = new Material(shader) { name = "Impact Juice Glow Line (Runtime)" };
        sharedGlowLineMaterial.mainTexture = softBandTexture;
        return sharedGlowLineMaterial;
    }

    private static Sprite softDotSprite;

    public static Sprite SoftDotSprite()
    {
        if (softDotSprite != null)
            return softDotSprite;
        Texture2D dot = SoftDotTexture();
        softDotSprite = Sprite.Create(dot, new Rect(0f, 0f, dot.width, dot.height),
            new Vector2(0.5f, 0.5f), dot.width);
        softDotSprite.name = "Impact Juice Soft Dot Sprite";
        return softDotSprite;
    }

    public static Texture2D SoftDotTexture()
    {
        if (softDotTexture != null)
            return softDotTexture;

        const int size = 32;
        softDotTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Impact Juice Soft Dot",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float distance = Vector2.Distance(new Vector2(x, y), center) / (size * 0.5f);
            float alpha = Mathf.Clamp01(1f - distance);
            alpha = alpha * alpha * (3f - 2f * alpha);
            softDotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
        }
        softDotTexture.Apply(false, true);
        return softDotTexture;
    }

    /// <summary>Clears per-match throttles. Called with AbilityFeedback.Reset.</summary>
    public static void Reset()
    {
        LastHitStopAt.Clear();
        HitStopDriver.ReleaseNow();
        HitStopParticles.Clear();
    }
}

/// <summary>
/// The particle systems a hit-stop may pause: the effects abilities spawn
/// (registered when they are created) plus whatever lives on the two players.
/// This replaces a scene-wide search on every freeze, which cost a frame spike
/// on mobile and also paused unrelated arena and HUD effects.
/// </summary>
public static class HitStopParticles
{
    public const int Capacity = 128;
    private static readonly List<ParticleSystem> Registered = new List<ParticleSystem>(Capacity);
    private static readonly List<ParticleSystem> Scratch = new List<ParticleSystem>(16);

    public static int Count => Registered.Count;

    /// <summary>Registers one ability effect so a hit-stop freezes it too.</summary>
    public static void Register(ParticleSystem system)
    {
        if (system == null || Application.isBatchMode)
            return;
        if (Registered.Count >= Capacity)
            PruneDestroyed();
        // Still full of live effects: drop the oldest rather than growing.
        if (Registered.Count >= Capacity)
            Registered.RemoveAt(0);
        Registered.Add(system);
    }

    /// <summary>Registers every particle system under an ability effect root.</summary>
    public static void Register(GameObject root)
    {
        if (root == null || Application.isBatchMode)
            return;
        Scratch.Clear();
        root.GetComponentsInChildren(true, Scratch);
        for (int index = 0; index < Scratch.Count; index++)
            Register(Scratch[index]);
        Scratch.Clear();
    }

    /// <summary>Removes destroyed effects. Returns how many remain.</summary>
    public static int PruneDestroyed()
    {
        for (int index = Registered.Count - 1; index >= 0; index--)
        {
            if (Registered[index] == null)
                Registered.RemoveAt(index);
        }
        return Registered.Count;
    }

    /// <summary>Copies the live registered systems into <paramref name="into"/>.</summary>
    public static void CopyLive(List<ParticleSystem> into)
    {
        PruneDestroyed();
        into.AddRange(Registered);
    }

    public static void Clear()
    {
        Registered.Clear();
    }
}

/// <summary>
/// Presentation-only hit-stop. Holds every player's "Visual" root at its world
/// pose, pauses player animators and pauses the ability and player particle
/// systems (see <see cref="HitStopParticles"/>), then restores them. It runs
/// after every other LateUpdate so it wins over network interpolation for the
/// frozen frames. Gameplay keeps simulating underneath.
/// </summary>
[DefaultExecutionOrder(32000)]
public sealed class HitStopDriver : MonoBehaviour
{
    public const float MaximumFreezeSeconds = 0.2f;
    private const int MaximumPausedParticleSystems = 160;

    private struct FrozenVisual
    {
        public Transform visual;
        public Vector3 worldPosition;
        public Quaternion worldRotation;
        public Vector3 localPosition;
        public Quaternion localRotation;
    }

    private struct FrozenAnimator
    {
        public Animator animator;
        public float speed;
    }

    private static HitStopDriver instance;
    private readonly List<FrozenVisual> visuals = new List<FrozenVisual>(4);
    private readonly List<FrozenAnimator> animators = new List<FrozenAnimator>(8);
    private readonly List<ParticleSystem> pausedParticles = new List<ParticleSystem>(64);
    private readonly List<ParticleSystem> candidates = new List<ParticleSystem>(64);
    private readonly List<Animator> animatorScratch = new List<Animator>(8);
    private readonly List<ParticleSystem> playerParticleScratch = new List<ParticleSystem>(16);
    private Transform frozenCamera;
    private Vector3 frozenCameraPosition;
    private Quaternion frozenCameraRotation;
    private float freezeUntil;
    private float currentRequest;
    private bool frozen;
    private bool freezeLocalCamera;
    private float cinematicHoldUntil;

    public static bool IsFrozen => instance != null && instance.frozen;
    public static float CurrentRequest => instance != null && instance.frozen ? instance.currentRequest : 0f;

    /// <summary>Pure rule: a new request may only extend a running freeze, never shorten it.</summary>
    public static float ExtendFreeze(float currentFreezeUntil, float now, float requestedSeconds)
    {
        float clamped = Mathf.Clamp(requestedSeconds, 0f, MaximumFreezeSeconds);
        return Mathf.Max(currentFreezeUntil, now + clamped);
    }

    public static void Request(float seconds, bool freezeCamera = false) =>
        BeginRequest(seconds, freezeCamera, BoundarySkyline.Enabled ? 0.08f : MaximumFreezeSeconds);

    // The stock-break clock is authoritative. Only the presentation is held here.
    public static void PhaseBreak(float seconds) => BeginRequest(seconds, true, 0.4f);

    internal static void BeginCinematicHold(float seconds) =>
        BeginRequest(seconds, false, seconds, cinematicHold: true);

    internal static void EndCinematicHold()
    {
        if (instance != null && instance.cinematicHoldUntil > 0f)
        {
            instance.cinematicHoldUntil = 0f;
            if (Time.unscaledTime >= instance.freezeUntil)
                instance.EndFreeze();
        }
    }

    private static void BeginRequest(float seconds, bool freezeCamera, float limit, bool cinematicHold = false)
    {
        if (Application.isBatchMode || seconds <= 0f)
            return;

        if (instance == null)
        {
            GameObject host = new GameObject("Hit Stop Driver");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<HitStopDriver>();
        }

        if (freezeCamera)
        {
            instance.freezeLocalCamera = true;
            if (instance.frozen)
                instance.CaptureLocalCamera();
        }

        float now = Time.unscaledTime;
        if (cinematicHold)
        {
            instance.cinematicHoldUntil = now + seconds;
        }
        else
        {
            instance.freezeUntil = Mathf.Max(instance.freezeUntil, now + Mathf.Min(seconds, limit));
            instance.currentRequest = Mathf.Max(instance.currentRequest, Mathf.Min(seconds, limit));
        }
        if (!instance.frozen)
            instance.BeginFreeze();
    }

    public static void RequestAfter(float delaySeconds, float seconds, bool freezeCamera = false)
    {
        if (Application.isBatchMode || seconds <= 0f)
            return;

        if (instance == null)
        {
            GameObject host = new GameObject("Hit Stop Driver");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<HitStopDriver>();
        }
        instance.StartCoroutine(instance.RequestAfterRoutine(delaySeconds, seconds, freezeCamera));
    }

    private IEnumerator RequestAfterRoutine(float delaySeconds, float seconds, bool freezeCamera)
    {
        if (delaySeconds > 0f)
            yield return new WaitForSecondsRealtime(delaySeconds);
        Request(seconds, freezeCamera);
    }

    public static void ReleaseNow()
    {
        if (instance != null && instance.frozen)
            instance.EndFreeze();
    }

    private void BeginFreeze()
    {
        frozen = true;
        if (freezeLocalCamera)
            CaptureLocalCamera();
        visuals.Clear();
        animators.Clear();
        pausedParticles.Clear();

        BoundaryPlayerState[] players = FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        for (int index = 0; index < players.Length; index++)
        {
            BoundaryPlayerState player = players[index];
            if (player == null)
                continue;
            Transform visual = player.transform.Find("Visual");
            if (visual != null)
            {
                visuals.Add(new FrozenVisual
                {
                    visual = visual,
                    worldPosition = visual.position,
                    worldRotation = visual.rotation,
                    localPosition = visual.localPosition,
                    localRotation = visual.localRotation
                });
            }

            animatorScratch.Clear();
            player.GetComponentsInChildren(animatorScratch);
            for (int animatorIndex = 0; animatorIndex < animatorScratch.Count; animatorIndex++)
            {
                Animator animator = animatorScratch[animatorIndex];
                if (animator == null)
                    continue;
                animators.Add(new FrozenAnimator { animator = animator, speed = animator.speed });
                animator.speed = 0f;
            }

            // Effects attached to the players (feet dust, aftermath embers...).
            // Unity clears the list it fills, so gather into scratch first.
            playerParticleScratch.Clear();
            player.GetComponentsInChildren(false, playerParticleScratch);
            candidates.AddRange(playerParticleScratch);
        }
        animatorScratch.Clear();
        playerParticleScratch.Clear();

        // Ability effects registered at spawn - no scene-wide search.
        HitStopParticles.CopyLive(candidates);
        for (int index = 0; index < candidates.Count && pausedParticles.Count < MaximumPausedParticleSystems; index++)
        {
            ParticleSystem system = candidates[index];
            if (system == null || !system.isPlaying || system.isPaused || system.main.useUnscaledTime ||
                pausedParticles.Contains(system))
                continue;
            system.Pause(false);
            pausedParticles.Add(system);
        }
        candidates.Clear();
    }

    private void CaptureLocalCamera()
    {
        Cam localCamera = Cam.FindLocalOwner();
        Camera view = localCamera != null ? localCamera.GameplayCamera : Camera.main;
        if (view == null)
            return;
        frozenCamera = view.transform;
        frozenCameraPosition = frozenCamera.position;
        frozenCameraRotation = frozenCamera.rotation;
    }

    private void EndFreeze()
    {
        frozen = false;
        currentRequest = 0f;
        freezeUntil = 0f;
        cinematicHoldUntil = 0f;
        frozenCamera = null;
        freezeLocalCamera = false;
        for (int index = 0; index < visuals.Count; index++)
        {
            FrozenVisual entry = visuals[index];
            if (entry.visual == null)
                continue;
            entry.visual.localPosition = entry.localPosition;
            entry.visual.localRotation = entry.localRotation;
        }
        visuals.Clear();

        for (int index = 0; index < animators.Count; index++)
        {
            FrozenAnimator entry = animators[index];
            if (entry.animator != null && entry.animator.speed == 0f)
                entry.animator.speed = entry.speed;
        }
        animators.Clear();

        for (int index = 0; index < pausedParticles.Count; index++)
        {
            ParticleSystem system = pausedParticles[index];
            if (system != null && system.isPaused)
                system.Play(false);
        }
        pausedParticles.Clear();
    }

    private void LateUpdate()
    {
        if (!frozen)
            return;

        float now = Time.unscaledTime;
        if (now >= Mathf.Max(freezeUntil, cinematicHoldUntil))
        {
            EndFreeze();
            return;
        }

        if (now >= freezeUntil)
        {
            currentRequest = 0f;
            freezeLocalCamera = false;
            frozenCamera = null;
        }

        for (int index = 0; index < visuals.Count; index++)
        {
            FrozenVisual entry = visuals[index];
            if (entry.visual != null)
                entry.visual.SetPositionAndRotation(entry.worldPosition, entry.worldRotation);
        }

        if (frozenCamera != null && now >= cinematicHoldUntil)
            frozenCamera.SetPositionAndRotation(frozenCameraPosition, frozenCameraRotation);
    }

    private void OnDisable()
    {
        if (frozen)
            EndFreeze();
    }
}

/// <summary>
/// Per-player white flash and flinch, seen by everyone except the player
/// themself (their own body is hidden from their first-person camera).
/// Flash clones mirror the skin renderers with a white unlit material and are
/// only enabled while flashing. Flinch is applied additively to Visual/Tilt in
/// LateUpdate and removed again, so it layers safely on top of Teleport's
/// spin or any other script that writes the same transform.
/// </summary>
[DefaultExecutionOrder(31000)]
[DisallowMultipleComponent]
public sealed class PlayerHitReaction : MonoBehaviour
{
    public const float FlashRepeatGap = 0.12f;
    private const float FlinchDuration = 0.22f;
    private const float MaximumFlinchDegrees = 16f;
    private const float MaximumFlinchOffset = 0.16f;

    private readonly List<Renderer> sources = new List<Renderer>(8);
    private readonly List<Renderer> clones = new List<Renderer>(8);
    private Material flashMaterial;
    private Shader normalFlashShader;
    private Color flashTint = ImpactJuice.HotWhite;
    private PlayerMovement movement;
    private Transform tilt;
    private float flashStartedAt = -10f;
    private float flashDuration;
    private float flashPeak;
    private bool flashing;
    private bool sliceSilhouette;
    private float sliceImpactUntil;

    private float flinchStartedAt = -10f;
    private float flinchStrength;
    private Vector3 flinchAxisLocal = Vector3.right;
    private Vector3 flinchOffsetLocal;
    private bool flinchWritten;
    private Quaternion baseRotation;
    private Vector3 basePosition;
    private Quaternion writtenRotation;
    private Vector3 writtenPosition;

    public static PlayerHitReaction For(Transform playerRoot)
    {
        if (playerRoot == null || Application.isBatchMode)
            return null;
        PlayerHitReaction reaction = playerRoot.GetComponent<PlayerHitReaction>();
        if (reaction == null)
            reaction = playerRoot.gameObject.AddComponent<PlayerHitReaction>();
        return reaction;
    }

    /// <summary>True for the player this client is looking out of (their body is hidden).</summary>
    public static bool IsHiddenFromLocalCamera(Transform playerRoot)
    {
        PlayerMovement movement = playerRoot != null ? playerRoot.GetComponent<PlayerMovement>() : null;
        return movement != null && movement.isOwner && !movement.IsCpuControlled;
    }

    /// <summary>
    /// Called on every client when any player's replicated health drops.
    /// This is the one place every damaging hit - including Hollow's beam
    /// ticks and Charge's two detonations - becomes a visible reaction.
    /// </summary>
    public static void ReportHealthDrop(BoundaryPlayerState victim, float drop)
    {
        if (victim == null || drop < 0.05f || Application.isBatchMode)
            return;
        Transform root = victim.transform;
        if (IsHiddenFromLocalCamera(root))
            return;

        Vector3 source = root.position - root.forward;
        if (BoundaryPlayerState.TryGetOpponent(victim, out BoundaryPlayerState opponent) && opponent != null)
            source = opponent.transform.position;

        float strength = FlinchStrengthForDamage(drop);
        PlayerHitReaction reaction = For(root);
        if (reaction == null)
            return;

        // A stream of tiny ticks (Hollow's beam) becomes a gentle pulse of at
        // most ~3 flashes a second instead of a strobe; distinct hits flash hard.
        bool stream = IsDamageStreamTick(drop);
        reaction.Flash(stream ? 0.14f : 0.06f + strength * 0.06f,
            stream ? 0.4f : Mathf.Clamp01(0.45f + strength * 0.55f),
            stream ? StreamFlashRepeatGap : FlashRepeatGap);
        reaction.Flinch(root.position - source, stream ? 0.35f : strength);
    }

    public const float StreamFlashRepeatGap = 0.34f;

    /// <summary>Pure: small per-tick drops come from a continuous damage source.</summary>
    public static bool IsDamageStreamTick(float drop)
    {
        return drop > 0f && drop < 2f;
    }

    /// <summary>Pure: 0..1 flinch/flash strength for a single health drop.</summary>
    public static float FlinchStrengthForDamage(float drop)
    {
        if (drop <= 0f)
            return 0f;
        return Mathf.Clamp01(0.25f + drop / 14f);
    }

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
    }

    public void Flash(float duration, float peak)
    {
        Flash(duration, peak, FlashRepeatGap);
    }

    public void Flash(float duration, float peak, float minimumGap)
    {
        if (IsHiddenFromLocalCamera(transform))
            return;
        float now = Time.unscaledTime;
        if (now < sliceImpactUntil)
            return;
        bool stronger = peak > flashPeak + 0.05f && flashing;
        if (!stronger && now - flashStartedAt < minimumGap)
            return;

        EnsureClones();
        if (clones.Count == 0)
            return;

        if (normalFlashShader != null)
        {
            flashMaterial.shader = normalFlashShader;
            flashMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        }
        flashTint = ImpactJuice.HotWhite;
        sliceSilhouette = false;
        flashStartedAt = now;
        flashDuration = Mathf.Max(0.03f, duration);
        flashPeak = Mathf.Clamp01(peak);
        flashing = true;
        SetClonesEnabled(true);
        ApplyFlashAlpha(flashPeak);
    }

    public void PrepareSliceImpact(float seconds)
    {
        sliceImpactUntil = Time.unscaledTime + seconds;
        flashing = false;
        SetClonesEnabled(false);
    }

    /// <summary>Held black/white cutout synchronized with Slice's impact plates.</summary>
    public void FlashSilhouette(float duration)
    {
        if (!IsHiddenFromLocalCamera(transform)) FlashCinematicSilhouette(duration);
    }

    internal void FlashCinematicSilhouette(float duration)
    {
        EnsureClones();
        if (clones.Count == 0)
            return;

        Shader silhouetteShader = SliceAirFracture.InversionShader;
        if (silhouetteShader != null)
        {
            flashMaterial.shader = silhouetteShader;
            flashMaterial.SetFloat("_Silhouette", 1f);
            flashMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            flashMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        }
        flashTint = Color.black;
        sliceSilhouette = true;
        sliceImpactUntil = Time.unscaledTime + duration;
        flashStartedAt = Time.unscaledTime;
        flashDuration = Mathf.Max(0.03f, duration);
        flashPeak = 1f;
        flashing = true;
        SetClonesEnabled(true);
        ApplyFlashAlpha(flashPeak);
    }

    public void Flinch(Vector3 worldAwayDirection, float strength)
    {
        if (IsHiddenFromLocalCamera(transform))
            return;
        if (tilt == null)
            tilt = transform.Find("Visual/Tilt") ?? transform.Find("Visual");
        if (tilt == null || tilt.parent == null)
            return;

        Vector3 away = Vector3.ProjectOnPlane(worldAwayDirection, Vector3.up);
        if (away.sqrMagnitude < 0.0001f)
            away = -transform.forward;
        away.Normalize();

        // Lean the top of the body away from the hit: rotate around the axis
        // perpendicular to the push and the up vector.
        Vector3 worldAxis = Vector3.Cross(Vector3.up, away).normalized;
        float progress = (Time.unscaledTime - flinchStartedAt) / FlinchDuration;
        // Repeated hits while still leaning (a damage stream) only deepen the
        // current flinch; restarting from rest every tick would jitter.
        if (progress >= 0f && progress < 0.5f)
        {
            flinchStrength = Mathf.Max(flinchStrength, Mathf.Clamp01(strength));
            return;
        }
        flinchAxisLocal = tilt.parent.InverseTransformDirection(worldAxis);
        flinchOffsetLocal = tilt.parent.InverseTransformDirection(away) * MaximumFlinchOffset;
        flinchStrength = Mathf.Clamp01(strength);
        flinchStartedAt = Time.unscaledTime;
    }


    /// <summary>Pure envelope: a fast snap back, then an eased return to rest.</summary>
    public static float FlinchEnvelope(float progress)
    {
        if (progress <= 0f || progress >= 1f)
            return 0f;
        const float attack = 0.18f;
        if (progress < attack)
            return Mathf.SmoothStep(0f, 1f, progress / attack);
        return 1f - Mathf.SmoothStep(0f, 1f, (progress - attack) / (1f - attack));
    }

    private void LateUpdate()
    {
        // During hit-stop the flash holds at full white and the flinch waits;
        // both play out once the freeze releases (freeze, then react).
        if (HitStopDriver.IsFrozen)
        {
            float held = Time.unscaledDeltaTime;
            if (flashing && !sliceSilhouette)
                flashStartedAt += held;
            if (Time.unscaledTime - flinchStartedAt < FlinchDuration)
                flinchStartedAt += held;
        }
        UpdateFlash();
        UpdateFlinch();
    }

    private void UpdateFlash()
    {
        if (!flashing)
            return;
        float progress = (Time.unscaledTime - flashStartedAt) / flashDuration;
        if (progress >= 1f)
        {
            flashing = false;
            SetClonesEnabled(false);
            return;
        }
        if (sliceSilhouette)
            ApplySliceImpactFrame(Time.unscaledTime - flashStartedAt);
        else
            ApplyFlashAlpha(flashPeak * (1f - progress * progress));
    }

    public void ApplySliceImpactFrame(float age)
    {
        flashTint = SettingsMenu.ScreenFlashesEnabled && SliceImpactInversionFlash.IsInvertedPhase(age)
            ? Color.white : Color.black;
        float fade = Mathf.InverseLerp(0.13f, flashDuration, age);
        ApplyFlashAlpha(1f - Mathf.SmoothStep(0f, 1f, fade));
    }

    private void UpdateFlinch()
    {
        if (tilt == null)
            return;

        // Undo last frame's offset only if nothing else rewrote the transform.
        Quaternion currentRotation = tilt.localRotation;
        Vector3 currentPosition = tilt.localPosition;
        if (flinchWritten)
        {
            if (currentRotation == writtenRotation)
                currentRotation = baseRotation;
            if (currentPosition == writtenPosition)
                currentPosition = basePosition;
        }

        float progress = (Time.unscaledTime - flinchStartedAt) / FlinchDuration;
        float envelope = FlinchEnvelope(progress) * flinchStrength;
        if (envelope <= 0f)
        {
            if (flinchWritten)
            {
                tilt.localRotation = currentRotation;
                tilt.localPosition = currentPosition;
                flinchWritten = false;
            }
            return;
        }

        baseRotation = currentRotation;
        basePosition = currentPosition;
        tilt.localRotation = Quaternion.AngleAxis(MaximumFlinchDegrees * envelope, flinchAxisLocal) *
            currentRotation;
        tilt.localPosition = currentPosition + flinchOffsetLocal * envelope;
        writtenRotation = tilt.localRotation;
        writtenPosition = tilt.localPosition;
        flinchWritten = true;
    }

    private void EnsureClones()
    {
        bool valid = clones.Count > 0;
        for (int index = 0; valid && index < clones.Count; index++)
            valid = clones[index] != null && sources[index] != null;
        if (valid)
            return;

        DestroyClones();
        if (flashMaterial == null)
        {
            flashMaterial = ImpactJuice.CreateLineMaterial(null);
            normalFlashShader = flashMaterial.shader;
            flashMaterial.name = "Player Hit Flash (Runtime)";
            flashMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        }

        // Same skin roots the red outline uses: the body under Visual and the eyes.
        AddClonesUnder(transform.Find("Visual"));
        AddClonesUnder(transform.Find("eye"));
    }

    private void AddClonesUnder(Transform skinRoot)
    {
        if (skinRoot == null)
            return;
        Renderer[] renderers = skinRoot.GetComponentsInChildren<Renderer>(true);
        for (int index = 0; index < renderers.Length; index++)
        {
            Renderer source = renderers[index];
            if (!CanFlash(source))
                continue;
            Renderer clone = CreateClone(source);
            if (clone == null)
                continue;
            sources.Add(source);
            clones.Add(clone);
        }
    }

    private static bool CanFlash(Renderer renderer)
    {
        if (renderer == null || renderer is ParticleSystemRenderer || renderer is LineRenderer ||
            renderer is TrailRenderer || renderer.GetComponentInParent<Canvas>() != null ||
            renderer.GetComponentInParent<PlayerOutlineCloneMarker>() != null ||
            renderer.GetComponentInParent<PlayerHitFlashCloneMarker>() != null ||
            renderer.GetComponentInParent<FirstPersonArmPresentation>() != null)
            return false;
        return renderer is SkinnedMeshRenderer ||
            (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>() != null);
    }

    private Renderer CreateClone(Renderer source)
    {
        GameObject clone = new GameObject(source.name + " Hit Flash");
        Transform sourceTransform = source.transform;
        clone.layer = source.gameObject.layer;
        clone.transform.SetParent(sourceTransform.parent, false);
        clone.transform.localPosition = sourceTransform.localPosition;
        clone.transform.localRotation = sourceTransform.localRotation;
        clone.transform.localScale = sourceTransform.localScale;
        clone.AddComponent<PlayerHitFlashCloneMarker>();

        Renderer renderer = null;
        int subMeshCount = 1;
        if (source is SkinnedMeshRenderer sourceSkin)
        {
            SkinnedMeshRenderer skin = clone.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = sourceSkin.sharedMesh;
            skin.bones = sourceSkin.bones;
            skin.rootBone = sourceSkin.rootBone;
            skin.localBounds = sourceSkin.localBounds;
            skin.updateWhenOffscreen = true;
            renderer = skin;
            if (sourceSkin.sharedMesh != null)
                subMeshCount = Mathf.Max(1, sourceSkin.sharedMesh.subMeshCount);
        }
        else if (source.GetComponent<MeshFilter>() is MeshFilter sourceFilter)
        {
            clone.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
            renderer = clone.AddComponent<MeshRenderer>();
            if (sourceFilter.sharedMesh != null)
                subMeshCount = Mathf.Max(1, sourceFilter.sharedMesh.subMeshCount);
        }

        if (renderer == null)
        {
            Destroy(clone);
            return null;
        }

        Material[] materials = new Material[subMeshCount];
        for (int index = 0; index < materials.Length; index++)
            materials[index] = flashMaterial;
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        renderer.enabled = false;
        return renderer;
    }

    private void SetClonesEnabled(bool enabled)
    {
        for (int index = 0; index < clones.Count; index++)
        {
            Renderer clone = clones[index];
            Renderer source = index < sources.Count ? sources[index] : null;
            if (clone != null)
                clone.enabled = enabled && source != null && source.enabled &&
                    source.gameObject.activeInHierarchy;
        }
    }

    private void ApplyFlashAlpha(float alpha)
    {
        if (flashMaterial == null)
            return;
        Color color = new Color(flashTint.r, flashTint.g, flashTint.b, Mathf.Clamp01(alpha));
        flashMaterial.color = color;
        if (flashMaterial.HasProperty("_BaseColor"))
            flashMaterial.SetColor("_BaseColor", color);
    }

    private void DestroyClones()
    {
        for (int index = 0; index < clones.Count; index++)
            if (clones[index] != null)
            {
                if (Application.isPlaying) Destroy(clones[index].gameObject);
                else DestroyImmediate(clones[index].gameObject);
            }
        clones.Clear();
        sources.Clear();
    }

    private void OnDisable()
    {
        flashing = false;
        SetClonesEnabled(false);
        if (flinchWritten && tilt != null)
        {
            if (tilt.localRotation == writtenRotation)
                tilt.localRotation = baseRotation;
            if (tilt.localPosition == writtenPosition)
                tilt.localPosition = basePosition;
        }
        flinchWritten = false;
    }

    private void OnDestroy()
    {
        DestroyClones();
        if (flashMaterial != null)
        {
            if (Application.isPlaying) Destroy(flashMaterial);
            else DestroyImmediate(flashMaterial);
        }
    }
}

/// <summary>Marks hit-flash clone renderers so the outline and flash systems skip them.</summary>
public sealed class PlayerHitFlashCloneMarker : MonoBehaviour
{
}

/// <summary>Lingering embers / electric crackle that follow a player for a few seconds.</summary>
public sealed class PlayerAftermathFx : MonoBehaviour
{
    private ParticleSystem particles;
    private Light glow;
    private float startedAt;
    private float duration;
    private float baseLight;
    private bool electric;
    private Color primary;

    public static void Attach(Transform playerRoot, Color primary, Color secondary, float seconds,
        bool electric)
    {
        string name = electric ? "Electric Aftermath" : "Ember Aftermath";
        Transform existing = playerRoot.Find(name);
        PlayerAftermathFx fx = existing != null ? existing.GetComponent<PlayerAftermathFx>() : null;
        if (fx == null)
        {
            GameObject host = new GameObject(name, typeof(ParticleSystem));
            host.transform.SetParent(playerRoot, false);
            host.transform.localPosition = Vector3.up * PlayerMovement.StandingCenterHeight * 0.7f;
            fx = host.AddComponent<PlayerAftermathFx>();
            fx.Build(primary, secondary, electric);
        }
        fx.Restart(Mathf.Max(0.3f, seconds));
    }

    private void Build(Color primaryColor, Color secondaryColor, bool isElectric)
    {
        electric = isElectric;
        primary = primaryColor;
        particles = GetComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(electric ? 0.12f : 0.5f, electric ? 0.24f : 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(electric ? 2.5f : 0.4f, electric ? 6f : 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(electric ? 0.05f : 0.06f, electric ? 0.12f : 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(primaryColor, secondaryColor);
        main.gravityModifier = electric ? 0f : -0.18f;
        main.maxParticles = 120;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = electric ? 70f : 34f;

        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = PlayerMovement.ScaleDistance(0.42f);

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = particles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        ParticleSystemRenderer renderer = GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = ImpactJuice.GlowMaterial();
        renderer.renderMode = electric ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        renderer.velocityScale = electric ? 0.06f : 0f;
        renderer.lengthScale = electric ? 2.2f : 1f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        glow = gameObject.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(Mathf.Min(1f, primaryColor.r), Mathf.Min(1f, primaryColor.g),
            Mathf.Min(1f, primaryColor.b));
        glow.range = 3.5f;
        glow.shadows = LightShadows.None;
        baseLight = electric ? 5f : 3.5f;
    }

    private void Restart(float seconds)
    {
        startedAt = Time.time;
        duration = seconds;
        if (!particles.isPlaying)
            particles.Play();
        enabled = true;
    }

    private void Update()
    {
        float progress = (Time.time - startedAt) / duration;
        if (progress >= 1f)
        {
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (glow != null)
                glow.intensity = 0f;
            Destroy(gameObject, 1.2f);
            enabled = false;
            return;
        }

        // Burn down: strong at first, then dying embers.
        float remaining = 1f - progress;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = (electric ? 70f : 34f) * remaining;
        if (glow != null)
        {
            float flicker = electric
                ? (Mathf.PerlinNoise(Time.time * 30f, 0.3f) > 0.45f ? 1f : 0.2f)
                : 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 7f, 1.7f);
            glow.intensity = baseLight * remaining * flicker;
        }
    }
}

/// <summary>Expanding ring + soft flash + light pulse.</summary>
public sealed class ImpactBurstFx : MonoBehaviour
{
    private const int RingPoints = 40;
    private LineRenderer ring;
    private SpriteRenderer flash;
    private Light pulse;
    private Color color;
    private float radius;
    private float duration;
    private float lightIntensity;
    private float startedAt;
    private bool faceCamera;

    public static void Spawn(Vector3 position, Color color, float radius, float duration,
        float lightIntensity, bool faceCamera, Vector3 normal)
    {
        GameObject host = new GameObject("Impact Burst");
        host.transform.position = position;
        if (!faceCamera)
            host.transform.rotation = Quaternion.FromToRotation(Vector3.forward, normal);
        ImpactBurstFx fx = host.AddComponent<ImpactBurstFx>();
        fx.Build(color, radius, duration, lightIntensity, faceCamera);
    }

    private void Build(Color burstColor, float burstRadius, float burstDuration, float intensity,
        bool billboard)
    {
        color = burstColor;
        radius = Mathf.Max(0.1f, burstRadius);
        duration = Mathf.Max(0.05f, burstDuration);
        lightIntensity = intensity;
        faceCamera = billboard;
        startedAt = Time.time;

        GameObject ringObject = new GameObject("Burst Ring");
        ringObject.transform.SetParent(transform, false);
        ring = ringObject.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = RingPoints;
        ring.numCornerVertices = 2;
        ring.sharedMaterial = ImpactJuice.CreateLineMaterial(ringObject);
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        GameObject flashObject = new GameObject("Burst Core Flash");
        flashObject.transform.SetParent(transform, false);
        flash = flashObject.AddComponent<SpriteRenderer>();
        flash.sprite = ImpactJuice.SoftDotSprite();
        flash.sharedMaterial = ImpactJuice.GlowMaterial();

        if (lightIntensity > 0f)
        {
            pulse = gameObject.AddComponent<Light>();
            pulse.type = LightType.Point;
            pulse.color = new Color(Mathf.Min(1f, color.r), Mathf.Min(1f, color.g), Mathf.Min(1f, color.b));
            pulse.range = radius * 3f;
            pulse.shadows = LightShadows.None;
        }
        Apply(0f);
    }

    private void LateUpdate()
    {
        if (HitStopDriver.IsFrozen)
        {
            startedAt += Time.deltaTime;
            return;
        }

        float progress = (Time.time - startedAt) / duration;
        if (progress >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        Apply(progress);
    }

    private void Apply(float progress)
    {
        if (faceCamera)
        {
            Camera camera = Camera.main;
            if (camera != null)
                transform.rotation = Quaternion.LookRotation(transform.position - camera.transform.position);
        }

        float eased = 1f - (1f - progress) * (1f - progress);
        float fade = 1f - progress;
        float ringRadius = Mathf.Lerp(radius * 0.2f, radius, eased);
        for (int index = 0; index < RingPoints; index++)
        {
            float angle = index / (float)RingPoints * Mathf.PI * 2f;
            ring.SetPosition(index, new Vector3(Mathf.Cos(angle) * ringRadius,
                Mathf.Sin(angle) * ringRadius, 0f));
        }
        ring.widthMultiplier = Mathf.Lerp(radius * 0.16f, radius * 0.02f, eased);
        ring.startColor = ring.endColor = new Color(color.r, color.g, color.b, fade);

        float flashFade = Mathf.Clamp01(1f - progress * 2.4f);
        flash.transform.localScale = Vector3.one * radius * Mathf.Lerp(0.9f, 1.4f, progress);
        flash.color = new Color(Mathf.Max(1f, color.r * 1.4f), Mathf.Max(1f, color.g * 1.4f),
            Mathf.Max(1f, color.b * 1.4f), flashFade * 0.9f);

        if (pulse != null)
            pulse.intensity = lightIntensity * flashFade;
    }
}

/// <summary>A straight bright streak between two points that thins and fades.</summary>
public sealed class ImpactStreakFx : MonoBehaviour
{
    private LineRenderer core;
    private LineRenderer glow;
    private Color coreColor;
    private Color glowColor;
    private float width;
    private float duration;
    private float startedAt;

    public static void Spawn(Vector3 from, Vector3 to, Color core, Color glow, float width,
        float duration)
    {
        GameObject host = new GameObject("Impact Streak");
        host.transform.position = from;
        ImpactStreakFx fx = host.AddComponent<ImpactStreakFx>();
        fx.Build(from, to, core, glow, width, duration);
    }

    private void Build(Vector3 from, Vector3 to, Color coreTint, Color glowTint, float streakWidth,
        float streakDuration)
    {
        coreColor = coreTint;
        glowColor = glowTint;
        width = Mathf.Max(0.01f, streakWidth);
        duration = Mathf.Max(0.05f, streakDuration);
        startedAt = Time.time;
        glow = CreateLine("Streak Glow", from, to, ImpactJuice.GlowLineMaterial());
        core = CreateLine("Streak Core", from, to, ImpactJuice.CreateLineMaterial(gameObject));
        Apply(0f);
    }

    private LineRenderer CreateLine(string name, Vector3 from, Vector3 to, Material material)
    {
        GameObject lineObject = new GameObject(name);
        lineObject.transform.SetParent(transform, false);
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.numCapVertices = 6;
        line.sharedMaterial = material;
        // Thicker toward the destination, tapering at the origin.
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.7f, 1f),
            new Keyframe(1f, 0.6f));
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void LateUpdate()
    {
        if (HitStopDriver.IsFrozen)
        {
            startedAt += Time.deltaTime;
            return;
        }

        float progress = (Time.time - startedAt) / duration;
        if (progress >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        Apply(progress);
    }

    private void Apply(float progress)
    {
        float fade = 1f - Mathf.SmoothStep(0f, 1f, progress);
        float thin = Mathf.Lerp(1f, 0.15f, progress);
        core.widthMultiplier = width * thin;
        glow.widthMultiplier = width * 4.5f * Mathf.Lerp(1f, 0.4f, progress);
        core.startColor = core.endColor = new Color(coreColor.r, coreColor.g, coreColor.b, fade);
        glow.startColor = glow.endColor = new Color(glowColor.r, glowColor.g, glowColor.b,
            glowColor.a * fade);
    }
}

/// <summary>One reusable full-screen overlay that flashes a colour and fades out.</summary>
public sealed class ScreenFlashOverlay : MonoBehaviour
{
    private static ScreenFlashOverlay instance;
    private Image image;
    private Color color;
    private float peak;
    private float duration;
    private float startedAt;

    public static void Flash(Color flashColor, float peakAlpha, float flashDuration)
    {
        if (instance == null)
        {
            GameObject host = new GameObject("Impact Screen Flash", typeof(Canvas));
            DontDestroyOnLoad(host);
            Canvas canvas = host.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Under the bullseye overlays (31900+) so their callouts stay readable.
            canvas.sortingOrder = 31800;
            GameObject imageObject = new GameObject("Flash", typeof(RectTransform),
                BoundarySkyline.Enabled ? typeof(CityImpactFlash) : typeof(Image));
            imageObject.transform.SetParent(host.transform, false);
            Image flashImage = imageObject.GetComponent<Image>();
            flashImage.raycastTarget = false;
            RectTransform rect = flashImage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            instance = host.AddComponent<ScreenFlashOverlay>();
            instance.image = flashImage;
        }

        float now = Time.unscaledTime;
        float remaining = instance.CurrentAlpha(now);
        if (peakAlpha < remaining)
            return;
        instance.color = flashColor;
        instance.peak = Mathf.Clamp01(peakAlpha);
        instance.duration = Mathf.Max(0.03f, flashDuration);
        instance.startedAt = now;
        instance.enabled = true;
        instance.image.enabled = true;
        instance.Apply(now);
    }

    private float CurrentAlpha(float now)
    {
        if (!enabled || duration <= 0f)
            return 0f;
        float progress = (now - startedAt) / duration;
        return progress >= 1f ? 0f : peak * (1f - progress) * (1f - progress);
    }

    private void Update()
    {
        Apply(Time.unscaledTime);
    }

    private void Apply(float now)
    {
        float alpha = CurrentAlpha(now);
        if (alpha <= 0f)
        {
            image.enabled = false;
            enabled = false;
            return;
        }
        image.color = new Color(color.r, color.g, color.b, alpha);
    }
}

// Keep the attacker's silhouette readable at the crosshair during a bright hit.
// Eight vertices share the regular UI material and follow any phone aspect ratio.
public sealed class CityImpactFlash : Image
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        var edge = (Color32)color;
        var center = edge;
        center.a = (byte)Mathf.RoundToInt(edge.a * 0.2f);
        Vector2 mid = rect.center;
        for (int ring = 0; ring < 2; ring++)
        {
            float fraction = ring == 0 ? 1f : 0.36f;
            var tint = ring == 0 ? edge : center;
            for (int i = 0; i < 4; i++)
            {
                float x = (i < 2 ? -1 : 1) * rect.width * 0.5f * fraction;
                float y = (i == 0 || i == 3 ? -1 : 1) * rect.height * 0.5f * fraction;
                mesh.AddVert(mid + new Vector2(x, y), tint, Vector2.zero);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            int next = (i + 1) % 4;
            mesh.AddTriangle(i, next, 4 + next);
            mesh.AddTriangle(i, 4 + next, 4 + i);
        }
        mesh.AddTriangle(4, 5, 6);
        mesh.AddTriangle(6, 7, 4);
    }
}
