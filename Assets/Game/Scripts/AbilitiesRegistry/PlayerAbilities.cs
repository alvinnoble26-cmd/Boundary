using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Collections;
using PurrNet;
using PurrNet.Modules;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.VFX;

public struct OwnerCooldowns : PurrNet.Packing.IPackedAuto
{
    public uint serial;
    public Vector3 permanent, slots;
    public Vector2 charges;
    public byte spiderShots;
}

public partial class PlayerAbilities : NetworkBehaviour
{
    private bool IsLocalCpu => isServer && GetComponent<PlayerMovement>().IsCpuControlled;
    private bool CanUseCpuPracticeControl => IsLocalCpu ||
        (isServer && GetComponent<PlayerMovement>().IsPracticeAutopilot);

    // Server only. These entry points reuse the same validation handlers as
    // human requests; none is an RPC or changes the released network contract.
    public bool ConfigureCpuLoadout(AbilityId[] selected)
    {
        EnsureGrappleAbility();
        EnsureHollowAbility();
        EnsureVoidAbility();
        EnsureBullseyeAbility();
        EnsureChargeAbility();
        EnsureSliceAbility();
        EnsureBaseAbility();
        EnsureSpiderAbility();
        if (!TryApplyAuthoritativeLoadout(selected)) return false;
        ApplySpiderEquippedVisual();
        serverHasAuthoritativeLoadout = true;
        ApplySkinVisual("beard");
        return true;
    }

    /// <summary>Applies the locally hosted Playground dummy's cosmetic skin.</summary>
    public void ConfigurePracticeDummySkin(string skinId)
    {
        ApplySkinVisual(skinId);
    }

    public bool CpuAbilityReady(AbilityId id)
    {
        if (!CanUseCpuPracticeControl || !IsAbilityEquipped(id)) return false;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id == AbilityId.Magnetar && cosmicFields.ContainsKey(5)) return true;
        if (ColiseumMap.Selected && id == AbilityId.AttractThrow && cosmicFields.ContainsKey(GravityWellSlot)) return false;
#endif
        if (id == AbilityId.Teleport && serverTeleportWindup != null) return false;
        switch (id)
        {
            case AbilityId.Base: return BaseAbility.FindReadyCharge(
                Time.time, serverBaseChargeCooldownEnds) >= 0;
            case AbilityId.Spider: return Time.time >= serverSpiderCooldownUntil;
            case AbilityId.Grapple: return serverGrappleRoutine == null && Time.time >= serverGrappleCooldownUntil;
            case AbilityId.Hollow: return serverHollowRoutine == null && Time.time >= serverHollowCooldownUntil;
            case AbilityId.Void: return serverVoidRoutine == null && Time.time >= serverVoidCooldownUntil && CityDomainReady;
            default: return !serverAbilityCooldownEnds.TryGetValue(id, out float until) || Time.time >= until;
        }
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    internal void CpuVolleySlice(Vector3 direction)
    {
        if (CpuAbilityReady(AbilityId.Slice))
            ServerSlice(direction, PermanentSlot);
    }
#endif

    public void CpuUseAbility(int slot, Vector3 direction)
    {
        AbilityId? requested = slot >= 0 && slot < slots.Length ? slots[slot] : slot switch
        {
            3 when ColiseumMap.Selected => AbilityId.Dash,
            4 when ColiseumMap.Selected => AbilityId.Grapple,
            5 when ColiseumMap.Selected => AbilityId.Slice,
            _ => null
        };
        if (!CanUseCpuPracticeControl || !requested.HasValue || !CpuAbilityReady(requested.Value)) return;
        if (slot >= 3) slot = PermanentSlot;
        BoundaryPlayerState state = GetComponent<BoundaryPlayerState>();
        if (state == null || state.State == BoundaryKnockoutState.Consumed ||
            GameManager.I == null || !(GameManager.I.IsCpuPractice ||
                (IsLocalCpu && state.Seat != 0 && ColiseumAdmission.CpuCount > 0)) ||
            GameManager.I.State != GameManager.GameState.Playing) return;

        AbilityId id = requested.Value;
        Vector3 origin = transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        direction.Normalize();
#if UNITY_EDITOR
        int previousSpider = serverSpiderShotsUsed;
        int previousBase = BaseAbility.FindReadyCharge(Time.time, serverBaseChargeCooldownEnds);
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id))
        {
            ServerCosmicCast(id,slot,direction,false);
            return;
        }
#endif
        switch (id)
        {
            case AbilityId.Base:
                ServerBase(transform.position, slot,
                    BaseAbility.FindReadyCharge(Time.time, serverBaseChargeCooldownEnds));
                break;
            case AbilityId.Bullseye: ServerBullseye(origin, direction, slot); break;
            case AbilityId.Charge: ServerCharge(origin, direction, slot); break;
            case AbilityId.Slice:
                if (BoundarySkyline.Enabled && BoundaryPlayerState.TryGetOpponent(state, out var sliceTarget) &&
                    Vector3.Distance(transform.position, sliceTarget.transform.position) > SliceAbility.Radius)
                    ServerCpuSliceHold(direction, slot);
                else
                    ServerSlice(direction, slot);
                break;
            case AbilityId.Spider: ServerSpider(direction, slot); break;
            case AbilityId.Hollow: ServerHollow(origin, direction, slot); break;
            case AbilityId.Void: ServerVoid(direction, slot); break;
            case AbilityId.Grapple:
                var director = BoundaryMatchController.Instance;
                if (director && director.StarGrappleTarget(origin,direction,GrappleAbility.MaximumRange,out var objectivePoint))
                {
                    ServerGrapple(origin,objectivePoint,null,slot);
                    break;
                }
                if (GrappleRay(origin, direction, GrappleAbility.MaximumRange, out RaycastHit hit) &&
                    TryResolveGrappleTarget(hit, out bool movable, out _, out NetworkIdentity target))
                    ServerGrapple(origin, movable && target != null ? target.transform.InverseTransformPoint(hit.point) : hit.point,
                        movable ? target : null, slot);
                break;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            case AbilityId.AttractThrow when ColiseumMap.Selected:
                ServerCosmicCast(id, slot, direction, false);
                break;
#endif
            default:
                // Legacy throws have their own ammunition/cooldown checks too.
                if (!BoundarySkyline.Enabled && (id == AbilityId.BlackThrow || id == AbilityId.AttractThrow || id == AbilityId.RepelThrow) &&
                    !TryConsumeServerAbilityCooldown(id)) return;
                ServerActivateAbility(id, origin, direction);
                break;
        }
#if UNITY_EDITOR
        if (BoundaryDuelProbe.Running)
            BoundaryDuelProbe.RecordCast(state, id, (id != AbilityId.Slice && !CpuAbilityReady(id)) ||
                (id == AbilityId.Spider && previousSpider != serverSpiderShotsUsed) ||
                (id == AbilityId.Base && previousBase != BaseAbility.FindReadyCharge(Time.time, serverBaseChargeCooldownEnds)));
#endif
    }

    // Sample visible, already-active attacks, never the human's future input.
    // This local query adds no network messages and uses no per-tick collections.
    public float CpuDangerAt(Vector3 point, Vector3 velocity, float horizon, bool selfDamageOnly = false)
    {
        float danger = 0f;
        if (!selfDamageOnly)
        foreach (ServerBullseyePresentationState shot in serverBullseyePresentations.Values)
            danger += BoundaryCpuRules.MovingThreat(point, velocity, shot.position,
                shot.direction * BullseyeAbility.ProjectileSpeed, 1.4f, horizon) * 140f;
        if (serverChargePresentationActive)
        {
            Vector3 future = point + velocity * horizon;
            float distance = Vector3.Distance(future, serverChargePresentationPosition);
            danger += Mathf.Clamp01(1f - distance / (ChargeAbility.ExplosionRadius + 3f)) * 85f;
            if (serverChargePresentationStage == 0)
                danger += BoundaryCpuRules.MovingThreat(point, velocity, serverChargePresentationPosition,
                    serverChargePresentationDirection * ChargeAbility.ProjectileSpeed, 3f, horizon) * 60f;
        }
        if (!selfDamageOnly && serverHollowRoutine != null)
        {
            Vector3 origin = Time.time - serverHollowStartedAt <
                HollowAbility.ChargeDuration + HollowAbility.AimLockGraceSeconds
                ? HollowAbility.GetBlastOrigin(transform.position, serverHollowDirection)
                : serverHollowBlastOrigin;
            if (HollowAbility.IsPointInsideBlast(point + velocity * horizon, origin, serverHollowDirection))
                danger += 160f;
        }
        return danger;
    }

    private const float GrappleEyeHeight = 1.1f;
    private const float MaximumSubmittedEyeOffset = 3.5f;
    private const float MaximumSubmittedAbilityOriginOffset = 4f;
    private const float GrappleHitValidationTolerance = 0.75f;

    private sealed class ServerBullseyePresentationState
    {
        public Vector3 position;
        public Vector3 direction;
        public float startedAt;
    }

    private sealed class ServerSliceFractureState
    {
        public Vector3 start;
        public Vector3 end;
        public int id;
        public float expiresAt;
    }

    private sealed class ServerBasePlatformState
    {
        public Vector3 position;
        public float startedAt;
        public float expiresAt;
    }

    [Header("Game UI Names")]
    [SerializeField] private string btn1Name = "AbilityButton1";
    [SerializeField] private string btn2Name = "AbilityButton2";
    [SerializeField] private string btn3Name = "AbilityButton3";

    [Header("Player References")]
    [SerializeField] private AbilityRegistry registry;
    [SerializeField] private GameObject bullseyeKnifePrefab;
    [SerializeField] private GameObject bullseyeHitEffectPrefab;
    [SerializeField] private AudioClip bullseyeThrowClip;
    [SerializeField] private Sprite bullseyeDragonOverlay;
    [SerializeField] private AudioClip bullseyeRingHitClip;
    [SerializeField] private AudioClip bullseyeDragonHitClip;
    [SerializeField] private AudioClip blackHoleContactClip;
    [SerializeField] private AudioClip blackCubeContactClip;
    [Header("Charge Ability Assets")]
    [SerializeField] private GameObject chargeSwordPrefab;
    [SerializeField] private GameObject chargeLightningAuraPrefab;
    [SerializeField] private VisualEffectAsset chargeMagicBallAsset;
    [SerializeField] private AudioClip chargeReleaseClip;
    [SerializeField] private AudioClip chargeFirstTickClip;
    [SerializeField] private AudioClip chargeSecondTickClip;
    [SerializeField] private GameObject chargeElectroHitPrefab;
    [SerializeField] private GameObject chargePlexusAuraPrefab;
    [Header("Slice Ability Assets")]
    [SerializeField] private GameObject sliceSwordPrefab;
    [SerializeField] private GameObject sliceSlashPrefab;
    [SerializeField] private GameObject sliceMagicCirclePrefab;
    [SerializeField] private Material sliceDistortionMaterial;
    [SerializeField] private Texture2D sliceEnergyTexture;
    [SerializeField] private Shader sliceFractureShader;
    [SerializeField] private AudioClip sliceSwingClip;
    [SerializeField] private AudioClip sliceHitClip;

    private Button abilityButton1;
    private Button abilityButton2;
    private Button abilityButton3;

    private AbilityId?[] slots = new AbilityId?[3];
    private float Remaining(AbilityId? id)
    {
        float until = id switch
        {
            AbilityId.Grapple => serverGrappleCooldownUntil,
            AbilityId.Spider => serverSpiderCooldownUntil,
            AbilityId.Hollow => serverHollowCooldownUntil,
            AbilityId.Void => serverVoidCooldownUntil,
            _ => id.HasValue && serverAbilityCooldownEnds.TryGetValue(id.Value, out float end) ? end : 0f
        };
        return Mathf.Max(0f, until - Time.time);
    }

    internal void SendOwnerCooldowns(PlayerID recipient, uint serial)
    {
        if (!isServer || owner != recipient || !serverHasAuthoritativeLoadout) return;
        networkManager.Send(recipient, new OwnerCooldowns
        {
            serial = serial, spiderShots = (byte)serverSpiderShotsUsed,
            permanent = new Vector3(Remaining(AbilityId.Dash), Remaining(AbilityId.Grapple), Remaining(AbilityId.Slice)),
            slots = new Vector3(Remaining(slots[0]), Remaining(slots[1]), Remaining(slots[2])),
            charges = new Vector2(Mathf.Max(0f, serverBaseChargeCooldownEnds[0] - Time.time),
                Mathf.Max(0f, serverBaseChargeCooldownEnds[1] - Time.time))
        });
    }

    internal void RestoreOwnerCooldowns(OwnerCooldowns data)
    {
        if (!isOwner || isServer) return;
        float transit = Mathf.Clamp((float)(networkManager.tickModule?.rtt ?? 0) * .5f, 0, .2f);
        for (int i = 0; i < slots.Length; i++)
        {
            float remaining = Mathf.Max(0f, data.slots[i] - transit);
            if (slots[i] == AbilityId.Spider)
                localSpiderShotsUsed[i] = Mathf.Clamp((int)data.spiderShots, 0, SpiderAbility.StrikeCount - 1);
            slotCooldownEnds[i] = Time.time + remaining;
            cooldownVisuals[i]?.BeginCooldown(remaining);
            coliseumControls?.MarkUsed(i == 0 ? AbilityId.Dash : i == 1 ? AbilityId.Grapple : AbilityId.Slice,
                Mathf.Max(0f, data.permanent[i] - transit));
            if (slots[i] != AbilityId.Base) continue;
            for (int j = 0; j < BaseAbility.ChargeCount; j++)
            {
                float charge = Mathf.Max(0f, data.charges[j] - transit);
                localBaseChargeCooldownEnds[j] = Time.time + charge;
                if (charge > 0) dualCooldownVisuals[i]?.BeginCooldown(j, charge);
                else dualCooldownVisuals[i]?.ShowReadyState(j);
            }
        }
    }

    private readonly float[] slotCooldownEnds = new float[3];
    private readonly Dictionary<AbilityId, float> serverAbilityCooldownEnds = new Dictionary<AbilityId, float>();
    private readonly AbilityCooldownButton[] cooldownVisuals = new AbilityCooldownButton[3];
    private readonly DualChargeCooldownButton[] dualCooldownVisuals = new DualChargeCooldownButton[3];
    private readonly float[] localBaseChargeCooldownEnds = new float[BaseAbility.ChargeCount];
    private readonly float[] serverBaseChargeCooldownEnds = new float[BaseAbility.ChargeCount];
    private readonly int[] localSpiderShotsUsed = new int[3];
    private readonly RaycastHit[] spiderRaycastHits = new RaycastHit[32];
    private readonly Collider[] spiderContactOverlaps = new Collider[64];
    private bool hasStartedSkinLoad;
    private Cam localCameraController;
    private Coroutine serverTeleportWindup;
    private TeleportAbility cityWindingTeleport;
    public bool CityTeleportWinding => cityWindingTeleport != null;
    private PlayerMovement cityGrapplePull;
    private GrappleAbility grappleAbility;
    private HollowAbility hollowAbility;
    private VoidAbility voidAbility;
    private BullseyeAbility bullseyeAbility;
    private Material defaultSkinBodyMaterial;
    private ChargeAbility chargeAbility;
    private ChargeBallPresentation chargePresentation;
    private SliceAbility sliceAbility;
    private SlicePresentation slicePresentation;
    private BaseAbility baseAbility;
    private SpiderAbility spiderAbility;
    private Coroutine serverGrappleRoutine;
    private Coroutine serverHollowRoutine;
    private Coroutine serverVoidRoutine;
    private float serverGrappleCooldownUntil;
    private float serverHollowCooldownUntil;
    private float serverVoidCooldownUntil;
    private GameObject grappleTargetReticle;
    private int hollowHeldSlot = -1;
    private int grappleHeldSlot = -1;
    private int bullseyeHeldSlot = -1;
    private int chargeHeldSlot = -1;
    private int nextChargeProjectileId;
    private GameObject bullseyeTargetReticle;
    private int nextBullseyeProjectileId;
    private readonly Dictionary<int, GameObject> bullseyeProjectileVisuals = new Dictionary<int, GameObject>();
    private Coroutine localHollowChargeRoutine;
    private Coroutine localChargeReleaseRoutine;
    private bool serverSliceHoldActive;
    private float nextServerSliceAirFractureAt;
    private int nextSliceAirFractureId;
    private int localSliceAirFractureId;
    private bool serverHasAuthoritativeLoadout;
    private bool serverGrapplePresentationActive;
    private Vector3 serverGrapplePoint;
    private Vector3 serverGrappleTargetLocalPoint;
    private NetworkIdentity serverGrappleTarget;
    private bool serverGrappleMovable;
    private float serverGrappleStartedAt;
    private Vector3 serverHollowDirection;
    private Vector3 serverHollowBlastOrigin;
    private float serverHollowStartedAt;
    private Vector3 serverVoidPosition;
    private int serverVoidSeed;
    private float serverVoidStartedAt, serverVoidOpeningAt;
    private readonly Dictionary<int, ServerBullseyePresentationState> serverBullseyePresentations =
        new Dictionary<int, ServerBullseyePresentationState>();
    private bool serverChargePresentationActive;
    private int serverChargePresentationId;
    private int serverChargePresentationStage;
    private Vector3 serverChargePresentationPosition;
    private Vector3 serverChargePresentationDirection;
    private float serverChargeStageStartedAt;
    private float serverSlicePresentationEndsAt;
    private Vector3 serverSlicePresentationOrigin;
    private Vector3 serverSlicePresentationDirection;
    private bool serverSlicePresentationHit;
    private readonly List<ServerSliceFractureState> serverSliceFractures =
        new List<ServerSliceFractureState>();
    private int nextBasePlatformId;
    private int serverSpiderShotsUsed;
    private float serverSpiderCooldownUntil;
    private readonly Dictionary<int, ServerBasePlatformState> serverBasePlatforms =
        new Dictionary<int, ServerBasePlatformState>();
    private readonly Dictionary<int, GameObject> localBasePlatforms =
        new Dictionary<int, GameObject>();


protected override void OnSpawned()
{
    Debug.Log($"[PlayerAbilities] Spawned! Owner: {isOwner}");
    AbilitySfx.SetBullseyeDragonHitClip(bullseyeDragonHitClip);
    AbilitySfx.SetBlackHoleContactClip(blackHoleContactClip);
    AbilitySfx.SetBlackCubeContactClip(blackCubeContactClip);

    if (isServer)
    {
        ResetCityKit();
        serverSpiderShotsUsed = 0;
        serverSpiderCooldownUntil = 0f;
    }

    if (isOwner)
    {
        SetupLocalPlayer();
    }
}

protected override void OnObserverAdded(PlayerID player)
{
    base.OnObserverAdded(player);
    if (!isServer)
        return;

    float now = Time.time;
    if (serverGrapplePresentationActive)
    {
        Vector3 grapplePoint = serverGrappleMovable && serverGrappleTarget != null
            ? serverGrappleTarget.transform.TransformPoint(serverGrappleTargetLocalPoint)
            : serverGrapplePoint;
        ReconstructAbilityPresentation(player, AbilityId.Grapple, 0, 0,
            grapplePoint, Vector3.zero, serverGrappleTarget,
            serverGrappleMovable, Mathf.Max(0f, now - serverGrappleStartedAt));
    }
    if (serverHollowRoutine != null)
    {
        ReconstructAbilityPresentation(player, AbilityId.Hollow, 0, 0,
            Vector3.zero, serverHollowDirection, null, false,
            Mathf.Max(0f, now - serverHollowStartedAt));
    }
    if (serverVoidRoutine != null)
    {
        ReconstructAbilityPresentation(player, AbilityId.Void, serverVoidSeed, 0,
            serverVoidPosition, Vector3.zero, null, false,
            Mathf.Max(0f, now - serverVoidStartedAt) + (ColiseumMap.Selected
                ? Mathf.Clamp(Time.unscaledTime - serverVoidOpeningAt, 0f, Cam.VoidShotDuration) : 0f));
    }

    List<int> expiredBullseyes = null;
    foreach (KeyValuePair<int, ServerBullseyePresentationState> pair in serverBullseyePresentations)
    {
        float elapsed = now - pair.Value.startedAt;
        if (elapsed >= BullseyeAbility.MaximumLifetime)
        {
            if (expiredBullseyes == null)
                expiredBullseyes = new List<int>();
            expiredBullseyes.Add(pair.Key);
            continue;
        }
        ReconstructAbilityPresentation(player, AbilityId.Bullseye, pair.Key, 0,
            pair.Value.position, pair.Value.direction, null, false, Mathf.Max(0f, elapsed));
    }
    if (expiredBullseyes != null)
    {
        foreach (int projectileId in expiredBullseyes)
            serverBullseyePresentations.Remove(projectileId);
    }

    if (serverChargePresentationActive)
    {
        ReconstructAbilityPresentation(player, AbilityId.Charge, serverChargePresentationId,
            serverChargePresentationStage, serverChargePresentationPosition,
            serverChargePresentationDirection, null, false,
            Mathf.Max(0f, now - serverChargeStageStartedAt));
    }
    if (now < serverSlicePresentationEndsAt)
    {
        ReconstructAbilityPresentation(player, AbilityId.Slice, 0, 0,
            serverSlicePresentationOrigin, serverSlicePresentationDirection, null,
            serverSlicePresentationHit, 0f);
    }
    for (int index = serverSliceFractures.Count - 1; index >= 0; index--)
    {
        ServerSliceFractureState fracture = serverSliceFractures[index];
        if (now >= fracture.expiresAt)
        {
            serverSliceFractures.RemoveAt(index);
            continue;
        }
        ReconstructAbilityPresentation(player, AbilityId.Slice, fracture.id, 1,
            fracture.start, fracture.end, null, false,
            Mathf.Max(0f, now - (fracture.expiresAt - SliceAirFracture.LifetimeSeconds)));
    }
    List<int> expiredBasePlatforms = null;
    foreach (KeyValuePair<int, ServerBasePlatformState> pair in serverBasePlatforms)
    {
        float remaining = pair.Value.expiresAt - now;
        if (remaining <= 0f || !localBasePlatforms.TryGetValue(pair.Key, out var platform) ||
            !platform || !platform.activeSelf)
        {
            if (expiredBasePlatforms == null)
                expiredBasePlatforms = new List<int>();
            expiredBasePlatforms.Add(pair.Key);
            continue;
        }
        ReconstructAbilityPresentation(player, AbilityId.Base, pair.Key, 0,
            pair.Value.position, Vector3.zero, null, false,
            Mathf.Max(0f, now - pair.Value.startedAt));
    }
    if (expiredBasePlatforms != null)
    {
        foreach (int platformId in expiredBasePlatforms)
            serverBasePlatforms.Remove(platformId);
    }
}

