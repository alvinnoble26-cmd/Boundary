using System.Collections;
using PurrNet;
using UnityEngine;

public partial class PlayerAbilities
{
    private static readonly WaitForFixedUpdate CityPhysicsStep = new WaitForFixedUpdate();
    private float citySliceHoldStarted;
    private Vector3 cityMeleeOrigin, cityMeleeFacing;
    private Coroutine cityMelee;
    private BoundaryPlayerState cityState;
    private bool cityCpuHoldingSlice;
    private float cityStunnedUntil;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    private readonly SyncVar<float> cityDomainCharge = new(0f, 0.1f, ownerAuth: false);
    private readonly SyncVar<bool> cityDomainOpen = new(false, ownerAuth: false);
    private float CityCharge => cityDomainCharge.value;
    public bool CityDomainActive => cityDomainOpen.value;
#else
    private float CityCharge => 0f;
    public bool CityDomainActive => false;
#endif
    private bool CityDomainReady => !BoundarySkyline.Enabled ||
        (!CityDomainActive && CityCharge >= CityCombatKit.DomainCapacity);

    private static bool CityPhaseFrozen => BoundarySkyline.Enabled && BoundaryMatchController.Instance != null &&
        (BoundaryMatchController.Instance.PhaseBreakFrozen || BoundaryMatchController.Instance.CinematicPaused);

    public bool CityCastLocked
    {
        get
        {
            if (!BoundarySkyline.Enabled) return false;
            var match = BoundaryMatchController.Instance;
            if (match == null || match.CinematicPaused || match.PhaseBreakFrozen || Time.time < cityStunnedUntil) return true;
            if (cityState == null) cityState = GetComponent<BoundaryPlayerState>();
            return cityState == null || cityState.Respawning || match.CarryingStar(cityState) || cityState.State == BoundaryKnockoutState.Consumed ||
                (match.Phase == BoundaryPhase.Waiting && !(GameManager.I != null && GameManager.I.IsPlayground));
        }
    }

    public float CityCooldown(float seconds)
    {
        if (!BoundarySkyline.Enabled) return seconds;
        var match = BoundaryMatchController.Instance;
        if (match != null && match.OverthrowActive)
        {
            if (cityState == null) cityState = GetComponent<BoundaryPlayerState>();
            return seconds; // Territory and Void advance active recovery clocks in FixedUpdate.
        }
        return CityCombatKit.Cooldown(seconds, CityDomainActive, match != null && match.SuddenDeath);
    }

    public static float MovementCooldown(Component component, float seconds)
    {
        float duration = GetPhaseAdjustedCooldown(seconds);
        if (!BoundarySkyline.Enabled) return duration;
        var kit = component.GetComponentInParent<PlayerAbilities>();
        return kit != null ? kit.CityCooldown(duration) : duration;
    }

    public static bool CityBaseBlocksShot(Vector3 from, Vector3 to) =>
        BoundarySkyline.Enabled && CityBaseScreen.Intercepts(from, to);

    private void ServerOpenCityDomain()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        cityDomainCharge.value = 0f;
        cityDomainOpen.value = true;
#endif
    }

    private void ServerCloseCityDomain()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer && cityDomainOpen.value) cityDomainOpen.value = false;
