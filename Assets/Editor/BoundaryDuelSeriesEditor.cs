#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BoundaryDuelSeriesEditor
{
    private const string ModeKey = "Entropy.DuelSeries.Mode";
    private const string OutputKey = "Entropy.DuelSeries.Output";
    private const string FloorComparison = "floor-comparison";
    private const float FloorRadius = 224f;
    // Two units below the lowest playable megastructure gallery, so falling
    // fighters can return on foot without sealing any existing lower rooms.
    private const float FloorSurfaceY = -16f;
    private const string BaseMenu = "Entropy/Practice Autopilot/";
    private const string FloorMenu = BaseMenu + "Use Test Floor in Practice";
    private const string ManualFloorKey = "Entropy.DuelSeries.ManualFloor";
    private const string FloorName = "Playtest floor (perimeter void)";
    private static GameObject manualFloor;
    private static double nextFloorCheck;
    private static PlayerMovement human, cpu;
    private static bool launching, between, capturedFight;
    private static int index;
    private static bool previousBackground;
    private static double deadline, nextSample;
    [Serializable] private sealed class Series
    {
        public string version, label, unity, device, graphics, startedUtc, error, gameplayAssembly;
        public int expectedTrials;
        public bool complete;
        public List<string> roundLayouts = new List<string>();
        public List<BoundaryDuelProbe.Round> rounds = new List<BoundaryDuelProbe.Round>();
    }
    private static Series series;

    static BoundaryDuelSeriesEditor()
    {
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                if (series != null) Application.runInBackground = previousBackground;
                BoundaryDuelProbe.Clear();
                SessionState.EraseString(ModeKey);
                series = null;
            }
        };
    }

    [MenuItem(BaseMenu + "Run City Duel Series")]
    public static void RunCandidate() => StartSeries("candidate");

    [MenuItem(BaseMenu + "Run Floor Comparison")]
    public static void RunFloorComparison() => StartSeries(FloorComparison);

    [MenuItem(FloorMenu)]
    private static void TogglePracticeFloor()
    {
        bool enabled = !SessionState.GetBool(ManualFloorKey, false);
        if (enabled) SessionState.SetBool("Entropy.TransitCourt.Requested", false);
        SessionState.SetBool(ManualFloorKey, enabled);
        Menu.SetChecked(FloorMenu, enabled);
        if (!enabled) RemoveManualFloor();
    }

    [MenuItem(FloorMenu, true)]
    private static bool ValidatePracticeFloor()
    {
        Menu.SetChecked(FloorMenu, SessionState.GetBool(ManualFloorKey, false));
        return SessionState.GetString(ModeKey, "").Length == 0 &&
            (!EditorApplication.isPlaying || (GameManager.I != null && GameManager.I.State == GameManager.GameState.Menu));
    }

    [MenuItem(BaseMenu + "Run Baseline City Duel Series")]
    public static void RunBaseline() => StartSeries("baseline");

    [MenuItem(BaseMenu + "Open Baseline Project and Run Series...")]
    private static void OpenBaseline()
    {
        string folder = EditorUtility.OpenFolderPanel("Choose the original project with the matching duel probe", "", "");
        if (string.IsNullOrEmpty(folder)) return;
        if (!File.Exists(Path.Combine(folder, "Assets/Editor/BoundaryDuelSeriesEditor.cs")))
            throw new InvalidOperationException("The selected project has no City Duel Series probe.");
        if (Path.GetFullPath(folder) == Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)))
            throw new InvalidOperationException("Choose the separate baseline copy.");
        if (folder.Contains("\"")) throw new InvalidOperationException("Use a project path without quotation marks.");
        string log = Path.Combine(folder, "city-duels-editor.log");
        string executable = EditorApplication.applicationPath;
        if (Directory.Exists(executable)) executable = Path.Combine(executable, "Contents/MacOS/Unity");
        System.Diagnostics.Process.Start(executable,
            "-projectPath \"" + folder + "\" -executeMethod BoundaryDuelSeriesEditor.RunBaseline -logFile \"" + log + "\"");
    }

    private static void StartSeries(string label)
    {
        if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new InvalidOperationException("City Duel Series requires a graphical Unity Editor.");
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[City Duels] Start the series outside Play mode.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        string folder = Path.Combine(Path.GetTempPath(), "entropy-city-duels");
        Directory.CreateDirectory(folder);
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        SessionState.SetString(OutputKey, Path.Combine(folder, label + "-" + stamp + ".json"));
        SessionState.SetString(ModeKey, label);
        EditorApplication.isPlaying = true;
    }

    private static void Update()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
        string label = SessionState.GetString(ModeKey, "");
        if (label.Length == 0)
        {
            if (SessionState.GetBool(ManualFloorKey, false) && !SessionState.GetBool("Entropy.TransitCourt.Requested", false) &&
                !CityPlaytestRunner.TestsRunning)
                UpdatePracticeFloor();
            return;
        }
        try { Tick(label); }
        catch (Exception ex)
        {
            if (series != null) series.error = ex.ToString();
            Debug.LogError("[City Duels] Series stopped: " + ex);
            Finish();
        }
    }

    private static void UpdatePracticeFloor()
    {
        var game = GameManager.I;
        var match = BoundaryMatchController.Instance;
        if (game == null || !game.IsPracticeMode || match == null || !match.isServer || !BoundarySkyline.Enabled)
        {
            RemoveManualFloor();
            return;
        }
        if (manualFloor || game.State != GameManager.GameState.Playing ||
            EditorApplication.timeSinceStartup < nextFloorCheck) return;
        nextFloorCheck = EditorApplication.timeSinceStartup + 0.25;
        manualFloor = AddTrialFloor(match);
    }

    private static void RemoveManualFloor()
    {
        if (!manualFloor) return;
        manualFloor.SetActive(false);
        UnityEngine.Object.Destroy(manualFloor);
        manualFloor = null;
    }

    private static void Tick(string label)
    {
        double now = EditorApplication.timeSinceStartup;
        bool compareFloors = label == FloorComparison;
        if (series == null)
        {
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            series = new Series { version = "duel-v1", label = label, expectedTrials = BoundaryDuelProbe.Seeds.Length * (compareFloors ? 2 : 1), unity = Application.unityVersion,
                device = SystemInfo.graphicsDeviceName, graphics = SystemInfo.graphicsDeviceType.ToString(),
                gameplayAssembly = typeof(BoundaryCpuController).Module.ModuleVersionId.ToString(),
                startedUtc = DateTime.UtcNow.ToString("O") };
            index = 0;
            between = launching = false;
            deadline = now + 100;
            Debug.Log("[City Duels] Starting " + label + " | " + SessionState.GetString(OutputKey,""));
        }
        if (now > deadline && !BoundaryDuelProbe.Running)
            throw new TimeoutException("Boot, menu, network spawn or cleanup did not finish before its deadline.");
        int scenario = compareFloors ? index / 2 : index;
        // Swap first/second within alternate pairs to balance cold-menu and ordering effects.
        bool useFloor = compareFloors && ((index % 2) != (scenario % 2));
        string layout = useFloor ? "continuous-floor" : "open-city";
        var game = GameManager.I;
        if (game == null || LoadoutManager.I == null) return;
        if (between && game.State == GameManager.GameState.Menu)
        {
            between = false;
            launching = false;
        }
        if (between) return;
        if (game.State == GameManager.GameState.Menu && !launching)
        {
            BoundaryDuelProbe.Prepare(scenario);
            UnityEngine.Random.InitState(BoundaryDuelProbe.Seeds[scenario]);
            LoadoutManager.I.Clear();
            foreach (var id in BoundaryDuelProbe.PlayerKit) LoadoutManager.I.Toggle(id);
            launching = true;
            deadline = now + 90;
            game.PlayCpuPractice();
            return;
        }
        if (!BoundaryDuelProbe.Running && game.State == GameManager.GameState.Playing && game.IsCpuPractice)
        {
            if (now < nextSample) return;
            nextSample = now + 0.1;
            human = cpu = null;
            foreach (var move in UnityEngine.Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
            {
                if (move.IsCpuControlled && !move.IsPracticeDummy) cpu = move;
                else if (move.isOwner && move.isServer) human = move;
            }
            if (!human || !cpu || !BoundaryMatchController.Instance ||
                BoundaryMatchController.Instance.Phase == BoundaryPhase.Waiting) return;
            if (!human.IsPracticeAutopilot && !BoundaryCpuController.CreatePracticeAutopilot(human,cpu)) return;
            if (useFloor) AddTrialFloor(BoundaryMatchController.Instance);
            BoundaryDuelProbe.Begin(human.GetComponent<BoundaryPlayerState>(), cpu.GetComponent<BoundaryPlayerState>());
            capturedFight = false;
            Capture("opening", scenario, compareFloors ? layout : "");
            Debug.Log($"[City Duels] Round {index + 1} started: {BoundaryDuelProbe.Routes[scenario]} ({layout})");
            return;
        }
        if (!BoundaryDuelProbe.Running) return;
        bool over = game.State == GameManager.GameState.GameOver;
        if (now < nextSample && !over) return;
        nextSample = now + 0.1;
        BoundaryDuelProbe.Sample();
        var round = BoundaryDuelProbe.Current;
        if (!capturedFight && round.firstHit >= 0 && !over)
        {
            Capture("contact", scenario, compareFloors ? layout : "");
            capturedFight = true;
        }
        if (!over && round.seconds < BoundaryDuelProbe.Limit) return;
        round.winner = over ? game.lastMatchResult == GameManager.MatchResult.Win ? "Player" : "CPU" : "None";
        round.result = over ? game.lastEndReason : "Time limit";
        Debug.Log("[City Duels] Round complete: " + JsonUtility.ToJson(round));
        series.rounds.Add(round);
        series.roundLayouts.Add(layout);
        Save();
        BoundaryDuelProbe.Clear();
        if (++index == series.expectedTrials)
        {
            series.complete = true;
            Debug.Log("[City Duels] Complete | " + SessionState.GetString(OutputKey,""));
            Finish();
            return;
        }
        between = true;
        deadline = now + 45;
        if (!over) game.DisconnectToMenu();
    }

    private static void Finish()
    {
        Save();
        SessionState.EraseString(ModeKey);
        BoundaryDuelProbe.Clear();
        EditorApplication.isPlaying = false;
    }

    // A local-host experiment. Scene unload removes the plate between every duel.
    // The solid ground is outside fracture registration, so abilities still affect
    // the same authored facades, gates and bridges in both arms of the comparison.
    private static GameObject AddTrialFloor(BoundaryMatchController match)
    {
        if (!BoundarySkyline.Enabled || !match.isServer || !GameManager.I.IsPracticeMode)
            throw new InvalidOperationException("The test floor requires locally hosted city practice.");
        BoundarySkyline skyline = null;
        foreach (var root in match.gameObject.scene.GetRootGameObjects())
            if (root.TryGetComponent(out skyline)) break;
        if (skyline == null) throw new InvalidOperationException("The trial arena has no generated city.");

        var existing = skyline.transform.Find(FloorName);
        if (existing && existing.gameObject.activeSelf) return existing.gameObject;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = FloorName;
        floor.transform.SetParent(skyline.transform, false);
        floor.transform.localPosition = Vector3.up * (FloorSurfaceY - 0.25f);
        floor.transform.localScale = new Vector3(2f * FloorRadius, 0.25f, 2f * FloorRadius);
        floor.layer = 3;
        floor.tag = "Wall";
        // A CapsuleCollider would become hundreds of units tall at this aspect ratio.
        var capsule = floor.GetComponent<Collider>();
        capsule.enabled = false;
        UnityEngine.Object.Destroy(capsule);
        var surface = floor.AddComponent<MeshCollider>();
        surface.sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;
        var renderer = floor.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial;
        var colors = new MaterialPropertyBlock();
        colors.SetColor("_BaseColor", new Color(0.20f, 0.31f, 0.39f));
        renderer.SetPropertyBlock(colors);
        Physics.SyncTransforms();
        var top = skyline.transform.TransformPoint(0f, FloorSurfaceY, 0f);
        if (!surface.Raycast(new Ray(top + Vector3.up, Vector3.down), out var hit, 2f) ||
            Mathf.Abs(hit.point.y - top.y) > 0.05f)
            throw new InvalidOperationException("The test floor must support the city at its specified elevation.");
        for (int i = 0; i < 12; i++)
        {
            Vector3 radial = Quaternion.Euler(0f, 30f * i, 0f) * Vector3.right;
            if (!surface.Raycast(new Ray(top + radial * (FloorRadius - 6f) + Vector3.up, Vector3.down), out _, 2f) ||
                surface.Raycast(new Ray(top + radial * (FloorRadius + 1f) + Vector3.up, Vector3.down), out _, 2f))
                throw new InvalidOperationException("The test floor must catch falls inside its rim and leave the perimeter open.");
        }
        return floor;
    }

    private static void Capture(string moment, int scenario, string layout)
    {
        string json = SessionState.GetString(OutputKey, "");
        string layoutSuffix = string.IsNullOrEmpty(layout) ? "" : "-" + layout;
        string shot = Path.GetFileNameWithoutExtension(json) + layoutSuffix + "-" + BoundaryDuelProbe.Seeds[scenario] + "-" + moment + ".png";
        ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(json), shot));
    }

    private static void Save()
    {
        if (series != null) File.WriteAllText(SessionState.GetString(OutputKey,""), JsonUtility.ToJson(series,true));
    }
}
#endif
