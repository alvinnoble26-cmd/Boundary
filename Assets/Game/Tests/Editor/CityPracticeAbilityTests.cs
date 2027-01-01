#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Real local PurrNet host, owned mobile controls and a spawned CPU. The test
/// positions the fighters and the cover. Only the normal ability code can change HP,
/// grant a Domain, move a projectile, start cooldowns or fracture a panel.</summary>
public sealed class CityPracticeAbilityTests
{
    private BoundaryPlayerState player;
    private BoundaryPlayerState cpu;
    private PlayerAbilities playerKit;
    private PlayerAbilities cpuKit;
    private BoundarySkyline skyline;
    private CityFractureWorld fracture;
    private Camera eye;
    private float laneZ;
    private readonly Vector3 deck = new Vector3(0f, 350f, 0f);

    [UnitySetUp]
    public IEnumerator OpenMenu()
    {
        if (Application.isBatchMode) Assert.Ignore("CPU Practice needs a graphical Unity client.");
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        yield return new EnterPlayMode();
        ColiseumMap.PreviousMetropolisFixture = true;
        yield return Until(() =>
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Menu" &&
            GameManager.I != null && GameManager.I.State == GameManager.GameState.Menu && LoadoutManager.I != null,
            "Boot reached the menu", 55f);
    }

    [UnityTearDown]
    public IEnumerator LeaveHost()
    {
        ColiseumMap.PreviousMetropolisFixture = false;
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    private IEnumerator StartMatch(AbilityId[] human, params AbilityId[] opponent)
    {
        laneZ = 0f;
        LoadoutManager.I.Clear();
        foreach (var ability in human) LoadoutManager.I.Toggle(ability);
        CollectionAssert.AreEqual(human, LoadoutManager.I.selectedAbilities);
        GameManager.I.PlayCpuPractice();
        yield return Until(() =>
        {
            foreach (var fighter in Object.FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None))
            {
                if (!fighter.isSpawned || !fighter.isServer) continue;
                if (fighter.IsCpu)
                {
                    cpu = fighter;
                    // Only the decision maker is paused. Body simulation, abilities,
                    // observer RPCs, damage, stun and collision remain live.
                    var brain = cpu.GetComponent<BoundaryCpuController>();
                    if (brain != null) brain.enabled = false;
                }
                else if (fighter.isOwner) player = fighter;
            }
            return player != null && cpu != null && GameManager.I.State == GameManager.GameState.Playing &&
                BoundaryMatchController.Instance != null && BoundaryMatchController.Instance.Phase == BoundaryPhase.OuterRing &&
                !cpu.IsServerInvulnerable && !player.IsServerInvulnerable;
        }, "Practice spawned two vulnerable, server-simulated fighters", 35f);

        playerKit = player.GetComponent<PlayerAbilities>();
        cpuKit = cpu.GetComponent<PlayerAbilities>();
        foreach (var ability in human) Assert.IsTrue(playerKit.HasEquippedAbility(ability), ability.ToString());
        Assert.IsTrue(cpuKit.ConfigureCpuLoadout(opponent), "Valid three-slot CPU loadout");
        cpu.GetComponent<PlayerMovement>().SetCpuInput(Vector3.zero, false);
        skyline = Object.FindFirstObjectByType<BoundarySkyline>();
        Assert.IsNotNull(skyline);
        fracture = CityFractureWorld.InScene(cpu.gameObject.scene);
        Assert.IsNotNull(fracture);
        eye = player.GetComponentInChildren<Camera>(true);
        Assert.IsNotNull(eye);
        // Isolate sightline geometry above the skyline, within the real ring. Fixtures
        // participate in the city's existing physics layer and fracture registry.
        Block("Practice test deck", new Vector3(0, -0.5f, 0), new Vector3(135, 1, 65));
        yield return Arrange(20);
    }

    private BoxCollider Block(string name, Vector3 offset, Vector3 size, bool breakable = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(skyline.transform, true);
        go.transform.position = deck + offset;
        go.layer = 3;
        go.tag = "Wall";
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        if (breakable) fracture.RegisterPanel(0, box, null);
        Physics.SyncTransforms();
        return box;
    }

    private void Move(BoundaryPlayerState fighter, Vector3 feet)
    {
        var body = fighter.GetComponent<Rigidbody>();
        float pivotAboveFeet = fighter.transform.position.y - fighter.GetComponent<Collider>().bounds.min.y;
        Vector3 position = deck + feet + Vector3.forward * laneZ + Vector3.up * (pivotAboveFeet + 0.025f);
        body.position = position;
        fighter.transform.position = position;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
    }

    private IEnumerator Arrange(float separation, float height = 0f)
    {
        yield return Until(() => !BoundaryMatchController.Instance.PhaseBreakFrozen, "Soul Break resumed");
        Move(player, Vector3.up * height);
        Move(cpu, Vector3.right * separation + Vector3.up * height);
        yield return NextPhysicsStep();
        yield return null;
    }

