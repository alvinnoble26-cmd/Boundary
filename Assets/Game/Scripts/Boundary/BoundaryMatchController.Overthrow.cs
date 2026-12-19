using PurrNet;
using UnityEngine;

public sealed partial class BoundaryMatchController
{
    internal enum StarLesson { None, Grapple, ChargeThrow, Fumble, Score, Complete }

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
    private SphereCollider launchProbe;
    private readonly Collider[] launchContacts = new Collider[32];
    private bool bowFlight, bowBounced;
    private double nextSnapshot, roundResume;
    private double ballOutsideSince = -1;
    private int lastTouch;
    private double damageFumbleTick = double.NegativeInfinity;
    private readonly double[] pickupUnlock = new double[2];
    private Vector3 lastDysonSpawn;
    private bool resultDelivered;
    internal StarLesson TutorialStep { get; private set; }
    private double tutorialOpponentReadyAt;
    private BoundaryPlayerState TutorialHuman => cyan && !cyan.IsCpu ? cyan : orange;
    private BoundaryPlayerState TutorialOpponent => cyan && cyan.IsCpu ? cyan : orange;
    private int clashCount;
#if UNITY_EDITOR
    public int PlaytestClashAwards => clashCount;
#endif
    public StarMatchState Stars => isServer ? round : starState.value;
    public int CyanControl => 500;
    public int ClashOutcome => !OverthrowActive ? 0 : resultDelivered ? (round.cyanScore == 2 ? 1 : -1) :
        (Stars.cyanScore == 2 ? 1 : Stars.orangeScore == 2 ? -1 : 0);
    public ResonancePillarState Pillar(int index) => default;
    public int Side(BoundaryPlayerState fighter) => fighter != null && fighter.id.HasValue &&
        fighter.id.Value.Equals(cyanFighter.value) ? 1 : -1;

    private void ResetOverthrow()
    {
        bowFlight = bowBounced = false;
        round = default;
        starState.value = default;
        cyan = orange = null;
        resultDelivered = false;
        TutorialStep = StarLesson.None;
        tutorialOpponentReadyAt = 0;
        clashCount = lastTouch = 0;
        lastDysonSpawn = default;
        pickupUnlock[0] = pickupUnlock[1] = roundResume = nextSnapshot = 0;
        ballVelocity = shipVelocity = Vector3.zero;
        ballOutsideSince = -1;
    }

