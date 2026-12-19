#if !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using UnityEditor;

internal static class ColiseumPracticePreview
{
    private const string MenuPath = "Boundary/Concentric City/Use previous metropolis in local Practice";

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        bool enabled = !SessionState.GetBool(ColiseumMap.PreviousPracticePreference, false);
        SessionState.SetBool(ColiseumMap.PreviousPracticePreference, enabled);
        if (!enabled) return;
        SessionState.SetBool("Entropy.DuelSeries.ManualFloor", false);
        SessionState.SetBool("Entropy.TransitCourt.Requested", false);
    }

    [MenuItem(MenuPath, true)]
    private static bool Validate()
    {
        Menu.SetChecked(MenuPath, SessionState.GetBool(ColiseumMap.PreviousPracticePreference, false)
            && !SessionState.GetBool("Entropy.DuelSeries.ManualFloor", false)
            && !SessionState.GetBool("Entropy.TransitCourt.Requested", false));
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
#endif