#endif
    }

    private void ResetCityKit()
    {
        foreach (var wave in localWaves) if (wave!=null) Destroy(wave);
        localWaves.Clear();
        if (cityMelee != null) StopCoroutine(cityMelee);
        cityMelee = null;
        cityCpuHoldingSlice = false;
        cityStunnedUntil = 0f;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (isServer && isSpawned)
        {
            cityDomainCharge.value = 0f;
            cityDomainOpen.value = false;
        }
#endif
    }

    private void UpdateCityDomainGauge()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != AbilityId.Void) continue;
            var button = GetAbilityButton(i);
            if (button != null) button.interactable = CityDomainReady && !CityCastLocked;
            cooldownVisuals[i]?.SetChargeFraction(CityCharge / CityCombatKit.DomainCapacity);
            cooldownVisuals[i]?.SetReadinessHighlight(CityDomainReady);
        }
    }

    internal void ServerRecordCityHit(PlayerAbilities attacker, float damage)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (!isServer || !BoundarySkyline.Enabled || damage <= 0f || attacker == null || attacker == this) return;
        var match = BoundaryMatchController.Instance;
        bool sudden = match != null && match.SuddenDeath;
        if (ColiseumMap.Selected && Time.time <= attacker.clashFollowupUntil)
        {
            attacker.clashFollowupUntil = clashFollowupUntil = float.NegativeInfinity;
            match?.AwardControl(attacker.GetComponent<BoundaryPlayerState>(),DomainOverthrowRules.ClashAward);
        }
        if (CityDomainActive && attacker.CityDomainActive &&
            (!ColiseumMap.Selected || OverlapsDomain(attacker)))
        {
            ServerCloseCityDomain();
            if (serverVoidRoutine != null) StopCoroutine(serverVoidRoutine);
            serverVoidRoutine = null;
            cityStunnedUntil = Time.time + CityCombatKit.DomainClashStun;
            var movement = GetComponent<PlayerMovement>();
            if (movement != null && movement.HasSimulationAuthority) movement.ApplyAbilityStun(CityCombatKit.DomainClashStun);
            match?.AwardControl(attacker.GetComponent<BoundaryPlayerState>(), DomainOverthrowRules.ClashAward);
            ObserversCityDomainShattered();
        }
        if (!CityDomainActive)
            cityDomainCharge.value = CityCombatKit.EarnCharge(CityCharge, damage, false, sudden);
        if (!attacker.CityDomainActive)
            attacker.cityDomainCharge.value = CityCombatKit.EarnCharge(attacker.CityCharge, damage, true, sudden);
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [ObserversRpc]
    private void ObserversCityDomainShattered()
    {
        if (isOwner && !isServer)
        {
            cityStunnedUntil = Time.time + CityCombatKit.DomainClashStun;
        }
        voidAbility?.EndDomainPresentation();
        if (Application.isBatchMode) return;
        ImpactJuice.Burst(transform.position, new Color(2.4f,0.15f,5f), 9f, 0.32f, 2f);
        AbilitySfx.PlayWorldAccent(AbilityId.Void, true, transform.position, 0.9f);
    }
#endif

    private void ServerCpuSliceHold(Vector3 direction, int slot)
    {
        if (!cityCpuHoldingSlice && !CityCastLocked) StartCoroutine(HoldCpuSlice(direction, slot));
    }

    private IEnumerator HoldCpuSlice(Vector3 direction, int slot)
    {
        cityCpuHoldingSlice = true;
        citySliceHoldStarted = Time.time;
        serverSliceHoldActive = true;
        yield return new WaitForSeconds(CityCombatKit.WaveHold);
        // An opponent can reach cover during the CPU's wind-up. Keep its
        // original aim, and cancel if the opponent has broken line of sight.
        if (BoundaryPlayerState.TryGetOpponent(GetComponent<BoundaryPlayerState>(), out var foe))
        {
            Vector3 eye = transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
            Vector3 center = foe.transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
            if (!Physics.Linecast(eye, center, 1 << 3, QueryTriggerInteraction.Ignore))
                ServerSlice(direction, slot);
        }
        serverSliceHoldActive = false;
        cityCpuHoldingSlice = false;
    }

    private void ServerCitySlice(Vector3 direction)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        bool wave = serverSliceHoldActive && Time.time-citySliceHoldStarted >= CityCombatKit.WaveHold;
        serverSliceHoldActive = false;
        var state = GetComponent<BoundaryPlayerState>();
        BoundaryPlayerState.TryGetOpponent(state, out var foe);
        if (wave)
        {
            Vector3 origin = transform.position + Vector3.up * 0.45f;
            ObserversCityWave(origin, direction);
            StartCoroutine(ServerTravelCityWave(origin, direction, state, foe));
            return;
        }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && ResolveFighters())
        {
            LaunchDwarf(transform.position,direction,false);
            opponentKit?.LaunchDwarf(transform.position,direction,true);
        }
