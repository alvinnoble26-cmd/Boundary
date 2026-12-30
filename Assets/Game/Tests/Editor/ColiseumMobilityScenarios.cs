#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;

public static partial class ColiseumPlayScenarios
{
    private static readonly WaitForFixedUpdate PhysicsTick = new WaitForFixedUpdate();

    private static Vector3 OrbitalFeet => ColiseumHoverBus.Active.PhysicsLocalPoint(0, rider.TransitPhysicsFeet);

    public static IEnumerator HoverBusAudio()
    {
        yield return StartHost();
        var bus = ColiseumHoverBus.Active;
        yield return Until(() => bus.ElapsedSeconds > .1, "Missing transit clock", 10);
        float saved = AudioListener.volume;
        try
        {
            AudioListener.volume = .5f;
            var car = bus.Car(0);
            double leg = ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds;
            double stop = (Math.Floor(bus.ElapsedSeconds / leg) + 1) * leg;
            yield return Until(() => bus.ElapsedSeconds >= stop, "No boarding stop", 9);
            Place(rider, car.TransformPoint(Vector3.back * 1.6f));
            yield return new WaitForSeconds(.5f);
            AudioSource Motor(Transform cabin, string clip) =>
                Array.Find(cabin.GetComponentsInChildren<AudioSource>(), s => s.clip && s.clip.name == clip);
            var motor = Motor(car, "CoachLoop");
            Assert.IsTrue(motor && motor.isPlaying && motor.loop && !motor.ignoreListenerVolume);
            Assert.AreEqual(1f, motor.spatialBlend);
            float idle = motor.pitch, quiet = motor.volume;
            bool CuePlaying(string clip) => Array.Exists(SfxManager.I.GetComponentsInChildren<AudioSource>(),
                s => s.isPlaying && s.clip && s.clip.name == clip && !s.ignoreListenerVolume);
            yield return Until(() => CuePlaying("Depart"), "Missing magnetic launch", 4);
            yield return Until(() => motor.pitch > idle + .18f, "Motor did not spin up", 3);
            Assert.Greater(motor.volume, quiet * 2);
            yield return Until(() => CuePlaying("Dock"), "Missing braking sweep", 5);
            yield return new WaitForSeconds(.6f);
            Assert.AreEqual(idle, motor.pitch, .015f);
            var express = bus.Car(ColiseumHoverBus.ExpressCar);
            Place(rider, express.position + Vector3.up * ColiseumHoverBus.RoofHeight);
            yield return new WaitForEndOfFrame();
            var fast = Motor(express, "ExpressLoop");
            Assert.IsTrue(fast && fast.isPlaying && fast.loop && !fast.ignoreListenerVolume);
            AudioListener.volume = 0;
            yield return null;
            yield return new WaitForEndOfFrame();
            Assert.IsFalse(fast.isPlaying || motor.isPlaying);
        }
        finally { AudioListener.volume = saved; }
    }

    public static IEnumerator SphereInductionAudio()
    {
        yield return StartHost();
        var bus = ColiseumHoverBus.Active;
        var columns = bus.transform.Find("Sphere induction platform/Energy columns");
        Assert.NotNull(columns);
        float saved = AudioListener.volume;
        try
        {
            AudioListener.volume = .5f;
            Place(rider, ColiseumHoverBus.ExpressDock(true));
            yield return Until(() => !columns.gameObject.activeSelf, "Previous launch did not clear", 4);
            yield return Until(() => columns.gameObject.activeSelf, "No charge at the sphere", 19);
            yield return new WaitForSeconds(.35f);
            var voice = Array.Find(bus.GetComponentsInChildren<AudioSource>(),
                s => s.isPlaying && s.clip && s.clip.name == "InductionCharge");
            Assert.NotNull(voice);
            Assert.IsFalse(voice.loop || voice.ignoreListenerVolume);
            Assert.AreEqual(1f, voice.spatialBlend);
            Assert.That(voice.clip.length, Is.EqualTo(1.65f).Within(.02f));
            Assert.Less(Vector3.Distance(voice.transform.position, ColiseumHoverBus.ExpressTerminal(true)), .2f);
            AudioListener.volume = 0;
            yield return new WaitForSeconds(.2f);
            Assert.IsFalse(voice.isPlaying);
            AudioListener.volume = .5f;
            yield return new WaitForSeconds(.15f);
            Assert.IsTrue(voice.isPlaying && voice.time > .45f, "Charge restarted after unmuting");
            yield return Until(() => voice.isPlaying && voice.clip.name == "InductionLift", "Missing launch", 2);
            Assert.That(voice.clip.length, Is.EqualTo(.52f).Within(.02f));
            Assert.IsTrue(columns.gameObject.activeSelf);
            Assert.IsFalse(Array.Exists(SfxManager.I.GetComponentsInChildren<AudioSource>(),
                s => s.isPlaying && s.clip && s.clip.name == "Depart"), "Doubled departure");
            yield return new WaitForSeconds(.2f);
            Assert.Greater(voice.transform.position.y, ColiseumHoverBus.ExpressTerminal(true).y + 2f);
            yield return new WaitForSeconds(.5f);
            Assert.IsFalse(voice.isPlaying || columns.gameObject.activeSelf);
        }
        finally { AudioListener.volume = saved; }
    }

