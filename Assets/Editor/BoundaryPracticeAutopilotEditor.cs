#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Opt-in editor-only harness; never ships in a player build.</summary>
[InitializeOnLoad]
public static class BoundaryPracticeAutopilotEditor
{
    private const string MenuPath = "Entropy/Practice Autopilot/Toggle _F8";
    private const string RequestedKey = "Entropy.PracticeAutopilot.Requested";
    private const string StartKey = "Entropy.PracticeAutopilot.StartCpu";
    private const string ShowcaseKey = "Entropy.PracticeAutopilot.Showcase";
    private const string PreviousLoadoutKey = "Entropy.PracticeAutopilot.PreviousLoadout";
    private static bool requested = SessionState.GetBool(RequestedKey, false);
    private static double nextCheck;
    private static BoundaryCpuController pilot;

    static BoundaryPracticeAutopilotEditor()
    {
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Stop();
        };
    }

    [MenuItem(MenuPath)]
    public static void Toggle()
    {
        if (requested) Stop();
        else
        {
            requested = true;
            SessionState.SetBool(RequestedKey, true);
            Debug.Log("[Practice Autopilot] Requested. Start CPU practice with three selected abilities. F8 returns manual control.");
        }
        Menu.SetChecked(MenuPath, requested);
    }

    private static void Stop()
    {
        requested = false;
        SessionState.SetBool(RequestedKey, false);
        SessionState.SetBool(StartKey, false);
        SessionState.EraseInt(ShowcaseKey);
        if (pilot != null)
        {
            pilot.enabled = false; // OnDisable releases steering synchronously.
            Object.Destroy(pilot);
        }
        pilot = null;
        Menu.SetChecked(MenuPath, false);
        Debug.Log("[Practice Autopilot] Manual control restored.");
    }

    [MenuItem("Entropy/Practice Autopilot/Start Random CPU Match")]
    public static void WatchCpuPractice()
    {
        StartMatch(null);
    }

    public static void StartMatch(AbilityId? showcase)
    {
        if (showcase.HasValue && (!System.Enum.IsDefined(typeof(AbilityId), showcase.Value) ||
            !LoadoutManager.IsAbilityEnabled(showcase.Value))) return;
        if (EditorApplication.isPlaying && (GameManager.I == null ||
            GameManager.I.State != GameManager.GameState.Menu))
        {
            Debug.LogWarning("[Practice Autopilot] Return to the menu before starting a new capture match.");
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        }
        requested = true;
        SessionState.SetBool(RequestedKey, true);
        SessionState.SetBool(StartKey, true);
        SessionState.SetInt(ShowcaseKey, showcase.HasValue ? (int)showcase.Value : -1);
        EditorApplication.isPlaying = true;
    }

    public static bool RequestShowcase(AbilityId ability) => pilot != null && pilot.RequestPracticeShowcase(ability);

    public static bool RequestWaypoint(Vector3 waypoint) => pilot != null && pilot.RequestPracticeWaypoint(waypoint);

    [MenuItem("Entropy/Practice Autopilot/Log Status")]
    public static void LogStatus()
    {
        if (pilot == null)
        {
            Debug.Log("[Practice Autopilot] No active brain. Requested=" + requested);
            return;
        }
        PlayerMovement player = pilot.GetComponent<PlayerMovement>();
        Debug.Log($"[Practice Autopilot] Active={player.IsPracticeAutopilot}, owner={player.isOwner}, " +
            $"CPU identity={player.IsCpuControlled}, position={player.transform.position}, " +
            $"velocity={player.rb.linearVelocity}, abilities={LoadoutManager.I.selectedAbilities.Count}, " +
            $"camera={Camera.main != null && Camera.main.enabled}");
    }

    private static void Update()
    {
        if (!requested || !EditorApplication.isPlaying || EditorApplication.isPaused ||
            EditorApplication.timeSinceStartup < nextCheck) return;
        nextCheck = EditorApplication.timeSinceStartup + 0.25;
        if (SessionState.GetBool(StartKey, false) && GameManager.I != null &&
            GameManager.I.State == GameManager.GameState.Menu && LoadoutManager.I != null)
        {
            SessionState.SetBool(StartKey, false);
            LoadoutManager.I.Clear();
            int showcase = SessionState.GetInt(ShowcaseKey, -1);
            AbilityId[] selected = BoundaryCpuRules.RandomLoadout(Random.Range(0, int.MaxValue),
                SessionState.GetInt(PreviousLoadoutKey, 0));
            if (LoadoutManager.IsAbilityEnabled((AbilityId)showcase) && System.Array.IndexOf(selected, (AbilityId)showcase) < 0)
                selected[0] = (AbilityId)showcase;
            SessionState.SetInt(PreviousLoadoutKey, BoundaryCpuRules.LoadoutMask(selected));
            foreach (AbilityId ability in selected) LoadoutManager.I.Toggle(ability);
            Debug.Log("[Practice Autopilot] Random loadout: " + string.Join(", ", selected));
            GameManager.I.PlayCpuPractice();
        }
        if (GameManager.I == null || !GameManager.I.IsCpuPractice)
        {
            if (pilot != null) { pilot.enabled = false; Object.Destroy(pilot); pilot = null; }
            return;
        }
        if (pilot != null || GameManager.I.State != GameManager.GameState.Playing) return;
        PlayerMovement owner = null;
        PlayerMovement enemy = null;
        foreach (PlayerMovement player in Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            if (player.IsCpuControlled && !player.IsPracticeDummy) enemy = player;
            else if (player.isOwner && player.isServer) owner = player;
        }
        if (owner == null || enemy == null) return;
        pilot = BoundaryCpuController.CreatePracticeAutopilot(owner, enemy);
        if (pilot == null) return;
        int requestedShowcase = SessionState.GetInt(ShowcaseKey, -1);
        SessionState.EraseInt(ShowcaseKey);
        if (LoadoutManager.IsAbilityEnabled((AbilityId)requestedShowcase)) pilot.RequestPracticeShowcase((AbilityId)requestedShowcase);
        Debug.Log("[Practice Autopilot] CPU brain now drives the local player; F8 overrides.");
    }
}

public sealed class BoundaryPracticeShowcaseWindow : EditorWindow
{
    private AbilityId ability = AbilityId.Dash;
    private Vector3 waypoint;

    [MenuItem("Entropy/Practice Autopilot/Ability Showcase")]
    private static void Open() => GetWindow<BoundaryPracticeShowcaseWindow>("Ability Showcase");

    private void OnGUI()
    {
        ability = (AbilityId)EditorGUILayout.EnumPopup("Ability", ability);
        EditorGUILayout.HelpBox("Start with this ability and two random abilities, or request it in an active match. The pilot waits for a legal opening. F8 restores manual control.", MessageType.Info);
        using (new EditorGUI.DisabledScope(!LoadoutManager.IsAbilityEnabled(ability)))
        {
            if (GUILayout.Button("Start Showcase Match")) BoundaryPracticeAutopilotEditor.StartMatch(ability);
            if (GUILayout.Button("Request in Current Match") && !BoundaryPracticeAutopilotEditor.RequestShowcase(ability))
                Debug.LogWarning("[Practice Autopilot] Start the pilot and equip the requested ability first.");
        }
        waypoint = EditorGUILayout.Vector3Field("Arena waypoint", waypoint);
        if (GUILayout.Button("Request Route in Current Match") && !BoundaryPracticeAutopilotEditor.RequestWaypoint(waypoint))
            Debug.LogWarning("[Practice Autopilot] An active pilot and a waypoint with floor are required.");
    }
}
#endif
