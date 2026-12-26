using PurrNet;
using UnityEngine;

#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
public struct CityFractureEvent : PurrNet.Packing.IPackedAuto
{
    public int ModuleID;
    public Vector3 ImpactPoint;
    public Vector3 ForceVector;
    public int RandomSeed;

    public Quaternion BurstRotation => Quaternion.Euler(0f, (unchecked((uint)RandomSeed * 2654435761u) >> 16) * (360f / 65536f), 0f);
}
#endif

public sealed partial class BoundaryMatchController
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    // Server write authority, reliable ordered deltas and built-in per-observer full state.
    internal readonly SyncDictionary<int,CityPanelState> CityPanels = new();
    internal readonly SyncDictionary<int,CityChunkState> CityChunks = new();
    internal readonly SyncDictionary<int,double> CityBlackouts = new();
#endif
    public int ServerFracture(CityImpactKind kind, Vector3 impact, Vector3 direction, float force,
        BoundaryPlayerState source=null, float travel=-1f) =>
        ServerFracture(kind, impact, direction, force, source, travel, null, default);

    internal int ServerFracture(CityImpactKind kind, Vector3 impact, Vector3 direction, float force,
        BoundaryPlayerState source, float travel, Collider impactSurface, Vector3 surfacePoint)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isServer || !isSpawned || !BoundarySkyline.Enabled || !roundStarted) return 0;
        if (source && ColiseumMap.Selected && kind == CityImpactKind.Jet)
        {
            StarImpulse(source, impact, Vector3.up, CityFractureRules.JetColumnHeight,
                CityFractureRules.JetRadius, -34f, throughCover: true);
        }
        else if (source && kind != CityImpactKind.Slice &&
            !(ColiseumMap.Selected && (kind == CityImpactKind.Attract || kind == CityImpactKind.Charge ||
                kind == CityImpactKind.Hollow)))
        {
            float range=travel<0 ? CityFractureRules.Reach(kind) : travel;
            bool radial=kind==CityImpactKind.Attract || kind==CityImpactKind.Repel || kind==CityImpactKind.Dwarf || kind==CityImpactKind.Jet;
            StarImpulse(source,impact,direction.normalized,range,CityFractureRules.Radius(kind),
                force*(kind==CityImpactKind.Attract ? -.7f : .7f),radial);
        }
        CityFractureWorld city=CityFractureWorld.InScene(gameObject.scene);
        // A swept Charge stops one projectile radius away from the surface.
        if (impactSurface && city && city.Flagship && city.Flagship.Hit(this, impactSurface, surfacePoint, force))
            return 1;
        if (impactSurface && ColiseumMap.Selected && kind==CityImpactKind.Charge && impactSurface.gameObject.layer==3)
            impact=surfacePoint;
        if (city!=null) return city.Strike(this,kind,impact,direction,force,source,travel);
#endif
        return 0;
    }

    private void ServerResetFractures()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        CityPanels.Clear();
        CityChunks.Clear();
        CityBlackouts.Clear();
#endif
    }
#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
    internal void PublishFractureImpact(CityFractureEvent impact)
    {
        if (isServer && isSpawned)
            ObserveFractureImpact(impact);
    }

    [ObserversRpc(runLocally: true)]
    private void ObserveFractureImpact(CityFractureEvent impact)
    {
        CityFractureWorld.InScene(gameObject.scene)?.PresentFractureImpact(impact, NetworkTime);
    }
#endif
}