protected override void OnOwnerChanged(PlayerID? oldOwner, PlayerID? newOwner, bool asServer)
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (oldOwner.HasValue && oldOwner != newOwner)
    {
        if (asServer) serverSliceHoldActive = false;
        ClearEcho();
        if (asServer && cosmicFields.ContainsKey(GravityWellSlot))
        {
            CityFractureWorld.InScene(gameObject.scene)?.ClearGravityWell(fieldCaster);
            cosmicFields.Remove(GravityWellSlot);
        }
    }
#endif
    if (!asServer && !isOwner) UnbindColiseumControls();
    // This fires when ownership is assigned AFTER spawn
    if (!asServer && isOwner)
    {
        Debug.Log("[PlayerAbilities] Ownership received, setting up local player.");
        SetupLocalPlayer();
    }
}

private void SetupLocalPlayer()
{
    if (GetComponent<PlayerMovement>().IsCpuControlled) return;
    EnsureGrappleAbility();
    EnsureHollowAbility();
    EnsureVoidAbility();
    EnsureBullseyeAbility();
    EnsureChargeAbility();
    EnsureSliceAbility();
    EnsureBaseAbility();
    EnsureSpiderAbility();
    localCameraController = GetComponentInChildren<Cam>(true);

    // Cam owns the Camera and AudioListener lifecycle. Enabling either one
    // here races its first-person setup and can expose the prefab's stale
    // third-person transform for a frame during spawn or respawn.
    Cam cameraController = localCameraController;
    if (cameraController == null)
    {
        Camera legacyCamera = GetComponentInChildren<Camera>(true);
        if (legacyCamera != null)
        {
            legacyCamera.enabled = true;
            legacyCamera.gameObject.tag = "MainCamera";
        }

        AudioListener legacyListener = GetComponentInChildren<AudioListener>(true);
        if (legacyListener != null)
            legacyListener.enabled = true;
    }

    try
    {
        FindUIButtons();
        var selected = LoadoutManager.I != null ? LoadoutManager.I.GetSelectedAbilities() : System.Array.Empty<AbilityId>();
        if (GameManager.I && GameManager.I.IsStarTutorial && selected.Length < 3)
        {
            // Fill only the temporary lesson loadout. Never overwrite a player's loadout.
            int count = selected.Length;
            System.Array.Resize(ref selected, 3);
            foreach (var fallback in new[] { AbilityId.Charge, AbilityId.Teleport, AbilityId.Hollow })
            {
                if (count == 3) break;
                if (LoadoutManager.IsSelectable(fallback) && System.Array.IndexOf(selected, fallback, 0, count) < 0)
                    selected[count++] = fallback;
            }
        }
        ApplyLocalLoadout(selected);
        WireButtons();
        if (ColiseumMap.Selected) BindColiseumControls();
        RequestSyncLoadout(selected);
        LoadAndSyncSelectedSkin();
    }
    catch (System.Exception e)
    {
        Debug.LogError("[PlayerAbilities] UI Setup failed: " + e.Message);
    }
}

private void EnsureGrappleAbility()
{
    if (grappleAbility == null)
        grappleAbility = GetComponent<GrappleAbility>();
    if (grappleAbility == null)
        grappleAbility = gameObject.AddComponent<GrappleAbility>();
    registry?.Register(grappleAbility);
}

private void EnsureHollowAbility()
{
    if (hollowAbility == null)
        hollowAbility = GetComponent<HollowAbility>();
    if (hollowAbility == null)
        hollowAbility = gameObject.AddComponent<HollowAbility>();
    registry?.Register(hollowAbility);
}

private void EnsureVoidAbility()
{
    if (voidAbility == null)
        voidAbility = GetComponent<VoidAbility>();
    if (voidAbility == null)
        voidAbility = gameObject.AddComponent<VoidAbility>();
    registry?.Register(voidAbility);
}

private void EnsureBullseyeAbility()
{
    if (bullseyeAbility == null)
        bullseyeAbility = GetComponent<BullseyeAbility>();
    if (bullseyeAbility == null)
        bullseyeAbility = gameObject.AddComponent<BullseyeAbility>();
    registry?.Register(bullseyeAbility);
}

private void EnsureChargeAbility()
{
    if (chargeAbility == null)
        chargeAbility = GetComponent<ChargeAbility>();
    if (chargeAbility == null)
        chargeAbility = gameObject.AddComponent<ChargeAbility>();
    if (chargePresentation == null)
        chargePresentation = GetComponent<ChargeBallPresentation>();
    if (chargePresentation == null)
        chargePresentation = gameObject.AddComponent<ChargeBallPresentation>();
    chargePresentation.Configure(chargeMagicBallAsset, chargeReleaseClip,
        chargeFirstTickClip, chargeSecondTickClip, chargePlexusAuraPrefab);
    registry?.Register(chargeAbility);
}

private void EnsureSliceAbility()
{
    if (sliceAbility == null) sliceAbility = GetComponent<SliceAbility>();
    if (sliceAbility == null) sliceAbility = gameObject.AddComponent<SliceAbility>();
    if (slicePresentation == null) slicePresentation = GetComponent<SlicePresentation>();
    if (slicePresentation == null) slicePresentation = gameObject.AddComponent<SlicePresentation>();
    var swing = Resources.Load<AudioClip>("Boundary/SliceCut");
    if (!swing) swing = sliceSwingClip;
    slicePresentation.Configure(sliceSlashPrefab, sliceMagicCirclePrefab, sliceDistortionMaterial,
        sliceEnergyTexture, swing, sliceHitClip);
    SliceSwordFlames.ConfigureVisualAssets(sliceEnergyTexture);
    SliceAirFracture.ConfigureShader(sliceFractureShader);
    registry?.Register(sliceAbility);
}

private void EnsureBaseAbility()
{
    if (baseAbility == null)
        baseAbility = GetComponent<BaseAbility>();
    if (baseAbility == null)
        baseAbility = gameObject.AddComponent<BaseAbility>();
    registry?.Register(baseAbility);
}

private void EnsureSpiderAbility()
{
    if (spiderAbility == null)
        spiderAbility = GetComponent<SpiderAbility>();
    if (spiderAbility == null)
        spiderAbility = gameObject.AddComponent<SpiderAbility>();
    registry?.Register(spiderAbility);
}

private void ApplySpiderEquippedVisual()
{
    EnsureSpiderAbility();
    spiderAbility.SetEquipped(IsAbilityEquipped(AbilityId.Spider));
}

private async void LoadAndSyncSelectedSkin()
{
    if (hasStartedSkinLoad)
        return;

    hasStartedSkinLoad = true;
    string selectedSkin = FirebaseManager.I != null
        ? FirebaseManager.I.SelectedSkin
        : "beard";
    string locallyAppliedSkin = NormalizeSkinId(selectedSkin);
    if (isOwner && isServer && GameManager.I && GameManager.I.IsPracticeMode &&
        AscentClient.State==null && AscentClient.Uid!=null)
    {
        practiceWalletOwner=AscentClient.Uid;
        AscentClient.Changed+=ApplyPendingPracticeLook;
    }

    // Practice can begin while the cloud refresh is still in flight. Apply
    // the locally persisted choice immediately, then reconcile it once the
    // profile refresh completes.
    RequestSelectedSkin(locallyAppliedSkin);

    try
    {
        if (FirebaseManager.I != null)
        {
            await FirebaseManager.I.RefreshSkinDataAsync();
            selectedSkin = FirebaseManager.I.SelectedSkin;
        }
    }
    catch (System.Exception e)
    {
        // FirebaseManager starts with the locally confirmed selection. Keep it
        // if a profile refresh fails instead of broadcasting the beard skin.
        Debug.LogWarning("[PlayerAbilities] Could not refresh equipped skin; using local selection '" +
                         selectedSkin + "': " + e.Message);
    }

    if (this && isSpawned && isOwner && NormalizeSkinId(selectedSkin) != locallyAppliedSkin)
        RequestSelectedSkin(selectedSkin);
}

// A Menu read may finish after the local host has spawned its fighter.
private string practiceWalletOwner;
private void ApplyPendingPracticeLook()
{
    AscentClient.Changed-=ApplyPendingPracticeLook;
    if (this && isSpawned && isOwner && isServer && GameManager.I && GameManager.I.IsPracticeMode &&
        practiceWalletOwner==AscentClient.Uid && AscentClient.State!=null)
        RequestSelectedSkin(bowSkinId);
}

[ServerRpc]
private void RequestSelectedSkin(string skinId)
{
    string look = ColiseumAdmission.Look(owner);
    if (ColiseumAdmission.Capacity == 0 && GameManager.I && GameManager.I.IsPracticeMode &&
        TryGetComponent<PlayerMovement>(out var movement))
        look = ColiseumAdmission.PracticeLook(AscentClient.State, isOwner, movement.IsCpuControlled);
    string original = ColiseumAdmission.OriginalSkin(owner, skinId);
    SyncSelectedSkin(original + (string.IsNullOrEmpty(look) ? "" : "#" + look));
}

internal AscentAppearance Appearance { get; private set; }

[ObserversRpc(bufferLast: true, runLocally: true)]
private void SyncSelectedSkin(string skinId)
{
    int separator = skinId.IndexOf('#');
    string look = separator < 0 ? null : skinId.Substring(separator+1);
    if (separator >= 0) skinId = skinId.Substring(0,separator);
    var ids = string.IsNullOrEmpty(look) ? System.Array.Empty<string>() : look.Split('|');
    var catalog = ids.Length==0 ? null : AscentCatalog.Load();
    bool tint = false;
    foreach (string id in ids)
    {
        var item = catalog.Find(id);
        if (item != null && (item.Skin || item.name.EndsWith("tint",System.StringComparison.OrdinalIgnoreCase)))
            tint = true;
    }
    ApplySkinVisual(tint ? "beard" : skinId);
    if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
    foreach (string id in ids)
    {
        var item = catalog.Find(id);
        if (item == null) continue;
        if (!Appearance) Appearance = GetComponent<AscentAppearance>() ?? gameObject.AddComponent<AscentAppearance>();
        Appearance.Apply(item,tint && AscentStyle.Slot(id)==0);
        if (item.Skin) RefreshLocalFirstPersonVisuals("beard");
    }
}

private void ApplySkinVisual(string skinId)
{
    bowSkinId = NormalizeSkinId(skinId);
    if (starBow) starBow.SetSkin(bowSkinId);
    Transform visual = transform.Find("Visual");
    Transform tilt = visual != null ? visual.Find("Tilt") : null;
    Transform beardBody = tilt != null ? tilt.Find("Capsule") : null;
    Transform beardEye = transform.Find("eye");
    RemovePreviouslyEquippedSkins(tilt);

    Renderer capsuleRenderer = beardBody != null ? beardBody.GetComponent<Renderer>() : null;
    if (capsuleRenderer != null)
    {
        if (defaultSkinBodyMaterial == null)
            defaultSkinBodyMaterial = capsuleRenderer.sharedMaterial;
        Material stripes = skinId == "stripes" ? SkinAssetCatalog.Load()?.stripesBodyMaterial : null;
        capsuleRenderer.sharedMaterial = stripes != null ? stripes : defaultSkinBodyMaterial;
    }

    bool useSun = skinId == "sun_ducker";
    bool useTurtle = skinId == "turtle";
    characterModel = null;
    if (SkinAssetCatalog.HasCharacterModel(bowSkinId) && tilt &&
        SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
    {
        characterModel = CharacterSkinArt.Create(bowSkinId, tilt);
        if (characterModel)
        {
            characterModel.name = "EquippedSkin";
            skinFighter = GetComponent<BoundaryPlayerState>();
            lastSkinPosition = transform.position;
            shownSolmoltStage = -1;
            UpdateCharacterModel();
        }
    }
    bool useCustomSkin = useSun || useTurtle || characterModel;
    if (beardBody != null) beardBody.gameObject.SetActive(!useCustomSkin);
    if (beardEye != null) beardEye.gameObject.SetActive(!useCustomSkin);
    if (characterModel || !useCustomSkin || tilt == null)
    {
        RefreshLocalFirstPersonVisuals(skinId);
        return;
    }

    string templateName = useTurtle ? "Turtle" : "Sun Ducker";
    Transform source = FindSkinTemplateInScene(gameObject.scene, templateName);
    if (source == null)
    {
        Debug.LogError($"[PlayerAbilities] Game scene skin template 'skins/{templateName}' was not found.");
        if (beardBody != null) beardBody.gameObject.SetActive(true);
        if (beardEye != null) beardEye.gameObject.SetActive(true);
        RefreshLocalFirstPersonVisuals(skinId);
        return;
    }

    GameObject clone = Instantiate(source.gameObject, tilt);
    clone.name = "EquippedSkin";
    clone.SetActive(true);
    clone.transform.localPosition = Vector3.zero;
    clone.transform.localRotation = Quaternion.identity;
    clone.transform.localScale = Vector3.one;
    if (useSun)
        SunDuckerDemonVisual.Build(clone.transform, clone.layer);
    foreach (Collider collider in clone.GetComponentsInChildren<Collider>(true))
        Destroy(collider);
    foreach (Rigidbody body in clone.GetComponentsInChildren<Rigidbody>(true))
        Destroy(body);
    RefreshLocalFirstPersonVisuals(skinId);
}

internal string EquippedSkinId => bowSkinId;

private GameObject characterModel;
private BoundaryPlayerState skinFighter;
private BoundaryMatchController skinMatch;
private Vector3 lastSkinPosition;
private bool observedCatch;
private int shownSolmoltStage = -1;
private float burponautIntake;

internal int SolmoltStage => shownSolmoltStage < 0 ? 2 : shownSolmoltStage;

internal static int WingStage(bool starBall, bool caught, int side, StarMatchState state)
{
    if (!starBall || (side > 0 && state.cyanScore > 0) || (side < 0 && state.orangeScore > 0))
        return 2;
    return caught ? 1 : 0;
}

// Presentation only. Each observer uses the authoritative carrier and team score.
// The host, spectators and locally hidden owner model all use the same progression.
private void UpdateCharacterModel()
{
    Vector3 position = transform.position;
    float speed = (position - lastSkinPosition).magnitude / Mathf.Max(.001f, Time.deltaTime * 26f);
    lastSkinPosition = position;
    CharacterSkinArt.SetMotion(characterModel, speed);
    if (bowSkinId != "solmolt") return;
    var match = BoundaryMatchController.Instance;
    if (skinMatch != match)
    {
        skinMatch = match;
        observedCatch = false;
    }
    bool starBall = match && match.OverthrowActive;
    if (starBall && skinFighter && match.CarryingStar(skinFighter)) observedCatch = true;
    int stage = WingStage(starBall, observedCatch, starBall && skinFighter ? match.Side(skinFighter) : 0,
        starBall ? match.Stars : default);
    if (shownSolmoltStage == stage) return;
    if (shownSolmoltStage >= 0) SfxManager.At(Fx.Wing, transform.position, .22f, 16);
    shownSolmoltStage = stage;
    CharacterSkinArt.SetStage(characterModel, stage);
}

private void RefreshLocalFirstPersonVisuals(string skinId)
{
    GetComponent<PlayerOutlinePresentation>()?.Refresh();
    if (!isOwner) return;
    Cam cameraController = GetLocalCameraController();
    if (cameraController != null)
        cameraController.RefreshLocalFirstPersonVisuals(skinId);
}

/// <summary>
/// The other player's position, used to point the hit arrow at whoever
/// landed the blow. Falls back to this player when no opponent is present.
/// </summary>
private Vector3 GetOpponentFeedbackPosition()
{
    BoundaryPlayerState self = GetComponent<BoundaryPlayerState>();
    if (self != null && BoundaryPlayerState.TryGetOpponent(self, out BoundaryPlayerState opponent) &&
        opponent != null)
        return opponent.transform.position;
    return transform.position;
}

private Cam GetLocalCameraController()
{
    if (localCameraController == null)
        localCameraController = GetComponentInChildren<Cam>(true);
    return localCameraController;
}

public static Transform FindSkinTemplateInScene(Scene scene, string templateName)
{
    if (!scene.IsValid() || string.IsNullOrWhiteSpace(templateName))
        return null;

    // Scene.GetRootGameObjects includes inactive roots. GameObject.Find does
    // not, which caused Practice mode to fall back to Beard whenever the
    // editor-only template container was hidden in the Game scene.
    foreach (GameObject root in scene.GetRootGameObjects())
    {
        Transform skinsRoot = FindNamedTransform(root.transform, "skins");
        if (skinsRoot == null)
            continue;

        Transform template = skinsRoot.Find(templateName);
        if (template != null)
            return template;
    }

    return null;
}

private static Transform FindNamedTransform(Transform root, string targetName)
{
    if (root == null)
        return null;
    if (root.name == targetName)
        return root;

    for (int i = 0; i < root.childCount; i++)
    {
        Transform found = FindNamedTransform(root.GetChild(i), targetName);
        if (found != null)
            return found;
    }

    return null;
}

private static string NormalizeSkinId(string skinId)
{
    return SkinAssetCatalog.Normalize(skinId);
}

private static void RemovePreviouslyEquippedSkins(Transform tilt)
{
    if (tilt == null) return;

    // More than one buffered/network update can arrive in one frame. Unity's
    // Destroy is deferred, so hide every old clone immediately and then remove
    // it. Iterating backwards also handles legacy clone names safely.
    for (int i = tilt.childCount - 1; i >= 0; i--)
    {
        Transform child = tilt.GetChild(i);
        if (child.name != "EquippedSkin" && child.name != "EquippedSunDucker" &&
            !child.name.StartsWith("EquippedTurtle"))
            continue;

        child.gameObject.SetActive(false);
#if UNITY_EDITOR
        if (!Application.isPlaying) DestroyImmediate(child.gameObject);
        else
#endif
            Destroy(child.gameObject);
    }
}

  private void FindUIButtons()
{
    // Using FindObjectOfType is often safer than Find if the UI is in the scene
    // Or, better yet, ensure these buttons are actually in the active scene
    abilityButton1 = GameObject.Find(btn1Name)?.GetComponent<Button>();
    abilityButton2 = GameObject.Find(btn2Name)?.GetComponent<Button>();
    abilityButton3 = GameObject.Find(btn3Name)?.GetComponent<Button>();

    if (abilityButton1 == null) Debug.LogWarning($"[PlayerAbilities] Could not find {btn1Name}");
}
    [ServerRpc]
    private void RequestSyncLoadout(AbilityId[] selectedIds)
    {
        EnsureGrappleAbility();
        EnsureHollowAbility();
        EnsureVoidAbility();
        EnsureBullseyeAbility();
        EnsureChargeAbility();
        EnsureSliceAbility();
        EnsureBaseAbility();
        EnsureSpiderAbility();
        if (serverHasAuthoritativeLoadout && !MatchesAuthoritativeLoadout(selectedIds))
        {
            Debug.LogWarning("[PlayerAbilities] Rejected an attempt to replace the active match loadout.");
            return;
        }
        if (!TryApplyAuthoritativeLoadout(selectedIds))
        {
            Debug.LogWarning("[PlayerAbilities] Rejected an invalid ability loadout.");
            return;
        }

        serverHasAuthoritativeLoadout = true;
        ApplySpiderEquippedVisual();
        SyncLoadoutToObservers(selectedIds);
    }

    private bool MatchesAuthoritativeLoadout(AbilityId[] selectedIds)
    {
        if (selectedIds == null || selectedIds.Length > slots.Length)
            return false;
        for (int index = 0; index < slots.Length; index++)
        {
            AbilityId? selected = index < selectedIds.Length ? selectedIds[index] : null;
            if (slots[index] != selected)
                return false;
        }
        return true;
    }

    private bool TryApplyAuthoritativeLoadout(AbilityId[] selectedIds)
    {
        if (selectedIds == null || selectedIds.Length > slots.Length)
            return false;

        for (int index = 0; index < selectedIds.Length; index++)
        {
            AbilityId id = selectedIds[index];
            if (!System.Enum.IsDefined(typeof(AbilityId), id) || !LoadoutManager.IsSelectable(id) ||
                registry == null ||
                !registry.TryGet(id, out _))
                return false;

            for (int earlierIndex = 0; earlierIndex < index; earlierIndex++)
            {
                if (selectedIds[earlierIndex] == id)
                    return false;
            }
        }

        for (int index = 0; index < slots.Length; index++)
            slots[index] = index < selectedIds.Length ? selectedIds[index] : null;
        return true;
    }

[ObserversRpc]
private void SyncLoadoutToObservers(AbilityId[] selectedIds)
{
    if (isOwner) return;

    for (int i = 0; i < slots.Length; i++)
        slots[i] = selectedIds != null && i < selectedIds.Length && LoadoutManager.IsAbilityEnabled(selectedIds[i])
            ? selectedIds[i] : null;

    EnsureSpiderAbility();
    ApplySpiderEquippedVisual();

    // Fixed line
    Debug.Log($"Synced {selectedIds.Length} abilities for player {owner?.id.ToString() ?? "Unknown"}");
}

    [ServerRpc]
    private void RequestActivateAbility(AbilityId id, Vector3 spawnPosition, Vector3 aimDirection)
    {
        ServerActivateAbility(id, spawnPosition, aimDirection);
    }

    private void ServerActivateAbility(AbilityId id, Vector3 spawnPosition, Vector3 aimDirection)
    {
        if (CityCastLocked) return;
        if (!IsFiniteVector(spawnPosition) || !IsFiniteVector(aimDirection) ||
            aimDirection.sqrMagnitude < 0.0001f ||
            // City Dash uses only the server's current body. A moving client may
            // be several metres behind when its request reaches this frame.
            (!(BoundarySkyline.Enabled && id == AbilityId.Dash) &&
             Vector3.Distance(spawnPosition, transform.position) > MaximumSubmittedAbilityOriginOffset) ||
            !IsAbilityEquipped(id))
            return;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (BoundarySkyline.Enabled && id != AbilityId.Dash && id != AbilityId.Teleport &&
            id != AbilityId.BlackThrow && id != AbilityId.AttractThrow && id != AbilityId.RepelThrow)
            return;
#endif
        if ((id == AbilityId.Dash || id == AbilityId.Slide) &&
            !TryConsumeServerAbilityCooldown(id))
            return;

        BoundaryMatchController.Instance?.NoteDuelInput(GetComponent<BoundaryPlayerState>());
        if (id == AbilityId.BlackThrow || id == AbilityId.AttractThrow || id == AbilityId.RepelThrow)
        {
            // Physical projectiles are instantiated exactly once on the server.
            // Their NetworkTransform then creates and moves the same projectile
            // for every observer.
            if (BoundarySkyline.Enabled)
            {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
                if (id == AbilityId.AttractThrow && cosmicFields.ContainsKey(GravityWellSlot)) return;
#endif
                if (!TryConsumeServerAbilityCooldown(id)) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
                if (ColiseumMap.Selected && id==AbilityId.AttractThrow)
                {
                    awaitingOrbitPulse=true;
                    queuedOrbitRelease=Vector3.zero;
                }
                if (ColiseumMap.Selected && id==AbilityId.RepelThrow && ResolveFighters())
                {
                    fieldCaster.ServerGrantInvulnerability(0.5f);
                    parryUntil.value=FieldTime+.5;
                    LaunchDwarf(transform.position,aimDirection.normalized,false);
                    opponentKit?.LaunchDwarf(transform.position,aimDirection.normalized,true);
                }
#endif
                spawnPosition = CityShotAim.CameraOrigin(transform.position, aimDirection, spawnPosition,
                    camera: GetLocalCameraController());

            }
            ActivateNetworkThrow(id, spawnPosition, aimDirection);
            return;
        }

        if (id == AbilityId.Teleport)
        {
            BeginServerTeleportWindup(spawnPosition, aimDirection);
            return;
        }

        if (BoundarySkyline.Enabled && id == AbilityId.Dash)
        {
            if (CityTeleportWinding || registry == null ||
                !registry.TryGet(id, out var ability) || !(ability is DashAbility dash) ||
                !dash.StartDash(aimDirection)) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Charge,
                transform.position,aimDirection,3.8f,35f,6f);
#endif
        }
        ObserversActivateAbility(id, aimDirection);
    }

    [ServerRpc]
    private void RequestBullseye(Vector3 submittedOrigin, Vector3 submittedDirection, int slotIndex)
    {
        ServerBullseye(submittedOrigin, submittedDirection, slotIndex);
    }

    private void ServerBullseye(Vector3 submittedOrigin, Vector3 submittedDirection, int slotIndex)
    {
        if (CityCastLocked) return;
        EnsureBullseyeAbility();
        if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Bullseye ||
            !IsFiniteVector(submittedOrigin) || !IsFiniteVector(submittedDirection) ||
            submittedDirection.sqrMagnitude < 0.0001f ||
            Vector3.Distance(submittedOrigin, transform.position) > MaximumSubmittedAbilityOriginOffset ||
            !TryConsumeServerAbilityCooldown(AbilityId.Bullseye))
            return;

        Vector3 direction = submittedDirection.normalized;
        if (BoundarySkyline.Enabled)
            submittedOrigin = CityShotAim.ClipLaunch(Physics.defaultPhysicsScene,
                transform.position, CityShotAim.CameraOrigin(transform.position, direction, submittedOrigin,
                    camera: GetLocalCameraController()), 0f);
        int projectileId = ++nextBullseyeProjectileId;
        serverBullseyePresentations[projectileId] = new ServerBullseyePresentationState
        {
            position = submittedOrigin,
            direction = direction,
            startedAt = Time.time
        };
        ObserversBeginBullseye(projectileId, submittedOrigin, direction);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (BoundarySkyline.Enabled)
        {
            // Start this iterator directly so its target/cover snapshot is taken
            // inside the validated cast, before its first physics yield.
            StartCoroutine(CityBullseye(projectileId, submittedOrigin, direction));
            return;
        }
