using System.Collections;
using System.Collections.Generic;
using PurrNet;
using UnityEngine;

/// <summary>
/// Projectile motion is simulated only by the dedicated server. Clients keep
/// the replicated Rigidbody kinematic while NetworkTransform applies the
/// server's position, but projectile trigger/force scripts can still run.
/// </summary>
public class NetworkProjectilePhysics : MonoBehaviour
{
    private static readonly List<NetworkProjectilePhysics> ActiveProjectiles =
        new List<NetworkProjectilePhysics>();
    private Rigidbody body;
    private bool blackHoleProjectile;
    private bool gravityFreeProjectile;
    private BlackHoleKill cityBlackHole;
    private bool reflected;
    internal BoundaryPlayerState ColiseumCaster => cityBlackHole != null ? cityBlackHole.CityCaster : null;
    public bool IsCityBlackHole => cityBlackHole != null;

    internal static bool SingularityAt(Vector3 point, UnityEngine.SceneManagement.Scene scene, float radius=3f)
    {
        foreach (var projectile in ActiveProjectiles)
        {
            if (projectile == null || projectile.ColiseumCaster == null || projectile.gameObject.scene != scene) continue;
            if ((projectile.transform.position - point).sqrMagnitude <= radius * radius) return true;
        }
        return false;
    }

    internal static void ClearFighterOrbs(BoundaryPlayerState fighter)
    {
        for(int i=ActiveProjectiles.Count-1;i>=0;i--)
        {
            var projectile=ActiveProjectiles[i];
            if (projectile!=null && projectile.ColiseumCaster==fighter && projectile.cityBlackHole!=null)
                projectile.cityBlackHole.EndFlight();
        }
    }

#if UNITY_EDITOR
    internal static bool MeasureEditorAllocations;
    internal static int EditorAllocationSamples;
    internal static long EditorPeakAllocationBytes;
    private static int editorAllocationFrame = -1;
    private static long editorFrameAllocationBytes;
#endif

    private void FixedUpdate()
    {
#if UNITY_EDITOR
        if (MeasureEditorAllocations && cityBlackHole && body && !body.isKinematic)
        {
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            UpdateProjectile();
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            int frame = Time.frameCount;
            if (editorAllocationFrame != frame || EditorAllocationSamples == 0)
            {
                editorAllocationFrame = frame;
                editorFrameAllocationBytes = 0;
            }
            editorFrameAllocationBytes += bytes;
            EditorPeakAllocationBytes = System.Math.Max(EditorPeakAllocationBytes, editorFrameAllocationBytes);
            EditorAllocationSamples++;
            return;
        }
#endif
        UpdateProjectile();
    }

    private void UpdateProjectile()
    {
        if (!BoundarySkyline.Enabled || cityBlackHole==null || body==null || body.isKinematic) return;
        if (ColiseumCaster && BoundaryMatchController.Instance)
            BoundaryMatchController.Instance.StarImpulse(ColiseumCaster,body.position,Vector3.up,0,7,-35f*Time.fixedDeltaTime,true);
        var velocity=body.linearVelocity;
        if (velocity.sqrMagnitude<0.001f) return;

        if (PlayerAbilities.CityBaseBlocksShot(body.position,body.position+velocity*Time.fixedDeltaTime))
        {
            cityBlackHole.EndFlight();
            return;
        }
        if (reflected || !CityCombatImpact.TryReflect(cityBlackHole.CityCaster,body.position,velocity,
            velocity.magnitude*Time.fixedDeltaTime,out var by,out var pivot,out var outgoing)) return;
        reflected=true;
        body.position=pivot;
        body.linearVelocity=outgoing;
        cityBlackHole.ReflectFrom(by);
        BoundaryMatchController.Instance?.AwardControl(by,DomainOverthrowRules.ClashAward);
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        cityBlackHole=GetComponentInChildren<BlackHoleKill>(true);
        bool blackHoleKillProjectile = cityBlackHole != null;
        bool blackCubeProjectile = GetComponentInChildren<BlackCubeKill>(true) != null;
        bool forceFieldOrb = GetComponentInChildren<ForceField>(true) != null;
        gravityFreeProjectile = blackHoleKillProjectile || forceFieldOrb;
        blackHoleProjectile = blackHoleKillProjectile || blackCubeProjectile;
        if (body != null)
        {
            // Network-spawned client copies must never get a speculative local
            // gravity step. Server-spawned copies are enabled immediately.
            bool server = NetworkManager.main != null && NetworkManager.main.isServer;
            SetServerSimulation(server);
        }

        // The root collider gives the projectile world collision, but it must
        // not physically shove a player Rigidbody. BlackHoleKill uses a
        // separate child trigger, so ignoring only these solid-collider pairs
        // preserves elimination detection.
        Collider[] projectileColliders = GetComponents<Collider>();
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        foreach (Collider projectileCollider in projectileColliders)
        {
            if (projectileCollider == null || projectileCollider.isTrigger)
                continue;

            foreach (PlayerMovement player in players)
            {
                if (player == null)
                    continue;

                Collider[] playerColliders = player.GetComponentsInChildren<Collider>(true);
                foreach (Collider playerCollider in playerColliders)
                {
                    if (playerCollider != null)
                        Physics.IgnoreCollision(projectileCollider, playerCollider, true);
                }
            }
        }
    }

