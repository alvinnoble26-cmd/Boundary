using System.Collections.Generic;
using PurrNet;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerMovement))]
public sealed partial class BoundaryPlayerState : NetworkBehaviour
{
    private const float SpawnRecoveryDurationSeconds = 3f;
    private const float SpawnProtectionDurationSeconds = 2f;
    private const float HealthTickSeconds = 0.1f;
    private const float ContactGraceSeconds = 0.05f;
    private const float OutOfBoundsRadiusMultiplier = 1.2f;
    private static readonly List<BoundaryPlayerState> ActivePlayers = new List<BoundaryPlayerState>(4);
    internal static IReadOnlyList<BoundaryPlayerState> Fighters => ActivePlayers;
    private readonly SyncVar<int> seat = new(0, ownerAuth: false);
    internal int Seat => seat.value;
    internal void AssignSeat(int index)
    {
        if (isServer && index >= 0 && index < ColiseumAdmission.MatchSeats)
            seat.value = (index % 2 == 0 ? 1 : -1) * (1 + index / 2);
    }

    internal bool IsAlly(BoundaryPlayerState other) =>
        other && other != this && Seat * other.Seat > 0;

    internal bool IsOpponent(BoundaryPlayerState other) =>
        other && other != this && other.gameObject.scene == gameObject.scene &&
        other.transform.root != transform.root && (Seat == 0 ? other.Seat == 0 : Seat * other.Seat < 0);

    [Header("Event horizon")]
    [SerializeField, Min(2f)] private float horizonDistanceBelowCore = 5.5f;
    [SerializeField, Min(0.5f)] private float escapeWindowSeconds = 1.6f;
    [SerializeField, Min(1f)] private float horizonHorizontalRadius = 10f;

    [Header("Out of bounds")]
    [SerializeField, Min(0.5f)] private float outOfBoundsEscapeWindowSeconds = 2f;

    [Header("Void")]
    [SerializeField, Min(1f)] private float voidKillDepthBelowArena = 4f;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<BoundaryKnockoutState> state = new(BoundaryKnockoutState.Grounded, ownerAuth: false);
    private readonly SyncVar<double> cityBoundsStarted = new(-1d, ownerAuth: false);
#else
    private readonly SyncVar<BoundaryKnockoutState> state = new(BoundaryKnockoutState.Grounded, ownerAuth: true);
#endif
    private readonly SyncVar<float> health = new(BoundaryMath.MaximumHealth, 0.01f, ownerAuth: false);
    private readonly Dictionary<int, BlackHoleContact> serverBlackHoleContacts =
        new Dictionary<int, BlackHoleContact>();
    private readonly List<int> staleContactIds = new List<int>();
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private readonly List<(BoundaryPlayerState attacker, PlayerID recipient, float damage)> pendingFlareHits = new(2);
    private float flushFlareAt;
#endif

    private PlayerMovement movement;
    private float horizonEnteredAt = -1f;
    private float outOfBoundsEnteredAt = -1f;
    private float spawnRecoveryEndsAt;
    private bool reportedLoss;
    private bool loggedSpawnRecovery;
    private bool serverDeathSent;
    private float nextHealthTickAt;
    private float serverInvulnerableUntil;
    private float lastObservedHealth;
    private bool healthFeedbackPrimed;

    public bool IsCpu => movement != null && movement.IsCpuControlled;
    public BoundaryKnockoutState State => state.value;
    private const float ColiseumEscapeSeconds = 4f;
    public float EscapeWindowSeconds => BoundarySkyline.IsColiseum ? ColiseumEscapeSeconds : state.value == BoundaryKnockoutState.OutOfBounds
        ? outOfBoundsEscapeWindowSeconds
        : escapeWindowSeconds;
    public float EscapeProgress
    {
        get
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            if (BoundarySkyline.Enabled && (IsOutOfBounds || State == BoundaryKnockoutState.EventHorizon) &&
                cityBoundsStarted.value >= 0d && BoundaryMatchController.Instance != null)
                return Mathf.Clamp01((float)(BoundaryMatchController.Instance.NetworkTime - cityBoundsStarted.value) /
                    Mathf.Max(0.01f, EscapeWindowSeconds));
#endif
            float enteredAt = state.value == BoundaryKnockoutState.EventHorizon
                ? horizonEnteredAt
                : state.value == BoundaryKnockoutState.OutOfBounds ? outOfBoundsEnteredAt : -1f;
            return enteredAt >= 0f
                ? Mathf.Clamp01((Time.time - enteredAt) / Mathf.Max(0.01f, EscapeWindowSeconds))
                : 0f;
        }
    }

    public bool IsOutOfBounds => state.value == BoundaryKnockoutState.OutOfBounds;
    public float CurrentHealth => health.value;
    public const float ColiseumMaximumHealth = 150f;
    public float MaximumHealth => ColiseumMap.Selected ? ColiseumMaximumHealth : BoundarySkyline.Enabled ? SoulStockRules.MaxHealth : BoundaryMath.MaximumHealth;
    public float Health01 => Mathf.Clamp01(health.value / MaximumHealth);
    public int SoulBars => SoulStockRules.Bars(health.value);
    public float SoulBarHealth => SoulStockRules.CurrentBar(health.value);
    public bool IsServerInvulnerable => isServer &&
        (Respawning || Time.time < serverInvulnerableUntil || IsSpawnProtected ||
         (BoundaryMatchController.Instance != null && BoundaryMatchController.Instance.PhaseBreakFrozen));

    private bool IsSpawnProtected
    {
        get
        {
            BoundaryMatchController match = BoundaryMatchController.Instance;
            return match != null && match.Phase == BoundaryPhase.OuterRing &&
                match.PhaseElapsed < SpawnProtectionDurationSeconds;
        }
    }

    private void OnEnable()
    {
        if (!ActivePlayers.Contains(this))
            ActivePlayers.Add(this);
    }

    private void OnDisable()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        pendingFlareHits.Clear();