#endif
        StartCoroutine(ServerRunBullseye(projectileId, submittedOrigin, direction));
    }

    /// <summary>
    /// Decides hit/miss and inner-vs-outer-ring the instant the throw is released, from
    /// where the crosshair (submitted origin/direction) was aimed at that exact moment and
    /// where the opponent was standing at that exact moment - not from simulating the
    /// knife's physical flight and seeing what it happens to collide with later. That old
    /// approach meant a perfectly-aimed throw could still whiff if the target so much as
    /// stepped during the knife's travel time, or if the raycast happened to clip one of
    /// the player's several overlapping colliders oddly. Locking the outcome to the release
    /// moment removes both of those failure modes. The knife you see still visually flies
    /// (at BullseyeAbility.ProjectileSpeed, toward wherever this resolves to) purely for
    /// presentation/feel and for the CPU's dodge logic below - it can no longer change the
    /// outcome once this method returns.
    /// </summary>
    private IEnumerator ServerRunBullseye(int projectileId, Vector3 origin, Vector3 direction)
    {
        float damage = 0f;
        bool centerHit = false;
        BoundaryPlayerState target = null;
        Vector3 endpoint = origin + direction * (BullseyeAbility.ProjectileSpeed * BullseyeAbility.MaximumLifetime);
        Vector3 endpointNormal = -direction;

        BoundaryPlayerState self = GetComponent<BoundaryPlayerState>();
        if (self != null && BoundaryPlayerState.TryGetOpponent(self, out BoundaryPlayerState opponent) &&
            opponent != null && opponent.transform.root != transform.root)
        {
            Vector3 targetCenter = BullseyeAbility.TargetCenter(opponent.transform.position);
            float alongRay = Vector3.Dot(targetCenter - origin, direction);
            if (alongRay > 0f)
            {
                float candidateDamage = BullseyeAbility.DamageForAim(origin, direction,
                    opponent.transform.position, out bool candidateCenterHit);
                if (candidateDamage > 0f)
                {
                    damage = candidateDamage;
                    centerHit = candidateCenterHit;
                    target = opponent;
                    endpoint = targetCenter;
                    endpointNormal = (origin - targetCenter).normalized;
                }
            }
        }

        int bridgeId = -1;
        if (BoundarySkyline.Enabled && Physics.Raycast(origin, direction, out RaycastHit cover,
            Vector3.Distance(origin, endpoint), 1 << 3, QueryTriggerInteraction.Ignore) &&
            BoundarySkyline.IsSurface(cover.collider))
        {
            endpoint = cover.point;
            endpointNormal = cover.normal;
            damage = 0f;
            target = null;
            BoundarySkyline.TryGetCoupling(cover.collider, out bridgeId);
        }

        float travelDistance = Vector3.Distance(origin, endpoint);
        float travelTime = travelDistance / BullseyeAbility.ProjectileSpeed;
        float startedAt = Time.time;
        while (Time.time - startedAt < travelTime)
        {
            yield return null;
            if (serverBullseyePresentations.TryGetValue(projectileId,
                    out ServerBullseyePresentationState presentationState))
            {
                float progress = travelTime > 0f ? Mathf.Clamp01((Time.time - startedAt) / travelTime) : 1f;
                presentationState.position = Vector3.Lerp(origin, endpoint, progress);
            }
        }

        bool applied = false;
        if (damage > 0f && target != null && CanReceiveServerAbilityDamage(target))
        {
            target.ServerApplyAbilityDamage(damage);
            target.ServerPushOwner(AbilityKnockback.Bullseye(direction, centerHit));
            PlayerAbilities victimAbilities = target.GetComponent<PlayerAbilities>();
            victimAbilities?.ServerNotifyBullseyeVictim();
            if (owner.HasValue)
                NotifyBullseyeAttacker(owner.Value, centerHit);
            applied = true;
        }

        if (bridgeId >= 0)
        {
            BoundaryMatchController match = BoundaryMatchController.Instance;
            if (match != null && match.Phase != BoundaryPhase.Waiting && match.PlatformContactCount(bridgeId) == 0)
                match.ServerRegisterPlatformContact(bridgeId);
        }
        serverBullseyePresentations.Remove(projectileId);
        ObserversEndBullseye(projectileId, endpoint, endpointNormal, applied);
    }

    [ServerRpc]
    private void RequestCharge(Vector3 submittedOrigin, Vector3 submittedDirection, int slotIndex)
    {
        ServerCharge(submittedOrigin, submittedDirection, slotIndex);
    }

    private void ServerCharge(Vector3 submittedOrigin, Vector3 submittedDirection, int slotIndex)
    {


        if (CityCastLocked) return;
        EnsureChargeAbility();
        if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Charge ||
            !IsFiniteVector(submittedOrigin) || !IsFiniteVector(submittedDirection) ||
            submittedDirection.sqrMagnitude < 0.0001f ||
            Vector3.Distance(submittedOrigin, transform.position) > MaximumSubmittedAbilityOriginOffset ||
            !TryConsumeServerAbilityCooldown(AbilityId.Charge))
            return;

        Vector3 direction = submittedDirection.normalized;
        if (BoundarySkyline.Enabled)
            submittedOrigin = CityShotAim.ClipLaunch(Physics.defaultPhysicsScene,
                transform.position, CityShotAim.CameraOrigin(transform.position, direction, submittedOrigin, 0.6f,
                    GetLocalCameraController()), ChargeAbility.ProjectileRadius);
        int projectileId = ++nextChargeProjectileId;
        serverChargePresentationActive = true;
        serverChargePresentationId = projectileId;
        serverChargePresentationStage = 0;
        serverChargePresentationPosition = submittedOrigin;
        serverChargePresentationDirection = direction;
        serverChargeStageStartedAt = Time.time;
        ObserversBeginCharge(projectileId, submittedOrigin, direction);
        StartCoroutine(ServerRunCharge(projectileId, submittedOrigin, direction));
    }

    private void ServerSpider(Vector3 submittedDirection, int slotIndex)
    {
        if (CityCastLocked) return;
        if (!isServer || slotIndex < 0 || slotIndex >= slots.Length ||
            slots[slotIndex] != AbilityId.Spider)
            return;

        if (!IsFiniteVector(submittedDirection) || submittedDirection.sqrMagnitude < 0.0001f)
        {
            SendSpiderStateToOwner(slotIndex);
            return;
        }

        EnsureSpiderAbility();
        BoundaryPlayerState casterState = GetComponent<BoundaryPlayerState>();
        if (casterState == null || casterState.State == BoundaryKnockoutState.Consumed)
            return;

        if (Time.time < serverSpiderCooldownUntil)
        {
            SendSpiderStateToOwner(slotIndex);
            return;
        }

        Vector3 direction = submittedDirection.normalized;
        int strikeNumber = serverSpiderShotsUsed + 1;
        int activeTentacleMask = SpiderAbility.TentacleMaskForStrike(strikeNumber);
        if (activeTentacleMask == 0)
            return;

        float strikeDistance = SpiderAbility.MaximumRange;
        if (TryFindActiveSpiderStrikeHit(activeTentacleMask, direction,
                SpiderAbility.MaximumRange, out RaycastHit initialHit) &&
            initialHit.collider.GetComponentInParent<BlackHoleKill>() == null)
        {
            float initialDistance = initialHit.distance;
            if (initialHit.collider.GetComponentInParent<BoundaryPlayerState>() != null)
                initialDistance += SpiderAbility.ClawForwardContactExtent;
            strikeDistance = Mathf.Clamp(initialDistance, 0.05f, SpiderAbility.MaximumRange);
        }

        int seed = unchecked(gameObject.GetInstanceID() * 397 ^ Mathf.RoundToInt(Time.time * 1000f) ^ strikeNumber);
        ObserversPlaySpiderStrike(strikeNumber, direction, strikeDistance, false,
            transform.position + direction * strikeDistance);

        serverSpiderShotsUsed = strikeNumber;
        if (serverSpiderShotsUsed >= SpiderAbility.StrikeCount)
        {
            serverSpiderShotsUsed = 0;
            serverSpiderCooldownUntil = Time.time + CityCooldown(SpiderAbility.CooldownSeconds);
        }

        StartCoroutine(ServerRunSpiderStrike(strikeNumber, direction, strikeDistance, seed));
        SendSpiderStateToOwner(slotIndex);
    }

    private bool TryFindActiveSpiderStrikeHit(int activeTentacleMask, Vector3 direction,
        float maxDistance, out RaycastHit nearestHit)
    {
        nearestHit = default;
        float nearestDistance = float.PositiveInfinity;
        bool foundHit = false;
        for (int tentacleIndex = 0; tentacleIndex < SpiderAbility.TentacleCount; tentacleIndex++)
        {
            if ((activeTentacleMask & (1 << tentacleIndex)) == 0)
                continue;

            Vector3 origin = spiderAbility.GetStrikeOrigin(tentacleIndex);
            if (SpiderAbility.TryFindStrikeHit(origin, direction, transform.root,
                    spiderRaycastHits, out RaycastHit tentacleHit, maxDistance) &&
                tentacleHit.distance < nearestDistance)
            {
                nearestHit = tentacleHit;
                nearestDistance = tentacleHit.distance;
                foundHit = true;
            }

            if (SpiderAbility.TryFindClawHit(origin, direction, transform.root,
                    spiderRaycastHits, out RaycastHit clawHit, maxDistance) &&
                clawHit.distance < nearestDistance)
            {
                nearestHit = clawHit;
                nearestDistance = clawHit.distance;
                foundHit = true;
            }
        }

        return foundHit;
    }

    private bool TryFindActiveSpiderTentacleContact(int activeTentacleMask,
        Vector3 direction, float previousDistance, float activeDistance,
        out Collider nearestCollider,
        out Vector3 nearestNormal, out float nearestDistance, out Vector3 nearestPoint)
    {
        nearestPoint = default;
        nearestCollider = null;
        nearestNormal = Vector3.zero;
        nearestDistance = float.PositiveInfinity;
        bool nearestIsPlayer = false;
        for (int tentacleIndex = 0; tentacleIndex < SpiderAbility.TentacleCount; tentacleIndex++)
        {
            if ((activeTentacleMask & (1 << tentacleIndex)) == 0)
                continue;

            Vector3 origin = spiderAbility.GetStrikeOrigin(tentacleIndex);
            if (SpiderAbility.TryFindTentacleContact(origin, direction, previousDistance,
                    activeDistance, tentacleIndex, transform.root, spiderContactOverlaps,
                    spiderRaycastHits,
                    out Collider candidateCollider, out Vector3 candidateNormal,
                    out float candidateDistance, out var candidatePoint))
            {
                bool candidateIsPlayer =
                    candidateCollider.GetComponentInParent<BoundaryPlayerState>() != null;
                if (nearestCollider != null &&
                    (!candidateIsPlayer && nearestIsPlayer ||
                     candidateIsPlayer == nearestIsPlayer && candidateDistance >= nearestDistance))
                {
                    continue;
                }

                nearestPoint = candidatePoint;
                nearestCollider = candidateCollider;
                nearestIsPlayer = candidateIsPlayer;
                nearestNormal = candidateNormal;
                nearestDistance = candidateDistance;
            }
        }

        return nearestCollider != null;
    }

    private IEnumerator ServerRunSpiderStrike(int strikeNumber, Vector3 direction,
        float strikeDistance, int seed)
    {
        if (!isServer)
            yield break;

        int activeTentacleMask = SpiderAbility.TentacleMaskForStrike(strikeNumber);
        BoundaryPlayerState casterState = GetComponent<BoundaryPlayerState>();
        if (casterState == null)
            yield break;

        float startedAt = Time.time;
        float previousActiveDistance = 0f;
        Rigidbody contactedBlackHole = null;
        bool extendingAgainstBlackHole = false;
        while (Time.time - startedAt < SpiderAbility.StrikeDurationSeconds)
        {
            if (casterState.State == BoundaryKnockoutState.Consumed)
                yield break;

            if (CityPhaseFrozen)
            {
                startedAt += Time.deltaTime;
                yield return null;
                continue;
            }
            float elapsed = Time.time - startedAt;
            // A latched black-hole contact must not recoil the owner or apply
            // one impulse per claw/frame. Wait for full extension, then push once.
            if (extendingAgainstBlackHole)
            {
                if (elapsed >= SpiderAbility.StrikeExtendSeconds)
                {
                    if (contactedBlackHole != null && !contactedBlackHole.isKinematic)
                        contactedBlackHole.AddForce(SpiderAbility.CalculateBlackHolePush(direction),
                            ForceMode.VelocityChange);
                    yield break;
                }
                yield return null;
                continue;
            }
            float activeDistance = strikeDistance * SpiderAbility.StrikeExtensionAt(elapsed);
            if (activeDistance > 0.001f && TryFindActiveSpiderTentacleContact(
                    activeTentacleMask, direction, previousActiveDistance, activeDistance,
                    out Collider hitCollider, out Vector3 hitNormal, out float hitDistance, out var contactPoint))
            {
                BlackHoleKill blackHole = hitCollider.GetComponentInParent<BlackHoleKill>();
                if (blackHole != null)
                {
                    contactedBlackHole = hitCollider.attachedRigidbody;
                    if (contactedBlackHole == null)
                        contactedBlackHole = blackHole.GetComponentInParent<Rigidbody>();
                    extendingAgainstBlackHole = true;
                    if (elapsed >= SpiderAbility.StrikeExtendSeconds)
                    {
                        if (contactedBlackHole != null && !contactedBlackHole.isKinematic)
                            contactedBlackHole.AddForce(SpiderAbility.CalculateBlackHolePush(direction),
                                ForceMode.VelocityChange);
                        yield break;
                    }
                    previousActiveDistance = activeDistance;
                    yield return null;
                    continue;
                }

                BoundaryPlayerState victim = hitCollider.GetComponentInParent<BoundaryPlayerState>();
                if (victim != null && victim.transform.root != transform.root)
                {
                    if (CanReceiveServerAbilityDamage(victim))
                    {
                        float damage=SpiderAbility.DamageForStrike(strikeNumber);
                        if (BoundarySkyline.Enabled)
                        {
                            if (!victim.ServerTryApplyCityHit(casterState,damage,direction, AbilityId.Spider)) yield break;
                        }
                        else victim.ServerApplyAbilityDamage(damage);
                        PlayerAbilities victimAbilities = victim.GetComponent<PlayerAbilities>();
                        victimAbilities?.ServerBeginSpiderStun(seed);
                        // Stun clears velocity. Apply the launch after that reset on every owner.
                        if (BoundarySkyline.Enabled)
                            ServerSpiderLaunch(casterState, victim, strikeNumber, direction);
                    }
                    yield break;
                }

                if (BoundarySkyline.Enabled && strikeNumber == SpiderAbility.StrikeCount)
                    ServerSpiderCrater(contactPoint,casterState);
                Vector3 surfaceRecoil = SpiderAbility.CalculateSurfaceRecoil(hitNormal,
                    hitDistance);
                if (surfaceRecoil.sqrMagnitude > 0.0001f)
                    casterState.ServerPushSpiderRecoil(surfaceRecoil);
                yield break;
            }

            previousActiveDistance = activeDistance;
            yield return null;
        }
    }

    private void ServerBeginSpiderStun(int seed)
    {
        if (!isServer)
            return;

        const float duration = SpiderAbility.StunSeconds;
        if (BoundarySkyline.Enabled)
            cityStunnedUntil = Mathf.Max(cityStunnedUntil, Time.time + duration);
        ObserversSpiderStun(duration, seed);
        PlayerMovement victimMovement = GetComponent<PlayerMovement>();
        if (victimMovement != null && victimMovement.HasSimulationAuthority)
        {
            victimMovement.ApplyAbilityStun(duration);
            if (!BoundarySkyline.Enabled && !victimMovement.IsCpuControlled)
                BoundaryHUD.ShowSpiderStunOverlay(duration);
        }
        else if (owner.HasValue)
        {
            ApplySpiderStunToOwner(owner.Value, duration);
        }
    }

    private void SendSpiderStateToOwner(int slotIndex)
    {
        if (!isServer || !owner.HasValue || slotIndex < 0 || slotIndex >= slots.Length)
            return;

        float remaining = Mathf.Max(0f, serverSpiderCooldownUntil - Time.time);
        int shotsUsed = remaining > 0f ? 0 : serverSpiderShotsUsed;
        ConfirmSpiderState(owner.Value, slotIndex, shotsUsed, remaining);
    }

    private void BeginLocalSpiderCooldown(int slotIndex, float durationSeconds)
    {
        if (slotIndex < 0 || slotIndex >= slots.Length)
            return;
        slotCooldownEnds[slotIndex] = Time.time + durationSeconds;
        cooldownVisuals[slotIndex]?.BeginCooldown(durationSeconds);
    }

    [ServerRpc]
    private void RequestSlice(Vector3 submittedDirection, int slotIndex)
    {
        ServerSlice(submittedDirection, slotIndex);
    }

    private void ServerSlice(Vector3 submittedDirection, int slotIndex)
    {
        if (CityCastLocked) return;
        EnsureSliceAbility();
        if (!ValidCombatSlot(slotIndex, AbilityId.Slice) ||
            !IsFiniteVector(submittedDirection) || submittedDirection.sqrMagnitude < 0.0001f ||
            !TryConsumeServerAbilityCooldown(AbilityId.Slice))
            return;

        Vector3 direction = submittedDirection.normalized;
        if (BoundarySkyline.Enabled)
        {
#if UNITY_EDITOR
            if (BoundaryDuelProbe.Running)
                BoundaryDuelProbe.RecordAcceptance(GetComponent<BoundaryPlayerState>(), AbilityId.Slice);
#endif
            if (ColiseumMap.Selected) ConfirmPermanentSlice();
            ServerCitySlice(direction);
            return;
        }
        bool hit = false;
        BoundaryPlayerState[] players = FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        foreach (BoundaryPlayerState player in players)
        {
            if (player == null || player.transform.root == transform.root ||
                !CanReceiveServerAbilityDamage(player) ||
                !SliceAbility.IsInSlash(transform.position, direction, player.transform.position))
                continue;
            player.ServerApplyAbilityDamage(SliceAbility.Damage);
            player.ServerPushOwner(AbilityKnockback.SliceVictim(
                transform.position, direction, player.transform.position));
            player.GetComponent<PlayerAbilities>()?.ServerNotifySliceVictim();
            hit = true;
        }

        // Arena cubes and black holes are server-simulated. Apply the same
        // authoritative field mechanism used by Repel Throw, so every client
        // receives the resulting movement through the existing transforms.
        BoundaryHazard.ServerApplyArenaMassField(
            transform.position,
            SliceAbility.Radius,
            true,
            SliceAbility.HazardRepelForce,
            SliceAbility.HazardRepelMaxVelocityChange,
            null);
        serverSlicePresentationOrigin = transform.position;
        serverSlicePresentationDirection = direction;
        serverSlicePresentationHit = hit;
        serverSlicePresentationEndsAt = Time.time + SliceAbility.SwingDuration + 0.4f;
        ObserversPlaySlice(transform.position, direction, hit);
    }

    private void SubmitSliceAirFracture(Vector3 start, Vector3 end)
    {
        if (!isOwner || !IsFiniteVector(start) || !IsFiniteVector(end))
            return;
        // Render immediately for the owner; the observer RPC excludes this
        // client so the same fracture is never spawned twice locally.
        SliceAirFracture.Create(start, end, sliceEnergyTexture, ++localSliceAirFractureId);
        RequestSliceAirFracture(start, end);
    }

    [ServerRpc]
    private void RequestSetSliceHold(bool active)
    {
        if (!active)
        {
            serverSliceHoldActive = false;
            return;
        }
        bool sliceEquipped = ColiseumMap.Selected;
        for (int index = 0; index < slots.Length; index++)
        {
            if (slots[index] == AbilityId.Slice)
            {
                sliceEquipped = true;
                break;
            }
        }
        if (sliceEquipped && !serverSliceHoldActive) citySliceHoldStarted = Time.time;
        serverSliceHoldActive = sliceEquipped;
        if (serverSliceHoldActive)
            nextServerSliceAirFractureAt = Time.time;
    }

    [ServerRpc]
    private void RequestSliceAirFracture(Vector3 start, Vector3 end)
    {
        if (!serverSliceHoldActive || Time.time < nextServerSliceAirFractureAt ||
            !IsFiniteVector(start) || !IsFiniteVector(end))
            return;
        float length = Vector3.Distance(start, end);
        if (length < 0.01f || length > 1.5f ||
            Vector3.Distance(start, transform.position) > 2.5f ||
            Vector3.Distance(end, transform.position) > 2.5f)
            return;
        nextServerSliceAirFractureAt = Time.time + 0.045f;
        int fractureId = ++nextSliceAirFractureId;
        for (int index = serverSliceFractures.Count - 1; index >= 0; index--)
        {
            if (Time.time >= serverSliceFractures[index].expiresAt)
                serverSliceFractures.RemoveAt(index);
        }
        serverSliceFractures.Add(new ServerSliceFractureState
        {
            start = start,
            end = end,
            id = fractureId,
            expiresAt = Time.time + SliceAirFracture.LifetimeSeconds
        });
        ObserversPlaySliceAirFracture(start, end, fractureId);
    }

    [ObserversRpc(excludeOwner: true)]
    private void ObserversPlaySliceAirFracture(Vector3 start, Vector3 end, int fractureId)
    {
        SliceAirFracture.Create(start, end, sliceEnergyTexture, fractureId);
    }

    [ObserversRpc]
    private void ObserversPlaySlice(Vector3 origin, Vector3 direction, bool hit)
    {
        EnsureSliceAbility();
        slicePresentation.Play(origin, direction, hit);
        AbilityFeedback.NoteCast(AbilityId.Slice, isOwner, origin);
        // This RPC runs on the swinging player's object, so the owner here
        // is the attacker; the victim is served by NotifySliceVictim.
        if (hit && isOwner)
            AbilityFeedback.ReportDealt(AbilityId.Slice, GetOpponentFeedbackPosition());
        if (hit)
            PlaySliceImpactPresentation(origin, direction);
    }

    /// <summary>
    /// Client presentation for a landed Slice: sparks blasted out of the
    /// victim along the swing, and the attacker's small bounce-back. The
    /// attacker's body is owner-simulated, so the owner applies its own recoil.
    /// </summary>
    private void PlaySliceImpactPresentation(Vector3 origin, Vector3 direction)
    {
        if (Application.isBatchMode)
            return;
        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        if (caster != null && BoundaryPlayerState.TryGetOpponent(caster, out BoundaryPlayerState target))
            PlayerHitReaction.For(target.transform)?.PrepareSliceImpact(
                SliceAbility.SwingDuration + SliceImpactInversionFlash.Duration);
        bool localAttacker = isOwner && !IsLocalCpu;
        if (localAttacker && !BoundarySkyline.Enabled)
        {
            PlayerMovement movement = GetComponent<PlayerMovement>();
            movement?.ApplyAbilityImpulse(AbilityKnockback.SliceAttacker(direction));
        }

        StartCoroutine(PlaySliceContactPresentation(origin, direction));
    }

    private IEnumerator PlaySliceContactPresentation(Vector3 origin, Vector3 direction)
    {
        yield return new WaitForSecondsRealtime(SliceAbility.SwingDuration);
        if (Application.isBatchMode)
            yield break;
        bool localAttacker = isOwner && !IsLocalCpu;

        BoundaryPlayerState self = GetComponent<BoundaryPlayerState>();
        if (self == null || !BoundaryPlayerState.TryGetOpponent(self, out BoundaryPlayerState victim) ||
            victim == null)
            yield break;

        Vector3 victimCenter = victim.transform.position +
            Vector3.up * PlayerMovement.StandingCenterHeight * 0.75f;
        SfxManager.PlayWorldClip(Resources.Load<AudioClip>("Boundary/SwordContact"),victimCenter,.95f);
        Vector3 away = Vector3.ProjectOnPlane(victimCenter - origin, Vector3.up);
        Vector3 impactDirection = away.sqrMagnitude > 0.01f ? away.normalized : direction;
        int seed = Mathf.RoundToInt((origin.x * 31f + origin.z * 17f +
            direction.x * 13f + direction.z * 7f) * 100f);

        // Both clients run this observer presentation locally: the attacker
        // sees the victim cutout, while the victim sees the attacker's cutout.
        ImpactJuice.Sparks(victimCenter, impactDirection,
            new Color(2.5f, 0.22f, 0.08f, 1f), new Color(2.5f, 2.5f, 2.5f, 1f),
            28, 21f, 70f, 0.075f, 0.28f);
        ImpactJuice.SliceBurstLines(victimCenter, seed);

        Vector3 cutSide = Vector3.Cross(Vector3.up, direction).normalized;
        if (cutSide.sqrMagnitude < 0.001f)
            cutSide = Vector3.right;
        Vector3 cutCenter = victimCenter + Vector3.up * 0.1f;
        SliceAirFracture.CreateImpact(cutCenter - cutSide * 0.62f + Vector3.up * 0.34f,
            cutCenter + cutSide * 0.62f - Vector3.up * 0.34f, sliceEnergyTexture, seed);
        Transform visibleOpponent = localAttacker ? victim.transform : transform;
        PlayerHitReaction.For(visibleOpponent)?.FlashSilhouette(SliceImpactInversionFlash.Duration);

        Cam localCamera = Cam.FindLocalOwner();
        Camera view = localCamera != null ? localCamera.GameplayCamera : Camera.main;
        Vector2 focus = new Vector2(0.5f, 0.5f);
        if (localAttacker && view != null)
        {
            Vector3 projected = view.WorldToViewportPoint(victimCenter);
            if (projected.z > 0f)
                focus = new Vector2(Mathf.Clamp(projected.x, 0.15f, 0.85f),
                    Mathf.Clamp(projected.y, 0.15f, 0.85f));
        }
        SliceImpactInversionFlash.Show(view, focus, seed);
        if (ColiseumMap.Selected && localCamera && localCamera.GameplayCamera)
            AnimeImpactRig.Present(localCamera, victimCenter, localAttacker ? 1f : .8f,
                ImpactJuice.HitStopSeconds(AbilityId.Slice, SliceAbility.Damage),
                localAttacker ? 15f : 12f, freezeCamera: true, flash: false);
        else
        {
            HitStopDriver.Request(ImpactJuice.HitStopSeconds(AbilityId.Slice, SliceAbility.Damage), true);
            localCamera?.RequestSliceImpactPunch(localAttacker ? 24f : 20f);
        }
        localCamera?.RequestSliceHitShake();
    }

    private void ServerNotifySliceVictim()
    {
        if (isServer && owner.HasValue)
            NotifySliceVictim(owner.Value);
    }

    [TargetRpc]
    private void NotifySliceVictim(PlayerID target)
    {
        if (!isOwner)
            return;

        AbilityFeedback.ReportTaken(AbilityId.Slice, GetOpponentFeedbackPosition());
    }

    private IEnumerator ServerRunCharge(int projectileId, Vector3 origin, Vector3 direction)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (BoundarySkyline.Enabled && !ColiseumMap.Selected) { yield return RunCityChargeProjectile(projectileId,origin,direction); yield break; }