    public static IEnumerator VoidRecoveryClimb()
    {
        yield return StartHost();
        for (int pad = 0; pad < 4; pad++)
        foreach (int side in new[] { 1, -1 })
        {
            float angle = 45f + pad * 90f;
            Place(rider, P(angle, 14f, -19f));
            yield return Until(() => rider.IsStableGrounded, "Missed the inner catch", 3);
            float exit = angle + side * 11.25f;
            yield return JumpTo(P(angle, 23f, -16.5f));
            yield return JumpTo(P(angle + side * 16f, 32f, -14.5f));
            yield return JumpTo(P(angle + side * 14f, 42f, -12.5f));
            if (pad != 0) continue;
            if (side > 0)
            {
                yield return JumpTo(P(exit, 48f, -11.75f));
                yield return JumpTo(P(exit, 55f, -11f));
            }
            else
            {
                yield return JumpTo(P(exit, 50f, -11f));
                yield return WalkTo(() => P(exit, 55f, -11f), 1.4f, 4f, "Walk onto the ring");
                Assert.IsTrue(rider.IsStableGrounded);
            }
        }

        IEnumerator JumpTo(Vector3 target)
        {
            rider.SetCpuInput(Vector3.ProjectOnPlane(target - Feet, Vector3.up).normalized, true);
            yield return PhysicsTick;
            yield return WalkTo(() => target, 1.4f, 4f, "Jump toward the pad ring");
            yield return Until(() => rider.IsStableGrounded && Mathf.Abs(Feet.y - target.y) < .3f,
                $"Missed recovery surface at {target}", 3);
            Assert.Less(Vector3.Distance(Feet, target), 4f);
        }
    }

