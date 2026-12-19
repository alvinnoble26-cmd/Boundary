#if UNITY_EDITOR
using PurrNet;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class BoundaryTransitCourtEditor
{
    internal const string RequestKey = "Entropy.TransitCourt.Requested";
    internal const string CourtName = "Transit Court";
    private const string MenuPath = "Entropy/Practice Autopilot/Use Transit Court in Practice";
    private const string FloorKey = "Entropy.DuelSeries.ManualFloor";
    private const string SeriesKey = "Entropy.DuelSeries.Mode";
    private static int installedScene = -1;
    private static Material[] finishes;

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        bool on = !SessionState.GetBool(RequestKey, false);
        SessionState.SetBool(RequestKey, on);
        if (on) SessionState.SetBool(FloorKey, false);
        Menu.SetChecked(MenuPath, on);
    }

    [MenuItem(MenuPath, true)]
    private static bool Validate()
    {
        Menu.SetChecked(MenuPath, SessionState.GetBool(RequestKey, false));
        return SessionState.GetString(SeriesKey, "").Length == 0 &&
            (!EditorApplication.isPlaying || SceneManager.GetActiveScene().name != "Game");
    }

    static BoundaryTransitCourtEditor() => Listen();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Listen()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        SceneManager.sceneUnloaded -= SceneUnloaded;
        SceneManager.sceneUnloaded += SceneUnloaded;
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Game" || !BoundarySkyline.Enabled || installedScene == scene.handle ||
            !SessionState.GetBool(RequestKey, false) || SessionState.GetString(SeriesKey, "").Length != 0)
            return;
        if (CityPlaytestRunner.TestsRunning && SessionState.GetInt("Entropy.TransitCourt.Tests.Previous", -1) == -1) return;
        var game = GameManager.I;
        var host = NetworkManager.main;
        if (game == null || !game.IsPracticeMode || host == null || !host.isServer || !host.isClient) return;

        // Both sceneLoaded callbacks can run first. Install is idempotent and leaves
        // the normal host's physics, death plane, fracture pool and match director intact.
        BoundarySkyline.Install(scene);
        BoundarySkyline skyline = null;
        Transform spawns = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.TryGetComponent(out BoundarySkyline found)) skyline = found;
            if (root.name == "Spawn Points") spawns = root.transform;
        }
        if (skyline == null || spawns == null) return;
        installedScene = scene.handle;
        skyline.PracticeRecoveryPad = new Vector3(-16.5f, PlayerMovement.StandingCenterHeight + 0.15f, 0f);
        foreach (Transform group in skyline.transform)
        {
            // Sectors and transit each own their colliders AND their batched artwork.
            // Keep the inactive debris pool so court cover can still fracture normally.
            if (group.name != "Stasis debris pool" && group.GetComponentInChildren<Collider>(true) != null)
                group.gameObject.SetActive(false);
        }
        skyline.GetComponent<AlienTransit>().enabled = false;
        var court = new GameObject(CourtName).transform;
        court.SetParent(skyline.transform, false);
        BuildCourt(court, skyline.GetComponent<CityFractureWorld>());

        // The Playground dummy already uses the west recovery pad. Give both
        // possible human markers the opposite pad, even if their ordering changes.
        foreach (Transform marker in spawns)
        {
            bool cpu = marker.CompareTag("CpuSpawnPoint");
            if (!cpu && !marker.CompareTag("SpawnPoint")) continue;
            bool east = cpu || game.IsPlayground;
            marker.SetPositionAndRotation(new Vector3(east ? 16.5f : -16.5f,
                PlayerMovement.StandingCenterHeight + 0.15f, 0f),
                Quaternion.LookRotation(east ? Vector3.left : Vector3.right));
        }
        Physics.SyncTransforms();
        Debug.Log("[Transit Court] Local practice loaded the 52 x 36 court.");
    }

    private static void SceneUnloaded(Scene scene)
    {
        if (scene.handle != installedScene) return;
        installedScene = -1;
        if (finishes == null) return;
        foreach (Material material in finishes)
        {
            if (Application.isPlaying) Object.Destroy(material);
            else Object.DestroyImmediate(material);
        }
        finishes = null;
    }

    private static void BuildCourt(Transform court, CityFractureWorld fracture)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        Material Finish(string name, Color color, float glow = 0f)
        {
            var mat = new Material(shader) { name = name, enableInstancing = true };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.32f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * glow);
            return mat;
        }
        var deck = Finish("Transit deck", new Color(0.21f, 0.29f, 0.39f), 0.18f);
        var metal = Finish("Ramp titanium", new Color(0.40f, 0.49f, 0.54f), 0.21f);
        var cyan = Finish("Cyan platform marking", new Color(0.05f, 0.82f, 0.98f), 1.65f);
        var amber = Finish("Amber platform marking", new Color(1f, 0.46f, 0.09f), 1.55f);
        var cover = Finish("Fracture panels", new Color(0.46f, 0.27f, 0.47f), 0.35f);
        finishes = new[] { deck, metal, cyan, amber, cover };
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        GameObject Box(string name, Vector3 position, Vector3 size, Material finish, bool solid)
        {
            var part = new GameObject(name);
            part.transform.SetParent(court, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.AddComponent<MeshFilter>().sharedMesh = cube;
            part.AddComponent<MeshRenderer>().sharedMaterial = finish;
            if (solid)
            {
                part.layer = 3; // Ground layer used by the player prefab.
                part.tag = "Wall";
                part.AddComponent<BoxCollider>();
            }
            return part;
        }

        Box("Transit deck", new Vector3(0, -0.5f, 0), new Vector3(52, 1, 36), deck, true);
        Box("Upper platform", new Vector3(0, 2.76f, 9), new Vector3(8, 0.48f, 6), metal, true);
        for (int side = -1; side <= 1; side += 2)
        {
            Material line = side < 0 ? cyan : amber;
            Vector3 low = new Vector3(side * 15, 0, 9);
            Vector3 high = new Vector3(side * 4, 3, 9);
            Vector3 tangent = (high - low) * -side;
            Quaternion slope = Quaternion.FromToRotation(Vector3.right, tangent.normalized);
            Vector3 mid = (low + high) * 0.5f;
            var ramp = Box(side < 0 ? "West ramp" : "East ramp",
                mid - slope * Vector3.up * 0.24f, new Vector3(tangent.magnitude, 0.48f, 6), metal, true);
            ramp.transform.localRotation = slope;
            for (int rail = -1; rail <= 1; rail += 2)
            {
                var marking = Box("Ramp edge light", mid + slope * Vector3.up * 0.015f +
                    Vector3.forward * rail * 2.84f, new Vector3(tangent.magnitude, 0.03f, 0.10f), line, false);
                marking.transform.localRotation = slope;
            }
            Box("Boarding line", new Vector3(side * 19, 0.012f, 0), new Vector3(0.24f, 0.024f, 10), line, false);
            Box("End warning light", new Vector3(side * 25.8f, 0.012f, 0), new Vector3(0.14f, 0.024f, 35.6f), line, false);
            for (int band = -1; band <= 1; band += 2)
            {
                Box("Side warning light", new Vector3(side * 13, 0.012f, band * 17.8f),
                    new Vector3(25.6f, 0.024f, 0.14f), line, false);
                Box("Lane guide", new Vector3(side * 12, 0.012f, band * 3.1f),
                    new Vector3(12, 0.024f, 0.10f), line, false);
            }
        }

        // A single flanking cover bank leaves the central firing lane open.
        // Each colored panel is the visual and collider used by the normal city fracture system.
        for (int i = -1; i <= 1; i++)
        {
            var panel = Box("Breakable barrier " + (i + 2), new Vector3(i * 2.3f, 1.25f, -7),
                new Vector3(2.25f, 2.5f, 0.75f), cover, true);
            fracture.RegisterPanel(0, panel.GetComponent<BoxCollider>(), panel.GetComponent<Renderer>());
        }
    }
}
#endif
