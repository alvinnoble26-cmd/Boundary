using PurrNet;
using UnityEngine;

public sealed partial class BoundaryMatchController
{
    internal enum StarLesson { None, Grapple, ChargeThrow, Fumble, Score, Complete, RingPickup, RingLead, RingTie, RingHold }

    internal bool StarObjectivesEnabled => ColiseumMap.Selected;
    public bool OverthrowActive => StarObjectivesEnabled && !(GameManager.I != null && GameManager.I.IsPlayground);

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private readonly SyncVar<NetworkID> cyanFighter = new(default, ownerAuth: false);
    private readonly SyncVar<StarMatchState> starState = new(default, ownerAuth: false);
    private BoundaryPlayerState cyan, orange;
    private StarMatchState round;
    private const float DysonDrag = 1.4f;
    private const float StarBankMinimumImpactSpeed = 4f;
    private Vector3 ballVelocity, shipVelocity;
    internal Vector3 ServerBallVelocity => ballVelocity;

    // Only the simulation authority knows the last touch. Let a teammate's
    // outbound shot travel until it banks, changes hands or passes the target.
    internal bool TeamShotInFlight(BoundaryPlayerState player) =>
        player && player.Seat != 0 && isServer && round.active && !round.energized &&
        round.carrier == 0 && bowFlight && !bowBounced && lastTouch * player.Seat > 0 &&
        Vector3.Dot((round.ship - round.ball).normalized, ballVelocity) > 6f;
    private SphereCollider launchProbe;
    private readonly Collider[] launchContacts = new Collider[32];
    private bool bowFlight, bowBounced;
    private double nextSnapshot, roundResume;
    private double ballOutsideSince = -1;
    private int lastTouch;
    private DecisivePlay decisive;
    private double damageFumbleTick = double.NegativeInfinity;
    private readonly double[] pickupUnlock = new double[4];
    private Vector3 lastDysonSpawn;
    private const float DysonFallSpeed = 3f;
    private Collider dysonSupport;
    private bool dysonFalling;
    private double retryDysonAt;

    // A destroyed Unity object compares equal to null. An unassigned support is intentional.
    private static bool LostRoof(Collider roof) => !ReferenceEquals(roof, null) &&
        (!roof || !roof.enabled || !roof.gameObject.activeInHierarchy);
    private bool resultDelivered;
    internal StarLesson TutorialStep { get; private set; }
    private BoundaryPlayerState TutorialHuman => cyan && !cyan.IsCpu ? cyan : orange;
    private BoundaryPlayerState TutorialOpponent => cyan && cyan.IsCpu ? cyan : orange;
    private int clashCount;
    private double lessonResetAt;
    private BoundaryPlayerState lastStarHook;
    private double hookExpiresAt;
#if UNITY_EDITOR
    public int PlaytestClashAwards => clashCount;
#endif
    public StarMatchState Stars => isServer ? round : starState.value;
    public int CyanControl => 500;
    public int ClashOutcome => forfeitWinner != 0 ? forfeitWinner : Rings.active ? Rings.winner : !OverthrowActive ? 0 : resultDelivered ? (round.cyanScore == 2 ? 1 : -1) :
        (Stars.cyanScore == 2 ? 1 : Stars.orangeScore == 2 ? -1 : 0);
    public ResonancePillarState Pillar(int index) => default;
    public int Side(BoundaryPlayerState fighter) => fighter && fighter.Seat != 0 ? (fighter.Seat > 0 ? 1 : -1) :
        fighter != null && fighter.id.HasValue &&
        fighter.id.Value.Equals(cyanFighter.value) ? 1 : -1;

    private bool Participant(BoundaryPlayerState fighter) =>
        fighter && fighter.isSpawned && fighter.gameObject.scene == gameObject.scene &&
        (ColiseumAdmission.MatchSeats > 0 ? fighter.Seat != 0 : fighter == cyan || fighter == orange);

    private int CarrierKey(BoundaryPlayerState fighter) => fighter.Seat != 0 ? fighter.Seat : Side(fighter);
    private int PickupIndex(BoundaryPlayerState fighter)
    {
        int key = CarrierKey(fighter);
        return (Mathf.Abs(key) - 1) * 2 + (key < 0 ? 1 : 0);
    }

    private void ResetOverthrow()
    {
        ResetRings();
        decisive = default;
        bowFlight = bowBounced = false;
        round = default;
        starState.value = default;
        cyan = orange = null;
        resultDelivered = false;
        TutorialStep = StarLesson.None;
        lessonResetAt = 0;
        lastStarHook = null;
        clashCount = lastTouch = 0;
        lastDysonSpawn = default;
        dysonSupport = null;
        dysonFalling = false;
        retryDysonAt = 0;
        System.Array.Clear(pickupUnlock, 0, pickupUnlock.Length);
        roundResume = nextSnapshot = 0;
        ballVelocity = shipVelocity = Vector3.zero;
        ballOutsideSince = -1;
    }

