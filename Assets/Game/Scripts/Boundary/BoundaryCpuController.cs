using PurrNet;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A server-only brain on the existing player prefab. Decision ticks are
/// bounded to 10 Hz in practice and 16.7 Hz for top-ranked duels; normal PlayerMovement owns physics, jumping and forces.
/// No NetworkBehaviour, RPC, extra client, service or downloaded model is added.
/// </summary>
[DisallowMultipleComponent]
public sealed class BoundaryCpuController : MonoBehaviour
{
    private const float ThinkInterval = 0.1f;
    private const string CpuSpawnPointTag = "CpuSpawnPoint";
    private static int previousLoadoutMask = -1;
    private struct Threat
    {
        public Vector3 position;
        public Vector3 velocity;
        public float radius;
    }

    private readonly Collider[] surroundings = new Collider[96];
    private readonly Threat[] threats = new Threat[96];
    private readonly RaycastHit[] castHits = new RaycastHit[32];
    private PlayerMovement movement;
    private BoundaryPlayerState state;
    private BoundaryPlayerState opponent;
    private PlayerMovement opponentMovement;
    private PlayerAbilities abilities;
    private PlayerAbilities opponentAbilities;
    private DashAbility dash;
    private Vector3 recoveryLanding;
    private bool airEmergency, hasRecoveryLanding, recoveryWithinReach;
    private Vector3 detourLanding;
    private float detourUntil;
    private Vector3 bridgeLanding;
    private float bridgeLeapUntil;
    private Vector3 bridgeAnchor;
    private float bridgeArrivedAt, bridgePullAt;
    private float nextLandingScan, cityCruise, brakeFlight, followBrakeUntil;
    private Collider brakePad;
    private Vector3 localBrakePoint;
    private bool requestBrake;
    private AbilityId[] loadout;
    private int nearbyCount;
    private float nextThinkAt;
    private float nextAbilityAt;
    // Negative for manual practice, tutorials, team fills and recording pilots.
    private float duelSkill = -1f;
    private float nextJumpAt;
    private float nextBaseRecoveryAt;
    private bool baseUsedSinceArenaLanding;
    private float stuckSince;
    private float lastUnstickAt;
    private Vector3 lastPosition, dropLanding;
    private enum ObjectiveTask { Collect, Deliver, Defend, Support }
    private int launchSample;
    private float launchUntil, launchCost, nextLaunchScan, lastPassAt = -30f;
    private Vector3 launchFoot, launchGoal, previousPass, previousRelease;
    private ObjectiveTask objectiveTask;
    private Vector3 navigationGoal, lastRouteProgressPosition;
    private float progressAt, nextSelfPass, nextRecoveryGrapple, objectiveRange, bestObjectiveRange;
    private float nextStarShotAt, watchShotUntil;
    private float footOffset = PlayerMovement.StandingCenterHeight;
    private float dropUntil, nextDropProbe;

    private Vector3 selectedDirection;
    private float strafeSign;
    private float maneuverStartedAt;
    private bool initialized;
#if UNITY_EDITOR
    private AbilityId? showcaseAbility;
    private float showcaseUntil;
    private float holdCameraAimUntil;
    private Vector3? showcaseWaypoint;
    private float waypointUntil;

    private void SeedDuelBrain(bool cpu)
    {
        var random = new System.Random(BoundaryDuelProbe.DecisionSeed(cpu));
        strafeSign = random.Next(2) == 0 ? -1f : 1f;
        maneuverStartedAt = Time.time - (float)random.NextDouble() * 3.6f;
    }

    public bool RequestPracticeShowcase(AbilityId ability)
    {
        if (!IsActivePracticePilot() || !HasAbility(ability))
            return false;
        showcaseAbility = ability;
        showcaseUntil = Time.time + 20f;
        return true;
    }

    public bool RequestPracticeWaypoint(Vector3 position)
    {
        if (!IsActivePracticePilot() || !TryFloor(position, out RaycastHit floor)) return false;
        showcaseWaypoint = floor.point;
        waypointUntil = Time.time + 20f;
        return true;
    }

    private bool IsActivePracticePilot() =>
        initialized && isActiveAndEnabled && movement != null && movement.IsPracticeAutopilot;
#endif

    public static bool TrySpawn(PlayerMovement human)
    {
        GameManager game = GameManager.I;
        NetworkManager net = NetworkManager.main;
        if (game == null || !game.IsCpuPractice || net == null || !net.isServer || !net.isClient ||
            human == null || !human.isOwner || human.IsCpuControlled) return false;
        if (game.TeamPractice)
        {
            if (!human.isSpawned) return false;
            var owner=human.GetComponent<BoundaryPlayerState>();
            if (owner.Seat==0) owner.AssignSeat(0);
            return FillTeamSeats(net,1);
        }
        BoundaryCpuController existing = FindFirstObjectByType<BoundaryCpuController>();
        if (existing != null)
            return existing.initialized && existing.movement.isSpawned &&
                !existing.movement.hasOwner && existing.movement.HasSimulationAuthority;
        if (!net.prefabProvider.TryGetPrefabData(human.prefabId, out PrefabData data)) return false;

        Transform cpuSpawnPoint = null;
        foreach (GameObject spawn in GameObject.FindGameObjectsWithTag(CpuSpawnPointTag))
        {
            if (spawn.scene != human.gameObject.scene) continue;
            if (cpuSpawnPoint != null)
            {
                Debug.LogError("[CPU] Game scene has multiple CPU spawn points.");
                return false;
            }
            cpuSpawnPoint = spawn.transform;
        }
        if (cpuSpawnPoint == null)
        {
            Debug.LogError("[CPU] Game scene is missing its CPU spawn point.");
            return false;
        }

        return Spawn(net, data, human, cpuSpawnPoint.position, cpuSpawnPoint.rotation, -1);
    }

    internal static bool FillTeamSeats(NetworkManager net, int humans)
    {
        if (!net.isServer || ColiseumAdmission.MatchCpus == 0 ||
            humans != ColiseumAdmission.MatchSeats - ColiseumAdmission.MatchCpus) return false;
        var fighters = BoundaryPlayerState.Fighters;
        PlayerMovement template = null;
        int occupied = 0;
        for (int i = 0; i < fighters.Count; i++)
        {
            var player = fighters[i];
            if (!player || !player.isSpawned || player.Seat == 0 || player.gameObject.scene != SceneManager.GetActiveScene()) continue;
            int index = (Mathf.Abs(player.Seat) - 1) * 2 + (player.Seat < 0 ? 1 : 0);
            if (index >= ColiseumAdmission.MatchSeats || (occupied & (1 << index)) != 0) return false;
            if (index < humans && player.hasOwner && !player.IsCpu)
                template = player.GetComponent<PlayerMovement>();
            else if (index < humans || !player.IsCpu || player.hasOwner) return false;
            occupied |= 1 << index;
        }
        int humanMask = (1 << humans) - 1;
        if ((occupied & humanMask) != humanMask || !template ||
            !net.prefabProvider.TryGetPrefabData(template.prefabId, out PrefabData data)) return false;
        for (int i = humans; i < ColiseumAdmission.MatchSeats; i++)
        {
            if ((occupied & (1 << i)) != 0) continue;
            var spawn = ColiseumAdmission.SpawnForSeat(i);
            if (!Spawn(net, data, template, spawn.position, spawn.rotation, i)) return false;
        }
        return true;
    }

    private static bool Spawn(NetworkManager net, PrefabData data, PlayerMovement human,
        Vector3 position, Quaternion rotation, int seat)
    {
        // Populate the immutable deck graph during opponent setup so the first combat frame stays smooth.
        if (BoundarySkyline.IsColiseum)
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(ColiseumCpuRoute).TypeHandle);

        // Instantiate directly so configuration happens before network callbacks.
        // Retain the registered prefab's complete identity layout and references.
        GameObject cpu = UnityProxy.InstantiateDirectly(data.prefab, position, rotation);
        SceneManager.MoveGameObjectToScene(cpu, human.gameObject.scene);
        cpu.name = GameManager.I && GameManager.I.CpuOpponentName != null ?
            GameManager.I.CpuOpponentName : "CPU (Beard)";
        BoundaryCpuController controller = cpu.AddComponent<BoundaryCpuController>();
        if (!controller.Initialize(human))
        {
            UnityProxy.DestroyDirectly(cpu);
            return false;
        }
        NetworkIdentity.Spawn(cpu, data.prefab, net);
        // The project's host spawn rules initially assign the local player.
        // CPU-marked setup callbacks ignore that transient ownership.
        if (controller.movement.hasOwner)
            cpu.GetComponent<NetworkIdentity>().RemoveOwnership(propagateToChildren: true);
        if (seat >= 0) controller.state.AssignSeat(seat);
        Debug.Log("[CPU] Beard opponent spawned with " + string.Join(", ", System.Array.ConvertAll(controller.loadout, AbilityRegistry.DisplayName)));
        return true;
    }

    private bool Initialize(PlayerMovement human)
    {
        movement = GetComponent<PlayerMovement>();
        dash = GetComponentInChildren<DashAbility>(true);
        state = GetComponent<BoundaryPlayerState>();
        abilities = GetComponent<PlayerAbilities>();
        opponentMovement = human;
        opponent = human.GetComponent<BoundaryPlayerState>();
        opponentAbilities = human.GetComponent<PlayerAbilities>();
        if (movement == null || state == null || abilities == null || opponent == null) return false;
        movement.ConfigureCpuControl();
        int trophies = GameManager.I.IsCpuPractice ? GameManager.I.FallbackCpuTrophies :
            ColiseumAdmission.Capacity == 2 && ColiseumAdmission.CpuCount == 1 ? ColiseumAdmission.DuelCpuTrophies : -1;
        duelSkill = BoundaryCpuRules.DuelSkill(trophies);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            loadout = duelSkill >= .6f && ColiseumMap.Selected
                ? BoundaryCpuRules.DuelLoadout(Random.Range(0, int.MaxValue))
                : BoundaryCpuRules.RandomLoadout(Random.Range(0, int.MaxValue));
            if (BoundaryCpuRules.LoadoutMask(loadout) != previousLoadoutMask)
                break;
        }
#if UNITY_EDITOR
        if (BoundaryDuelProbe.Armed) loadout = BoundaryDuelProbe.EnemyKit;
