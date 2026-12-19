using UnityEditor;
using UnityEngine;

internal static class ColiseumLightingSettingsEditor
{
    private const string AssetPath = "Assets/Game/Resources/" + ColiseumLightingSettings.ResourceKey + ".asset";

    [MenuItem("Boundary/Concentric City/Select lighting settings")]
    private static void SelectSettings()
    {
        var settings = AssetDatabase.LoadAssetAtPath<ColiseumLightingSettings>(AssetPath);
        if (settings == null)
        {
            if (AssetDatabase.LoadMainAssetAtPath(AssetPath))
                throw new System.InvalidOperationException("Another asset occupies " + AssetPath);
            settings = ScriptableObject.CreateInstance<ColiseumLightingSettings>();
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssetIfDirty(settings);
        }
        // Also connect an already-running editor preview which began with temporary defaults.
        if (Application.isPlaying)
            foreach (var atmosphere in Object.FindObjectsByType<ColiseumAtmosphere>(FindObjectsSortMode.None))
                atmosphere.UseEditorSettings(settings);
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
    }
}