    // This fixture enters Play Mode from an EditMode runner. Only a null yield
    // reliably advances an editor frame. A native WaitForSeconds would resume
    // immediately and could make a second cast while its cooldown is active.
    private static IEnumerator WaitForGameSeconds(float seconds)
    {
        double end = Time.timeAsDouble + seconds;
        double timeout = Time.realtimeSinceStartupAsDouble + Math.Max(10, 4 * seconds);
        while (Time.timeAsDouble < end && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
        Assert.GreaterOrEqual(Time.timeAsDouble, end, "Game clock stopped while waiting for an ability");
    }

    private static IEnumerator NextPhysicsStep()
    {
        double previous = Time.fixedTimeAsDouble;
        double deadline = Time.realtimeSinceStartupAsDouble + 5;
        while (Time.fixedTimeAsDouble <= previous && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        Assert.Greater(Time.fixedTimeAsDouble, previous, "The match must run a physics step");
    }

    private IEnumerator Until(Func<bool> predicate, string outcome, float timeout = 4f)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
        if (!predicate())
        {
            string fighters = player == null || cpu == null ? "" :
                $" Player {player.transform.position:F2}, {player.CurrentHealth} HP; " +
                $"CPU {cpu.transform.position:F2}, {cpu.CurrentHealth} HP.";
            Assert.Fail(outcome + fighters);
        }
        Debug.Log("[City practice verification] " + outcome);
    }

    // A1, A2 and A3 are the button names authored by the network Player prefab and Game canvas.
    private Button Slot(int slot) => GameObject.Find("A" + (slot + 1))?.GetComponent<Button>();

    private IEnumerator AimView(Func<Vector3> target)
    {
        var view = player.GetComponentInChildren<Cam>(true);
        Assert.IsNotNull(view);
        Assert.IsNotNull(view.swipe, "The owner camera must accept mobile look input");
        Cursor.lockState = CursorLockMode.None;
        float degreesPerPixel = Cam.DefaultLookDegreesPerPixel *
            ControlLayoutSettings.LoadCameraSensitivity() / ControlLayoutSettings.DefaultCameraSensitivity;
        double deadline = Time.realtimeSinceStartupAsDouble + 3;
        while (Time.realtimeSinceStartupAsDouble < deadline)
        {
            Vector3 desired = (target() - eye.transform.position).normalized;
            if (Vector3.Angle(eye.transform.forward, desired) < 0.4f) yield break;
            var rotation = Quaternion.LookRotation(desired).eulerAngles;
            var actual = eye.transform.eulerAngles;
            var swipe = new Vector2(Mathf.DeltaAngle(actual.y, rotation.y),
                -Mathf.DeltaAngle(actual.x, rotation.x)) / degreesPerPixel;
            view.swipe.SubmitLookDelta(swipe);
            yield return null;
        }
        Assert.Fail($"The reticle points {eye.transform.forward:F2}, target direction " +
            $"{(target() - eye.transform.position).normalized:F2}");
    }

    private IEnumerator Touch(int slot, Func<Vector3> aim, float hold = 0f, Action simultaneous = null)
    {
        var button = Slot(slot);
        Assert.IsNotNull(button, "Equipped slot " + (slot + 1));
        Assert.IsTrue(button.interactable, "HUD slot enabled " + (slot + 1));
        var gesture = button.GetComponent<AbilityReleaseButton>();
        Assert.IsNotNull(gesture, "Mobile release handler");
        var press = new PointerEventData(EventSystem.current) {
            pointerId = 532, position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position)
        };
        yield return AimView(aim);
        gesture.OnPointerDown(press);
        Assert.IsTrue(gesture.IsHolding);
        if (hold > 0f) yield return WaitForGameSeconds(hold);
        yield return AimView(aim);
        gesture.OnPointerUp(press);
        simultaneous?.Invoke();
        Assert.IsFalse(gesture.IsHolding);
    }