    private void TickOverthrow()
    {
        if (resultDelivered || TutorialStep == StarLesson.Complete) return;
        if (!cyan || !orange || !cyan.isSpawned || !orange.isSpawned)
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
        if (!round.active || (round.energized && NetworkTime >= roundResume))
        {
            if (OverthrowActive && round.WinningIgnition)
            {
                resultDelivered = true;
                cyan.GetComponent<PlayerAbilities>().ResetOverthrowLife();
                orange.GetComponent<PlayerAbilities>().ResetOverthrowLife();
                var victor = round.cyanScore >= 2 ? cyan : orange;
                ShowOverthrowResult(victor.id.Value, $"Dyson ignition (Cyan {round.cyanScore}, Orange {round.orangeScore})");
                return;
            }
            SpawnStars();
        }
        if (!round.active || round.energized) return;
        if (round.bubble || round.carrier != 0) ballOutsideSince = -1;
        if (TutorialStep == StarLesson.Fumble && tutorialOpponentReadyAt > 0 &&
            NetworkTime >= tutorialOpponentReadyAt && TutorialOpponent)
        {
            tutorialOpponentReadyAt = 0;
            round.carrier = Side(TutorialOpponent);
            round.bubble = false;
            round.ball = HandPosition(TutorialOpponent);
            ballVelocity = Vector3.zero;
            PublishStars();
        }
        // Put both objectives on the same fixed timeline. Check each half-step
        // independently so a bank shot is not reduced to a single end-to-end chord.
        const int substeps = 2;
        float dt = Time.fixedDeltaTime / substeps;
        Vector3 carriedFrom = round.ball;
        Vector3 carriedTo = round.carrier == 0 ? carriedFrom : HandPosition(round.carrier > 0 ? cyan : orange);
        bool scored = false;
        for (int step = 0; step < substeps; step++)
        {
            Vector3 relativeStart = round.ball - round.ship;
            MoveObjective(ref round.ship, ref shipVelocity, StarMatchState.DysonRadius, dt, false);
            shipVelocity *= Mathf.Exp(-DysonDrag * dt);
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
                    (ballOutsideSince >= 0 && now - ballOutsideSince >= cyan.CityBoundsEscapeSeconds))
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
            scored = true;
            break;
        }
        if (scored)
        {
            if (lastTouch == 1) round.cyanScore++; else round.orangeScore++;
            round.carrier = 0;
            round.ball = round.ship;
            round.energized = true;
            round.ignitionTime = NetworkTime;
            ballVelocity = shipVelocity = Vector3.zero;
            bool winning = OverthrowActive && round.WinningIgnition;
            roundResume = round.ignitionTime + (winning ? StarMatchState.WinningResultDelay : StarMatchState.AbsorptionEnd);
            if (winning && (lastTouch == 1 ? cyan : orange).GetComponent<PlayerAbilities>().EquippedSkinId == "stripes")
                roundResume = NetworkTime;
            if (TutorialStep == StarLesson.Score)
            {
                TutorialStep = StarLesson.Complete;
                GameManager.I?.EarnStarTutorialFeat();
            }
            PublishStars();
            return;
        }
        if (NetworkTime >= nextSnapshot && (starState.value.ball != round.ball || starState.value.ship != round.ship))
            PublishStars();
    }

    internal Vector3 PredictDysonPosition(float seconds)
    {
        float travel = (1f - Mathf.Exp(-DysonDrag * Mathf.Max(0f, seconds))) / DysonDrag;
        return round.ship + shipVelocity * travel;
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
            if (isBall && isClient && Vector3.Dot(velocity, hit.normal) <= -StarBankMinimumImpactSpeed)
                ColiseumAudio.Play(ColiseumAudio.Bank.platformBank, hit.point, 0.75f, transform);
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
        bowFlight = bowBounced = false;
        var ball = StationStarSpawn;
        if (!TrySpawnDyson(ball, out var ship)) return;
        round.ship = ship;
        round.ball = ball;
        round.active = true;
        round.bubble = true;
        round.chargeStarted = 0;
        round.energized = false;
        round.carrier = lastTouch = 0;
        pickupUnlock[0] = pickupUnlock[1] = 0;
        ballVelocity = shipVelocity = Vector3.zero;
        if (GameManager.I && GameManager.I.IsStarTutorial)
            PrepareStarLesson();
        PublishStars();
    }

    private void PrepareStarLesson()
    {
        TutorialStep = StarLesson.Grapple;
        if (!TutorialHuman || !TutorialOpponent) return;
        if (TutorialOpponent.TryGetComponent<BoundaryCpuController>(out var brain)) brain.enabled = false;

        // Use supported deck samples around the scoring sphere. This keeps the
        // short lesson away from the station approach and the normal combat routes.
        var horizontal = new Vector3(round.ship.x, 0f, round.ship.z).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, horizontal);
        PlaceTutorialFighter(TutorialHuman, round.ship + across * 9f);
        PlaceTutorialFighter(TutorialOpponent, round.ship + across * 15f);
        round.ball = TutorialHuman.transform.position + (round.ship - TutorialHuman.transform.position).normalized * 5f;
    }

    private void PlaceTutorialFighter(BoundaryPlayerState fighter, Vector3 near)
    {
        if (!fighter.TryGetComponent<PlayerMovement>(out var movement)) return;
        for (int sample = 0; sample < 9; sample++)
        {
            Vector3 offset = sample == 0 ? Vector3.zero :
                Quaternion.Euler(0f, sample * 45f, 0f) * Vector3.forward * 3f;
            Vector3 probe = new Vector3(near.x, round.ship.y + 4f, near.z) + offset;
            if (!TrySupported(probe, PlayerMovement.StandingCenterHeight, out var position, true)) continue;
            movement.rb.position = movement.transform.position = position;
            movement.rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            return;
        }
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
        float best = -1f;

        bool favorDistrict = Random.value < .5f;
        void ConsiderRoof(Vector3 probe, bool district = false)
        {
            probe.y = 160f; // Cast from clear sky so an interior ceiling or shelf cannot win.
            Vector3 stationOffset = probe - station;
            if (stationOffset.x * stationOffset.x + stationOffset.z * stationOffset.z <
                minimumStationDistance * minimumStationDistance) return;
            if (!physics.Raycast(probe, Vector3.down, out var roof, probe.y - minimumRoofHeight,
                1 << 3, QueryTriggerInteraction.Ignore) || roof.normal.y < .95f) return;

            float radius = StarMatchState.DysonRadius;
            Vector3 candidate = roof.point + Vector3.up * (radius + .12f);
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
        if (!isServer || !fighter || fighter.Respawning || !round.active || round.energized ||
            round.chargeStarted>0 || !CarryingStar(fighter)) return;
        round.chargeStarted=NetworkTime;
        PublishStars();
    }

    internal void CancelStarCharge(BoundaryPlayerState fighter)
    {
        if (!isServer || !fighter || !round.active || round.energized || !CarryingStar(fighter) ||
            (fighter != cyan && fighter != orange) || round.chargeStarted <= 0) return;
        round.chargeStarted = 0;
        PublishStars();
    }

    internal bool ServerStarAction(BoundaryPlayerState who, bool throwing, Vector3 aim, bool soft)
    {
        if (!isServer || !StarObjectivesEnabled || !round.active || round.energized || resultDelivered ||
            !who || who.Respawning || (who != cyan && who != orange) || who.State == BoundaryKnockoutState.Consumed ||
            who.CurrentHealth <= 0) return false;
        int side = Side(who);
        if (!throwing)
        {
            if (tutorialOpponentReadyAt > 0) return false;
            if (round.carrier != 0 || NetworkTime < pickupUnlock[side > 0 ? 0 : 1] ||
                !StarMatchState.CanReachBall(who.transform.position, round.ball)) return false;
            bowFlight = bowBounced = false;
            round.bubble=false;
            round.chargeStarted=0;
            round.carrier = lastTouch = side;
            round.ball = HandPosition(who);
            ballVelocity = Vector3.zero;
        }
        else
        {
            if (round.carrier != side || !StarMatchState.ValidAim(aim)) return false;
            if (TutorialStep == StarLesson.ChargeThrow && who == TutorialHuman)
            {
                TutorialStep = StarLesson.Fumble;
                tutorialOpponentReadyAt = NetworkTime + .65;
            }
            round.carrier = 0;
            lastTouch = side;
            round.ball = who.transform.position + Vector3.up * .5f;
            float duration = round.chargeStarted > 0 ? (float)(NetworkTime-round.chargeStarted) :
                who.IsCpu && !soft ? StarMatchState.ChargeSeconds * .5f : 0f;
            bowFlight = true;
            bowBounced = false;
            Vector3 forward = aim.normalized;
            Vector3 motion = who.TryGetComponent<PlayerMovement>(out var movement) ? movement.WorldVelocity : Vector3.zero;
            ballVelocity = StarMatchState.BowVelocity(forward,duration,motion);
            ClearLaunchOverlap(ref round.ball, ref ballVelocity);
            const float reach = .86f;
            float offset = Vector3.Dot(forward, ballVelocity) <= 0f ? 0f : CastObjectiveSurface(round.ball,StarMatchState.BallRadius,forward,reach,out var surface)
                ? Mathf.Max(0,surface.distance-.01f) : reach;
            Vector3 muzzle = round.ball+forward*offset;
            if (!StarMatchState.CrossesDyson(round.ball-round.ship,muzzle-round.ship))
                round.ball = muzzle;
            round.chargeStarted=0;
            who.GetComponent<PlayerAbilities>()?.ShowStarThrow(aim.normalized);
            pickupUnlock[side > 0 ? 0 : 1] = NetworkTime + StarMatchState.PickupCooldown;
        }
        PublishStars();
        return true;
    }

    internal void FumbleStar(BoundaryPlayerState who, BoundaryPlayerState attacker = null, Vector3? incomingDirection = null)
    {
        if (!isServer || !CarryingStar(who)) return;
        if (TutorialStep == StarLesson.Fumble && who == TutorialOpponent && attacker == TutorialHuman)
            TutorialStep = StarLesson.Score;
        bowFlight = bowBounced = false;
        pickupUnlock[Side(who) > 0 ? 0 : 1] = NetworkTime + StarMatchState.PickupCooldown;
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
            !caster || caster.Respawning || (caster != cyan && caster != orange)) return;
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
    }

    internal void StarImpulse(BoundaryPlayerState who, Vector3 from, Vector3 direction, float length,
        float radius, float impulse, bool radial = false, bool tether = false, bool throughCover = false)
    {
        if (!isServer || !round.active || round.energized || !who || who.Respawning || (who != cyan && who != orange)) return;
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
            if (ball) { round.bubble=false; ballVelocity = Vector3.ClampMagnitude(ballVelocity + delta, 65); lastTouch = Side(who); }
            else shipVelocity = Vector3.ClampMagnitude(shipVelocity + delta * .28f, 18);
        }
    }

    [ObserversRpc(runLocally: true)]
    private void ShowOverthrowResult(NetworkID victor, string summary)
    {
        var me = BoundaryPlayerState.LocalHuman(gameObject.scene);
        if (me == null || GameManager.I == null) return;
        bool won = me.id.HasValue && me.id.Value.Equals(victor);
        BoundaryPlayerState winner = won ? me : null;
        if (!won && BoundaryPlayerState.TryGetMatchPair(gameObject.scene, out var first, out var second))
        {
            if (first.id == victor) winner = first;
            else if (second.id == victor) winner = second;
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
        if (!isServer || !round.active) return false;
        var flagship = CityFractureWorld.InScene(gameObject.scene)?.Flagship;
        if (!flagship) return false;
        var rival = fighter == cyan ? orange : cyan;
        int firstSlot = Side(fighter) > 0 ? 0 : FlagshipRespawnSlotCount / 2;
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
            if ((rival && !rival.Respawning && (rival.transform.position - center).sqrMagnitude <= 2.25f) ||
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
    internal Vector3 PredictDysonPosition(float seconds) => default;
    internal bool CastObjectiveSurface(Vector3 position, float radius, Vector3 direction, float distance,
        out RaycastHit hit) => gameObject.scene.GetPhysicsScene().SphereCast(position, radius, direction,
            out hit, distance, 1 << 3, QueryTriggerInteraction.Ignore);
    internal bool ServerStarAction(BoundaryPlayerState who, bool throwing, Vector3 aim, bool soft) => false;
    internal StarLesson TutorialStep => StarLesson.None;
    internal void TutorialGrappleAccepted(BoundaryPlayerState who) { }
    internal void FumbleStar(BoundaryPlayerState who, BoundaryPlayerState attacker = null, Vector3? incomingDirection = null) { }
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
    public bool CarryingStar(BoundaryPlayerState who) => who && Stars.carrier != 0 && Stars.carrier == Side(who);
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
        if (source == null || source == this || !isServer || lastOverthrowRespawn == Time.fixedTime ||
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
