using PurrNet;
using UnityEngine;

public sealed partial class BoundaryMatchController
{
    private float cityRingFactor = 1f;
    private int cityEscalationIndex;

    public bool SuddenDeath => CityAct == 3;
    public int CityAct
    {
        get
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            if (BoundarySkyline.Enabled && !(GameManager.I != null && GameManager.I.IsPlayground))
                return SoulStockRules.Act(cityLowestBars.value, Phase);
#endif
            return 0;
        }
    }

    public bool PhaseBreakFrozen
    {
        get
        {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
            return BoundarySkyline.Enabled && !StarObjectivesEnabled && NetworkTime < soulThawTime.value;
#else
            return false;
#endif
        }
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [Header("Soul break")]
    [SerializeField, Range(0.7f, 0.98f)] private float breakRingMultiplier = 0.88f;
    [SerializeField, Range(10f, 55f)] private float soulLaunchSpeed = 45f;
    [SerializeField, Range(0f, 20f)] private float soulLaunchLift = 12f;
    // These fields exist only in paired metropolis client/server builds.
    private readonly SyncVar<int> cityLowestBars = new(SoulStockRules.StockCount, ownerAuth: false);
    private readonly SyncVar<double> soulThawTime = new(0d, ownerAuth: false);
    private BoundaryPlayerState breakingVictim, breakingAttacker;
    private Vector3 breakImpulse;

    internal void ServerBreakSoul(BoundaryPlayerState victim, BoundaryPlayerState attacker)
    {
        if (!isServer || victim == null || !roundStarted || PhaseBreakFrozen) return;
        if (GameManager.I != null && GameManager.I.IsPlayground)
        {
            victim.ServerFinishSoulBreak();
            return;
        }
        breakingVictim = victim;
        breakingAttacker = attacker;
        bool previousSuddenDeath = SuddenDeath;
        cityLowestBars.value = Mathf.Min(cityLowestBars.value, victim.SoulBars);
        cityRingFactor *= breakRingMultiplier;
        ringRadius.value *= breakRingMultiplier;
        if (SuddenDeath && !previousSuddenDeath)
        {
            ResetDisaster();
            // Keep sudden death free of orbital debris left by the previous act.
            foreach (var hazard in FindObjectsByType<BoundaryHazard>(FindObjectsSortMode.None))
                if (hazard != null && !hazard.IsArenaMass &&
                    hazard.TryGetComponent<NetworkIdentity>(out var identity)) identity.Despawn();
        }
        Vector3 away = Vector3.ProjectOnPlane(victim.transform.position -
            (attacker != null ? attacker.transform.position : ArenaCenter), Vector3.up);
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        breakImpulse = away.normalized * soulLaunchSpeed + Vector3.up * soulLaunchLift;
        soulThawTime.value = NetworkTime + SoulStockRules.FreezeSeconds;
        ServerPauseTransitForSoul();
        ShowSoulFreeze(soulThawTime.value);
    }

    [ObserversRpc(runLocally: true)]
    private void ShowSoulFreeze(double wakeAt)
    {
        if (Application.isBatchMode) return;
        float seconds = Mathf.Clamp((float)(wakeAt - NetworkTime), 0f, SoulStockRules.FreezeSeconds);
        if (seconds > 0f) HitStopDriver.PhaseBreak(seconds);
    }

    [ObserversRpc(runLocally: true)]
    private void ShowSoulShock(Vector3 position)
    {
        if (Application.isBatchMode) return;
        var color = new Color(0.38f, 1.65f, 2.1f);
        ImpactJuice.GroundBurst(position, Vector3.up, color, 15f, 0.52f, 0f);
        ImpactJuice.Burst(position, Color.white, 6.5f, 0.28f, 1.8f);
        ImpactJuice.LocalShake(0.3f, 0.14f);
    }
#endif

    private bool TickSoulBreak()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (PhaseBreakFrozen) return true;
        if (breakingVictim != null)
        {
            var victim = breakingVictim;
            breakingVictim = null;
            victim.ReleaseSoulHold();
            Vector3 origin = victim.transform.position;
            ServerFracture(CityImpactKind.SoulBreak, origin, breakImpulse.normalized, 60f, breakingAttacker);
            CityCombatImpact.ArmSlam(victim, breakingAttacker, breakImpulse);
            victim.ServerPushOwner(breakImpulse);
            ShowSoulShock(origin);
            victim.ServerFinishSoulBreak();
            breakingAttacker = null;
        }
#endif
        return false;
    }

    private void TickCityEscalations()
    {
        if (!SoulStockRules.EscalationsAllowed(CityAct, Phase)) return;
        if (disasterStage.value == BoundaryDisasterStage.Recovery &&
            TickReached(disasterEndTick.value + SecondsToTicks(6f))) ResetDisaster();
        TickDisaster();
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private bool cityLineArmed;
    private Vector3 cityLineCenter, cityLineAxis;

    [ObserversRpc(runLocally: true)]
    private void ShowCityDisasterLine(Vector3 center, Vector3 axis, bool warning)
    {
        if (Application.isBatchMode) return;
        ImpactJuice.Streak(center - 14f * axis, center + 14f * axis,
            warning ? Color.yellow : Color.white, new Color(2f, 0.18f, 0.45f),
            warning ? 0.18f : 0.7f, warning ? 0.85f : 0.3f);
    }
#endif

    private void TickCityFractureLine()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!BoundarySkyline.Enabled) return;
        // This runs once per warning/impact, off the existing replicated wave clock.
        if (!cityLineArmed)
        {
            var fighters = FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.InstanceID);
            if (fighters.Length == 0) return;
            cityLineCenter = fighters[disasterWave % fighters.Length].transform.position - Vector3.up;
            cityLineAxis = Quaternion.Euler(0, NextFloat(0f, 180f), 0) * Vector3.forward;
            ShowCityDisasterLine(cityLineCenter, cityLineAxis, true);
            nextWaveTick = CurrentTick + SecondsToTicks(0.85f);
            cityLineArmed = true;
            return;
        }

        ShowCityDisasterLine(cityLineCenter, cityLineAxis, false);
        ServerFracture(CityImpactKind.Slice, cityLineCenter - 14f * cityLineAxis, cityLineAxis, 38f);
        foreach (var fighter in FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None))
        {
            Vector3 delta = fighter.transform.position - cityLineCenter;
            Vector3 local = delta - Mathf.Clamp(Vector3.Dot(delta, cityLineAxis), -14f, 14f) * cityLineAxis;
            if (local.sqrMagnitude > 3.25f * 3.25f || !fighter.ServerTryApplyCityHit(null, 6f, local)) continue;
            fighter.ServerPushOwner(13f * Vector3.up + 6f * local.normalized);
        }
        cityLineArmed = false;
        ScheduleWave(3.1f, 5);
#endif
    }

    private void ResetSoulRound()
    {
        cityRingFactor = 1f;
        cityEscalationIndex = 0;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        cityLowestBars.value = SoulStockRules.StockCount;
        soulThawTime.value = 0d;
        breakingVictim = breakingAttacker = null;
#endif
    }
}
