using System.Collections;
using System.Collections.Generic;
using PurrNet;
using UnityEngine;

public static class CityShotAim
{
    // All playable hull, transit and stasis collision uses the Ground layer.
    public const int CoverMask = 1 << 3;
    public static float RingRadius(float distance) =>
        BullseyeAbility.TargetRadius + Mathf.Clamp((distance - 16f) * 0.018f, 0f, 0.85f);

    public static Vector3 CameraOrigin(Vector3 body, Vector3 aim, Vector3 requested, float muzzleOffset = 0f,
        Cam camera = null)
    {
        Vector3 offset = camera != null ? camera.ScaledEyeOffset : Cam.DefaultEyeOffset * PlayerMovement.CharacterScale;
        float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
        Vector3 eye = Cam.CalculateFirstPersonEyePosition(body, yaw, offset) + muzzleOffset * aim.normalized;
        // Allow the authored wall-run camera offset and camera shake. The
        // broader RPC tolerance also covers movement latency, not a free peek.
        float slack = camera != null ? camera.WallRunEyeOffset + 0.13f : 0.65f;
        return eye + Vector3.ClampMagnitude(requested - eye, slack);
    }

    public static bool HasExposure(PhysicsScene scene, Vector3 origin, Vector3 body)
    {
        float halfAxis = PlayerMovement.ScaleDistance(
            BullseyeAbility.CenterBodyHalfHeight - BullseyeAbility.CenterBodyRadius);
        if (ClearPath(scene, origin, body)) return true;
        Vector3 vertical = Vector3.up * halfAxis;
        if (ClearPath(scene, origin, body + vertical) || ClearPath(scene, origin, body - vertical)) return true;
        Vector3 side = Vector3.Cross(Vector3.up, body - origin).normalized *
            PlayerMovement.ScaleDistance(BullseyeAbility.CenterBodyRadius * 0.8f);
        return ClearPath(scene, origin, body + side) || ClearPath(scene, origin, body - side);
    }

    private static bool ClearPath(PhysicsScene scene, Vector3 origin, Vector3 destination)
    {
        Vector3 offset = destination - origin;
        float distance = offset.magnitude;
        return distance < 0.001f || !scene.Raycast(origin, offset / distance, distance,
            CoverMask, QueryTriggerInteraction.Ignore);
    }

    public static Vector3 ClipLaunch(PhysicsScene scene, Vector3 body, Vector3 proposed, float radius)
    {
        Vector3 offset = proposed - body;
        float distance = offset.magnitude;
        if (distance < 0.001f) return body;
        Vector3 direction = offset / distance;
        RaycastHit hit;
        bool blocked = radius > 0f
            ? scene.SphereCast(body, radius, direction, out hit, distance, CoverMask, QueryTriggerInteraction.Ignore)
            : scene.Raycast(body, direction, out hit, distance, CoverMask, QueryTriggerInteraction.Ignore);
        if (blocked) return body + direction * Mathf.Max(0f, hit.distance - 0.025f);
        // Sphere casts skip colliders already intersecting the start sphere,
        // which can happen when the caster is pressed against a thin wall.
        if (radius > 0f && scene.Raycast(body, direction, out hit, distance, CoverMask,
                QueryTriggerInteraction.Ignore))
        {
            float clearance = radius / Mathf.Max(0.01f, -Vector3.Dot(direction, hit.normal));
            return body + direction * Mathf.Max(0f, hit.distance - clearance - 0.025f);
        }
        return proposed;
    }

    public static float BullseyeScore(PhysicsScene scene, Vector3 origin, Vector3 direction,
        Vector3 body, out bool critical)
    {
        critical = false;
        direction = direction.normalized;
        Vector3 target = BullseyeAbility.TargetCenter(body);
        float distance = Vector3.Dot(target - origin, direction);
        if (distance <= 0 || !HasExposure(scene, origin, body) ||
            !ClearPath(scene, origin, origin + direction * distance)) return 0f;
        return BullseyeAbility.DamageForAim(origin, direction, body, out critical,
            RingRadius(Vector3.Distance(origin, target)));
    }
}

public sealed partial class BoundaryMatchController
{
    internal void ServerPresentBlackHoleEnd(Vector3 point)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer && isSpawned && gameObject.scene.isLoaded &&
            (roundStarted || (GameManager.I != null && GameManager.I.IsPlayground)))
            ObserversBlackHoleEnded(point);
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [ObserversRpc]
    private void ObserversBlackHoleEnded(Vector3 point)
    {
        if (gameObject.scene.isLoaded && (GameManager.I == null || GameManager.I.State == GameManager.GameState.Playing))
            BlackHoleKill.PresentImplosion(point);
    }
#endif
}

public partial class PlayerAbilities
{
    private float nextCityImpactCue;
    private readonly Dictionary<int,Vector3> cityKnifeFlight = new Dictionary<int,Vector3>();