#endif
        ReleaseSoulHold();
        ClearRespawnPresentation();
        ActivePlayers.Remove(this);
    }

    public static bool TryGetOpponent(BoundaryPlayerState player, out BoundaryPlayerState opponent)
    {
        opponent = null;
        if (!player) return false;
        float nearest = float.PositiveInfinity;
        foreach (var candidate in ActivePlayers)
        {
            if (!player.IsOpponent(candidate)) continue;
            float distance = (candidate.transform.position - player.transform.position).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            opponent = candidate;
        }
        return opponent != null;
    }

    public static bool HasVoidHealthAdvantage(float casterHealth, float opponentHealth)
    {
        return opponentHealth < casterHealth;
    }

    internal Collider RiderCollider { get; private set; }
    private void Awake()
    {
        RiderCollider = GetComponent<Collider>();
        movement = GetComponent<PlayerMovement>();
    }

    protected override void OnSpawned()
    {
        spawnRecoveryEndsAt = Time.unscaledTime + SpawnRecoveryDurationSeconds;
        healthFeedbackPrimed = false;
        if (isOwner)
            AbilityFeedback.Reset();
        if (isServer)
        {
            health.value = MaximumHealth;
            nextHealthTickAt = Time.time + HealthTickSeconds;
            serverDeathSent = false;
            serverBlackHoleContacts.Clear();
            serverInvulnerableUntil = 0f;
        }

        if (!Application.isBatchMode && GetComponent<BoundaryWorldHealthBar>() == null)
            gameObject.AddComponent<BoundaryWorldHealthBar>().Initialize(this);
    }

    private void FixedUpdate()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (isServer && pendingFlareHits.Count > 0 && Time.time >= flushFlareAt)
            FlushFlareHits();