    private void TickOverthrow()
    {
        if (resultDelivered || TutorialStep == StarLesson.Complete) return;
        BoundaryPlayerState holder = null;
        if (ColiseumAdmission.MatchSeats > 0)
        {
            // Keep the surviving players on their original teams. A reconnect
            // reclaims the same signed seat, even when spawn order changes.
            cyan = orange = null;
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var player = fighters[i];
                if (!Participant(player)) continue;
                if (player.Seat > 0) cyan = player;
                else orange = player;
                if (round.carrier == player.Seat) holder = player;
            }
            if (round.carrier != 0 && !holder)
            {
                round.chargeStarted = 0;
                round.carrier = lastTouch = 0;
                ballVelocity = Vector3.zero;
                PublishStars();
            }
            if (!cyan && !orange) return;
        }
        else if (!cyan || !orange || !cyan.isSpawned || !orange.isSpawned)
        {
            if (round.carrier != 0 && !(round.carrier > 0 ? cyan && cyan.isSpawned : orange && orange.isSpawned))
            {
                round.chargeStarted = 0;
                round.carrier = lastTouch = 0;
                PublishStars();
            }
            if (!BoundaryPlayerState.TryGetMatchPair(gameObject.scene, out var first, out var second)) return;
            if (first == orange || second == cyan) (first, second) = (second, first);
            cyan = first;
            orange = second;
            cyanFighter.value = cyan.id.Value;
        }
        if (GameManager.I && GameManager.I.RiftMatch)
        {
            TickRings();
            return;
        }
        if (!round.active || (round.energized && CinematicTime >= roundResume))
        {
            if (OverthrowActive && round.WinningIgnition)
            {
                resultDelivered = true;
                var fighters = BoundaryPlayerState.Fighters;
                for (int i = 0; i < fighters.Count; i++)
                    if (Participant(fighters[i])) fighters[i].GetComponent<PlayerAbilities>().ResetOverthrowLife();
                SubmitDuel(round.cyanScore >= 2 ? 1 : -1);
                int winner = round.cyanScore >= 2 ? 1 : -1;
                string play = decisive.Dyson(winner, Mathf.Min(round.cyanScore, round.orangeScore));
                ShowOverthrowResult(winner, $"Dyson ignition (Cyan {round.cyanScore}, Orange {round.orangeScore})\n{play}");
                return;
            }
            SpawnStars();
        }
        if (!round.active || round.energized) return;
        if (TutorialStep != StarLesson.None && TutorialHuman && !TutorialHuman.Respawning)
        {
            bool stranded = (TutorialHuman.transform.position - round.ship).sqrMagnitude > 40f * 40f;
            bool loose = round.carrier == 0 && (!round.bubble ||
                !StarMatchState.CanReachBall(TutorialHuman.transform.position, round.ball));
            if (!loose && !stranded) lessonResetAt = 0;
            else if (lessonResetAt == 0) lessonResetAt = NetworkTime + 2.8;
            else if (NetworkTime >= lessonResetAt)
            {
                // End this practice attempt before showing a retry cue. A bouncing shot
                // in a competitive match must never be classified as a miss here.
                if (stranded) PrepareStarLesson();
                bool missed = TutorialStep == StarLesson.Score && !round.bubble && round.carrier == 0;
                if (round.carrier == 0)
                {
                    PlaceLessonStar();
                    if (missed) BoundaryHUD.ActionHint(TutorialHuman, "Try again  /  Aim for the sphere");
                }
                PublishStars();
                lessonResetAt = 0;
            }
        }
        if (round.bubble || round.carrier != 0) ballOutsideSince = -1;
        // Put both objectives on the same fixed timeline. Check each half-step
        // independently so a bank shot is not reduced to a single end-to-end chord.
        const int substeps = 2;
        float dt = Time.fixedDeltaTime / substeps;
        Vector3 carriedFrom = round.ball;
        Vector3 carriedTo = round.carrier == 0 ? carriedFrom : HandPosition(holder ? holder : round.carrier > 0 ? cyan : orange);
        if (LostRoof(dysonSupport))
        {
            dysonSupport = null;
            dysonFalling = true;
        }
        bool scored = false;
        for (int step = 0; step < substeps; step++)
        {
            Vector3 relativeStart = round.ball - round.ship;
            MoveObjective(ref round.ship, ref shipVelocity, StarMatchState.DysonRadius, dt, false);
            shipVelocity *= Mathf.Exp(-DysonDrag * dt);
            if (dysonFalling) FallDyson(dt);
            if (round.carrier != 0)
                round.ball = Vector3.Lerp(carriedFrom, carriedTo, (step + 1f) / substeps);
            else if (!round.bubble)
            {
                MoveObjective(ref round.ball, ref ballVelocity, StarMatchState.BallRadius, dt, true);
                if (round.ball.y > StarMatchState.UpperPlayLimit)
                {
                    round.ball.y = StarMatchState.UpperPlayLimit;
                    ballVelocity.y = Mathf.Min(ballVelocity.y, 0f);
                }
                double now = NetworkTime;
                if (!BoundaryPlayerState.IsOutsideCityBounds(this, round.ball, ballOutsideSince >= 0))
                    ballOutsideSince = -1;
                else if (ballOutsideSince < 0)
                    ballOutsideSince = now;

                if (round.ball.y <= BoundarySkyline.HorizonY ||
                    (ballOutsideSince >= 0 && now - ballOutsideSince >= (cyan ? cyan : orange).CityBoundsEscapeSeconds))
                {
                    round.ball = StationStarSpawn;
                    round.bubble = true;
                    ballVelocity = Vector3.zero;
                    lastTouch = 0;
                    ballOutsideSince = -1;
                }
            }
            if (round.carrier != 0 || lastTouch == 0 || (TutorialStep != StarLesson.None && TutorialStep != StarLesson.Score) ||
                !StarMatchState.CrossesDyson(relativeStart, round.ball - round.ship)) continue;
            if (TutorialStep == StarLesson.Score && lastTouch != Side(TutorialHuman)) continue;
            scored = true;
            break;
        }
        if (scored)
        {
            if (lastTouch == 1) round.cyanScore++; else round.orangeScore++;
            round.carrier = 0;
            round.ball = round.ship;
            round.energized = true;
            round.ignitionTime = CinematicTime;
            ballVelocity = shipVelocity = Vector3.zero;
            bool winning = OverthrowActive && round.WinningIgnition;
            roundResume = round.ignitionTime + (winning ? StarMatchState.WinningResultDelay : StarMatchState.AbsorptionEnd);
            var victor = lastTouch == 1 ? cyan : orange;
            if (winning && victor && victor.GetComponent<PlayerAbilities>().EquippedSkinId == "stripes")
                roundResume = round.ignitionTime;
            ServerHoldCinematic(roundResume);
            if (TutorialStep == StarLesson.Score && round.WinningIgnition)
            {
                TutorialStep = StarLesson.Complete;
                GameManager.I?.EarnStarTutorialFeat();
            }
            PublishStars();
            return;
        }
        // A relocation is discontinuous. Never sweep a scoring segment across the city.
        if (dysonFalling && NearVoid && NetworkTime >= retryDysonAt)
        {
            if (TrySpawnDyson(StationStarSpawn, out var destination))
            {
                round.ship = destination;
                shipVelocity = Vector3.zero;
                PublishStars();
                return;
            }
            retryDysonAt = NetworkTime + 1;
        }
        if (NetworkTime >= nextSnapshot && (starState.value.ball != round.ball || starState.value.ship != round.ship))
            PublishStars();
    }

    private bool NearVoid => round.ship.y - StarMatchState.DysonRadius <=
        StarMatchState.LowerLimitAt(round.ship) + 2f;

    private void FallDyson(float dt)
    {
        if (NearVoid) return;
        float descent = DysonFallSpeed * dt;
        bool landed = gameObject.scene.GetPhysicsScene().SphereCast(round.ship, StarMatchState.DysonRadius,
            Vector3.down, out var hit, descent + .12f, 1<<3, QueryTriggerInteraction.Ignore);
        round.ship.y -= landed ? Mathf.Max(0f, hit.distance - .12f) : descent;
        // A ledge reached on the same step as the void threshold cannot cancel relocation.
        if (landed && !NearVoid && !hit.rigidbody && hit.normal.y > .5f)
        {
            dysonSupport = hit.collider;
            dysonFalling = false;
        }
    }

    internal Vector3 PredictDysonPosition(float seconds)
    {
        float travel = (1f - Mathf.Exp(-DysonDrag * Mathf.Max(0f, seconds))) / DysonDrag;
        return round.ship + shipVelocity * travel + (dysonFalling ? Vector3.down * (DysonFallSpeed * Mathf.Max(0, seconds)) : Vector3.zero);
    }

    private void PublishStars()
    {
        nextSnapshot = NetworkTime + .08;
        starState.value = round;
    }

    private static Vector3 HandPosition(BoundaryPlayerState who) =>
        who.transform.position + who.transform.forward * 1.05f + Vector3.up * .48f;

    private void MoveObjective(ref Vector3 position, ref Vector3 velocity, float radius, float dt, bool isBall)
    {
        Vector3 acceleration = isBall ? StarMatchState.BallGravity : Vector3.zero;
        Vector3 step = StarMatchState.BallisticDisplacement(velocity, acceleration, dt);
        velocity += acceleration * dt;
        float distance = step.magnitude;
        if (distance < .0001f) return;
        if (CastObjectiveSurface(position, radius, step / distance, distance + .005f, out var hit))
        {
            if (isBall && Vector3.Dot(velocity, hit.normal) <= -StarBankMinimumImpactSpeed)
                decisive.Impact();
            if (isBall && isClient && Vector3.Dot(velocity, hit.normal) <= -StarBankMinimumImpactSpeed &&
                hit.collider && hit.collider.TryGetComponent<CityBaseScreen>(out _))
                ColiseumAudio.Play(ColiseumAudio.Bank.platformBank, hit.point, .65f, transform);
            if (isBall && Vector3.Dot(velocity, hit.normal) < -4f)
                CityFractureWorld.InScene(gameObject.scene)?.Flagship?.Hit(this, hit.collider, hit.point, velocity.magnitude);
            position += step.normalized * Mathf.Clamp(hit.distance-.005f,0,distance);
            float restitution = isBall ? .48f : .28f;
            if (bowFlight && isBall && hit.normal.y > .55f && Vector3.Dot(velocity,hit.normal) < 0)
            {
                restitution = bowBounced ? 0f : .38f;
                bowBounced = true;
            }
            velocity = StarMatchState.BounceVelocity(velocity, hit.normal, restitution);
            if (velocity.sqrMagnitude < .3f) velocity = Vector3.zero;
        }
        else if (isBall || StarMatchState.InArena(position + step)) position += step;
        else velocity = Vector3.zero;
    }

    private int objectiveDebrisMask;
    private readonly RaycastHit[] objectiveDebrisHits = new RaycastHit[64];

    internal bool CastObjectiveSurface(Vector3 position, float radius, Vector3 direction, float distance,
        out RaycastHit hit)
    {
        var physics = gameObject.scene.GetPhysicsScene();
        bool found = physics.SphereCast(position, radius, direction, out hit, distance, 1 << 3,
            QueryTriggerInteraction.Ignore);
        float nearest = found ? hit.distance : distance;
        if (objectiveDebrisMask == 0)
            objectiveDebrisMask = LayerMask.GetMask("Debris");
        int count = physics.SphereCast(position, radius, direction, objectiveDebrisHits, nearest,
            objectiveDebrisMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = objectiveDebrisHits[i];
            // The Dyson landing ring supports players. Its scoring volume is swept separately.
            if ((dysonDeck && candidate.rigidbody == dysonDeck) || (found && candidate.distance >= nearest))
                continue;
            hit = candidate;
            nearest = candidate.distance;
            found = true;
        }
        return found;
    }

    // A sphere cast can miss a wall when its starting sphere already overlaps it.
    private void ClearLaunchOverlap(ref Vector3 center, ref Vector3 velocity)
    {
        if (!launchProbe)
        {
            var probe = new GameObject("Star launch clearance");
            probe.transform.SetParent(transform, true);
            launchProbe = probe.AddComponent<SphereCollider>();
            probe.layer = LayerMask.NameToLayer("Ignore Raycast");
            launchProbe.isTrigger = true;
            probe.transform.position = Vector3.down * 10000f;
            launchProbe.radius = StarMatchState.BallRadius;
        }
        var physics = gameObject.scene.GetPhysicsScene();
        int mask = (1 << 3) | LayerMask.GetMask("Debris");
        for (int pass = 0; pass < 4; pass++)
        {
            int count = physics.OverlapSphere(center, StarMatchState.BallRadius, launchContacts, mask,
                QueryTriggerInteraction.Ignore);
            bool moved = false;
            for (int i = 0; i < count; i++)
            {
                var wall = launchContacts[i];
                if (dysonDeck && wall.attachedRigidbody == dysonDeck) continue;
                Vector3 normal;
                float depth;
                if (wall is BoxCollider || wall is SphereCollider || wall is CapsuleCollider)
                {
                    Vector3 separation = center - wall.ClosestPoint(center);
                    float distance = separation.magnitude;
                    if (distance > .0001f)
                    {
                        depth = StarMatchState.BallRadius - distance;
                        if (depth <= 0f) continue;
                        normal = separation / distance;
                        center += normal * (depth + .01f);
                        velocity = StarMatchState.BounceVelocity(velocity, normal, .48f);
                        moved = true;
                        continue;
                    }
                }
                if (!Physics.ComputePenetration(launchProbe, center, Quaternion.identity, wall,
                    wall.transform.position, wall.transform.rotation, out normal, out depth)) continue;
                center += normal * (depth + .01f);
                velocity = StarMatchState.BounceVelocity(velocity, normal, .48f);
                moved = true;
            }
            if (!moved) break;
        }
    }

    private static Vector3 StationStarSpawn => new Vector3(ColiseumLandmarks.Station.x,
        ColiseumLandmarks.StationFloor + 2.35f, ColiseumLandmarks.Station.z);

    private void SpawnStars()
    {
        decisive = default;
        bowFlight = bowBounced = false;
        lastStarHook = null;
        lessonResetAt = 0;
        var ball = StationStarSpawn;
        if (!TrySpawnDyson(ball, out var ship)) return;
        round.ship = ship;
        round.ball = ball;
        round.active = true;
        round.bubble = true;
        round.chargeStarted = 0;
        round.energized = false;
        round.carrier = lastTouch = 0;
        System.Array.Clear(pickupUnlock, 0, pickupUnlock.Length);
        ballVelocity = shipVelocity = Vector3.zero;
        if (GameManager.I && GameManager.I.IsStarTutorial)
            PrepareStarLesson();
        PublishStars();
    }

    private void PrepareStarLesson()
    {
        if (TutorialStep == StarLesson.None) TutorialStep = StarLesson.Grapple;
        if (!TutorialHuman || !TutorialOpponent) return;
        if (TutorialOpponent.TryGetComponent<BoundaryCpuController>(out var brain)) brain.enabled = false;

        // Use supported deck samples around the scoring sphere. This keeps the
        // short lesson away from the station approach and the normal combat routes.
        var horizontal = new Vector3(round.ship.x, 0f, round.ship.z).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, horizontal);
        PlaceTutorialFighter(TutorialHuman, round.ship + across * 9f);
        PlaceTutorialFighter(TutorialOpponent, round.ship + across * 15f);
        if (round.carrier == 0) PlaceLessonStar();
    }

    private void PlaceLessonStar()
    {
        var origin = TutorialHuman.transform.position + Vector3.up * .45f;
        Vector3 forward = (round.ship - origin).normalized;
        float gap = Vector3.Distance(origin, round.ship) - StarMatchState.DysonRadius - StarMatchState.BallRadius;
        float reach = Mathf.Clamp(gap - .25f, 1.1f, 5f);
        if (CastObjectiveSurface(origin, StarMatchState.BallRadius, forward, reach, out var hit))
            reach = Mathf.Max(0, hit.distance - .05f);
        round.ball = origin + forward * reach;
        ballVelocity = Vector3.zero;
        round.bubble = true;
        lastTouch = 0;
        bowFlight = bowBounced = false;
    }

    private void PlaceTutorialFighter(BoundaryPlayerState fighter, Vector3 near)
    {
        if (!fighter.TryGetComponent<PlayerMovement>(out var movement)) return;
        for (int sample = 0; sample < 9; sample++)
        {
            Vector3 offset = sample == 0 ? Vector3.zero :
                Quaternion.Euler(0f, sample * 45f, 0f) * Vector3.forward * 3f;
            Vector3 probe = new Vector3(near.x, near.y + 4f, near.z) + offset;
            if (!TrySupported(probe, PlayerMovement.StandingCenterHeight, out var position, true)) continue;
            movement.rb.position = movement.transform.position = position;
            movement.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            return;
        }
    }

    internal void AcceptedObjectiveHook(BoundaryPlayerState who, Vector3 target)
    {
        if (!isServer || !round.active || round.energized || round.carrier != 0 ||
            !Participant(who) || (round.ball - target).sqrMagnitude > .001f) return;
        lastStarHook = who;
        hookExpiresAt = NetworkTime + 3;
        TutorialGrappleAccepted(who);
    }

    internal void TutorialGrappleAccepted(BoundaryPlayerState who)
    {
        if (TutorialStep == StarLesson.Grapple && who == TutorialHuman)
            TutorialStep = StarLesson.ChargeThrow;
    }

    // The standalone residential roofs sit inside the accessible skyline.
    private static readonly Vector3[] DysonResidentialRoofs =
    {
        new(-41f, 31f, 72f), new(-24f, 22f, 78f),
        new(49f, 43f, 153f), new(-135f, 64f, -105f)
    };

    private bool TrySpawnDyson(Vector3 station, out Vector3 point)
    {
        const float minimumStationDistance = 140f;
        const float minimumRoofHeight = 20f;
        float maximumShipHeight = GameManager.I && GameManager.I.IsStarTutorial
            ? 46f : StarMatchState.UpperPlayLimit - 3f;
        var physics = gameObject.scene.GetPhysicsScene();
        Vector3 selected = default;
        Collider support = null;
        float best = -1f;

        bool favorDistrict = Random.value < .5f;
        void ConsiderRoof(Vector3 probe, bool district = false)
        {
            probe.y = 160f; // Cast from clear sky so an interior ceiling or shelf cannot win.
            Vector3 stationOffset = probe - station;
            if (stationOffset.x * stationOffset.x + stationOffset.z * stationOffset.z <
                minimumStationDistance * minimumStationDistance) return;
            if (!physics.Raycast(probe, Vector3.down, out var roof, probe.y - minimumRoofHeight,
                1 << 3, QueryTriggerInteraction.Ignore) || roof.rigidbody || roof.normal.y < .95f) return;

            float radius = StarMatchState.DysonRadius;
            Vector3 candidate = roof.point + Vector3.up * (radius + .12f);
            if (dysonFalling && Vector3.ProjectOnPlane(candidate - round.ship, Vector3.up).sqrMagnitude < 15f * 15f) return;
            if (candidate.y > maximumShipHeight || !StarMatchState.InArena(candidate) ||
                physics.OverlapSphere(candidate, radius, objectiveOverlap, 1 << 3,
                    QueryTriggerInteraction.Ignore) > 0) return;

            // Require a standing approach from the arena side with clear headroom.
            Vector3 approach = Vector3.ProjectOnPlane(station-candidate,Vector3.up).normalized;
            Vector3 footProbe = roof.point + approach*(radius+1.2f) + Vector3.up*1.5f;
            if (!physics.Raycast(footProbe,Vector3.down,out var landing,3f,1<<3,QueryTriggerInteraction.Ignore) ||
                landing.normal.y < .8f || physics.OverlapCapsule(landing.point+Vector3.up*.55f,
                    landing.point+Vector3.up*2f,.48f,objectiveOverlap,1<<3,QueryTriggerInteraction.Ignore)>0) return;
            Vector3 eye = landing.point + Vector3.up*1.5f;
            Vector3 sightline = candidate-eye;
            if (physics.Raycast(eye,sightline.normalized,out _,sightline.magnitude,1<<3,QueryTriggerInteraction.Ignore)) return;
            Vector3 change = candidate - lastDysonSpawn;
            float variation = lastDysonSpawn == Vector3.zero ? 0f :
                (change.x * change.x + change.z * change.z >= 55f * 55f ? 2f : 0f) +
                (Mathf.Abs(change.y) >= 8f ? 1f : 0f);
            float score = variation + (district == favorDistrict ? .5f : 0f) + Random.value * .5f;
            if (score <= best) return;
            best = score;
            selected = candidate;
            support = roof.collider;
        }

        foreach (Vector3 roof in ColiseumUndercity.DistrictRoofs)
            ConsiderRoof(roof, true);
        foreach (Vector3 roof in DysonResidentialRoofs)
            ConsiderRoof(roof + Vector3.up * 12f);

        // Sample across the faceted crown rather than assuming every tower has
        // the same footprint, elevation, or an unobstructed center.
        for (int bay = 0; bay < 40; bay++)
        for (int offset = -1; offset <= 1; offset++)
        for (int depth = 0; depth < 3; depth++)
            ConsiderRoof(ColiseumGeometry.Polar(bay * 9f + offset * 1.1f, 206f + depth * 3f, 105f));

        point = selected;
        if (best < 0f) return false;
        lastDysonSpawn = selected;
        dysonSupport = support;
        dysonFalling = false;
        retryDysonAt = 0;
        return true;
    }

    private readonly Collider[] objectiveOverlap = new Collider[1];

    private bool TrySupported(Vector3 probe, float radius, out Vector3 point, bool fighter=false)
    {
        var physics = gameObject.scene.GetPhysicsScene();
        point = default;
        if (!physics.Raycast(probe, Vector3.down, out var hit, 74, 1 << 3, QueryTriggerInteraction.Ignore) ||
            hit.normal.y < .85f) return false;
        point = hit.point + Vector3.up * (radius + .12f);
        return (fighter ? StarMatchState.FighterInArena(point) : StarMatchState.InArena(point)) && physics.OverlapSphere(point, radius, objectiveOverlap, 1 << 3, QueryTriggerInteraction.Ignore) == 0;
    }

    internal void StartStarCharge(BoundaryPlayerState fighter)
    {
        if (!isServer || CinematicPaused || !fighter || fighter.Respawning || !round.active || round.energized ||
            round.chargeStarted>0 || !CarryingStar(fighter)) return;
        round.chargeStarted=NetworkTime;
        PublishStars();
    }

    internal void CancelStarCharge(BoundaryPlayerState fighter)
    {
        if (!isServer || CinematicPaused || !fighter || !round.active || round.energized || !CarryingStar(fighter) ||
            !Participant(fighter) || round.chargeStarted <= 0) return;
        round.chargeStarted = 0;
        PublishStars();
    }

    internal bool ServerStarAction(BoundaryPlayerState who, bool throwing, Vector3 aim, bool soft)
    {
        if (!isServer || CinematicPaused || !StarObjectivesEnabled || !round.active || round.energized || resultDelivered ||
            !who || who.Respawning || !Participant(who) || who.State == BoundaryKnockoutState.Consumed ||
            who.CurrentHealth <= 0) return false;
        int side = Side(who);
        if (!throwing)
        {
            if (round.carrier != 0 || NetworkTime < pickupUnlock[PickupIndex(who)] ||
                !StarMatchState.CanReachBall(who.transform.position, round.ball)) return false;
            bowFlight = bowBounced = false;
            round.bubble=false;
            round.chargeStarted=0;
            round.carrier = CarrierKey(who);
            if (lastTouch == 0) decisive = default;
            decisive.Catch(round.carrier);
            if (lastStarHook == who && NetworkTime <= hookExpiresAt) NoteAscentRecovery(who);
            lastStarHook = null;
            if (TutorialStep == StarLesson.Grapple && who == TutorialHuman)
                TutorialStep = StarLesson.ChargeThrow;
            lastTouch = side;
            round.ball = HandPosition(who);
            ballVelocity = Vector3.zero;
        }
        else
        {
            if (round.carrier != CarrierKey(who) || !StarMatchState.ValidAim(aim)) return false;
            if (TutorialStep == StarLesson.ChargeThrow && who == TutorialHuman)
                TutorialStep = StarLesson.Score;
            decisive.Release(round.carrier);
            round.carrier = 0;
            lastTouch = side;
            round.ball = who.transform.position + Vector3.up * .5f;
            bowFlight = true;
            bowBounced = false;
            Vector3 forward = aim.normalized;
            Vector3 motion = who.TryGetComponent<PlayerMovement>(out var movement) ? movement.WorldVelocity : Vector3.zero;
            ballVelocity = StarMatchState.BowVelocity(forward,0f,motion);
            ClearLaunchOverlap(ref round.ball, ref ballVelocity);
            const float reach = .86f;
            float offset = Vector3.Dot(forward, ballVelocity) <= 0f ? 0f : CastObjectiveSurface(round.ball,StarMatchState.BallRadius,forward,reach,out var surface)
                ? Mathf.Max(0,surface.distance-.01f) : reach;
            Vector3 muzzle = round.ball+forward*offset;
            if (!StarMatchState.CrossesDyson(round.ball-round.ship,muzzle-round.ship))
                round.ball = muzzle;
            round.chargeStarted=0;
            who.GetComponent<PlayerAbilities>()?.ShowStarThrow(aim.normalized);
            pickupUnlock[PickupIndex(who)] = NetworkTime + StarMatchState.PickupCooldown;
        }
        PublishStars();
        return true;
    }

    internal void FumbleStar(BoundaryPlayerState who, BoundaryPlayerState attacker = null, Vector3? incomingDirection = null)
    {
        if (!isServer || !CarryingStar(who)) return;
        bowFlight = bowBounced = false;
        pickupUnlock[PickupIndex(who)] = NetworkTime + StarMatchState.PickupCooldown;
        round.chargeStarted=0;
        round.carrier = lastTouch = 0;
        round.ball = who.transform.position + Vector3.up * .6f;
        if (incomingDirection.HasValue)
        {
            ballVelocity = incomingDirection.Value.normalized * 10f;
            damageFumbleTick = Time.fixedTimeAsDouble;
            ClearLaunchOverlap(ref round.ball, ref ballVelocity);
        }
        else ballVelocity = Vector3.up * 6 + who.transform.forward * 3;
        PublishStars();
    }

    internal void PullFreeStarIntoWell(BoundaryPlayerState caster, Vector3 center, float dt)
    {
        if (!isServer || !round.active || round.energized || round.carrier != 0 ||
            !caster || caster.Respawning || !Participant(caster)) return;
        Vector3 offset = center - round.ball;
        float distance = offset.magnitude;
        const float radius = 17f, acceleration = 52f, softCore = 2f;
        if (distance <= .01f || distance >= radius ||
            Physics.Linecast(round.ball, center, CityShotAim.CoverMask, QueryTriggerInteraction.Ignore)) return;
        float strength = Mathf.SmoothStep(0f, 1f, 1f - distance / radius) *
            Mathf.Clamp01(distance / softCore);
        round.bubble = false;
        ballVelocity = Vector3.ClampMagnitude(ballVelocity + offset / distance * (acceleration * strength * dt), 65f);
        lastTouch = Side(caster);
        decisive.Deflect(CarrierKey(caster), false);
    }

    internal void StarImpulse(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length,
        float radius, float impulse, bool radial = false, bool tether = false, bool throughCover = false) =>
        ApplyStarImpulse(who,from,direction,length,radius,impulse,radial,tether,throughCover,false);

    internal void SliceStar(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length) =>
        ApplyStarImpulse(who,from,direction,length,2.6f,36f,false,false,false,true);

    private void ApplyStarImpulse(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length,
        float radius, float impulse, bool radial, bool tether, bool throughCover, bool slice)
    {
        if (!isServer || !round.active || round.energized || !who || who.Respawning || !Participant(who)) return;
        for (int i = 0; i < 2; i++)
        {
            bool ball = i == 0;
            if (ball && (round.carrier != 0 || Time.fixedTimeAsDouble == damageFumbleTick)) continue;
            Vector3 pos = ball ? round.ball : round.ship;
            Vector3 offset = pos - from;
            Vector3 near = from + direction * Mathf.Clamp(Vector3.Dot(offset, direction), 0, length);
            Vector3 toward = near - pos;
            float distance = toward.magnitude;
            float weight = 1 - distance / radius;
            if (weight <= 0 || (tether && distance < .05f) ||
                (!throughCover && Physics.Linecast(near, pos, 1 << 3, QueryTriggerInteraction.Ignore))) continue;
            Vector3 axis = tether ? toward / distance :
                radial ? (offset.sqrMagnitude > .01f ? offset.normalized : Vector3.up) : direction;
            Vector3 delta = axis * (impulse * weight);
            if (ball)
            {
                round.bubble=false;
                ballVelocity = Vector3.ClampMagnitude(ballVelocity + delta, 65);
                lastTouch = Side(who);
                decisive.Deflect(CarrierKey(who), slice);
            }
            else shipVelocity = Vector3.ClampMagnitude(shipVelocity + delta * .28f, 18);
        }
    }

    [ObserversRpc(runLocally: true)]
    private void ShowOverthrowResult(int winningSide, string summary)
    {
        var me = BoundaryPlayerState.LocalHuman(gameObject.scene);
        if (!me || !GameManager.I) return;
        bool won = Side(me) == winningSide;
        // The confirmed result describes a team play, with no individual credit.
        if (won && summary != null && summary.EndsWith(DecisivePlay.WinningPass, System.StringComparison.Ordinal))
            SfxManager.Cue(Fx.Assist,.36f);
        BoundaryPlayerState winner = won ? me : null;
        if (!won)
        {
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                if (fighter && fighter.isSpawned && fighter.gameObject.scene == gameObject.scene &&
                    Side(fighter) == winningSide) { winner = fighter; break; }
            }
        }
        GameManager.I.EndConfirmedMatch(won, summary, winner);
    }

    public bool HoldsDistrict(BoundaryPlayerState who) => false;
    public bool NeedsEngagement => round.carrier != 0;
    private Rigidbody dysonDeck;
    private const float DeckTop = .16f;
    private const float DeckRadius = 3.12f;
    private const int DeckSegments = 24;
    private const int FlagshipRespawnSlotCount = 4;

    // The existing outer hull doubles as an indestructible emergency landing.
    // Ground probes for the ship's own motion and ball trajectory exclude this layer.
    private void SyncDysonDeck()
    {
        var stars = Stars;
        if (!stars.active)
        {
            if (dysonDeck && dysonDeck.gameObject.activeSelf) dysonDeck.gameObject.SetActive(false);
            return;
        }
        if (!dysonDeck)
        {
            var hull = new GameObject("Dyson landing ring");
            hull.transform.SetParent(transform, false);
            dysonDeck = hull.AddComponent<Rigidbody>();
            dysonDeck.isKinematic = true;
            dysonDeck.useGravity = false;
            int layer = LayerMask.NameToLayer("Debris");
            for (int i = 0; i < DeckSegments; i++)
            {
                float angle = (i + .5f) * (360f / DeckSegments);
                var panel = new GameObject("Hull panel");
                panel.layer = layer;
                panel.transform.SetParent(hull.transform, false);
                panel.transform.localPosition = ColiseumGeometry.Polar(angle, DeckRadius, DeckTop - .14f);
                panel.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
                panel.AddComponent<BoxCollider>().size = new Vector3(.85f, .28f, 2.84f);
            }
        }
        if (!dysonDeck.gameObject.activeSelf) dysonDeck.gameObject.SetActive(true);
        if (dysonDeck.position != stars.ship) dysonDeck.position = stars.ship;
    }

    internal bool TryGetFlagshipRespawn(BoundaryPlayerState fighter, out Vector3 site)
    {
        site = default;
        if (!isServer || (!round.active && !rings.active)) return false;
        var flagship = CityFractureWorld.InScene(gameObject.scene)?.Flagship;
        if (!flagship) return false;
        int firstSlot = (Side(fighter) > 0 ? 0 : FlagshipRespawnSlotCount / 2) + (Mathf.Abs(fighter.Seat) == 2 ? 1 : 0);
        float foot = fighter.LandingFootOffset;
        float radius = PlayerMovement.ScaleDistance(.44f);
        float lowerStem = Mathf.Max(0f, foot - radius - .035f);
        float upperStem = Mathf.Max(lowerStem, PlayerMovement.StandingCenterHeight - radius);
        var physics = gameObject.scene.GetPhysicsScene();
        int solidLayers = (1 << 3) | (1 << LayerMask.NameToLayer("Debris"));
        for (int i = 0; i < FlagshipRespawnSlotCount; i++)
        {
            int slot = (firstSlot + i) % FlagshipRespawnSlotCount;
            Vector3 probe = flagship.transform.TransformPoint(new Vector3(
                (slot % 2 == 0 ? -1f : 1f) * 2f, 60f, slot < 2 ? -18f : 18f));
            if (!physics.Raycast(probe, Vector3.down, out var floor, 90f, solidLayers, QueryTriggerInteraction.Ignore) ||
                !floor.transform.IsChildOf(flagship.transform) || floor.normal.y < .65f) continue;
            Vector3 center = floor.point + Vector3.up * (foot + .2f);
            bool occupied = false;
            var fighters = BoundaryPlayerState.Fighters;
            for (int j = 0; j < fighters.Count; j++)
            {
                var other = fighters[j];
                if (other != fighter && Participant(other) && !other.Respawning &&
                    (other.transform.position - center).sqrMagnitude <= 2.25f) { occupied = true; break; }
            }
            if (occupied ||
                physics.OverlapCapsule(center - Vector3.up * lowerStem, center + Vector3.up * upperStem,
                    radius, objectiveOverlap, solidLayers, QueryTriggerInteraction.Ignore) > 0) continue;
            site = center;
            return true;
        }
        return false;
    }
    internal void RecordDuelContact(BoundaryPlayerState attacker, bool damagingHit = true) { }
    internal void AwardControl(BoundaryPlayerState fighter, int amount)
    {
        if (isServer && amount == DomainOverthrowRules.ClashAward) clashCount++;
    }
