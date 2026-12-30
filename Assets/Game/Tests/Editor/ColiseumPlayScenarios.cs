#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static partial class ColiseumPlayScenarios
{
    public static IEnumerator LoadingAndMotionWhilePaused()
    {
        float scale = Time.timeScale;
        bool motion = EZTheme.MotionEnabled;
        MatchLoadingScreen screen = null;
        try
        {
            Time.timeScale = 0;
            EZTheme.MotionEnabled = true;
            screen = MatchLoadingScreen.Create("RIFT RINGS   2v2", false);
            var labels = screen.GetComponentsInChildren<TMPro.TMP_Text>();
            CollectionAssert.AreEquivalent(new[] { "ENTROPY", "ZERO", "RIFT RINGS   2v2", "Connecting to server" },
                Array.ConvertAll(labels, t => t.text));
            Assert.IsNotNull(screen.GetComponentInChildren<RawImage>().texture);
            var status = Array.Find(labels, t => t.text == "Connecting to server");
            Assert.IsNotNull(status);
            screen.Advance(1);
            Assert.AreEqual("Loading arena", status.text);
            screen.Waiting(2, 4);
            screen.Advance(1); // A late transport callback must not regress the view.
            StringAssert.Contains("2 / 4", status.text);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.IsFalse(status.GetComponent<EZTextRoll>().enabled);
            yield return null;
            Assert.Greater(status.textInfo.meshInfo[0].colors32[0].a, 240, "The waiting label must be visible after the roll.");
            string shots = Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT");
            if (!string.IsNullOrEmpty(shots) && !Application.isBatchMode)
            {
                Directory.CreateDirectory(shots);
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, "loading.png"));
                yield return null;
                yield return null;
            }
            screen.Waiting(4, 4);
            Assert.AreEqual("Preparing round", status.text);
            EZTextRoll.Set(status, "124 SHARDS", true);
            EZTextRoll.Set(status, "98 SHARDS", true, true);
            yield return new WaitForSecondsRealtime(.6f);
            Assert.AreEqual("98 SHARDS", status.text);
            Assert.AreEqual(1, status.GetComponentsInChildren<TMPro.TMP_Text>().Length);
            EZTheme.MotionEnabled = false;
            EZTextRoll.Set(status, "Done");
            Assert.IsFalse(status.GetComponent<EZTextRoll>().enabled);
            screen.Dismiss();
            Assert.IsFalse(screen.gameObject.activeSelf);
            yield return null;
            Assert.IsTrue(!screen);
        }
        finally
        {
            if (screen) screen.Dismiss();
            EZTheme.MotionEnabled = motion;
            Time.timeScale = scale;
        }
    }

    private const int Ground = 1 << 3;
    private const float Eye = 2.5f;
    private static GameObject candidate;
    private static bool startedPractice;
    private static PlayerMovement rider;
    private static Collider capsule;
    private static Camera playerEye;

    private static Vector3 P(float angle, float radius, float y) => ColiseumGeometry.Polar(angle, radius, y);

    private static void BuildCandidate(bool visuals)
    {
        candidate = new GameObject("Coliseum traversal test scene");
        ColiseumMap.Build(candidate.transform, visuals);
        Physics.SyncTransforms();
    }

    public static IEnumerator CleanUp()
    {
        if (rider) rider.SetPracticeAutopilot(false);
        if (candidate) Object.Destroy(candidate);
        candidate = null;
        rider = null;
        capsule = null;
        playerEye = null;
        if (startedPractice && GameManager.I)
        {
            GameManager.I.ExitGameToPlayPanel();
            yield return Until(() => !GameManager.I || (!GameManager.I.IsPracticeMode && SceneManager.GetActiveScene().name == "Menu" && GameManager.I.State == GameManager.GameState.Menu), "local host shut down and returned to Menu", 20f);
        }
        startedPractice = false;
        yield return null;
    }

    public static IEnumerator Clearance()
    {
        BuildCandidate(false);
        yield return new WaitForFixedUpdate();
        // Sample three independent walking lanes on every bridge, including both ends.
        for (int sector = 0; sector < 8; sector++)
        {
            float heading = 45f * sector;
            foreach (float hand in new[] { -1f, 1f })
            {
                Support(P(heading + hand * 2.1f, 185f, 12f), "Outer threshold window", 5);
                Support(P(heading + hand * 5f, 150f, 5f), "Coach sightline window", 5);
            }
            Vector3 tangent = Quaternion.Euler(0, heading, 0) * Vector3.right;
            for (int r = 61; r <= 185; r++)
            for (int lane = -1; lane <= 1; lane++)
            {
                var point = P(heading, r, 0) + tangent * (lane * 2f);
                float expected = r <= 92.24f ? Mathf.Lerp(-10, -3, Mathf.InverseLerp(61, 92.24f, r)) :
                    r < 109.88f ? -3 : r < 117f ? Mathf.Lerp(-3, 0.7f, Mathf.InverseLerp(109.88f, 117, r)) :
                    r < 136.2f ? Mathf.Lerp(0.7f, 5f, Mathf.InverseLerp(117, 136.2f, r)) :
                    r < 151.88f ? 5 : Mathf.Lerp(5, 12, Mathf.InverseLerp(151.88f, 182.22f, r));
                point.y = expected;
                Support(point, "Spoke " + sector, 35);
            }
            Support(P(heading, 43, -12), "Inward monolith", 5);
            Support(P(heading, 33, -14), "Core monolith", 5);
        }
        for (int i = 0; i < 32; i++)
            Support(P(i * 11.25f, 55, i % 4 == 0 ? -10 : -11), "Floating circuit", 5);
        for (int i = 0; i < 32; i++)
        {
            // Sample real headless colliders, including every extension beyond
            // the former cap and the unmodified centreline between adjacent slabs.
            float angle = i * 11.25f;
            if (i % 4 != 0)
            {
                var frame = Quaternion.Euler(0,angle,0);
                var center = P(angle,55,-11);
                int hand = ((i + i / 4) % 2 == 0) ? 1 : -1;
                bool hasWing = false;
                for (int x = -2; x <= 2; x++)
                {
                    var ledge = center + frame * new Vector3(x,0,hand * 6.1f);
                    if (Physics.Raycast(ledge + Vector3.up * 0.4f,Vector3.down,out var contact,0.8f,
                        Ground,QueryTriggerInteraction.Ignore) && contact.collider.transform.IsChildOf(candidate.transform))
                    {
                        Support(ledge,"Sheared deck extension",5);
                        hasWing = true;
                    }
                }
                Assert.IsTrue(hasWing,"Missing walkable extension on slab " + i);
            }
            Vector3 start = P(angle,55,-9), finish = P(angle + 11.25f,55,-9);
            float stride = Vector3.Distance(start,finish) / 50f, open = 0f;
            for (int j = 0; j <= 50; j++)
            {
                var point = Vector3.Lerp(start,finish,j / 50f);
                open = Physics.Raycast(point,Vector3.down,3f,Ground,QueryTriggerInteraction.Ignore) ? 0f : open + stride;
                Assert.LessOrEqual(open,6f,"Gap on ring after slab " + i);
            }
        }
        for (int angle = 0; angle < 360; angle += 3)
        {
            Support(P(angle, 188, 12), "Outer promenade", 5);
            Support(P(angle, 144, 5), "Middle promenade", 5);
            Support(P(angle, 101, -3), "Inner promenade", 5);
        }
        for (int i = 0; i < 4; i++)
        {
            if (i == 2)
            {
                for (int r = 183; r < 216; r++) Support(P(180,r,12), "South court crossing", 5);
                continue;
            }
            float yaw = i * 90;
            Quaternion rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 origin = P(yaw, 206, 12);
            for (int z = -17; z <= 14; z++) Support(origin + rotation * new Vector3(0, 0.04f, z), "Atrium crossing", 5);
            for (int x = -18; x <= 18; x++) Support(origin + rotation * new Vector3(x, 0.04f, 0), "Atrium side door", 5);
            for (int side = -1; side <= 1; side += 2)
            for (int step = 0; step <= 12; step++)
            {
                float t = step / 12f;
                Support(origin + rotation * new Vector3(side * Mathf.Lerp(15.3f, 3.5f, t),
                    0.04f + Mathf.Lerp(0.28f, 5, t), 9), "Atrium ramp " + i, 34);
            }
        }
        Vector3 inner = ColiseumSkybridge.InnerGate, outer = ColiseumSkybridge.OuterGate;
        Vector3 innerDeck = ColiseumSkybridge.DeckEnd(true), outerDeck = ColiseumSkybridge.DeckEnd(false);
        Vector3 bridgeSide = Vector3.Cross((outer - inner).normalized, Vector3.up).normalized;
        int samples = Mathf.CeilToInt(Vector3.Distance(innerDeck, outerDeck));
        for (int i = 0; i <= samples; i++)
        for (int lane = -1; lane <= 1; lane++)
        {
            float distance = Mathf.Clamp(i / (float)samples, 0.001f, 0.999f);
            float laneOffset = lane * 4.55f;
            Support(Vector3.Lerp(innerDeck, outerDeck, distance) + bridgeSide * laneOffset, "Upper skybridge", 20);
        }
        foreach (bool innerStair in new[] { true, false })
        {
            Vector3 gate = innerStair ? inner : outer;
            Vector3 deck = ColiseumSkybridge.DeckEnd(innerStair);
            for (int i = 0; i <= 20; i++)
            for (int lane = -1; lane <= 1; lane++)
                Support(Vector3.Lerp(gate, deck, i / 20f) + bridgeSide * (lane * 4.55f),
                    "Skybridge entrance seam", 20);
        }
        foreach (bool inside in new[] { true, false })
        {
            if (inside) Support(ColiseumSkybridge.Lobby(true), "Lift lobby", 5);
            Support(inside ? ColiseumSkybridge.InnerGate : ColiseumSkybridge.OuterGate, "Bridge threshold", 5);
        }
        Vector3 hub = new Vector3(32, ColiseumLandmarks.StationFloor, -105);
        for (int distance = -30; distance <= 30; distance++)
        {
            Support(hub + Vector3.right * distance, "Sphere west-to-east route", 5);
            Support(hub + Vector3.forward * distance, "Sphere north-to-south route", 5);
        }
        Assert.IsFalse(Physics.Raycast(new Vector3(0, 20, 0), Vector3.down, 95, Ground,
            QueryTriggerInteraction.Ignore), "The core must be open to the lethal horizon.");
    }

    private static void Support(Vector3 expected, string route, float slopeLimit)
    {
        Assert.IsTrue(Physics.Raycast(expected + Vector3.up * 0.6f, Vector3.down, out var hit, 1.2f,
            Ground, QueryTriggerInteraction.Ignore), $"{route} lacks a foothold at {expected:F2}");
        Assert.That(hit.collider.transform.IsChildOf(candidate.transform), Is.True, route + " hit another map");
        Assert.That(hit.point.y, Is.EqualTo(expected.y).Within(0.21f), $"{route} surface at {expected:F2} ({hit.collider.name}, {hit.collider.bounds.center:F2}, {hit.collider.bounds.size:F2})");
        Assert.LessOrEqual(Vector3.Angle(hit.normal, Vector3.up), slopeLimit, $"{route} slope at {expected:F2}");
        Collider[] blockers = Physics.OverlapCapsule(hit.point + Vector3.up * 0.57f,
            hit.point + Vector3.up * Eye, 0.31f, Ground, QueryTriggerInteraction.Ignore);
        if (blockers.Length > 0)
        {
            var first = blockers[0];
            Assert.Fail($"{route} body or eye blocked at {expected:F2} by {first.name} at {first.bounds.center:F2} ({first.bounds.size:F2})");
        }
    }

    public static IEnumerator Capture()
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            Assert.Ignore("Camera capture requires a graphics device.");
        yield return StartHost(photograph: true);
        var bus = ColiseumHoverBus.Active;
        Transform liveCoach = bus.Car(0);
        yield return Until(() => {
            Vector3 p = liveCoach.position;
            float angle = Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(angle, 55f)) < 0.85f;
        }, "The orbiting coach did not cross the 45-degree sightline.", ColiseumHoverBus.LapSeconds + 3f);
        var installed = Object.FindFirstObjectByType<ColiseumMap>();
        Assert.IsNotNull(installed);
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/ColiseumCaptures"));
        Directory.CreateDirectory(directory);
        var camera = new GameObject("Coliseum review camera").AddComponent<Camera>();
        camera.transform.SetParent(installed.transform, false);
        camera.CopyFrom(playerEye);
        EditorUtility.CopySerialized(playerEye.GetUniversalAdditionalCameraData(), camera.GetUniversalAdditionalCameraData());
        camera.enabled = false;
        camera.nearClipPlane = Cam.DefaultFirstPersonNearClip;
        camera.allowHDR = true;
        camera.farClipPlane = 1800;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        camera.GetUniversalAdditionalCameraData().requiresColorOption = CameraOverrideOption.On;
        var image = new Texture2D(1376, 768, TextureFormat.RGB24, false);
        var target = RenderTexture.GetTemporary(image.width, image.height, 24,
            RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear);
        var preview = RenderTexture.GetTemporary(image.width, image.height, 0,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var poses = new Pose[ColiseumHoverBus.CarCount];
        float previousTimeScale = Time.timeScale;
        bool originalEyeEnabled = playerEye.enabled;
        var ownerView = rider.GetComponentInChildren<Cam>(true);
        bool originalControllerEnabled = ownerView && ownerView.enabled;
        try
        {
            // Photographic staging in the disposable Practice host. Retain native
            // lighting, gameplay camera rendering options and the installed city's geometry.
            Time.timeScale = 0;
            if (ownerView) ownerView.enabled = false;
            playerEye.enabled = false;
            for (int i = 0; i < poses.Length; i++)
                poses[i] = new Pose(bus.Car(i).position, bus.Car(i).rotation);

            // Before staging the photographs, sample the real coach where its own
            // clock carried it. Compare the same rendered pixels with and without its
            // meshes: a valid support ray alone cannot distinguish opaque alloy from glass.
            Vector3 standingEye = P(45, 190, 12 + Eye), look = P(225, 20, -26);
            Assert.IsTrue(Physics.Raycast(standingEye, Vector3.down, out var footing, Eye + 0.2f,
                Ground, QueryTriggerInteraction.Ignore) && Mathf.Abs(footing.point.y-12) < 0.1f,
                "The eye must be on the supported outer promenade.");
            void DrawWitness() => Shot(null, standingEye, look, Cam.DefaultFirstPersonFieldOfView);
            DrawWitness();
            Vector3 vp = camera.WorldToViewportPoint(liveCoach.TransformPoint(Vector3.up * ColiseumHoverBus.RoofHeight));
            Assert.IsTrue(vp.z > 0 && vp.x > 0.03f && vp.x < 0.97f && vp.y > 0.03f && vp.y < 0.97f,
                "Coach roof must be on screen at the ordinary first-person field of view.");
            int pixelX = Mathf.RoundToInt(vp.x * image.width) - 10;
            int pixelY = Mathf.RoundToInt(vp.y * image.height) - 2;
            Color[] aboard = image.GetPixels(pixelX, pixelY, 21, 5);
            Renderer[] cabin = Array.FindAll(liveCoach.GetComponentsInChildren<Renderer>(), part => part.enabled);
            try
            {
                foreach (var part in cabin) part.enabled = false;
                DrawWitness();
                Color[] behind = image.GetPixels(pixelX, pixelY, 21, 5);
                int changed = 0;
                for (int i = 0; i < aboard.Length; i++)
                    if ((aboard[i] - behind[i]).maxColorComponent > 0.012f ||
                        (behind[i] - aboard[i]).maxColorComponent > 0.012f) changed++;
                Assert.GreaterOrEqual(changed, 12, "At least twelve roof pixels must survive the actual city geometry.");
                Debug.Log($"[Coliseum visibility] Moving coach at the outer spoke: {changed}/{aboard.Length} roof-sample pixels visible from the standing eye.");
            }
            finally { foreach (var part in cabin) part.enabled = true; }

            for (int i = 0; i < poses.Length; i++)
            {
                Transform car = bus.Car(i);
                bool express = i >= ColiseumHoverBus.ExpressCar;
                float angle = express ? 0 : ColiseumHoverBus.AngleAt(i, 0);
                car.SetPositionAndRotation(express ? ColiseumHoverBus.ExpressPoint(i, 0) :
                    P(angle, ColiseumHoverBus.Radius, ColiseumHoverBus.DeckY),
                    express ? car.rotation : Quaternion.Euler(0, angle, 0));
            }
            Physics.SyncTransforms();
            void Shot(string name, Vector3 eye, Vector3 focus, float fov)
            {
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                camera.fieldOfView = fov;
                camera.aspect = image.width / (float)image.height;
                // The standard camera stack path updates URP's volume framework for
                // this pose, as in gameplay. SingleCameraRequest bypasses that step.
                var request = new RenderPipeline.StandardRequest { destination = target };
                Assert.IsTrue(RenderPipeline.SupportsRenderRequest(camera, request), "URP gameplay camera stack rendering");
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture previous = RenderTexture.active;
                try
                {
                    // Preserve pre-grading HDR exactly as the owner camera does; only
                    // quantize the already-tonemapped result when writing the PNG.
                    Graphics.Blit(target, preview);
                    RenderTexture.active = preview;
                    image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                    image.Apply();
                }
                finally { RenderTexture.active = previous; }
                if (name == null) return;
                string path = Path.Combine(directory, name + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log("[Coliseum capture] " + path);
            }
            Shot("01-oblique-overview", new Vector3(-37, 58, -264), new Vector3(-37, 20, -104), 48);
            Shot("02-outer-to-core", P(45, 190, 12 + Eye), P(225, 20, -26), Cam.DefaultFirstPersonFieldOfView);
            Shot("03-hover-bus", P(24, 112, -3), P(22.5f, 125, -6), 79);
            Shot("04-glass-atrium", new Vector3(-12, 12 + Eye, 208), new Vector3(5, 15.5f, 193), 82);
            Shot("05-vortex", P(138, 85, 17), new Vector3(0, -65, 0), 83);
            Shot("06-overhead-layout", new Vector3(0, 480, -0.3f), Vector3.zero, 64);
            Shot("07-high-oblique-overview", P(163, 164, 152), P(343, 55, -11), 78);
            yield return ProfileCityView(camera, installed.transform, directory);
        }
        finally
        {
            for (int i = 0; i < poses.Length; i++)
                bus.Car(i).SetPositionAndRotation(poses[i].position, poses[i].rotation);
            Physics.SyncTransforms();
            if (ownerView) ownerView.enabled = originalControllerEnabled;
            playerEye.enabled = originalEyeEnabled;
            Time.timeScale = previousTimeScale;
            Object.Destroy(camera.gameObject);
            Object.Destroy(image);
            RenderTexture.ReleaseTemporary(preview);
            RenderTexture.ReleaseTemporary(target);
        }
    }

    private static bool nativeSpawnCaptured;

    private static IEnumerator CaptureNativeSpawn(PlayerMovement owner)
    {
        if (nativeSpawnCaptured) yield break;
        Camera actualCamera = owner.GetComponentInChildren<Camera>(true);
        yield return Until(() => actualCamera && actualCamera.enabled && actualCamera.gameObject.activeInHierarchy &&
            Object.FindFirstObjectByType<BoundaryHUD>(), "The native owner camera and HUD must both be live", 8);
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Artifacts/ColiseumCaptures"));
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "08-practice-spawn.png");
        string pending = Path.Combine(directory, "spawn-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            // ScreenCapture runs at the end of the actual Game window render and
            // includes overlay canvases. An offscreen camera render omits the HUD.
            ScreenCapture.CaptureScreenshot(pending);
            yield return Until(() => PngFinished(pending), "Unity did not finish rendering the Practice Game view", 10);
            File.Copy(pending, target, true);
            nativeSpawnCaptured = true;
            Debug.Log("[Coliseum capture] Native Practice spawn with HUD: " + target);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
    }

    private static bool PngFinished(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length < 33) return false;
            stream.Seek(-8, SeekOrigin.End);
            return stream.ReadByte() == 'I' && stream.ReadByte() == 'E' &&
                stream.ReadByte() == 'N' && stream.ReadByte() == 'D';
        }
        catch (IOException) { return false; }
    }

    private static IEnumerator Until(Func<bool> ready, string message, float timeout)
    {
        double end = Time.realtimeSinceStartupAsDouble + timeout;
        while (!ready())
        {
            Assert.Less(Time.realtimeSinceStartupAsDouble, end, message);
            yield return null;
        }
    }

    public static IEnumerator MenuOpensWithoutLegacyFlash()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires rendered menu frames.");
        bool sawLegacyMenu = false;
        bool sawStyledMenu = false;

        void ObserveMenu()
        {
            Canvas menu = EZRunner.Main;
            if (!menu || !menu.isActiveAndEnabled) return;
            var panel = menu.transform.Find("Panel");
            if (panel != null && panel.TryGetComponent<Graphic>(out var graphic) && graphic.enabled)
                sawLegacyMenu = true;
            if (menu.transform.Find("EZ Space") != null)
                sawStyledMenu = true;
        }

        Canvas.willRenderCanvases += ObserveMenu;
        try
        {
            // A prior practice test can leave the persistent manager alive.
            // Reload the menu directly in that case, since Boot.Start only runs once.
            yield return SceneManager.LoadSceneAsync(GameManager.I ? "Menu" : "Boot");
            yield return Until(() => sawStyledMenu, "Styled menu never became visible", 30);
            Assert.IsFalse(sawLegacyMenu, "The legacy menu rendered before the styled menu.");
        }
        finally
        {
            Canvas.willRenderCanvases -= ObserveMenu;
        }
    }

    private static IEnumerator EnterPracticeMenu()
    {
        if (!GameManager.I)
        {
            yield return SceneManager.LoadSceneAsync("Boot");
            yield return Until(() =>
                SceneManager.GetActiveScene().name == "Menu" && GameManager.I &&
                GameManager.I.State == GameManager.GameState.Menu, "Boot did not reach Menu", 50);
        }
    }

    public static IEnumerator ResumeAfterTransportLoss()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires the graphical practice host.");
        yield return EnterPracticeMenu();
        var game = GameManager.I;
        var net = PurrNet.NetworkManager.main;
        void Pause(bool paused) => game.SendMessage("OnApplicationPause", paused, SendMessageOptions.DontRequireReceiver);
        void Resume()
        {
            Pause(false);
            game.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
        }
        bool InMenu() => SceneManager.GetActiveScene().name == "Menu" &&
            game.State == GameManager.GameState.Menu && !game.IsPracticeMode;

        // A failed connection can restore Boot even after the connection
        // routine has already reported a failure and reset its own state.
        Pause(true);
        yield return SceneManager.LoadSceneAsync("Boot");
        Resume();
        yield return Until(InMenu, "A second Boot never advanced to Menu", 8);
        Assert.AreSame(game, GameManager.I);

        // Lose the outbound connection before any server assigns a game scene.
        // A focus notification on the first frame must not cancel a new attempt.
        game.ConnectClientToServer("127.0.0.1", 49983);
        Resume();
        yield return Until(() => net.clientState == PurrNet.Transports.ConnectionState.Connecting,
            "Foreground callback cancelled a fresh connection", 3);
        Pause(true);
        net.StopClient();
        Resume();
        yield return Until(InMenu, "Interrupted connection kept the menu locked", 7);

        // Interrupt the paused opening, leaving only the local server alive.
        startedPractice = true;
        game.PlayCpuPractice();
        yield return Until(() => game.State == GameManager.GameState.Playing &&
            net.isHost && Time.timeScale == 0f, "Missing paused round startup", 30);
        Pause(true);
        net.StopClient();
        Resume();
        yield return Until(InMenu, "Interrupted opening did not release its host", 12);
        Assert.IsTrue(net.isOffline);
        Assert.AreEqual(1f, Time.timeScale);

        Pause(true);
        Resume();
        yield return StartHost(liveCombat: true);
        var firstRider = rider;
        var kit = GameObject.Find("Universal Base Kit").transform;
        var slice = kit.Find("Slice").GetComponent<AbilityReleaseButton>();
        var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) {pointerId=42};
        slice.OnPointerDown(pointer);
        Assert.IsTrue(slice.IsHolding);
        var look = rider.GetComponentInChildren<Cam>(true).swipe;
        look.OnPointerDown(pointer);
        look.SubmitLookDelta(Vector2.right * 50f);
        Pause(true);
        Assert.IsFalse(slice.IsHolding);
        Assert.AreEqual(Vector2.zero, look.LookDelta);
        slice.OnPointerUp(pointer);
        pointer.pointerId = 43;
        look.OnPointerDown(pointer);
        pointer.delta = Vector2.up * 3f;
        look.OnDrag(pointer);
        Assert.AreEqual(pointer.delta, look.ConsumeLookDelta());
        look.OnPointerUp(pointer);
        Resume();
        yield return null;
        Assert.IsTrue(net.isHost && rider && rider.isSpawned, "A healthy match must survive resume");

        // Let PurrNet run its real scene cleanup, without the normal Exit button.
        Pause(true);
        net.StopClient();
        net.StopServer();
        Resume();
        yield return Until(InMenu, "Transport cleanup left the client stranded on Boot", 12);
        Assert.AreSame(game, GameManager.I);
        Assert.AreEqual(1f, Time.timeScale);
        Assert.AreEqual(GameManager.MatchResult.None, game.lastMatchResult);
        Assert.IsTrue(net.isOffline);

        yield return StartHost(liveCombat: true);
        Assert.AreNotSame(firstRider, rider);
        Assert.AreEqual(2, Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None).Length);
    }

    public static IEnumerator OrbitEffectsAndMute()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires graphical audio playback.");
        yield return EnterPracticeMenu();
        yield return new WaitForSecondsRealtime(.8f);
        var music = Object.FindFirstObjectByType<EntropyMusic>().GetComponent<AudioSource>();
        bool oldMute = music.mute;
        float oldVolume = AudioListener.volume;
        var host = new GameObject("Transient loop owner", typeof(RectTransform));
        var manager = typeof(SfxManager);
        var ids = manager.Assembly.GetType("Fx", true);
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var cue = manager.GetMethod("Cue", flags);
        var at = manager.GetMethod("At", flags);
        var sustain = manager.GetMethod("Sustain", flags);
        var buttons = manager.GetMethod("BindButton", flags);
        var clips = Resources.LoadAll<AudioClip>("Boundary/OrbitFX");
        try
        {
            music.mute = true;
            AudioListener.volume = .2f;
            Assert.AreEqual((int)Enum.Parse(ids,"Count"), clips.Length);
            int loops = 0;
            foreach (var clip in clips)
            {
                Assert.AreEqual(1, clip.channels, clip.name);
                Assert.That(clip.length, Is.InRange(.035f, 4f), clip.name);
                var id = Enum.Parse(ids, clip.name);
                if (clip.name.EndsWith("Loop",StringComparison.Ordinal))
                {
                    var args = new object[] { null, host.transform, id, .15f, 30f, 1f };
                    sustain.Invoke(null, args);
                    var source = (AudioSource)args[0];
                    Assert.AreSame(clip, source.clip);
                    Assert.IsTrue(source.loop && source.isPlaying && !source.ignoreListenerVolume,clip.name);
                    args[3] = 0f;
                    sustain.Invoke(null, args);
                    Assert.IsFalse(source.isPlaying);
                    loops++;
                }
                else
                {
                    cue.Invoke(null,new object[]{id,.24f,1f});
                    var source = Array.Find(SfxManager.I.GetComponentsInChildren<AudioSource>(),
                        s => s.isPlaying && s.clip == clip);
                    Assert.IsNotNull(source,clip.name);
                    Assert.IsFalse(source.ignoreListenerVolume || source.loop,clip.name);
                    source.Stop();
                }
            }
            Debug.Log($"[OrbitFX] Played {clips.Length} clips including {loops} loops");
            yield return new WaitForSecondsRealtime(.25f);
            var button = host.AddComponent<Button>();
            host.name = "Back";
            buttons.Invoke(null,new object[]{button});
            buttons.Invoke(null,new object[]{button});
            button.onClick.Invoke();
            var voices = SfxManager.I.GetComponentsInChildren<AudioSource>();
            Assert.AreEqual(1,Array.FindAll(voices,s=>s.isPlaying && s.clip && s.clip.name=="Back").Length);
            object stone = Enum.Parse(ids,"Stone");
            at.Invoke(null,new object[]{stone,Vector3.one,.4f,24f,1f});
            var world = Array.Find(SfxManager.I.GetComponentsInChildren<AudioSource>(),
                s => s.isPlaying && s.clip && s.clip.name=="Stone");
            Assert.IsNotNull(world);
            Assert.AreEqual(1,world.spatialBlend);
            Assert.IsFalse(world.ignoreListenerVolume);
            world.Stop();
            AudioListener.volume = 0;
            yield return new WaitForSecondsRealtime(.12f);
            at.Invoke(null,new object[]{stone,Vector3.one,.4f,24f,1f});
            Assert.IsFalse(Array.Exists(SfxManager.I.GetComponentsInChildren<AudioSource>(),
                s => s.isPlaying && s.clip && s.clip.name=="Stone"));
            Assert.IsTrue(music.ignoreListenerVolume && music.isPlaying);
        }
        finally
        {
            AudioListener.volume = oldVolume;
            music.mute = oldMute;
            Object.Destroy(host);
        }
    }

    public static IEnumerator IndependentAudioSliders()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires graphical audio playback.");
        using var viewport = new PhoneViewport(1530,875);
        yield return EnterPracticeMenu();
        var soundtrack = Object.FindFirstObjectByType<EntropyMusic>().GetComponent<AudioSource>();
        Assert.IsTrue(soundtrack.ignoreListenerVolume);
        var oldEffects = PlayerPrefs.GetFloat("settings.effectsPercent", -1);
        var oldMusic = PlayerPrefs.GetFloat("settings.volumePercent", -1);
        var oldVolume = AudioListener.volume;
        var oldMute = soundtrack.mute;
        soundtrack.mute = true;
        var device = InputSystem.AddDevice<Touchscreen>();
        var settings = InputSystem.settings;
        var focus = settings.editorInputBehaviorInPlayMode;
        var background = settings.backgroundBehavior;
        try
        {
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            if (!device.enabled) InputSystem.EnableDevice(device);
            yield return TapMenu(device, "Canvas/MainMenu/OptionsButton");
            yield return Until(() => GameObject.Find("Canvas/OptionsMenu/EffectsSlider"), "Missing effects slider", 5);
            yield return new WaitForSecondsRealtime(.8f);
            var panel = GameObject.Find("Canvas/OptionsMenu").transform;
            var fx = panel.Find("EffectsSlider").GetComponent<Slider>();
            var music = panel.Find("Slider").GetComponent<Slider>();
            Assert.Greater(fx.transform.position.y, music.transform.position.y);
            Assert.IsTrue(fx.handleRect.GetComponent<Image>().enabled);
            Assert.IsTrue(music.handleRect.GetComponent<Image>().enabled);
            Assert.AreEqual(oldVolume, fx.value / 100f, .01f);
            var initialMusic = music.value;
            fx.value = 0;
            Assert.AreEqual(0, AudioListener.volume);
            Assert.AreEqual(initialMusic, music.value);
            yield return Tap(device, (RectTransform)fx.transform);
            Assert.That(fx.value, Is.InRange(48f, 52f));
            Assert.AreEqual(fx.value / 100f, AudioListener.volume, .001f);
            Assert.AreEqual(initialMusic, SettingsMenu.GetSavedVolume());
            fx.value = 37;
            music.value = 0;
            yield return new WaitForSecondsRealtime(.5f);
            Assert.AreEqual(0, soundtrack.volume);
            Assert.AreEqual(.37f, AudioListener.volume, .001f);
            Assert.AreEqual(37, PlayerPrefs.GetFloat("settings.effectsPercent"));
            Assert.AreEqual("37%", panel.Find("EffectsLabel/EZ Effects percent").GetComponent<TMPro.TMP_Text>().text);
            fx.value = 100;
            Assert.AreEqual(1, AudioListener.volume);
            Assert.AreEqual(0, music.value);
            music.value = initialMusic;
            fx.value = oldVolume * 100f;
            yield return TapMenu(device, "Canvas/OptionsMenu/BackButton");
            yield return Until(() => !panel.gameObject.activeInHierarchy, "Options did not close", 3);
        }
        finally
        {
            InputSystem.RemoveDevice(device);
            settings.editorInputBehaviorInPlayMode = focus;
            settings.backgroundBehavior = background;
            if (oldEffects < 0) PlayerPrefs.DeleteKey("settings.effectsPercent");
            else PlayerPrefs.SetFloat("settings.effectsPercent", oldEffects);
            if (oldMusic < 0) PlayerPrefs.DeleteKey("settings.volumePercent");
            else PlayerPrefs.SetFloat("settings.volumePercent", oldMusic);
            PlayerPrefs.Save();
            AudioListener.volume = oldVolume;
            if (soundtrack) soundtrack.mute = oldMute;
        }
    }

    public static IEnumerator MatchIntroMusic()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires graphical audio playback.");
        yield return EnterPracticeMenu();
        var menu = Object.FindFirstObjectByType<EntropyMusic>().GetComponent<AudioSource>();
        foreach (bool teams in new[] { false, true })
        foreach (bool rift in new[] { false, true })
        {
            Assert.IsTrue(menu.isPlaying);
            startedPractice = true;
            typeof(GameManager).GetMethod("PlayCpuMatch", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(GameManager.I, new object[] { rift, teams });
            yield return Until(() => GameObject.Find("Orbital duel"), "Missing match preview", 45);
            var preview = GameObject.Find("Orbital duel");
            var cues = preview.GetComponentsInChildren<AudioSource>();
            Assert.AreEqual(1, cues.Length);
            var cue = cues[0];
            Assert.AreSame(Resources.Load<AudioClip>(rift ? "Boundary/RiftRingsDuel" : "Boundary/DysonDuel"), cue.clip);
            Assert.AreEqual(4f, cue.clip.length, .01f);
            Assert.IsTrue(cue.ignoreListenerVolume);
            Assert.IsFalse(cue.loop);
            Assert.AreEqual(SettingsMenu.GetSavedVolume() / 100f, cue.volume, .01f);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.AreEqual(teams ? 4 : 2, preview.GetComponentsInChildren<SkinPreview3D>().Length);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(menu.isPlaying);
            Assert.IsTrue(cue.isPlaying);
            Assert.Greater(cue.timeSamples, 0);
            Debug.Log($"[Intro check] {cue.clip.name} teams={teams} samples={cue.timeSamples} volume={cue.volume}");
            yield return Until(() => Time.timeScale > 0f && !preview, "Preview did not end", 6);
            Assert.IsTrue(!cue);
            Assert.IsFalse(menu.isPlaying);
            yield return CleanUp();
            Assert.IsTrue(menu.isPlaying);
        }
    }

    private static IEnumerator StartHost(bool photograph = false, bool liveCombat = false, AbilityId[] tactical = null, bool autonomous=false, bool fromTouchMenu=false, bool tutorial=false, bool rift=false, bool teams=false, bool quickLesson=false)
    {
        if (Application.isBatchMode) Assert.Ignore("CPU Practice uses the graphical Boot → Menu → Game host.");
        yield return EnterPracticeMenu();
        if (tutorial && !GameObject.Find("Canvas/MainMenu"))
        {
            // A preceding test may have ended in code entry or on a result card.
            GameManager.I.ClearLastResult();
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return Until(() => GameObject.Find("Canvas/MainMenu"), "Home not restored", 8);
        }
        if (tactical != null)
        {
            LoadoutManager.I.Clear();
            foreach (AbilityId id in tactical) LoadoutManager.I.Toggle(id);
        }
        startedPractice = true;
        if (tutorial && (rift || quickLesson))
        {
            yield return Until(() => GameObject.Find("EZ Tutorial Entry/Tutorial"), "Home tutorial unavailable", 5);
            GameObject.Find("EZ Tutorial Entry/Tutorial").GetComponent<Button>().onClick.Invoke();
            GameObject.Find(rift ? "EZ First Match/Choices/Learn Rift" : "EZ First Match/Choices/Learn Dyson")
                .GetComponent<Button>().onClick.Invoke();
        }
        else if (tutorial)
        {
            PracticeModePanel.Show();
            Assert.IsNull(GameObject.Find("Practice Mode/Tutorial"), "Ordinary Practice must not show Tutorial");
            GameObject.Find("Practice Mode/Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            yield return Until(() => GameObject.Find("EZ Tutorial Entry/Tutorial"), "Home tutorial button did not appear", 5);
            var homeTutorial = GameObject.Find("EZ Tutorial Entry/Tutorial");
            Assert.NotNull(homeTutorial, "The Home tutorial entry was not installed");
            homeTutorial.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            GameObject.Find("EZ First Match/Choices/Menu tour").GetComponent<Button>().onClick.Invoke();
            Assert.NotNull(GameObject.Find("EZ Tutorial Walkthrough/Tutorial safe area/Escape Tutorial"));
            UnityEngine.UI.Button GuideButton(string path) => GameObject.Find(path)?.GetComponent<UnityEngine.UI.Button>();
            const string continueGuide = "EZ Tutorial Walkthrough/Tutorial safe area/Continue Tutorial";
            yield return Until(() => GuideButton("StartMenu/AbilitiesButton"), "Tutorial did not open Play", 4);
            GuideButton("StartMenu/AbilitiesButton").onClick.Invoke();
            yield return Until(() => GuideButton(continueGuide), "Missing base kit instruction", 4);
            GuideButton(continueGuide).onClick.Invoke();
            yield return null;
            GuideButton(continueGuide).onClick.Invoke();
            yield return null;
            var loadout = GameObject.Find("AbilitiesMenu/EZ Cosmic loadout");
            Assert.NotNull(loadout);
            var priorSelection = LoadoutManager.I.GetSelectedAbilities();
            try
            {
                var cards = loadout.transform.Find("Tactical abilities/Cards");
                LoadoutManager.I.Clear();
                cards.Find("Gravity Well").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                cards.Find("Charge").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                string order = loadout.transform.Find("Tactical selection").GetComponent<TMPro.TMP_Text>().text;
                StringAssert.Contains("1. Gravity Well", order);
                StringAssert.Contains("2. Charge", order);
            }
            finally
            {
                LoadoutManager.I.Clear();
                foreach (var id in priorSelection) LoadoutManager.I.Toggle(id);
            }
            GuideButton(continueGuide).onClick.Invoke();
            var back = System.Array.Find(GameObject.Find("AbilitiesMenu").GetComponentsInChildren<UnityEngine.UI.Button>(),
                button => button.name.IndexOf("back", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    button.name.IndexOf("close", System.StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.NotNull(back, "Missing loadout Back button");
            back.onClick.Invoke();
            yield return Until(() => GuideButton("StartMenu/ServerSelectorButton"), "Tutorial did not return to Play", 4);
            GuideButton("StartMenu/ServerSelectorButton").onClick.Invoke();
            yield return Until(() => GuideButton("MuiltiplayerMenu/PracticeButton"), "Tutorial did not open Servers", 4);
            GuideButton("MuiltiplayerMenu/PracticeButton").onClick.Invoke();
            yield return Until(() => GuideButton("Practice Mode/Tutorial"), "Missing Tutorial after Home entry", 4);
            var tutorialButton = GameObject.Find("Practice Mode/Tutorial");
            Assert.NotNull(tutorialButton, "Practice tutorial button is missing");
            tutorialButton.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        }
        else if (teams && autonomous && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BOUNDARY_CPU_MATRIX")))
        {
            typeof(GameManager).GetMethod("PlayCpuMatch", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(GameManager.I, new object[] {rift, true});
        }
        else if (rift || teams)
        {
            yield return Until(() => EZRunner.Main && EZRunner.Main.enabled,"Menu styling did not finish",8);
            var menu=(RectTransform)GameObject.Find("Canvas").transform.Find("MuiltiplayerMenu");
            foreach (Transform child in menu.parent)
                if (child.name == "MainMenu" || child.name == "StartMenu") child.gameObject.SetActive(false);
            menu.gameObject.SetActive(true);
            EZLayouts.Apply(menu);
            menu.Find(rift ? "Dyson" : "Grab").GetComponent<Button>().onClick.Invoke();
            menu.Find("PracticeButton").GetComponent<Button>().onClick.Invoke();
            var practice = GameObject.Find("Practice Mode").transform;
            Assert.IsNotNull(practice.Find("Playground"));
            Assert.IsNull(practice.Find("Random Match"));
            Assert.IsNull(practice.Find("Host 1v1"));
            Assert.IsNull(practice.Find("JOIN"));
            practice.Find(rift ? "Grab" : "Dyson").GetComponent<Button>().onClick.Invoke();
            if (teams)
            {
                Assert.IsTrue(GameObject.Find("Practice Mode/CPU").GetComponent<Button>().interactable);
                yield return new WaitForSecondsRealtime(.45f);
                var output=Path.Combine(Application.dataPath,"../Artifacts/ColiseumCaptures");
                Directory.CreateDirectory(output);
                ScreenCapture.CaptureScreenshot(Path.Combine(output,rift ? "rift-practice.png" : "dyson-practice.png"));
                yield return new WaitForEndOfFrame();
                yield return null;
                var settings = InputSystem.settings;
                var focus = settings.editorInputBehaviorInPlayMode;
                var background = settings.backgroundBehavior;
                var device = InputSystem.AddDevice<Touchscreen>();
                try
                {
                    settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    if (!device.enabled) InputSystem.EnableDevice(device);
                    yield return TapMenu(device,"Practice Mode/CPU 2v2");
                }
                finally
                {
                    InputSystem.RemoveDevice(device);
                    settings.editorInputBehaviorInPlayMode = focus;
                    settings.backgroundBehavior = background;
                }
            }
            else GameObject.Find("Practice Mode/CPU").GetComponent<Button>().onClick.Invoke();
        }
        else if (!fromTouchMenu) GameManager.I.PlayCpuPractice();
        if (teams)
        {
            yield return Until(() => GameObject.Find("Orbital duel"), "Missing team preview", 48);
            var preview = GameObject.Find("Orbital duel");
            Assert.AreEqual(0f, Time.timeScale);
            Assert.AreEqual(4, preview.GetComponentsInChildren<SkinPreview3D>().Length);
            var cues = preview.GetComponentsInChildren<AudioSource>();
            Assert.AreEqual(1, cues.Length);
            Assert.AreEqual(rift ? "RiftRingsDuel" : "DysonDuel", cues[0].clip.name);
            Assert.IsFalse(cues[0].loop);
            yield return Until(() => !preview, "Team preview did not close", 6);
        }
        PlayerMovement cpu = null;
        yield return Until(() =>
        {
            foreach (var fighter in Object.FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
            {
                if (!fighter.isSpawned || !fighter.isServer) continue;
                if (fighter.IsCpuControlled)
                {
                    cpu = fighter;
                    if (liveCombat && !autonomous && fighter.TryGetComponent<BoundaryCpuController>(out var brain)) brain.enabled=false;
                }
                else if (fighter.isOwner) rider = fighter;
            }
            return rider && cpu && GameManager.I.State == GameManager.GameState.Playing &&
                BoundaryMatchController.Instance && BoundaryMatchController.Instance.Phase == BoundaryPhase.OuterRing;
        }, "Two real players did not spawn on the Practice host", 48);
        Assert.That(Object.FindObjectsByType<ColiseumMap>(FindObjectsSortMode.None).Length, Is.EqualTo(1),
            "The Game scene must contain exactly one active coliseum");
        if (liveCombat && !autonomous)
        {
            foreach (var fighter in new[]{rider,cpu})
                typeof(PlayerAbilities).GetMethod("ResetOverthrowLife",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(fighter.GetComponent<PlayerAbilities>(),null);
            yield return new WaitForFixedUpdate();
        }
        yield return CaptureNativeSpawn(rider);
        if (liveCombat) yield break;
        // Extend this disposable director's outer act so
        // a competitive ring change cannot interrupt the physical ride measurements.
        var director = new SerializedObject(BoundaryMatchController.Instance);
        director.FindProperty("outerRingDuration").floatValue = 900;
        director.ApplyModifiedPropertiesWithoutUndo();
        foreach (var brain in Object.FindObjectsByType<BoundaryCpuController>(FindObjectsSortMode.None)) brain.enabled = false;
        var installedMap = Object.FindFirstObjectByType<ColiseumMap>();
        Assert.IsNotNull(installedMap, "The default Game scene must install the coliseum before spawning fighters");
        Assert.That(installedMap.GetComponent<BoundarySkyline>(), Is.Not.Null, "Map must use the normal skyline bootstrap");
        foreach (PlayerMovement fighter in new[] { rider, cpu })
        {
            Vector3 feet = fighter.GetComponent<Collider>().bounds.center;
            Assert.IsTrue(Physics.Raycast(feet + Vector3.up, Vector3.down, out var spawnFloor, 6,
                Ground, QueryTriggerInteraction.Ignore) && spawnFloor.transform.IsChildOf(installedMap.transform),
                "A native player spawn must have a coliseum deck directly below it");
            Vector3 recovery = BoundarySkyline.RecoveryLanding(fighter.transform.position);
            Assert.IsTrue(Physics.Raycast(recovery + Vector3.up, Vector3.down, out var recoveryFloor, 6,
                Ground, QueryTriggerInteraction.Ignore) && recoveryFloor.transform.IsChildOf(installedMap.transform),
                "The real recovery path must select a solid terrace");
        }
        capsule = rider.GetComponent<Collider>();
        playerEye = rider.GetComponentInChildren<Camera>(true);
        Assert.IsNotNull(playerEye);
        if (photograph) yield break;
        cpu.SetCpuInput(Vector3.zero, false);
        Place(cpu, P(200, 185, 12));
        rider.SetPracticeAutopilot(true);
        Place(rider, P(195, 185, 12));
        Assert.IsTrue(rider.IsPracticeAutopilot && rider.HasSimulationAuthority, "The owned player must be simulated by the local server");
        yield return new WaitForFixedUpdate();
    }

    private static Vector3 Feet => new Vector3(capsule.bounds.center.x, capsule.bounds.min.y, capsule.bounds.center.z);

    private static void Place(PlayerMovement movement, Vector3 foot)
    {
        movement.SetCpuInput(Vector3.zero, false);
        var body = movement.rb;
        Vector3 currentFeet = movement.TransitPhysicsFeet;
        body.position = movement.transform.position = body.position + (foot - currentFeet) + Vector3.up * 0.07f;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.WakeUp();
        Physics.SyncTransforms();
    }
}
#endif