#endif
        if (TickColiseumRespawn()) return;
        UpdateSoulHold();
        var match = BoundaryMatchController.Instance;
        bool belowVoid = match != null && BoundaryMath.IsBelowVoidKillPlane(
            transform.position.y, match.ArenaFloorY,
            BoundarySkyline.Enabled ? match.ArenaFloorY - BoundarySkyline.HorizonY : voidKillDepthBelowArena);

        bool playground = GameManager.I && GameManager.I.IsPlayground &&
                          GameManager.I.State == GameManager.GameState.Playing;
        bool coliseum = BoundarySkyline.IsColiseum;
        bool expired = false;
        if (coliseum && isServer && match && movement && !movement.IsPracticeDummy &&
            (playground || match.Phase != BoundaryPhase.Waiting) && health.value > 0f)
        {
            expired = TickColiseumEscape(match);
            if (expired && !playground)
            {
                health.value = 0f;
                ServerNotifyDeathIfNeeded(IsOutOfBounds ? "You went out of bounds." :
                    "You fell into the black hole.", voidFall:true);
                return;
            }
        }
        if (isServer && movement && playground && (expired || (belowVoid && (!coliseum || movement.IsPracticeDummy))))
        {
            if (movement.IsPracticeDummy)
                RecoverInitialSpawn(match);
            else if (isOwner)
            {
                health.value = 0f;
                serverDeathSent = reportedLoss = true;
                serverBlackHoleContacts.Clear();
                SetState(BoundaryKnockoutState.Consumed);
                PlayLocalLethalFeedback();
                GameManager.I.EndPlaygroundVoidFall();
            }
            return;
        }
        if (isServer)
            ServerUpdateHealth();

        WatchHealthForAbilityFeedback();

        if (movement == null || !movement.HasSimulationAuthority)
            return;

        if (state.value == BoundaryKnockoutState.Consumed)
            return;

        if (match == null)
            return;

        // The active arena has one authoritative timer for both hazards. The
        // older radial and event-horizon checks below must not overwrite it.
        if (coliseum && (playground || match.Phase != BoundaryPhase.Waiting)) return;

        if (belowVoid)
        {
            if (match.Phase == BoundaryPhase.Waiting ||
                (!BoundarySkyline.Enabled && Time.unscaledTime < spawnRecoveryEndsAt))
            {
                RecoverInitialSpawn(match);
                return;
            }

            if (!BoundarySkyline.Enabled)
                ConsumePlayer("You fell into the void."); // Skyline falls use the server health path below.
            return;
        }

        if (match.Phase == BoundaryPhase.Waiting)
        {
            SetState(movement.IsGrounded ? BoundaryKnockoutState.Grounded : BoundaryKnockoutState.Airborne);
            return;
        }

        float horizontalDistance = Vector2.Distance(
            new Vector2(transform.position.x, transform.position.z),
            new Vector2(match.ArenaCenter.x, match.ArenaCenter.z));
        float outOfBoundsRadius =
            (match.RingRadius + BoundaryMath.OutOfBoundsMargin(match.Phase)) * OutOfBoundsRadiusMultiplier;
        if (!BoundarySkyline.Enabled && match.Phase == BoundaryPhase.OuterRing &&
            BoundaryArenaPresentation.Instance != null)
        {
            outOfBoundsRadius = Mathf.Max(
                outOfBoundsRadius,
                BoundaryArenaPresentation.Instance.AuthoredPlayableRadius * OutOfBoundsRadiusMultiplier);
        }
        if (horizontalDistance > outOfBoundsRadius)
        {
            if (state.value != BoundaryKnockoutState.OutOfBounds &&
                state.value != BoundaryKnockoutState.Consumed)
            {
                outOfBoundsEnteredAt = Time.time;
                SetState(BoundaryKnockoutState.OutOfBounds);
            }
            else if (state.value == BoundaryKnockoutState.OutOfBounds &&
                     Time.time - outOfBoundsEnteredAt >= outOfBoundsEscapeWindowSeconds)
            {
                if (!BoundarySkyline.Enabled) ConsumePlayer("You went out of bounds.");
            }
            return;
        }

        if (state.value == BoundaryKnockoutState.OutOfBounds &&
            horizontalDistance > match.RingRadius - 1f)
            return;

        outOfBoundsEnteredAt = -1f;

        float horizonY = match.SingularityPosition.y - horizonDistanceBelowCore;
        Vector3 flatOffset = transform.position - match.ArenaCenter;
        flatOffset.y = 0f;
        bool insideHorizonColumn = flatOffset.magnitude <= horizonHorizontalRadius;
        bool beyondHorizon = !BoundarySkyline.Enabled && transform.position.y >= horizonY && insideHorizonColumn;

        if (beyondHorizon)
        {
            if (state.value != BoundaryKnockoutState.EventHorizon &&
                state.value != BoundaryKnockoutState.Consumed)
            {
                horizonEnteredAt = Time.time;
                SetState(BoundaryKnockoutState.EventHorizon);
            }
            else if (state.value == BoundaryKnockoutState.EventHorizon &&
                     Time.time - horizonEnteredAt >= escapeWindowSeconds)
            {
                ConsumePlayer("You crossed the event horizon.");
            }
            return;
        }

        // A full meter of separation prevents boundary jitter from repeatedly
        // entering and leaving the final escape window.
        if (state.value == BoundaryKnockoutState.EventHorizon && transform.position.y > horizonY - 1f)
            return;

        horizonEnteredAt = -1f;
        SetState(movement.IsStableGrounded
            ? BoundaryKnockoutState.Grounded
            : BoundaryKnockoutState.Airborne);
    }

    public void ServerPushOwner(Vector3 velocityChange)
    {
        if (!isServer || Respawning || lastOverthrowRespawn == Time.fixedTime) return;
        CityCombatImpact.NoteServerImpulse(this, velocityChange);
        if (BoundarySkyline.Enabled)
        {
            movement.ApplyAbilityImpulse(velocityChange);
            if (!IsCpu && owner.HasValue)
            {
                if (isOwner) AbilityFeedback.ReportKnockback(true, transform.position);
                else PushOwner(owner.Value, velocityChange);
            }
        }
        else if (IsCpu)
            movement.ApplyAbilityImpulse(velocityChange);
        else if (owner.HasValue)
            PushOwner(owner.Value, velocityChange);
    }

    public void ServerPushSpiderRecoil(Vector3 velocityChange)
    {
        if (!isServer)
            return;

        if (BoundarySkyline.Enabled || ShouldApplyImpulseLocally(IsCpu, movement != null && movement.isOwner))
            movement.ApplySpiderSurfaceRecoil(velocityChange);
        else if (owner.HasValue)
            PushSpiderRecoil(owner.Value, velocityChange);
    }

    public static bool ShouldApplyImpulseLocally(bool isCpu, bool isOwner)
    {
        return isCpu || isOwner;
    }

    private bool holdingSoul;
    private RigidbodyConstraints previousSoulConstraints;
    private Vector3 previousSoulVelocity, previousSoulSpin;

    private void UpdateSoulHold()
    {
        if (!BoundarySkyline.Enabled || movement == null || !movement.HasSimulationAuthority ||
            movement.rb == null || movement.rb.isKinematic) return;
        var match = BoundaryMatchController.Instance;
        bool frozen = match != null && match.PhaseBreakFrozen;
        if (frozen && !holdingSoul)
        {
            holdingSoul = true;
            previousSoulConstraints = movement.rb.constraints;
            previousSoulVelocity = movement.rb.linearVelocity;
            previousSoulSpin = movement.rb.angularVelocity;
            movement.rb.constraints = RigidbodyConstraints.FreezeAll;
        }
        else if (!frozen && holdingSoul) ReleaseSoulHold();
    }

    internal void ReleaseSoulHold()
    {
        if (!holdingSoul) return;
        holdingSoul = false;
        if (movement == null || movement.rb == null) return;
        movement.rb.constraints = previousSoulConstraints;
        if (movement.rb.isKinematic) return;
        movement.rb.linearVelocity = previousSoulVelocity;
        movement.rb.angularVelocity = previousSoulSpin;
    }

    private struct BlackHoleContact
    {
        public float observedAt;
        public float damageMultiplier;
        public BoundaryPlayerState caster;
    }

    public void ServerRegisterBlackHoleContact(int sourceInstanceId, float damageMultiplier = 1f,
        BoundaryPlayerState caster = null)
    {
        if (!isServer || sourceInstanceId == 0 || health.value <= 0f || IsAlly(caster))
            return;

        serverBlackHoleContacts[sourceInstanceId] = new BlackHoleContact
        {
            observedAt = Time.time,
            damageMultiplier = Mathf.Max(0f, damageMultiplier),
            caster = caster
        };
    }

    public void ServerApplyAbilityDamage(float damage)
    {
        BoundaryPlayerState opponent = null;
        if (BoundarySkyline.Enabled) TryGetOpponent(this, out opponent);
        ServerApplyAbilityDamage(damage, opponent);
    }

    public void ServerApplyAbilityDamage(float damage, BoundaryPlayerState attacker)
    {
        if (BoundarySkyline.Enabled)
        {
            ServerTryApplyCityHit(attacker, damage);
            return;
        }
        if (!isServer || damage <= 0f || health.value <= 0f || IsServerInvulnerable)
            return;
        health.value = BoundaryMath.ApplyDamage(health.value, damage);
        ServerNotifyDeathIfNeeded();
    }