#endif
        cityMeleeFacing = direction;
        cityMeleeOrigin = transform.position;
        PlayerAbilities other = foe == null ? null : foe.GetComponent<PlayerAbilities>();
        if (other != null && other.cityMelee != null &&
            CityCombatKit.CanClash(cityMeleeOrigin, direction, other.cityMeleeOrigin, other.cityMeleeFacing) &&
            !Physics.Linecast(cityMeleeOrigin, other.cityMeleeOrigin, 1 << 3, QueryTriggerInteraction.Ignore))
        {
            if (ColiseumMap.Selected)
            {
                clashFollowupUntil = other.clashFollowupUntil = Time.time + 1f;
                if (isServer) ShowSwordContest();
            }
            other.StopCoroutine(other.cityMelee);
            other.cityMelee = null;
            Vector3 separation = (cityMeleeOrigin-other.cityMeleeOrigin).normalized;
            state.ServerPushOwner(separation*10f + Vector3.up*2f);
            foe.ServerPushOwner(-separation*10f + Vector3.up*2f);
            ObserversCityClash((cityMeleeOrigin+other.cityMeleeOrigin)*0.5f);
            return;
        }
        cityMelee = StartCoroutine(ServerFinishCityMelee(state, foe, direction, cityMeleeOrigin));
#endif
    }

    private IEnumerator ServerFinishCityMelee(BoundaryPlayerState caster, BoundaryPlayerState foe,
        Vector3 direction, Vector3 origin)
    {
        if (ColiseumMap.Selected && Time.inFixedTimeStep && CanUseCpuPracticeControl)
        {
            // The CPU plans contact on the ball's physics timeline. Waiting until a
            // rendered frame can put the star entirely beyond Slice range under load.
            double contact = Time.fixedTimeAsDouble + CityCombatKit.ClashWindow;
            do { yield return CityPhysicsStep; }
            while (Time.fixedTimeAsDouble + .000001 < contact);
        }
        else yield return new WaitForSeconds(CityCombatKit.ClashWindow);
        while (BoundaryMatchController.GameplayPaused) yield return null;
        cityMelee = null;
        if (CityCastLocked) yield break;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        if (ColiseumMap.Selected)
        {
            var match = BoundaryMatchController.Instance;
            var end = origin + direction * SliceAbility.Radius;
            if (Physics.SphereCast(origin,.8f,direction,out var surface,SliceAbility.Radius,1<<3,QueryTriggerInteraction.Ignore))
            {
                end=surface.point;
                match.ServerFracture(CityImpactKind.Slice,end,direction,56f,caster,0);
            }
            CityFractureWorld.InScene(gameObject.scene)?.BatChunks(match,caster,origin,end);
            match.SliceStar(caster,origin,direction,(end-origin).magnitude);
        }
#endif
        bool hit = false;
        var fighters = BoundaryPlayerState.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            foe = fighters[i];
            if (!caster.IsOpponent(foe) || !CanReceiveServerAbilityDamage(foe) ||
                Mathf.Abs(origin.y - foe.transform.position.y) >= 3f ||
                !SliceAbility.IsInSlash(origin,direction,foe.transform.position) ||
                Physics.Linecast(origin,foe.transform.position,1<<3,QueryTriggerInteraction.Ignore) ||
                !foe.ServerTryApplyCityHit(caster, SliceAbility.Damage, Vector3.zero, AbilityId.Slice)) continue;
            if (!hit) caster.ServerPushOwner(AbilityKnockback.SliceAttacker(direction));
            hit = true;
            foe.ServerPushOwner(AbilityKnockback.SliceVictim(origin,direction,foe.transform.position));
            foe.GetComponent<PlayerAbilities>()?.ServerNotifySliceVictim();
        }
        ObserversPlaySlice(origin,direction,hit);
    }

    private readonly System.Collections.Generic.List<GameObject> localWaves = new(3);

    private IEnumerator ServerTravelCityWave(Vector3 origin, Vector3 direction,
        BoundaryPlayerState caster, BoundaryPlayerState foe)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        float distance=0f;
        int damaged = 0;
        bool cut = false;