#endif
        Vector3 localChargeOrigin = transform.InverseTransformPoint(origin);
        yield return new WaitForSeconds(ChargeAbility.ChargeSeconds);
        // Match the observer presentation: the ball remains attached during its
        // buildup and launches from the player's current position after 0.5s.
        Vector3 position = transform.TransformPoint(localChargeOrigin);
        serverChargePresentationPosition = position;
        var credit = GetComponent<BoundaryPlayerState>();
        Transform ignoreRoot = transform.root;
        float speed = ChargeAbility.ProjectileSpeed;
        float detonatesAt = Time.time + ChargeAbility.FirstTickDelay;
        RaycastHit[] hits = new RaycastHit[32];
        Collider[] overlaps = new Collider[32];
        Collider impactSurface = null;
        Vector3 surfacePoint = default;
        while (Time.time < detonatesAt)
        {
            yield return new WaitForFixedUpdate();
            int overlapCount = Physics.OverlapSphereNonAlloc(position,
                ChargeAbility.ProjectileRadius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            bool touchingObject = false;
            for (int index = 0; index < overlapCount; index++)
            {
                Collider candidate = overlaps[index];
                if (candidate != null && candidate.transform.root != ignoreRoot)
                {
                    impactSurface = candidate;
                    surfacePoint = position;
                    touchingObject = true;
                    break;
                }
            }
            if (touchingObject)
                break;

            float distance = speed * Time.fixedDeltaTime;
            int hitCount = Physics.SphereCastNonAlloc(position, ChargeAbility.ProjectileRadius,
                direction, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            int nearestIndex = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int index = 0; index < hitCount; index++)
            {
                Collider candidate = hits[index].collider;
                if (candidate == null || candidate.transform.root == ignoreRoot)
                    continue;
                if (hits[index].distance < nearestDistance)
                {
                    nearestIndex = index;
                    nearestDistance = hits[index].distance;
                }
            }
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected && credit != null && credit.transform == transform &&
                CityCombatImpact.TryReflect(credit,position,direction*speed,Mathf.Min(distance,nearestDistance),
                    out var defender,out var pivot,out var reflected))
            {
                credit = defender;
                ignoreRoot = defender.transform.root;
                position = pivot;
                direction = reflected.normalized;
                speed = reflected.magnitude;
                serverChargePresentationPosition = position;
                serverChargePresentationDirection = reflected / ChargeAbility.ProjectileSpeed;
                ObserversRedirectCityShot(AbilityId.Charge,projectileId,position,serverChargePresentationDirection);
                continue;
            }
#endif
            if (nearestIndex >= 0)
            {
                impactSurface = hits[nearestIndex].collider;
                surfacePoint = hits[nearestIndex].point;
                position = ChargeAbility.GetContactCenter(position, direction, nearestDistance);
                break;
            }
            position += direction * distance;
            serverChargePresentationPosition = position;
        }

        serverChargePresentationPosition = position;
        serverChargePresentationStage = 1;
        serverChargeStageStartedAt = Time.time;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && BoundaryMatchController.Instance is { } match)
        {
            match.ServerFracture(CityImpactKind.Charge, position, direction, 44, credit, 10, impactSurface, surfacePoint);
            match.StarImpulse(credit, position, Vector3.up, 0f, ChargeAbility.ExplosionRadius, 18f, radial: true);
        }
#endif
        ServerApplyChargeDamage(position, ChargeAbility.FirstTickDamage,credit);
        ObserversChargeFirstTick(projectileId, position);
        yield return new WaitForSeconds(ChargeAbility.SecondTickDelay);
        if (ColiseumMap.Selected)
            BoundaryMatchController.Instance?.StarImpulse(credit, position, Vector3.up, 0f,
                ChargeAbility.ExplosionRadius, 24f, radial: true);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Repel,position,
            direction,ChargeAbility.ExplosionRadius,64f);
#endif
        ServerApplyChargeDamage(position, ChargeAbility.SecondTickDamage,credit);
        ObserversChargeSecondTick(projectileId, position);
        serverChargePresentationActive = false;
    }

    private static void ServerApplyChargeDamage(Vector3 center, float damage, BoundaryPlayerState attacker = null)
    {
        BoundaryPlayerState[] players = FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        foreach (BoundaryPlayerState player in players)
        {
            if (player == null)
                continue;
            Vector3 playerCenter = player.transform.position + Vector3.up *
                PlayerMovement.ScaleDistance(ChargeAbility.TargetCenterHeight);
            if (CanReceiveServerAbilityDamage(player) &&
                ChargeAbility.IsInsideExplosion(playerCenter, center))
            {
                if (BoundarySkyline.Enabled)
                {
                    if (!CityShotAim.HasExposure(Physics.defaultPhysicsScene, center, player.transform.position))
                        continue;
                    if (!player.ServerTryApplyCityHit(attacker, damage, playerCenter - center, AbilityId.Charge)) continue;
                }
                else player.ServerApplyAbilityDamage(damage);
                player.ServerPushOwner(AbilityKnockback.Charge(center, playerCenter,
                    damage >= ChargeAbility.SecondTickDamage));
                player.GetComponent<PlayerAbilities>()?.ServerNotifyChargeHit();
            }
        }
    }

    private void ServerNotifyChargeHit()
    {
        if (!isServer)
            return;

        ObserversShowChargeHit();
        if (owner.HasValue)
            NotifyChargeVictim(owner.Value);
    }

    [ObserversRpc]
    private void ObserversShowChargeHit()
    {
        if (chargeElectroHitPrefab == null)
        {
            Transform fallbackAnchor = transform.Find("Visual/Tilt") ?? transform;
            PlayChargeHitPresentation(fallbackAnchor.position + Vector3.up *
                PlayerMovement.ScaleDistance(ChargeAbility.TargetCenterHeight));
            return;
        }

        Transform anchor = transform.Find("Visual/Tilt") ?? transform;
        GameObject effect = UnityProxy.InstantiateDirectly(chargeElectroHitPrefab,
            anchor.position + Vector3.up *
                PlayerMovement.ScaleDistance(ChargeAbility.TargetCenterHeight), Quaternion.identity);
        effect.name = "Charge Electro Hit (2 Seconds)";
        effect.transform.SetParent(anchor, true);
        Destroy(effect, ChargeAbility.HitEffectDuration);
        PlayChargeHitPresentation(anchor.position + Vector3.up *
            PlayerMovement.ScaleDistance(ChargeAbility.TargetCenterHeight));
    }

    /// <summary>Sparks off the victim and a crackling electric aftermath that dies down.</summary>
    private void PlayChargeHitPresentation(Vector3 victimCenter)
    {
        ImpactJuice.Sparks(victimCenter, Vector3.up, new Color(0.4f, 1.6f, 3f, 1f),
            new Color(2.6f, 2.8f, 3f, 1f), 30, 16f, 180f, 0.08f, 0.3f);
        ImpactJuice.Aftermath(transform, new Color(0.4f, 1.8f, 3.2f, 1f), new Color(2.4f, 2.8f, 3f, 1f),
            ChargeAbility.HitEffectDuration + 1.5f, true);
    }

    [TargetRpc]
    private void NotifyChargeVictim(PlayerID target)
    {
        if (!isOwner)
            return;

        GetLocalCameraController()?.RequestChargeHitShake();
        AbilityFeedback.ReportTaken(AbilityId.Charge, GetOpponentFeedbackPosition());
    }

    [ObserversRpc]
    private void ObserversBeginCharge(int projectileId, Vector3 origin, Vector3 direction)
    {
        EnsureChargeAbility();
        chargePresentation.Begin(projectileId, origin, direction);
        AbilityFeedback.NoteCast(AbilityId.Charge, isOwner, origin);
    }

    [ObserversRpc]
    private void ObserversChargeFirstTick(int projectileId, Vector3 position)
    {
        EnsureChargeAbility();
        chargePresentation.FirstTick(projectileId, position);
    }

    [ObserversRpc]
    private void ObserversChargeSecondTick(int projectileId, Vector3 position)
    {
        EnsureChargeAbility();
        chargePresentation.SecondTick(projectileId, position);
    }

    private void ServerNotifyBullseyeVictim()
    {
        if (isServer && owner.HasValue)
            NotifyBullseyeVictim(owner.Value);
    }

    [TargetRpc]
    private void NotifyBullseyeVictim(PlayerID target)
    {
        if (!isOwner)
            return;

        GetLocalCameraController()?.RequestBullseyeHitShake();
        AbilityFeedback.ReportTaken(AbilityId.Bullseye, GetOpponentFeedbackPosition());
    }

    [TargetRpc]
    private void NotifyBullseyeAttacker(PlayerID target, bool centerHit)
    {
        if (!isOwner)
            return;

        AbilityFeedback.ReportDealt(AbilityId.Bullseye, GetOpponentFeedbackPosition());
        PlayBullseyeAttackerImpact(centerHit);
        if (centerHit)
        {
            // Use the server-confirmed band. Generic generated-hit audio is
            // disabled for Bullseye and must not suppress its authored dragon clip.
            AbilitySfx.PlayBullseyeCenterDealt();
            BullseyeScreenFeedback.Show(bullseyeDragonOverlay);
        }
        else
        {
            // A ring hit is a real hit, but a lesser one - give it its own, snappier payoff
            // (a screen-edge vignette pulse + a metallic clang) instead of silently reusing
            // the center hit's dragon overlay, so it doesn't feel like nothing happened.
            BullseyeRingHitFeedback.Show();
            if (bullseyeRingHitClip != null)
                SfxManager.PlayWorldClip(bullseyeRingHitClip, transform.position, 0.8f);
        }
    }

    /// <summary>
    /// The attacker's payoff. A center hit is much bigger than a ring hit:
    /// a longer freeze, a heavier shake, a larger burst and a CRIT number.
    /// </summary>
    private void PlayBullseyeAttackerImpact(bool centerHit)
    {
        BoundaryPlayerState self = GetComponent<BoundaryPlayerState>();
        if (self == null || !BoundaryPlayerState.TryGetOpponent(self, out BoundaryPlayerState opponent) ||
            opponent == null)
            return;

        Vector3 target = BullseyeAbility.TargetCenter(opponent.transform.position);
        Vector3 away = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (centerHit)
        {
            BoundaryDamageNumber.MarkCrit(opponent.transform);
            ImpactJuice.HitStop(ImpactJuice.HitStopSeconds(AbilityId.Bullseye, BullseyeAbility.CenterDamage));
            ImpactJuice.LocalShake(0.3f, 0.11f);
            ImpactJuice.Burst(target, new Color(2.6f, 0.2f, 1.3f, 1f), 3.4f, 0.4f, 30f);
            ImpactJuice.Sparks(target, away, new Color(2.6f, 0.25f, 1.2f, 1f), new Color(2.6f, 2.2f, 1.4f, 1f),
                70, 30f, 120f, 0.11f, 0.45f);
        }
        else
        {
            ImpactJuice.LocalShake(0.14f, 0.045f);
            ImpactJuice.Burst(target, new Color(1.8f, 0.2f, 1f, 1f), 1.4f, 0.22f, 10f);
            ImpactJuice.Sparks(target, away, new Color(2f, 0.2f, 1f, 1f), new Color(2.2f, 2f, 2f, 1f),
                22, 18f, 70f, 0.07f, 0.3f);
        }
    }

    [ObserversRpc]
    private void ObserversBeginBullseye(int projectileId, Vector3 origin, Vector3 direction)
    {
        BeginBullseyePresentation(projectileId, origin, direction);
        AbilityFeedback.NoteCast(AbilityId.Bullseye, isOwner, origin);
    }

    private void BeginBullseyePresentation(int projectileId, Vector3 origin, Vector3 direction)
    {
        if (bullseyeProjectileVisuals.ContainsKey(projectileId))
            return;
        if (bullseyeThrowClip != null)
            SfxManager.PlayWorldClip(bullseyeThrowClip, origin, 0.85f);
        if (bullseyeKnifePrefab == null)
            return;
        // This is a replicated presentation copy, not a network identity. The
        // server RPC already synchronizes its lifetime to every observer.
        GameObject visual = UnityProxy.InstantiateDirectly(
            bullseyeKnifePrefab, origin, Quaternion.identity);
        visual.transform.localScale = Vector3.one * 0.55f;
        BullseyeAbility.PrepareKnifeVisual(visual);
        Vector3 localBladeAxis = BullseyeAbility.GetVisualLongAxisLocal(visual);
        Vector3 currentBladeAxis = visual.transform.TransformDirection(localBladeAxis);
        visual.transform.rotation = Quaternion.FromToRotation(currentBladeAxis, direction) *
            visual.transform.rotation;
        BullseyeKnifeEffects.AttachRedFlames(visual, true);
        // A thick, short comet tail behind the thin flame trail, so the knife
        // reads as a streaking comet rather than a dot at 570 m/s.
        ImpactJuice.AddTrail(visual, new Color(2.4f, 0.35f, 1.5f, 0.85f), new Color(1f, 0f, 0.6f, 0f),
            0.55f, 0.07f, 0.2f);
        ImpactJuice.AddTrail(visual, new Color(2.6f, 2.4f, 2.6f, 1f), new Color(1f, 0.4f, 0.9f, 0f),
            0.16f, 0.1f, 0.2f);
        BullseyeKnifeEffects.SpawnWindBurst(origin, direction);
        foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        Rigidbody body = visual.GetComponent<Rigidbody>();
        if (body != null)
            body.isKinematic = true;
        bullseyeProjectileVisuals[projectileId] = visual;
        StartCoroutine(MoveBullseyeVisual(projectileId, visual, direction));
    }

    private IEnumerator MoveBullseyeVisual(int projectileId, GameObject visual, Vector3 direction)
    {
        float expiresAt = Time.time + BullseyeAbility.MaximumLifetime + 2f;
        while (visual != null && bullseyeProjectileVisuals.ContainsKey(projectileId) &&
               Time.time < expiresAt)
        {
            if (CityPhaseFrozen)
            {
                yield return null;
                continue;
            }
            Vector3 flight = cityKnifeFlight.TryGetValue(projectileId,out var redirected) ? redirected : direction;
            visual.transform.position += flight * BullseyeAbility.ProjectileSpeed * Time.deltaTime;
            yield return null;
        }
        if (visual != null && bullseyeProjectileVisuals.TryGetValue(projectileId, out GameObject current) &&
            current == visual)
        {
            bullseyeProjectileVisuals.Remove(projectileId);
            UnityProxy.DestroyDirectly(visual);
        }
    }

    [ObserversRpc]
    private void ObserversEndBullseye(int projectileId, Vector3 point, Vector3 normal, bool playerHit)
    {
        cityKnifeFlight.Remove(projectileId);
        if (bullseyeProjectileVisuals.TryGetValue(projectileId, out GameObject visual))
        {
            bullseyeProjectileVisuals.Remove(projectileId);
            if (visual != null)
                UnityProxy.DestroyDirectly(visual);
        }
        Camera viewer = playerHit && BoundarySkyline.Enabled ? Camera.main : null;
        bool nearEye = viewer != null && BullseyeAbility.ImpactSurroundsEye(point, viewer.transform.position);
        if (playerHit)
        {
            // At the victim’s head the authored glow and shockwave billboards cover
            // the reticle. The hit tag, flinch, shake and compact sparks still play.
            ImpactJuice.Sparks(point, normal, new Color(2.4f, 0.25f, 1.3f, 1f),
                new Color(2.4f, 2.2f, 2.4f, 1f), nearEye ? 6 : 26, nearEye ? 8f : 20f, 80f,
                nearEye ? 0.025f : 0.08f, nearEye ? 0.12f : 0.32f);
        }
        else if (BoundarySkyline.Enabled && normal.sqrMagnitude > 0.1f)
        {
            // A short, amber strike marks the actual cover a shot stopped on.
            ImpactJuice.Sparks(point + normal * 0.04f, normal,
                new Color(1.9f, 0.65f, 0.12f), Color.white, 12, 11f, 62f, 0.07f, 0.2f);
            ImpactJuice.GroundBurst(point + normal * 0.04f, normal,
                new Color(1.6f, 0.57f, 0.11f), 0.75f, 0.15f, 0f);
        }
        if (playerHit && !nearEye && bullseyeHitEffectPrefab != null)
        {
            GameObject effect = UnityProxy.InstantiateDirectly(bullseyeHitEffectPrefab, point,
                Quaternion.LookRotation(normal.sqrMagnitude > 0.0001f ? normal : Vector3.up));
            Destroy(effect, 1f);
        }
    }

    public bool HasEquippedAbility(AbilityId id) => IsAbilityEquipped(id);

    private bool IsAbilityEquipped(AbilityId id)
    {
        if (ColiseumMap.Selected && LoadoutManager.IsBaseMove(id)) return true;
        if (!LoadoutManager.IsAbilityEnabled(id)) return false;
        for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
        {
            if (slots[slotIndex] == id)
                return true;
        }
        return false;
    }

    private bool TryConsumeServerAbilityCooldown(AbilityId id)
    {
        if (serverAbilityCooldownEnds.TryGetValue(id, out float cooldownEnd) && Time.time < cooldownEnd)
            return false;
        if (registry == null || !registry.TryGet(id, out IAbility ability))
            return false;

        float cooldown = id == AbilityId.Charge || id == AbilityId.Slice
            ? ability.CooldownDuration
            : GetPhaseAdjustedCooldown(ability.CooldownDuration);
        serverAbilityCooldownEnds[id] = Time.time + CityCooldown(cooldown);
        return true;
    }

    [ServerRpc]
    private void RequestHollow(Vector3 submittedEyePosition, Vector3 aimDirection, int slotIndex)
    {
        ServerHollow(submittedEyePosition, aimDirection, slotIndex);
    }

    private void ServerHollow(Vector3 submittedEyePosition, Vector3 aimDirection, int slotIndex)
    {
        if (CityCastLocked) return;
        EnsureHollowAbility();
        if (serverHollowRoutine != null || Time.time < serverHollowCooldownUntil ||
            slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Hollow ||
            !IsFiniteVector(submittedEyePosition) || !IsFiniteVector(aimDirection) ||
            aimDirection.sqrMagnitude < 0.0001f)
            return;

        Vector3 expectedEye = transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        if (Vector3.Distance(submittedEyePosition, expectedEye) > MaximumSubmittedEyeOffset)
            return;

        Vector3 direction = aimDirection.normalized;
        serverHollowCooldownUntil = Time.time + CityCooldown(HollowAbility.CooldownSeconds);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        flareParryCredited = false;
#endif
        serverHollowDirection = direction;
        serverHollowStartedAt = Time.time;
        ObserversBeginHollow(direction);
        serverHollowRoutine = StartCoroutine(ServerRunHollow());
    }

    private IEnumerator ServerRunHollow()
    {
        yield return new WaitForSeconds(HollowAbility.ChargeDuration + HollowAbility.AimLockGraceSeconds);

        while (CityPhaseFrozen) yield return null;
        if (CityCastLocked)
        {
            serverHollowRoutine = null;
            yield break;
        }
        Vector3 direction = serverHollowDirection;
        Vector3 origin = HollowAbility.GetBlastOrigin(transform.position, direction);
        serverHollowBlastOrigin = origin;
        if (BoundarySkyline.Enabled) ServerCarveCity(origin, direction);
        PlayerMovement movement = GetComponent<PlayerMovement>();
        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        if (movement != null && caster != null)
            caster.ServerPushOwner(HollowAbility.GetRecoilImpulse(direction, movement.jumpForce));
        BoundaryPlayerState[] targets = FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        float startedAt = Time.time;
        float lastTickAt = startedAt;
        while (Time.time - startedAt < HollowAbility.BlastDuration)
        {
            yield return new WaitForFixedUpdate();
            if (CityPhaseFrozen)
            {
                startedAt += Time.time-lastTickAt;
                lastTickAt = Time.time;
                continue;
            }
            float cappedNow = Mathf.Min(Time.time, startedAt + HollowAbility.BlastDuration);
            float elapsed = Mathf.Max(0f, cappedNow - lastTickAt);
            lastTickAt = cappedNow;
            if (elapsed <= 0f)
                continue;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected)
            {
                DamageStarFlare(origin,direction,elapsed,caster);
                continue;
            }
#endif
            foreach (BoundaryPlayerState target in targets)
            {
                if (target == null || target.transform.root == transform.root)
                    continue;
                Vector3 targetCenter = target.transform.position + Vector3.up *
                    PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
                if (HollowAbility.IsPointInsideBlast(targetCenter, origin, direction))
                    target.ServerApplyAbilityDamage(HollowAbility.DamagePerSecond * elapsed,caster);
            }
        }

        serverHollowRoutine = null;
    }

    [ServerRpc]
    private void RequestVoid(Vector3 submittedAimDirection, int slotIndex)
    {
        ServerVoid(submittedAimDirection, slotIndex);
    }

    private void ServerVoid(Vector3 submittedAimDirection, int slotIndex)
    {
        if (CityCastLocked) return;
        EnsureVoidAbility();
        if (serverVoidRoutine != null || Time.time < serverVoidCooldownUntil ||
            slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Void ||
            !IsFiniteVector(submittedAimDirection) || submittedAimDirection.sqrMagnitude < 0.0001f)
            return;

        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        bool practiceMode = GameManager.I != null && GameManager.I.IsPlayground;
        BoundaryPlayerState opponent = null;
        bool hasOpponent = caster != null &&
            BoundaryPlayerState.TryGetOpponent(caster, out opponent);
        float opponentHealth = hasOpponent && opponent != null ? opponent.CurrentHealth : 0f;
        if (caster == null || (BoundarySkyline.Enabled ? !CityDomainReady :
            !VoidAbility.CanActivateForMode(practiceMode, hasOpponent, caster.CurrentHealth, opponentHealth)))
            return;

        Vector3 groundPosition = VoidAbility.GetBlackHoleGroundPosition(transform.position,
            submittedAimDirection);
        int seed = unchecked(gameObject.GetInstanceID() * 397 ^ Mathf.RoundToInt(Time.time * 1000f));
        if (BoundarySkyline.Enabled)
            ServerOpenCityDomain();
        else
        {
            serverVoidCooldownUntil = Time.time + VoidAbility.CooldownSeconds;
            caster.ServerGrantInvulnerability(VoidAbility.ImmunitySeconds);
        }
        if (owner.HasValue)
            ConfirmVoidCooldown(owner.Value, slotIndex);
        serverVoidPosition = groundPosition;
        serverVoidSeed = seed;
        serverVoidStartedAt = Time.time;
        serverVoidOpeningAt = Time.unscaledTime;
        if (ColiseumMap.Selected && BoundaryMatchController.Instance is { } director)
            director.ServerHoldCinematic(director.CinematicTime + Cam.VoidShotDuration);
        ObserversBeginVoid(groundPosition, seed);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Attract,
            groundPosition + Vector3.up * VoidAbility.BlackHoleHeight,Vector3.up,24f,74f);
        CityFractureWorld.InScene(gameObject.scene)?.Flagship?.VoidPulse(BoundaryMatchController.Instance,
            groundPosition + Vector3.up * VoidAbility.BlackHoleHeight);