#if UNITY_EDITOR
    public static event System.Action<BoundaryPlayerState, BoundaryPlayerState> PlaytestCombatHit;
#endif
    partial void ServerOnCityHit(BoundaryPlayerState attacker, float damage);

    public bool ServerTryApplyCityHit(BoundaryPlayerState attacker, float damage) =>
        ServerTryApplyCityHit(attacker, damage, Vector3.zero);

    internal bool ServerTryApplyCityHit(BoundaryPlayerState attacker, float damage, Vector3 incomingDirection) =>
        ServerTryApplyCityHit(attacker, damage, incomingDirection, null);

    internal bool ServerTryApplyCityHit(BoundaryPlayerState attacker, float damage, Vector3 incomingDirection,
        AbilityId? ability, float orbMultiplier = 0f)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        var match = BoundaryMatchController.Instance;
        if (!isServer || IsAlly(attacker) || !BoundarySkyline.Enabled || match == null || match.Phase == BoundaryPhase.Waiting ||
            health.value <= 0f || IsServerInvulnerable || !(damage > 0f) || float.IsInfinity(damage))
            return false;
        float previous = health.value;
        health.value = ColiseumMap.Selected ? Mathf.Max(0f, previous - damage) : SoulStockRules.ApplyHit(previous, damage);
        if (health.value < previous)
        {
#if !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected)
            {
                float removed = previous - health.value;
                if (orbMultiplier > 0f)
                {
                    // The health tick combines all active orbs. Split only the feedback,
                    // including an overkill cap, without applying another combat hit.
                    foreach (var contact in serverBlackHoleContacts.Values)
                        if (contact.caster && contact.caster != this && contact.damageMultiplier > 0f)
                            CreditDamage(contact.caster, ability, removed * (contact.damageMultiplier / orbMultiplier));
                }
                else CreditDamage(attacker, ability, removed);
                if (health.value <= 0f) FlushFlareHits();
            }
#endif
            if (incomingDirection.sqrMagnitude < .000001f && attacker)
                incomingDirection = transform.position - attacker.transform.position;
            match.FumbleStar(this, attacker, incomingDirection.sqrMagnitude < .000001f ? -transform.forward : incomingDirection);
        }
        if (attacker != null && attacker != this)
        {
#if UNITY_EDITOR
            PlaytestCombatHit?.Invoke(attacker, this);
            if (BoundaryDuelProbe.Running) BoundaryDuelProbe.RecordDamage(this, attacker, previous - health.value);
#endif
#if !BOUNDARY_LEGACY_METROPOLIS
            if (match.OverthrowActive) match.RecordDuelContact(attacker);
#endif
            ServerOnCityHit(attacker, previous - health.value);
            CityCombatImpact.ServerDamageConfirmed(this, attacker);
        }
        if (ColiseumMap.Selected)
        {
            if (health.value <= 0f) ServerNotifyDeathIfNeeded();
            return health.value < previous || health.value == MaximumHealth;
        }
        if (SoulStockRules.Bars(previous) > SoulBars)
            match.ServerBreakSoul(this, attacker);
        return health.value < previous;
#else
        return false;