#endif
        previousLoadoutMask = BoundaryCpuRules.LoadoutMask(loadout);
        if (!abilities.ConfigureCpuLoadout(loadout)) return false;
        loadout = WithPermanentMoves(loadout);
        foreach (Camera camera in GetComponentsInChildren<Camera>(true))
        {
            camera.enabled = false;
            camera.tag = "Untagged";
        }
        foreach (AudioListener listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
        strafeSign = Random.value < 0.5f ? -1f : 1f;
        maneuverStartedAt = Time.time - Random.Range(0f, 3.6f);
        lastPosition = transform.position;
        stuckSince = Time.time;
#if UNITY_EDITOR
        if (BoundaryDuelProbe.Armed) SeedDuelBrain(true);
#endif
        initialized = true;
        return true;
    }

    private void FixedUpdate()
    {
        if (!initialized || !movement.HasSimulationAuthority || Time.time < nextThinkAt) return;
        nextThinkAt = Time.time + (duelSkill < 0 ? ThinkInterval : Mathf.Lerp(.16f, .06f, duelSkill));
        BoundaryMatchController match = BoundaryMatchController.Instance;
        if (state.Seat != 0)
        {
            BoundaryPlayerState.TryGetOpponent(state, out var target);
            // Intercept an enemy carrier even when their teammate is closer.
            if (match && match.Stars.carrier * state.Seat < 0)
            {
                var fighters = BoundaryPlayerState.Fighters;
                for (int i = 0; i < fighters.Count; i++)
                    if (state.IsOpponent(fighters[i]) && match.CarryingStar(fighters[i])) { target = fighters[i]; break; }
            }
            if (opponent != target)
            {
                opponent = target;
                opponentMovement = target ? target.GetComponent<PlayerMovement>() : null;
                opponentAbilities = target ? target.GetComponent<PlayerAbilities>() : null;
            }
        }
        if (opponent == null || state.State == BoundaryKnockoutState.Consumed ||
            (opponent.State == BoundaryKnockoutState.Consumed && match && !match.OverthrowActive) || match == null || match.Phase == BoundaryPhase.Waiting ||
            GameManager.I == null || GameManager.I.State != GameManager.GameState.Playing)
        {
            movement.SetCpuInput(Vector3.zero, false);
            return;
        }

#if UNITY_EDITOR
        if (BoundaryDuelProbe.Armed && !BoundaryDuelProbe.Running) return;
#endif
        Vector3 position = transform.position;
        Vector3 enemyPosition = opponent.transform.position;
        Vector3 enemyVelocity = opponentMovement.rb != null ? opponentMovement.rb.linearVelocity : Vector3.zero;
        float distance = Vector3.Distance(position, enemyPosition);
        footOffset = match.OverthrowActive ? movement.rb.position.y-movement.TransitPhysicsFeet.y :
            PlayerMovement.StandingCenterHeight;
        float safeRadius = GetSafeRadius(match);
        float preferredRange = abilities.CpuAbilityReady(AbilityId.Slice) ? 5f :
            abilities.CpuAbilityReady(AbilityId.Spider) ? 12f :
            abilities.CpuAbilityReady(AbilityId.Charge) ? ChargeAbility.ExplosionRadius + 10f :
            abilities.CpuAbilityReady(AbilityId.Hollow) || abilities.CpuAbilityReady(AbilityId.Bullseye) ? 18f : 10f;
#if UNITY_EDITOR
        if (showcaseAbility.HasValue && Time.time >= showcaseUntil)
        {
            Debug.Log($"[Practice Autopilot] No confirmed {AbilityRegistry.DisplayName(showcaseAbility.Value)} cast in the showcase window.");
            showcaseAbility = null;
        }
        if (showcaseAbility == AbilityId.Slice) preferredRange = Mathf.Min(5f, SliceAbility.Radius * 0.75f);
        if (showcaseAbility == AbilityId.Charge) preferredRange = Mathf.Max(20f, ChargeAbility.ExplosionRadius + 8f);
#endif
        if (match.OverthrowActive && (HasAbility(AbilityId.Hollow) || HasAbility(AbilityId.AccretionJet)))
            preferredRange = 17f;
        if (opponent.IsServerInvulnerable) preferredRange += 13f;
        else if (state.CurrentHealth < 25f) preferredRange += 5f;
        if (opponentAbilities != null && opponentAbilities.HasEquippedAbility(AbilityId.Slice) && distance < 7f &&
            !HasAbility(AbilityId.Slice)) preferredRange = 15f;

        Vector3 toEnemy = Vector3.ProjectOnPlane(enemyPosition - position, Vector3.up).normalized;
        Vector3 tangent = Vector3.Cross(Vector3.up, toEnemy) * strafeSign;
        Vector3 desired = BoundaryCpuRules.CombatHeading(toEnemy, distance, preferredRange, strafeSign,
            Time.time - maneuverStartedAt, !opponent.IsServerInvulnerable);
        Vector3 objectiveWaypoint = default;
        bool followObjectiveRoute = false;
        if (BoundarySkyline.Enabled)
        {
            Vector3 eye = position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
            Vector3 target = enemyPosition + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
            Vector3 shot = target - eye;
            bool visible = ClearShot(eye, shot.normalized, shot.magnitude);
            // Keep a stable firing perch for an available ranged commit instead
            // of stepping into a chasm while resolving a shot. Once the ability
            // is spent the same player resumes pursuit and threat-driven dodging.
            bool firingLane = visible && movement.IsStableGrounded && !opponent.IsServerInvulnerable &&
                distance > 15f && distance < 38f && (abilities.CpuAbilityReady(AbilityId.Bullseye) ||
                 abilities.CpuAbilityReady(AbilityId.Hollow) || abilities.CpuAbilityReady(AbilityId.Slice));
            if (match.OverthrowActive)
            {
                var stars = match.Stars;
                bool collectingRings = match.Rings.active;
                bool carry = match.CarryingStar(state);
                bool teamShot = !carry && match.TeamShotInFlight(state);
                if (bridgePullAt > 0)
                {
                    if (!stars.active || stars.energized || stars.bubble || stars.carrier != 0 ||
                        Time.time - bridgePullAt > .55f) bridgePullAt = 0;
                    else if (Time.time >= bridgePullAt &&
                             BridgeCable(match, bridgeAnchor, out var cable))
                    {
                        Face(cable);
                        abilities.CpuUseAbility(4, cable);
                        bridgePullAt = 0;
                    }
                }
                if (!carry) bridgeArrivedAt = 0;
                // Keep footing on the firing deck during a shot and ignition. Chasing a
                // projectile across a gap can strand the CPU below the next pickup.
                if ((stars.energized || teamShot || (!carry && stars.carrier == 0 && Time.time < watchShotUntil)) &&
                    movement.IsStableGrounded)
                {
                    movement.SetCpuInput(Vector3.zero, false);
                    stuckSince = progressAt = Time.time;
                    return;
                }
                var task=carry ? ObjectiveTask.Deliver : stars.carrier!=0 ? ObjectiveTask.Defend : ObjectiveTask.Collect;
                Vector3 goal=task==ObjectiveTask.Deliver ? stars.ship : task==ObjectiveTask.Collect ? stars.ball :
                    enemyPosition + Vector3.ClampMagnitude(enemyVelocity*.35f,5f);
                if (collectingRings) goal = match.RingGoal(position);
                // Challenge a visible leader before the Rift countdown expires.
                // Continue toward loose rings when a pickup can tie the score.
                if (collectingRings && duelSkill >= .6f && visible && distance < Mathf.Lerp(20f, 48f, duelSkill) &&
                    match.Rings.leader * match.RingSeat(state) < 0 &&
                    (goal - position).sqrMagnitude > 12f * 12f)
                {
                    task = ObjectiveTask.Defend;
                    goal = enemyPosition + Vector3.ClampMagnitude(enemyVelocity * .35f, 5f);
                }
                if (teamShot) task = ObjectiveTask.Support;
                else if (state.Seat != 0 && !carry)
                    ChooseTeamRole(match, position, enemyPosition, visible, ref goal, ref task);
                if (task == ObjectiveTask.Defend && !collectingRings && distance > 12f)
                {
                    Vector3 lane = Vector3.ProjectOnPlane(stars.ship - enemyPosition, Vector3.up);
                    Vector3 intercept = goal + Vector3.ClampMagnitude(lane, 7f);
                    if (TryFloor(intercept, out var deck) && Mathf.Abs(deck.point.y - enemyPosition.y) < 3f)
                        goal = deck.point;
                }
                bool changed = task != objectiveTask || (navigationGoal - goal).sqrMagnitude > 45f * 45f;
                if (changed)
                {
                    detourUntil = 0;
                    dropUntil = 0;
                    launchUntil = 0;
                    launchSample = 0;
                    if (carry && duelSkill >= 0)
                        nextStarShotAt = Time.time + Mathf.Lerp(.7f, .02f, duelSkill);
                    else if (carry && state.IsCpu && GameManager.I.IsCpuPractice && GameManager.I.LocalMatchesStarted <= 1)
                        nextStarShotAt = Time.time + .25f;
                }
                objectiveTask = task;
                float range = Vector3.Distance(position, goal);
                if (changed || range < bestObjectiveRange-2f || bestObjectiveRange <= 0)
                {
                    bestObjectiveRange=range;
                    lastRouteProgressPosition=position;
                    progressAt=Time.time;
                }
                navigationGoal=goal;
                objectiveRange=range;
                if (!collectingRings && task == ObjectiveTask.Collect && stars.carrier == 0 && range < StarMatchState.PickupRadius && Time.time >= watchShotUntil)
                    match.ServerStarAction(state, false, Vector3.forward, false);
                if (carry && Time.time >= nextStarShotAt)
                {
                    nextStarShotAt = Time.time + (duelSkill < 0 ? .2f : Mathf.Lerp(.32f, .06f, duelSkill));
                    Vector3 origin = position + Vector3.up * .5f;
                    float speed = CpuThrowSpeed;
                    Vector3 intercept = goal;
                    for (int lead = 0; lead < 3; lead++)
                    {
                        if (!StarMatchState.TryBlasterAim(intercept - origin, speed,
                            out _, out float leadTime)) break;
                        intercept = match.PredictDysonPosition(leadTime);
                    }
                    bool clear = TryClearStarThrow(origin, intercept, out var aim, out float flight);
                    if (!clear)
                        clear = TryClearStarThrow(origin, intercept + Vector3.up * (StarMatchState.DysonRadius * .6f), out aim, out flight);
                    if (clear && match.ServerStarAction(state, true, aim, false))
                        watchShotUntil = Time.time + flight + .15f;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
                    else if (!clear && (TryVolley(match, origin, goal, out aim, out var swing, out flight) ||
                        TryVolley(match, origin, goal + Vector3.up * (StarMatchState.DysonRadius * .6f), out aim, out swing, out flight)) &&
                        match.ServerStarAction(state, true, aim, false))
                    {
                        abilities.CpuVolleySlice(swing);
                        watchShotUntil = Time.time + flight + .15f;
                    }
#endif
                }
                if (carry && Time.time < watchShotUntil && movement.IsStableGrounded)
                {
                    movement.SetCpuInput(Vector3.zero, false);
                    return;
                }
                if (carry && Time.time >= watchShotUntil && BridgeEscape(match, goal))
                {
                    movement.SetCpuInput(Vector3.zero, false);
                    return;
                }
                if (carry && Time.time >= watchShotUntil && movement.IsStableGrounded &&
                    !movement.MovementSuppressed && detourUntil == 0)
                {
                    // The current firing position always gets the first attempt. If
                    // blocked, test one reachable alternative per decision interval.
                    if (Time.time >= nextLaunchScan)
                    {
                        nextLaunchScan = Time.time + (duelSkill < 0 ? .2f : Mathf.Lerp(.4f, .08f, duelSkill));
                        ScoutLaunch(match, goal, enemyPosition, visible);
                    }
                    if (Time.time < launchUntil)
                    {
                        if (!SupportedRoutePoint(launchFoot) || (launchGoal - goal).sqrMagnitude > 16f)
                            launchUntil = 0;
                        else
                        {
                            goal = launchFoot;
                            range = Vector3.Distance(movement.TransitPhysicsFeet, goal);
                            if (range < .95f)
                            {
                                // Settle inherited motion before taking the planned shot.
                                movement.SetCpuInput(Vector3.zero, false);
                                return;
                            }
                        }
                    }
                }
                if (stars.active || collectingRings)
                {
                    Vector3 toward=Vector3.ProjectOnPlane(goal-position,Vector3.up).normalized;
                    bool approach=range<19 && Mathf.Abs(goal.y-position.y)<6 &&
                        !Physics.Linecast(position+Vector3.up*.4f,goal,1<<3,QueryTriggerInteraction.Ignore);
                    if (Time.time < detourUntil && Vector3.Distance(movement.TransitPhysicsFeet, detourLanding) > 2f)
                    {
                        goal = detourLanding;
                        approach = false;
                    }
                    else detourUntil = 0;
                    desired = toward;
                    if (!approach)
                    {
                        objectiveWaypoint = detourUntil > 0 ? detourLanding : ColiseumCpuRoute.NextDeckPoint(movement.TransitPhysicsFeet, goal);
                        desired = Vector3.ProjectOnPlane(objectiveWaypoint - position, Vector3.up).normalized;
                        followObjectiveRoute = task != ObjectiveTask.Defend;
                        // On switchbacks a carrier moving toward the next landing can
                        // temporarily get farther from the sphere. Keep possession.
                        if (followObjectiveRoute && movement.IsStableGrounded &&
                            Vector3.Dot(position - lastRouteProgressPosition, desired) > 2f)
                        {
                            lastRouteProgressPosition = position;
                            progressAt = Time.time;
                        }
                    }
                }
                if ((stars.active || collectingRings) && !movement.MovementSuppressed)
                {
                    var foot=movement.TransitPhysicsFeet;
                    // A carrier can take a nearby pad if its opposite landing
                    // shortens the route to the objective.
                    if (range > 16f && Time.time >= launchUntil && Mathf.Abs(foot.y - ColiseumVortex.LandingY) < 2f)
                    {
                        const ColiseumDeviceKind jumpPad = ColiseumDeviceKind.JumpPad;
                        for (int i = 0; i < ColiseumMobility.Count(jumpPad); i++)
                        {
                            Vector3 pad = ColiseumMobility.Entry(jumpPad, i);
                            float approach = (pad - foot).sqrMagnitude;
                            if (approach >= 18f * 18f ||
                                Vector3.Distance(ColiseumMobility.Exit(jumpPad, i), goal) + Mathf.Sqrt(approach) >= range)
                                continue;
                            desired = Vector3.ProjectOnPlane(pad - foot, Vector3.up).normalized;
                            break;
                        }
                    }
                    // When a broken route strands a carrier, pass to supported ground,
                    // then use the normal empty-handed traversal kit to follow the ball.
                    bool ballInReach = !collectingRings && task == ObjectiveTask.Collect && CanReelStar(stars, position) &&
                        range > StarMatchState.PickupRadius &&
                        range < GrappleAbility.MaximumRange && abilities.CpuAbilityReady(AbilityId.Grapple) &&
                        !Physics.Linecast(position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight),
                            goal, 1 << 3, QueryTriggerInteraction.Ignore);
                    float stuckAfter = task == ObjectiveTask.Deliver ? 7f :
                        ColiseumCpuRoute.TurningOntoEastRamp(foot, goal) ? 6f : 2.5f;
                    if (Time.time >= watchShotUntil && Time.time >= launchUntil && detourUntil == 0 &&
                        (ballInReach || Time.time - progressAt > stuckAfter) && Time.time > nextRecoveryGrapple)
                    {
                        nextRecoveryGrapple=Time.time+1.5f;
                        bestObjectiveRange=range;
                        progressAt=Time.time;
                        if (ballInReach || !carry || !stars.bubble || !movement.IsStableGrounded || goal.y > foot.y + 7f)
                            TryRecoverObjective(navigationGoal,carry,match);
                        if (!ballInReach && movement.IsStableGrounded)
                        {
                            // Leave the blocked approach long enough to reach a different junction.
                            Vector3 side = Vector3.Cross(Vector3.up, desired) * strafeSign;
                            for (int i = 0; i < 2; i++, side = -side)
                            {
                                Vector3 probe = position + side * 8f;
                                if (!TryFloor(probe, out var deck) || Mathf.Abs(deck.point.y - foot.y) > 3f ||
                                    !SupportedRoutePoint((foot + deck.point) * .5f)) continue;
                                detourLanding = deck.point;
                                detourUntil = Time.time + 2f;
                                break;
                            }
                        }
                    }
                }
                if ((stars.active || collectingRings) && !stars.bubble && position.y-goal.y>7 && position.y>16 && Time.time>=nextDropProbe && Time.time>dropUntil)
                {
                    nextDropProbe=Time.time+1f;
                    float bestDrop=float.PositiveInfinity;
                    Vector3 travel=Vector3.ProjectOnPlane(goal-position,Vector3.up).normalized;
                    for (int i=0;i<36;i++)
                    {
                        float span=5f+8f*(i/12);
                        Vector3 offset=Quaternion.AngleAxis(i%12*30f,Vector3.up)*travel*span;
                        Vector3 probe=position+offset+Vector3.up;
                        if (Physics.Linecast(position,probe,1<<3,QueryTriggerInteraction.Ignore) ||
                            !Physics.Raycast(probe,Vector3.down,out var landing,60,1<<3,QueryTriggerInteraction.Ignore) ||
                            landing.normal.y<.8f || landing.point.y>position.y-5 || !StarMatchState.FighterInArena(landing.point)) continue;
                        float cost=(goal-landing.point).magnitude+Mathf.Abs(landing.point.y-goal.y)+span*.5f;
                        if (cost>=bestDrop) continue;
                        bestDrop=cost;
                        dropLanding=landing.point;
                        dropUntil=Time.time+1.5f+span/8f;
                    }
                }
                if (opponentAbilities != null && opponentAbilities.TryFindCosmicThreat(position,out var danger))
                    desired = Vector3.ProjectOnPlane(position-danger,Vector3.up).normalized;
            }
            else if (firingLane) desired = Vector3.zero;
            else if (BoundarySkyline.IsColiseum)
                desired = ColiseumPursuit(position, enemyPosition, preferredRange, visible, desired, true);
            else
                desired = BoundaryCpuCityRoute.Waypoint(position, enemyPosition, preferredRange, visible, desired, strafeSign);
        }