#else
    internal Vector3 ServerBallVelocity => Vector3.zero;
    public StarMatchState Stars => default;
    internal bool TeamShotInFlight(BoundaryPlayerState player) => false;
    private bool NearVoid => round.ship.y - StarMatchState.DysonRadius <=
        StarMatchState.LowerLimitAt(round.ship) + 2f;

    private void FallDyson(float dt)
    {
        if (NearVoid) return;
        float descent = DysonFallSpeed * dt;
        bool landed = gameObject.scene.GetPhysicsScene().SphereCast(round.ship, StarMatchState.DysonRadius,
            Vector3.down, out var hit, descent + .12f, 1<<3, QueryTriggerInteraction.Ignore);
        round.ship.y -= landed ? Mathf.Max(0f, hit.distance - .12f) : descent;
        // A ledge reached on the same step as the void threshold cannot cancel relocation.
        if (landed && !NearVoid && !hit.rigidbody && hit.normal.y > .5f)
        {
            dysonSupport = hit.collider;
            dysonFalling = false;
        }
    }

    internal Vector3 PredictDysonPosition(float seconds) => default;
    internal bool CastObjectiveSurface(Vector3 position, float radius, Vector3 direction, float distance,
        out RaycastHit hit) => gameObject.scene.GetPhysicsScene().SphereCast(position, radius, direction,
            out hit, distance, 1 << 3, QueryTriggerInteraction.Ignore);
    internal bool ServerStarAction(BoundaryPlayerState who, bool throwing, Vector3 aim, bool soft) => false;
    internal StarLesson TutorialStep => StarLesson.None;
    internal void TutorialGrappleAccepted(BoundaryPlayerState who) { }
    internal void AcceptedObjectiveHook(BoundaryPlayerState who, Vector3 target) { }
    internal void FumbleStar(BoundaryPlayerState who, BoundaryPlayerState attacker = null, Vector3? incomingDirection = null) { }
    internal void SliceStar(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length) { }
    internal void StarImpulse(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length, float radius, float impulse, bool radial = false, bool tether = false, bool throughCover = false) { }
    public bool NeedsEngagement => false;
    public int CyanControl => 500;
    public int ClashOutcome => 0;
    public ResonancePillarState Pillar(int index) => default;
    public int Side(BoundaryPlayerState fighter) => 0;
    private void SyncDysonDeck() { }
    private void TickOverthrow() { }
    private void ResetOverthrow() { }
    internal void AwardControl(BoundaryPlayerState fighter, int amount) { }
    public bool HoldsDistrict(BoundaryPlayerState who) => false;
