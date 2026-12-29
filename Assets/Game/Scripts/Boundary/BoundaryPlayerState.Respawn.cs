using System.Collections.Generic;
using PurrNet;
using PurrNet.Packing;
using UnityEngine;

public sealed partial class BoundaryPlayerState
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private struct Arrival : IPackedAuto
    {
        public double deadline;
        public Vector3 site;
        public bool waiting, fall;
    }
    private readonly SyncVar<Arrival> arrival=new(default(Arrival),ownerAuth:false);
    private readonly List<Renderer> hiddenForArrival=new();
    private readonly List<Collider> disabledForArrival=new();
    private readonly List<Renderer> arrivalRenderers=new();
    private double nextLandingCheck;
    internal float LandingFootOffset { get; private set; } = PlayerMovement.StandingCenterHeight;
    private RigidbodyConstraints preArrivalConstraints;
    private bool hiddenForRespawn;
    private AlienRematerialization pod;
    public bool Respawning=>arrival.value.waiting;
    public bool VoidRespawn=>arrival.value.fall;
    internal Vector3 RespawnSite=>arrival.value.site;
    public float RespawnRemaining=>BoundaryMatchController.Instance ?
        Mathf.Max(0,(float)(arrival.value.deadline-BoundaryMatchController.Instance.NetworkTime)) : 0;
    private const float FallPenalty = 4f, CombatPenalty = 6f;
    internal float DeathImpactWeight => Respawning ? Mathf.Clamp01(1f -
        ((VoidRespawn ? FallPenalty : CombatPenalty) - RespawnRemaining) / .55f) : 0f;

    private void BeginColiseumRespawn(BoundaryMatchController match,bool voidFall)
    {
        if (!isServer || Respawning) return;
        // The live controller can use a shorter capsule than its authored standing dimensions.
        // Sample its real feet before hiding the passenger and disabling its colliders.
        LandingFootOffset = Mathf.Max(.05f, movement.rb.position.y - movement.TransitPhysicsFeet.y);
        movement.ResetArrivalPose();
        serverDeathSent=true;
        if (match.Rings.active) match.ServerLoseRings(this,voidFall);
        else match.FumbleStar(this);
        GetComponent<PlayerAbilities>()?.ResetOverthrowLife();
        lastDisplacer=null;
        lastDisplacementAt=float.NegativeInfinity;
        serverBlackHoleContacts.Clear();
        outsideCitySince=-1;
        SetState(BoundaryKnockoutState.Consumed);
        match.TryGetFlagshipRespawn(this, out var site);
        nextLandingCheck = match.NetworkTime + .25;
        arrival.value=new Arrival {deadline=match.NetworkTime+(voidFall ? FallPenalty : CombatPenalty),
            site=site,waiting=true,fall=voidFall};
        HideForArrival();
    }

    private void HideForArrival()
    {
        if (hiddenForRespawn) return;
        hiddenForRespawn=true;
        var listener = BoundaryHUD.Listener;
        if (listener && listener != this)
            SfxManager.Cue(listener.IsAlly(this) ? Fx.AllyDown : Fx.EnemyDown,.42f);
        // The replicated arrival edge runs once on each observer. Site edits while
        // waiting do not replay a knockout. A fall has no attributed attacker.
        if (SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            if (isOwner && !IsCpu && !Application.isBatchMode && DeathImpactWeight > 0)
                PlayLocalLethalFeedback();
            GetComponent<AscentAppearance>()?.SetRespawning(true);
            if (!VoidRespawn && TryGetOpponent(this,out var opponent))
                opponent.GetComponent<AscentAppearance>()?.OnOpponentEliminated(transform);
        }
        HidePodPassenger();
        foreach(var c in GetComponentsInChildren<Collider>(true))
            if(c.enabled) {disabledForArrival.Add(c); c.enabled=false;}
        if (isServer && movement.rb && !movement.rb.isKinematic)
        {
            preArrivalConstraints=movement.rb.constraints;
            movement.rb.linearVelocity=movement.rb.angularVelocity=Vector3.zero;
            movement.rb.constraints=RigidbodyConstraints.FreezeAll;
        }
    }

    private void HidePodPassenger()
    {
        // A skin or first-person weapon can finish initializing after the death message.
        GetComponentsInChildren(true,arrivalRenderers);
        foreach(var renderer in arrivalRenderers)
        {
            if(renderer.forceRenderingOff) continue;
            if(!hiddenForArrival.Contains(renderer)) hiddenForArrival.Add(renderer);
            renderer.forceRenderingOff=true;
        }
    }

    private void RestoreAfterArrival()
    {
        if(!hiddenForRespawn) return;
        hiddenForRespawn=false;
        GetComponent<AscentAppearance>()?.SetRespawning(false);
        foreach(var r in hiddenForArrival) if(r) r.forceRenderingOff=false;
        foreach(var c in disabledForArrival) if(c) c.enabled=true;
        hiddenForArrival.Clear();
        disabledForArrival.Clear();
        if (isServer && movement && movement.rb && !movement.rb.isKinematic)
            movement.rb.constraints=preArrivalConstraints;
    }

    private bool TickColiseumRespawn()
    {
        if (!isSpawned || !Respawning)
        {
            RestoreAfterArrival();
            return false;
        }
        HideForArrival();
        var match=BoundaryMatchController.Instance;
        if (!isServer || !match || match.ClashOutcome!=0) return true;
        if(match.NetworkTime<arrival.value.deadline)
        {
            if(match.NetworkTime>=nextLandingCheck)
            {
                nextLandingCheck=match.NetworkTime+.25;
                var pending=arrival.value;
                if (match.TryGetFlagshipRespawn(this, out var site) && (site - pending.site).sqrMagnitude > .04f)
                {
                    pending.site = site;
                    arrival.value = pending;
                }
            }
            return true;
        }
        if (!match.TryGetFlagshipRespawn(this, out var landing)) return true;
        var record=arrival.value;
        record.site = landing;
        movement.ResetArrivalPose();
        movement.rb.position=record.site;
        transform.position=record.site;
        GetComponent<NetworkTransform>()?.ForceSync();
        lastOverthrowRespawn=Time.fixedTime;
        serverInvulnerableUntil=Time.time+.9f;
        health.value=MaximumHealth;
        reportedLoss=serverDeathSent=false;
        SetState(BoundaryKnockoutState.Airborne);
        record.waiting=false;
        arrival.value=record;
        RestoreAfterArrival();
        return true;
    }

    private double heardProtection;
    private void LateUpdate()
    {
        var record=arrival.value;
        if(record.waiting && hiddenForRespawn) HidePodPassenger();
        if(record.deadline<=0 || record.site == Vector3.zero || Application.isBatchMode || !BoundaryMatchController.Instance) return;
        if (BoundaryMatchController.Instance.ClashOutcome!=0)
        {
            if(pod) pod.gameObject.SetActive(false);
            return;
        }
        float remaining=(float)(record.deadline-BoundaryMatchController.Instance.NetworkTime);
        if (!record.waiting && remaining <= -.9f && heardProtection != record.deadline)
        {
            heardProtection = record.deadline;
            if (remaining > -1.25f && isOwner && !IsCpu) SfxManager.Cue(Fx.Shield,.32f);
        }
        if(remaining<-.95f) {if(pod) pod.gameObject.SetActive(false); return;}
        if(!pod) pod=AlienRematerialization.Create(transform);
        Color? accent = isOwner && !IsCpu ? SkinAssetCatalog.LocalPracticeFeat()?.rematerialization : null;
        pod.Draw(record.site,remaining,record.waiting,record.deadline,transform,accent);
    }

    private void ClearRespawnPresentation()
    {
        RestoreAfterArrival();
        if(pod) Destroy(pod.gameObject);
    }
#else
    public bool Respawning=>false;
    public bool VoidRespawn=>false;
    internal Vector3 RespawnSite=>transform.position;
    public float RespawnRemaining=>0;
    internal float DeathImpactWeight=>0;
    private bool TickColiseumRespawn()=>false;
    private void ClearRespawnPresentation() {}
    private void BeginColiseumRespawn(BoundaryMatchController match,bool voidFall) {}
#endif
}