#if UNITY_EDITOR
        else if (movement.IsPracticeAutopilot && toEnemy.sqrMagnitude > 0.01f)
        {
            Vector3 eye = position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
            Vector3 target = enemyPosition + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
            Vector3 shot = target - eye;
            if (shot.sqrMagnitude > 0.01f && !ClearShot(eye, shot.normalized, shot.magnitude))
                desired = BoundaryCpuRules.PracticeClearViewHeading(toEnemy, strafeSign);
        }
#endif
        Vector3 inward = Vector3.ProjectOnPlane(match.ArenaCenter - position, Vector3.up).normalized;
        float radial = Vector3.ProjectOnPlane(position - match.ArenaCenter, Vector3.up).magnitude;
#if UNITY_EDITOR
        if (showcaseWaypoint.HasValue)
        {
            Vector3 waypoint = showcaseWaypoint.Value;
            Vector3 route = Vector3.ProjectOnPlane(waypoint - position, Vector3.up);
            if (Time.time >= waypointUntil || route.sqrMagnitude < 4f)
                showcaseWaypoint = null;
            else if (Vector3.ProjectOnPlane(waypoint - match.ArenaCenter, Vector3.up).magnitude < safeRadius)
                desired = route.normalized;
        }
#endif
        float expectedFloorY = match.PlatformSurfaceYAtRadius(radial);
        bool onBase = false;
        if (movement.IsStableGrounded && TryFloor(position, out RaycastHit support) &&
            Mathf.Abs(support.point.y - (position.y - footOffset)) < 1f)
        {
            onBase = support.collider.gameObject.name == BaseAbility.PlatformObjectName;
            if (!onBase) baseUsedSinceArenaLanding = false;
        }
        bool belowStage = !BoundarySkyline.Enabled && position.y < expectedFloorY - PlayerMovement.StandingCenterHeight * 0.65f;
        bool landingMissing = !TryFloor(position +
            Vector3.ProjectOnPlane(movement.rb != null ? movement.rb.linearVelocity : Vector3.zero,
                Vector3.up) * 0.55f, out _);
        if (belowStage || (!BoundarySkyline.Enabled && landingMissing) || radial > safeRadius || onBase)
            desired = inward;
        if (desired == Vector3.zero ||
            Vector3.ProjectOnPlane(position - lastPosition, Vector3.up).sqrMagnitude > 0.6f)
        {
            stuckSince = Time.time;
            lastPosition = position;
        }
        bool stuck = Time.time - stuckSince > 1.1f;
        if (stuck)
        {
            if (Time.time - lastUnstickAt > 0.8f)
            {
                strafeSign *= -1f;
                lastUnstickAt = Time.time;
                tangent = -tangent;
            }
            Vector3 wallEscape = FindWallEscape(position);
            desired = (desired + tangent + movement.WallRunNormal * 1.4f +
                wallEscape * 1.8f).normalized;
        }

        if (BoundarySkyline.Enabled)
        {
            UpdateAirRecovery(position);
            cityCruise = GetCityCruise(position, desired, match.OverthrowActive ? objectiveRange : distance);
        }
        SenseThreats(position);
        float bestScore = float.NegativeInfinity;
        Vector3 best = Vector3.zero;
        bool bestNeedsJump = false;
        // A stationary candidate lets the CPU brake rather than run into danger.
        for (int index = 0; index <= 16; index++)
        {
            float angle = index * Mathf.PI / 8f;
            Vector3 candidate = index == 16 ? Vector3.zero : new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            float score = ScoreMovement(candidate, desired, safeRadius, match, onBase, out bool needsJump);
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
                bestNeedsJump = needsJump;
            }
        }
        // A fighter on an authored promenade or station ramp can steer to its
        // next supported waypoint directly, including turns between steep flights.
        if (followObjectiveRoute && movement.IsStableGrounded && !stuck)
        {
            Vector3 feet = movement.TransitPhysicsFeet;
            Vector3 waypoint = objectiveWaypoint;
            Vector3 step = waypoint - feet;
            Vector3 planar = Vector3.ProjectOnPlane(step, Vector3.up);
            if (Vector3.Dot(planar.normalized, desired) > .95f &&
                planar.sqrMagnitude > .25f && planar.sqrMagnitude <= 36f &&
                SupportedRoutePoint(feet + step * .5f) && SupportedRoutePoint(waypoint))
            {
                best = planar.normalized;
                // The midpoint and landing are supported. Brake for the junction
                // itself instead of applying the blind ledge probe's climb limit.
                cityCruise = Mathf.Min(movement.maxSpeed, Mathf.Clamp(planar.magnitude / .4f, 3f, 12f));
                bestNeedsJump = false;
                stuck = false;
            }
        }
        if (movement.CanWallJump && (bestNeedsJump || stuck))
            best = (best + movement.WallRunNormal * 1.8f + inward * 0.4f).normalized;
        if (BoundarySkyline.Enabled && airEmergency && hasRecoveryLanding)
        {
            Vector3 fall = Vector3.ProjectOnPlane(recoveryLanding - position, Vector3.up);
            float hold = Mathf.Min(0.45f, BoundaryCpuRules.FallTime(position.y - footOffset -
                recoveryLanding.y, movement.rb.linearVelocity.y, PlayerMovement.GravityY));
            // Brake lateral knockback before reaching the landing, including when
            // the support is already directly underneath the fighter.
            Vector3 correction = fall - Vector3.ProjectOnPlane(movement.rb.linearVelocity, Vector3.up) * hold;
            best = correction.sqrMagnitude > 0.25f ? correction.normalized : Vector3.zero;
        }
        bool descending=match.OverthrowActive && Time.time<dropUntil && position.y>dropLanding.y+2;
        if (descending)
        {
            Vector3 travel=Vector3.ProjectOnPlane(dropLanding-position,Vector3.up);
            best=travel.sqrMagnitude>1 ? travel.normalized : Vector3.zero;
            // Hop over the low edge trim on top of the skybridge. Its collider
            // can leave the runner stationary even with a clear landing in view.
            bestNeedsJump=stuck && travel.sqrMagnitude>4;
            requestBrake=false;
        }
        // A shattered skybridge panel removes the midpoint used by deck
        // steering. Commit to the far lip instead of reversing in midair.
        if (followObjectiveRoute && objectiveTask == ObjectiveTask.Deliver && movement.IsStableGrounded &&
            Time.time >= nextJumpAt && Time.time >= bridgeLeapUntil && !movement.MovementSuppressed &&
            TryBridgeLeap(movement.TransitPhysicsFeet, navigationGoal, out bridgeLanding, out var duration, out var runUp))
        {
            best = Vector3.ProjectOnPlane(bridgeLanding - position, Vector3.up).normalized;
            cityCruise = Mathf.Min(movement.maxSpeed, 17f);
            if (!runUp) bridgeLeapUntil = Time.time + duration;
            bestNeedsJump = !runUp;
            stuck = false;
            detourUntil = 0;
        }
        if (Time.time < bridgeLeapUntil && SupportedRoutePoint(bridgeLanding))
        {
            Vector3 travel = Vector3.ProjectOnPlane(bridgeLanding - position, Vector3.up);
            best = travel.normalized;
            cityCruise = Mathf.Min(movement.maxSpeed, Mathf.Clamp(
                travel.magnitude / Mathf.Max(.2f, bridgeLeapUntil - Time.time) + 2f, 3f, 20f));
            requestBrake = false;
        }
        selectedDirection = best;
        Vector3 facing = match.OverthrowActive && objectiveTask != ObjectiveTask.Defend && best.sqrMagnitude > .01f
            ? best : toEnemy.sqrMagnitude > .01f ? toEnemy : best;
        if (facing.sqrMagnitude > 0.01f) Face(facing);
