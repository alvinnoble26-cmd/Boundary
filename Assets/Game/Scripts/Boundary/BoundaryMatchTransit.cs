using PurrNet;
using UnityEngine;

public sealed partial class BoundaryMatchController
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<uint> metroDepartureTick=new(0u,ownerAuth:false);
    private readonly SyncVar<int> metroSoulHolds=new(0,ownerAuth:false);
    private void ServerPauseTransitForSoul() => metroSoulHolds.value++;
#endif

    // PurrNet advances on unscaled time even on a headless server. Keep its
    // tick rate intact and stop Unity physics, scaled coroutines and animation.
    private float scaleBeforeCinematic;
    internal bool CinematicPaused => scaleBeforeCinematic > 0;
    internal static bool GameplayPaused => Instance && Instance.CinematicPaused;

    private double CinematicHoldElapsed(double now)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (StarObjectivesEnabled && metroSoulHolds.value > 0)
            return System.Math.Max(0d, metroSoulHolds.value * .001d - System.Math.Max(0d, soulThawTime.value - now));
#endif
        return 0d;
    }

    internal void ServerHoldCinematic(double until)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isServer || !StarObjectivesEnabled) return;
        double now = CinematicTime;
        double extra = until - System.Math.Max(now, soulThawTime.value);
        if (extra <= 0d) return;
        // Coliseum has variable length holds. Replicate the total once per
        // event so reconnects can reconstruct the same clock and bus poses.
        metroSoulHolds.value += (int)System.Math.Round(extra * 1000d);
        soulThawTime.value = until;
        SyncCinematic(now);
#endif
    }

    private void Update()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (Instance == this && isSpawned && StarObjectivesEnabled && soulThawTime.value > 0d)
            SyncCinematic(CinematicTime);
        else if (CinematicPaused) ReleaseCinematic();
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private void SyncCinematic(double now)
    {
        double remaining = soulThawTime.value - now;
        if (remaining <= 0d)
        {
            if (CinematicPaused) ReleaseCinematic();
            return;
        }
        if (CinematicPaused || Time.timeScale <= 0f) return;
        scaleBeforeCinematic = Time.timeScale;
        Time.timeScale = 0f;
        HitStopDriver.BeginCinematicHold((float)remaining);
    }
#endif

    private void ReleaseCinematic()
    {
        if (!CinematicPaused) return;
        if (Time.timeScale == 0f) Time.timeScale = scaleBeforeCinematic;
        scaleBeforeCinematic = 0;
        HitStopDriver.EndCinematicHold();
    }

    private void OnDisable() => ReleaseCinematic();

    private void ServerResetTransitClock()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer)
        {
            metroSoulHolds.value=0;
            metroDepartureTick.value=System.Math.Max(1u,CurrentTick);
        }
#endif
    }

    internal bool TryGetTransitTime(out uint departure,out double seconds)
    {
        departure=0;
        seconds=0d;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        var manager=NetworkManager.main;
        if (Phase==BoundaryPhase.Waiting || manager==null || manager.tickModule==null || metroDepartureTick.value==0) return false;
        departure=metroDepartureTick.value;
        var clock=manager.tickModule;
        // Signed subtraction tolerates uint tick wrap and a client clock which
        // temporarily precedes the round epoch during its first synchronization.
        int ticks=unchecked((int)(clock.syncedTick-departure));
        if (StarObjectivesEnabled)
        {
            seconds = System.Math.Max(0d, (ticks + clock.floatingPoint) / clock.tickRate - CinematicHoldElapsed(CinematicTime));
            return true;
        }
        double held=metroSoulHolds.value*SoulStockRules.FreezeSeconds;
        double remaining=System.Math.Max(0d,soulThawTime.value-NetworkTime);
        seconds=System.Math.Max(0d,(ticks+clock.floatingPoint)/clock.tickRate-held+System.Math.Min(held,remaining));
        return true;
#else
        return false;
#endif
    }
}