#endif
        serverVoidRoutine = StartCoroutine(ServerRunVoid(groundPosition, opponent));
    }

    private IEnumerator ServerRunVoid(Vector3 groundPosition, BoundaryPlayerState opponent)
    {
        Vector3 blackHolePosition = groundPosition + Vector3.up * VoidAbility.BlackHoleHeight;
        float endsAt = Time.time + VoidAbility.DurationSeconds;
        float nextOpponentPullAt = Time.time;
        while (Time.time < endsAt)
        {
            yield return new WaitForFixedUpdate();
            if (CityPhaseFrozen)
            {
                endsAt += Time.fixedDeltaTime;
                continue;
            }
            if (Time.time >= nextOpponentPullAt)
            {
                PullVoidOpponent(blackHolePosition, opponent, 0.1f);
                nextOpponentPullAt = Time.time + 0.1f;
            }
        }

        ServerCloseCityDomain();
        serverVoidRoutine = null;
    }

    private static void PullVoidOpponent(Vector3 center, BoundaryPlayerState opponent, float elapsed)
    {
        if (opponent == null)
            return;
        Vector3 delta = center - (opponent.transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight));
        Vector3 velocityChange = VoidAbility.GravityVelocityChange(delta, elapsed);
        if (velocityChange.sqrMagnitude > 0f)
            opponent.ServerPushOwner(velocityChange);
    }

    [TargetRpc]
    private void ConfirmVoidCooldown(PlayerID target, int slotIndex)
    {
        if (!isOwner || slotIndex < 0 || slotIndex >= slotCooldownEnds.Length)
            return;
        float duration=BoundarySkyline.Enabled ? 0f : VoidAbility.CooldownSeconds;
        slotCooldownEnds[slotIndex] = Time.time + duration;
        cooldownVisuals[slotIndex]?.BeginCooldown(duration);
    }

    [ObserversRpc]
    private void ObserversBeginVoid(Vector3 groundPosition, int seed)
    {
        serverVoidPosition = groundPosition;
        EnsureVoidAbility();
        BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
        bool hasOpponent = caster != null && BoundaryPlayerState.TryGetOpponent(caster, out _);
        voidAbility.BeginPresentation(groundPosition, seed,
            VoidAbility.ShouldShowEnemyHighlight(isOwner && caster != null && !caster.IsCpu, hasOpponent));
        AbilityFeedback.NoteCast(AbilityId.Void, isOwner, groundPosition);
        if (ColiseumMap.Selected && !Application.isBatchMode)
            Cam.FindLocalOwner()?.BeginVoidShot(transform, groundPosition, seed);
    }

    [ObserversRpc]
    private void ObserversBeginHollow(Vector3 direction)
    {
        EnsureHollowAbility();
        hollowAbility.BeginPresentation(direction, true, localCaster: isOwner);
        AbilityFeedback.NoteCast(AbilityId.Hollow, isOwner, transform.position);
        // Every observing client resolves and shakes its OWN local camera
        // here, not "isOwner of this ability's object" - the blast should
        // hit the victim's screen as hard as the caster's, matching
        // RequestHollowShake's duration/strength on both sides.
        Cam.FindLocalOwner()?.RequestHollowShake();
    }

    [ServerRpc]
    private void RequestGrapple(Vector3 aimOrigin, Vector3 requestedPoint,
        NetworkIdentity requestedTarget, int slotIndex)
    {
        ServerGrapple(aimOrigin, requestedPoint, requestedTarget, slotIndex);
    }

    private void ServerGrapple(Vector3 aimOrigin, Vector3 requestedPoint,
        NetworkIdentity requestedTarget, int slotIndex)
    {
        EnsureGrappleAbility();
        if (CityCastLocked || CityTeleportWinding || serverGrappleRoutine != null || Time.time < serverGrappleCooldownUntil ||
            !ValidCombatSlot(slotIndex, AbilityId.Grapple) ||
            !IsFiniteVector(aimOrigin) || !IsFiniteVector(requestedPoint))
            return;

        Vector3 expectedEye = transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(GrappleEyeHeight);
        if (Vector3.Distance(aimOrigin, expectedEye) > MaximumSubmittedEyeOffset)
            return;

        Vector3 validatedPoint = requestedTarget != null
            ? requestedTarget.transform.TransformPoint(requestedPoint)
            : requestedPoint;
        if (ColiseumMap.Selected && !GrappleAbility.IsColiseumAnchor(validatedPoint))
            return;

        Vector3 rayDelta = validatedPoint - aimOrigin;
        float requestedDistance = rayDelta.magnitude;
        Vector3 serverFacing = BoundarySkyline.Enabled && TryGetComponent<PlayerMovement>(out var movement)
            ? movement.CityFacing : transform.forward;
        if (!GrappleAbility.IsAimWithinServerFacing(serverFacing, rayDelta) ||
            !GrappleAbility.IsAimWithinServerFacing(serverFacing, validatedPoint - expectedEye))
            return;

        var objectiveMatch = BoundaryMatchController.Instance;
        if (!requestedTarget && requestedDistance > .01f && requestedDistance <= GrappleAbility.MaximumRange &&
            objectiveMatch &&
            objectiveMatch.StarGrappleTarget(aimOrigin,rayDelta.normalized,GrappleAbility.MaximumRange,out var objective) &&
            (objective-requestedPoint).sqrMagnitude < 6.25f)
        {
            serverGrappleCooldownUntil = Time.time + CityCooldown(GrappleAbility.CooldownSeconds);
            objectiveMatch.StarImpulse(GetComponent<BoundaryPlayerState>(),aimOrigin,rayDelta.normalized,requestedDistance,4,-38);
            objectiveMatch.AcceptedObjectiveHook(GetComponent<BoundaryPlayerState>(), objective);
            ObserversBeginGrapple(objective,null,true);
            if (owner.HasValue) ConfirmGrappleCooldown(owner.Value,slotIndex);
            StartCoroutine(EndObjectiveTether());
            return;
        }
        if (requestedDistance <= 0.001f || requestedDistance > GrappleAbility.MaximumRange ||
            !GrappleRay(aimOrigin, rayDelta / requestedDistance, requestedDistance + GrappleHitValidationTolerance, out RaycastHit hit) ||
            !TryResolveGrappleTarget(hit, out bool movable, out Rigidbody targetBody,
                out NetworkIdentity targetIdentity))
            return;

        if (movable && targetBody && targetBody.TryGetComponent<BoundaryPlayerState>(out var grappleFighter) &&
            grappleFighter.IsAlly(GetComponent<BoundaryPlayerState>())) return;

        if (movable && targetIdentity != null
            ? requestedTarget == null || targetIdentity != requestedTarget
            : requestedTarget != null || Vector3.Distance(hit.point, requestedPoint) > GrappleHitValidationTolerance)
            return;

        serverGrappleCooldownUntil = Time.time + CityCooldown(GrappleAbility.CooldownSeconds);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected)
        {
            var attachment = CosmicAttachment.Capture(hit.point,hit.collider,transform,null);
            grappleAttachment.value = attachment;
            if (movable && targetBody != null && targetBody.isKinematic)
                CityFractureWorld.InScene(gameObject.scene)?.PullChunk(hit.collider, transform.position);
        }
#endif
        serverGrapplePresentationActive = true;
        serverGrapplePoint = hit.point;
        serverGrappleTarget = targetIdentity;
        serverGrappleTargetLocalPoint = targetIdentity != null
            ? targetIdentity.transform.InverseTransformPoint(hit.point)
            : Vector3.zero;
        serverGrappleMovable = movable;
        serverGrappleStartedAt = Time.time;
        ObserversBeginGrapple(hit.point, targetIdentity, movable);
        if (owner.HasValue)
            ConfirmGrappleCooldown(owner.Value, slotIndex);
        serverGrappleRoutine = StartCoroutine(CompleteServerGrapple(
            targetBody, hit.point, movable, Time.time, ColiseumMap.Selected && !movable && hit.normal.y > .65f));
    }

    private IEnumerator EndObjectiveTether()
    {
        yield return new WaitForSeconds(.24f);
        ObserversEndGrapple();
    }

    private IEnumerator CompleteServerGrapple(Rigidbody targetBody, Vector3 staticAnchor, bool movable,
        float activatedAt, bool deck)
    {
        Rigidbody playerBody = GetComponentInChildren<Rigidbody>();
        float launchY = playerBody ? playerBody.linearVelocity.y : 0f;
        float cableTravelTime = GrappleAbility.GetCableTravelDuration(
            Vector3.Distance(transform.position, staticAnchor));
        yield return new WaitForSeconds(cableTravelTime);

        var movement = BoundarySkyline.Enabled && !movable ? GetComponent<PlayerMovement>() : null;
        Vector3 approachAxis = Vector3.zero;
        float visibleUntil = Time.time + 0.14f;
        while ((BoundaryMatchController.GameplayPaused || !CityCastLocked) && !GrappleAbility.HasTimedOut(activatedAt, Time.time) && (movable
            ? targetBody != null && (Time.time < visibleUntil || Vector3.Distance(targetBody.position, transform.position) > 1.5f)
            : playerBody != null && (Time.time < visibleUntil || Vector3.Distance(playerBody.worldCenterOfMass, staticAnchor) > GrappleAbility.ReleaseDistance)))
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (BoundaryMatchController.GameplayPaused) { yield return CityPhysicsStep; continue; }
            if (ColiseumMap.Selected &&
                (!grappleAttachment.value.TryResolve(transform, null, out staticAnchor) ||
                 !GrappleAbility.IsColiseumAnchor(staticAnchor)))
                break;
#endif
            if (movable)
                {
                    if (targetBody.isKinematic) { yield return CityPhysicsStep; continue; }
                    float acceleration = ColiseumMap.Selected ? Mathf.Clamp(220f / Mathf.Max(0.1f, targetBody.mass), 4f, 65f) : 36f;
                    targetBody.AddForce((transform.position - targetBody.position).normalized * acceleration, ForceMode.Acceleration);
                }
            else if (movement != null && playerBody != null)
            {
                Vector3 delta = staticAnchor - playerBody.worldCenterOfMass;
                // A floor hit anchors the cable at the surface. Pull the capsule feet to it,
                // compensating for the fall during cable travel without granting extra jump speed.
                if (deck)
                {
                    delta.y += playerBody.worldCenterOfMass.y - movement.TransitPhysicsFeet.y;
                    if (cityGrapplePull == null && playerBody.linearVelocity.y < 0f)
                    {
                        var velocity = playerBody.linearVelocity;
                        float crossingTime = delta.magnitude / GrappleAbility.MaximumTraversalSpeed;
                        float lift = -.5f * PlayerMovement.GravityY * crossingTime;
                        velocity.y = Mathf.Max(velocity.y, Mathf.Min(launchY, 0f) + lift);
                        playerBody.linearVelocity = velocity;
                    }
                }
                float clearance=GrappleAbility.ReleaseDistance+playerBody.linearVelocity.magnitude*Time.fixedDeltaTime;
                bool catchTick = cityGrapplePull == null;
                // Arrival clearance prevents overshoot on a swing. Inside that
                // clearance a new hook still needs one pull before it releases.
                bool closeCatch = catchTick && ColiseumMap.Selected && delta.sqrMagnitude <= clearance * clearance;
                if(approachAxis==Vector3.zero) approachAxis=delta.normalized;
                if (!closeCatch && Vector3.Dot(delta,approachAxis)<=clearance) break;
                if (catchTick)
                {
                    cityGrapplePull = movement;
                    movement.SetMovementSuppressed(true, GrappleAbility.MaximumTraversalSpeed, false);
                }
                if (closeCatch)
                {
                    playerBody.linearVelocity = GrappleAbility.CloseCatchVelocity(playerBody.linearVelocity, delta);
                    ReleaseCityGrapplePull();
                    while (Time.time < visibleUntil) yield return CityPhysicsStep;
                    break;
                }
                playerBody.linearVelocity = GrappleAbility.CalculateTraversalVelocity(
                    playerBody.linearVelocity, delta, Time.fixedDeltaTime, catchTick, GrappleAbility.SwingInput(movement));
            }
            yield return CityPhysicsStep;
        }
        ReleaseCityGrapplePull();
        serverGrapplePresentationActive = false;
        ObserversEndGrapple();
        serverGrappleRoutine = null;
    }

    [TargetRpc]
    private void ConfirmGrappleCooldown(PlayerID target, int slotIndex)
    {
        if (!isOwner || slotIndex < 0 || slotIndex >= slotCooldownEnds.Length)
            return;
        slotCooldownEnds[slotIndex] = Time.time + CityCooldown(GrappleAbility.CooldownSeconds);
        cooldownVisuals[slotIndex]?.BeginCooldown(CityCooldown(GrappleAbility.CooldownSeconds));
    }

    [ObserversRpc]
    private void ObserversBeginGrapple(Vector3 hitPoint, NetworkIdentity targetIdentity, bool movable)
    {
        coliseumControls?.MarkUsed(AbilityId.Grapple, CityCooldown(GrappleAbility.CooldownSeconds));
        EnsureGrappleAbility();
        grappleAbility.BeginPresentation(hitPoint,
            movable && targetIdentity != null ? targetIdentity.transform : null, movable);
        AbilityFeedback.NoteCast(AbilityId.Grapple, isOwner, hitPoint);
        if (isOwner)
            GetLocalCameraController()?.ShowThrowArm((hitPoint - transform.position).normalized);
    }

    [ObserversRpc]
    private void ObserversEndGrapple()
    {
        grappleAbility?.EndPresentation();
    }

    private void ReleaseCityGrapplePull()
    {
        if (cityGrapplePull == null) return;
        cityGrapplePull.ReleaseMovementSuppressionPreservingMomentum(grapple:true);
        cityGrapplePull = null;
    }

    public void CancelGrappleForJump()
    {
        if (BoundarySkyline.Enabled)
        {
            if (isServer && serverGrappleRoutine != null) ServerCancelCpuGrapple();
            return;
        }
        if ((!isOwner && !IsLocalCpu) || grappleAbility == null)
            return;
        grappleAbility.EndPresentation();
        if (IsLocalCpu)
            ServerCancelCpuGrapple();
        else
            RequestCancelGrapple();
    }

    [ServerRpc]
    private void RequestCancelGrapple()
    {
        if (serverGrappleRoutine!=null) ServerCancelCpuGrapple();
    }

    private void ServerCancelCpuGrapple()
    {
        if (serverGrappleRoutine != null)
        {
            StopCoroutine(serverGrappleRoutine);
            serverGrappleRoutine = null;
        }
        ReleaseCityGrapplePull();
        serverGrapplePresentationActive = false;
        ObserversEndGrapple();
    }

    private void BeginServerTeleportWindup(Vector3 aimOrigin, Vector3 aimDirection)
    {
        if (serverTeleportWindup != null ||
            (serverAbilityCooldownEnds.TryGetValue(AbilityId.Teleport, out float until) && Time.time < until) ||
            registry == null ||
            !registry.TryGet(AbilityId.Teleport, out var ability) ||
            !(ability is TeleportAbility teleport))
            return;

        if (!teleport.TryPrepareWindup(aimOrigin, aimDirection, out Vector3 start, out Vector3 destination,
                out Vector3 direction))
        {
            ObserversTeleportFailed(start, direction);
            return;
        }

        Vector3 entryVelocity = Vector3.zero;
        bool carryMomentum = ColiseumMap.Selected;
        if (BoundarySkyline.Enabled)
        {
            if (serverGrappleRoutine != null) ServerCancelCpuGrapple();
            cityWindingTeleport = teleport;
            entryVelocity = teleport.BeginCityWindupMotion();
        }
        ObserversBeginTeleportWindup(start, direction);
        serverTeleportWindup = StartCoroutine(CompleteServerTeleportWindup(teleport, destination, direction,
            entryVelocity, carryMomentum));
    }

    private IEnumerator CompleteServerTeleportWindup(TeleportAbility teleport, Vector3 destination, Vector3 direction,
        Vector3 entryVelocity, bool carryMomentum)
    {
        var match = BoundaryMatchController.Instance;
        var initialPhase = match != null ? match.Phase : BoundaryPhase.Waiting;
        yield return new WaitForSeconds(TeleportAbility.WindupDuration);
        while (BoundaryMatchController.GameplayPaused) yield return null;
        bool phaseValid = !BoundarySkyline.Enabled || (match != null && match.Phase == initialPhase && !CityCastLocked);
        cityWindingTeleport?.EndCityWindupMotion();
        cityWindingTeleport = null;
        if (phaseValid && teleport != null && teleport.TryCompleteServerTeleport(ref destination))
        {
            serverAbilityCooldownEnds[AbilityId.Teleport] = Time.time + teleport.RecoveryAfterWindup;
            if (carryMomentum) teleport.RestoreCityPortalMomentum(entryVelocity);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Repel,destination,direction,7f,38f);
#endif
            ObserversCompleteTeleportWindup(destination, direction);
        }
        else
            ObserversTeleportFailed(transform.position, direction);
        serverTeleportWindup = null;
    }

    [ObserversRpc]
    private void ObserversBeginTeleportWindup(Vector3 start, Vector3 direction)
    {
        if (registry != null && registry.TryGet(AbilityId.Teleport, out var ability) &&
            ability is TeleportAbility teleport)
            teleport.BeginWindupPresentation(start, direction);
    }

    [ObserversRpc]
    private void ObserversCompleteTeleportWindup(Vector3 destination, Vector3 direction)
    {
        if (registry != null && registry.TryGet(AbilityId.Teleport, out var ability) &&
            ability is TeleportAbility teleport)
        {
            teleport.CompleteWindupPresentation(destination, direction);
            if (!isOwner || IsLocalCpu) return;
            float duration = teleport.RecoveryAfterWindup;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != AbilityId.Teleport) continue;
                slotCooldownEnds[i] = Time.time + duration;
                cooldownVisuals[i]?.BeginCooldown(duration);
            }
        }
    }

    [ObserversRpc]
    private void ObserversTeleportFailed(Vector3 start, Vector3 direction)
    {
        if (registry != null && registry.TryGet(AbilityId.Teleport, out var ability) &&
            ability is TeleportAbility teleport)
            teleport.PlayFailurePresentation(start, direction);
    }

