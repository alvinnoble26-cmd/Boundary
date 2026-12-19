using UnityEngine;
using PurrNet;

public class RepelThrow : MonoBehaviour, IAbility
{
    public AbilityId Id => AbilityId.RepelThrow;
    public float CooldownDuration => cooldown;
    public const float BuildUpSeconds = 0.5f;
    public const float EffectRadius = 220f;

    [Header("Projectile Prefab")]
    [SerializeField] private GameObject objectToThrow;

    [Header("Throw Power")]
    [SerializeField] private float throwForce = 30f;
    [SerializeField] private float throwUpwardForce = 0f;
    [SerializeField] private float cooldown = 3f;
    [SerializeField, Min(0.5f)] private float launchHeightAbovePlayerCenter = 1.35f;

    [Header("Repulsion Field Tuning")]
    [SerializeField, Min(0f), Tooltip("Raw push force. Heavier objects receive less movement.")]
    private float repulsionForce = 220f;
    [SerializeField, Min(0f), Tooltip("Maximum response caused by the repulsion pulse.")]
    private float fieldAcceleration = 88f;
    [Header("Projectile Physics Boost")]
    [SerializeField] private float projectileMass = 3f;
    [SerializeField] private float projectileDrag = 0f;
    [SerializeField] private float projectileAngularDrag = 0.05f;
    [SerializeField] private bool useVelocityChange = true;

    private float nextReadyTime;
    private PlayerMovement pm;
    private Transform aimTransform;
    private ThrowPoint throwPoint;

    private void Awake()
    {
        ResolveReferences();
    }

    public void Activate()
    {
        if (!ColiseumMap.Selected && Time.time < nextReadyTime)
            return;

        ResolveReferences();

        if (aimTransform == null || throwPoint == null || objectToThrow == null)
        {
            Debug.LogError(
                $"[{name}] RepelThrow FAILED. " +
                $"aim={(aimTransform ? aimTransform.name : "NULL")} " +
                $"throwPoint={(throwPoint ? throwPoint.name : "NULL")} " +
                $"prefab={(objectToThrow ? objectToThrow.name : "NULL")}");
            return;
        }

        nextReadyTime = Time.time + (BoundarySkyline.Enabled ? PlayerAbilities.MovementCooldown(this,cooldown) : cooldown);
        ThrowOnce(throwPoint.transform.position, GetAimDirection());
    }

    public void ActivateFromNetwork(Vector3 spawnPos, Vector3 dir)
    {
        if (!ColiseumMap.Selected && Time.time < nextReadyTime)
            return;

        nextReadyTime = Time.time + (BoundarySkyline.Enabled ? PlayerAbilities.MovementCooldown(this,cooldown) : cooldown);
        ThrowOnce(spawnPos, dir);
    }

    private void ResolveReferences()
    {
        if (pm == null)
            pm = GetComponentInParent<PlayerMovement>();

        if (aimTransform == null && pm != null)
            aimTransform = pm.orientation != null ? pm.orientation : pm.transform;

        if (throwPoint == null)
            throwPoint = transform.root.GetComponentInChildren<ThrowPoint>(true);
    }

    private Vector3 GetAimDirection()
    {
        Vector3 direction = aimTransform != null ? aimTransform.forward : transform.forward;
        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;
        return direction.normalized;
    }

    private void ThrowOnce(Vector3 spawnPos, Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;
        direction.Normalize();

        PlayerMovement ownerPm = GetComponentInParent<PlayerMovement>();
        Transform owner = ownerPm != null ? ownerPm.transform : transform.root;
        GameObject projectile = ProjectileLaunchUtility.InstantiateSafely(
            objectToThrow, owner, spawnPos, direction, launchHeightAbovePlayerCenter, true);
        if (projectile == null)
            return;

        projectile.GetComponent<NetworkProjectilePhysics>()?.PrepareForServerLaunch();

        ForceField forceField = projectile.GetComponentInChildren<ForceField>();
        if (forceField != null)
            forceField.ConfigureRepel(repulsionForce, fieldAcceleration, EffectRadius,
                BuildUpSeconds);

        if (forceField && ownerPm)
        {
            forceField.launchKit=ownerPm.GetComponent<PlayerAbilities>();
            forceField.launchDirection=direction;
        }
        NetworkIdentity.Spawn(projectile, objectToThrow);

        Rigidbody rb = projectile.GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogWarning("[RepelThrow] Projectile has no Rigidbody.");
            return;
        }

        rb.mass = projectileMass;
        rb.linearDamping = projectileDrag;
        rb.angularDamping = projectileAngularDrag;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Vector3 launchVelocity = ProjectileLaunchUtility.LaunchForce(direction,
            throwForce, throwUpwardForce, BoundarySkyline.Enabled);
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.AddForce(launchVelocity, useVelocityChange
            ? ForceMode.VelocityChange
            : ForceMode.Impulse);
    }
}
