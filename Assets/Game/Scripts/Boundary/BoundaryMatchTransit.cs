using PurrNet;

public sealed partial class BoundaryMatchController
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<uint> metroDepartureTick=new(0u,ownerAuth:false);
    private readonly SyncVar<int> metroSoulHolds=new(0,ownerAuth:false);
    private void ServerPauseTransitForSoul() => metroSoulHolds.value++;
#endif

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
        double held=metroSoulHolds.value*SoulStockRules.FreezeSeconds;
        double remaining=System.Math.Max(0d,soulThawTime.value-NetworkTime);
        seconds=System.Math.Max(0d,(ticks+clock.floatingPoint)/clock.tickRate-held+System.Math.Min(held,remaining));
        return true;
#else
        return false;
#endif
    }
}