    private void OnEnable()
    {
        if (!ActiveProjectiles.Contains(this))
            ActiveProjectiles.Add(this);
    }

    private void OnDisable()
    {
        ActiveProjectiles.Remove(this);
    }

    internal static void ServerClearBlackHoles(UnityEngine.SceneManagement.Scene scene)
    {
        for (int index = ActiveProjectiles.Count - 1; index >= 0; index--)
        {
            NetworkProjectilePhysics shot = ActiveProjectiles[index];
            if (shot == null || !shot.IsCityBlackHole || shot.gameObject.scene != scene) continue;
            if (shot.TryGetComponent(out NetworkIdentity identity) && identity.isServer && identity.isSpawned)
                identity.Despawn();
        }
    }

    public static int ServerApplyBlackHoleGravity(Vector3 center, float radius, float acceleration)
    {
        NetworkManager net = NetworkManager.main;
        if (net == null || !net.isServer || radius <= 0f || acceleration <= 0f)
            return 0;

        int affected = 0;
        for (int index = ActiveProjectiles.Count - 1; index >= 0; index--)
        {
            NetworkProjectilePhysics projectile = ActiveProjectiles[index];
            if (projectile == null)
            {
                ActiveProjectiles.RemoveAt(index);
                continue;
            }
            if (!projectile.blackHoleProjectile || projectile.body == null)
                continue;

            Vector3 delta = center - projectile.body.worldCenterOfMass;
            float distance = delta.magnitude;
            if (distance <= 0.05f || distance >= radius)
                continue;

            projectile.SetServerSimulation(true);
            projectile.body.WakeUp();
            projectile.body.AddForce(delta.normalized * acceleration *
                Mathf.Clamp01(1f - distance / radius), ForceMode.Acceleration);
            affected++;
        }

        return affected;
    }

    private IEnumerator Start()
    {
        NetworkManager net = null;
        while (net == null)
        {
            net = NetworkManager.main;
            yield return null;
        }

        if (net.isServer)
        {
            SetServerSimulation(true);
            yield break;
        }

        if (body == null)
            yield break;

        SetServerSimulation(false);
    }

    public void PrepareForServerLaunch()
    {
        NetworkManager net = NetworkManager.main;
        if (net == null || !net.isServer)
            return;

        SetServerSimulation(true);
    }

    private void SetServerSimulation(bool simulate)
    {
        if (body == null)
            return;

        // Awake and Start can both configure a client replica. Unity rejects
        // velocity writes once the first call has made the body kinematic.
        if (!simulate && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        body.isKinematic = !simulate;
        // Force-field orbs and Black Hole projectiles are gravity-free. This
        // is applied on the server, which is its sole physics authority;
        // client replicas stay kinematic and receive the server trajectory.
        body.useGravity = !gravityFreeProjectile;
        body.collisionDetectionMode = simulate
            ? CollisionDetectionMode.ContinuousDynamic
            : CollisionDetectionMode.ContinuousSpeculative;
        body.interpolation = simulate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
    }
}