    public static IEnumerator Bus()
    {
        yield return StartHost();
        var bus = ColiseumHoverBus.Active;
        Assert.IsNotNull(bus);
        yield return Until(() => bus.ElapsedSeconds > 0.1, "Practice did not publish a transit epoch", 10);
        double leg = ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds;
        int next = (int)Math.Floor(bus.ElapsedSeconds / leg) + 1;
        int stop = next % ColiseumHoverBus.StopCount;
        Vector3 dock = ColiseumHoverBus.DockPoint(stop);
        Vector3 outward = Vector3.ProjectOnPlane(dock, Vector3.up).normalized;
        Transform car = bus.Car(0);
        Place(rider, dock);
        yield return Until(() => bus.ElapsedSeconds >= next * leg, "Bus did not reach the boarding stop", 10);
        yield return WalkTo(() => car.TransformPoint(new Vector3(0f, 0f, -1.6f)), .6f,
            ColiseumHoverBus.DwellSeconds, "Board from the open side of the orbital deck");
        yield return Until(() => rider.IsGrounded && Mathf.Abs(OrbitalFeet.y) <= .23f &&
            Mathf.Abs(OrbitalFeet.z) < 2.5f, "Boarded the deck", 1f);
        float previous = Mathf.Atan2(car.position.x, car.position.z) * Mathf.Rad2Deg;
        float travelled = 0;
        int stopsSeen = 0;
        double deadline = Time.realtimeSinceStartupAsDouble + 85;
        while (travelled < 359.8f)
        {
            yield return PhysicsTick;
            float angle = Mathf.Atan2(car.position.x, car.position.z) * Mathf.Rad2Deg;
            travelled += Mathf.DeltaAngle(previous, angle);
            previous = angle;
            Vector3 cabinFoot = OrbitalFeet;
            Assert.That(Mathf.Abs(cabinFoot.x), Is.LessThan(6.95f), $"Rider slipped lengthwise after {travelled:F1} degrees");
            Assert.That(Mathf.Abs(cabinFoot.z), Is.LessThan(2.78f), $"Rider slipped sideways after {travelled:F1} degrees");
            Assert.That(cabinFoot.y, Is.EqualTo(0).Within(0.27f), $"Deck lost rider after {travelled:F1} degrees");
            AssertEyeClear();
            int reached = (int)Math.Round(travelled / 45f);
            if (reached > stopsSeen && Mathf.Abs(travelled - reached * 45f) < 0.3f) stopsSeen = reached;
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, $"Bus stopped at {travelled:F1} degrees");
        }
        Assert.AreEqual(8, stopsSeen, "Rode past all eight berths");
        yield return WalkTo(() => dock - outward * 0.3f, 0.65f, 2, "Exit at original dock");
        Assert.That(Vector3.Dot(Feet - car.position, outward), Is.LessThan(-2.74f));
    }

    public static IEnumerator Roof()
    {
        yield return StartHost();
        var bus = ColiseumHoverBus.Active;
        Assert.IsNotNull(bus);
        yield return Until(() => bus.ElapsedSeconds > 0.1, "Practice did not publish a transit epoch", 10);
        var car = bus.Car(0);
        double leg = ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds;
        // Begin on the cabin floor. Reach the nose via the clear side lane, turn
        // onto the incline, and climb to the roof using stick alone.
        double freshStop = (Math.Floor(bus.ElapsedSeconds / leg) + 1) * leg;
        yield return Until(() => bus.ElapsedSeconds >= freshStop, "Roof boarding stop did not arrive", 10);
        Place(rider, car.TransformPoint(new Vector3(0, 0, -1.85f)));
        yield return WalkOnCoach(car, new Vector3(11.10f, 0, -1.85f));
        yield return WalkOnCoach(car, ColiseumHoverBus.RampEntrance + Vector3.right * 0.5f);
        yield return WalkOnCoach(car, ColiseumHoverBus.RampCrest + Vector3.left * 1.15f);
        yield return WalkOnCoach(car, new Vector3(0f, ColiseumHoverBus.RoofHeight, 0f));
        yield return Until(() => rider.IsStableGrounded && Mathf.Abs(rider.rb.linearVelocity.y) < .1f &&
            Mathf.Abs(OrbitalFeet.y - ColiseumHoverBus.RoofHeight) <= .25f,
            "Fighter did not settle on the coach roof", 2);
        // Cross a radial bridge on the roof. The actual first-person camera must
        // remain clear beneath its underside as the cabin passes through.
        float firstAngle = Mathf.Atan2(car.position.x, car.position.z) * Mathf.Rad2Deg;
        double roofDeadline = Time.realtimeSinceStartupAsDouble + 14;
        while (Mathf.Abs(Mathf.DeltaAngle(firstAngle, Mathf.Atan2(car.position.x, car.position.z) * Mathf.Rad2Deg)) < 41f)
        {
            yield return PhysicsTick;
            Assert.That(OrbitalFeet.y, Is.EqualTo(ColiseumHoverBus.RoofHeight).Within(0.25f));
            AssertEyeClear();
            Assert.Less(Time.realtimeSinceStartupAsDouble, roofDeadline, "Roof did not pass beneath bridge");
        }
        // Jump during the moving part of a leg, after clearing the radial span.
        yield return WalkOnCoach(car, new Vector3(0f, ColiseumHoverBus.RoofHeight, 0f));
        yield return Until(() => rider.IsStableGrounded && bus.ElapsedSeconds % leg > 5.1 &&
            bus.ElapsedSeconds % leg < 5.35, "Could not start a grounded moving-roof jump", 10);
        Vector3 takeoff = OrbitalFeet;
        bool initiallyGrounded = rider.IsGrounded;
        float peak = takeoff.y;
        rider.SetCpuInput(Vector3.zero, true);
        bool airborne = false;
        double jumpDeadline = Time.realtimeSinceStartupAsDouble + 3;
        while (true)
        {
            yield return PhysicsTick;
            Vector3 local = OrbitalFeet;
            peak = Mathf.Max(peak, local.y);
            airborne |= local.y > takeoff.y + 0.65f;
            if (airborne && rider.IsGrounded && Mathf.Abs(local.y - takeoff.y) < 0.18f)
            {
                Assert.Less(Vector3.ProjectOnPlane(local - takeoff, Vector3.up).magnitude, 1.5f,
                    "A neutral jump must return to the same portion of the moving roof");
                break;
            }
            Assert.Less(Time.realtimeSinceStartupAsDouble, jumpDeadline,
                $"Moving-roof jump missed its landing: takeoff {takeoff:F2} (grounded {initiallyGrounded}), peak {peak:F2}, current {local:F2} (grounded {rider.IsGrounded}, velocity {rider.rb.linearVelocity:F2})");
        }
        int nextStop = (int)Math.Floor(bus.ElapsedSeconds / leg) + 1;
        yield return Until(() => bus.ElapsedSeconds >= nextStop * leg, "Dock did not arrive for roof exit", 10);
        Vector3 dock = ColiseumHoverBus.DockPoint(nextStop % ColiseumHoverBus.StopCount);
        rider.SetCpuInput(Vector3.ProjectOnPlane(dock - Feet, Vector3.up).normalized, true);
        yield return WalkStair(dock, "Jump from coach roof onto station");
        Assert.IsFalse(OrbitalFeet.z > -2.74f, "Disembarked by jumping to actual solid dock");
    }

    private static IEnumerator WalkOnCoach(Transform car, Vector3 goal)
    {
        Vector3 previous = OrbitalFeet;
        double deadline = Time.realtimeSinceStartupAsDouble + 8;
        while (true)
        {
            yield return PhysicsTick;
            Vector3 local = OrbitalFeet;
            Vector3 velocity = Vector3.ProjectOnPlane((local - previous) / Time.fixedDeltaTime, Vector3.up);
            previous = local;
            Vector3 delta = Vector3.ProjectOnPlane(goal - local, Vector3.up);
            if (rider.IsGrounded && delta.magnitude < 0.55f && velocity.magnitude < 1.5f &&
                Mathf.Abs(local.y - goal.y) < 0.22f) break;
            var desired = Vector3.ClampMagnitude(delta * 2.2f, 5.5f);
            rider.SetCpuInput(car.TransformDirection(Vector3.ClampMagnitude((desired - velocity) * 0.4f, 0.9f)), false);
            AssertEyeClear();
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline,
                $"Coach ramp blocked at local feet {local:F2}, target {goal:F2}, grounded {rider.IsGrounded}");
        }
        rider.SetCpuInput(Vector3.zero, false);
    }

    public static IEnumerator Express()
    {
        yield return StartHost();
        var bus = ColiseumHoverBus.Active;
        var coach = bus.Car(ColiseumHoverBus.ExpressCar);
        double cycle = ColiseumHoverBus.ExpressCycleSeconds;
        double cycleStart = Math.Floor((bus.ElapsedSeconds + ColiseumHoverBus.ExpressStartPhase) / cycle) * cycle
            - ColiseumHoverBus.ExpressStartPhase;
        bool upper = bus.ElapsedSeconds < cycleStart + ColiseumHoverBus.ExpressUpperArrival;
        Place(rider, ColiseumHoverBus.ExpressDock(upper));
        for (int trip = 0; trip < 2; trip++)
        {
            string direction = upper ? "descend from sphere" : "climb to sphere";
            double arrival = cycleStart + (upper ? ColiseumHoverBus.ExpressUpperArrival : cycle);
            while (arrival < bus.ElapsedSeconds) arrival += cycle;
            yield return Until(() => bus.ElapsedSeconds >= arrival, "Express did not reach " + direction,
                (float)ColiseumHoverBus.ExpressCycleSeconds + 2f);
            yield return WalkStair(ColiseumHoverBus.ExpressTerminal(upper), "Board express to " + direction);
            Vector3 sole = rider.TransitPhysicsFeet;
            Assert.IsTrue(Physics.Raycast(sole + Vector3.up * 0.25f, Vector3.down, out var coachFloor, 0.5f,
                Ground, QueryTriggerInteraction.Ignore) && coachFloor.collider.attachedRigidbody == coach.GetComponent<Rigidbody>(),
                "Boarding requires a grounded stop on the express deck");
            if (!upper) yield return ReplayFastBoardingRelease(bus, coach);
            Vector3 start = coach.position;
            float covered = 0f;
            Vector3 terminal = ColiseumHoverBus.ExpressTerminal(!upper);
            double deadline = Time.realtimeSinceStartupAsDouble + cycle + 5;
            var history = new System.Collections.Generic.Queue<string>(12);
            var early = new System.Text.StringBuilder();
            var support = typeof(PlayerMovement).GetProperty("OccupiedTransitLine",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Vector3 previous = bus.PhysicsLocalPoint(ColiseumHoverBus.ExpressCar, rider.TransitPhysicsFeet);
            float peakPresentationDifference = 0;
            int tick = 0;
            while (Vector3.Distance(coach.position, terminal) > 0.05f)
            {
                yield return PhysicsTick;
                // The dynamic rider interpolates for rendering, while the coach uses
                // the server clock on fixed ticks. Compare physical contact at one
                // simulation instant, and measure presentation registration separately.
                Vector3 foot = bus.PhysicsLocalPoint(ColiseumHoverBus.ExpressCar, rider.TransitPhysicsFeet);
                Vector3 renderedFoot = coach.InverseTransformPoint(Feet);
                peakPresentationDifference = Mathf.Max(peakPresentationDifference, Vector3.Distance(foot, renderedFoot));
                Vector3 shift = foot - previous;
                previous = foot;
                if (tick++ % 12 == 0 || Mathf.Abs(shift.x) > 0.15f || Mathf.Abs(shift.z) > 0.15f)
                {
                    bool hit = Physics.Raycast(Feet + Vector3.up * 0.32f, Vector3.down, out var below,
                        0.85f, Ground, QueryTriggerInteraction.Ignore);
                    string sample = $" t={bus.ElapsedSeconds:F3} physics={foot:F2} rendered={renderedFoot:F2} vel={rider.rb.linearVelocity:F2} carriage={support?.GetValue(rider)} floor={(hit ? below.collider.name : "none")}";
                    if (history.Count == 12) history.Dequeue();
                    history.Enqueue(sample);
                    if (tick < 38) early.Append(sample);
                }
                if (Mathf.Abs(foot.x) >= 6.95f || Mathf.Abs(foot.z) >= 2.78f || Mathf.Abs(foot.y) > 0.27f)
                    Assert.Fail($"{direction} at {coach.position:F2}, rider {foot:F2}. Initial: {early}. Last: {string.Join(";", history)}");
                AssertEyeClear();
                covered = Mathf.Max(covered, Vector3.Distance(coach.position, start));
                Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, direction + " missed far platform");
            }
            Debug.Log($"[Coliseum express] {direction}, max render/physics sample separation {peakPresentationDifference:F3} m");
            Assert.Greater(covered, 100f, direction + " must carry rider through the city");
            upper = !upper;
            var dock = ColiseumHoverBus.ExpressDock(upper);
            yield return WalkStair(dock, "Disembark express");
            Assert.IsTrue(Physics.Raycast(Feet + Vector3.up * 0.22f, Vector3.down, out var station, 0.7f,
                Ground, QueryTriggerInteraction.Ignore) && !station.transform.IsChildOf(coach),
                "Rider did not transfer from the moving car to a static platform");
        }
        // Cross straight through both open portals from the high berth side.
        Place(rider, new Vector3(-1, 50, -105));
        yield return WalkTo(() => new Vector3(64, 50, -105), 1.2f, 14, "Sprint through the glass sphere");
        yield return Until(() => rider.IsStableGrounded, "Fighter did not land at the east entrance", 2);
        Assert.That(Feet.y, Is.EqualTo(ColiseumLandmarks.StationFloor).Within(0.25f), "East entrance must connect to the upper hub deck");
        AssertEyeClear();
    }

    private static IEnumerator ReplayFastBoardingRelease(ColiseumHoverBus bus, Transform coach)
    {
        // Recreate the lower-berth telemetry on the same owned fighter used on
        // the round trip. Set the measured approach once, then release the real
        // stick. PhysX and the passenger controller own the entire landing.
        rider.SetCpuInput(-coach.forward, false);
        yield return PhysicsTick;
        yield return PhysicsTick;
        var body = rider.rb;
        var coachBody = coach.GetComponent<Rigidbody>();
        Vector3 entry = coach.TransformPoint(new Vector3(-0.09f, 0.235f, 0.55f));
        body.position = rider.transform.position = body.position + entry - rider.TransitPhysicsFeet;
        body.linearVelocity = coach.TransformDirection(new Vector3(-0.6f, 1.25f, -22.92f));
        Physics.SyncTransforms();
        rider.SetCpuInput(Vector3.zero, false);

        bool crossedInAir = false;
        int groundedTicks = 0;
        for (int sample = 0; sample < 55 && groundedTicks < 10; sample++)
        {
            yield return PhysicsTick;
            Vector3 feet = rider.TransitPhysicsFeet;
            Vector3 local = bus.PhysicsLocalPoint(ColiseumHoverBus.ExpressCar, feet);
            float speed = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude;
            if (local.y > 0.18f)
            {
                crossedInAir = true;
                Assert.Greater(speed, 8f, "Releasing over the deck must preserve speed until contact");
            }
            Assert.LessOrEqual(Mathf.Abs(local.z), 2.78f, "Fast boarding release slipped out of the opposite open side");
            bool onDeck = Physics.Raycast(feet + Vector3.up * 0.04f, Vector3.down, out var hit, 0.13f,
                Ground, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody == coachBody;
            groundedTicks = onDeck && rider.IsGrounded && speed < 1f ? groundedTicks + 1 : 0;
        }
        Assert.IsTrue(crossedInAir, "Sprint briefly crossed the cabin without ground support");
        Assert.AreEqual(10, groundedTicks, "The sprinting player must come to rest on the real deck");
    }

    public static IEnumerator Stairs()
    {
        yield return StartHost();
        Assert.IsNull(GameObject.Find("Outer skybridge lift"));
        Vector3 low = ColiseumSkybridge.LiftStop(true, false);
        Vector3 high = ColiseumSkybridge.LiftStop(true, true);
        var car = GameObject.Find("Inner skybridge lift");
        Assert.IsNotNull(car);
        var deck = GameObject.Find("Solid Amber").GetComponent<MeshRenderer>();
        Assert.IsTrue(deck.enabled && !deck.forceRenderingOff && deck.sharedMaterial.renderQueue < 3000);
        Place(rider, ColiseumSkybridge.Lobby(true));
        var floor = car.GetComponent<BoxCollider>();
        Assert.AreEqual(-3f, low.y);
        yield return Until(() => floor.bounds.max.y > low.y + 1, "Lift never departed", 6);
        yield return Until(() => Mathf.Abs(floor.bounds.max.y - low.y) < .005f, "Lift never docked", 26);
        yield return WalkStair(low, "Walk aboard from terrace");
        yield return Until(() => Feet.y >= high.y - .15f, "Lift failed to carry player", 13);
        yield return Until(() => Mathf.Abs(floor.bounds.max.y - high.y) < .005f, "Upper stop", 2);
        yield return Until(() => Feet.y <= low.y + .1f, "Return ride", 14);
        yield return Until(() => Feet.y >= high.y - .15f, "Second ascent", 14);
        yield return WalkStair(ColiseumSkybridge.InnerGate, "Exit lift");
        yield return WalkTo(() => ColiseumSkybridge.OuterGate, 0.75f, 35f, "Sprint across the high orange skybridge");
        Assert.That(Feet.y, Is.EqualTo(ColiseumSkybridge.OuterGate.y).Within(0.32f), "Reached the opposite upper landing");
        AssertEyeClear();
    }

    private static IEnumerator WalkStair(Vector3 target, string label, float tolerance = 0.6f)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 10;
        while (true)
        {
            Vector3 delta = Vector3.ProjectOnPlane(target - Feet, Vector3.up);
            Vector3 velocity = Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up);
            if (delta.magnitude < tolerance && velocity.magnitude < 2f && rider.IsGrounded &&
                Mathf.Abs(Feet.y - target.y) < 0.24f) break;
            Vector3 desired = Vector3.ClampMagnitude(delta * 2f, 6f);
            Vector3 stick = Vector3.ClampMagnitude((desired - velocity) * 0.44f, 0.9f);
            rider.SetCpuInput(stick, false);
            AssertEyeClear();
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline,
                $"{label} blocked: feet {Feet:F2}, target {target:F2}, grounded {rider.IsGrounded}");
            yield return PhysicsTick;
        }
        rider.SetCpuInput(Vector3.zero, false);
    }

    private static void AssertEyeClear()
    {
        Assert.IsTrue(playerEye.enabled, "The real owner camera must be running");
        var blockers = Physics.OverlapSphere(playerEye.transform.position, Cam.DefaultFirstPersonNearClip,
            Ground, QueryTriggerInteraction.Ignore);
        Assert.IsEmpty(blockers, $"First-person camera intersects geometry at {playerEye.transform.position:F2} " +
            string.Join(", ", Array.ConvertAll(blockers, c => $"{c.name} {c.bounds}")));
    }

    private static IEnumerator WalkTo(Func<Vector3> target, float tolerance, float timeout, string name)
    {
        double end = Time.realtimeSinceStartupAsDouble + timeout;
        while (true)
        {
            Vector3 delta = Vector3.ProjectOnPlane(target() - Feet, Vector3.up);
            if (delta.magnitude <= tolerance) break;
            Vector3 desired = Vector3.ClampMagnitude(delta * 2f, 12f);
            Vector3 velocity = Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up);
            rider.SetCpuInput(Vector3.ClampMagnitude((desired - velocity) * .5f, 1), false);
            Assert.Less(Time.realtimeSinceStartupAsDouble, end, $"{name}: feet {Feet:F2}, target {target():F2}");
            yield return PhysicsTick;
        }
        rider.SetCpuInput(Vector3.zero, false);
    }

    public static IEnumerator RailBoostMatchesMovementSpeed()
    {
        yield return StartHost();
        var rail = ColiseumDeviceKind.Rail;
        yield return Until(() => ColiseumMobility.RailPoweredNow(0), "Rail failed to power on", 10);
        uint serial = rider.ColiseumRideSerial;
        Place(rider, ColiseumMobility.Entry(rail, 0));
        yield return Until(() => rider.ColiseumRideSerial != serial, "Boost rail did not capture the fighter", 2);
        Assert.AreEqual(rail, rider.ColiseumRideKind);
        for (int i = 0; i < 5; i++) yield return PhysicsTick;
        Vector3 start = Feet;
        float startTime = Time.fixedTime;
        for (int i = 0; i < 20; i++) yield return PhysicsTick;
        Vector3 travel = Vector3.ProjectOnPlane(Feet - start, Vector3.up);
        Assert.That(travel.magnitude / (Time.fixedTime - startTime),
            Is.EqualTo(rider.maxSpeed * 1.5f).Within(1f));
    }

    public static IEnumerator Devices()
    {
        yield return StartHost();
        var rail = ColiseumDeviceKind.Rail;
        // Observe a fresh OFF edge, so the inactive check cannot straddle startup.
        yield return Until(() => ColiseumMobility.RailPoweredNow(0), "Rail failed to power on", 10);
        yield return Until(() => !ColiseumMobility.RailPoweredNow(0), "Rail failed to cycle off", 10);
        Place(rider, ColiseumMobility.Entry(rail, 0));
        uint serial = rider.ColiseumRideSerial;
        for (int i = 0; i < 15; i++) yield return PhysicsTick;
        Assert.AreEqual(serial, rider.ColiseumRideSerial, "An unpowered rail launched the player");
        yield return TraceRide(rail, 0, serial);
        foreach (ColiseumDeviceKind kind in Enum.GetValues(typeof(ColiseumDeviceKind)))
        for (int i = 0; i < ColiseumMobility.Count(kind); i++)
        {
            if (kind == rail && i == 0) continue;
            serial = rider.ColiseumRideSerial;
            if (kind == ColiseumDeviceKind.JumpPad)
            {
                // Approach from the radial spoke, as a player would on foot.
                Place(rider, ColiseumMobility.Exit(kind, (i + 2) % ColiseumMobility.Count(kind)));
                yield return EnterTransit(kind, i, serial);
            }
            else
                Place(rider, ColiseumMobility.Entry(kind, i));
            yield return TraceRide(kind, i, serial);
        }

        // Walking on the old outward launch fields must leave control with the player.
        foreach (var retired in new[] { ColiseumDeviceKind.Drift, ColiseumDeviceKind.Updraft })
        {
            Assert.Zero(ColiseumMobility.Count(retired));
            Place(rider,ColiseumMobility.Entry(retired,retired==ColiseumDeviceKind.Drift ? 0 : 1));
            serial=rider.ColiseumRideSerial;
            for (int tick=0;tick<15;tick++) yield return PhysicsTick;
            Assert.AreEqual(serial,rider.ColiseumRideSerial);
        }
    }