#if !BOUNDARY_LEGACY_METROPOLIS
        bool didReflect=false;
#endif
        while (distance < CityCombatKit.WaveRange && caster.State != BoundaryKnockoutState.Consumed)
        {
            yield return CityPhysicsStep;
            if (BoundaryMatchController.Instance == null || BoundaryMatchController.Instance.PhaseBreakFrozen) continue;
            float next=Mathf.Min(CityCombatKit.WaveRange,distance+CityCombatKit.WaveSpeed*Time.fixedDeltaTime);
            Vector3 from=origin+direction*distance, to=origin+direction*next;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected && !didReflect && CityCombatImpact.TryReflect(caster,from,direction,next-distance,
                    out var parrier,out var contact,out var bounce))
            {
                float travelled=distance+Vector3.Distance(from,contact);
                direction=bounce.normalized;
                origin=contact-direction*travelled+direction*0.01f;
                from=contact; to=origin+direction*next;
                foe=caster; caster=parrier; didReflect=true;
                BoundaryMatchController.Instance.AwardControl(parrier,DomainOverthrowRules.ClashAward);
            }
#endif
            if (CityBaseBlocksShot(from,to)) yield break;
            if (!cut && Physics.SphereCast(from, 1.4f, direction, out var wall, next-distance,
                    1<<3, QueryTriggerInteraction.Ignore) && (ColiseumMap.Selected || BoundarySkyline.IsSurface(wall.collider)))
            {
                BoundaryMatchController.Instance.ServerFracture(CityImpactKind.Slice,wall.point,direction,45f,caster,0);
                cut=true;
            }
            // A wave can pass through the breach it just made. A second facade
            // or cell that survived the cut still shields the fighter behind it.
            bool stopped = Physics.Linecast(from, to, out var obstacle, 1 << 3,
                QueryTriggerInteraction.Ignore);
            if (stopped) to = obstacle.point;
            if (ColiseumMap.Selected)
            {
                var match=BoundaryMatchController.Instance;
                CityFractureWorld.InScene(gameObject.scene)?.BatChunks(match,caster,from,to);
                match.StarImpulse(caster,from,direction,(to-from).magnitude,1.6f,24);
            }
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                foe = fighters[i];
                if (!caster.IsOpponent(foe) || !CanReceiveServerAbilityDamage(foe)) continue;
                int bit = 1 << (foe.Seat + 2);
                if ((damaged & bit) != 0 || !CityCombatKit.WaveCanReach(foe.transform.position, from, to, 1 << 3) ||
                    CityFractureWorld.ShieldBlocks(foe,from)) continue;
                damaged |= bit;
                if (foe.ServerTryApplyCityHit(caster,SliceAbility.Damage*1.4f, Vector3.zero, AbilityId.Slice))
                    foe.ServerPushOwner(direction*12f);
            }
            if (stopped) yield break;
            distance=next;
        }
#else
        yield break;
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [ObserversRpc]
    private void ObserversCityWave(Vector3 origin,Vector3 direction)
    {
        if (Application.isBatchMode) return;
        AbilityFeedback.NoteCast(AbilityId.Slice,isOwner,origin);
        SfxManager.PlayWorldClip(Resources.Load<AudioClip>("Boundary/SliceWave"), origin, .94f);
        StartCoroutine(ShowCityWave(origin,direction));
    }

    [ObserversRpc]
    private void ObserversCityClash(Vector3 point)
    {
        if (Application.isBatchMode) return;
        ImpactJuice.SliceBurstLines(point,GetInstanceID());
        ImpactJuice.Burst(point,new Color(2f,2.3f,4f),3.5f,0.18f,1.5f);
        AbilitySfx.PlayWorldAccent(AbilityId.Slice,true,point,1f);
    }