    public void ServerCityImpactFeedback()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isServer || Time.time < nextCityImpactCue) return;
        nextCityImpactCue = Time.time + 0.12f;
        ObserversCityImpact(transform.position);
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [ObserversRpc]
    private void ObserversCityImpact(Vector3 point) => CityCombatImpact.Present(point);

    [TargetRpc]
    private void NotifyCityFieldPush(PlayerID recipient, AbilityId ability, Vector3 victim) =>
        AbilityFeedback.ReportDealtByWorldSource(ability, victim);

    public void ServerConfirmCityFieldPush(AbilityId ability, Vector3 victim)
    {
        if (isServer && owner.HasValue) NotifyCityFieldPush(owner.Value, ability, victim);
    }

    [ObserversRpc]
    private void ObserversAbsorbCityCharge(int id, Vector3 position)
    {
        SfxManager.At(Fx.Block, position, .48f, 46);
        chargePresentation?.Dissipate(id);
        ImpactJuice.Burst(position, new Color(0.25f, 1.5f, 1.8f), 1.1f, 0.16f, 0f);
    }

    [ObserversRpc]
    private void ObserversRedirectCityShot(AbilityId type, int id, Vector3 position, Vector3 directionAndSpeed)
    {
        if (type == AbilityId.Bullseye)
        {
            cityKnifeFlight[id] = directionAndSpeed;
            if (bullseyeProjectileVisuals.TryGetValue(id, out var knife) && knife != null)
            {
                Vector3 oldAxis = knife.transform.TransformDirection(BullseyeAbility.GetVisualLongAxisLocal(knife));
                knife.transform.SetPositionAndRotation(position,
                    Quaternion.FromToRotation(oldAxis, directionAndSpeed.normalized)*knife.transform.rotation);
            }
        }
        else chargePresentation?.Redirect(id, position, directionAndSpeed);
        if (ImpactJuice.Enabled) ImpactJuice.Burst(position, new Color(0.2f,1.5f,2f),1,0.12f,7);
    }

    private IEnumerator CityBullseye(int id, Vector3 position, Vector3 aim)
    {
        var actor = GetComponent<BoundaryPlayerState>();
        var step = new WaitForFixedUpdate();
        Vector3 velocity = aim * BullseyeAbility.ProjectileSpeed;
        var match = BoundaryMatchController.Instance;
        bool bounced = false, struckPlayer = false;
        Vector3 normal = Vector3.zero;
        // Keep the release-time aim test. A moving shield or a new piece of debris
        // can still physically interrupt the flight before it reaches that point.
        bool critical = false;
        float damage = 0, targetDistance = 0;
        BoundaryPlayerState target = null;
        void AcquireTarget()
        {
            damage = 0;
            if (!actor) return;
            Vector3 direction = velocity.normalized;
            targetDistance = float.PositiveInfinity;
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var candidate = fighters[i];
                if (!actor.IsOpponent(candidate)) continue;
                float along = Vector3.Dot(BullseyeAbility.TargetCenter(candidate.transform.position)-position,direction);
                if (along <= 0 || along >= targetDistance) continue;
                float score = CityShotAim.BullseyeScore(Physics.defaultPhysicsScene,
                    position, direction, candidate.transform.position, out bool center);
                if (score <= 0) continue;
                target = candidate;
                damage = score;
                targetDistance = along;
                critical = center;
            }
        }
        AcquireTarget();
        float distanceLeft = BoundarySkyline.Radius*3;
        while (distanceLeft > 0 && match != null)
        {
            yield return step;
            if (match.PhaseBreakFrozen) continue;
            Vector3 dir = velocity.normalized;
            float distance = Mathf.Min(velocity.magnitude*Time.fixedDeltaTime,distanceLeft);
            bool wall = Physics.Raycast(position,dir,out var hit,distance,CityShotAim.CoverMask,QueryTriggerInteraction.Ignore);
            float reach = wall ? hit.distance : distance;
            if (damage > 0) reach = Mathf.Min(reach,targetDistance);
            if (CityBaseBlocksShot(position,position+dir*reach)) break;
            if (!bounced && CityCombatImpact.TryReflect(actor,position,velocity,reach,out var defender,
                out var pivot,out var outgoing))
            {
                actor=defender;
                position=pivot;
                velocity=outgoing;
                bounced=true;
                ObserversRedirectCityShot(AbilityId.Bullseye,id,pivot,velocity/BullseyeAbility.ProjectileSpeed);
                AcquireTarget();
                continue;
            }
            if (wall && (damage<=0 || hit.distance <= targetDistance))
            {
                position=hit.point;
                normal=hit.normal;
                if (BoundarySkyline.TryGetCoupling(hit.collider,out int bridge))
                    match.ServerRegisterPlatformContact(bridge);
                match.ServerFracture(CityImpactKind.Bullseye,position,dir,24,actor);
                break;
            }
            if (damage>0 && target!=null && targetDistance <= distance)
            {
                Vector3 previous=position;
                position+=dir*targetDistance;
                if (!CityFractureWorld.ShieldBlocks(target,previous) && target.ServerTryApplyCityHit(actor,damage,dir, AbilityId.Bullseye))
                {
                    target.ServerPushOwner(AbilityKnockback.Bullseye(dir,critical));
                    target.GetComponent<PlayerAbilities>()?.ServerNotifyBullseyeVictim();
                    if (actor.owner.HasValue)
                        actor.GetComponent<PlayerAbilities>().NotifyBullseyeAttacker(actor.owner.Value,critical);
                    struckPlayer=true;
                    normal=-dir;
                }
                break;
            }
            targetDistance-=distance;
            distanceLeft-=distance;
            position+=dir*distance;
            if (serverBullseyePresentations.TryGetValue(id,out var flight))
            {
                flight.position=position;
                flight.direction=velocity/BullseyeAbility.ProjectileSpeed;
            }
        }
        serverBullseyePresentations.Remove(id);
        ObserversEndBullseye(id,position,normal,struckPlayer);
    }

    private IEnumerator RunCityChargeProjectile(int id, Vector3 origin, Vector3 aim)
    {
        var self=GetComponent<BoundaryPlayerState>();
        var actor=self;
        var match=BoundaryMatchController.Instance;
        var step=new WaitForFixedUpdate();
        Vector3 local=transform.InverseTransformPoint(origin);
        yield return new WaitForSeconds(ChargeAbility.ChargeSeconds);
        if (match == null || actor==null) yield break;
        while (match.PhaseBreakFrozen) yield return step;
        Vector3 position = CityShotAim.ClipLaunch(Physics.defaultPhysicsScene, transform.position,
            transform.TransformPoint(local), ChargeAbility.ProjectileRadius);
        Vector3 velocity=aim*ChargeAbility.ProjectileSpeed;
        // A Charge breaks geometry on contact. Its launch recoil is only movement.
        actor.ServerPushOwner(aim*14f);
        bool redirected=false, absorbed=false;
        float remaining=ChargeAbility.FirstTickDelay;
        var hits=new RaycastHit[32];
        while (remaining>0)
        {
            yield return step;
            if (match==null) yield break;
            if (match.PhaseBreakFrozen) continue;
            remaining-=Time.fixedDeltaTime;
            Vector3 dir=velocity.normalized;
            float distance=velocity.magnitude*Time.fixedDeltaTime;
            int count=Physics.SphereCastNonAlloc(position,ChargeAbility.ProjectileRadius,dir,hits,distance,
                ~0,QueryTriggerInteraction.Ignore);
            Collider nearest=null;
            float reach=distance;
            for (int i=0;i<count;i++)
            {
                if (hits[i].collider.transform.root==actor.transform.root || hits[i].distance>reach) continue;
                nearest=hits[i].collider;
                reach=hits[i].distance;
            }
            if (CityBaseBlocksShot(position,position+dir*reach)) { absorbed=true; break; }
            if (!redirected && CityCombatImpact.TryReflect(actor,position,velocity,reach,
                out var defender,out var pivot,out var outgoing))
            {
                actor=defender;
                redirected=true;
                position=pivot;
                velocity=outgoing;
                serverChargePresentationDirection=velocity/ChargeAbility.ProjectileSpeed;
                ObserversRedirectCityShot(AbilityId.Charge,id,pivot,serverChargePresentationDirection);
                continue;
            }
            var recipient=nearest!=null ? nearest.GetComponentInParent<BoundaryPlayerState>() : null;
            if (recipient!=null && CityFractureWorld.ShieldBlocks(recipient,position))
            {
                position += dir * reach;
                absorbed = true;
                break;
            }
            position+=dir*reach;
            serverChargePresentationPosition=position;
            if (nearest!=null)
            {
                match.ServerFracture(CityImpactKind.Charge,position,dir,44,actor,10);
                break;
            }
        }
        if (absorbed)
        {
            serverChargePresentationActive = false;
            ObserversAbsorbCityCharge(id, position);
            yield break;
        }
        serverChargePresentationStage=1;
        serverChargeStageStartedAt=Time.time;
        serverChargePresentationPosition=position;
        ServerApplyChargeDamage(position,ChargeAbility.FirstTickDamage,actor);
        ObserversChargeFirstTick(id,position);
        yield return new WaitForSeconds(ChargeAbility.SecondTickDelay);
        while (match != null && match.PhaseBreakFrozen) yield return step;
        if (match == null) yield break;
        ServerApplyChargeDamage(position,ChargeAbility.SecondTickDamage,actor);
        ObserversChargeSecondTick(id,position);
        serverChargePresentationActive=false;
    }
#endif
}