    private Vector3 Target => BullseyeAbility.TargetCenter(cpu.transform.position);
    private Vector3 CpuOrigin => cpu.transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);

    private void CpuCast(int slot, AbilityId ability, Vector3 target)
    {
        Assert.IsTrue(cpuKit.HasEquippedAbility(ability) && cpuKit.CpuAbilityReady(ability), "CPU ready: " + ability);
        var direction = (target - CpuOrigin).normalized;
        float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        var movement = cpu.GetComponent<PlayerMovement>();
        movement.SetViewYaw(yaw);
        if (movement.orientation != null) movement.orientation.rotation = Quaternion.Euler(0f, yaw, 0f);
        cpuKit.CpuUseAbility(slot, direction);
    }

    [UnityTest, Timeout(150000)]
    public IEnumerator DashGrappleTeleportAndBaseChangeRealBodiesAndShieldAnIncomingKnife()
    {
        yield return StartMatch(new[] { AbilityId.Dash, AbilityId.Grapple, AbilityId.Base },
            AbilityId.Teleport, AbilityId.Bullseye, AbilityId.Slice);
        Move(cpu, Vector3.forward * 12);
        Vector3 start = player.transform.position;
        yield return Touch(0, () => start + Vector3.right * 40);
        yield return Until(() => player.transform.position.x > start.x + 2f, "Dash moved along the aimed lane");

        var wall = Block("Grapple and teleport destination", new Vector3(23, 6, 0), new Vector3(2, 12, 15));
        yield return WaitForGameSeconds(0.6f);
        yield return Arrange(-15);
        start = player.transform.position;
        Vector3 hook = wall.bounds.center;
        yield return Touch(1, () => hook);
        yield return Until(() => player.transform.position.x > start.x + 4f, "Static grapple pulled the authoritative fighter");
        yield return WaitForGameSeconds(0.9f);

        Move(player, Vector3.forward * 13);
        Move(cpu, Vector3.zero);
        yield return NextPhysicsStep();
        CpuCast(0, AbilityId.Teleport, wall.bounds.center);
        Assert.IsTrue(cpuKit.CityTeleportWinding, "Server locked the teleport windup");
        yield return Until(() => !cpuKit.CityTeleportWinding && cpu.transform.position.x > 10, "CPU teleported");
        Assert.Greater(cpu.transform.position.x, wall.bounds.max.x, "Wormhole should pass through the wall");

        yield return Arrange(-7);
        Move(player, Vector3.up * 7);
        yield return null;
        Vector3 beforeLaunch = player.transform.position;
        yield return Touch(2, () => player.transform.position + Vector3.right * 20);
        yield return Until(() => player.transform.position.y > beforeLaunch.y + 0.4f && player.transform.position.x > beforeLaunch.x + 0.1f,
            "Base launched the fighter upward and forward");
        var screen = Object.FindFirstObjectByType<CityBaseScreen>();
        Assert.IsNotNull(screen);
        float health = player.CurrentHealth;
        Vector3 knifeTarget = BullseyeAbility.TargetCenter(player.transform.position);
        Assert.IsTrue(CityCombatKit.BaseIntercepts(screen.transform.position, CpuOrigin, knifeTarget));
        CpuCast(1, AbilityId.Bullseye, knifeTarget);
        yield return WaitForGameSeconds(0.25f);
        Assert.AreEqual(health, player.CurrentHealth, "The physical Base intercepted the knife from below");
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator AimedShotsTapAndHeldSliceEarnDomainsAndResolveTheFirstClashHit()
    {
        var selected = new[] { AbilityId.Bullseye, AbilityId.Slice, AbilityId.Void };
        yield return StartMatch(selected, selected);
        Assert.IsFalse(Slot(2).interactable, "Void needs damage to charge");
        Assert.IsFalse(cpuKit.CpuAbilityReady(AbilityId.Void));

        var wall = Block("Opaque indestructible cover", new Vector3(8, 3, 0), new Vector3(1, 6, 9));
        float before = cpu.CurrentHealth;
        yield return Touch(0, () => Target);
        yield return WaitForGameSeconds(0.3f);
        Assert.AreEqual(before, cpu.CurrentHealth, "Opaque cover stopped Bullseye");
        yield return Touch(1, () => Target, CityCombatKit.WaveHold + 0.12f);
        yield return WaitForGameSeconds(0.9f);
        Assert.AreEqual(before, cpu.CurrentHealth, "The held wave stopped at intact cover");
        wall.enabled = false;
        var facade = Block("Breakable exterior facade", new Vector3(8, 3, 0), new Vector3(1, 6, 9), true);
        for (int attempt = 0; attempt < 2 && facade.enabled; attempt++)
        {
            yield return WaitForGameSeconds(BullseyeAbility.CooldownSeconds + 0.1f);
            yield return Touch(0, () => Target);
            yield return WaitForGameSeconds(0.25f);
        }
        Assert.IsFalse(facade.enabled, "At most two real knife impacts opened the exterior wall");
        Assert.AreEqual(before, cpu.CurrentHealth, "The wall took the breach shot");
        var debris = skyline.transform.Find("Stasis debris pool");
        Assert.IsNotNull(debris);
        yield return Until(() => debris.Cast<Transform>().Any(chunk => chunk.gameObject.activeInHierarchy &&
            chunk.position.x < facade.transform.position.x && chunk.position.y < eye.transform.position.y &&
            chunk.GetComponent<Collider>().enabled), "A physical foothold settled on the near side of the breach");
        yield return WaitForGameSeconds(BullseyeAbility.CooldownSeconds + 0.1f);
        yield return Touch(0, () => Target);
        yield return Until(() => cpu.CurrentHealth < before, "Bullseye damaged the CPU through the open breach");
        Assert.That(before - cpu.CurrentHealth, Is.InRange(BullseyeAbility.RingDamage, BullseyeAbility.CenterDamage));

        // Exchange melee and Domain attacks clear of the live foothold.
        laneZ = 12f;
        yield return Arrange(6);
        float meleeHealth = player.CurrentHealth;
        before = cpu.CurrentHealth;
        // Both inputs land inside the actual server clash window, then expire without damage.
        yield return Touch(1, () => Target, simultaneous: () =>
            CpuCast(1, AbilityId.Slice, player.transform.position));
        yield return WaitForGameSeconds(CityCombatKit.ClashWindow + 0.18f);
        Assert.AreEqual(meleeHealth, player.CurrentHealth, "CPU and player Slice attacks clashed");
        Assert.AreEqual(before, cpu.CurrentHealth, "The clash cancelled both pending damage events");
        yield return WaitForGameSeconds(1.05f);
        yield return Arrange(6);
        yield return Touch(1, () => Target);
        yield return Until(() => cpu.CurrentHealth < before, "Tap Slice connected at melee range");
        Assert.AreEqual(SliceAbility.Damage, before - cpu.CurrentHealth);

        yield return WaitForGameSeconds(1.15f);
        yield return Arrange(20);
        before = cpu.CurrentHealth;
        yield return Touch(1, () => Target, CityCombatKit.WaveHold + 0.15f);
        yield return Until(() => cpu.CurrentHealth < before, "Held Slice crossed a gap outside melee reach");
        Assert.That(before - cpu.CurrentHealth, Is.GreaterThan(SliceAbility.Damage));

        // Charge both Domains by exchanging real wounds. The server may award
        // a ring or a centre hit, so readiness is sampled after each landed shot.
        for (int shot = 0; shot < 4 && (!Slot(2).interactable || !cpuKit.CpuAbilityReady(AbilityId.Void)); shot++)
        {
            yield return Arrange(16);
            yield return Until(() => cpuKit.CpuAbilityReady(AbilityId.Bullseye), "CPU knife recharged");
            float hp = player.CurrentHealth;
            CpuCast(0, AbilityId.Bullseye, BullseyeAbility.TargetCenter(player.transform.position));
            yield return Until(() => player.CurrentHealth < hp, "CPU earned charge by landing a knife");
        }
        yield return Until(() => Slot(2).interactable && cpuKit.CpuAbilityReady(AbilityId.Void), "Both combat gauges reached full");
        yield return Arrange(6);
        yield return Touch(2, () => Target);
        CpuCast(2, AbilityId.Void, player.transform.position);
        yield return Until(() => playerKit.CityDomainActive && cpuKit.CityDomainActive, "Both synchronized Domains opened");
        // Observer effects arrive after the authority acknowledges both casts.
        yield return Until(() => cpu.GetComponentsInChildren<PlayerOutlineCloneMarker>().Any(clone =>
        {
            var renderer = clone.GetComponent<Renderer>();
            var material = renderer.sharedMaterial;
            return renderer.enabled && material && material.GetFloat("_ZTest") == 8f &&
                material.GetFloat("_OutlineWidth") >= PlayerOutlinePresentation.VoidPulseMinimumWidth;
        }), "Caster can see the CPU's bright Domain outline");
        before = cpu.CurrentHealth;
        yield return Touch(1, () => Target);
        yield return Until(() => !cpuKit.CityDomainActive && playerKit.CityDomainActive, "First confirmed hit shattered the victim's Domain");
        Assert.Less(cpu.CurrentHealth, before, "Void did not provide damage immunity");
        Assert.IsTrue(cpu.GetComponent<PlayerMovement>().IsStunned, "The losing fighter was stunned");
    }

    [UnityTest, Timeout(150000)]
    public IEnumerator ChargeDetonatesSpiderLiftsAndSpikesAndHollowCarvesCover()
    {
        yield return StartMatch(new[] { AbilityId.Charge, AbilityId.Bullseye, AbilityId.Base },
            AbilityId.Spider, AbilityId.Hollow, AbilityId.Dash);
        float hp = cpu.CurrentHealth;
        yield return Touch(0, () => Target);
        yield return Until(() => cpu.CurrentHealth < hp, "Charge's first detonation damaged its target", 6);
        float firstHit = cpu.CurrentHealth;
        yield return Until(() => cpu.CurrentHealth < firstHit, "Charge's second detonation damaged its target", 5);
        for (int strike = 1; strike <= SpiderAbility.StrikeCount; strike++)
        {
            yield return Arrange(-5, strike == SpiderAbility.StrikeCount ? 5f : 0f);
            float before = player.CurrentHealth;
            float height = player.transform.position.y;
            float casterHeight = cpu.transform.position.y;
            // Each claw starts on a different shoulder. Aim the active claw at the
            // capsule center rather than projecting from the Hollow camera height.
            var movement = cpu.GetComponent<PlayerMovement>();
            movement.SetViewYaw(90f);
            cpu.transform.rotation = Quaternion.Euler(0,90,0);
            Physics.SyncTransforms();
            var spider = cpu.GetComponentInChildren<SpiderAbility>(true);
            var origin = spider.GetStrikeOrigin(strike - 1);
            Assert.IsTrue(cpuKit.HasEquippedAbility(AbilityId.Spider) && cpuKit.CpuAbilityReady(AbilityId.Spider));
            cpuKit.CpuUseAbility(0, (player.GetComponent<Rigidbody>().worldCenterOfMass - origin).normalized);
            yield return Until(() => player.CurrentHealth < before, "Spider hit " + strike + " damaged the opponent");
            Assert.AreEqual(SpiderAbility.DamageForStrike(strike), before - player.CurrentHealth);
            if (strike < SpiderAbility.StrikeCount)
            {
                yield return Until(() => player.transform.position.y > height + 0.2f &&
                    cpu.transform.position.y > casterHeight + 0.2f, "The claw lifted both fighters");
            }
            else yield return Until(() => player.GetComponent<Rigidbody>().linearVelocity.y < -14f ||
                player.transform.position.y < height - 0.8f, "The third claw drove the victim down");
            yield return WaitForGameSeconds(SpiderAbility.StunSeconds + 0.15f);
        }

        yield return Arrange(-20);
        var glass = Block("Pressurized glass on Hollow lane", new Vector3(-9, 3, 0), new Vector3(1, 6, 7), true);
        float health = player.CurrentHealth;
        CpuCast(1, AbilityId.Hollow, BullseyeAbility.TargetCenter(player.transform.position));
        yield return Until(() => !glass.enabled && player.CurrentHealth < health,
            "Hollow removed a registered glass collider and hit its sheltered opponent", 6f);
    }

    [UnityTest, Timeout(150000)]
    public IEnumerator BlackHoleDamagesOnContactAndTelekinesisCapturesAndLaunchesRealFacadeChunks()
    {
        yield return StartMatch(new[] { AbilityId.AttractThrow, AbilityId.RepelThrow, AbilityId.BlackThrow },
            AbilityId.Bullseye, AbilityId.Dash, AbilityId.Teleport);
        yield return Arrange(8);
        float health = cpu.CurrentHealth;
        // Aim the real crosshair into the CPU capsule and require contact damage.
        var targetBody = cpu.GetComponent<Collider>();
        yield return Touch(2, () => targetBody.bounds.center);
        yield return Until(() => cpu.CurrentHealth < health, "A real thrown black hole damaged the CPU", 5f);
        yield return WaitForGameSeconds(5.1f);
        yield return Arrange(16);
        var panels = new BoxCollider[5];
        for (int i = 0; i < panels.Length; i++)
            panels[i] = Block("Telekinesis facade " + i, new Vector3(10f, 1.7f, (i-2)*1.1f),
                new Vector3(0.7f, 2f, 0.8f), true);
        yield return Touch(0, () => Target);
        yield return Until(() => CityFractureWorld.ShieldBlocks(player, cpu.transform.position) &&
            panels.Any(panel => !panel.enabled), "Attract captured actual facade panels into an orbiting shield");
        health = player.CurrentHealth;
        CpuCast(0, AbilityId.Bullseye, BullseyeAbility.TargetCenter(player.transform.position));
        yield return WaitForGameSeconds(0.18f);
        Assert.AreEqual(health, player.CurrentHealth, "The debris shield absorbed the incoming knife");
        // Read the positions of the real orbiting chunks and put the opponent in
        // one sweep lane; never submit a collision or alter the projectile.
        var pool = skyline.transform.Find("Stasis debris pool");
        Assert.IsNotNull(pool);
        Transform orbit = null;
        foreach (Transform part in pool)
            if (part.gameObject.activeInHierarchy && Vector3.Distance(part.position, player.transform.position) < 6)
            { orbit = part; break; }
        Assert.IsNotNull(orbit, "Attract made a live chunk");
        Vector3 shot = Vector3.right;
        Vector3 victimFeet = orbit.position + shot * 10f - deck;
        victimFeet.y = Mathf.Max(0f, victimFeet.y - PlayerMovement.StandingCenterHeight);
        Move(cpu, victimFeet);
        float victimHealth = cpu.CurrentHealth;
        yield return Touch(1, () => eye.transform.position + shot * 25f);
        yield return Until(() => !CityFractureWorld.ShieldBlocks(player, cpu.transform.position),
            "Repel released the orbiting chunks");
        yield return Until(() => cpu.CurrentHealth < victimHealth, "A real Repel-launched fragment struck the CPU", 4f);
    }
    [UnityTest, Timeout(120000)]
    public IEnumerator AJumpArrestsOneFastFallPerStockAndCanReachARealLedge()
    {
        yield return StartMatch(new[] { AbilityId.Bullseye, AbilityId.Slice, AbilityId.Base },
            AbilityId.Dash, AbilityId.Grapple, AbilityId.Teleport);
        var movement = cpu.GetComponent<PlayerMovement>();
        var body = cpu.GetComponent<Rigidbody>();
        var ledge = Block("Air brake destination", new Vector3(20f, 5.5f, 10f), new Vector3(30, 1, 5));
        Assert.IsTrue(movement.CityAirBrakeReady);
        Assert.IsFalse(movement.CanCityAirBrake, "Grounded jumps retain the unused brake");
        Move(cpu, new Vector3(0, 7f, 10f));
        body.linearVelocity = Vector3.down * (PlayerMovement.CityAirBrakeFallSpeed + 1f) + Vector3.right * 8f;
        yield return Until(() => movement.CanCityAirBrake, "The fast airborne fighter can spend a brake");

        movement.SetCpuInput(Vector3.right, true);
        yield return Until(() => !movement.CityAirBrakeReady && body.linearVelocity.y > 5f,
            "The normal jump edge caught the fall and spent this Soul Bar's brake");
        Assert.Greater(body.linearVelocity.x, 5f, "The catch kept forward momentum");
        movement.SetCpuInput(Vector3.right, false);
        yield return Until(() => movement.IsGrounded && Physics.Raycast(body.position, Vector3.down,
            out var hit, PlayerMovement.StandingCenterHeight + 0.5f, 1 << 3) && hit.collider == ledge,
            "The fighter steered onto a real ledge separated by an air gap");
        // Let the solver settle the capsule before requesting a new ground jump.
        yield return Until(() => movement.IsGrounded && Mathf.Abs(body.linearVelocity.y) < .5f, "Stable ledge contact");
        movement.SetCpuInput(Vector3.zero, true);
        yield return Until(() => body.linearVelocity.y > 4f, "Ground jumping still works after the brake was spent");
        Assert.IsFalse(movement.CityAirBrakeReady, "Landing never refills a spent brake");

        Move(cpu, new Vector3(-5f, 8f, 10f));
        body.linearVelocity = Vector3.down * 12f;
        yield return NextPhysicsStep();
        movement.SetCpuInput(Vector3.zero, true);
        yield return NextPhysicsStep();
        Assert.Less(body.linearVelocity.y, 0f, "The second press in the same stock could not catch the fighter");

        int previousBars = cpu.SoulBars;
        for (int shot = 0; cpu.SoulBars == previousBars && shot < 7; shot++)
        {
            yield return Arrange(16f);
            yield return Touch(0, () => Target);
            yield return WaitForGameSeconds(BullseyeAbility.CooldownSeconds + 0.15f);
        }
        Assert.AreEqual(previousBars - 1, cpu.SoulBars, "Real Bullseye hits broke the stock");
        yield return Until(() => movement.CityAirBrakeReady, "The next Soul Bar restored one brake");
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator PlaygroundVoidFallShowsUnrankedLossAndRematchRestartsPlayground()
    {
        // Unlike fracture fixtures, a fall and a rematch must exercise the default map.
        ColiseumMap.PreviousMetropolisFixture = false;
        foreach (string buttonName in new[] { "PlayButton", "ServerSelectorButton", "PracticeButton", "Playground" })
        {
            var button = GameObject.Find(buttonName)?.GetComponent<Button>();
            Assert.IsNotNull(button, $"The menu must show {buttonName} before it can be pressed");
            yield return Until(() => button.isActiveAndEnabled && button.IsInteractable(),
                $"{buttonName} accepts input after its menu opens");
            button.onClick.Invoke();
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            player = null;
            BoundaryPlayerState dummy = null;
            yield return Until(() =>
            {
                if (!GameManager.I.IsPlayground || GameManager.I.State != GameManager.GameState.Playing)
                    return false;

                foreach (var fighter in Object.FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None))
                {
                    if (!fighter.isSpawned || !fighter.isServer) continue;
                    if (fighter.GetComponent<PlayerMovement>().IsPracticeDummy && !fighter.hasOwner) dummy = fighter;
                    else if (fighter.isOwner && !fighter.IsCpu) player = fighter;
                }
                return player != null && dummy != null;
            }, "Playground spawned a local human and its unowned dummy", 40f);
            Assert.AreEqual(ColiseumMap.Selected, BoundarySkyline.IsColiseum, "Both Playground rounds use the selected city");
            Assert.AreEqual(GameManager.MatchResult.None, GameManager.I.lastMatchResult);
            Assert.AreEqual(player.MaximumHealth, player.CurrentHealth);
            Assert.AreEqual(SoulStockRules.StockCount, player.SoulBars);

            var match = BoundaryMatchController.Instance;
            yield return Until(() => match.Phase == BoundaryPhase.OuterRing, "Playground initialized its arena");
            var duration = typeof(BoundaryMatchController).GetField("outerRingDuration",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            duration.SetValue(match, .05f);
            yield return Until(() => match.PhaseElapsed > .5f, "The normal phase timer would have elapsed");
            Assert.AreEqual(BoundaryPhase.OuterRing, match.Phase);
            Assert.AreEqual(BoundaryTransition.None, match.Transition);
            Assert.AreEqual(0, match.CityAct);
            Assert.AreEqual(match.OuterRadius, match.RingRadius);
            var hud = Object.FindFirstObjectByType<BoundaryHUD>();
            var phaseText = (Text)typeof(BoundaryHUD).GetField("phaseText",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(hud);
            Assert.AreEqual(ColiseumMap.Selected, phaseText.gameObject.activeInHierarchy);

            if (ColiseumMap.Selected)
            {
                yield return Until(() => match.Stars.active && match.Stars.bubble, "Playground spawned the star and Dyson objective");
                Assert.IsNotNull(GameObject.Find("Grab or throw Star Ball"));
                Assert.AreEqual(0, match.Stars.cyanScore + match.Stars.orangeScore);
                if (attempt == 0)
                {
                    var action = typeof(BoundaryMatchController).GetMethod("ServerStarAction",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var shotBody = player.GetComponent<PlayerMovement>().rb;
                    void PlacePlayer(Vector3 position)
                    {
                        shotBody.position = player.transform.position = position;
                        shotBody.linearVelocity = Vector3.zero;
                        Physics.SyncTransforms();
                    }
                    for (int goal = 1; goal <= 3; goal++)
                    {
                        PlacePlayer(match.Stars.ball);
                        Assert.IsTrue((bool)action.Invoke(match, new object[] { player, false, Vector3.forward, false }));
                        PlacePlayer(match.Stars.ship + Vector3.up * 5 + Vector3.right * 3);
                        Assert.IsTrue((bool)action.Invoke(match, new object[] { player, true, Vector3.down, false }));
                        yield return Until(() => match.Stars.energized, "Playground shot entered the Dyson sphere");
                        Assert.AreEqual(goal, match.Stars.cyanScore + match.Stars.orangeScore);
                        Assert.AreEqual(0, match.ClashOutcome);
                        yield return Until(() => match.Stars.bubble, "Next Playground star became available");
                        Assert.AreEqual(GameManager.GameState.Playing, GameManager.I.State);
                    }
                }
                foreach (string control in new[] { "A1", "A2", "A3" })
                {
                    var button = GameObject.Find(control).GetComponent<Button>();
                    Assert.IsFalse(button.targetGraphic.enabled, control + " name plate is hidden.");
                    Assert.IsTrue(button.GetComponentInChildren<ColiseumTouchArc>().raycastTarget,
                        control + " retains its touch sector.");
                }
            }

            // Place the dummy below the plane. Only its normal recovery can move it back.
            var dummyBody = dummy.GetComponent<Rigidbody>();
            var below = new Vector3(0f, BoundarySkyline.HorizonY - 1f, 0f);
            dummyBody.position = dummy.transform.position = below;
            Physics.SyncTransforms();
            yield return Until(() => dummyBody.position.y > BoundarySkyline.HorizonY,
                "The fallen dummy returned to the arena without ending Playground");
            Assert.AreEqual(dummy.MaximumHealth, dummy.CurrentHealth);
            Assert.AreEqual(GameManager.GameState.Playing, GameManager.I.State);

            // Start the human above the plane. Gravity and the ordinary health/knockout
            // path must produce a result, with all three Soul Bars intact before the fall.
            var body = player.GetComponent<Rigidbody>();
            body.position = player.transform.position = below + Vector3.up * 2f;
            body.linearVelocity = Vector3.down * 10f;
            Physics.SyncTransforms();
            yield return Until(() => GameManager.I.lastMatchResult == GameManager.MatchResult.Loss,
                "The full-health Playground human died on crossing the void plane", 6f);
            Assert.AreEqual(0f, player.CurrentHealth);
            Assert.AreEqual(BoundaryKnockoutState.Consumed, player.State);
            Assert.IsFalse(GameManager.I.LastMatchWasCpu);
            const string reason = "You fell into the void.";
            Assert.AreEqual(reason, GameManager.I.lastEndReason);
            yield return Until(() => GameManager.I.State == GameManager.GameState.Menu &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Menu" &&
                GameObject.Find("Lost/ResultCard/ResultReason") != null, "The Playground loss card opened", 30f);
            var cause = GameObject.Find("Lost/ResultCard/ResultReason").GetComponent<TMPro.TMP_Text>();
            Assert.AreEqual(reason, cause.text);
            string resultButtonName = attempt == 0 ? "Lost/PlayAgainButton (1)" : "Lost/BackButton (3)";
            var resultButton = GameObject.Find(resultButtonName)?.GetComponent<Button>();
            Assert.IsNotNull(resultButton);
            yield return Until(() => resultButton.isActiveAndEnabled && resultButton.IsInteractable(),
                $"{resultButtonName} accepts input after the loss card opens");
            resultButton.onClick.Invoke();
            if (attempt == 1)
            {
                yield return Until(() => Object.FindFirstObjectByType<PracticeModePanel>() != null,
                    "Back on the second loss returned to Practice");
                Assert.IsNotNull(GameObject.Find("Practice Mode/Playground"));
                Assert.IsNotNull(GameObject.Find("Practice Mode/CPU"));
                Assert.AreEqual(GameManager.MatchResult.None, GameManager.I.lastMatchResult);
            }
        }
    }

    [UnityTest, Timeout(90000)]
    public IEnumerator CpuFallBelowTheHorizonReachesTheAuthoredWinCard()
    {
        yield return StartMatch(new[] { AbilityId.Dash, AbilityId.Slice, AbilityId.Base },
            AbilityId.Teleport, AbilityId.Bullseye, AbilityId.Spider);
        // Cross the real kill plane. The server owns death classification and the
        // normal return-to-menu flow owns the awarded result and displayed reason.
        Move(cpu, Vector3.up * (BoundarySkyline.HorizonY - deck.y - 5f));
        yield return Until(() => GameManager.I.lastMatchResult == GameManager.MatchResult.Win,
            "The CPU's fall awarded the owner a win");
        const string reason = "The CPU fell into the black hole.";
        Assert.AreEqual(reason, GameManager.I.lastEndReason);
        yield return Until(() => GameManager.I.State == GameManager.GameState.Menu &&
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Menu",
            "Practice returned to the Menu scene", 30f);
        yield return null; // Let the authored controller select the panel in Start.
        var menu = Object.FindFirstObjectByType<MenuUIController>();
        Assert.IsNotNull(menu);
        var reference = new UnityEditor.SerializedObject(menu).FindProperty("winPanel");
        var panel = (GameObject)reference.objectReferenceValue;
        Assert.IsNotNull(panel);
        Assert.IsTrue(panel.activeInHierarchy, "The win panel must be visible after the menu loads.");
        var cause = panel.transform.Find("ResultCard/ResultReason");
        Assert.IsNotNull(cause);
        Assert.IsTrue(cause.gameObject.activeInHierarchy);
        Assert.AreEqual(reason, cause.GetComponent<TMPro.TMP_Text>().text);
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator GalleryHitAndHollowMuzzlePreserveTheFirstPersonSightline()
    {
        yield return StartMatch(new[] { AbilityId.Hollow, AbilityId.Bullseye, AbilityId.Dash },
            AbilityId.Hollow, AbilityId.Bullseye, AbilityId.Dash);
        yield return Arrange(18);
        var configuredHit = new UnityEditor.SerializedObject(playerKit)
            .FindProperty("bullseyeHitEffectPrefab").objectReferenceValue;
        Assert.IsNotNull(configuredHit);
        string hitCloneName = configuredHit.name + "(Clone)";
        float before = player.CurrentHealth;
        CpuCast(1, AbilityId.Bullseye, BullseyeAbility.TargetCenter(player.transform.position));
        yield return Until(() => player.CurrentHealth < before, "The CPU knife hit the local fighter");
        yield return WaitForGameSeconds(0.12f);
        Assert.IsNull(GameObject.Find(hitCloneName), "The near-camera impact must leave its white flare out");
        yield return Arrange(18);
        yield return Touch(1, () => Target);
        yield return Until(() => GameObject.Find(hitCloneName) != null, "The opposing body still shows the authored hit");

        yield return Arrange(18);
        yield return Touch(0, () => eye.transform.position + (Vector3.forward + Vector3.up * 0.2f) * 40f);
        const string ribbonPath = "Hollow Presentation/Purple Blast Aura";
        yield return Until(() => GameObject.Find(ribbonPath) != null, "Owner Hollow reached the firing frame");
        var ribbon = GameObject.Find(ribbonPath).GetComponent<LineRenderer>();
        Transform fx = ribbon.transform.parent;
        Assert.IsNull(fx.Find("Hollow Shockwave 0"));
        Assert.IsNull(fx.Find("Hollow Crisp Burst"));
        Assert.AreEqual(12f,ribbon.startWidth,.01f);
        Assert.AreEqual(ribbon.startWidth,ribbon.endWidth,.01f);
        Assert.Less(ribbon.startColor.a,ribbon.endColor.a);
        Assert.IsNotNull(fx.Find("Hollow Portal Gate 0"), "The far gate remains visible to the caster");
        yield return Until(() => fx == null, "The owner's Hollow presentation ended", 6f);
        yield return Arrange(18);
        CpuCast(0, AbilityId.Hollow, CpuOrigin + Vector3.forward * 30f);
        yield return Until(() => GameObject.Find(ribbonPath) != null, "Observer Hollow reached the firing frame");
        ribbon = GameObject.Find(ribbonPath).GetComponent<LineRenderer>();
        Assert.AreEqual(12f,ribbon.startWidth,.01f);
        Assert.AreEqual(ribbon.startWidth,ribbon.endWidth,.01f);
        Assert.IsNotNull(ribbon.transform.parent.Find("Hollow Shockwave 0"));
    }

}
#endif
