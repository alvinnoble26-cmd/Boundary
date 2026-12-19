using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class RepelAbilityTests
{
    [Test]
    public void UsesHalfSecondBuildUp()
    {
        Assert.AreEqual(0.5f, RepelThrow.BuildUpSeconds, 0.001f);
    }

    [Test]
    public void EffectRadiusRemainsAtTheFullFieldRange()
    {
        Assert.AreEqual(220f, RepelThrow.EffectRadius, 0.001f);
    }

    [Test]
    public void RepelPrefabUsesSixtyTimesPlayerForceMultiplier()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Items/Models & Prefabs/GameElements/Repel.prefab");
        Assert.IsNotNull(prefab);

        SerializedObject forceField = new SerializedObject(prefab.GetComponent<ForceField>());
        Assert.AreEqual(60f,
            forceField.FindProperty("playerForceMultiplier").floatValue, 0.001f);
    }
}