#endif
    private IEnumerator ShowCityWave(Vector3 origin,Vector3 direction)
    {
        GameObject wave=new GameObject("Flying shear crescent");
        localWaves.Add(wave);
        Destroy(wave, 5f); // Clean up if the caster despawns during flight.
        // A detached wave keeps its world width and does not inherit a dash or turn.
        wave.transform.SetPositionAndRotation(origin,Quaternion.LookRotation(direction));
        // World-space travel is independent of the caster once the release is accepted.
        var arc=wave.AddComponent<LineRenderer>();
        arc.useWorldSpace=false;
        arc.positionCount=17;
        arc.sharedMaterial=ImpactJuice.GlowLineMaterial();
        arc.startColor=new Color(1.8f,0.12f,4f); arc.endColor=new Color(0.22f,2f,4f);
        arc.widthMultiplier=.38f;
        arc.widthCurve = new AnimationCurve(new Keyframe(0, .04f), new Keyframe(.5f, 1), new Keyframe(1, .04f));
        if (EquippedSkinId == "flipshred") SkinCombatEffects.InkWave(arc, origin);
        var edge = new GameObject("White hot edge").AddComponent<LineRenderer>();
        edge.transform.SetParent(wave.transform, false);
        edge.sharedMaterial = ImpactJuice.GlowLineMaterial();
        edge.useWorldSpace = false;
        edge.positionCount = arc.positionCount;
        edge.startColor = edge.endColor = new Color(2f, 2.5f, 3f);
        edge.widthCurve = arc.widthCurve;
        edge.widthMultiplier = .13f;
        for(int i=0;i<arc.positionCount;i++)
        {
            float t=i/8f-1f;
            var vertex = new Vector3(t*CityCombatKit.WaveHalfWidth, t*.55f, 1.5f*(1-t*t));
            arc.SetPosition(i,vertex);
            edge.SetPosition(i,vertex + Vector3.forward*.12f);
            if (i != 0 && i != arc.positionCount-1) continue;
            var tint = i == 0 ? arc.startColor : arc.endColor;
            var trail = ImpactJuice.AddTrail(wave, tint, new Color(.4f,.1f,1f,0f), .17f, .085f);
            if (trail) trail.transform.localPosition = vertex;
        }
        ImpactJuice.Sparks(origin + direction, direction, arc.startColor, arc.endColor, 24, 18f, 48f, .1f, .24f);
        float elapsed = 0f;
        float previousTravel = 0f;
        bool sparked = false;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        ResolveFighters();
        bool didReflect=false;
#endif
        while (elapsed < CityCombatKit.WaveRange / CityCombatKit.WaveSpeed && wave != null)
        {
            if (CityPhaseFrozen) { yield return null; continue; }
            elapsed += Time.deltaTime;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            Vector3 from=origin+direction*previousTravel;
            float step=CityCombatKit.WaveSpeed*elapsed-previousTravel;
            if (ColiseumMap.Selected && !didReflect && CityCombatImpact.TryReflect(fieldCaster,from,direction,step,
                    out _,out var hitPoint,out var bounce))
            {
                float at=previousTravel+Vector3.Distance(from,hitPoint);
                direction=bounce.normalized;
                origin=hitPoint-direction*at+direction*0.01f;
                wave.transform.rotation=Quaternion.LookRotation(direction);
                didReflect=true;
            }
#endif
            Vector3 point = origin + direction * (CityCombatKit.WaveSpeed * elapsed);
            bool blocked = Physics.Linecast(ColiseumMap.Selected ? origin + direction * previousTravel : origin, point, out var obstacle, 1 << 3, QueryTriggerInteraction.Ignore);
            arc.enabled = edge.enabled = !blocked;
            if (blocked && !sparked)
            {
                sparked = true;
                ImpactJuice.Sparks(obstacle.point, obstacle.normal, new Color(0.15f, 1.4f, 2f),
                    Color.white, 22, 9f, 45f);
            }
            previousTravel = CityCombatKit.WaveSpeed * elapsed;
            wave.transform.position = point;
            if (blocked) break;
            yield return null;
        }
        localWaves.Remove(wave);
        if (wave != null) Destroy(wave);
    }

    private void ServerSpiderLaunch(BoundaryPlayerState caster, BoundaryPlayerState victim,
        int strike, Vector3 direction)
    {
        Vector3 impulse=CityCombatKit.SpiderVelocity(strike);
        if (strike<SpiderAbility.StrikeCount)
        {
            caster.ServerPushOwner(impulse);
            victim.ServerPushOwner(impulse);
        }
        else
        {
            victim.ServerPushOwner(impulse + Vector3.ProjectOnPlane(direction,Vector3.up).normalized*3f);
            if (Physics.Raycast(victim.transform.position,Vector3.down,out var floor,16f,1<<3))
                ServerSpiderCrater(floor.point,caster);
        }
    }

    private void ServerSpiderCrater(Vector3 point,BoundaryPlayerState caster)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        BoundaryMatchController.Instance?.ServerFracture(CityImpactKind.Spider,point,Vector3.down,42f,caster);
