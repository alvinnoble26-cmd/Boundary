using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class VoidFlagshipController : MonoBehaviour
{
    internal const float Altitude = 29f;
    // Each existing CityPanels row carries eight two-bit slots in an exactly representable
    // ushort. Negative keys are outside the city's panel index space on released clients.
    private const int DeflectionRow = -4;
    private const int PoolSize = 30;
    private const float Lifetime = 1.7f;
    [SerializeField] internal VoidFlagshipDestructiblePart[] modules;
    [SerializeField] internal Transform absorptionAnchor;
    [SerializeField] internal ParticleSystem sparks, burst, trail;
    [SerializeField] internal AudioSource[] emitters;
    [SerializeField] internal Material hullMaterial;
    internal Collider SuspensionHull { get; private set; }
    private MaterialPropertyBlock properties;
    private readonly Chunk[] chunks = new Chunk[PoolSize];
    private int nextChunk, nextAudio;
    private bool visuals;
    private float nextLeak;

    private struct Chunk
    {
        internal Transform node;
        internal MeshFilter skin;
        internal Vector3 start, spin, kick;
        internal Quaternion rotation;
        internal float age;
        internal bool active;
    }

    internal static VoidFlagshipController Install(Transform root, bool visuals)
    {
        var prefab = Resources.Load<VoidFlagshipController>("Boundary/VoidFlagship");
        var ship = Instantiate(prefab, root, false);
        ship.transform.localPosition = Vector3.up * Altitude;
        ship.Configure(visuals);
        return ship;
    }

    internal void Configure(bool show)
    {
        properties ??= new MaterialPropertyBlock();
        visuals = show;
        SuspensionHull = transform.Find("Core_Indestructible_Tether")?.GetComponent<Collider>();
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            renderer.enabled = show;
        if (show && !chunks[0].node)
        {
            for (int i = 0; i < PoolSize; ++i)
            {
                var obj = new GameObject("Pooled flagship shard");
                obj.SetActive(false);
                obj.transform.SetParent(transform, false);
                chunks[i].node = obj.transform;
                chunks[i].skin = obj.AddComponent<MeshFilter>();
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = hullMaterial;
                properties.SetFloat("_DamageTier", 3);
                renderer.SetPropertyBlock(properties);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
        ResetParts();
    }

    internal void ResetParts()
    {
        foreach (var part in modules) part.Present(0, properties, visuals);
        for (int i = 0; i < chunks.Length; ++i)
            if (chunks[i].active) Recycle(ref chunks[i]);
        if (!visuals) return;
        sparks.Clear(); burst.Clear(); trail.Clear();
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    internal bool Hit(BoundaryMatchController match, Collider surface, Vector3 point, float amount)
    {
        if (!match || !match.isServer || !match.isSpawned || match.gameObject.scene != gameObject.scene ||
            !surface || !surface.enabled || !surface.transform.IsChildOf(transform) || !(amount > 0)) return false;
        if (!surface.TryGetComponent(out VoidFlagshipDestructiblePart part))
        {
            match.CityPanels[DeflectionRow] = new CityPanelState { impulse = point, changedAt = match.NetworkTime };
            return true;
        }
        int tier = part.Accumulate(amount);
        int key = -1 - part.slot / 8;
        match.CityPanels.TryGetValue(key, out var row);
        int shift = (part.slot % 8) * 2;
        int packed = (int)row.strain;
        if (((packed >> shift) & 3) == tier) return true;
        row.strain = (packed & ~(3 << shift)) | (tier << shift);
        row.impulse = point;
        row.changedAt = match.NetworkTime;
        match.CityPanels[key] = row;
        return true;
    }

    internal void VoidPulse(BoundaryMatchController match, Vector3 center)
    {
        // Resolve line of sight to each nearby module. No client collision or damage input.
        var physics = gameObject.scene.GetPhysicsScene();
        bool deflected = false;
        foreach (var part in modules)
        {
            if (!part.surface.enabled) continue;
            Vector3 delta = part.SeamPosition - center;
            if (delta.sqrMagnitude > VoidAbility.GravityRadius*VoidAbility.GravityRadius) continue;
            if (!physics.Raycast(center, delta.normalized, out var hit, delta.magnitude + .1f,
                    1 << 3, QueryTriggerInteraction.Ignore)) continue;
            if (hit.collider == part.surface)
                Hit(match, hit.collider, hit.point, 30*VoidAbility.GravityFalloff(hit.distance));
            else if (!deflected && hit.collider.transform.IsChildOf(transform) &&
                     !hit.collider.TryGetComponent<VoidFlagshipDestructiblePart>(out _))
                deflected = Hit(match, hit.collider, hit.point, 1);
        }
    }
#endif

    internal void ApplyRow(int key, CityPanelState state, bool live)
    {
        if (key == DeflectionRow)
        {
            if (visuals && live) Impact(state.impulse, false, true);
            return;
        }
        if (key < -3 || key >= 0) return;
        int start = (-key-1)*8;
        for (int i = 0; i < 8 && start+i < modules.Length; ++i)
        {
            var part = modules[start+i];
            int tier = ((int)state.strain >> (i*2)) & 3;
            if (tier == part.Tier) continue;
            Vector3 point = state.impulse;
            part.Present(tier, properties, visuals);
            if (!visuals || !live || tier == 0) continue;
            Impact(point, tier == 3);
            if (tier == 3) Scatter(part);
        }
    }

    private void Impact(Vector3 point, bool shatter, bool deflected = false)
    {
        Emit(shatter ? burst : sparks, point, shatter ? 10 : 4);
        var bank = ColiseumAudio.Bank;
        if (bank && !Application.isBatchMode)
        {
            var source = emitters[nextAudio];
            nextAudio = (nextAudio+1) % emitters.Length;
            source.transform.position = point;
            source.clip = SfxManager.Clip(deflected ? Fx.Dampen : shatter ? Fx.Tear : Fx.HullStrain);
            source.volume = .55f;
            if (source.clip) source.Play();
        }
        if (!shatter || Application.isBatchMode) return;
        var camera = Camera.main;
        Cam cam = camera ? camera.GetComponentInParent<Cam>() : null;
        if (cam && cam.isOwner) cam.RequestImpactShake(.12f, .024f * Mathf.Clamp01(1-Vector3.Distance(point,cam.transform.position)/65));
    }

    private static void Emit(ParticleSystem system, Vector3 point, int count)
    {
        system.Emit(new ParticleSystem.EmitParams { position = point, applyShapeToPosition = true }, count);
    }

    private void Scatter(VoidFlagshipDestructiblePart part)
    {
        for (int i = 0; i < part.fragments.Length; ++i)
        {
            ref Chunk chunk = ref chunks[nextChunk];
            nextChunk = (nextChunk+1) % chunks.Length;
            chunk.skin.sharedMesh = part.fragments[i];
            chunk.start = part.transform.TransformPoint(part.fragmentOffsets[i]);
            chunk.rotation = part.transform.rotation;
            chunk.node.SetPositionAndRotation(chunk.start, chunk.rotation);
            chunk.node.localScale = part.transform.localScale;
            chunk.spin = new Vector3(53+i*21, 73-part.slot*5, 31+i*17);
            chunk.kick = new Vector3(Mathf.Sin(part.slot+i)*2, 1.4f, Mathf.Cos(i*2)*2);
            chunk.age = 0;
            chunk.active = true;
            chunk.node.gameObject.SetActive(true);
        }
    }

    private static void Recycle(ref Chunk chunk)
    {
        chunk.active = false;
        chunk.node.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!visuals) return;
        StepDebris(Time.deltaTime);
    }

    internal void StepDebris(float delta)
    {
        nextLeak -= delta;
        bool emit = nextLeak <= 0;
        if (emit)
        {
            nextLeak = .12f;
            foreach (var part in modules)
                if (part.Tier == 2) Emit(trail, part.SeamPosition, 1);
        }
        Vector3 sink = transform.parent ? transform.parent.TransformPoint(Vector3.up*ColiseumVortex.CoreY) :
            Vector3.up*ColiseumVortex.CoreY;
        for (int i = 0; i < chunks.Length; ++i)
        {
            ref Chunk chunk = ref chunks[i];
            if (!chunk.active) continue;
            chunk.age += delta;
            float t = chunk.age / Lifetime;
            if (t >= 1) { Recycle(ref chunk); continue; }
            Vector3 position = Vector3.Lerp(chunk.start, sink, t*t) + chunk.kick*(t*(1-t)*4);
            chunk.node.SetPositionAndRotation(position, chunk.rotation * Quaternion.Euler(chunk.spin*chunk.age));
            if (emit && i%3 == 0) Emit(trail, position, 1);
        }
    }
}
