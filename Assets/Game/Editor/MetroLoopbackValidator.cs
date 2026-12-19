#if UNITY_EDITOR_OSX
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class MetroLoopbackValidator
{
    private const string MenuPath="Boundary/Validate Two-Player Mac Loopback";
    private const string BuildPath="/tmp/boundary-mac-validation/Boundary.app";
    private static Process running;

    [MenuItem(MenuPath,true)]
    private static bool Available() => !EditorApplication.isPlayingOrWillChangePlaymode && running==null && Directory.Exists(BuildPath);

    [MenuItem(MenuPath)]
    private static void Run()
    {
        var info=new ProcessStartInfo("/usr/bin/python3","tools/test-metro-loopback.py "+BuildPath)
        {
            WorkingDirectory=Path.GetDirectoryName(Application.dataPath),
            UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true
        };
        running=Process.Start(info);
        var output=running.StandardOutput.ReadToEndAsync();
        var errors=running.StandardError.ReadToEndAsync();
        UnityEngine.Debug.Log("[Metro loopback] Starting local two-player validation.");
        EditorApplication.update+=Poll;
        void Poll()
        {
            if (running==null || !running.HasExited || !output.IsCompleted || !errors.IsCompleted) return;
            EditorApplication.update-=Poll;
            bool ok=running.ExitCode==0;
            running.Dispose();
            running=null;
            string message=output.Result+errors.Result;
            if (ok) UnityEngine.Debug.Log("[Metro loopback] "+message);
            else UnityEngine.Debug.LogError("[Metro loopback] "+message);
        }
    }
}
#endif