#endif
    }

    private void ServerCarveCity(Vector3 origin, Vector3 direction)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
#if !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected) { CarveStarFlare(origin,direction,GetComponent<BoundaryPlayerState>()); return; }
#endif
        BoundaryMatchController.Instance?.ServerFracture(CityImpactKind.Hollow,origin,direction,65f,GetComponent<BoundaryPlayerState>());
#endif
    }

    internal void ServerCityTelekinesis(AbilityId id, Vector3 center, Vector3 direction)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (!isServer || !isSpawned || CityCastLocked) return;
        if (ColiseumMap.Selected && id == AbilityId.RepelThrow && ResolveFighters())
        {
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var target = fighters[i];
                if (!fieldCaster.IsOpponent(target)) continue;
                var offset = target.transform.position - center;
                if (offset.sqrMagnitude > 7.5f * 7.5f ||
                    !CityShotAim.HasExposure(Physics.defaultPhysicsScene, center, target.transform.position)) continue;
                var impulse = offset.normalized * 36f + Vector3.up * 8f;
                CityCombatImpact.ArmSlam(target, fieldCaster, impulse);
                target.ServerPushOwner(impulse);
            }
        }
#endif
        var kind=id==AbilityId.AttractThrow ? CityImpactKind.Attract : CityImpactKind.Repel;
        var director = BoundaryMatchController.Instance;
        director?.ServerFracture(kind,center,direction,ColiseumMap.Selected ? 76f : 38f,GetComponent<BoundaryPlayerState>());
#if !BOUNDARY_LEGACY_METROPOLIS
        if (ColiseumMap.Selected && id==AbilityId.AttractThrow)
        {
            awaitingOrbitPulse=false;
            if (director && ResolveFighters())
            {
                objectiveWellCenter = center;
                PullObjectivesIntoWell(director);
                objectiveWellUntil = queuedOrbitRelease == Vector3.zero ? FieldTime + .65 : 0;
            }
            if (queuedOrbitRelease!=Vector3.zero)
                CityFractureWorld.InScene(gameObject.scene)?.ReleaseOrbit(fieldCaster,queuedOrbitRelease);
        }
#endif
#endif
    }
}

public sealed partial class BoundaryPlayerState
{
    partial void ServerOnCityHit(BoundaryPlayerState attacker, float damage)
    {
        if (attacker != null)
            GetComponent<PlayerAbilities>()?.ServerRecordCityHit(attacker.GetComponent<PlayerAbilities>(),damage);
    }
}
