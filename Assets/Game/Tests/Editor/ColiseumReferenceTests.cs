#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class ColiseumReferenceTests
{
    [Test]
    public void BootMenuGameAndTheirPrefabsResolve()
    {
        var scenes = new[] { "Boot", "Menu", "Game" }.Select(name => "Assets/Game/Scenes/" + name + ".unity").ToArray();
        var missing = new List<string>();
        foreach (string path in scenes)
        {
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try { foreach (var root in scene.GetRootGameObjects()) Inspect(root, path, missing); }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        var prefabs = AssetDatabase.GetDependencies(scenes, true).Where(path => path.EndsWith(".prefab")).ToArray();
        Assert.IsNotEmpty(prefabs);
        foreach (var path in prefabs) Inspect(AssetDatabase.LoadAssetAtPath<GameObject>(path), path, missing);
        Debug.Log("[Overthrow QA] Checked 3 scenes and " + prefabs.Length + " prefab dependencies");
        Assert.IsEmpty(missing, string.Join("\n", missing));
    }

    private static void Inspect(GameObject root, string path, List<string> missing)
    {
        foreach (var node in root.GetComponentsInChildren<Transform>(true))
        {
            if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject) > 0)
                missing.Add(path + " / " + node.name + " has a missing script");
            foreach (var component in node.GetComponents<Component>())
            {
                if (component == null) continue;
                using (var serialized = new SerializedObject(component))
                {
                    var field = serialized.GetIterator();
                    while (field.Next(true))
                        if (field.propertyType == SerializedPropertyType.ObjectReference && field.objectReferenceValue == null &&
                            field.objectReferenceInstanceIDValue != 0)
                            missing.Add(path + " / " + node.name + " / " + component.GetType().Name + "." + field.propertyPath);
                }
            }
        }
    }
}
#endif