private void ActivateNetworkThrow(AbilityId id, Vector3 spawnPosition, Vector3 aimDirection)
{
    if (registry == null || !registry.TryGet(id, out var ability))
    {
        Debug.LogError($"[PlayerAbilities] Could not find network throw ability {AbilityRegistry.DisplayName(id)}");
        return;
    }

    if (ability is BlackThrow blackThrow)
    {
        blackThrow.ActivateFromNetwork(spawnPosition, aimDirection);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected) remainingOrbs.value = blackThrow.Charges;
#endif
    }
    else if (ability is AttractThrow attractThrow)
        attractThrow.ActivateFromNetwork(spawnPosition, aimDirection);
    else if (ability is RepelThrow repelThrow)
        repelThrow.ActivateFromNetwork(spawnPosition, aimDirection);
}

[ObserversRpc]
private void ObserversActivateAbility(AbilityId id, Vector3 aimDirection)
{
    if (id == AbilityId.Dash) coliseumControls?.MarkUsed(id, CityCooldown(DashAbility.ColiseumCooldownSeconds));
    AbilityFeedback.NoteCast(id, isOwner, transform.position);

    // In the metropolis, the host already played the effects during simulation.
    if (id == AbilityId.Dash && registry != null && registry.TryGet(id, out var dashAbility) &&
        dashAbility is DashAbility dash)
    {
        if (BoundarySkyline.Enabled)
        {
            bool previewed = isOwner && DashPreviewPending;
            dashPreviewAt = float.NegativeInfinity;
            if (!isServer && !previewed) dash.PlayObserverPresentation(aimDirection);
        }
        else if (isOwner || IsLocalCpu)
            dash.Activate();
        else
            dash.PlayObserverPresentation(aimDirection);
        return;
    }

    if (id == AbilityId.Slide && registry != null && registry.TryGet(id, out var slideAbility) &&
        slideAbility is SlideAbility slide)
    {
        if (BoundarySkyline.Enabled)
        {
            if (!isServer) slide.PlayObserverPresentation(aimDirection);
        }
        else if (isOwner || IsLocalCpu)
            slide.Activate();
        else
            slide.PlayObserverPresentation(aimDirection);
        return;
    }

    ActivateAbility(id);
}

// Slide jumps are resolved by the owning player, so relay the short radial
// burst separately once that move has actually happened.
public void NotifySlideJumpPresentation(Vector3 position)
{
    if (isOwner)
        RequestSlideJumpPresentation(position);
}

[ServerRpc]
private void RequestSlideJumpPresentation(Vector3 position)
{
    ObserversPlaySlideJumpPresentation(position);
}

[ObserversRpc(excludeOwner: true)]
private void ObserversPlaySlideJumpPresentation(Vector3 position)
{
    if (registry != null && registry.TryGet(AbilityId.Slide, out var ability) &&
        ability is SlideAbility slide)
        slide.PlayObserverJumpBurst(position);
}

private void ActivateAbility(AbilityId id)
{
    if (registry != null && registry.TryGet(id, out var ability))
    {
        Debug.Log($"[PlayerAbilities] Found ability, calling Activate()");
        ability.Activate();
    }
    else
    {
        Debug.LogError($"[PlayerAbilities] Could not find ability {AbilityRegistry.DisplayName(id)} in registry");
    }
}
    void ApplyLocalLoadout(AbilityId[] selected)
    {
        for (int i = 0; i < slots.Length; i++)
            slots[i] = i < selected.Length ? selected[i] : null;
        ApplySpiderEquippedVisual();
    }

    void WireButtons()
    {
        SetupButton(abilityButton1, 0);
        SetupButton(abilityButton2, 1);
        SetupButton(abilityButton3, 2);
        SetupAbilityCancelZone();
    }

    private void SetupAbilityCancelZone()
    {
        if (abilityButton1 == null) return;
        RectTransform first = abilityButton1.GetComponent<RectTransform>();
        Canvas canvas = first.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        Transform existing = canvas.transform.Find("AbilityCancelZone");
        RectTransform zone;
        if (existing != null)
            zone = (RectTransform)existing;
        else
        {
            GameObject control = new GameObject("AbilityCancelZone", typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic), typeof(AbilityCancelZone));
            zone = (RectTransform)control.transform;
            control.layer = 5;
            zone.SetParent(canvas.transform, false);
            CircleGraphic oval = control.GetComponent<CircleGraphic>();
            oval.StretchToRect = true;
            oval.color = new Color(0f, 0f, 0f, 0.55f);
            GameObject caption = new GameObject("Label", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
            caption.transform.SetParent(zone, false);
            RectTransform labelRect = (RectTransform)caption.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            TMPro.TextMeshProUGUI label = caption.GetComponent<TMPro.TextMeshProUGUI>();
            label.text = "Cancel";
            label.fontSize = 20f;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
        }
        ControlLayoutSettings.ApplyToGameCanvas(canvas);
        foreach (Button button in new[] { abilityButton1, abilityButton2, abilityButton3 })
        {
            if (button != null && button.TryGetComponent(out AbilityReleaseButton release))
                release.SetCancelZone(zone);
        }
    }

    void SetupButton(Button btn, int slotIndex)
    {
        if (btn == null) return;
        btn.onClick.RemoveAllListeners();

        AbilityReleaseButton releaseButton = btn.GetComponent<AbilityReleaseButton>();
        if (releaseButton != null)
            releaseButton.Configure(null);

        AbilityTouchTransferTarget transferTarget = btn.GetComponent<AbilityTouchTransferTarget>();
        if (transferTarget == null)
            transferTarget = btn.gameObject.AddComponent<AbilityTouchTransferTarget>();
        transferTarget.Configure(null);

        var id = slots[slotIndex];
        if (id == null)
        {
            btn.interactable = false;
            return;
        }

        if (ColiseumMap.Selected && btn.targetGraphic is Image plate)
        {
            plate.sprite = ColiseumButtonSprite;
            plate.color = AbilityCooldownButton.ColiseumButtonColor;
        }
        if (id.Value == AbilityId.Base)
        {
            AbilityCooldownButton singleCooldown = btn.GetComponent<AbilityCooldownButton>();
            if (singleCooldown != null)
                singleCooldown.enabled = false;
            SetCooldownChildActive(btn.transform, "CooldownFill", false);
            SetCooldownChildActive(btn.transform, "ReadinessGlow", false);

            DualChargeCooldownButton dualCooldown = btn.GetComponent<DualChargeCooldownButton>();
            if (dualCooldown == null)
                dualCooldown = btn.gameObject.AddComponent<DualChargeCooldownButton>();
            dualCooldown.enabled = true;
            dualCooldown.Initialize(btn);
            SetCooldownChildActive(btn.transform, "ChargeDivider", true);
            SetCooldownChildActive(btn.transform, "LeftCooldownShade", true);
            SetCooldownChildActive(btn.transform, "RightCooldownShade", true);
            SetCooldownChildActive(btn.transform, "LeftRechargeFill", true);
            SetCooldownChildActive(btn.transform, "RightRechargeFill", true);
            dualCooldown.ShowReadyState(DualChargeCooldownButton.LeftCharge);
            dualCooldown.ShowReadyState(DualChargeCooldownButton.RightCharge);
            dualCooldownVisuals[slotIndex] = dualCooldown;
            cooldownVisuals[slotIndex] = null;
        }
        else
        {
            DualChargeCooldownButton dualCooldown = btn.GetComponent<DualChargeCooldownButton>();
            if (dualCooldown != null)
                dualCooldown.enabled = false;
            SetCooldownChildActive(btn.transform, "ChargeDivider", false);
            SetCooldownChildActive(btn.transform, "LeftCooldownShade", false);
            SetCooldownChildActive(btn.transform, "RightCooldownShade", false);
            SetCooldownChildActive(btn.transform, "LeftRechargeFill", false);
            SetCooldownChildActive(btn.transform, "RightRechargeFill", false);

            AbilityCooldownButton cooldownVisual = btn.GetComponent<AbilityCooldownButton>();
            if (cooldownVisual == null)
                cooldownVisual = btn.gameObject.AddComponent<AbilityCooldownButton>();
            cooldownVisual.enabled = true;
            cooldownVisual.Initialize(btn);
            cooldownVisual.SetReadinessHighlight(false);
            cooldownVisuals[slotIndex] = cooldownVisual;
            dualCooldownVisuals[slotIndex] = null;
        }

        btn.interactable = true;
        System.Action pressAction =
            id.Value == AbilityId.Hollow ? () => BeginHollowHold(slotIndex) :
            id.Value == AbilityId.Grapple ? () => BeginGrappleHold(slotIndex) :
            id.Value == AbilityId.Bullseye ? () => BeginBullseyeHold(slotIndex) :
            id.Value == AbilityId.Charge ? () => BeginChargeHold(slotIndex) : null;
        if (id.Value == AbilityId.Slice)
            pressAction = () => BeginSliceHold(slotIndex);
        System.Action cancelAction =
            id.Value == AbilityId.Hollow ? CancelHollowHold :
            id.Value == AbilityId.Grapple ? CancelGrappleHold :
            id.Value == AbilityId.Bullseye ? CancelBullseyeHold :
            id.Value == AbilityId.Charge ? CancelChargeHold : null;
        if (id.Value == AbilityId.Slice)
            cancelAction = CancelSliceHold;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id.Value))
        {
            pressAction = () => cosmicPressTime[slotIndex] = Time.time;
            cancelAction = () => cosmicPressTime[slotIndex] = float.PositiveInfinity;
        }
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id.Value == AbilityId.AttractThrow)
        {
            pressAction = () => PressGravityWell(slotIndex);
            cancelAction = () => wellRecastHeld = false;
        }
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id == AbilityId.Echo)
        {
            System.Action activate = () =>
            {
                ExplainSlotAttempt(slotIndex, AbilityId.Echo);
                RequestCosmicCast(AbilityId.Echo, slotIndex, transform.forward, false);
            };
            if (!releaseButton) releaseButton = btn.gameObject.AddComponent<AbilityReleaseButton>();
            releaseButton.Configure(() => {}, activate);
            transferTarget.Configure(activate);
            return;
        }
#endif
        transferTarget.Configure(() => UseSlot(slotIndex), pressAction, cancelAction);
        if (RequiresReleaseActivation(id.Value))
        {
            if (releaseButton == null)
                releaseButton = btn.gameObject.AddComponent<AbilityReleaseButton>();

            // The player can hold this touch while using a second touch to
            // look around. Aim is sampled only when this touch is released.
            releaseButton.Configure(
                () => UseSlot(slotIndex),
                pressAction,
                cancelAction);
        }
        else
        {
            btn.onClick.AddListener(() => UseSlot(slotIndex));
        }
    }

    private static void SetCooldownChildActive(Transform button, string childName, bool active)
    {
        Transform child = button != null ? button.Find(childName) : null;
        if (child != null)
            child.gameObject.SetActive(active);
    }

    private static bool RequiresReleaseActivation(AbilityId id)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id)) return true;
#endif

        return id == AbilityId.BlackThrow ||
               id == AbilityId.AttractThrow ||
               id == AbilityId.RepelThrow ||
               id == AbilityId.Dash ||
               id == AbilityId.Slide ||
               id == AbilityId.Grapple ||
               id == AbilityId.Hollow ||
               id == AbilityId.Void ||
               id == AbilityId.Bullseye ||
               id == AbilityId.Charge ||
               id == AbilityId.Slice ||
               id == AbilityId.Spider ||
               id == AbilityId.Base ||
               id == AbilityId.Teleport;
    }

private void BeginHollowHold(int slotIndex)
{
    if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Hollow ||
        Time.time < slotCooldownEnds[slotIndex])
        return;

    hollowHeldSlot = slotIndex;
    UpdateHollowArms();
}

private void CancelHollowHold()
{
    hollowHeldSlot = -1;
    if (localHollowChargeRoutine == null)
        GetLocalCameraController()?.SetHollowArmsActive(false, transform.position);
}

private void BeginGrappleHold(int slotIndex)
{
    if (!ValidCombatSlot(slotIndex, AbilityId.Grapple) ||
        Time.time < slotCooldownEnds[slotIndex])
        return;

    grappleHeldSlot = slotIndex;
}

private void CancelGrappleHold()
{
    grappleHeldSlot = -1;
    SetGrappleTargetReticleVisible(false);
}

private void BeginBullseyeHold(int slotIndex)
{
    if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Bullseye)
        return;
    bullseyeHeldSlot = slotIndex;
    GetLocalCameraController()?.SetBullseyeKnifeActive(true, bullseyeKnifePrefab);
    SetBullseyeTargetVisible(true);
}

private void CancelBullseyeHold()
{
    bullseyeHeldSlot = -1;
    GetLocalCameraController()?.SetBullseyeKnifeActive(false, bullseyeKnifePrefab);
    SetBullseyeTargetVisible(false);
}

private void BeginChargeHold(int slotIndex)
{
    if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] != AbilityId.Charge ||
        Time.time < slotCooldownEnds[slotIndex])
        return;
    if (localChargeReleaseRoutine != null)
    {
        StopCoroutine(localChargeReleaseRoutine);
        localChargeReleaseRoutine = null;
    }
    chargeHeldSlot = slotIndex;
    GetLocalCameraController()?.SetChargeSwordActive(
        true, chargeSwordPrefab, chargeLightningAuraPrefab);
}

private void BeginSliceHold(int slotIndex)
{
    if (!ValidCombatSlot(slotIndex, AbilityId.Slice) ||
        Time.time < slotCooldownEnds[slotIndex])
        return;
    GetLocalCameraController()?.SetSliceSwordActive(true, sliceSwordPrefab, SubmitSliceAirFracture);
    RequestSetSliceHold(true);
}

private void CancelSliceHold()
{
    GetLocalCameraController()?.SetSliceSwordActive(false, sliceSwordPrefab);
    RequestSetSliceHold(false);
}

private void CancelChargeHold()
{
    chargeHeldSlot = -1;
    if (localChargeReleaseRoutine != null)
    {
        StopCoroutine(localChargeReleaseRoutine);
        localChargeReleaseRoutine = null;
    }
    GetLocalCameraController()?.SetChargeSwordActive(
        false, chargeSwordPrefab, chargeLightningAuraPrefab);
}

private IEnumerator HideChargeStaffAfterBallCharge()
{
    yield return new WaitForSeconds(ChargeAbility.ChargeSeconds);
    GetLocalCameraController()?.SetChargeSwordActive(
        false, chargeSwordPrefab, chargeLightningAuraPrefab);
    localChargeReleaseRoutine = null;
}

internal bool VoidShotActive => BoundaryMatchController.GameplayPaused ||
    (localCameraController && localCameraController.VoidShotActive);

internal void CancelHeldInputForVoidShot()
{
    if (hollowHeldSlot >= 0) CancelHollowHold();
    if (grappleHeldSlot >= 0) CancelGrappleHold();
    if (bullseyeHeldSlot >= 0) CancelBullseyeHold();
    if (chargeHeldSlot >= 0) CancelChargeHold();
    for (int slot = 0; slot < slots.Length; slot++)
    {
        Button button = GetAbilityButton(slot);
        if (!button) continue;
        button.GetComponent<AbilityReleaseButton>()?.OnCancel(null);
        button.GetComponent<AbilityTouchTransferTarget>()?.CancelTransferredTouch();
        if (slots[slot] == AbilityId.Slice) CancelSliceHold();
    }
    coliseumControls?.CancelHeldInput();
}

private void ExplainSlotAttempt(int slotIndex, AbilityId id)
{
    if (!isOwner || !ColiseumMap.Selected) return;
    var button = GetAbilityButton(slotIndex);
    var control = button ? (RectTransform)button.transform : null;
    if (ExplainCastLock(control)) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    // Re-casts deliberately work during the cooldown of the first placement.
    if ((id == AbilityId.AttractThrow && cosmicFields.ContainsKey(GravityWellSlot)) ||
        (id == AbilityId.Magnetar && cosmicFields.ContainsKey(FieldSlot(id)))) return;
#endif
    if (Time.time < slotCooldownEnds[slotIndex] || (cooldownVisuals[slotIndex] && cooldownVisuals[slotIndex].IsCoolingDown))
        BoundaryHUD.ActionHint(this, "Cooling down", control);
    else if (id == AbilityId.Void && !CityDomainReady)
        BoundaryHUD.ActionHint(this, "Build more domain charge", control);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    else if (ColiseumCosmicAbility.IsField(id))
    {
        var aim = localCameraController ? localCameraController.transform.forward : transform.forward;
        var eye = transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        if (!RaycastPlacement(eye, aim, id == AbilityId.AccretionJet ? 550f : 100f, out _))
            BoundaryHUD.ActionHint(this, "Aim at a reachable surface", control);
    }
#endif
}

void UseSlot(int slotIndex)
{
    if (VoidShotActive || VictoryCinematic.BlocksMatchInput) return;
    if (ColiseumMap.Selected && isOwner && cityState && BoundaryMatchController.Instance &&
        BoundaryMatchController.Instance.CarryingStar(cityState))
    {
        var button = GetAbilityButton(slotIndex);
        BoundaryHUD.ActionHint(this, "Throw the star first", button ? (RectTransform)button.transform : null);
        return;
    }
    PlayerMovement movement = GetComponent<PlayerMovement>();
    if (movement.IsPracticeAutopilot) return;
    var id = slots[slotIndex];
    if (id == null)
    {
        Debug.LogError($"[PlayerAbilities] Slot {slotIndex} is null!");
        return;
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (id != AbilityId.Echo) ExplainSlotAttempt(slotIndex, id.Value);
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id.Value))
    {
        var castAim = localCameraController != null ? localCameraController.transform.forward : transform.forward;
        RequestCosmicCast(id.Value, slotIndex, castAim, Time.time - cosmicPressTime[slotIndex] >= 0.32f);
        return;
    }
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (ColiseumMap.Selected && id == AbilityId.AttractThrow)
    {
        ReleaseGravityWell(slotIndex);
        return;
    }
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (id == AbilityId.Echo) return;
#endif
    if (id != AbilityId.Base && Time.time < slotCooldownEnds[slotIndex])
    {
        if (id == AbilityId.Bullseye)
            CancelBullseyeHold();
        return;
    }

    // Slide support is owner-local. Validate it before starting the UI cooldown
    // or relaying presentation to observers.
    if (id == AbilityId.Slide &&
        (registry == null || !registry.TryGet(AbilityId.Slide, out var slideAbility) ||
         !(slideAbility is SlideAbility slide) || !slide.CanActivate()))
        return;

    Debug.Log($"[PlayerAbilities] UseSlot {slotIndex} {AbilityRegistry.DisplayName(id.Value)}");

    float cooldownDuration = 0f;
    if (id != AbilityId.Grapple && id != AbilityId.Void && id != AbilityId.Base &&
        id != AbilityId.Spider && id != AbilityId.Teleport)
    {
        cooldownDuration = GetCooldownDuration(id.Value);
        BoundaryMatchController match = BoundaryMatchController.Instance;
        if (match != null && id != AbilityId.Hollow && id != AbilityId.Charge && id != AbilityId.Slice)
        {
            if (match.Phase == BoundaryPhase.OuterRing)
                cooldownDuration *= 0.94f;
            else if (match.Phase == BoundaryPhase.MiddleRing)
                cooldownDuration *= 0.88f;
            else if (match.Phase == BoundaryPhase.InnerRing)
                cooldownDuration *= 0.76f;
        }
        cooldownDuration = CityCooldown(cooldownDuration);
        slotCooldownEnds[slotIndex] = Time.time + cooldownDuration;
        cooldownVisuals[slotIndex]?.BeginCooldown(cooldownDuration);
    }

    Transform aim = movement != null && movement.orientation != null
        ? movement.orientation
        : transform;
    Camera ownerCamera = id == AbilityId.Teleport && localCameraController != null
        ? localCameraController.GameplayCamera : GetComponentInChildren<Camera>(true);
    ThrowPoint point = transform.root.GetComponentInChildren<ThrowPoint>(true);
    Vector3 cameraDirection = ownerCamera != null ? ownerCamera.transform.forward : aim.forward;
    bool cityOrb = BoundarySkyline.Enabled &&
        (id == AbilityId.AttractThrow || id == AbilityId.RepelThrow || id == AbilityId.BlackThrow);
    Vector3 spawnPosition = (id == AbilityId.Teleport || cityOrb) && ownerCamera != null
        ? ownerCamera.transform.position
        : point != null ? point.transform.position : transform.position + aim.forward;
    Vector3 aimDirection = cameraDirection.sqrMagnitude > 0.0001f
        ? cameraDirection.normalized
        : transform.forward;

    if (id == AbilityId.Base)
    {
        UseBaseSlot(slotIndex);
        return;
    }

    if (id == AbilityId.Dash && registry != null &&
        registry.TryGet(AbilityId.Dash, out IAbility dashNetworkAbility) &&
        dashNetworkAbility is DashAbility dashForDirection)
    {
        aimDirection = dashForDirection.GetActivationDirection();
    }
    else if (id == AbilityId.Slide && registry != null &&
             registry.TryGet(AbilityId.Slide, out IAbility slideNetworkAbility) &&
             slideNetworkAbility is SlideAbility slideForDirection &&
             slideForDirection.TryGetActivationDirection(out Vector3 slideDirection))
    {
        aimDirection = slideDirection;
    }

    if (id == AbilityId.Spider)
    {
        int strikeNumber = Mathf.Clamp(localSpiderShotsUsed[slotIndex] + 1,
            1, SpiderAbility.StrikeCount);
        if (strikeNumber >= SpiderAbility.StrikeCount)
        {
            localSpiderShotsUsed[slotIndex] = 0;
            BeginLocalSpiderCooldown(slotIndex, CityCooldown(SpiderAbility.CooldownSeconds));
        }
        else
        {
            localSpiderShotsUsed[slotIndex] = strikeNumber;
        }

        RequestSpider(aimDirection, slotIndex);
        return;
    }

    if (id == AbilityId.Grapple)
    {
        grappleHeldSlot = -1;
        SetGrappleTargetReticleVisible(false);
        if (TryCaptureGrappleRequest(out Vector3 grappleOrigin, out Vector3 requestedPoint,
                out NetworkIdentity requestedTarget))
            RequestGrapple(grappleOrigin, requestedPoint, requestedTarget, slotIndex);
        return;
    }

    if (id == AbilityId.Hollow)
    {
        hollowHeldSlot = -1;
        BeginLocalHollowChargePresentation(aimDirection);
        RequestHollow(ownerCamera != null ? ownerCamera.transform.position : transform.position,
            aimDirection, slotIndex);
        return;
    }

    if (id == AbilityId.Void)
    {
        RequestVoid(aimDirection, slotIndex);
        return;
    }

    if (id == AbilityId.Bullseye)
    {
        bullseyeHeldSlot = -1;
        SetBullseyeTargetVisible(false);
        Vector3 cameraPosition = ownerCamera != null ? ownerCamera.transform.position : spawnPosition;
        BullseyeAbility.ResolveCrosshairShot(cameraPosition, cameraDirection,
            spawnPosition, aimDirection, out Vector3 bullseyeOrigin, out Vector3 bullseyeDirection);
        GetLocalCameraController()?.ThrowBullseyeKnife(bullseyeDirection, bullseyeKnifePrefab);
        RequestBullseye(bullseyeOrigin, bullseyeDirection, slotIndex);
        return;
    }

    if (id == AbilityId.Charge)
    {
        chargeHeldSlot = -1;
        Cam chargeCamera = GetLocalCameraController();
        Vector3 chargeOrigin = chargeCamera != null
            ? chargeCamera.GetChargeBallWorldPosition(spawnPosition)
            : spawnPosition;
        if (BoundarySkyline.Enabled && ownerCamera != null)
            chargeOrigin = ownerCamera.transform.position + aimDirection * 0.6f;
        if (localChargeReleaseRoutine != null)
            StopCoroutine(localChargeReleaseRoutine);
        localChargeReleaseRoutine = StartCoroutine(HideChargeStaffAfterBallCharge());
        RequestCharge(chargeOrigin, aimDirection, slotIndex);
        return;
    }

    if (id == AbilityId.Slice)
    {
        if (!BoundarySkyline.Enabled) RequestSetSliceHold(false);
        GetLocalCameraController()?.SwingSliceSword(aimDirection, sliceSwordPrefab);
        RequestSlice(aimDirection, slotIndex);
        return;
    }

    RequestActivateAbility(id.Value, spawnPosition, aimDirection);

    if (id == AbilityId.BlackThrow || id == AbilityId.AttractThrow || id == AbilityId.RepelThrow)
    {
        GetLocalCameraController()?.ShowThrowArm(aimDirection);
    }
}

