using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

// Use the same Unity runner for the short combat pass and the full regression.
// Several tests enter Play Mode, so re-register the result writer after reload.
[InitializeOnLoad]
internal sealed class CityPlaytestRunner : ICallbacks
{
    private const string ActiveRun = "Boundary.CityPlaytest.Report";
    private const string InTestRun = "Boundary.CityPlaytest.InTestRun";
    internal static bool TestsRunning => SessionState.GetBool(InTestRun, false);
    private static readonly TestRunnerApi Runner;
    private static readonly Func<bool> IsRunActive = (Func<bool>)typeof(TestRunnerApi)
        .GetMethod("IsRunActive", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
        ?.CreateDelegate(typeof(Func<bool>));

    static CityPlaytestRunner()
    {
        Runner = ScriptableObject.CreateInstance<TestRunnerApi>();
        Runner.RegisterCallbacks(new CityPlaytestRunner());
    }

    [MenuItem("Boundary/Playtest/Run All EditMode Tests")]
    private static void RunAll() => StartRun("all", null);

    [MenuItem("Boundary/Playtest/Run Ability Scenarios")]
    private static void RunAbilities() => StartRun("abilities", new[] { "CityPracticeAbilityTests" });

    [MenuItem("Boundary/Playtest/Run Playground Void Test")]
    private static void RunPlaygroundFall() => StartRun("playground-void",
        new[] { "CityPracticeAbilityTests.PlaygroundVoidFallShowsUnrankedLossAndRematchRestartsPlayground" });

    [MenuItem("Boundary/Playtest/Run Transit Court Tests")]
    private static void RunTransitCourt() => StartRun("transit-court", new[] { "BoundaryTransitCourtTests" });

#if !BOUNDARY_LEGACY_STADIUM
    [MenuItem("Boundary/Playtest/Run Coliseum PlayMode Tests")]
    public static void RunColiseum() => StartRun("coliseum", new[] { "ColiseumPlayModeTests" }, TestMode.PlayMode);

    [MenuItem("Boundary/Playtest/Run Coliseum EditMode Tests")]
    public static void RunColiseumRules() => StartRun("coliseum-rules",
        new[] { "ColiseumDeviceTests", "ColiseumHoverBusTests", "ColiseumCpuRouteTests" });

    [MenuItem("Boundary/Playtest/Retest Coliseum Roof")]
    public static void RetestColiseumRoof() => StartRun("coliseum-roof",
        new[] { "ColiseumPlayModeTests.ClimbRoofAndJumpOnMovingCoach" }, TestMode.PlayMode);

    [MenuItem("Boundary/Playtest/Retest Coliseum Express")]
    public static void RetestColiseumExpress() => StartRun("coliseum-express",
        new[] { "ColiseumPlayModeTests.SphereExpressBoardsAndDisembarksAtBothStations" }, TestMode.PlayMode);

    [MenuItem("Boundary/Playtest/Retest Coliseum Skybridge Transfers and Clearances")]
    public static void RetestColiseumConnections() => StartRun("coliseum-connections", new[]
    {
        "ColiseumPlayModeTests.RideInnerLiftAndCrossToSouthCourt",
        "ColiseumPlayModeTests.SouthCourtHasBreakableAlloyAndClearSkybridge",
        "ColiseumPlayModeTests.EverySpokeAtriumAndMonolithHasCameraClearance",
        "ColiseumPlayModeTests.SphereExpressBoardsAndDisembarksAtBothStations"
    }, TestMode.PlayMode);

    [MenuItem("Boundary/Playtest/Retest Coliseum Clearances")]
    public static void RetestColiseumClearances() => StartRun("coliseum-clearance",
        new[] { "ColiseumPlayModeTests.EverySpokeAtriumAndMonolithHasCameraClearance" }, TestMode.PlayMode);

    [MenuItem("Boundary/Playtest/Capture Coliseum Candidate")]
    public static void CaptureColiseum() => StartRun("coliseum-camera",
        new[] { "ColiseumPlayModeTests.CaptureGameCameras" }, TestMode.PlayMode);
#endif

    [MenuItem("Boundary/Playtest/Rerun Failed EditMode Tests")]
    private static void RerunFailures()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string report = ReportPath("all");
        if (!File.Exists(report))
        {
            Debug.Log("[City playtest] Run the full EditMode suite first.");
            return;
        }
        var failed = XDocument.Load(report).Descendants("test-case")
            .Where(test => (string)test.Attribute("result") == "Failed")
            .Select(test => (string)test.Attribute("fullname"))
            .Where(name => !string.IsNullOrEmpty(name)).Distinct().ToArray();
        if (failed.Length == 0)
        {
            Debug.Log("[City playtest] The latest full report has no failed cases.");
            return;
        }
        StartRun("retry", failed);
    }

    private static string ReportPath(string label) =>
        Path.Combine(Path.GetTempPath(), "boundary-playtest-" + label + ".xml");

    private static void StartRun(string label, string[] names, TestMode mode = TestMode.EditMode)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || IsRunActive?.Invoke() == true)
        {
            Debug.LogWarning("[City playtest] A Unity run is already active. Wait for it to finish before starting another.");
            return;
        }
        if (SessionState.GetString(ActiveRun, "").Length != 0)
        {
            Record("INTERRUPTED: report closed before starting " + label);
            SessionState.EraseString(ActiveRun);
            SessionState.EraseBool(InTestRun);
        }
        string path = ReportPath(label);
        File.WriteAllText(Path.ChangeExtension(path, ".progress.log"), "");
        SessionState.SetString(ActiveRun, path);
        Record("REQUESTED " + label);
        var filter = new Filter { testMode = mode, testNames = names };
        try { Runner.Execute(new ExecutionSettings(filter)); }
        catch { SessionState.EraseString(ActiveRun); throw; }
    }

    private static void Record(string line)
    {
        string path = SessionState.GetString(ActiveRun, "");
        if (path.Length != 0)
            File.AppendAllText(Path.ChangeExtension(path, ".progress.log"), $"{DateTime.UtcNow:O} {line}\n");
    }

    public void RunStarted(ITestAdaptor testsToRun)
    {
        SessionState.SetBool(InTestRun, true);
        Record("RUNNING");
    }
    public void TestStarted(ITestAdaptor test)
    {
        if (!test.IsSuite) Record("START " + test.FullName);
    }
    public void TestFinished(ITestResultAdaptor result)
    {
        if (!result.Test.IsSuite) Record($"{result.TestStatus} {result.FullName} {result.Message}");
    }

    public void RunFinished(ITestResultAdaptor result)
    {
        SessionState.EraseBool(InTestRun);
        string path = SessionState.GetString(ActiveRun, "");
        if (string.IsNullOrEmpty(path)) return;
        Record($"DONE {result.PassCount} passed, {result.FailCount} failed");
        SessionState.EraseString(ActiveRun);
        TestRunnerApi.SaveResultToFile(result, path);
        Debug.Log($"[City playtest] {result.PassCount} passed, {result.FailCount} failed. {path}");
    }
}
