using UnityEngine;
using PurrNet;

public class BlackThrow : MonoBehaviour, IAbility
{
    // The black hole now travels flat and launches 30% softer than its prior
    // 1.5x force boost, giving opponents more time to react.
    public const float ThrowForceMultiplier = 1.05f;
    public const float DefaultThrowForce = 20f;

    public AbilityId Id => AbilityId.BlackThrow;
    public const float ColiseumCooldown = 5f;
    public float CooldownDuration => ColiseumMap.Selected ? ColiseumCooldown : throwCooldown;

    [Header("References")]
    [SerializeField] private Transform aimTransform;      
    [SerializeField] private Transform attackPoint;      
    [SerializeField] private GameObject objectToThrow;    

    [Header("Settings")]
    [SerializeField] private int totalThrows = 5;
    [SerializeField] private float throwCooldown = 3.5f;

    [Header("Throwing Force")]
    [SerializeField] private float throwForce = DefaultThrowForce;
    [SerializeField] private float throwUpwardForce = 5f; 

    private int initialThrows;
    internal int Charges => totalThrows;
    private void Awake() => initialThrows = totalThrows;
    internal void ResetColiseumCharges() { totalThrows = initialThrows; readyToThrow = true; }

    private bool readyToThrow = true;

    public void Activate()
    {
        if (!readyToThrow) return;
        if (!ColiseumMap.Selected && totalThrows <= 0) return;
        if (aimTransform == null || attackPoint == null || objectToThrow == null)
        {
            Debug.LogWarning("BlackThrow missing refs (aimTransform/attackPoint/objectToThrow).");
            return;
        }

        Throw();
    }

    private void Throw()
    {
        Vector3 dir = aimTransform.forward;
        if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
        Throw(attackPoint.position, dir);
    }

    public void ActivateFromNetwork(Vector3 spawnPosition, Vector3 direction)
    {
        if ((!ColiseumMap.Selected && (!readyToThrow || totalThrows <= 0)) || objectToThrow == null)
            return;

        Throw(spawnPosition, direction);
    }

    private void Throw(Vector3 spawnPosition, Vector3 direction)
    {
        readyToThrow = false;

        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;
        direction.Normalize();

        var ownerPm = GetComponentInParent<PlayerMovement>();
        Transform owner = ownerPm != null ? ownerPm.transform : transform.root;
        GameObject projectile = ProjectileLaunchUtility.InstantiateSafely(
            objectToThrow, owner, spawnPosition, direction);
        if (projectile == null)
        {
            readyToThrow = true;
            return;
        }

        projectile.GetComponent<NetworkProjectilePhysics>()?.PrepareForServerLaunch();

        NetworkIdentity.Spawn(projectile, objectToThrow);

        var kill = projectile.GetComponentInChildren<BlackHoleKill>();
        if (kill != null && ownerPm != null)
            kill.Init(ownerPm);


  
        Rigidbody projectileRb = projectile.GetComponent<Rigidbody>();
        if (projectileRb == null)
        {
            Debug.LogWarning("Thrown object has no Rigidbody.");
            Destroy(projectile);
            readyToThrow = true;
            return;
        }

        Vector3 forceToAdd = ProjectileLaunchUtility.LaunchForce(direction,
            EffectiveThrowForce(throwForce), throwUpwardForce, BoundarySkyline.Enabled);

        // Optional: inherit player velocity so throws feel consistent while moving
        // projectileRb.linearVelocity = GetComponentInParent<Rigidbody>()?.linearVelocity ?? Vector3.zero;

        projectileRb.AddForce(forceToAdd, ForceMode.Impulse);

        if (!ColiseumMap.Selected) totalThrows--;

        Invoke(nameof(ResetThrow), BoundarySkyline.Enabled ? PlayerAbilities.MovementCooldown(this,CooldownDuration) : CooldownDuration);
    }

    private void ResetThrow()
    {
        readyToThrow = true;
    }

    public static float EffectiveThrowForce(float configuredForce)
    {
        return Mathf.Max(0f, configuredForce) * ThrowForceMultiplier;
    }
}