private void Update()
{
    if (bladeReadyAt > 0 && Time.time >= bladeReadyAt)
    {
        bladeReadyAt = 0;
        if (isOwner && !IsLocalCpu && !CityCastLocked && !VoidShotActive) SfxManager.Cue(Fx.BladeReady,.37f);
    }
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (isOwner && echoWarnAt > 0 && FieldTime >= echoWarnAt)
    {
        if (FieldTime < echoDisplayUntil && echoShadow) SfxManager.Cue(Fx.Expire, .31f);
        echoWarnAt = 0;
    }
#endif
    if (BoundaryMatchController.GameplayPaused) return;
    if (characterModel) UpdateCharacterModel();
    if (!isOwner || registry == null || VictoryCinematic.BlocksMatchInput)
        return;

    if (!VoidShotActive && !GetComponent<PlayerMovement>().IsPracticeAutopilot)
    {
        if (coliseumControls != null) coliseumControls.ReadKeyboard();
        HandleKeyboardAbilityInput(0, KeyCode.E);
        HandleKeyboardAbilityInput(1, KeyCode.R);
        HandleKeyboardAbilityInput(2, KeyCode.C);
    }

    bool movementAbilityActive =
        (registry.TryGet(AbilityId.Slide, out var slide) && slide is SlideAbility slideAbility && slideAbility.IsActive) ||
        (registry.TryGet(AbilityId.Dash, out var dash) && dash is DashAbility dashAbility && dashAbility.IsActive);

    localCameraController?.SetMovementArmActive(movementAbilityActive);
    UpdateHollowArms();
    UpdateGrappleButtonAvailability();
    UpdateVoidButtonAvailability();
    UpdateBullseyeTarget();
    UpdateBaseButtonAvailability();
}

private void HandleKeyboardAbilityInput(int slotIndex, KeyCode key)
{
    if (slotIndex < 0 || slotIndex >= slots.Length || !slots[slotIndex].HasValue)
        return;

    if (Input.GetKeyDown(key))
    {
        var button = GetAbilityButton(slotIndex);
        if (ExplainCastLock(button ? (RectTransform)button.transform : null)) return;
        AbilityId id = slots[slotIndex].Value;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id == AbilityId.Echo)
        {
            ExplainSlotAttempt(slotIndex, id);
            RequestCosmicCast(id, slotIndex, transform.forward, false);
            return;
        }
        if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id))
            cosmicPressTime[slotIndex] = Time.time;
        else
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id == AbilityId.AttractThrow)
            PressGravityWell(slotIndex);
        else
#endif
        if (id == AbilityId.Hollow) BeginHollowHold(slotIndex);
        else if (id == AbilityId.Grapple) BeginGrappleHold(slotIndex);
        else if (id == AbilityId.Bullseye) BeginBullseyeHold(slotIndex);
        else if (id == AbilityId.Charge) BeginChargeHold(slotIndex);
        else if (id == AbilityId.Slice) BeginSliceHold(slotIndex);
    }

    if (Input.GetKeyUp(key))
        UseSlot(slotIndex);
}

private void UseBaseSlot(int slotIndex)
{
    int charge = BaseAbility.FindReadyCharge(Time.time, localBaseChargeCooldownEnds);
    if (charge < 0)
        return;

    localBaseChargeCooldownEnds[charge] = Time.time + CityCooldown(BaseAbility.CooldownSeconds);
    dualCooldownVisuals[slotIndex]?.BeginCooldown(charge, CityCooldown(BaseAbility.CooldownSeconds));
    Button button = GetAbilityButton(slotIndex);
    if (button != null)
        button.interactable = BaseAbility.FindReadyCharge(
            Time.time, localBaseChargeCooldownEnds) >= 0;
    RequestBase(transform.position, slotIndex, charge);
}

private void UpdateBaseButtonAvailability()
{
    bool hasReadyCharge = BaseAbility.FindReadyCharge(
        Time.time, localBaseChargeCooldownEnds) >= 0;
    for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
    {
        if (slots[slotIndex] != AbilityId.Base)
            continue;
        Button button = GetAbilityButton(slotIndex);
        if (button != null)
            button.interactable = hasReadyCharge;
    }
}

private void UpdateBullseyeTarget()
{
    if (bullseyeHeldSlot < 0)
        return;
    SetBullseyeTargetVisible(true);
}

private void SetBullseyeTargetVisible(bool visible)
{
    if (!visible)
    {
        if (bullseyeTargetReticle != null)
            Destroy(bullseyeTargetReticle);
        bullseyeTargetReticle = null;
        return;
    }
    if (bullseyeTargetReticle != null)
        return;
    BoundaryPlayerState self = GetComponent<BoundaryPlayerState>();
    if (self == null || !BoundaryPlayerState.TryGetOpponent(self, out BoundaryPlayerState opponent) ||
        opponent == null)
        return;
    Camera ownerCamera = GetComponentInChildren<Camera>(true);
    bullseyeTargetReticle = new GameObject("Bullseye Target");
    bullseyeTargetReticle.transform.SetParent(opponent.transform, false);
    bullseyeTargetReticle.transform.position = BullseyeAbility.TargetCenter(opponent.transform.position);
    bullseyeTargetReticle.AddComponent<BullseyeTargetPresentation>().Initialize(ownerCamera);
}

private void UpdateVoidButtonAvailability()
{
    if (BoundarySkyline.Enabled)
    {
        UpdateCityDomainGauge();
        return;
    }
    BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
    bool practiceMode = GameManager.I != null && GameManager.I.IsPlayground;
    BoundaryPlayerState opponent = null;
    bool hasOpponent = caster != null &&
        BoundaryPlayerState.TryGetOpponent(caster, out opponent);
    float opponentHealth = hasOpponent && opponent != null ? opponent.CurrentHealth : 0f;
    bool eligible = caster != null && VoidAbility.CanActivateForMode(
        practiceMode, hasOpponent, caster.CurrentHealth, opponentHealth);
    bool hasHealthAdvantage = caster != null && hasOpponent &&
        VoidAbility.CanActivate(caster.CurrentHealth, opponentHealth);
    for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
    {
        if (slots[slotIndex] != AbilityId.Void)
            continue;
        Button button = GetAbilityButton(slotIndex);
        bool cooldownReady = Time.time >= slotCooldownEnds[slotIndex];
        if (button != null)
            button.interactable = cooldownReady && eligible;
        cooldownVisuals[slotIndex]?.SetReadinessHighlight(
            VoidAbility.ShouldHighlightReadiness(cooldownReady, hasHealthAdvantage));
    }
}

private void UpdateHollowArms()
{
    if (hollowHeldSlot < 0 || hollowHeldSlot >= slots.Length ||
        slots[hollowHeldSlot] != AbilityId.Hollow)
        return;

    Camera ownerCamera = GetComponentInChildren<Camera>(true);
    Vector3 direction = ownerCamera != null ? ownerCamera.transform.forward : transform.forward;
    Vector3 target = HollowAbility.GetChargePresentationPosition(transform.position, direction);
    GetLocalCameraController()?.SetHollowArmsActive(true, target);
}

private void BeginLocalHollowChargePresentation(Vector3 direction)
{
    if (localHollowChargeRoutine != null)
        StopCoroutine(localHollowChargeRoutine);
    localHollowChargeRoutine = StartCoroutine(ShowLocalHollowArmsDuringCharge(direction));
}

private IEnumerator ShowLocalHollowArmsDuringCharge(Vector3 direction)
{
    if (direction.sqrMagnitude < 0.0001f)
        direction = transform.forward;
    direction.Normalize();

    float endsAt = Time.time + HollowAbility.ChargeDuration;
    while (Time.time < endsAt)
    {
        Camera ownerCamera = GetComponentInChildren<Camera>(true);
        direction = ownerCamera != null
            ? HollowAbility.ResolveAimDirection(ownerCamera.transform.forward, direction)
            : direction;
        Vector3 target = HollowAbility.GetChargePresentationPosition(transform.position, direction);
        GetLocalCameraController()?.SetHollowArmsActive(true, target);
        yield return null;
    }

    Camera finalCamera = GetComponentInChildren<Camera>(true);
    Vector3 finalDirection = finalCamera != null
        ? HollowAbility.ResolveAimDirection(finalCamera.transform.forward, direction)
        : direction;
    hollowAbility?.SetPresentationDirection(finalDirection);
    RequestHollowChargeAim(finalDirection);
    GetLocalCameraController()?.SetHollowArmsActive(false, transform.position);
    localHollowChargeRoutine = null;
}

public static float GetPhaseAdjustedCooldown(float baseCooldown)
{
    if (ColiseumMap.Selected) return baseCooldown;
    BoundaryMatchController match = BoundaryMatchController.Instance;
    if (match == null)
        return baseCooldown;
    if (match.Phase == BoundaryPhase.OuterRing)
        return baseCooldown * 0.94f;
    if (match.Phase == BoundaryPhase.MiddleRing)
        return baseCooldown * 0.88f;
    if (match.Phase == BoundaryPhase.InnerRing)
        return baseCooldown * 0.76f;
    return baseCooldown;
}

internal bool HighlightGrappleStar { get; private set; }

private void UpdateGrappleButtonAvailability()
{
    HighlightGrappleStar = false;
    bool grappleEquipped = false;
    for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
    {
        if (slots[slotIndex] == AbilityId.Grapple)
        {
            grappleEquipped = true;
            break;
        }
    }

    if (!grappleEquipped)
    {
        grappleHeldSlot = -1;
        if (coliseumControls != null && coliseumControls.AimingGrapple)
        {
            bool hasTarget = TryCaptureGrappleRequest(out _, out _, out _, out bool star);
            SetGrappleTargetReticleVisible(hasTarget);
            HighlightGrappleStar = hasTarget && star;
        }
        else SetGrappleTargetReticleVisible(false);
        return;
    }

    bool hasValidTarget = TryCaptureGrappleRequest(out _, out _, out _, out bool aimingAtStar);
    bool grappleHeld = grappleHeldSlot >= 0 && grappleHeldSlot < slots.Length &&
        slots[grappleHeldSlot] == AbilityId.Grapple;
    SetGrappleTargetReticleVisible(grappleHeld && hasValidTarget);
    HighlightGrappleStar = grappleHeld && hasValidTarget && aimingAtStar;

    for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
    {
        if (slots[slotIndex] != AbilityId.Grapple)
            continue;

        Button button = GetAbilityButton(slotIndex);
        if (button != null)
            button.interactable = Time.time >= slotCooldownEnds[slotIndex] && hasValidTarget;
    }
}

private void SetGrappleTargetReticleVisible(bool visible)
{
    if (visible && grappleTargetReticle == null)
        grappleTargetReticle = CreateGrappleTargetReticle();

    if (grappleTargetReticle != null && grappleTargetReticle.activeSelf != visible)
        grappleTargetReticle.SetActive(visible);
}

private static GameObject CreateGrappleTargetReticle()
{
    GameObject crosshair = GameObject.Find("Aim Crosshair");
    if (crosshair == null)
        return null;

    GameObject reticle = new GameObject("Grapple Target Reticle", typeof(RectTransform), typeof(Image));
    reticle.layer = crosshair.layer;
    reticle.transform.SetParent(crosshair.transform, false);
    RectTransform rect = reticle.GetComponent<RectTransform>();
    rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
    rect.sizeDelta = new Vector2(56f, 56f);
    Image image = reticle.GetComponent<Image>();
    image.sprite = CreateGrappleReticleSprite();
    image.color = Color.white;
    image.raycastTarget = false;
    reticle.transform.SetAsFirstSibling();
    return reticle;
}

private static Sprite CreateGrappleReticleSprite()
{
    const int size = 64;
    const float outerRadius = 29f;
    const float innerRadius = 25f;
    Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
    texture.filterMode = FilterMode.Bilinear;
    texture.wrapMode = TextureWrapMode.Clamp;
    Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
    for (int y = 0; y < size; y++)
    {
        for (int x = 0; x < size; x++)
        {
            float distance = Vector2.Distance(new Vector2(x, y), center);
            float alpha = distance >= innerRadius && distance <= outerRadius ? 1f : 0f;
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
        }
    }
    texture.Apply(false, true);
    return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
}

private Button GetAbilityButton(int slotIndex)
{
    switch (slotIndex)
    {
        case 0: return abilityButton1;
        case 1: return abilityButton2;
        case 2: return abilityButton3;
        default: return null;
    }
}

private bool GrappleRay(Vector3 origin, Vector3 direction, float distance, out RaycastHit hit)
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (ColiseumMap.Selected) return RaycastPlacement(origin, direction, distance, out hit);
#endif
    return Physics.Raycast(origin, direction, out hit, distance, ~0, QueryTriggerInteraction.Ignore);
}

private bool TryCaptureGrappleRequest(out Vector3 aimOrigin, out Vector3 requestedPoint,
    out NetworkIdentity requestedTarget) =>
    TryCaptureGrappleRequest(out aimOrigin, out requestedPoint, out requestedTarget, out _);

private bool TryCaptureGrappleRequest(out Vector3 aimOrigin, out Vector3 requestedPoint,
    out NetworkIdentity requestedTarget, out bool star)
{
    aimOrigin = Vector3.zero;
    requestedPoint = Vector3.zero;
    requestedTarget = null;
    star = false;

    Cam ownerView = GetLocalCameraController();
    Camera ownerCamera = ownerView != null ? ownerView.GameplayCamera : GetComponentInChildren<Camera>();
    if (ownerCamera == null || !ownerCamera.isActiveAndEnabled)
        return false;

    aimOrigin = ownerCamera.transform.position;
    var director = BoundaryMatchController.Instance;
    if (director && director.StarGrappleTarget(aimOrigin,ownerCamera.transform.forward,GrappleAbility.MaximumRange,out requestedPoint))
    {
        star = director.Stars.carrier == 0 && requestedPoint == director.Stars.ball;
        return true;
    }
    if (!GrappleRay(aimOrigin, ownerCamera.transform.forward, GrappleAbility.MaximumRange, out RaycastHit hit) ||
        !TryResolveGrappleTarget(hit, out bool movable, out _, out NetworkIdentity targetIdentity))
        return false;

    requestedTarget = movable ? targetIdentity : null;
    requestedPoint = movable && targetIdentity != null
        ? targetIdentity.transform.InverseTransformPoint(hit.point)
        : hit.point;
    return true;
}

private static bool IsFiniteVector(Vector3 value)
{
    return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
           !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
           !float.IsNaN(value.z) && !float.IsInfinity(value.z);
}

private static bool CanReceiveServerAbilityDamage(BoundaryPlayerState player)
{
    return player != null && player.CurrentHealth > 0f && !player.IsServerInvulnerable;
}

private bool TryResolveGrappleTarget(RaycastHit hit, out bool movable,
    out Rigidbody targetBody, out NetworkIdentity targetIdentity)
{
    movable = false;
    targetBody = null;
    targetIdentity = null;

    Collider hitCollider = hit.collider;
    if (hitCollider == null || hitCollider.isTrigger ||
        hitCollider.transform.root == transform.root ||
        hitCollider.GetComponentInParent<PlayerMovement>() != null)
        return false;

    // The flagship suspension tether has a convex damage hull across the empty space
    // between its strands. That volume cannot be a traversal anchor.
    if (ColiseumMap.Selected && (hitCollider == CityFractureWorld.InScene(gameObject.scene)?.Flagship?.SuspensionHull ||
        !GrappleAbility.IsColiseumAnchor(hit.point)))
        return false;

    BoundaryHazard hazard = hitCollider.GetComponentInParent<BoundaryHazard>();
    NetworkProjectilePhysics projectile = hitCollider.GetComponentInParent<NetworkProjectilePhysics>();
    movable = (hazard != null && hazard.IsArenaMass &&
               (hazard.Kind == BoundaryHazardKind.Cube || hazard.Kind == BoundaryHazardKind.ArenaBlackHole)) ||
              (projectile != null && projectile.GetComponentInChildren<BlackHoleKill>() != null);

    if ((hazard != null || projectile != null) && !movable)
        return false;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    if (ColiseumMap.Selected && hit.rigidbody != null)
    {
        var city = CityFractureWorld.InScene(gameObject.scene);
        if (city != null && city.TrySupport(hitCollider,out int index,out _) && index < 6 + CityFractureRules.ChunkCap)
        {
            return !hitCollider.isTrigger;
        }
        var bus = ColiseumHoverBus.Active;
        if (bus != null)
            for (int i=0;i<ColiseumHoverBus.CarCount;i++)
                if (hitCollider.transform.IsChildOf(bus.Car(i))) return true;
        var identity=hitCollider.GetComponentInParent<NetworkIdentity>();
        if (identity!=null && identity.isSpawned && !hit.rigidbody.isKinematic && hit.rigidbody.mass>0)
        { movable=true; targetBody=hit.rigidbody; targetIdentity=identity; return true; }
    }
#endif
    targetBody = movable ? hit.rigidbody : null;
    if ((movable && targetBody == null) || (!movable && hit.rigidbody != null))
        return false;

    targetIdentity = hitCollider.GetComponentInParent<NetworkIdentity>();
    return !movable || targetIdentity != null;
}

private float GetCooldownDuration(AbilityId id)
{
    if (registry != null && registry.TryGet(id, out var ability))
        return Mathf.Max(0f, ability.CooldownDuration);

    Debug.LogWarning($"[PlayerAbilities] No cooldown source found for {AbilityRegistry.DisplayName(id)}.");
    return 0f;
}
    // =========================================================
// Networked Throw
// =========================================================
public void RequestThrow(Vector3 spawnPos, Vector3 dir, float force, float upForce, GameObject prefab)
{
    // Find the prefab index so we can send it over the network
    // We use the prefab name to look it up on the server
    ServerRequestThrow(spawnPos, dir, force, upForce, prefab.name);
}

[ServerRpc]
private void ServerRequestThrow(Vector3 spawnPos, Vector3 dir,
    float force, float upForce, string prefabName)
{
    if (BoundarySkyline.Enabled) return;
    // Find the prefab from the registry or Resources folder
    GameObject prefab = Resources.Load<GameObject>(prefabName);
    if (prefab == null)
    {
        Debug.LogError($"[PlayerAbilities] Prefab '{prefabName}' not found in Resources.");
        return;
    }

    Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
    GameObject projectile = Instantiate(prefab, spawnPos, rot);

    Rigidbody rb = projectile.GetComponent<Rigidbody>();
    if (rb != null)
    {
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.AddForce(dir * force + Vector3.up * upForce, ForceMode.Impulse);
    }

    // PurrNet will auto-sync this to all clients since it has NetworkIdentity
}

// =========================================================
// Networked Teleport
// =========================================================
public void RequestTeleport(Vector3 destination)
{
    ServerRequestTeleport(destination);
}

[ServerRpc]
private void ServerRequestTeleport(Vector3 destination)
{
    if (BoundarySkyline.Enabled) return;
    // Move the rigidbody on the server — NetworkTransform syncs it to all clients
    Rigidbody rb = GetComponentInChildren<Rigidbody>();
    if (rb != null)
    {
        rb.MovePosition(destination);
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }
}