#endif
    }

    public void ServerGrantInvulnerability(float durationSeconds)
    {
        if (!isServer || durationSeconds <= 0f)
            return;

        serverInvulnerableUntil = Mathf.Max(serverInvulnerableUntil, Time.time + durationSeconds);
    }

    private void ServerUpdateHealth()
    {
        float now = Time.time;
        if (now < nextHealthTickAt)
            return;

        float activeContactDamageMultiplier = 0f;
        float opponentMultiplier = 0f;
        BoundaryPlayerState opponent = null;
        staleContactIds.Clear();
        foreach (KeyValuePair<int, BlackHoleContact> pair in serverBlackHoleContacts)
        {
            if (now - pair.Value.observedAt <= ContactGraceSeconds)
            {
                if (BoundarySkyline.Enabled && pair.Value.caster != null && pair.Value.caster != this)
                {
                    opponent = pair.Value.caster;
                    opponentMultiplier += pair.Value.damageMultiplier;
                }
                else activeContactDamageMultiplier += pair.Value.damageMultiplier;
            }
            else
                staleContactIds.Add(pair.Key);
        }
        foreach (int sourceId in staleContactIds)
            serverBlackHoleContacts.Remove(sourceId);

        float elapsed = Mathf.Min(0.25f, Mathf.Max(HealthTickSeconds, now - nextHealthTickAt + HealthTickSeconds));
        nextHealthTickAt = now + HealthTickSeconds;
        if (BoundarySkyline.Enabled && !BoundarySkyline.IsColiseum && transform.position.y <= BoundarySkyline.HorizonY &&
            BoundaryMatchController.Instance != null && BoundaryMatchController.Instance.Phase != BoundaryPhase.Waiting)
        {
            health.value = 0f;
            ServerNotifyDeathIfNeeded("You fell into the black hole.",voidFall:true);
            return;
        }
        if (BoundarySkyline.Enabled && !BoundarySkyline.IsColiseum && ServerCheckCityBounds(now)) return;
        if (health.value <= 0f || IsServerInvulnerable)
            return;

        float contactDamage = BoundaryMath.BlackHoleDamage(elapsed);
        if (opponentMultiplier > 0f)
            ServerTryApplyCityHit(opponent, contactDamage * opponentMultiplier, Vector3.zero,
                AbilityId.BlackThrow, opponentMultiplier);
        if (activeContactDamageMultiplier > 0f) ServerApplyAbilityDamage(contactDamage * activeContactDamageMultiplier, null);
    }

    private bool TickColiseumEscape(BoundaryMatchController match)
    {
        Vector3 point = transform.position;
        float lower = StarMatchState.LowerLimitAt(point) - StarMatchState.FighterRecoveryDepth;
        bool inVoid = point.y < lower + (State == BoundaryKnockoutState.EventHorizon ? 4f : 0f);
        if (match.PhaseBreakFrozen || (!inVoid && IsWithinCityRadius(match, point)))
        {
            SetState(movement.IsStableGrounded ? BoundaryKnockoutState.Grounded : BoundaryKnockoutState.Airborne);
            return false;
        }
        SetState(inVoid ? BoundaryKnockoutState.EventHorizon : BoundaryKnockoutState.OutOfBounds);
        return EscapeProgress >= 1f;
    }

    private float outsideCitySince = -1f;

    private bool ServerCheckCityBounds(float now)
    {
        var match = BoundaryMatchController.Instance;
        if (match == null || match.Phase == BoundaryPhase.Waiting || match.PhaseBreakFrozen || health.value <= 0f)
            return false;
        // The Coliseum's decorative understructure has solid ledges below all playable routes.
        // Give falling fighters the usual escape window, including room to grapple back above the ledge.
        if (!IsOutsideCityBounds(match, transform.position, outsideCitySince >= 0)) outsideCitySince = -1f;
        else if (outsideCitySince < 0f) outsideCitySince = now;
        else if (now - outsideCitySince >= outOfBoundsEscapeWindowSeconds)
        {
            health.value = 0f;
            ServerNotifyDeathIfNeeded("You went out of bounds.",voidFall:true);
            return true;
        }
        return false;
    }

    internal bool IsInsideCityBounds(BoundaryMatchController match)
        => IsWithinCityRadius(match, transform.position);

    internal float CityBoundsEscapeSeconds => outOfBoundsEscapeWindowSeconds;

    internal static bool IsOutsideCityBounds(BoundaryMatchController match, Vector3 position, bool alreadyOutside)
    {
        float lowerLimit = StarMatchState.LowerLimitAt(position) - StarMatchState.FighterRecoveryDepth +
            (alreadyOutside ? 4f : 0f);
        return !IsWithinCityRadius(match, position) || (match.OverthrowActive && position.y < lowerLimit);
    }

    private static bool IsWithinCityRadius(BoundaryMatchController match, Vector3 position)
    {
        Vector3 delta = position - match.ArenaCenter;
        float limit = (match.RingRadius + BoundaryMath.OutOfBoundsMargin(match.Phase)) * OutOfBoundsRadiusMultiplier;
        return delta.x * delta.x + delta.z * delta.z <= limit * limit;
    }

    internal void ServerFinishSoulBreak() => ServerNotifyDeathIfNeeded("Your final Soul Bar broke.");

    private void ServerNotifyDeathIfNeeded(string reason = "Your health reached zero.",bool voidFall=false)
    {
        if (health.value > 0f || serverDeathSent)
            return;

        var match = BoundaryMatchController.Instance;
        if (match != null && match.OverthrowActive)
        {
            BeginColiseumRespawn(match,voidFall);
            return;
        }
        serverDeathSent = true;
        if (BoundarySkyline.Enabled) SetState(BoundaryKnockoutState.Consumed);
        serverBlackHoleContacts.Clear();
        if (IsCpu || (isOwner && GameManager.I != null && GameManager.I.IsCpuPractice))
            ConsumePlayer(reason, confirmedDeath: true);
        else if (owner.HasValue)
            NotifyOwnerHealthDepleted(owner.Value);
    }

    [TargetRpc]
    private void NotifyOwnerHealthDepleted(PlayerID target)
    {
        if (isOwner)
            ConsumePlayer(BoundarySkyline.Enabled && transform.position.y <= BoundarySkyline.HorizonY
                ? "You fell into the black hole." : "Your health reached zero.", confirmedDeath: true);
    }

    [TargetRpc]
    private void PushOwner(PlayerID target, Vector3 velocityChange)
    {
        if (!isOwner || movement == null)
            return;

        if (holdingSoul && BoundaryMatchController.Instance != null && !BoundaryMatchController.Instance.PhaseBreakFrozen)
            ReleaseSoulHold();
        movement.ApplyAbilityImpulse(velocityChange);
        // Repel and Attract land without dealing damage. Only an opposing
        // ability on record produces feedback, so a player's own recoil is
        // never reported as a hit against them.
        AbilityFeedback.ReportKnockback(true, transform.position);
    }

    // Appended after the released impulse RPCs; this owner-only path carries
    // Spider's surface recoil without changing their wire signatures.
    [TargetRpc]
    private void PushSpiderRecoil(PlayerID target, Vector3 velocityChange)
    {
        if (!isOwner || movement == null)
            return;

        movement.ApplySpiderSurfaceRecoil(velocityChange);
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private void CreditDamage(BoundaryPlayerState attacker, AbilityId? ability, float removed)
    {
        if (!IsOpponent(attacker) || attacker.IsCpu || !attacker.owner.HasValue) return;
        if (ability != AbilityId.Hollow)
        {
            NotifyDamageDealt(attacker.owner.Value, ability.HasValue ? (int)ability.Value : -1, removed);
            return;
        }

        // Star Flare traces every physics step. Send one total per attacker per health tick.
        if (pendingFlareHits.Count == 0) flushFlareAt = Time.time + HealthTickSeconds;
        for (int i = 0; i < pendingFlareHits.Count; i++)
        {
            var hit = pendingFlareHits[i];
            if (hit.attacker != attacker || hit.recipient != attacker.owner.Value) continue;
            pendingFlareHits[i] = (attacker, hit.recipient, hit.damage + removed);
            return;
        }
        pendingFlareHits.Add((attacker, attacker.owner.Value, removed));
    }

    private void FlushFlareHits()
    {
        foreach (var hit in pendingFlareHits)
            if (hit.attacker && hit.attacker.isSpawned && hit.attacker.owner == hit.recipient)
                NotifyDamageDealt(hit.recipient, (int)AbilityId.Hollow, hit.damage);
        pendingFlareHits.Clear();
    }

    // Appended on the victim's object. Only the attacker's client receives the actual HP loss.
    [TargetRpc]
    private void NotifyDamageDealt(PlayerID recipient, int ability, float damage)
    {
        AbilityFeedback.ReportConfirmedDamage(ability, damage, transform);
        BoundaryDamageNumber.Show(transform, damage);
    }
#endif

    // Replicated health still drives victim feedback, body reactions and legacy arenas.
    private void WatchHealthForAbilityFeedback()
    {
        if (Application.isBatchMode)
            return;

        float current = health.value;
        if (!healthFeedbackPrimed)
        {
            healthFeedbackPrimed = true;
            lastObservedHealth = current;
            return;
        }

        float drop = lastObservedHealth - current;
        lastObservedHealth = current;
        if (drop <= 0f)
            return;
        if (current <= 0f && isOwner && BoundarySkyline.IsColiseum) return;

        if (isOwner || !ColiseumMap.Selected)
            AbilityFeedback.ReportHealthDrop(isOwner, drop, transform.position);
        // White flash + flinch on the damaged body for everyone who can see it.
        PlayerHitReaction.ReportHealthDrop(this, drop);
        if (!isOwner && !ColiseumMap.Selected)
            BoundaryDamageNumber.Show(transform, drop);
    }

    private void SetState(BoundaryKnockoutState next)
    {
        if (state.value == next) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (BoundarySkyline.Enabled)
        {
            if (!isServer) return;
            // Crossing from the perimeter into the void must not buy another four seconds.
            bool danger = next == BoundaryKnockoutState.OutOfBounds ||
                          (BoundarySkyline.IsColiseum && next == BoundaryKnockoutState.EventHorizon);
            if (!danger) cityBoundsStarted.value = -1d;
            else if (cityBoundsStarted.value < 0 && BoundaryMatchController.Instance)
                cityBoundsStarted.value = BoundaryMatchController.Instance.NetworkTime;
        }
#endif
        state.value = next;
    }

    public void ConsumeFromHazard(string reason)
    {
        if (movement == null || !movement.HasSimulationAuthority)
            return;

        ConsumePlayer(string.IsNullOrWhiteSpace(reason)
            ? "You were consumed by the black hole."
            : reason);
    }

    private void ConsumePlayer(string reason, bool confirmedDeath = false)
    {
        if (reportedLoss || (IsSpawnProtected && !(BoundarySkyline.Enabled && confirmedDeath)))
            return;

        reportedLoss = true;
#if UNITY_EDITOR
        if (BoundaryDuelProbe.Running) BoundaryDuelProbe.RecordLoss(this, reason);
#endif
        SetState(BoundaryKnockoutState.Consumed);
        if (IsCpu)
        {
            if (GameManager.I != null && GameManager.I.IsCpuPractice)
                GameManager.I.EndGameWin(GameManager.I.CpuOpponentName != null ?
                    "You defeated " + GameManager.I.CpuOpponentName + "." : CpuDefeatReason(reason));
            return;
        }
        PlayLocalLethalFeedback();
        if (GameManager.I != null)
            GameManager.I.ReportLocalPlayerLost(reason);
    }

    private static void PlayLocalLethalFeedback()
    {
        LocalLethalFeedback.VibrateForAcceptedLocalContact();
        SfxManager.PlayLethalHit();
    }

    public static string CpuDefeatReason(string reason)
    {
        switch (reason)
        {
            case "Your final Soul Bar broke.": return "The CPU lost its final Soul Bar.";
            case "Your health reached zero.": return "The CPU ran out of health.";
            case "You fell into the black hole.": return "The CPU fell into the black hole.";
            case "You fell into the void.": return "The CPU fell into the void.";
            case "You went out of bounds.": return "The CPU went out of bounds.";
            case "You crossed the event horizon.": return "The CPU crossed the event horizon.";
            case "You were consumed by the black hole.": return "The black hole consumed the CPU.";
            default: return "You defeated the CPU.";
        }
    }

    private void RecoverInitialSpawn(BoundaryMatchController match)
    {
        if (movement.rb == null)
            return;

        Vector3 position = movement.rb.position;
        Vector3 flatOffset = position - match.ArenaCenter;
        flatOffset.y = 0f;
        position.y = match.PlatformSurfaceYAtRadius(flatOffset.magnitude) +
            PlayerMovement.StandingCenterHeight;
        if (BoundarySkyline.Enabled)
            position = BoundarySkyline.RecoveryLanding(position);
        movement.rb.position = position;

        Vector3 velocity = movement.rb.linearVelocity;
        movement.rb.linearVelocity = new Vector3(velocity.x, Mathf.Max(0f, velocity.y), velocity.z);

        if (!loggedSpawnRecovery)
        {
            loggedSpawnRecovery = true;
            Debug.LogWarning("[Boundary] Recovered a player that spawned below the arena.");
        }
    }
}