#endif

    internal bool StarGrappleTarget(Vector3 origin, Vector3 unit, float reach, out Vector3 point)
    {
        var state = Stars;
        point = default;
        if (!state.active || state.energized) return false;
        float nearest = reach;
        bool found = false;
        for (int i=0; i<2; i++)
        {
            if (i==0 && state.carrier!=0) continue;
            Vector3 center = i==0 ? state.ball : state.ship;
            if (ColiseumMap.Selected && !GrappleAbility.IsColiseumAnchor(center)) continue;
            Vector3 delta = center-origin;
            float along = Vector3.Dot(delta,unit);
            float radius = i == 0 ? StarMatchState.BallRadius : StarMatchState.DysonRadius;
            if (along<0 || along>nearest || (delta-unit*along).sqrMagnitude>radius*radius ||
                Physics.Linecast(origin,center,1<<3,QueryTriggerInteraction.Ignore)) continue;
            nearest=along;
            point=center;
            found=true;
        }
        return found;
    }
    public bool CarryingStar(BoundaryPlayerState who) => who && Stars.carrier != 0 && Stars.carrier == (who.Seat != 0 ? who.Seat : Side(who));
    public Vector3 PillarPosition(int index) => DomainOverthrowRules.LocalPillar(index);
}

public sealed partial class BoundaryPlayerState
{
    internal bool RecentlyDisplaced => Time.time - lastDisplacementAt < 0.6f;
    private BoundaryPlayerState lastDisplacer;
    private float lastDisplacementAt = float.NegativeInfinity;
    private float lastDisplacementPower;
    private float lastOverthrowRespawn = float.NegativeInfinity;

