#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using PurrNet;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class PlayerAbilities
{
    private readonly SyncVar<int> remainingOrbs = new(5, ownerAuth:false);
    private readonly SyncVar<double> parryUntil = new(0, ownerAuth:false);
    internal bool ShowingParry => parryUntil.value > FieldTime;
    private const int FieldCapacity = 9;
    private readonly SyncVar<CosmicAttachment> grappleAttachment = new(default,ownerAuth:false);
    private readonly SyncDictionary<int, CosmicFieldState> cosmicFields = new();
    private readonly RaycastHit[] placementHits = new RaycastHit[64];
    private readonly float[] storedEnergy = new float[FieldCapacity];
    private readonly CosmicFieldVisual[] fieldVisuals = new CosmicFieldVisual[FieldCapacity];
    private readonly float[] cosmicPressTime = new float[3];
    private int nextCosmicSerial, collapsingSerial=-1;
    private BoundaryPlayerState fieldCaster, fieldOpponent;
    private PlayerAbilities opponentKit;
    private PlayerMovement fieldMovement;
    private float nextCosmicHud;
    private readonly TMPro.TextMeshProUGUI[] tacticalStatus = new TMPro.TextMeshProUGUI[3];
    private readonly string[] previousSlotStatus = new string[3];
    private static int FieldSlot(AbilityId id) => id switch
    {
        AbilityId.Magnetar => 5,
        AbilityId.AccretionJet => 7, _ => -1
    };

#if DEVELOPMENT_BUILD && UNITY_STANDALONE
    internal bool PlaceLoopbackFields() =>
        ServerCosmicCast(AbilityId.AccretionJet,0,Vector3.down,false) &&
        ServerCosmicCast(AbilityId.Magnetar,2,Vector3.down,false) &&
        ServerCosmicCast(AbilityId.Magnetar,2,(Vector3.down+Vector3.right*0.18f).normalized,false);

    internal bool PlaceLoopbackDistrictFields() =>
        ConfigureCpuLoadout(new[] {AbilityId.Charge, AbilityId.Magnetar}) &&
        ServerCosmicCast(AbilityId.Magnetar,1,Vector3.down,false);

    internal bool SawLoopbackDistrictFields => cosmicFields.ContainsKey(5);
    internal bool LoopbackFieldsCleared => cosmicFields.Count == 0;

    internal bool TryLoopbackFields(out float error)
    {
        error = 0f;
        if (!cosmicFields.TryGetValue(7,out var beacon) ||
            !cosmicFields.TryGetValue(5,out var poles) || !poles.paired) return false;
        var bus = ColiseumHoverBus.Active;
        if (bus == null) return false;
        foreach (var attachment in new[]{beacon.first,poles.first,poles.second})
        {
            if (attachment.support != 1 || !attachment.TryResolve(transform,null,out var world)) return false;
            error = Mathf.Max(error,Vector3.Distance(world,bus.Car(0).TransformPoint(attachment.point)));
        }
        return true;
    }
#endif

    private Vector3 objectiveWellCenter;
    private double objectiveWellUntil;
    private bool awaitingOrbitPulse;
    private Vector3 queuedOrbitRelease;
    // Reserved entry in the existing synchronized field dictionary. For this field, started
    // is deployment time and launchTime is the instant the server accepts the shot.
    private const int GravityWellSlot = 8;
    private const float GravityWellAimRange = 120f;
    private const float GravityWellEmptyRange = 24f;
    private const float GravityWellOrbSpeed = 64f;
    private const float GravityWellMaxHold = 20f;
    private int autoReleasedWell = -1;
    private Vector3 gravityWellTarget;
    private double nextWellCapture;
    private int gravityWellEquippedSlot = -1;
    private bool wellRecastHeld, awaitingWellDeployment;
    private CosmicFieldVisual gravityWellVisual;

    private Vector3 LocalWellAimDirection()
    {
        var camera = GetLocalCameraController();
        if (!camera) return transform.forward;
        Ray ray = camera.CrosshairRay();
        if (!RaycastPlacement(ray.origin, ray.direction, GravityWellAimRange, out var hit, WellAimMask))
            return ray.direction;
        Vector3 delta = hit.point - GravityWellEye(ray.direction);
        return delta.sqrMagnitude > .0001f ? delta.normalized : ray.direction;
    }

    private static int? wellAimMask;
    private static int WellAimMask => wellAimMask ??= ~(1 << LayerMask.NameToLayer("Debris"));

    private Vector3 LocalWellAimTarget()
    {
        var camera = GetLocalCameraController();
        Ray ray = camera ? camera.CrosshairRay() : new Ray(transform.position, transform.forward);
        return RaycastPlacement(ray.origin, ray.direction, GravityWellAimRange, out var hit, WellAimMask)
            ? hit.point : ray.GetPoint(GravityWellAimRange);
    }

    private void PressGravityWell(int slot)
    {
        // Latch the gesture so an auto-fired orb cannot turn a late finger-up
        // into a new deployment, even after its flight has ended.
        wellRecastHeld = cosmicFields.ContainsKey(GravityWellSlot) || awaitingWellDeployment;
    }

    private void ReleaseGravityWell(int slot)
    {
        bool recast = wellRecastHeld;
        wellRecastHeld = false;
        if (TryGetGravityWell(out var well))
        {
            awaitingWellDeployment = false;
            if (!well.launched)
                RequestCosmicCast(AbilityId.AttractThrow, slot, LocalWellAimTarget(), true);
            return;
        }
        if (recast && !awaitingWellDeployment) return;

        // A rapid second tap can beat replication. Send the release target
        // first, then let the server deploy only if the first cast was rejected.
        if (awaitingWellDeployment)
            RequestCosmicCast(AbilityId.AttractThrow, slot, LocalWellAimTarget(), true);
        awaitingWellDeployment = !isServer;
        RequestCosmicCast(AbilityId.AttractThrow, slot, LocalWellAimDirection(), false);
    }

    private bool ServerGravityWell(int slot, Vector3 input, bool fire)
    {
        if (slot < 0) return false; // Discard obsolete charge-time aim updates.
        if (!isServer || !isSpawned || !ColiseumMap.Selected || CityCastLocked ||
            !ValidCombatSlot(slot, AbilityId.AttractThrow) || !IsFiniteVector(input) || !ResolveFighters())
            return false;

        var match = BoundaryMatchController.Instance;
        if (!match || match.gameObject.scene != gameObject.scene || Mathf.Abs(match.ClashOutcome) == 1) return false;
        double now = FieldTime;
        if (cosmicFields.TryGetValue(GravityWellSlot, out var well))
        {
            if (!fire || well.launched || slot != gravityWellEquippedSlot ||
                !ValidateGravityWellTarget(input, well.direction, out gravityWellTarget)) return false;
            LaunchGravityWell(well, now);
            return true;
        }

        float lengthSquared = input.sqrMagnitude;
        if (fire || lengthSquared < .01f || lengthSquared > 1.01f ||
            !TryConsumeServerAbilityCooldown(AbilityId.AttractThrow)) return false;
        Vector3 aim = input.normalized;
        Vector3 eye = GravityWellEye(aim);
        PhysicsScene physics = gameObject.scene.GetPhysicsScene();
        eye = CityShotAim.ClipLaunch(physics, transform.position, eye, .2f);
        Vector3 anchor = GravityWellAnchor(eye, aim);
        well = new CosmicFieldState
        {
            ability = AbilityId.AttractThrow, serial = ++nextCosmicSerial,
            first = new CosmicAttachment { point = anchor },
            second = new CosmicAttachment { point = eye },
            direction = aim, started = now
        };
        gravityWellEquippedSlot = slot;
        gravityWellTarget = eye + aim * GravityWellAimRange;
        nextWellCapture = now;
        cosmicFields[GravityWellSlot] = well;
        if (owner.HasValue && serverAbilityCooldownEnds.TryGetValue(AbilityId.AttractThrow, out float until))
            ConfirmCosmicCooldown(owner.Value, slot, Mathf.Max(0f, until - Time.time));
        return true;
    }

    private Vector3 GravityWellAnchor(Vector3 eye, Vector3 aim)
    {
        // Keep the pull origin just outside the surface so the hit itself cannot occlude the pull.
        return RaycastPlacement(eye, aim, GravityWellAimRange, out var hit, WellAimMask)
            ? hit.point + hit.normal * .025f
            : eye + aim * GravityWellEmptyRange;
    }

    private Vector3 GravityWellEye(Vector3 direction) =>
        CityShotAim.CameraOrigin(transform.position, direction, transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.EyeHeight));

    private bool ValidateGravityWellTarget(Vector3 input, Vector3 fallback, out Vector3 target)
    {
        target = gravityWellTarget;
        Vector3 aim = input - transform.position;
        Vector3 eye = GravityWellEye(aim.sqrMagnitude > .001f ? aim.normalized : fallback);
        Vector3 delta = input - eye;
        float length = delta.magnitude;
        if (!(length > .01f && length <= GravityWellAimRange + 8f)) return false;
        // Preserve the rendered crosshair hit, including a fighter in front of cover.
        // Recheck nearer obstructions from the authoritative eye.
        target = RaycastPlacement(eye, delta / length, length, out var hit, WellAimMask) ? hit.point : input;
        return true;
    }

    private void LaunchGravityWell(CosmicFieldState well, double now)
    {
        // Rapid double taps fire from the travelling orb, before it reaches its anchor.
        Vector3 center = GravityWellPosition(well, now);
        Vector3 direction = gravityWellTarget - center;
        well.first = new CosmicAttachment { point = center };
        well.second = new CosmicAttachment { point = gravityWellTarget };
        well.velocity = direction.sqrMagnitude < .01f ? well.direction : direction.normalized;
        well.launchTime = now;
        well.launched = true;
        cosmicFields[GravityWellSlot] = well;
        CityFractureWorld.InScene(gameObject.scene)?.FireGravityWell(fieldCaster, well, gravityWellTarget,
            GravityWellDamage(well.siphon), now);
    }

    internal static Vector3 GravityWellPosition(CosmicFieldState well, double now) =>
        Vector3.MoveTowards(well.second.point, well.first.point,
            Mathf.Max(0f, (float)(now - well.started)) * GravityWellOrbSpeed);

    // Only a single accepted direct hit from each volley is applied per opponent.
    internal static float GravityWellDamage(int captured) =>
        Mathf.Lerp(18f, 65f, captured / (float)CityFractureWorld.WellVolleyCount);

    internal bool TryGetGravityWell(out CosmicFieldState well) => cosmicFields.TryGetValue(GravityWellSlot, out well);

    private void StepGravityWell(CosmicFieldState well, double now)
    {
        if (CityCastLocked || !ValidCombatSlot(gravityWellEquippedSlot, AbilityId.AttractThrow))
        {
            CityFractureWorld.InScene(gameObject.scene)?.ClearGravityWell(fieldCaster);
            cosmicFields.Remove(GravityWellSlot);
            return;
        }
        if (well.launched)
        {
            if (now >= well.launchTime + CityFractureWorld.GravityWellFlightSeconds)
                cosmicFields.Remove(GravityWellSlot);
            return;
        }

        var city = CityFractureWorld.InScene(gameObject.scene);
        Vector3 center = well.first.point;
        float hold = (float)(now - well.started);
        // Remote owners send one final crosshair sample via the normal release request.
        // Allow its transit before falling back to the original aim on a missing request.
        float deadline = GravityWellMaxHold + (isOwner ? 0f : .25f);
        if (hold >= deadline || (fieldCaster.IsCpu && hold >= 2.5f))
        {
            if (isOwner && !fieldCaster.IsCpu)
                ValidateGravityWellTarget(LocalWellAimTarget(), well.direction, out gravityWellTarget);
            LaunchGravityWell(well, now);
            return;
        }
        if (fieldCaster.IsCpu && fieldOpponent)
            gravityWellTarget = fieldOpponent.transform.position + Vector3.up * .5f;
        if (GravityWellPosition(well, now) != center) return;
        BoundaryMatchController.Instance?.PullFreeStarIntoWell(fieldCaster, center, Time.fixedDeltaTime);
        if (city && now >= nextWellCapture)
        {
            bool firstPulse = nextWellCapture == well.started;
            nextWellCapture = now + .10;
            int captured = city.CaptureGravityWell(fieldCaster, center, now);
            if (firstPulse)
            {
                city.ImplodeStructure(center, well.direction);
                captured = city.CaptureGravityWell(fieldCaster, center, now);
            }
            // Reuse the field's replicated energy count. Filler shards only exist after launch.
            if (well.siphon != captured)
            {
                well.siphon = captured;
                cosmicFields[GravityWellSlot] = well;
            }
        }
    }

    [ServerRpc]
    private void RequestOrbitGrip(int slot,Vector3 aim,bool begin)
    {
        if (!ColiseumMap.Selected || !isServer || CityCastLocked || !ValidCombatSlot(slot,AbilityId.AttractThrow) ||
            !IsFiniteVector(aim) || aim.sqrMagnitude < 0.01f || !ResolveFighters()) return;
        if (!begin)
        {
            objectiveWellUntil = 0;
            if (awaitingOrbitPulse) queuedOrbitRelease=aim.normalized;
            else CityFractureWorld.InScene(gameObject.scene)?.ReleaseOrbit(fieldCaster,aim.normalized);
            return;
        }
        ServerActivateAbility(AbilityId.AttractThrow,transform.position,aim.normalized);
        if (owner.HasValue && serverAbilityCooldownEnds.TryGetValue(AbilityId.AttractThrow,out var until))
            ConfirmCosmicCooldown(owner.Value,slot,Mathf.Max(0f,until-Time.time));
    }

    private bool ResolveFighters()
    {
        if (fieldCaster == null) fieldCaster = GetComponent<BoundaryPlayerState>();
        if (fieldMovement == null) fieldMovement = GetComponent<PlayerMovement>();
        if (fieldOpponent != null && (!fieldOpponent.isSpawned || !fieldOpponent.isActiveAndEnabled || !fieldCaster.IsOpponent(fieldOpponent)))
        { fieldOpponent = null; opponentKit = null; }
        if (fieldOpponent == null && BoundaryPlayerState.TryGetOpponent(fieldCaster, out fieldOpponent))
            opponentKit = fieldOpponent.GetComponent<PlayerAbilities>();
        return fieldCaster != null;
    }

    private double FieldTime => BoundaryMatchController.Instance != null ? BoundaryMatchController.Instance.NetworkTime : Time.timeAsDouble;

    [ServerRpc]
    private void RequestCosmicCast(AbilityId ability, int slot, Vector3 aim, bool alternate) =>
        ServerCosmicCast(ability, slot, aim, alternate);

    private bool ServerCosmicCast(AbilityId ability, int slot, Vector3 aim, bool alternate)
    {
        if (ability == AbilityId.AttractThrow) return ServerGravityWell(slot, aim, alternate);
        if (!isServer || !isSpawned || !ColiseumMap.Selected || CityCastLocked ||
            slot < 0 || slot >= slots.Length || slots[slot] != ability ||
            !IsFiniteVector(aim) || aim.sqrMagnitude < 0.001f || !ResolveFighters()) return false;
        var match = BoundaryMatchController.Instance;
        if (match == null || Mathf.Abs(match.ClashOutcome) == 1) return false;
        if (ability == AbilityId.Echo) return ServerPressEcho(slot);
        int key = FieldSlot(ability);
        if (key < 0) return false;
        aim.Normalize();
        Vector3 eye = transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        var foe = fieldOpponent != null ? fieldOpponent.transform : null;
        bool active = cosmicFields.TryGetValue(key, out var field);
        if (ability == AbilityId.Magnetar && active && field.paired)
        {
            if (field.first.TryResolve(transform, foe, out var a) && field.second.TryResolve(transform, foe, out var b))
            {
                var targets = BoundaryPlayerState.Fighters;
                for (int i = 0; i < targets.Count; i++)
                    if (fieldCaster.IsOpponent(targets[i]) && CosmicFieldRules.SegmentDistance(
                        targets[i].transform.position, a, b) <= ColiseumCosmicAbility.MagnetarHitRadius)
                        HitField(targets[i], AbilityId.Magnetar, 30f, aim * 13f);
                BoundaryMatchController.Instance?.StarImpulse(fieldCaster, a, (b - a).normalized,
                    (b - a).magnitude, ColiseumCosmicAbility.MagnetarStarRadius, 35f);
                CityFractureWorld.InScene(gameObject.scene)?.SurgeMagnetar(a,b,ColiseumCosmicAbility.MagnetarHitRadius);
                CosmicSurge(a, b);
            }
            cosmicFields.Remove(key);
            return true;
        }

        float reach = ability == AbilityId.AccretionJet ? 550f : 100f;
        if (!RaycastPlacement(eye, aim, reach, out var hit)) return false;
        Vector3 placement = hit.point + hit.normal * .12f;
        var attachment = CosmicAttachment.Capture(placement, hit.collider, transform, foe);
        if (ability == AbilityId.Magnetar && active)
        {
            if (attachment.TryResolve(transform,foe,out var south)) ShowPolePlant(south);
            field.second = attachment;
            field.paired = true;
            cosmicFields[key] = field;
            return true;
        }
        if (cosmicFields.ContainsKey(key) || !TryConsumeServerAbilityCooldown(ability)) return false;
        if (ability == AbilityId.AccretionJet) lastJetPosition = placement;
        Vector3 direction = Vector3.ProjectOnPlane(aim, Vector3.up);
        if (direction.sqrMagnitude < 0.001f) direction = fieldMovement.CityFacing;
        field = new CosmicFieldState { ability = ability, first = attachment, direction = direction.normalized,
            serial = ++nextCosmicSerial, started = FieldTime };
        cosmicFields[key] = field;
        if (ability == AbilityId.Magnetar && attachment.TryResolve(transform,foe,out var north)) ShowPolePlant(north);
        storedEnergy[key] = 0;
        if (owner.HasValue) ConfirmCosmicCooldown(owner.Value, slot, CityCooldown(GetCooldownDuration(ability)));
        return true;
    }

    [TargetRpc]
    private void ConfirmCosmicCooldown(PlayerID recipient, int slot, float duration)
    {
        if (slot >= 0 && slot < 3)
        {
            BoundaryHUD.ActionHint(this, null);
            cooldownVisuals[slot]?.BeginCooldown(duration);
        }
    }

    private void AdvanceDomainRecovery()
    {
        var match = BoundaryMatchController.Instance;
        if (match == null || !match.OverthrowActive) return;
        bool domain = CityDomainActive && Vector3.Distance(transform.position,serverVoidPosition) <= VoidAbility.GravityRadius;
        float extra = (DomainOverthrowRules.RecoveryRate(match.HoldsDistrict(fieldCaster),domain) - 1f) * Time.fixedDeltaTime;
        if (extra <= 0f) return;
        if (isServer)
        {
            foreach (var entry in ColiseumCosmicAbility.Tactical) AdvanceDeadline(entry.Id,extra);
            AdvanceDeadline(AbilityId.Dash,extra);
            AdvanceDeadline(AbilityId.Slice,extra);
            serverHollowCooldownUntil -= extra;
            serverGrappleCooldownUntil -= extra;
            for (int i=0;i<serverBaseChargeCooldownEnds.Length;i++) serverBaseChargeCooldownEnds[i] -= extra;
            if (registry.TryGet(AbilityId.Dash,out var move)) ((DashAbility)move).AdvanceRecovery(extra);
        }
        if (!isOwner) return;
        coliseumControls?.AdvanceRecovery(extra);
        for (int i=0;i<slotCooldownEnds.Length;i++)
        {
            if (slots[i] == AbilityId.Echo) continue;
            slotCooldownEnds[i] -= extra;
            cooldownVisuals[i]?.AdvanceRecovery(extra);
            dualCooldownVisuals[i]?.AdvanceRecovery(extra);
        }
        for (int i=0;i<localBaseChargeCooldownEnds.Length;i++) localBaseChargeCooldownEnds[i] -= extra;
    }

    private void AdvanceDeadline(AbilityId id,float extra)
    {
        if (serverAbilityCooldownEnds.TryGetValue(id,out float until) && until > Time.time)
            serverAbilityCooldownEnds[id] = until - extra;
    }

    private bool RaycastPlacement(Vector3 eye,Vector3 direction,float range,out RaycastHit hit, int mask = ~0)
    {
        int count = gameObject.scene.GetPhysicsScene().Raycast(eye,direction,placementHits,range,mask,QueryTriggerInteraction.Ignore);
        hit = default;
        float nearest = float.PositiveInfinity;
        for (int i=0;i<count;i++)
        {
            var candidate = placementHits[i];
            if (!candidate.collider || candidate.collider.transform.IsChildOf(transform) || candidate.distance >= nearest) continue;
            nearest = candidate.distance;
            hit = candidate;
        }
        return hit.collider != null;
    }

    private void HitField(BoundaryPlayerState victim, AbilityId ability, float damage, Vector3 impulse, bool reversed = false)
    {
        var source = reversed ? fieldOpponent : fieldCaster;
        if (victim == null || source == null || !victim.ServerTryApplyCityHit(source, damage, impulse, ability)) return;
        victim.RecordOverthrowDisplacement(source, impulse);
        victim.ServerPushOwner(impulse);
    }

    private void FixedUpdate()
    {
        if (!ColiseumMap.Selected || BoundaryMatchController.GameplayPaused || !isSpawned || !ResolveFighters()) return;
        if (isOwner || isServer)
        {
            TickEcho();
            AdvanceDomainRecovery();
        }
        if (!isServer) return;
        if (objectiveWellUntil > 0)
        {
            var director = BoundaryMatchController.Instance;
            if (!director || director.Stars.energized || fieldCaster.Respawning || CityCastLocked ||
                FieldTime >= objectiveWellUntil)
                objectiveWellUntil = 0;
            else
                PullObjectivesIntoWell(director);
        }
        var foe = fieldOpponent != null ? fieldOpponent.transform : null;
        if (cosmicFields.Count != 0)
        {
            double now = FieldTime;
            for (int key = 0; key < FieldCapacity; key++)
                if (cosmicFields.TryGetValue(key, out var field))
                {
                    if (key == GravityWellSlot) StepGravityWell(field, now);
                    else StepField(key, field, now, foe);
                }
        }
    }

    private void PullObjectivesIntoWell(BoundaryMatchController director)
    {
        director.StarImpulse(fieldCaster, objectiveWellCenter, Vector3.up, 0f,
            CityFractureRules.Radius(CityImpactKind.Attract), 85f * Time.fixedDeltaTime, tether: true);
    }

    // Only one jet can be armed per caster. Track moving anchors locally on the server.
    private Vector3 lastJetPosition;

    private void StepField(int key, CosmicFieldState field, double now, Transform foe)
    {
        Vector3 second = default;
        bool resolved = field.first.TryResolve(transform, foe, out var center);
        if (field.ability == AbilityId.AccretionJet)
        {
            if (resolved) lastJetPosition = center;
            else
            {
                // Detach once, preserving the original fuse, serial and ownership.
                center = lastJetPosition;
                field.first = new CosmicAttachment { point = center };
                cosmicFields[key] = field;
            }
        }
        else if (!resolved || (field.paired && !field.second.TryResolve(transform, foe, out second)))
        { cosmicFields.Remove(key); return; }
        float age = (float)(now - field.started);
        if (field.ability == AbilityId.Magnetar && field.paired && age < ColiseumCosmicAbility.Lifetime(field.ability))
        {
            Vector3 span = second - center;
            float length = span.magnitude;
            if (length > .05f)
                BoundaryMatchController.Instance?.StarImpulse(fieldCaster, center, span / length, length,
                    ColiseumCosmicAbility.MagnetarStarRadius, 18f * Time.fixedDeltaTime, tether: true);
        }
        if (field.launched)
        {
            float t = (float)(now - field.launchTime);
            Vector3 previous = center;
            float prior = Mathf.Max(0,t-Time.fixedDeltaTime);
            previous += field.velocity*prior+Physics.gravity*(0.5f*prior*prior);
            center += field.velocity * t + Physics.gravity * (0.5f * t * t);
            if (Physics.Linecast(previous,center,out var landing,1<<3,QueryTriggerInteraction.Ignore))
            {
                center = landing.point + landing.normal * 0.2f;
                field.first = CosmicAttachment.Capture(center,landing.collider,transform,foe);
                field.launched = false;
                field.velocity = Vector3.zero;
                cosmicFields[key] = field;
            }
            if (center.y <= BoundarySkyline.HorizonY) { cosmicFields.Remove(key); return; }
        }
        var victim = field.reversed ? fieldCaster : fieldOpponent;
        Vector3 delta = victim == null ? Vector3.one * 10000f : victim.transform.position - center;
        float distance = delta.magnitude;
        float lifetime=ColiseumCosmicAbility.Lifetime(field.ability);
        if (field.ability==AbilityId.WhiteDwarf && age>=lifetime-.45f && age<lifetime && collapsingSerial!=field.serial)
        {
            collapsingSerial=field.serial;
            CityFractureWorld.InScene(gameObject.scene)?.CollapseLoose(center);
            BoundaryMatchController.Instance?.StarImpulse(field.reversed ? fieldOpponent : fieldCaster,center,Vector3.up,0,14,-9,true);
        }
        if (age >= lifetime)
        {
            cosmicFields.Remove(key);
            var source = field.reversed ? fieldOpponent : fieldCaster;
            var targets = BoundaryPlayerState.Fighters;
            for (int i = 0; source && i < targets.Count; i++)
            {
                var target = targets[i];
                if (!source.IsOpponent(target)) continue;
                var offset = target.transform.position - center;
                if (field.ability == AbilityId.WhiteDwarf && offset.magnitude <= 18f + storedEnergy[key])
                    HitField(target, field.ability, 36f + storedEnergy[key], offset.normalized * 38f + Vector3.up * 8f, field.reversed);
                if (field.ability == AbilityId.AccretionJet && CityFractureRules.IsInsideJetRadius(offset))
                    HitField(target, field.ability, 38f, Vector3.down * 34f);
            }
            if (field.ability == AbilityId.AccretionJet || field.ability == AbilityId.WhiteDwarf)
            {
                var kind=field.ability==AbilityId.AccretionJet ? CityImpactKind.Jet : CityImpactKind.Dwarf;
                BoundaryMatchController.Instance?.ServerFracture(kind,center,Vector3.down,kind==CityImpactKind.Jet ? 76f : 84f,field.reversed ? fieldOpponent : fieldCaster);
                CosmicBurst(field.ability, center);
            }
            return;
        }
        if (foe == null) return;
        if (field.ability == AbilityId.WhiteDwarf && distance < 12f && fieldOpponent.RecentlyDisplaced)
        {
            storedEnergy[key] = Mathf.Min(10f, storedEnergy[key] + Time.fixedDeltaTime * 5);
            int level = Mathf.FloorToInt(storedEnergy[key]);
            if (level != field.siphon) { field.siphon=level; cosmicFields[key]=field; }
        }
    }

    [ObserversRpc(runLocally:true)]
    private void CosmicBurst(AbilityId id, Vector3 point)
    {
        if (id == AbilityId.AccretionJet) CityBaseScreen.BreakJetSupport(point, gameObject.scene);
        if (Application.isBatchMode) return;
        CosmicFieldVisual.Burst(id, point);
        AbilityFeedback.NoteCast(id,isOwner && fieldCaster && !fieldCaster.IsCpu,point);
        var camera = Cam.FindLocalOwner();
        if (!camera || !camera.GameplayCamera) return;
        float weight = AnimeImpactRig.DistanceWeight(Vector3.Distance(point, camera.GameplayCamera.transform.position), 85f);
        AnimeImpactRig.Present(camera, point, weight, .085f * weight, 9f * weight);
    }

    [ObserversRpc(runLocally:true)]
    private void ShowPolePlant(Vector3 point)
    {
        if (Application.isBatchMode) return;
        if (isOwner && fieldCaster != null && !fieldCaster.IsCpu) GetLocalCameraController()?.ShowThrowArm((point-transform.position).normalized);
        ImpactJuice.Streak(transform.position + Vector3.up,point,Color.white,Color.cyan,0.25f,0.13f);
        ImpactJuice.GroundBurst(point, Vector3.up, Color.cyan, 2f, 0.18f, 1f);
    }

    [ObserversRpc(runLocally:true)]
    private void CosmicSurge(Vector3 a, Vector3 b)
    {
        if (!isServer) CityFractureWorld.InScene(gameObject.scene)?.SurgeMagnetar(a,b,ColiseumCosmicAbility.MagnetarHitRadius);
        if (Application.isBatchMode) return;
        AbilityFeedback.NoteCast(AbilityId.Magnetar,isOwner && fieldCaster && !fieldCaster.IsCpu,a);
        ColiseumAudio.FieldCue("MagnetarBlast",(a+b)*.5f);
        CosmicFieldVisual.MagnetarDischarge(a,b);
    }

    internal bool LaunchDwarf(Vector3 from, Vector3 direction, bool enemy)
    {
        if (!isServer || !cosmicFields.TryGetValue(4,out var core) ||
            !core.first.TryResolve(transform, fieldOpponent != null ? fieldOpponent.transform : null, out var point)) return false;
        if (core.launched)
        {
            float age = (float)(FieldTime - core.launchTime);
            point += core.velocity * age + Physics.gravity * (0.5f * age * age);
        }
        if (Vector3.Distance(point, from) > 16f) return false;
        bool previouslyReversed = core.reversed;
        bool incoming = core.launched && Vector3.Dot(core.velocity, from - point) > 0f;
        core.first = new CosmicAttachment { point = point };
        core.reversed = enemy;
        core.launched = true;
        core.launchTime = FieldTime;
        core.velocity = direction.normalized * 22f + Vector3.up * 6f;
        cosmicFields[4] = core;
        // A melee shove or a second kick of an already redirected core is not a new parry.
        if (enemy && fieldOpponent != null && opponentKit != null && opponentKit.ShowingParry &&
            !previouslyReversed && incoming)
            BoundaryMatchController.Instance.AwardControl(fieldOpponent, DomainOverthrowRules.ClashAward);
        return true;
    }

    private void LateUpdate()
    {
        if (!ColiseumMap.Selected || BoundaryMatchController.GameplayPaused || !isSpawned || !ResolveFighters()) return;
        if (Application.isBatchMode) return;
        UpdateGravityWellVisual();
        var foe = fieldOpponent != null ? fieldOpponent.transform : null;
        double now = FieldTime;
        var support = grappleAttachment.value;
        if (grappleAbility != null && grappleAbility.IsActive && support.support != 0 &&
            support.TryResolve(transform, null, out var grapplePoint))
            grappleAbility.FollowMovingSupport(grapplePoint);
        if (isOwner && fieldCaster != null && !fieldCaster.IsCpu && Time.unscaledTime >= nextCosmicHud)
        {
            nextCosmicHud = Time.unscaledTime + 0.2f;
            UpdateTacticalStatus(now);
        }
        for (int key = 0; key < FieldCapacity; key++)
        {
            if (key == GravityWellSlot) continue;
            bool present = cosmicFields.TryGetValue(key, out var field);
            if (!present || !field.first.TryResolve(transform, foe, out var center))
            {
                // Keep the warning and its audio alive until the server's detached anchor arrives.
                if (present && field.ability == AbilityId.AccretionJet) continue;
                if (fieldVisuals[key] != null) { Destroy(fieldVisuals[key].gameObject); fieldVisuals[key] = null; }
                continue;
            }
            if (fieldVisuals[key] == null) fieldVisuals[key] = CosmicFieldVisual.Create(transform,field);
            field.second.TryResolve(transform, foe, out var second);
            fieldVisuals[key].Draw(field, center, second, now, fieldCaster, fieldOpponent, field.siphon);
        }
    }
    private void UpdateGravityWellVisual()
    {
        if (!gravityWellVisual)
            gravityWellVisual = CosmicFieldVisual.Create(transform, new CosmicFieldState { ability = AbilityId.AttractThrow });
        bool active = TryGetGravityWell(out var well);
        if (active) awaitingWellDeployment = false;
        if (active && !well.launched && isOwner && !isServer && autoReleasedWell != well.serial &&
            FieldTime - well.started >= GravityWellMaxHold)
        {
            autoReleasedWell = well.serial;
            int slot = System.Array.IndexOf<AbilityId?>(slots, AbilityId.AttractThrow);
            if (slot >= 0) RequestCosmicCast(AbilityId.AttractThrow, slot, LocalWellAimTarget(), true);
        }
        if (gravityWellVisual.gameObject.activeSelf != active)
            gravityWellVisual.gameObject.SetActive(active);
        if (active) gravityWellVisual.DrawGravityWell(well, FieldTime);
    }

    private void UpdateTacticalStatus(double now)
    {
        for (int slot = 0;slot < slots.Length;slot++)
        {
            var choice = slots[slot];
            if (!choice.HasValue) continue;
            var btn = GetAbilityButton(slot);
            if (btn == null) continue;
            if (tacticalStatus[slot] == null)
            {
                var rect = (RectTransform)new GameObject("Tactical status",typeof(RectTransform),typeof(TMPro.TextMeshProUGUI)).transform;
                rect.SetParent(btn.transform,false);
                rect.anchorMin = new Vector2(-0.12f,0);
                rect.anchorMax = new Vector2(1.12f,0.44f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var label = rect.GetComponent<TMPro.TextMeshProUGUI>();
                UIStyle.ApplyText(label,22,Color.white,TMPro.FontStyles.Bold);
                label.enableWordWrapping = false;
                label.enableAutoSizing = true; label.fontSizeMin = 9; label.fontSizeMax = 22;
                label.alignment = TMPro.TextAlignmentOptions.Center;
                label.color = Color.white;
                label.raycastTarget = false;
                tacticalStatus[slot] = label;
                var sigil=(RectTransform)new GameObject("Cosmic icon",typeof(RectTransform),typeof(CosmicSigil)).transform;
                sigil.SetParent(btn.transform,false); sigil.anchorMin = new Vector2(0.23f,0.42f); sigil.anchorMax = new Vector2(0.77f,0.96f);
                sigil.offsetMin=sigil.offsetMax=Vector2.zero;
                var pop = sigil.gameObject.AddComponent<EZReadyPop>();
                pop.enabled = false;
                if (cooldownVisuals[slot]) cooldownVisuals[slot].readyPop = pop;
                if (dualCooldownVisuals[slot]) dualCooldownVisuals[slot].readyPop = pop;
                var glyph = sigil.GetComponent<CosmicSigil>();
                glyph.ability = choice.Value; glyph.raycastTarget = false; glyph.color = ColiseumResonancePillar.Cyan;
            }
            string name = choice.Value switch
            {
                AbilityId.AttractThrow => TryGetGravityWell(out var well) && !well.launched
                    ? (wellRecastHeld ? "Release to fire" : "Hold to aim") : "Well", AbilityId.RepelThrow => "Parry",
                AbilityId.Hollow => "Flare", AbilityId.BlackThrow => "Orb",
                AbilityId.Base => "Platform", AbilityId.Teleport => "Wormhole",
                AbilityId.Void => "Void", AbilityId.WhiteDwarf => "Dwarf",
                AbilityId.Magnetar => "Magnetar",
                AbilityId.AccretionJet => "Jet",
                _ => choice.Value.ToString()
            };
            if (choice == AbilityId.Magnetar && cosmicFields.TryGetValue(5,out var pole)) name = pole.paired ? "Surge ready" : "North · 1/2";
            if (choice == AbilityId.Echo && echoShadow) name = "Recall " + Mathf.Max(0, Mathf.CeilToInt((float)(echoDisplayUntil-now))) + "s";
            if (choice == AbilityId.Void) name = "Void " + Mathf.RoundToInt(100*CityCharge/CityCombatKit.DomainCapacity) + "%";
            if (name == previousSlotStatus[slot]) continue;
            tacticalStatus[slot].text = previousSlotStatus[slot] = name;
        }
    }

    internal bool CpuMagnetarTarget(Vector3 objective, Vector3 target, out Vector3 aim)
    {
        aim = objective;
        if (!cosmicFields.TryGetValue(5,out var field)) return true;
        if (!field.paired) { aim = target; return true; }
        if (fieldOpponent == null || !field.first.TryResolve(transform,fieldOpponent.transform,out var a) ||
            !field.second.TryResolve(transform,fieldOpponent.transform,out var b)) return false;
        return CosmicFieldRules.SegmentDistance(fieldOpponent.transform.position,a,b) <= 3f;
    }

    private void RemoveAttachedToOpponent()
    {
        if (!isServer || !isSpawned) return;
        for (int i=0;i<FieldCapacity;i++)
            if (cosmicFields.TryGetValue(i,out var field) &&
                (field.first.support == 5 || (field.paired && field.second.support == 5))) cosmicFields.Remove(i);
    }

    private void ClearCosmicFields()
    {
        objectiveWellUntil = 0;
        autoReleasedWell = -1;
        wellRecastHeld = awaitingWellDeployment = false;
        if (gravityWellVisual) gravityWellVisual.gameObject.SetActive(false);
        ClearEcho();
        if (isServer && fieldCaster) CityFractureWorld.InScene(gameObject.scene)?.ClearGravityWell(fieldCaster);
        if (isServer && isSpawned)
        {
            opponentKit?.RemoveAttachedToOpponent();
            cosmicFields.Clear();
        }
        foreach (var visual in fieldVisuals) if (visual != null) Destroy(visual.gameObject);
        System.Array.Clear(fieldVisuals,0,fieldVisuals.Length);
       
        fieldMovement?.ClearTidalDrag();
    }
}
#endif
