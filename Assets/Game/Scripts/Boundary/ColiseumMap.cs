using UnityEngine;

[DisallowMultipleComponent]
public sealed class ColiseumMap : MonoBehaviour
{
    public static void Build(Transform root, bool visuals)
    {
        if (root.TryGetComponent<ColiseumMap>(out _)) return;
        root.gameObject.AddComponent<ColiseumMap>();
        var geometry = new ColiseumGeometry(root, visuals);
        var fracture = geometry.Root.gameObject.AddComponent<CityFractureWorld>();
        geometry.Fracture = fracture;
        ColiseumTerraces.Build(geometry);
        ColiseumSkybridge.Build(geometry);
        ColiseumTowers.Build(geometry);
        ColiseumUndercity.Build(geometry);
        ColiseumLandmarks.Build(geometry);
        ColiseumVortex.Build(geometry);
        ColiseumHoverBus.Build(geometry);
        ColiseumMobility.Build(geometry);
        fracture.Flagship = VoidFlagshipController.Install(geometry.Root, visuals);
        if (visuals) geometry.Root.gameObject.AddComponent<DysonObjectiveView>().Build(geometry);
        geometry.BuildStation(ColiseumLandmarks.BuildApproaches);
        ColiseumUndercity.BuildDistricts(geometry);
        geometry.IncludeArchitecturalHull();
        ColiseumUndercity.BuildInfill(geometry);
        ColiseumUndercity.BuildVoidRecovery(geometry);
        if (GameManager.I && GameManager.I.RiftMatch)
            RiftLandings.Build(geometry, GameManager.I.IsStarTutorial);
        geometry.Bake();
        fracture.CompleteRegistration(visuals);
        if (visuals) ColiseumAtmosphere.Build(root);
        Physics.SyncTransforms();
    }

    // Start the duel on opposite sides of the transit crossing with an uninterrupted view of each other.
    public static Vector3 Spawn(bool west) =>
        Vector3.Lerp(ColiseumSkybridge.InnerGate, ColiseumSkybridge.OuterGate, west ? 0.82f : 0.68f)
        + Vector3.up * (0.5f * PlayerMovement.CharacterScale + 0.06f);

#if UNITY_EDITOR
    public const string PreviousPracticePreference = "Boundary.Coliseum.PreviousMetropolis";
    // Old fracture/bridge fixtures require the old authored surfaces. This is
    // never a build setting, network message, or saved player preference.
    public static bool PreviousMetropolisFixture { get; set; }
#endif

    public static bool Selected
    {
        get
        {
#if BOUNDARY_LEGACY_STADIUM || BOUNDARY_LEGACY_METROPOLIS || !(UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS)
            return false;
#else
#if UNITY_EDITOR
            if (PreviousMetropolisFixture) return false;
            if (GameManager.I != null && GameManager.I.IsPracticeMode)
            {
                bool testing = UnityEditor.SessionState.GetBool("Boundary.CityPlaytest.InTestRun", false);
                if (testing)
                    return UnityEditor.SessionState.GetInt("Entropy.TransitCourt.Tests.Previous", -1) == -1;
                if (UnityEditor.SessionState.GetBool(PreviousPracticePreference, false) ||
                    UnityEditor.SessionState.GetBool("Entropy.DuelSeries.ManualFloor", false) ||
                    UnityEditor.SessionState.GetBool("Entropy.TransitCourt.Requested", false) ||
                    UnityEditor.SessionState.GetString("Entropy.DuelSeries.Mode", "").Length != 0)
                    return false;
            }
#endif
#if DEVELOPMENT_BUILD && UNITY_STANDALONE
            if (MetroLoopbackSmoke.UsesPreviousMetropolis) return false;
#endif
            return true;
#endif
        }
    }
}