    internal void RecordOverthrowDisplacement(BoundaryPlayerState source, Vector3 impulse)
    {
        float power = impulse.sqrMagnitude;
        if (source == null || source == this || IsAlly(source) || !isServer || lastOverthrowRespawn == Time.fixedTime ||
            !(power > 0.0001f) || float.IsInfinity(power)) return;
        if (Time.time == lastDisplacementAt && power <= lastDisplacementPower) return;
        lastDisplacementAt = Time.time;
        lastDisplacementPower = power;
        lastDisplacer = source;
    }

    internal void ReturnToDuelCrossing(bool west)
    {
        var body = movement.rb;
        body.position = Vector3.Lerp(ColiseumMap.Spawn(west), ColiseumMap.Spawn(!west), 0.25f);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    internal static bool TryGetMatchPair(UnityEngine.SceneManagement.Scene scene,
        out BoundaryPlayerState first, out BoundaryPlayerState second)
    {
        first = second = null;
        foreach (var fighter in ActivePlayers)
        {
            if (fighter == null || !fighter.isSpawned || !fighter.id.HasValue || fighter.gameObject.scene != scene) continue;
            if (first == null) first = fighter;
            else if (fighter != first) { second = fighter; break; }
        }
        if (second == null) return false;
        if (first.IsCpu) (first,second) = (second,first);
        return true;
    }

    internal static BoundaryPlayerState LocalHuman(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (var fighter in ActivePlayers)
            if (fighter != null && fighter.isOwner && !fighter.IsCpu && fighter.gameObject.scene == scene) return fighter;
        return null;
    }
}