// Keep this RPC after every released PlayerAbilities RPC declaration. PurrNet
// assigns instance RPC IDs in declaration order, so appending preserves every
// existing client/server RPC ID while older clients safely ignore this new ID.
[TargetRpc]
private void ReconstructAbilityPresentation(PlayerID target, AbilityId abilityId,
    int sequenceId, int stage, Vector3 position, Vector3 direction,
    NetworkIdentity networkTarget, bool flag, float elapsed)
{
    switch (abilityId)
    {
        case AbilityId.Grapple:
            EnsureGrappleAbility();
            grappleAbility.BeginPresentation(position,
                flag && networkTarget != null ? networkTarget.transform : null, flag, elapsed);
            break;
        case AbilityId.Hollow:
            EnsureHollowAbility();
            hollowAbility.BeginPresentation(direction, true, elapsed, localCaster: isOwner);
            break;
        case AbilityId.Void:
            EnsureVoidAbility();
            BoundaryPlayerState caster = GetComponent<BoundaryPlayerState>();
            bool hasOpponent = caster != null && BoundaryPlayerState.TryGetOpponent(caster, out _);
            voidAbility.BeginPresentation(position, sequenceId,
                VoidAbility.ShouldShowEnemyHighlight(isOwner && caster != null && !caster.IsCpu, hasOpponent), elapsed);
            break;
        case AbilityId.Bullseye:
            BeginBullseyePresentation(sequenceId, position, direction);
            break;
        case AbilityId.Charge:
            EnsureChargeAbility();
            if (stage == 0)
            {
                chargePresentation.Begin(sequenceId, position, direction, elapsed);
                if (BoundarySkyline.Enabled && direction.sqrMagnitude > 1.01f)
                    chargePresentation.Redirect(sequenceId, position, direction);
            }
            else
            {
                chargePresentation.Begin(sequenceId, position, direction, ChargeAbility.ChargeSeconds);
                chargePresentation.FirstTick(sequenceId, position, elapsed);
            }
            break;
        case AbilityId.Slice:
            if (stage == 0)
            {
                EnsureSliceAbility();
                slicePresentation.Play(position, direction, flag);
            }
            else
            {
                SliceAirFracture.Create(position, direction, sliceEnergyTexture, sequenceId, elapsed);
            }
            break;
        case AbilityId.Base:
            SpawnLocalBasePlatform(sequenceId, position,
                Mathf.Max(0f, BaseAbility.PlatformLifetime - elapsed), false);
            break;
    }
}

// Appended after the released RPCs so older clients retain their existing IDs.
[ServerRpc]
private void RequestHollowChargeAim(Vector3 submittedDirection)
{
    if (serverHollowRoutine == null || !IsFiniteVector(submittedDirection) ||
        submittedDirection.sqrMagnitude < 0.0001f)
        return;

    float chargeEndsAt = serverHollowStartedAt + HollowAbility.ChargeDuration;
    if (Time.time < chargeEndsAt - 0.1f ||
        Time.time > chargeEndsAt + HollowAbility.AimLockGraceSeconds)
        return;

    serverHollowDirection = submittedDirection.normalized;
    ObserversRetargetHollow(serverHollowDirection);
}

[ObserversRpc]
private void ObserversRetargetHollow(Vector3 direction)
{
    EnsureHollowAbility();
    hollowAbility.SetPresentationDirection(direction);
}

// Base RPCs are appended after every previously released PlayerAbilities RPC.
// PurrNet assigns instance RPC IDs in declaration order, so existing IDs stay stable.
[ServerRpc]
private void RequestBase(Vector3 submittedPlayerPosition, int slotIndex, int charge)
{
    ServerBase(submittedPlayerPosition, slotIndex, charge);
}

private void ServerBase(Vector3 submittedPlayerPosition, int slotIndex, int charge)
{
    EnsureBaseAbility();
    bool valid = !CityCastLocked && slotIndex >= 0 && slotIndex < slots.Length &&
        slots[slotIndex] == AbilityId.Base &&
        charge >= 0 && charge < BaseAbility.ChargeCount &&
        IsFiniteVector(submittedPlayerPosition) &&
        Vector3.Distance(submittedPlayerPosition, transform.position) <= MaximumSubmittedAbilityOriginOffset &&
        Time.time >= serverBaseChargeCooldownEnds[charge];
    Collider playerCollider = GetComponent<Collider>();
    if (!valid || playerCollider == null)
    {
        RejectBaseRequest(slotIndex, charge);
        return;
    }

    serverBaseChargeCooldownEnds[charge] = Time.time + CityCooldown(BaseAbility.CooldownSeconds);
    Vector3 platformCenter = BaseAbility.PlatformCenterForPlayer(
        BoundarySkyline.Enabled ? transform.position : submittedPlayerPosition,
        transform.position, playerCollider.bounds);
    int platformId = ++nextBasePlatformId;
    serverBasePlatforms[platformId] = new ServerBasePlatformState
    {
        position = platformCenter,
        startedAt = Time.time,
        expiresAt = Time.time + BaseAbility.PlatformLifetime
    };

    if (BoundarySkyline.Enabled)
    {
        Vector3 facing = TryGetComponent<PlayerMovement>(out var movement) ? movement.CityFacing : transform.forward;
        GetComponent<BoundaryPlayerState>()?.ServerPushOwner(CityCombatKit.SpringVelocity(facing));
    }
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Slam,platformCenter,Vector3.up,6f,44f);
#endif
    ObserversBeginBase(platformId, platformCenter, BaseAbility.PlatformLifetime, true);
    if (owner != null)
        ResolveBaseCooldown(owner.Value, slotIndex, charge, true, CityCooldown(BaseAbility.CooldownSeconds));
    StartCoroutine(ExpireServerBasePlatform(platformId));
}

private void RejectBaseRequest(int slotIndex, int charge)
{
    if (owner != null)
    {
        float remaining = charge >= 0 && charge < BaseAbility.ChargeCount
            ? Mathf.Max(0f, serverBaseChargeCooldownEnds[charge] - Time.time)
            : 0f;
        ResolveBaseCooldown(owner.Value, slotIndex, charge, false, remaining);
    }
}

private IEnumerator ExpireServerBasePlatform(int platformId)
{
    yield return new WaitForSeconds(BaseAbility.PlatformLifetime);
    serverBasePlatforms.Remove(platformId);
}

[TargetRpc]
private void ResolveBaseCooldown(PlayerID target, int slotIndex, int charge,
    bool accepted, float remainingCooldown)
{
    if (!isOwner || slotIndex < 0 || slotIndex >= slots.Length ||
        slots[slotIndex] != AbilityId.Base || charge < 0 || charge >= BaseAbility.ChargeCount)
        return;

    if (!accepted)
    {
        float duration = Mathf.Max(0f, remainingCooldown);
        localBaseChargeCooldownEnds[charge] = Time.time + duration;
        if (duration > 0f)
            dualCooldownVisuals[slotIndex]?.BeginCooldown(charge, duration);
        else
            dualCooldownVisuals[slotIndex]?.ShowReadyState(charge);
    }
    else if (localBaseChargeCooldownEnds[charge] <= Time.time)
    {
        // Normal owner input already started this timer at the instant of activation.
        // Only rebuild it if local state was lost before the server confirmation arrived.
        float duration = Mathf.Max(0f, remainingCooldown);
        localBaseChargeCooldownEnds[charge] = Time.time + duration;
        dualCooldownVisuals[slotIndex]?.BeginCooldown(charge, duration);
    }
    UpdateBaseButtonAvailability();
}

[ObserversRpc(runLocally: true)]
private void ObserversBeginBase(int platformId, Vector3 position, float remainingLifetime,
    bool playCastSound)
{
    SpawnLocalBasePlatform(platformId, position, remainingLifetime, playCastSound);
}

private void SpawnLocalBasePlatform(int platformId, Vector3 position, float remainingLifetime,
    bool playCastSound)
{
    if (remainingLifetime <= 0f)
        return;
    if (localBasePlatforms.TryGetValue(platformId, out GameObject existing) && existing != null)
        return;

    localBasePlatforms[platformId] = BaseAbility.SpawnPlatform(
        position, remainingLifetime, playCastSound);
    StartCoroutine(ForgetLocalBasePlatform(platformId, remainingLifetime));
    if (playCastSound && BoundarySkyline.Enabled) SfxManager.At(Fx.Spring, position, .37f, 35);
    // Only a live cast (not a late-join reconstruction) shakes the caster.
    if (playCastSound && isOwner && !IsLocalCpu)
    {
        GetLocalCameraController()?.RequestImpactShake(0.12f, 0.04f);
        StartCoroutine(ShakeOnBaseDissolve(remainingLifetime));
    }
}

private IEnumerator ShakeOnBaseDissolve(float lifetime)
{
    yield return new WaitForSeconds(Mathf.Max(0f, lifetime - BaseAbilityVisual.DissolveSeconds(lifetime)));
    GetLocalCameraController()?.RequestImpactShake(0.1f, 0.03f);
}

private IEnumerator ForgetLocalBasePlatform(int platformId, float lifetime)
{
    yield return new WaitForSeconds(lifetime);
    localBasePlatforms.Remove(platformId);
}

// Spider's RPCs are appended after the released PlayerAbilities RPCs so all
// earlier PurrNet method IDs remain stable for existing clients.
[ServerRpc]
private void RequestSpider(Vector3 submittedDirection, int slotIndex)
{
    ServerSpider(submittedDirection, slotIndex);
}

[ObserversRpc(runLocally: true)]
private void ObserversPlaySpiderStrike(int strikeNumber, Vector3 direction, float distance,
    bool hitPlayer, Vector3 hitPoint)
{
    // Keep the existing RPC payload stable; impact audio now plays when the
    // server confirms a hit through the Spider stun observer RPC.
    AbilityFeedback.NoteCast(AbilityId.Spider, isOwner, transform.position);
    if (Application.isBatchMode)
        return;

    EnsureSpiderAbility();
    spiderAbility.PlayStrike(strikeNumber, direction, distance);
    SfxManager.PlayGrappleActivation(transform.position);
}

[ObserversRpc(runLocally: true)]
private void ObserversSpiderStun(float duration, int seed)
{
    if (Application.isBatchMode) return;
    if (BoundarySkyline.Enabled && isOwner && !IsLocalCpu)
    {
        cityStunnedUntil = Mathf.Max(cityStunnedUntil, Time.time + duration);
        BoundaryHUD.ShowSpiderStunOverlay(duration);
    }
    SpiderStunVisual visual = GetComponent<SpiderStunVisual>();
    if (visual == null)
        visual = gameObject.AddComponent<SpiderStunVisual>();
    visual.Play(duration, seed);
    AbilitySfx.PlayWorldAccent(AbilityId.Spider, true, transform.position, 0.82f);
}

[TargetRpc]
private void ApplySpiderStunToOwner(PlayerID target, float duration)
{
    if (!isOwner)
        return;

    GetComponent<PlayerMovement>()?.ApplyAbilityStun(duration);
    BoundaryHUD.ShowSpiderStunOverlay(duration);
}

[TargetRpc]
private void ConfirmSpiderState(PlayerID target, int slotIndex, int shotsUsed,
    float remainingCooldown)
{
    if (!isOwner || slotIndex < 0 || slotIndex >= slots.Length ||
        slots[slotIndex] != AbilityId.Spider)
        return;

    remainingCooldown = Mathf.Max(0f, remainingCooldown);
    localSpiderShotsUsed[slotIndex] = remainingCooldown > 0f
        ? 0
        : Mathf.Clamp(shotsUsed, 0, SpiderAbility.StrikeCount - 1);
    if (remainingCooldown > 0f)
        BeginLocalSpiderCooldown(slotIndex, remainingCooldown);
    else
    {
        slotCooldownEnds[slotIndex] = 0f;
        cooldownVisuals[slotIndex]?.BeginCooldown(0f);
    }
}

private void OnDisable()
{
    AscentClient.Changed-=ApplyPendingPracticeLook;
    UnbindColiseumControls();
    serverHasAuthoritativeLoadout = false;
    ClearActiveCasts();
}

private void ClearActiveCasts()
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    ClearCosmicFields();
#endif
    ResetCityKit();
    StopAllCoroutines();
    cityWindingTeleport?.EndCityWindupMotion();
    cityWindingTeleport = null;
    ReleaseCityGrapplePull();
    serverTeleportWindup = null;
    serverGrappleRoutine = null;
    serverHollowRoutine = null;
    serverVoidRoutine = null;
    serverGrappleCooldownUntil = 0f;
    serverHollowCooldownUntil = 0f;
    serverVoidCooldownUntil = 0f;
    serverAbilityCooldownEnds.Clear();
    System.Array.Clear(slotCooldownEnds,0,slotCooldownEnds.Length);
    serverGrapplePresentationActive = false;
    serverGrappleTarget = null;
    cityKnifeFlight.Clear();
    serverBullseyePresentations.Clear();
    serverChargePresentationActive = false;
    serverSlicePresentationEndsAt = 0f;
    serverSliceFractures.Clear();
    serverBasePlatforms.Clear();
    serverSpiderShotsUsed = 0;
    serverSpiderCooldownUntil = 0f;
    System.Array.Clear(localSpiderShotsUsed, 0, localSpiderShotsUsed.Length);
    System.Array.Clear(serverBaseChargeCooldownEnds, 0, serverBaseChargeCooldownEnds.Length);
    System.Array.Clear(localBaseChargeCooldownEnds, 0, localBaseChargeCooldownEnds.Length);
    hollowHeldSlot = -1;
    grappleHeldSlot = -1;
    bullseyeHeldSlot = -1;
    chargeHeldSlot = -1;
    serverSliceHoldActive = false;

    localHollowChargeRoutine = null;
    localChargeReleaseRoutine = null;

    GetLocalCameraController()?.SetHollowArmsActive(false, transform.position);
    GetLocalCameraController()?.SetBullseyeKnifeActive(false, bullseyeKnifePrefab);
    GetLocalCameraController()?.SetChargeSwordActive(false, chargeSwordPrefab, chargeLightningAuraPrefab);
    GetLocalCameraController()?.SetSliceSwordActive(false, sliceSwordPrefab);
    foreach (var fill in cooldownVisuals) fill?.BeginCooldown(0f);
    coliseumControls?.ResetTimers();
    hollowAbility?.StopPresentation();
    voidAbility?.EndDomainPresentation();
    grappleAbility?.EndPresentation();
    spiderAbility?.SetEquipped(false);

    if (grappleTargetReticle != null)
        Destroy(grappleTargetReticle);
    grappleTargetReticle = null;
    if (bullseyeTargetReticle != null)
        Destroy(bullseyeTargetReticle);
    bullseyeTargetReticle = null;

    foreach (GameObject visual in bullseyeProjectileVisuals.Values)
    {
        if (visual != null)
            UnityProxy.DestroyDirectly(visual);
    }
    bullseyeProjectileVisuals.Clear();
    foreach (GameObject platform in localBasePlatforms.Values)
    {
        if (platform != null)
            Destroy(platform);
    }
    localBasePlatforms.Clear();
}
}

/// <summary>
/// Invokes the assigned action only when the pointer that pressed the button
/// is released. This keeps the button held without consuming a second touch
/// used by the look area.
/// </summary>
public sealed class AbilityCancelZone : MonoBehaviour, IPointerDownHandler
{
    public void OnPointerDown(PointerEventData eventData) { }
}

[DisallowMultipleComponent]
public sealed class AbilityReleaseButton : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, ICancelHandler, IInitializePotentialDragHandler
{
    public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;
    internal PlayerAbilities starHolder;
    private System.Action onRelease;
    private System.Action onPress;
    private System.Action onCancel;
    private int holdingPointerId = int.MinValue;
    private Graphic pressedFace;
    private Color normalTint;
    private TouchLookHandler touchLook;
    private RectTransform cancelZone;
    public void SetCancelZone(RectTransform zone) => cancelZone = zone;

    private bool TryCancelAt(PointerEventData eventData)
    {
        if (eventData.pointerId != holdingPointerId || cancelZone == null ||
            !cancelZone.gameObject.activeInHierarchy ||
            (!RectTransformUtility.RectangleContainsScreenPoint(cancelZone, eventData.position, eventData.pressEventCamera) ||
             (cancelZone.TryGetComponent(out CircleGraphic oval) &&
              !oval.IsRaycastLocationValid(eventData.position, eventData.pressEventCamera))))
            return false;
        SfxManager.Cue(Fx.Remove,.26f);
        OnCancel(eventData);
        return true;
    }

    public bool IsHolding => holdingPointerId != int.MinValue;

    public void Configure(System.Action releaseAction, System.Action pressAction = null,
        System.Action cancelAction = null)
    {
        if (holdingPointerId != int.MinValue)
            onCancel?.Invoke();
        onRelease = releaseAction;
        onPress = pressAction;
        onCancel = cancelAction;
        ReleasePress();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (starHolder)
        {
            BoundaryHUD.ActionHint(starHolder, "Throw the star first", (RectTransform)transform);
            return;
        }
        AbilityTouchTransferTarget transferTarget = GetComponent<AbilityTouchTransferTarget>();
        if (onRelease == null || holdingPointerId != int.MinValue ||
            (transferTarget != null && transferTarget.IsHolding))
            return;

        holdingPointerId = eventData.pointerId;
        if (TryGetComponent(out pressedFace) && !TryGetComponent<Button>(out _))
        {
            normalTint = pressedFace.canvasRenderer.GetColor();
            pressedFace.canvasRenderer.SetColor(new Color(.54f, .9f, 1f, .85f));
        }
        else pressedFace = null;
        onPress?.Invoke();
        if (touchLook == null)
            touchLook = FindFirstObjectByType<TouchLookHandler>();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!TryCancelAt(eventData) && eventData.pointerId == holdingPointerId)
            touchLook?.SubmitLookDelta(eventData.delta);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (TryCancelAt(eventData) || eventData.pointerId != holdingPointerId)
            return;

        ReleasePress();
        onRelease?.Invoke();
    }

    private void ReleasePress()
    {
        if (pressedFace) pressedFace.canvasRenderer.SetColor(normalTint);
        pressedFace = null;
        holdingPointerId = int.MinValue;
    }

    private void OnDisable() => OnCancel(null);

    public void OnCancel(BaseEventData eventData)
    {
        if (holdingPointerId != int.MinValue)
            onCancel?.Invoke();
        ReleasePress();
    }
}

/// <summary>
/// Direct touches only highlight the fan. Only Move and Jump may transfer
/// activation, and the existing button handlers still decide when to cast.
/// </summary>
[DisallowMultipleComponent]
public sealed class AbilityTouchTransferTarget : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private ColiseumTouchArc face;
    public void OnPointerDown(PointerEventData eventData)
    {
        if (!face) face = GetComponentInChildren<ColiseumTouchArc>(true);
        if (face) face.Press(eventData.pointerId);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (face) face.Release(eventData.pointerId);
    }

    internal PlayerAbilities starHolder;
    private System.Action onRelease;
    private System.Action onPress;
    private System.Action onCancel;
    private int holdingPointerId = int.MinValue;
    private Button button;

    public bool IsHolding => holdingPointerId != int.MinValue;

    public void Configure(System.Action releaseAction, System.Action pressAction = null,
        System.Action cancelAction = null)
    {
        CancelTransferredTouch();
        onRelease = releaseAction;
        onPress = pressAction;
        onCancel = cancelAction;
        if (button == null)
            button = GetComponent<Button>();
    }

    public bool BeginTransferredTouch(int pointerId)
    {
        if (starHolder)
        {
            BoundaryHUD.ActionHint(starHolder, "Throw the star first", (RectTransform)transform);
            return false;
        }
        AbilityReleaseButton directRelease = GetComponent<AbilityReleaseButton>();
        if (onRelease == null || holdingPointerId != int.MinValue ||
            !isActiveAndEnabled || button == null || !button.interactable ||
            (directRelease != null && directRelease.IsHolding))
            return false;

        holdingPointerId = pointerId;
        if (!face) face = GetComponentInChildren<ColiseumTouchArc>(true);
        if (face) face.Press(pointerId);
        onPress?.Invoke();
        return true;
    }

    public void ReleaseTransferredTouch(int pointerId)
    {
        if (pointerId != holdingPointerId)
            return;

        holdingPointerId = int.MinValue;
        if (face) face.Release(pointerId);
        onRelease?.Invoke();
    }

    public void CancelTransferredTouch(int pointerId = int.MinValue)
    {
        if (face) face.Release(pointerId);
        if (holdingPointerId == int.MinValue ||
            (pointerId != int.MinValue && pointerId != holdingPointerId))
            return;

        holdingPointerId = int.MinValue;
        onCancel?.Invoke();
    }

    private void OnDisable()
    {
        CancelTransferredTouch();
    }
}

/// <summary>
/// Tracks one touch that began on Move or Jump and transfers its release to the
/// ability currently under that finger.
/// </summary>
[DisallowMultipleComponent]
public sealed class AbilityTouchTransferSource : MonoBehaviour,
    IPointerDownHandler, IDragHandler, IPointerUpHandler, ICancelHandler
{
    private readonly List<RaycastResult> raycastResults = new List<RaycastResult>();
    private int pointerId = int.MinValue;
    private AbilityTouchTransferTarget currentTarget;
    private bool cancelled;
    private ColiseumTouchArc face;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (pointerId != int.MinValue)
            return;
        pointerId = eventData.pointerId;
        if (!face) face = GetComponentInChildren<ColiseumTouchArc>(true);
        if (face) face.Press(pointerId);
        cancelled = false;
        UpdateTarget(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId == pointerId)
            UpdateTarget(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != pointerId)
            return;

        UpdateTarget(eventData);
        AbilityTouchTransferTarget releasedTarget = currentTarget;
        if (face) face.Release(pointerId);
        currentTarget = null;
        pointerId = int.MinValue;
        releasedTarget?.ReleaseTransferredTouch(eventData.pointerId);
    }

    public void OnCancel(BaseEventData eventData)
    {
        CancelTransfer();
    }

    private void OnDisable()
    {
        CancelTransfer();
    }

    private void UpdateTarget(PointerEventData eventData)
    {
        AbilityTouchTransferTarget nextTarget = cancelled ? null : FindTarget(eventData);
        if (nextTarget == currentTarget)
            return;

        currentTarget?.CancelTransferredTouch(pointerId);
        currentTarget = nextTarget != null && nextTarget.BeginTransferredTouch(pointerId)
            ? nextTarget
            : null;
    }

    private AbilityTouchTransferTarget FindTarget(PointerEventData eventData)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return null;

        raycastResults.Clear();
        eventSystem.RaycastAll(eventData, raycastResults);
        for (int i = 0; i < raycastResults.Count; i++)
        {
            if (raycastResults[i].gameObject.GetComponentInParent<AbilityCancelZone>() != null)
            {
                SfxManager.Cue(Fx.Remove,.26f);
                cancelled = true;
                return null;
            }
            AbilityTouchTransferTarget target =
                raycastResults[i].gameObject.GetComponentInParent<AbilityTouchTransferTarget>();
            if (target != null)
                return target;
        }
        return null;
    }

    private void CancelTransfer()
    {
        if (face) face.Release(pointerId);
        currentTarget?.CancelTransferredTouch(pointerId);
        currentTarget = null;
        pointerId = int.MinValue;
    }
}
