#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class BoundaryTransitCourtTests
{
    private const string SavedSetting = "Entropy.TransitCourt.Tests.Previous";
    private const int GroundLayer = 1 << 3;
    private BoundaryPlayerState player;
    private BoundaryPlayerState opponent;

    [UnitySetUp]
    public IEnumerator StartEditorHost()
    {
        if (Application.isBatchMode) Assert.Ignore("Practice requires a graphical Unity client.");
        if (SessionState.GetString("Entropy.DuelSeries.Mode", "").Length != 0)
            Assert.Ignore("An active duel series owns this editor.");
        if (SessionState.GetInt(SavedSetting, -1) == -1)
            SessionState.SetInt(SavedSetting, SessionState.GetBool(BoundaryTransitCourtEditor.RequestKey, false) ? 1 : 0);
        SessionState.SetBool(BoundaryTransitCourtEditor.RequestKey, true);
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        yield return new EnterPlayMode();
        ColiseumMap.PreviousMetropolisFixture = true;
        yield return WaitUntil(() =>
            SceneManager.GetActiveScene().name == "Menu" && GameManager.I != null &&
            GameManager.I.State == GameManager.GameState.Menu, "Boot reached Menu", 55f);
    }

    [UnityTearDown]
    public IEnumerator Finish()
    {
        if (Application.isPlaying)
        {
            BoundaryDuelProbe.Clear();
            yield return new ExitPlayMode();
        }
        ColiseumMap.PreviousMetropolisFixture = false;
        int previous = SessionState.GetInt(SavedSetting, -1);
        if (previous >= 0) SessionState.SetBool(BoundaryTransitCourtEditor.RequestKey, previous == 1);
        SessionState.EraseInt(SavedSetting);
    }

    [UnityTest, Timeout(150000)]
    public IEnumerator PlaygroundSpawnRecoveryRampsAndExteriorFall() => PlayRound(false);

    [UnityTest, Timeout(150000)]
    public IEnumerator CpuSpawnSightlineRampsAndExteriorFall() => PlayRound(true);

    [UnityTest, Timeout(255000)]
    public IEnumerator UnaidedDuelFromOpposingTransitCourtPads()
    {
        BoundaryDuelProbe.Prepare(0); // Scenario zero uses both real spawn pads.
        UnityEngine.Random.InitState(BoundaryDuelProbe.Seeds[0]);
        LoadoutManager.I.Clear();
        foreach (var ability in BoundaryDuelProbe.PlayerKit) LoadoutManager.I.Toggle(ability);
        GameManager.I.PlayCpuPractice();
        yield return WaitForFighters(true);
        Assert.IsNotNull(GameObject.Find("Boundary Skyline/" + BoundaryTransitCourtEditor.CourtName));
        var human = player.GetComponent<PlayerMovement>();
        var cpu = opponent.GetComponent<PlayerMovement>();
        yield return WaitUntil(() => human.IsPracticeAutopilot ||
            BoundaryCpuController.CreatePracticeAutopilot(human, cpu) != null, "Both live CPU pilots engaged", 5f);
        BoundaryDuelProbe.Begin(player, opponent);
        var round = BoundaryDuelProbe.Current;
        round.route = "Transit Court";
        string directory = Path.Combine(Path.GetTempPath(), "entropy-transit-court");
        Directory.CreateDirectory(directory);
        string stem = Path.Combine(directory, "duel-571-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        bool capturedHit = false;
        double deadline = Time.realtimeSinceStartupAsDouble + 180;
        double nextSample = 0;
        while (GameManager.I.lastMatchResult == GameManager.MatchResult.None &&
            round.seconds < BoundaryDuelProbe.Limit && Time.realtimeSinceStartupAsDouble < deadline)
        {
            if (Time.realtimeSinceStartupAsDouble >= nextSample)
            {
                BoundaryDuelProbe.Sample();
                nextSample = Time.realtimeSinceStartupAsDouble + 0.1;
                if (round.firstHit >= 0 && !capturedHit)
                {
                    ScreenCapture.CaptureScreenshot(stem + "-contact.png");
                    capturedHit = true;
                }
            }
            yield return null;
        }
        BoundaryDuelProbe.Sample();
        var result = GameManager.I.lastMatchResult;
        bool completed = result != GameManager.MatchResult.None;
        round.winner = completed ? result == GameManager.MatchResult.Win ? "Player" : "CPU" : "None";
        round.result = completed ? GameManager.I.lastEndReason : round.seconds >= BoundaryDuelProbe.Limit ?
            "Censored at 120 gameplay seconds" : "Censored at 180 wall-clock seconds";
        File.WriteAllText(stem + ".json", JsonUtility.ToJson(round, true));
        Debug.Log("[Transit Court] Unaided duel evidence: " + stem + ".json");
        Assert.That(round.initialDistance, Is.GreaterThan(14f));
        Assert.That(round.seconds, Is.GreaterThan(0f));
        Assert.IsNotEmpty(round.track, "The probe must observe real host movement.");
    }

    private IEnumerator WaitForFighters(bool cpu)
    {
        return WaitUntil(() =>
        {
            if (GameManager.I.State != GameManager.GameState.Playing) return false;
            foreach (var fighter in Object.FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None))
            {
                if (!fighter.isSpawned || !fighter.isServer) continue;
                if (fighter.isOwner && !fighter.IsCpu) player = fighter;
                else if (!fighter.hasOwner && (cpu ? fighter.IsCpu :
                    fighter.GetComponent<PlayerMovement>().IsPracticeDummy)) opponent = fighter;
            }
            return player != null && opponent != null && BoundaryMatchController.Instance != null &&
                (!cpu || BoundaryMatchController.Instance.Phase == BoundaryPhase.OuterRing);
        }, "Both server fighters entered their requested practice mode", 40f);
    }

    private IEnumerator PlayRound(bool cpu)
    {
        if (cpu) GameManager.I.PlayCpuPractice();
        else GameManager.I.PlayPractice();
        yield return WaitForFighters(cpu);
        var court = GameObject.Find("Boundary Skyline/" + BoundaryTransitCourtEditor.CourtName);
        Assert.IsNotNull(court, "Practice scene load installed the court before the host spawned.");
        Assert.AreEqual(cpu, GameManager.I.IsCpuPractice);
        var brain = opponent.GetComponent<BoundaryCpuController>();
        if (brain != null)
        {
            brain.enabled = false;
            opponent.GetComponent<PlayerMovement>().SetCpuInput(Vector3.zero, false);
        }
        Assert.That(Mathf.Abs(player.transform.position.x - opponent.transform.position.x), Is.GreaterThan(14f),
            "Real spawn positions should face each other across the open lane.");
        foreach (var fighter in new[] { player, opponent })
        {
            Vector3 p = fighter.transform.position;
            Assert.That(TopAt(p.x, p.z).collider.transform.parent, Is.EqualTo(court.transform));
            Assert.That(p.y, Is.InRange(0.35f, 5f));
        }
        Assert.IsFalse(Physics.Linecast(new Vector3(-18, 1.7f, 0), new Vector3(18, 1.7f, 0),
            GroundLayer, QueryTriggerInteraction.Ignore), "The straight shooting lane must be clear.");
        for (int sign = -1; sign <= 1; sign += 2)
        {
            for (int i = 0; i < 11; i++)
            {
                float step = (i + 0.5f) / 11f;
                RaycastHit ramp = TopAt(sign * Mathf.Lerp(15, 4, step), 9f);
                Assert.That(ramp.collider.name, Is.EqualTo(sign < 0 ? "West ramp" : "East ramp"));
                Assert.That(ramp.point.y, Is.EqualTo(3f * step).Within(0.04f));
                Assert.Less(Vector3.Angle(ramp.normal, Vector3.up), player.GetComponent<PlayerMovement>().maxSlopeAngle);
            }
            Assert.That(TopAt(sign * 3.98f, 9f).point.y, Is.EqualTo(3f).Within(0.025f));
            Assert.That(TopAt(sign * 15.08f, 9f).point.y, Is.EqualTo(0f).Within(0.025f));
            foreach (Vector3 outside in new[] { new Vector3(sign * 27f, 6, 0), new Vector3(0, 6, sign * 19f) })
                Assert.IsFalse(Physics.Raycast(outside, Vector3.down, -BoundarySkyline.HorizonY + 7,
                    GroundLayer, QueryTriggerInteraction.Ignore), "Hidden tower or floor below edge " + outside);
        }
        Assert.That(TopAt(0, -7).collider.name, Does.StartWith("Breakable barrier"));

        string directory = Path.Combine(Path.GetTempPath(), "entropy-transit-court");
        Directory.CreateDirectory(directory);
        ScreenCapture.CaptureScreenshot(Path.Combine(directory, cpu ? "cpu-practice.png" : "playground.png"));
        yield return null;
        yield return null;

        if (cpu)
        {
            // Strike the court's own panel via the normal authoritative fracture entry.
            var barrier = court.transform.Find("Breakable barrier 2").GetComponent<BoxCollider>();
            var face = new Vector3(0, 1.65f, barrier.bounds.max.z);
            Assert.That(BoundaryMatchController.Instance.ServerFracture(CityImpactKind.Bullseye, face,
                Vector3.back, 32f, player), Is.GreaterThan(0));
            yield return WaitUntil(() => !barrier.enabled, "The cover opened at the impact", 3f);
            var pool = court.transform.parent.Find("Stasis debris pool");
            double restAt = Time.timeAsDouble + CityFractureRules.StasisEnd + 0.15f;
            yield return WaitUntil(() => Time.timeAsDouble >= restAt, "The shard reached stasis", 5f);
            Collider foothold = null;
            foreach (Transform debris in pool)
            {
                if (!debris.gameObject.activeInHierarchy || debris.position.z <= face.z ||
                    Mathf.Abs(debris.position.x) > 1f) continue;
                var surface = debris.GetComponent<BoxCollider>();
                // A second shard can settle above the first one in pool order.
                if (!surface.enabled || surface.isTrigger) continue;
                var center = surface.bounds.center;
                if (TopAt(center.x, center.z).collider != surface) continue;
                foothold = surface;
                break;
            }
            Assert.IsNotNull(foothold, "The direct hit peeled a walkable near-side platform.");
            Vector3 top = TopAt(foothold.bounds.center.x, foothold.bounds.center.z).point;
            Drop(opponent, top + Vector3.up * (PlayerMovement.StandingCenterHeight + 0.22f));
            yield return WaitUntil(() => opponent.GetComponent<PlayerMovement>().IsGrounded &&
                Mathf.Abs(opponent.GetComponent<Collider>().bounds.min.y - top.y) < 0.16f &&
                TopAt(opponent.transform.position.x, opponent.transform.position.z).collider == foothold,
                "The actual CPU capsule landed and stood on the fractured panel", 5f);

            // Real player capsule, ground mask, slope handling and speed on the whole west ramp.
            var movement = opponent.GetComponent<PlayerMovement>();
            Drop(opponent, new Vector3(-17f, PlayerMovement.StandingCenterHeight + 0.1f, 9f));
            var capsule = opponent.GetComponent<Collider>();
            Vector3 goal = court.transform.Find("Upper platform").position;
            bool reached = false;
            double deadline = Time.realtimeSinceStartupAsDouble + 9f;
            Vector3 lastFeet = opponent.transform.position;
            while (opponent && !reached && Time.realtimeSinceStartupAsDouble < deadline)
            {
                Vector3 position = opponent.transform.position;
                lastFeet = new Vector3(position.x, capsule.bounds.min.y, position.z);
                if (position.y < -1f || Mathf.Abs(position.z - goal.z) > 5f) break;
                Vector3 toGoal = Vector3.ProjectOnPlane(goal - position, Vector3.up);
                reached = movement.IsGrounded && Mathf.Abs(lastFeet.y - 3f) < 0.18f &&
                    Mathf.Abs(position.x) < 3.8f && TopAt(position.x, position.z).collider.name == "Upper platform";
                movement.SetCpuInput(reached || toGoal.sqrMagnitude < 0.16f ? Vector3.zero : toGoal.normalized, false);
                yield return null;
            }
            if (movement) movement.SetCpuInput(Vector3.zero, false);
            Assert.IsTrue(reached, $"CPU must climb to the upper platform without jumping. Last feet: {lastFeet:F2}");
        }
        else
        {
            // Far beyond a second city's centre. Its old recovery pad no longer has a floor.
            Drop(opponent, new Vector3(85, BoundarySkyline.HorizonY - 2, 0));
            yield return WaitUntil(() => opponent.transform.position.y > -2f &&
                Mathf.Abs(opponent.transform.position.x + 16.5f) < 0.5f, "Dummy returned to the west pad", 6f);
            Assert.AreEqual(GameManager.GameState.Playing, GameManager.I.State);
        }
        // Start above the actual platform edge and let normal gravity carry the body
        // through the real abyss. A hidden former balcony would arrest this fall.
        Drop(cpu ? opponent : player, new Vector3(28, 2, 0));
        var expected = cpu ? GameManager.MatchResult.Win : GameManager.MatchResult.Loss;
        yield return WaitUntil(() => GameManager.I.lastMatchResult == expected,
            "Exterior fall reached the authoritative result", 20f);
        Assert.AreEqual(cpu ? "The CPU fell into the black hole." : "You fell into the void.",
            GameManager.I.lastEndReason);
    }

    private static RaycastHit TopAt(float x, float z)
    {
        bool hit = Physics.Raycast(new Vector3(x, 7, z), Vector3.down, out var result, 12,
            GroundLayer | LayerMask.GetMask("Debris"), QueryTriggerInteraction.Ignore);
        Assert.IsTrue(hit, $"Expected a walkable surface at ({x}, {z})");
        return result;
    }

    private static void Drop(BoundaryPlayerState fighter, Vector3 start)
    {
        var body = fighter.GetComponent<Rigidbody>();
        body.position = fighter.transform.position = start;
        body.linearVelocity = Vector3.down * 8f;
        Physics.SyncTransforms();
    }

    private static IEnumerator WaitUntil(Func<bool> ready, string message, float timeout)
    {
        double end = Time.realtimeSinceStartupAsDouble + timeout;
        while (!ready() && Time.realtimeSinceStartupAsDouble < end) yield return null;
        Assert.IsTrue(ready(), message);
    }
}
#endif