#if !BOUNDARY_LEGACY_METROPOLIS
    public static IEnumerator CombatTransitChain()
    {
        using var phone=new PhoneViewport(1600,900);
        yield return StartHost();
        var kit=rider.GetComponent<PlayerAbilities>();
        var cpu=UnityEngine.Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var match=BoundaryMatchController.Instance;
        Place(rider,P(0,184,12));
        yield return PhysicsTick;
        double start=match.NetworkTime;
        rider.PracticeAutopilotAim=Vector3.back;
        rider.SetViewYaw(180);
        Server(kit,"ServerActivateAbility",AbilityId.Dash,rider.transform.position,Vector3.back);
        Assert.IsTrue(rider.GetComponent<DashAbility>().IsActive);
        yield return new WaitForSeconds(0.2f);
        var eye=rider.transform.position+Vector3.up*PlayerMovement.ScaleDistance(1.1f);
        Vector3 dir=(P(0,145,4.8f)-eye).normalized;
        Assert.IsTrue(Physics.Raycast(eye,dir,out var anchor,50f,Ground));
        rider.SetViewYaw(180);
        Server(kit,"ServerGrapple",eye,anchor.point,null,-1);
        var grappleRoutine=typeof(PlayerAbilities).GetField("serverGrappleRoutine",PrivateInstance);
        yield return Until(()=>grappleRoutine.GetValue(kit)!=null && rider.MovementSuppressed,
            "Grapple did not catch from a dash",1.2f);
        float before=rider.rb.linearVelocity.magnitude;
        Assert.IsTrue((bool)Server(kit,"ReleasePermanentGrapple"));
        Assert.That(rider.rb.linearVelocity.magnitude,Is.EqualTo(before).Within(0.15f));
        yield return WalkStair(P(0,144,5), "Descending the outer spoke", 1.1f);
        yield return WalkStair(P(5.6f,144,5), "Approaching boost rail", 1.1f);
        uint serial=rider.ColiseumRideSerial;
        var rail=ColiseumDeviceKind.Rail;
        yield return EnterTransit(rail, 0, serial);
        yield return TraceRide(rail,0,serial);
        yield return WalkTo(()=>P(34f,144,5),2.8f,8,"Middle promenade");
        yield return WalkTo(()=>P(40f,144,5),2.8f,7,"Approaching the next boost rail");
        serial=rider.ColiseumRideSerial;
        yield return EnterTransit(rail,1,serial);
        yield return TraceRide(rail,1,serial);
        yield return WalkTo(()=>P(79f,144,5),2.8f,8,"Heading for a coach berth");
        yield return WalkTo(()=>P(85f,144,5),2.8f,8,"Approaching the next spoke");
        yield return WalkTo(()=>P(90f,144,5),2.8f,8,"Berth approach");
        yield return WalkStair(P(90f, 96, -3), "Descending the berth spoke", 1.4f);
        foreach(float angle in new[]{96f,102f,108f})
            yield return WalkStair(P(angle, 96, -3), "Follow the inner promenade", 1.4f);
        // Pass outside the foot of the north station walkway.
        yield return WalkStair(P(108f, 105f, -3), "Round the station walkway");
        yield return WalkStair(P(112.5f, 105f, -3), "Align with berth ramp");
        yield return WalkStair(ColiseumHoverBus.DockPoint(2), "Boarding ramp");
        var bus=ColiseumHoverBus.Active;
        int car=-1;
        yield return Until(()=>
        {
            for(int k=0;k<ColiseumHoverBus.OrbitalCarCount;k++)
                if(Mathf.Abs(Mathf.DeltaAngle(112.5f,ColiseumHoverBus.AngleAt(k,bus.ElapsedSeconds)))<0.08f &&
                    (bus.ElapsedSeconds + k * (double)ColiseumHoverBus.LapSeconds / ColiseumHoverBus.OrbitalCarCount) %
                    (ColiseumHoverBus.DwellSeconds + ColiseumHoverBus.TravelSeconds) < 1) { car=k;return true; }
            return false;
        },"No coach arrived at the berth",32);
        var cabin=bus.Car(car);
        yield return WalkTo(()=>cabin.position,1f,2.4f,"Boarding the moving-coach route");
        Place(cpu,cabin.TransformPoint(new Vector3(2.2f,0,0)));
        var foe=cpu.GetComponent<BoundaryPlayerState>();
        float hp=foe.CurrentHealth;
        Server(kit,"ServerSlice",(cpu.transform.position-rider.transform.position).normalized,-1);
        yield return Until(()=>foe.CurrentHealth<=hp-SliceAbility.Damage,"Boarding slash missed",1);
        Debug.Log($"[Mobile chain] dash, grapple release {before:F2}m/s, rail, jump pad, rail, coach, Slice. Elapsed {match.NetworkTime-start:F2}s.");
    }
