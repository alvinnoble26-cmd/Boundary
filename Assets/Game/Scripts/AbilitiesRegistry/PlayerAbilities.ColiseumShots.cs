#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using UnityEngine;

public partial class PlayerAbilities
{
    private int TraceStarFlare(Vector3 from, Vector3 aim, float reach, BoundaryPlayerState original,
        Vector3[] path, BoundaryPlayerState[] credits, bool reflect)
    {
        int count = 1;
        path[0] = from;
        var credit = original;
        for (int redirect = 0; redirect <= 4 && reach > 0.01f; redirect++)
        {
            float travel = reach;
            if (Physics.Raycast(from,aim,out var wall,reach,1 << 3,QueryTriggerInteraction.Ignore))
                travel = wall.distance;
            Vector3 turn = aim;
            BoundaryPlayerState source = null;
            Vector3 pivot = default, outgoing = default;
            bool parry = reflect && CityCombatImpact.TryReflect(credit,from,aim,travel,out source,out pivot,out outgoing);
            if (parry)
            {
                travel = Vector3.Distance(pivot,from);
                turn = outgoing.normalized;
                reflect = false;
                credits[count-1] = credit;
                credit = source;
            }
            else credits[count-1] = credit;
            Vector3 end = from + aim * travel;
            path[count++] = end;
            if (!parry) break;
            reach -= travel + 0.01f;
            aim = turn;
            from = end + turn * 0.01f;
        }
        return count;
    }

    private Bounds flareFooting;
    private double flareStarted;

    private void CarveStarFlare(Vector3 from, Vector3 aim, BoundaryPlayerState caster)
    {
        // Recoil moves the caster before the sustained damage ticks run.
        flareFooting = CityFractureWorld.FlareFooting(caster, aim);
        var match = BoundaryMatchController.Instance;
        if (match == null) return;
        flareStarted = match.NetworkTime;
        float remaining = HollowAbility.MaximumRange;
        var source = caster;
        for (int i=0;i<=4 && remaining>0.01f;i++)
        {
            float reach = remaining;
            Vector3 next = aim;
            bool bounced = CityCombatImpact.TryReflect(source,from,aim,reach,out var defender,out var pivot,out var reflected);
            if (bounced) { reach = Vector3.Distance(from,pivot); next = reflected.normalized; }
            match.ServerFracture(CityImpactKind.Hollow,from,aim,65f,source,reach);
            // Sample the open beam after carving so intact cover still stops the push.
            bool blocked = Physics.Raycast(from, aim, out var cover, reach, 1 << 3, QueryTriggerInteraction.Ignore);
            float openReach = blocked ? cover.distance : reach;
            if (CityBaseBlocksShot(from, from + aim * openReach)) break;
            if (openReach > 0.01f)
                match.StarImpulse(source, from, aim, openReach, HollowAbility.BlastRadius, 36f);
            if (!bounced || blocked) break;
            from += aim*reach + next*0.01f;
            remaining -= reach+0.01f;
            aim = next;
            if (bounced) source = defender;
        }
    }

    private readonly Vector3[] beamPath = new Vector3[6];
    private readonly BoundaryPlayerState[] beamCredits = new BoundaryPlayerState[5];
    private bool flareParryCredited;

    private void DamageStarFlare(Vector3 origin, Vector3 direction, float duration, BoundaryPlayerState caster)
    {
        int count = TraceStarFlare(origin,direction,HollowAbility.MaximumRange,caster,beamPath,beamCredits,true);
        var fighters = BoundaryPlayerState.Fighters;
        int hits = 0;
        for (int i = 1; i < count; i++)
        {
            bool reflected = beamCredits[i-1] != caster;
            if (reflected && !flareParryCredited)
            {
                BoundaryMatchController.Instance.AwardControl(beamCredits[i-1],DomainOverthrowRules.ClashAward);
                flareParryCredited = true;
            }
            Vector3 a = beamPath[i-1], b = beamPath[i];
            if (CityBaseBlocksShot(a,b)) return;
            CityFractureWorld.InScene(gameObject.scene)?.BlastBeamDebris(a, b, reflected ? default : flareFooting, flareStarted);
            var source = beamCredits[i-1];
            for (int j = 0; source && j < fighters.Count; j++)
            {
                var victim = fighters[j];
                if (!source.IsOpponent(victim) || (hits & (1 << j)) != 0) continue;
                Vector3 point = victim.transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
                if (CosmicFieldRules.SegmentDistance(point,a,b) > HollowAbility.BlastRadius || CityFractureWorld.ShieldBlocks(victim,a))
                    continue;
                victim.ServerTryApplyCityHit(source, HollowAbility.DamagePerSecond * duration, b - a, AbilityId.Hollow);
                hits |= 1 << j;
            }
        }
    }

    internal int FlareVisualPath(Vector3 from,Vector3 aim,float length,Vector3[] points)
    {
        ResolveFighters();
        return TraceStarFlare(from,aim,length,fieldCaster,points,beamCredits,true);
    }
}
#endif