[DisallowMultipleComponent]
internal sealed class BoundaryWorldHealthBar : MonoBehaviour
{
    private BoundaryPlayerState playerState;
    private Canvas canvas;
    private Image fill;
    private Text username;

    public void Initialize(BoundaryPlayerState state)
    {
        playerState = state;
        Build();
    }

    private void Awake()
    {
        if (playerState == null)
            playerState = GetComponent<BoundaryPlayerState>();
    }

    private void Start()
    {
        if (canvas == null)
            Build();
    }

    private void LateUpdate()
    {
        if (canvas == null || playerState == null)
            return;

        // The owner already has a HUD. Their overhead canvas intersects the
        // first-person view when aiming up, sometimes filling it with a flipped name.
        bool visible = playerState.CurrentHealth > 0f &&
            (playerState.IsCpu || !playerState.isOwner || (!ColiseumMap.Selected && GameManager.I &&
             !GameManager.I.IsPlayground && !GameManager.I.IsStarTutorial));
        canvas.enabled = visible;
        if (!visible)
            return;

        string name = FirebaseManager.FighterName(playerState);
        if (username.text != name) username.text = name;
        if (playerState.Seat != 0)
            fill.color = playerState.Seat > 0 ? new Color(.14f,.9f,1f) : new Color(1f,.47f,.1f);
        SetFillWidth(fill.rectTransform, playerState.Health01);
        Camera targetCamera = Camera.main;
        if (targetCamera != null)
            canvas.transform.rotation = Quaternion.LookRotation(canvas.transform.position - targetCamera.transform.position);
    }