#endif

    private static IEnumerator EnterTransit(ColiseumDeviceKind kind, int index, uint before)
    {
        Vector3 entry = ColiseumMobility.Entry(kind, index);
        double deadline = Time.realtimeSinceStartupAsDouble + 15;
        while (rider.ColiseumRideSerial == before)
        {
            Vector3 direction = Vector3.ProjectOnPlane(entry - Feet, Vector3.up);
            Vector3 desired = Vector3.ClampMagnitude(direction * 2f, 7f);
            Vector3 velocity = Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up);
            rider.SetCpuInput(Vector3.ClampMagnitude((desired - velocity) * .5f, 1f), false);
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, $"{kind} {index} entry at {entry:F2}, feet {Feet:F2}");
            yield return PhysicsTick;
        }
        rider.SetCpuInput(Vector3.zero, false);
    }

    private static IEnumerator TraceRide(ColiseumDeviceKind kind, int index, uint before)
    {
        string route = $"{kind} {index + 1}";
        double deadline = Time.realtimeSinceStartupAsDouble + 12;
        while (rider.ColiseumRideSerial == before)
        {
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, $"{route} never caught rider at {Feet:F2}");
            yield return PhysicsTick;
        }
        Assert.AreEqual(before + 1, rider.ColiseumRideSerial, route + " duplicate activation");
        Assert.AreEqual(kind, rider.ColiseumRideKind, route);
        Assert.AreEqual(index, rider.ColiseumRideIndex, route);
        Vector3 entry = ColiseumMobility.Entry(kind, index), goal = ColiseumMobility.Exit(kind, index);
        float peak = Feet.y, furthest = 0;
        deadline = Time.realtimeSinceStartupAsDouble + 8;
        while ((Feet - goal).sqrMagnitude > 0.95f * 0.95f)
        {
            yield return PhysicsTick;
            peak = Mathf.Max(peak, Feet.y);
            furthest = Mathf.Max(furthest, Vector3.Distance(Feet, entry));
            AssertEyeClear();
            Assert.AreEqual(before + 1, rider.ColiseumRideSerial, route + " missed destination");
            Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, $"{route} stalled at {Feet:F2}; destination {goal:F2}");
        }
        Assert.Greater(furthest, 30, route + " must move the actual body");
        if (kind == ColiseumDeviceKind.JumpPad || kind == ColiseumDeviceKind.Updraft)
            Assert.Greater(peak, Mathf.Max(entry.y, goal.y) + 4, route + " did not clear its crest");
        if (kind == ColiseumDeviceKind.Drift)
            Assert.Greater(peak, goal.y + 0.8f, route + " did not rise over the rim");
        Assert.IsTrue(Physics.Raycast(goal + Vector3.up * 0.4f, Vector3.down, 0.8f,
            Ground, QueryTriggerInteraction.Ignore), route + " landing lacks a solid deck");
    }
}
#endif
