using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BlackHoleProjectileTests
{
    [Test]
    public void BlackHoleGravityPolicyIsDedicatedFromBlackCubePolicy()
    {
        string source = System.IO.File.ReadAllText(
            "Assets/Game/Scripts/Abilities/NetworkProjectilePhysics.cs");

        StringAssert.Contains("gravityFreeProjectile = blackHoleKillProjectile || forceFieldOrb;", source);
        StringAssert.Contains("blackHoleProjectile = blackHoleKillProjectile || blackCubeProjectile;", source);
        StringAssert.Contains("body.useGravity = !gravityFreeProjectile;", source);
    }

    [UnityTest]
    public IEnumerator ExpiryImplodesOnceAndAdministrativeRemovalStaysSilent()
    {
        if (Application.isBatchMode) Assert.Ignore("Implosion presentation needs a graphical client.");
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        yield return new EnterPlayMode();
        Vector3 position = new Vector3(-5200f, 1800f, 3170f);
        var removed = CreateHole(position, 10f);
        yield return null;
        Object.Destroy(removed);
        yield return null;
        Assert.That(ImplosionsAt(position), Is.Zero);

        var expired = CreateHole(position, 0.05f);
        float deadline = Time.realtimeSinceStartup + 4f;
        while (expired != null && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(expired == null, Is.True, "The ordinary lifetime elapsed.");
        Assert.That(ImplosionsAt(position), Is.EqualTo(1), "One real ending created one local effect.");
    }

    [UnityTearDown]
    public IEnumerator LeavePlayMode()
    {
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    private static GameObject CreateHole(Vector3 at, float seconds)
    {
        var hole = new GameObject("Black hole lifecycle probe");
        hole.transform.position = at;
        var serialized = new SerializedObject(hole.AddComponent<BlackHoleKill>());
        serialized.FindProperty("lifetimeSeconds").floatValue = seconds;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return hole;
    }

    private static int ImplosionsAt(Vector3 position) =>
        Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Count(t => t.name == "Black Hole Implosion" && t.position == position);

#if !BOUNDARY_LEGACY_STADIUM
    [UnityTest]
    public IEnumerator ClippedMuzzleProtectsOnlyTheOriginalShooterUntilClearOrReflected()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        Vector3 position = new Vector3(-5200f, 1800f, 3170f);
        var shooter = new GameObject("Launch clearance shooter", typeof(CapsuleCollider),
            typeof(Rigidbody), typeof(BoundaryPlayerState));
        shooter.transform.position = position;
        var movement = shooter.GetComponent<PlayerMovement>();
        movement.enabled = false;
        shooter.GetComponent<Rigidbody>().isKinematic = true;
        var owner = shooter.GetComponent<BoundaryPlayerState>();
        var defender = new GameObject("Defender", typeof(BoundaryPlayerState)).GetComponent<BoundaryPlayerState>();
        defender.GetComponent<PlayerMovement>().enabled = false;
        defender.GetComponent<Rigidbody>().isKinematic = true;
        var orb = CreateHole(position + Vector3.forward * 0.4f, 20f);
        orb.AddComponent<SphereCollider>().isTrigger = true;
        var hole = orb.GetComponent<BlackHoleKill>();
        Physics.SyncTransforms();
        hole.Init(movement);
        Assert.IsTrue(hole.ProtectsLaunchOwner(owner));
        Assert.IsFalse(hole.ProtectsLaunchOwner(defender));
        yield return NextPhysicsStep();
        Assert.IsTrue(hole.ProtectsLaunchOwner(owner), "An orb wedged at the muzzle is still protected.");

        orb.transform.position = position + Vector3.forward * 4;
        Physics.SyncTransforms();
        Assert.IsFalse(BlackHoleKill.TouchesShooter(orb.transform.position, 0.5f,
            shooter.GetComponentsInChildren<Collider>()), "The separated hit volumes must have a measurable gap.");
        yield return NextPhysicsStep();
        Assert.IsFalse(hole.ProtectsLaunchOwner(owner), "The server-side clearance check ran while the orb was clear.");
        orb.transform.position = position;
        Physics.SyncTransforms();
        yield return NextPhysicsStep();
        Assert.IsFalse(hole.ProtectsLaunchOwner(owner), "Returning to the orb must be dangerous.");
        hole.Init(movement);
        Assert.IsTrue(hole.ProtectsLaunchOwner(owner));
        hole.ReflectFrom(defender);
        Assert.IsFalse(hole.ProtectsLaunchOwner(owner), "Reflection immediately permits a return hit.");
        Assert.AreSame(defender, hole.CityCaster);
        Object.Destroy(orb);
        Object.Destroy(shooter);
        Object.Destroy(defender.gameObject);
    }

    private static IEnumerator NextPhysicsStep()
    {
        double previous = Time.fixedTimeAsDouble;
        double deadline = Time.realtimeSinceStartupAsDouble + 3;
        while (Time.fixedTimeAsDouble <= previous && Time.realtimeSinceStartupAsDouble < deadline)
            yield return null;
        Assert.That(Time.fixedTimeAsDouble, Is.GreaterThan(previous), "Unity must run a fixed step at this position.");
    }
#endif

    [Test]
    public void CloseCoreStaysSmallOnScreenAndRegainsItsAuthoredSizeAtRange()
    {
        Assert.That(BlackHoleKill.ViewCoreScale(0.1f), Is.Zero);
        foreach (float depth in new[] { 0.2f, 0.5f, 1f, 2.5f, 4f })
            Assert.That(BlackHoleKill.ViewCoreScale(depth) / depth, Is.LessThan(0.23f));
        Assert.That(BlackHoleKill.ViewCoreScale(5f), Is.EqualTo(1f));
    }
}