    private void Build()
    {
        if (canvas != null || Application.isBatchMode)
            return;

        GameObject root = new GameObject("Opponent Health Bar", typeof(RectTransform), typeof(Canvas));
        root.layer = 5;
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 2.25f, 0f);
        root.transform.localScale = Vector3.one * 0.01f;
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 40;
        canvas.enabled = !ColiseumMap.Selected || !playerState || playerState.IsCpu || !playerState.isOwner;
        RectTransform rootRect = (RectTransform)root.transform;
        rootRect.sizeDelta = new Vector2(120f, 14f);

        // Keep the entire bar available for damage and stock dividers.
        var label = new GameObject("Username", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        label.layer = root.layer;
        label.transform.SetParent(root.transform, false);
        username = label.GetComponent<Text>();
        username.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        username.fontStyle = FontStyle.Bold;
        username.alignment = TextAnchor.MiddleCenter;
        username.supportRichText = false;
        username.raycastTarget = false;
        username.fontSize = 52;
        username.resizeTextForBestFit = true;
        username.resizeTextMinSize = 24;
        username.resizeTextMaxSize = 52;
        username.rectTransform.sizeDelta = new Vector2(440f, 68f);
        username.rectTransform.localScale = Vector3.one * 0.5f;
        username.rectTransform.anchoredPosition = new Vector2(0f, 25f);
        var outline = label.AddComponent<Outline>();
        outline.effectColor = new Color(0.02f, 0.02f, 0.08f, 0.94f);
        outline.effectDistance = new Vector2(2.5f, -2.5f);

        Image background = CreateImage(root.transform, "Background", new Color(0.25f, 0.25f, 0.25f, 0.95f));
        Stretch(background.rectTransform);
        fill = CreateImage(background.transform, "Health", Color.white);
        // Runtime Images have no source sprite. Driving RectTransform width is reliable on
        // every client, whereas Image.fillAmount can remain visually full without a sprite.
        fill.type = Image.Type.Simple;
        Stretch(fill.rectTransform, 2f);
        SetFillWidth(fill.rectTransform, playerState != null ? playerState.Health01 : 1f);
        if (BoundarySkyline.Enabled && !ColiseumMap.Selected) AddSoulDividers(background.transform, 3f);
    }

    internal static void AddSoulDividers(Transform bar, float width)
    {
        for (int i = 1; i < SoulStockRules.StockCount; i++)
        {
            RectTransform divider = CreateImage(bar, "Stock divider", new Color(0.025f, 0.04f, 0.08f)).rectTransform;
            float x = i / (float)SoulStockRules.StockCount;
            divider.anchorMin = new Vector2(x, 0f);
            divider.anchorMax = new Vector2(x, 1f);
            divider.offsetMin = new Vector2(-width * 0.5f, 0f);
            divider.offsetMax = new Vector2(width * 0.5f, 0f);
        }
    }

    private static Image CreateImage(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = 5;
        obj.transform.SetParent(parent, false);
        Image image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = Vector2.one * -inset;
    }

    internal static void SetFillWidth(RectTransform rect, float health01)
    {
        if (rect == null)
            return;

        Vector2 anchorMax = rect.anchorMax;
        anchorMax.x = Mathf.Clamp01(health01);
        rect.anchorMax = anchorMax;
        rect.offsetMax = new Vector2(-2f, rect.offsetMax.y);
    }
}

/// <summary>
/// A local-only world-space damage number for the opponent. Health is already
/// replicated to both clients, so this intentionally sends no additional RPC.
/// </summary>
internal sealed class BoundaryDamageNumber : MonoBehaviour
{
    private const float ConsecutiveDamageGapSeconds = 1f;
    private const float LifetimeSeconds = 1.8f;
    private const float RiseDistance = 2.25f;
    private const float WorldScale = 0.025f;