#if UNITY_EDITOR
        if (movement.IsPracticeAutopilot && Time.time >= holdCameraAimUntil)
        {
            // Frame the opponent from the player's eye rather than aiming from
            // root to root, which can point the camera into the floor when the
            // opponent falls. Ability requests retain their own exact aim.
            Vector3 eye = position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
            Vector3 target = enemyPosition + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
            Vector3 aim = target - eye;
            if (aim.sqrMagnitude > 0.01f) movement.PracticeAutopilotAim = aim.normalized;
        }
#endif
        bool jump = (movement.IsGrounded || movement.CanWallJump) &&
            !movement.MovementSuppressed && Time.time >= nextJumpAt &&
            (bestNeedsJump || (!descending && (stuck || (movement.IsWallRunning && landingMissing))));
        if (requestBrake && movement.CanCityAirBrake && Time.time >= nextJumpAt)
        {
            jump = true;
            requestBrake = false;
            followBrakeUntil = Time.time + brakeFlight + 0.28f;
        }
        if (jump) nextJumpAt = Time.time + 0.65f;
        Vector3 stick = best;
        if (BoundarySkyline.Enabled && !movement.MovementSuppressed)
            stick = BoundaryCpuRules.CitySteeringStick(best, cityCruise, movement.rb.linearVelocity, movement.acceleration);
        movement.SetCpuInput(stick, jump);
        // Cover the pickup from the station. A ranged attack during the opening
        // approach can fracture the only narrow connector under both teammates.
        bool collecting = match.OverthrowActive && match.Stars.bubble &&
            (objectiveTask == ObjectiveTask.Collect ||
             (objectiveTask == ObjectiveTask.Support && (position - match.Stars.ball).sqrMagnitude > 30f * 30f));
        if ((!collecting || distance <= SliceAbility.Radius || airEmergency) &&
            !match.TeamShotInFlight(state) && Time.time >= nextAbilityAt && Time.time >= watchShotUntil && !movement.MovementSuppressed && !match.CarryingStar(state))
            ChooseAbility(enemyPosition, enemyVelocity, distance, match, safeRadius);
        // Ability aiming may rotate the movement basis; keep world steering stable.
        movement.SetCpuInput(stick, false);
    }

    private void ChooseTeamRole(BoundaryMatchController match, Vector3 position, Vector3 enemy, bool visible,
        ref Vector3 goal, ref ObjectiveTask task)
    {
        var players = BoundaryPlayerState.Fighters;
        BoundaryPlayerState ally = null;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (!state.IsAlly(p) || !p.isSpawned || p.Respawning || p.CurrentHealth <= 0 ||
                p.gameObject.scene != gameObject.scene) continue;
            ally = p;
            break;
        }
        if (!ally) return;
        var rings = match.Rings;
        bool allyCarries = match.CarryingStar(ally);
        if (!rings.active && match.Stars.carrier != 0 && !allyCarries) return;
        Vector3 teammate = ally.transform.position;
        if (!allyCarries && BoundaryCpuRules.IsPrimaryCollector(state.Seat, ally.Seat,
            (position - goal).sqrMagnitude, (teammate - goal).sqrMagnitude)) return;
        task = ObjectiveTask.Support;
        if (rings.active)
        {
            // A second collector may still recover a different dropped ring.
            if (match.LooseRingCount > 0 && (match.RingGoal(teammate) - goal).sqrMagnitude > 4f)
            {
                task = ObjectiveTask.Collect;
                return;
            }
            if (visible && (rings.leader * state.Seat <= 0 || (enemy - teammate).sqrMagnitude < 18f * 18f))
            {
                task = ObjectiveTask.Defend;
                goal = enemy;
                return;
            }
        }
        // Fan out across a visible passing lane while the other player collects.
        Vector3 anchor = allyCarries ? teammate : goal;
        Vector3 direction = Vector3.ProjectOnPlane((rings.active ? enemy : match.Stars.ship) - anchor, Vector3.up).normalized;
        Vector3 side = Vector3.Cross(direction, Vector3.up) * (state.Seat < 0 ? -6f : 6f);
        for (int i = 0; i < 2; i++, side = -side)
        {
            Vector3 probe = anchor + direction * (allyCarries ? 10f : 4f) + side;
            if (TryFloor(probe, out var deck) && Mathf.Abs(deck.point.y - anchor.y) < 4f &&
                !Physics.Linecast(anchor, deck.point + Vector3.up * 1.5f, 1 << 3, QueryTriggerInteraction.Ignore))
            {
                goal = deck.point;
                return;
            }
        }
        goal = visible ? enemy : teammate;
    }

    private void ScoutLaunch(BoundaryMatchController match, Vector3 target, Vector3 enemy, bool visible)
    {
        Vector3 feet = movement.TransitPhysicsFeet;
        Vector3 toward = Vector3.ProjectOnPlane(target - feet, Vector3.up).normalized;
        Vector3 flank = Vector3.Cross(toward, Vector3.up);
        int sample = launchSample++ % 6;
        Vector3 probe = sample switch
        {
            0 => ColiseumCpuRoute.NextDeckPoint(feet, target),
            1 => feet + flank * 5f,
            2 => feet - flank * 5f,
            3 => feet + toward * 6f,
            4 => feet + toward * 6f + flank * 5f,
            _ => feet + toward * 6f - flank * 5f
        };
        if (!TryFloor(probe + Vector3.up * footOffset, out var deck)) return;
        Vector3 point = deck.point;
        float distance = Vector3.Distance(feet, point);
        if (distance < 1.5f || distance > 9f || Mathf.Abs(feet.y - point.y) > 3f ||
            !StarMatchState.FighterInArena(point) || !SupportedRoutePoint(Vector3.Lerp(feet, point, .33f)) ||
            !SupportedRoutePoint(Vector3.Lerp(feet, point, .67f)) ||
            Physics.CheckCapsule(point + Vector3.up * .6f, point + Vector3.up * 2.15f, .47f, 1 << 3, QueryTriggerInteraction.Ignore) ||
            Physics.Linecast(feet + Vector3.up * 1.2f, point + Vector3.up * 1.2f, 1 << 3, QueryTriggerInteraction.Ignore)) return;
        Vector3 release = point + Vector3.up * (footOffset + .5f);
        Vector3 predicted = match.PredictDysonPosition(distance / 12f + Vector3.Distance(release, target) / CpuThrowSpeed);
        bool clear = TryStarArc(release, predicted, false, out _, out float flight, true) ||
            TryStarArc(release, predicted, true, out _, out flight, true);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (!clear) clear = TryVolley(match, release, predicted, out _, out _, out flight, true);
#endif
        if (!clear) return;
        float cost = BoundaryCpuRules.LaunchCost(distance, flight, point.y - feet.y,
            visible ? Vector3.Distance(point, enemy) : float.PositiveInfinity);
        if (Time.time < launchUntil && cost > launchCost - .35f) return;
        launchCost = cost;
        launchFoot = point;
        launchGoal = target;
        launchUntil = Time.time + 1.4f;
    }

    private bool SupportedRoutePoint(Vector3 foot)
    {
        return gameObject.scene.GetPhysicsScene().Raycast(foot + Vector3.up * .6f,
            Vector3.down, out var hit, 1.2f, movement.groundMask, QueryTriggerInteraction.Ignore) &&
            hit.normal.y > .65f;
    }

    // Once the station turn is blocked or both short landings are missing,
    // a farther bay can still be reached by grappling after passing the Star.
    private bool BridgeEscape(BoundaryMatchController match, Vector3 goal)
    {
        Vector3 inner = ColiseumSkybridge.DeckEnd(true), outer = ColiseumSkybridge.DeckEnd(false);
        Vector3 junction = Vector3.Lerp(inner, outer, .31f);
        if (goal.x >= inner.x || goal.y <= inner.y || (movement.TransitPhysicsFeet - junction).sqrMagnitude > 100f)
        {
            bridgeArrivedAt = 0;
            return false;
        }
        if (bridgeArrivedAt == 0) bridgeArrivedAt = Time.time;
        if (Time.time < bridgeLeapUntil || Time.time < nextSelfPass ||
            movement.MovementSuppressed || !movement.IsStableGrounded ||
            !abilities.CpuAbilityReady(AbilityId.Grapple)) return false;

        Vector3 along = (inner - outer).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, along).normalized;
        if (Time.time - bridgeArrivedAt < 3.5f &&
            (SupportedRoutePoint(junction + along * 6.5f + side * 2f) ||
             SupportedRoutePoint(junction + along * 10.5f + side * 3.4f))) return false;
        Vector3 anchor = junction + along * 21.3f + side * 1.6f;
        Vector3 catchDeck = junction + along * 23.5f - side * 1.6f;
        Vector3 release = transform.position + Vector3.up * .5f;
        if (!BridgeCable(match, anchor, out _) || !SupportedRoutePoint(catchDeck) ||
            !TryClearStarThrow(release, catchDeck + Vector3.up * 1.1f, out var aim, out _) ||
            !match.ServerStarAction(state, true, aim, false)) return false;

        // Let the ball clear the cable first. Revalidate the surface and sightline
        // before casting. A defender can still intercept or break the destination.
        bridgeAnchor = anchor;
        bridgePullAt = Time.time + .32f;
        watchShotUntil = Time.time + StarMatchState.PickupCooldown;
        nextAbilityAt = nextRecoveryGrapple = watchShotUntil;
        nextSelfPass = Time.time + 6f;
        return true;
    }

    private bool BridgeCable(BoundaryMatchController match, Vector3 anchor, out Vector3 direction)
    {
        Vector3 eye = transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        Vector3 toDeck = anchor - eye;
        direction = toDeck.normalized;
        if (!abilities.CpuAbilityReady(AbilityId.Grapple) || !GrappleAbility.IsColiseumAnchor(anchor) ||
            toDeck.sqrMagnitude > GrappleAbility.MaximumRange * GrappleAbility.MaximumRange ||
            !Physics.Raycast(eye, direction, out var hit, toDeck.magnitude + .5f, 1 << 3, QueryTriggerInteraction.Ignore) ||
            hit.normal.y < .7f || (hit.point - anchor).sqrMagnitude > 1f ||
            match.StarGrappleTarget(eye, direction, GrappleAbility.MaximumRange, out _) ||
            Physics.CheckCapsule(anchor + Vector3.up * .65f, anchor + Vector3.up * 2f, .45f,
                1 << 3, QueryTriggerInteraction.Ignore)) return false;
        Vector3 lane = anchor + Vector3.up * 1.4f - eye;
        return !Physics.SphereCast(eye, .45f, lane.normalized, out _, lane.magnitude,
            1 << 3, QueryTriggerInteraction.Ignore);
    }

    private bool TryBridgeLeap(Vector3 feet, Vector3 goal, out Vector3 landing, out float flight, out bool runUp)
    {
        landing = default;
        flight = 0;
        runUp = false;
        Vector3 inner = ColiseumSkybridge.DeckEnd(true);
        if (goal.x >= inner.x || goal.y <= inner.y || feet.y < inner.y - 6f) return false;
        Vector3 axis = ColiseumSkybridge.DeckEnd(false) - inner;
        float t = Vector3.Dot(feet - inner, axis) / axis.sqrMagnitude;
        Vector3 center = inner + axis * t;
        Vector3 lateral = feet - center;
        if (t < .10f || t > .37f || lateral.sqrMagnitude > 81f || Mathf.Abs(lateral.y) > .8f)
            return false;
        Vector3 forward = -axis.normalized;
        if (lateral.sqrMagnitude > 25f)
        {
            // The station walkway meets the 31-panel span at 31%. If its
            // junction is missing, cross diagonally to the next intact panel.
            Vector3 junction = inner + axis * .31f;
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            if ((feet - junction).sqrMagnitude > 81f || Vector3.Dot(side, lateral) < 4.5f ||
                (SupportedRoutePoint(junction + side * 2.5f) && Time.time - progressAt < 1f)) return false;
            landing = junction + side * 2f + forward * 6.5f;
            if (!SupportedRoutePoint(landing) || !SupportedRoutePoint(landing - forward))
            {
                // The fight may also have broken the adjacent panel. Its inner
                // neighbour can be reached from a running start on this walkway.
                landing = junction + side * 3.4f + forward * 10.5f;
                Vector3 heading = Vector3.ProjectOnPlane(landing - feet, Vector3.up).normalized;
                runUp = Vector3.Dot(movement.rb.linearVelocity, heading) < 3f;
                if (runUp && !SupportedRoutePoint(feet + heading * .65f)) return false;
            }
        }
        else
        {
            if (SupportedRoutePoint(feet + forward * 2.2f)) return false;
            landing = Vector3.Lerp(feet, center, .55f) + forward * 9.5f;
        }
        // One panel spans ~5.3 m. Require solid deck on both sides of the
        // intended footfall and free space for the landing fighter.
        if ((landing - feet).sqrMagnitude > 12f * 12f ||
            !SupportedRoutePoint(landing) || !SupportedRoutePoint(landing - forward) ||
            Physics.CheckCapsule(landing + Vector3.up * .65f, landing + Vector3.up * 2f, .45f,
                1 << 3, QueryTriggerInteraction.Ignore)) return false;
        float rise = movement.jumpForce / movement.rb.mass;
        flight = 1.6f * rise / -PlayerMovement.GravityY;
        return movement.maxSpeed * movement.ExternalSpeedMultiplier * flight > (landing - feet).magnitude + 2f &&
               BrakeArcClear(transform.position, landing, flight, rise);
    }

    // Reach the inside of the station before reeling its opening ball. A pull
    // from the narrow outside connector can send it over the edge of the deck.
    private static bool CanReelStar(StarMatchState stars, Vector3 fighterPosition) =>
        !stars.bubble || (Mathf.Abs(stars.ball.y - fighterPosition.y) < 4f &&
            (stars.ball - fighterPosition).sqrMagnitude < 18f * 18f);

    private void TryRecoverObjective(Vector3 goal,bool carrying,BoundaryMatchController match)
    {
        Vector3 origin=transform.position+Vector3.up*PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        Vector3 toGoal=goal-origin;
        if (objectiveTask == ObjectiveTask.Collect && !carrying && match.Stars.carrier==0 && CanReelStar(match.Stars, transform.position) &&
            toGoal.sqrMagnitude <= GrappleAbility.MaximumRange*GrappleAbility.MaximumRange &&
            abilities.CpuAbilityReady(AbilityId.Grapple) &&
            match.StarGrappleTarget(origin,toGoal.normalized,GrappleAbility.MaximumRange,out var target) &&
            (target-goal).sqrMagnitude<1f)
        {
            Face(toGoal);
            abilities.CpuUseAbility(4,toGoal.normalized);
            nextAbilityAt=Time.time+.35f;
            return;
        }
        Vector3 forward=Vector3.ProjectOnPlane(goal-origin,Vector3.up).normalized;
        if(forward.sqrMagnitude<.1f) return;
        // Try the far deck first. A fixed short probe misses the opposite
        // side of gaps wider than a jump but within normal cable range.
        for(int probeIndex=0;probeIndex<27;probeIndex++)
        {
            int i=probeIndex%9;
            float reach=probeIndex<9 ? 40f : probeIndex<18 ? 28f : 18f;
            float yaw=i==0 ? 0 : (i%2==0 ? 1 : -1)*((i+1)/2)*21f;
            Vector3 probe=origin+Quaternion.AngleAxis(yaw,Vector3.up)*forward*Mathf.Min(reach,Vector3.ProjectOnPlane(toGoal,Vector3.up).magnitude)+Vector3.up*Mathf.Clamp(goal.y-origin.y+8f,11f,37f);
            if(!Physics.Raycast(probe,Vector3.down,out var deck,53,1<<3,QueryTriggerInteraction.Ignore) ||
                deck.normal.y<.72f || BoundaryPlayerState.IsOutsideCityBounds(match,deck.point,false)) continue;
            Vector3 landing=deck.point+Vector3.up*1.1f;
            // Grapple or self-pass only onto a deck that advances the objective.
            if (Vector3.Distance(landing, goal) + StarMatchState.PickupRadius >= toGoal.magnitude)
                continue;
            if(carrying)
            {
                Vector3 release = transform.position + Vector3.up * .5f;
                if (Time.time < nextSelfPass || (Time.time - lastPassAt < 18 &&
                    ((landing - previousPass).sqrMagnitude < 36f || (release - previousRelease).sqrMagnitude < 36f)) ||
                    !TryClearStarThrow(release,landing,out var aim,out _)) continue;
                if (match.ServerStarAction(state,true,aim,false))
                {
                    previousPass = landing;
                    previousRelease = release;
                    lastPassAt = Time.time;
                    nextSelfPass=Time.time+6;
                    watchShotUntil=Time.time+.25f;
                }
            }
            else
            {
                Vector3 cable=deck.point-origin;
                if(cable.sqrMagnitude > GrappleAbility.MaximumRange * GrappleAbility.MaximumRange ||
                    !abilities.CpuAbilityReady(AbilityId.Grapple) ||
                    !Physics.Raycast(origin,cable.normalized,out var hit,cable.magnitude+.4f,1<<3,QueryTriggerInteraction.Ignore) ||
                    (hit.point-deck.point).sqrMagnitude>9) continue;
                int slot=System.Array.IndexOf(loadout,AbilityId.Grapple);
                if(slot<0) return;
                Face(cable);
                transform.rotation=Quaternion.Euler(0,Mathf.Atan2(cable.x,cable.z)*Mathf.Rad2Deg,0);
                abilities.CpuUseAbility(slot,cable.normalized);
                nextAbilityAt=Time.time+.35f;
            }
            return;
        }
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    // After releasing possession the CPU can tap the same permanent Slice as a player.
    // Estimate the ball at contact, then test the boosted arc against actual cover.
    private bool TryVolley(BoundaryMatchController match, Vector3 origin, Vector3 target,
        out Vector3 aim, out Vector3 swing, out float flight, bool stationary = false)
    {
        aim = swing = default;
        flight = 0;
        if (!abilities.CpuAbilityReady(AbilityId.Slice)) return false;
        var flat = Vector3.ProjectOnPlane(target - origin, Vector3.up);
        // A clear station-to-rooftop volley can span more than 205 units. Let the
        // actual trajectory, city ceiling and cover decide whether it is playable.
        if (flat.sqrMagnitude < 16f) return false;
        var toward = flat.normalized;
        var gravity = StarMatchState.BallGravity;
        float speed = CpuThrowSpeed;
        var inherited = stationary ? Vector3.zero : StarMatchState.InheritedMotion(movement.WorldVelocity);
        float contact = CityCombatKit.ClashWindow;
        Vector3 launch = default, strike = default, velocity = default;
        float low = -0.45f, high = 1.55f;
        var heading = toward;
        for (int i = 0; i < 12; i++)
        {
            float pitch = (low + high) * .5f;
            aim = heading * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
            launch = StarMatchState.BlasterImpulse(aim, speed) + inherited;
            strike = origin + aim * .86f + StarMatchState.BallisticDisplacement(launch,gravity,contact);
            swing = (strike - origin + Vector3.up * .5f).normalized;
            velocity = Vector3.ClampMagnitude(launch + gravity * contact + swing * 36f,65f);
            float forward = Vector3.Dot(velocity, toward);
            if (forward < 1f) { high = pitch; continue; }
            flight = Vector3.Dot(target - strike,toward) / forward;
            var error = strike + StarMatchState.BallisticDisplacement(velocity,gravity,flight) - target;
            if (error.y < 0) low = pitch; else high = pitch;
            var cross = Vector3.Cross(Vector3.up,toward);
            heading = (heading - cross * (Vector3.Dot(error,cross)/flat.magnitude)).normalized;
        }
        if (flight <= 0 || flight > 6 ||
            (strike + StarMatchState.BallisticDisplacement(velocity,gravity,flight) - target).sqrMagnitude > 1) return false;
        var last = origin;
        int samples = Mathf.CeilToInt(flight / .1f);
        for (int i=0;i<=samples;i++)
        {
            var point = strike + StarMatchState.BallisticDisplacement(velocity,gravity,flight*i/samples);
            var step = point-last;
            if (point.y > StarMatchState.UpperPlayLimit || BoundaryPlayerState.IsOutsideCityBounds(match,point,false) ||
                match.CastObjectiveSurface(last,StarMatchState.BallRadius,step.normalized,step.magnitude,out _)) return false;
            last=point;
        }
        flight += contact;
        return true;
    }

#endif
    private const float CpuThrowSpeed = StarMatchState.BlasterSpeed;

    private bool TryClearStarThrow(Vector3 origin, Vector3 goal, out Vector3 aim, out float flight)
    {
        if (TryStarArc(origin,goal,false,out aim,out flight)) return true;
        return TryStarArc(origin,goal,true,out aim,out flight);
    }

    private bool TryStarArc(Vector3 origin, Vector3 goal, bool high, out Vector3 aim, out float flight, bool stationary = false)
    {
        var match = BoundaryMatchController.Instance;
        float speed = CpuThrowSpeed;
        if (!StarMatchState.TryBlasterAim(goal-origin,speed,out aim,out flight,high)) return false;
        Vector3 motion = stationary ? Vector3.zero : StarMatchState.InheritedMotion(movement.WorldVelocity);
        // Solve in the carrier frame, then check the resulting arc in the arena frame.
        for (int i = 0; i < 4 && motion.sqrMagnitude > .01f; i++)
        {
            if (!StarMatchState.TryBlasterAim(goal-origin-motion*flight,speed,out aim,out flight,high))
                return false;
        }
        Vector3 launch = StarMatchState.BlasterImpulse(aim,speed) + motion;
        Vector3 last=origin;
        int samples=Mathf.Clamp(Mathf.CeilToInt(flight/.12f),2,24);
        for (int i=1;i<=samples;i++)
        {
            float t=flight*i/samples;
            var next = origin + StarMatchState.BallisticDisplacement(launch, StarMatchState.BallGravity, t);
            if (next.y > StarMatchState.UpperPlayLimit || BoundaryPlayerState.IsOutsideCityBounds(match,next,false)) return false;
            Vector3 step=next-last;
            if (match.CastObjectiveSurface(last, StarMatchState.BallRadius, step.normalized, step.magnitude, out _))
                return false;
            last=next;
        }
        return true;
    }

    private Vector3 ColiseumPursuit(Vector3 position, Vector3 enemyPosition, float preferredRange,
        bool visible, Vector3 heading, bool interceptCoach)
    {
        Vector3 pursuit = enemyPosition;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
        var bus = ColiseumHoverBus.Active;
        int enemyCar = opponentMovement != null ? opponentMovement.OccupiedTransitLine : -1;
        if (interceptCoach && bus != null && enemyCar >= 0 && enemyCar < ColiseumHoverBus.CarCount &&
            movement.OccupiedTransitLine != enemyCar)
        {
            Vector3 berth = ColiseumCpuRoute.InterceptBerth(enemyCar, bus.ElapsedSeconds);
            pursuit = bus.transform.TransformPoint(berth) + Vector3.up * (0.5f * PlayerMovement.CharacterScale);
            visible = false; // Wait on the berth until the opponent can be reached.
        }
#endif
        return ColiseumCpuRoute.Waypoint(position, pursuit, preferredRange, visible, heading);
    }

    private const float SteeringHorizon = .65f;

    private float GetCityCruise(Vector3 position, Vector3 desired, float distance)
    {
        float limit = Mathf.Min(movement.maxSpeed, distance > 27f ? 15f : 11f);
        if (!movement.IsGrounded) return Mathf.Min(limit, 12f);
        if (desired.sqrMagnitude < 0.01f) return limit;
        if (TryFloor(position, out var current) && current.normal.y > .65f)
        {
            // Keep the forward sample within the same continuous incline.
            // A long flat-ground probe otherwise treats the ramp as a high step.
            Vector3 forward = desired.normalized;
            float grade = Mathf.Abs(Vector3.Dot(current.normal, forward) / current.normal.y);
            if (grade > .01f)
                limit = Mathf.Min(limit, 1.8f / (SteeringHorizon * grade));
        }
        Vector3 side = Vector3.Cross(Vector3.up, desired.normalized) * 2.6f;
        Vector3 ahead = position + desired.normalized * 1.6f;
        float feet = position.y - footOffset;
        bool narrow = !TryFloor(ahead + side, out var left) || Mathf.Abs(left.point.y - feet) > 2.5f ||
            !TryFloor(ahead - side, out var right) || Mathf.Abs(right.point.y - feet) > 2.5f;
        // A ~10u/s approach still clears the authored 6u running jump.
        return narrow ? Mathf.Min(limit, 10f) : limit;
    }

    // Reuse the same brain for the owned local practice player, preserving its
    // identity, camera, skin and selected loadout. Never enabled in release builds.
#if UNITY_EDITOR
    public static BoundaryCpuController CreatePracticeAutopilot(PlayerMovement player, PlayerMovement enemy)
    {
        if (player == null || enemy == null || !player.isOwner || !player.isServer ||
            player.IsCpuControlled || !enemy.IsCpuControlled || enemy.IsPracticeDummy || GameManager.I == null || !GameManager.I.IsCpuPractice ||
            LoadoutManager.I == null ||
            player.GetComponent<BoundaryCpuController>() != null) return null;
        PlayerAbilities equipped = player.GetComponent<PlayerAbilities>();
        if (equipped == null || player.GetComponent<BoundaryPlayerState>() == null ||
            enemy.GetComponent<BoundaryPlayerState>() == null) return null;
        AbilityId[] selected = LoadoutManager.I.GetSelectedAbilities();
        if (selected.Length != 3) return null;
        if (selected[0] == selected[1] || selected[0] == selected[2] || selected[1] == selected[2]) return null;
        foreach (AbilityId id in selected) if (!equipped.HasEquippedAbility(id)) return null;
        var brain = player.gameObject.AddComponent<BoundaryCpuController>();
        brain.movement = player;
        brain.dash = player.GetComponentInChildren<DashAbility>(true);
        brain.state = player.GetComponent<BoundaryPlayerState>();
        brain.abilities = equipped;
        brain.opponentMovement = enemy;
        brain.opponent = enemy.GetComponent<BoundaryPlayerState>();
        brain.opponentAbilities = enemy.GetComponent<PlayerAbilities>();
        brain.loadout = WithPermanentMoves(selected);
        brain.strafeSign = Random.value < 0.5f ? -1f : 1f;
        brain.maneuverStartedAt = Time.time - Random.Range(0f, 3.6f);
        brain.lastPosition = player.transform.position;
        brain.stuckSince = Time.time;
        if (BoundaryDuelProbe.Armed) brain.SeedDuelBrain(false);
        player.SetPracticeAutopilot(true);
        brain.initialized = true;
        return brain;
    }
#endif

    private void OnDisable()
    {
        if (movement == null) return;
        if (movement.IsPracticeAutopilot) movement.SetPracticeAutopilot(false);
    }

    private static AbilityId[] WithPermanentMoves(AbilityId[] selected)
    {
        if (!ColiseumMap.Selected) return selected;
        var moves = new AbilityId[6];
        System.Array.Copy(selected, moves, selected.Length);
        moves[3] = AbilityId.Dash; moves[4] = AbilityId.Grapple; moves[5] = AbilityId.Slice;
        return moves;
    }

    private bool HasAbility(AbilityId id)
    {
        for (int i = 0; i < loadout.Length; i++) if (loadout[i] == id) return true;
        return false;
    }

    private static float GetSafeRadius(BoundaryMatchController match)
    {
        if (match.OverthrowActive) return match.RingRadius - 3f;
        float next = match.Phase == BoundaryPhase.OuterRing ? match.MiddleRadius : match.InnerRadius;
        if (match.Phase == BoundaryPhase.InnerRing) return match.RingRadius - 5f;
        if (match.Transition != BoundaryTransition.None)
            return Mathf.Max(5f, next - 7f);
        return BoundaryCpuRules.SafeRadius(match.RingRadius, next, match.PhaseTimeRemaining, 7f);
    }

    private float ScoreMovement(Vector3 direction, Vector3 desired, float safeRadius,
        BoundaryMatchController match, bool leavingBase, out bool needsJump)
    {
        const float horizon = SteeringHorizon;
        Vector3 position = transform.position;
        Vector3 velocity = direction * (BoundarySkyline.Enabled ? cityCruise : movement.maxSpeed) * movement.ExternalSpeedMultiplier;
        Vector3 future = position + velocity * horizon;
        // Include current momentum: a turn cannot instantly cancel an enemy shove.
        if (movement.rb != null) future += Vector3.ProjectOnPlane(movement.rb.linearVelocity, Vector3.up) * 0.16f;
        float radialDistance = Vector3.ProjectOnPlane(future - match.ArenaCenter, Vector3.up).magnitude;
        float score = Vector3.Dot(direction, desired) * 6f + Vector3.Dot(direction, selectedDirection) * 1.2f;
        if (desired == Vector3.zero && direction == Vector3.zero) score += 2f;
        score -= Mathf.Max(0f, radialDistance - safeRadius) * 15f;
        // Remain clear of the elevated event horizon's capture column.
        if (!BoundarySkyline.Enabled && position.y > match.SingularityPosition.y - 10f)
            score -= Mathf.Max(0f, 13f - radialDistance) * 25f;
        needsJump = false;
        bool seekArenaFloor = leavingBase && direction != Vector3.zero;
        bool city = BoundarySkyline.Enabled;
        float feetY = position.y - footOffset;
        bool hasFloor = TryFloor(future, out RaycastHit floor, seekArenaFloor);
        if (city && direction.sqrMagnitude > 0.01f &&
            (!hasFloor || (movement.IsGrounded && floor.point.y < feetY - 3f)))
        {
            // An approach can end above the gap while the far lip is still
            // within running-jump range. Require a real, level landing ahead.
            Vector3 landing = future + direction * (LanternCityLayout.Gap + 1f);
            hasFloor = TryFloor(landing, out floor, seekArenaFloor) && Mathf.Abs(floor.point.y - feetY) < 3f;
        }
        if (!hasFloor) return score - 450f;
        float rise = floor.point.y - feetY;
        if (city && movement.IsGrounded && rise < -3f) return score - 350f;
        if (city && movement.IsGrounded && (future - opponent.transform.position).sqrMagnitude < 30f * 30f)
        {
            Vector3 away = Vector3.ProjectOnPlane(future - opponent.transform.position, Vector3.up).normalized;
            Vector3 behind = future + away * 4f;
            if (!TryFloor(behind, out var backstop) || backstop.point.y < feetY - 3f)
                score -= 4.5f;
        }
        if (seekArenaFloor && Mathf.Abs(rise) <= 2.5f && radialDistance < safeRadius)
            score += 12f;
        // Walk the continuous station ramps. Treating their rise as a step
        // launches the fighter off the narrow landing during the next turn.
        Vector3 run = Vector3.ProjectOnPlane(future - position, Vector3.up);
        float expectedRise = -Vector3.Dot(floor.normal, run) / Mathf.Max(.01f, floor.normal.y);
        bool continuousRamp = city && floor.normal.y > .65f && expectedRise > .15f &&
            Mathf.Abs(expectedRise - rise) < .45f;
        if (!continuousRamp)
        {
            if (rise > 2.5f) score -= 250f;
            else if (rise > .25f) needsJump = true;
        }
        // A safe landing beyond a short gap still requires a jump at the lip.
        if (city)
        {
            if (direction.sqrMagnitude > 0.01f && movement.IsGrounded &&
                (!TryFloor(position + direction * 1.65f, out var lip) || lip.point.y < feetY - 2.5f))
                needsJump = true;
        }
        else if (!TryFloor(Vector3.Lerp(position, future, 0.5f), out _)) needsJump = true;
        Vector3 longFuture = position + velocity * 1.25f;
        if (movement.rb != null)
            longFuture += Vector3.ProjectOnPlane(movement.rb.linearVelocity, Vector3.up) * 0.2f;
        if (!TryFloor(longFuture, out _))
            score -= city ? 2.5f : 260f;
        BoundaryBreakawayPlatform platform = floor.collider.GetComponentInParent<BoundaryBreakawayPlatform>();
        if (platform != null)
            score -= Mathf.Max(0, match.PlatformContactCount(platform.PlatformIndex) - 2) * 18f;
        if (direction.sqrMagnitude > 0.01f)
        {
            int count = Physics.SphereCastNonAlloc(
                position + Vector3.up * PlayerMovement.ScaleDistance(0.25f),
                PlayerMovement.ScaleDistance(0.5f), direction, castHits,
                PlayerMovement.ScaleDistance(2f), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider obstacle = castHits[i].collider;
                if (obstacle.transform.root == transform || obstacle.GetComponentInParent<PlayerMovement>() != null ||
                    castHits[i].normal.y > 0.65f) continue;
                needsJump = true;
                score -= obstacle.bounds.max.y > position.y + 1.8f ? 80f : 7f;
            }
        }
        Vector3 center = position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
        for (int i = 0; i < nearbyCount; i++)
        {
            Threat threat = threats[i];
            score -= BoundaryCpuRules.MovingThreat(center, velocity, threat.position,
                threat.velocity, threat.radius, horizon) * 130f;
        }
        if (opponentAbilities != null) score -= opponentAbilities.CpuDangerAt(center, velocity, horizon);
        // Own Charge explosions also damage the caster.
        score -= abilities.CpuDangerAt(center, velocity, horizon, selfDamageOnly: true);
        return score;
    }

    private void UpdateAirRecovery(Vector3 position)
    {
        if (!movement.IsGrounded && Time.time < followBrakeUntil && brakePad && brakePad.enabled &&
            brakePad.gameObject.activeInHierarchy)
        {
            recoveryLanding = brakePad.transform.TransformPoint(localBrakePoint);
            airEmergency = hasRecoveryLanding = recoveryWithinReach = true;
            return;
        }
        if (movement.IsGrounded || movement.IsWallRunning || movement.rb.linearVelocity.y > -0.5f)
        {
            airEmergency = hasRecoveryLanding = recoveryWithinReach = requestBrake = false;
            nextLandingScan = followBrakeUntil = 0f;
            return;
        }
        if (Time.time < nextLandingScan) return;
        nextLandingScan = Time.time + 0.2f;
        Vector3 velocity = movement.rb.linearVelocity;
        Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
        float feet = position.y - footOffset;
        float groundTime = BoundaryCpuRules.FallTime(1.9f, velocity.y, PlayerMovement.GravityY);
        Vector3 near = position + horizontal * groundTime;
        airEmergency = !TryFloor(near, out var support) || feet - support.point.y > 2.6f;
        hasRecoveryLanding = recoveryWithinReach = requestBrake = false;
        if (!airEmergency) return;

        float bestCost = float.PositiveInfinity, bestBrakeCost = float.PositiveInfinity;
        brakePad = null;
        bool canBrake = movement.CanCityAirBrake;
        Vector3 postBrake = PlayerMovement.CityAirBrakeVelocity(velocity);
        Vector3 feetPosition = position - Vector3.up * footOffset;
        void Consider(Vector3 probe)
        {
            if (!TryFloor(probe, out var hit, false, 29f)) return;
            float drop = feet - hit.point.y;
            if (drop < -1.8f || drop > 27f) return;
            Vector3 inset = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(
                hit.collider.bounds.center - hit.point, Vector3.up), 0.85f);
            Vector3 landing = hit.point + inset;
            if (canBrake && BoundaryCpuRules.AirBrakeCanReach(landing - feetPosition, postBrake,
                PlayerMovement.GravityY, movement.acceleration, Mathf.Min(12f, movement.maxSpeed), out float flight))
            {
                float costAfterBrake = Vector3.ProjectOnPlane(landing - position -
                    horizontal * Mathf.Min(flight, 0.4f), Vector3.up).magnitude + Mathf.Max(0f, drop) * 0.5f;
                if (costAfterBrake < bestBrakeCost && BrakeArcClear(position, landing, flight, postBrake.y))
                {
                    bestBrakeCost = costAfterBrake;
                    brakePad = hit.collider;
                    localBrakePoint = brakePad.transform.InverseTransformPoint(landing);
                    brakeFlight = flight;
                }
            }
            if (drop < -0.3f) return;
            float time = BoundaryCpuRules.FallTime(Mathf.Max(drop, 0f), velocity.y, PlayerMovement.GravityY);
            Vector3 drift = horizontal * time;
            Vector3 error = Vector3.ProjectOnPlane(landing - position, Vector3.up) - drift;
            float control = Mathf.Max(1f, 0.5f * movement.acceleration * time * time);
            float cost = error.magnitude / control + 0.04f * drop;
            if (cost >= bestCost) return;
            bestCost = cost;
            recoveryLanding = landing;
            hasRecoveryLanding = true;
            recoveryWithinReach = error.magnitude < Mathf.Max(1.5f, control) && drop < 8.5f;
        }
        Consider(position);
        for (int k = 1; k <= 3; k++) Consider(position + horizontal * (0.32f*k));
        for (int ray = 0; ray < 8; ray++)
        {
            float a = ray * Mathf.PI / 4f;
            Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Consider(position + dir * 3f);
            Consider(position + dir * 7f);
            Consider(position + dir * 13f);
        }
        if (brakePad && !recoveryWithinReach)
        {
            requestBrake = true;
            hasRecoveryLanding = true;
            recoveryLanding = brakePad.transform.TransformPoint(localBrakePoint);
        }
    }

    private static bool BrakeArcClear(Vector3 root, Vector3 floor, float flight, float rise)
    {
        Vector3 end = floor + Vector3.up * PlayerMovement.StandingCenterHeight;
        Vector3 previous = root;
        for (int i = 1; i <= 4; i++)
        {
            float part = i * 0.25f, t = flight * part;
            Vector3 point = Vector3.Lerp(root, end, part);
            point.y = root.y + rise * t + PlayerMovement.GravityY * t * t * 0.5f;
            if (Physics.Linecast(previous, point, 1 << 3, QueryTriggerInteraction.Ignore)) return false;
            previous = point;
        }
        return true;
    }

    private bool SafeCityDash(Vector3 origin, Vector3 heading, BoundaryMatchController match, float safeRadius)
    {
        if (dash == null || heading.sqrMagnitude < 0.1f) return false;
        float reach = dash.TravelDistance;
        if (!ClearShot(origin, heading, reach + 1.5f)) return false;
        Vector3 end = transform.position + heading * reach;
        if (Vector3.ProjectOnPlane(end - match.ArenaCenter, Vector3.up).magnitude >= safeRadius) return false;
        float feet = transform.position.y - footOffset;
        if (!TryFloor(end + heading * 2.5f, out var brake) || Mathf.Abs(brake.point.y - feet) > 1.8f) return false;
        int sections = Mathf.CeilToInt(reach / 3.4f);
        for (int i = 1; i <= sections; i++)
        {
            Vector3 point = transform.position + heading * (reach * i / sections);
            if (!TryFloor(point, out var support) || Mathf.Abs(support.point.y - feet) > 1.8f) return false;
        }
        return true;
    }

    private void SenseThreats(Vector3 position)
    {
        int count = Physics.OverlapSphereNonAlloc(position, 18f, surroundings, ~0, QueryTriggerInteraction.Collide);
        nearbyCount = 0;
        for (int i = 0; i < count; i++)
        {
            Collider hazard = surroundings[i];
            if (hazard == null || hazard.transform.root == transform ||
                hazard.GetComponentInParent<PlayerMovement>() != null) continue;
            bool dangerous = hazard.GetComponentInParent<BoundaryHazard>() != null ||
                hazard.GetComponentInParent<BlackHoleKill>() != null ||
                hazard.GetComponentInParent<BlackCubeKill>() != null || hazard.GetComponentInParent<BlackKill>() != null ||
                hazard.GetComponentInParent<ForceField>() != null;
            if (!dangerous) continue;
            Rigidbody body = hazard.attachedRigidbody;
            threats[nearbyCount++] = new Threat
            {
                position = hazard.bounds.center,
                velocity = body != null ? body.linearVelocity : Vector3.zero,
                radius = Mathf.Min(9f, hazard.bounds.extents.magnitude) + 2.2f
            };
        }
    }

    private bool TryFloor(Vector3 point, out RaycastHit best, bool ignoreBase = false, float cityDepth = 16f)
    {
        // On the city route a floor six units overhead is a ceiling, never
        // the surface under the opponent. Start below the next stacked deck.
        float lift = BoundarySkyline.Enabled ? BoundaryCpuRules.CityFloorProbeLift : 10f;
        int count = Physics.RaycastNonAlloc(point + Vector3.up * lift, Vector3.down, castHits,
            BoundarySkyline.Enabled ? cityDepth : 35f, movement.groundMask, QueryTriggerInteraction.Ignore);
        best = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = castHits[i];
            if (ignoreBase && hit.collider.gameObject.name == BaseAbility.PlatformObjectName) continue;
            if (hit.normal.y < 0.65f || hit.collider.transform.root == transform ||
                hit.collider.GetComponentInParent<PlayerMovement>() != null ||
                hit.collider.GetComponentInParent<BoundaryHazard>() != null ||
                hit.collider.GetComponentInParent<NetworkProjectilePhysics>() != null || hit.distance >= nearest) continue;
            nearest = hit.distance;
            best = hit;
        }
        return nearest < float.PositiveInfinity;
    }

    private bool ClearShot(Vector3 origin, Vector3 direction, float distance)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, castHits, distance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform root = castHits[i].collider.transform.root;
            if (root != transform && root != opponent.transform.root) return false;
        }
        return true;
    }

    private Vector3 FindWallEscape(Vector3 position)
    {
        Vector3 escape = Vector3.zero;
        for (int index = 0; index < 8; index++)
        {
            float angle = index * Mathf.PI * 0.25f;
            Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            if (!Physics.SphereCast(position + Vector3.up * PlayerMovement.ScaleDistance(0.45f),
                    PlayerMovement.ScaleDistance(0.42f), direction, out RaycastHit hit,
                    PlayerMovement.ScaleDistance(1.5f), movement.groundMask,
                    QueryTriggerInteraction.Ignore) || hit.collider.transform.root == transform ||
                hit.collider.GetComponentInParent<PlayerMovement>() != null || hit.normal.y > 0.55f)
                continue;
            escape += Vector3.ProjectOnPlane(hit.normal, Vector3.up) /
                Mathf.Max(0.15f, hit.distance);
        }
        return escape.sqrMagnitude > 0.001f ? escape.normalized : Vector3.zero;
    }

    private void Face(Vector3 direction)
    {
#if !UNITY_EDITOR
        if (movement.IsPracticeAutopilot) movement.PracticeAutopilotAim = direction;
#endif
        float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        movement.SetViewYaw(yaw);
        if (movement.orientation != null) movement.orientation.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void ChooseAbility(Vector3 enemyPosition, Vector3 enemyVelocity, float distance,
        BoundaryMatchController match, float safeRadius)
    {
        float bestScore = 0f;
        int bestSlot = -1;
        Vector3 bestAim = Vector3.forward;
        Vector3 origin = transform.position + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        Vector3 target = enemyPosition + Vector3.up *
            PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
        Vector3 targetVector = target - origin;
        bool seesOpponent = !BoundarySkyline.Enabled || ClearShot(origin, targetVector.normalized, targetVector.magnitude);
        // Anticipation is limited to observed motion. A higher rank never
        // changes damage, movement, cooldowns, cast validation or pickup range.
        if (duelSkill >= 0) enemyVelocity *= seesOpponent ? Mathf.Lerp(.32f, 1f, duelSkill) : 0f;
        float engageRange = duelSkill < 0 ? 12f : Mathf.Lerp(10f, 50f, duelSkill);
        bool emergency = state.IsOutOfBounds || (BoundarySkyline.Enabled ? airEmergency :
            !movement.IsGrounded && !movement.IsWallRunning) ||
            Vector3.ProjectOnPlane(transform.position - match.ArenaCenter, Vector3.up).magnitude > safeRadius;
        for (int i = 0; i < loadout.Length; i++)
        {
            AbilityId id = loadout[i];
            if (!abilities.CpuAbilityReady(id)) continue;
            if (match.OverthrowActive && objectiveTask == ObjectiveTask.Collect &&
                distance > engageRange && id != AbilityId.Grapple && id != AbilityId.Base &&
                !(emergency && (id == AbilityId.Dash || id == AbilityId.Teleport))) continue;
            // Keep traversal tools available while approaching the loose ball.
            if (!emergency && match.OverthrowActive && objectiveTask == ObjectiveTask.Collect &&
                (id == AbilityId.Teleport || id == AbilityId.Dash)) continue;
            Vector3 aimPoint = target;
            float score = 0f;
            switch (id)
            {
                case AbilityId.Base:
                    Vector3 velocity = movement.rb != null ? movement.rb.linearVelocity : Vector3.zero;
                    if ((BoundarySkyline.Enabled && recoveryWithinReach) || Time.time < nextBaseRecoveryAt ||
                        !BoundaryCpuRules.ShouldUseBase(movement.IsGrounded, movement.IsWallRunning, velocity.y,
                            hasNearbyLanding: false, usedSinceArenaLanding: baseUsedSinceArenaLanding))
                        break;
                    Vector3 feet = transform.position - Vector3.up * footOffset;
                    Vector3 landing = feet + Vector3.ProjectOnPlane(velocity, Vector3.up) * 0.3f;
                    bool hasNearbyLanding = TryFloor(landing, out RaycastHit landingFloor, ignoreBase: true) &&
                        Mathf.Abs(landingFloor.point.y - feet.y) < 4f;
                    score = hasNearbyLanding ? 0f : 130f;
                    break;
                case AbilityId.Bullseye:
                    aimPoint = BoundaryCpuRules.LeadTarget(origin, target, enemyVelocity, BullseyeAbility.ProjectileSpeed);
                    score = distance < 85f ? 70f : 0f;
                    break;
                case AbilityId.Hollow:
                    aimPoint = target + enemyVelocity * HollowAbility.ChargeDuration;
                    score = distance < HollowAbility.MaximumRange - 5f ? 80f : 0f;
                    break;
                case AbilityId.Slice:
                    if (match.OverthrowActive && distance > SliceAbility.Radius)
                        aimPoint = target + enemyVelocity * Mathf.Min(0.55f,CityCombatKit.WaveHold + distance / CityCombatKit.WaveSpeed);
                    score = distance < SliceAbility.Radius - 0.6f ? 95f :
                        BoundarySkyline.Enabled && distance < CityCombatKit.WaveRange - 3f ? 66f : 0f;
                    break;
                case AbilityId.Spider:
                    score = distance < SpiderAbility.MaximumRange ? 100f : 0f;
                    break;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
                case AbilityId.Magnetar:
                case AbilityId.AccretionJet:
                    Vector3 objective = match.Rings.active ? match.RingGoal(transform.position) : match.Stars.carrier == 0 ? match.Stars.ball : match.Stars.ship;
                    bool contested = (target-objective).sqrMagnitude < 16f*16f;
                    if (!contested && (!seesOpponent || distance > 65f)) break;
                    aimPoint = contested ? objective : target + Vector3.ClampMagnitude(enemyVelocity*.45f,5f)
                        - Vector3.up*PlayerMovement.StandingCenterHeight;
                    score = 85f;
                    if (id == AbilityId.Magnetar && !abilities.CpuMagnetarTarget(aimPoint,target,out aimPoint)) score=0f;
                    break;
#endif
                case AbilityId.Charge:
                    aimPoint = BoundaryCpuRules.LeadTarget(origin, target, enemyVelocity,
                        ChargeAbility.ProjectileSpeed, ChargeAbility.ChargeSeconds);
                    score = distance > ChargeAbility.ExplosionRadius + 4f && distance < 65f ? 60f : 0f;
                    break;
                case AbilityId.Void:
                    score = BoundarySkyline.Enabled || BoundaryCpuRules.ShouldUseVoid(
                        state.CurrentHealth, opponent.CurrentHealth, true) ? 110f : 0f;
                    break;
                case AbilityId.BlackThrow:
                    aimPoint = BoundaryCpuRules.LeadTarget(origin, target, enemyVelocity,
                        BlackThrow.EffectiveThrowForce(BlackThrow.DefaultThrowForce));
                    score = distance > 7f && distance < 36f ? 55f : 0f;
                    break;
                case AbilityId.AttractThrow:
                    aimPoint = target + enemyVelocity * 0.35f;
                    score = distance > 9f && distance < 38f ? 45f : 0f;
                    break;
                case AbilityId.RepelThrow:
                    score = distance < 22f ? 65f : 0f;
                    if (match.OverthrowActive)
                    {
                        float danger = opponentAbilities != null ? opponentAbilities.CpuDangerAt(point: origin, velocity: movement.rb.linearVelocity, horizon: 0.3f) : 0f;
                        for (int t=0;t<nearbyCount;t++)
                        {
                            var shot=threats[t];
                            if (shot.velocity.sqrMagnitude > 1f)
                                danger=Mathf.Max(danger,100f*BoundaryCpuRules.MovingThreat(origin,movement.rb.linearVelocity,shot.position,shot.velocity,4f,0.3f));
                        }
                        if (danger>12f) score=145f;
                    }
                    break;
                case AbilityId.Dash:
                    aimPoint = origin + selectedDirection * 5f;
                    if (selectedDirection.sqrMagnitude > 0.1f && TryFloor(aimPoint, out _) &&
                        Vector3.ProjectOnPlane(aimPoint - match.ArenaCenter, Vector3.up).magnitude < safeRadius &&
                        (BoundarySkyline.Enabled ? SafeCityDash(origin, selectedDirection, match, safeRadius) :
                         ClearShot(origin, selectedDirection, 4f)))
                        score = emergency ? 120f : distance > 20f ? 35f : 15f;
                    break;
                case AbilityId.Teleport:
                    Vector3 inward = Vector3.ProjectOnPlane(match.ArenaCenter - transform.position, Vector3.up).normalized;
                    Vector3 destination = transform.position + (emergency ? inward : selectedDirection) * 18f;
                    if (TryFloor(destination, out RaycastHit floor) &&
                        Vector3.ProjectOnPlane(floor.point - match.ArenaCenter, Vector3.up).magnitude < safeRadius)
                    {
                        aimPoint = floor.point;
                        score = emergency ? 125f : distance > 30f ? 30f : 0f;
#if UNITY_EDITOR
                        if (showcaseAbility == id) score = Mathf.Max(score, 30f);
#endif
                    }
                    break;
                case AbilityId.Grapple:
                    var stars = match.Stars;
                    Vector3 toBall = stars.ball-origin;
                    if (objectiveTask == ObjectiveTask.Collect && stars.active && !stars.energized && stars.carrier==0 && CanReelStar(stars, transform.position) &&
                        toBall.sqrMagnitude > StarMatchState.PickupRadius * StarMatchState.PickupRadius &&
                        toBall.sqrMagnitude < GrappleAbility.MaximumRange * GrappleAbility.MaximumRange &&
                        match.StarGrappleTarget(origin,toBall.normalized,GrappleAbility.MaximumRange,out var pickup) &&
                        (pickup-stars.ball).sqrMagnitude<1f)
                    {
                        aimPoint=stars.ball;
                        score=145f;
                        break;
                    }
                    // Target an actual static floor/wall to traverse; pulling a
                    // lethal mass toward ourselves is deliberately low utility.
                    // From a lower deck or a fall, aim at the actual elevated deck.
                    // A forward floor probe at our height cannot see its upper face.
                    if (match.OverthrowActive && match.NeedsEngagement && enemyPosition.y > origin.y + 3f &&
                        distance < GrappleAbility.MaximumRange && TryFloor(enemyPosition, out var enemyDeck))
                    {
                        Vector3 cable = enemyDeck.point - origin;
                        if (Physics.Raycast(origin, cable.normalized, out var catchPoint,
                            Mathf.Min(cable.magnitude + 0.6f, GrappleAbility.MaximumRange),
                            1 << 3, QueryTriggerInteraction.Ignore) && catchPoint.point.y > origin.y + 2f &&
                            (catchPoint.point - enemyPosition).sqrMagnitude < Mathf.Min(distance * distance * 0.55f, 22f * 22f))
                        {
                            aimPoint = catchPoint.point;
                            score = emergency ? 135f : 90f;
                            break;
                        }
                    }
                    if (match.OverthrowActive && objectiveTask == ObjectiveTask.Collect && (!emergency || stars.bubble)) break;
                    Vector3 ahead = transform.position + selectedDirection * 16f;
                    if (airEmergency && hasRecoveryLanding)
                        ahead = recoveryLanding + Vector3.up * footOffset;
                    if (TryFloor(ahead, out RaycastHit anchor) &&
                        Vector3.ProjectOnPlane(anchor.point - match.ArenaCenter, Vector3.up).magnitude < safeRadius)
                    {
                        aimPoint = anchor.point;
                        score = emergency ? 85f : distance > 24f ? 32f : 0f;
#if UNITY_EDITOR
                        if (showcaseAbility == id) score = Mathf.Max(score, 32f);
#endif
                    }
                    break;
            }
            bool attack = id != AbilityId.Base && id != AbilityId.Dash && id != AbilityId.Teleport &&
                id != AbilityId.Grapple && id != AbilityId.Void;
            Vector3 direction = (aimPoint - origin).normalized;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (ColiseumMap.Selected && ColiseumCosmicAbility.IsField(id)) attack = false;
#endif
            if (attack && (opponent.IsServerInvulnerable || !seesOpponent ||
                !ClearShot(origin, direction, Vector3.Distance(origin, aimPoint)))) score = 0f;
#if UNITY_EDITOR
            if (score > 0f && showcaseAbility == id && !emergency) score += 150f;
#endif
            if (score>0 && match.OverthrowActive && objectiveTask==ObjectiveTask.Defend && attack)
                score+=35f;
            if (score > 0 && duelSkill >= .6f && seesOpponent && match.CarryingStar(opponent) &&
                (id == AbilityId.Slice || id == AbilityId.Hollow))
                score += 45f;
            if (score <= bestScore) continue;
            bestScore = score;
            bestSlot = i;
            bestAim = direction;
        }
        if (bestSlot < 0) return;
        Face(bestAim);
        // Grapple facing is validated against the root, which normally turns in
        // PlayerMovement's physics step; explicitly face before this request.
        if (loadout[bestSlot] == AbilityId.Grapple)
            transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(bestAim.x, bestAim.z) * Mathf.Rad2Deg, 0f);
        abilities.CpuUseAbility(bestSlot, bestAim);
        if (loadout[bestSlot] == AbilityId.Base)
        {
            nextBaseRecoveryAt = Time.time + BaseAbility.PlatformLifetime;
            baseUsedSinceArenaLanding = true;
        }
#if UNITY_EDITOR
        if (movement.IsPracticeAutopilot)
        {
            AbilityId used = loadout[bestSlot];
            // Ground-targeted traversal and recovery abilities still receive
            // bestAim, but should not drag the recording camera to the floor.
            if (used != AbilityId.Base && used != AbilityId.Dash &&
                used != AbilityId.Teleport && used != AbilityId.Grapple)
            {
                movement.PracticeAutopilotAim = bestAim;
                holdCameraAimUntil = Time.time + 0.32f;
            }
            if (showcaseAbility == used && !abilities.CpuAbilityReady(used))
            {
                Debug.Log($"[Practice Autopilot] Showcase {AbilityRegistry.DisplayName(used)} entered cooldown. Verify the effect in the recording.");
                showcaseAbility = null;
            }
        }
#endif
        nextAbilityAt = Time.time + (duelSkill < 0 ? .3f : Mathf.Lerp(.65f, .06f, duelSkill));
    }
}
