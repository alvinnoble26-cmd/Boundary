using UnityEngine;

/// <summary>
/// Knockback impulses (velocity changes) for abilities that previously only
/// dealt damage. The server applies the victim's impulse through the existing
/// BoundaryPlayerState.ServerPushOwner path, so no RPC is added or changed.
/// Slice's small attacker bounce-back is applied by the attacking owner client
/// to its own owner-simulated body, which is how movement is already simulated.
///
/// Horizontal values stay below PlayerMovement.DefaultMaxSpeed so the normal
/// horizontal speed clamp does not swallow them; the small upward pop keeps the
/// victim briefly airborne so the shove is readable.
/// </summary>
public static class AbilityKnockback
{
    public const float SliceVictimHorizontal = 9f;
    public const float SliceVictimUp = 4.5f;
    public const float SliceAttackerRecoil = 3.2f;

    public const float BullseyeRingHorizontal = 3f;
    public const float BullseyeCenterHorizontal = 5.5f;
    public const float BullseyeUp = 1.5f;

    public const float ChargeFirstTickHorizontal = 5f;
    public const float ChargeSecondTickHorizontal = 8.5f;
    public const float ChargeUp = 3f;

    /// <summary>Victim is pushed away from the attacker, biased along the swing.</summary>
    public static Vector3 SliceVictim(Vector3 attackerPosition, Vector3 swingDirection,
        Vector3 victimPosition)
    {
        Vector3 away = FlatDirection(victimPosition - attackerPosition, swingDirection);
        Vector3 swing = FlatDirection(swingDirection, away);
        Vector3 direction = FlatDirection(away * 0.7f + swing * 0.3f, away);
        return direction * SliceVictimHorizontal + Vector3.up * SliceVictimUp;
    }

    /// <summary>Attacker bounces a little back along the swing.</summary>
    public static Vector3 SliceAttacker(Vector3 swingDirection)
    {
        return -FlatDirection(swingDirection, Vector3.forward) * SliceAttackerRecoil;
    }

    /// <summary>A small shove along the knife's flight.</summary>
    public static Vector3 Bullseye(Vector3 throwDirection, bool centerHit)
    {
        float horizontal = centerHit ? BullseyeCenterHorizontal : BullseyeRingHorizontal;
        return FlatDirection(throwDirection, Vector3.forward) * horizontal + Vector3.up * BullseyeUp;
    }

    /// <summary>Radial push out of a Charge detonation; the final tick pushes harder.</summary>
    public static Vector3 Charge(Vector3 explosionCenter, Vector3 playerCenter, bool finalTick)
    {
        float horizontal = finalTick ? ChargeSecondTickHorizontal : ChargeFirstTickHorizontal;
        float distance = Vector3.Distance(explosionCenter, playerCenter);
        // Full strength near the blast, half strength at the edge of its radius.
        float falloff = Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(distance / ChargeAbility.ExplosionRadius));
        return FlatDirection(playerCenter - explosionCenter, Vector3.forward) * (horizontal * falloff) +
            Vector3.up * (ChargeUp * falloff);
    }

    private static Vector3 FlatDirection(Vector3 direction, Vector3 fallback)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.ProjectOnPlane(fallback, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.forward;
        return flat.normalized;
    }
}