    private const float CritWindowSeconds = 0.75f;
    private static readonly Color CritColor = new Color(1f, 0.78f, 0.16f, 1f);

    private static readonly Dictionary<int, BoundaryDamageNumber> ActiveNumbers =
        new Dictionary<int, BoundaryDamageNumber>();
    // A crit can be confirmed (Bullseye center hit RPC) just before or just
    // after the replicated health drop that creates the number.
    private static readonly Dictionary<int, float> PendingCritUntil = new Dictionary<int, float>();

    private bool crit;

    /// <summary>Pure: number scale grows with damage, small hits stay small.</summary>
    public static float ScaleForDamage(float damage, bool isCrit)
    {
        float scale = Mathf.Lerp(0.8f, 1.65f, Mathf.Clamp01(damage / 30f));
        return isCrit ? scale * 1.35f : scale;
    }

    /// <summary>Marks the opponent's current (or next) damage number as a critical hit.</summary>
    public static void MarkCrit(Transform target)
    {
        if (target == null || Application.isBatchMode)
            return;
        int key = target.GetInstanceID();
        float now = Time.unscaledTime;
        if (ActiveNumbers.TryGetValue(key, out BoundaryDamageNumber active) && active != null &&
            now - active.lastHitAt <= CritWindowSeconds)
        {
            active.SetCrit();
            return;
        }
        PendingCritUntil[key] = now + CritWindowSeconds;
    }

    private static bool ConsumePendingCrit(int key, float now)
    {
        if (!PendingCritUntil.TryGetValue(key, out float until))
            return false;
        PendingCritUntil.Remove(key);
        return now <= until;
    }

    private void SetCrit()
    {
        if (crit)
            return;
        crit = true;
        lastHitAt = Time.unscaledTime;
        SetDamageText();
    }

    private Canvas canvas;
    private Text label;
    private float startedAt;
    private float lastHitAt;
    private float totalDamage;
    private int targetId;
    private Vector3 startPosition;
    private Vector3 drift;

    public static void Show(Transform target, float damage)
    {
        if (target == null || damage <= 0f || Application.isBatchMode)
            return;

        int key = target.GetInstanceID();
        float now = Time.unscaledTime;
        if (ActiveNumbers.TryGetValue(key, out BoundaryDamageNumber active) && active != null)
        {
            if (now - active.lastHitAt <= ConsecutiveDamageGapSeconds)
            {
                active.startPosition = target.position + Vector3.up * 2.15f;
                active.AddDamage(damage, now);
                if (ConsumePendingCrit(key, now))
                    active.SetCrit();
                return;
            }

            Destroy(active.gameObject);
        }

        GameObject root = new GameObject("Opponent Damage Number", typeof(RectTransform),
            typeof(Canvas));
        BoundaryDamageNumber number = root.AddComponent<BoundaryDamageNumber>();
        number.Initialize(target.position, damage, key, now);
        if (ConsumePendingCrit(key, now))
            number.SetCrit();
    }

    private void Initialize(Vector3 targetPosition, float damage, int key, float now)
    {
        targetId = key;
        totalDamage = damage;
        startPosition = targetPosition + Vector3.up * 2.15f;
        drift = new Vector3(Random.Range(-0.28f, 0.28f), 0f, Random.Range(-0.08f, 0.08f));
        transform.position = startPosition;
        transform.localScale = Vector3.one * WorldScale;

        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 300;

        RectTransform rootRect = (RectTransform)transform;
        rootRect.sizeDelta = new Vector2(360f, 150f);
        GameObject textObject = new GameObject("Damage", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        textObject.transform.SetParent(transform, false);
        label = textObject.GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.supportRichText = true;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        SetDamageText();
        label.fontSize = 76;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        Outline outline = textObject.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(7f, -7f);

        RectTransform textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        startedAt = now;
        lastHitAt = now;
        ActiveNumbers[targetId] = this;
    }

    private void AddDamage(float damage, float now)
    {
        totalDamage += damage;
        lastHitAt = now;
        SetDamageText();
    }

    private void SetDamageText()
    {
        if (label != null)
            label.text = (crit ? "<size=44>CRIT!</size>\n" : string.Empty) + AbilityHitFeedback.FormatDamage(totalDamage);
    }

    private void LateUpdate()
    {
        float now = Time.unscaledTime;
        float elapsed = now - startedAt;
        float progress = Mathf.Clamp01(elapsed / LifetimeSeconds);
        float idleTime = now - lastHitAt;
        transform.position = startPosition + drift * progress + Vector3.up * (RiseDistance * progress);

        Camera camera = Camera.main;
        if (camera != null)
            transform.rotation = Quaternion.LookRotation(transform.position - camera.transform.position);

        if (label != null)
        {
            Color color = crit ? CritColor : Color.white;
            color.a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, LifetimeSeconds, idleTime));
            label.color = color;
            float hitProgress = Mathf.Clamp01((now - lastHitAt) / 0.20f);
            float punch = 1f + Mathf.Sin(hitProgress * Mathf.PI) * (crit ? 0.8f : 0.48f);
            transform.localScale = Vector3.one *
                (WorldScale * punch * ScaleForDamage(totalDamage, crit));
        }

        if (idleTime >= LifetimeSeconds)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (targetId != 0 && ActiveNumbers.TryGetValue(targetId, out BoundaryDamageNumber active) &&
            active == this)
        {
            ActiveNumbers.Remove(targetId);
        }
    }
}
