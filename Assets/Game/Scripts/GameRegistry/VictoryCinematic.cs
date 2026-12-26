using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Client-side victory shot photographed in the current arena.</summary>
internal sealed class VictoryCinematic : MonoBehaviour
{
    private static VictoryCinematic active;
    private readonly Shot left = new Shot();
    private Shot right;
    private Canvas canvas;
    private Image black, divider;
    private float duration;
    private double started, reveal;
    private bool changingScene;
    private string resultScene;
    internal static bool BlocksMatchInput => active && !active.changingScene;
    internal static bool DuckMusic => BlocksMatchInput;
    internal bool ReadyForResults { get; private set; }
    internal bool Played { get; private set; }

    internal static string AccentPath(string skin) => skin switch
    {
        "beard" => "Boundary/VictoryGlint", "turtle" => "Boundary/VictoryLanding",
        "sun_ducker" => "Boundary/VictoryBlade", "stripes" => "Boundary/VictoryNova",
        "burponaut" => "Boundary/VictoryBurponaut", "flipshred" => "Boundary/VictoryFlipshred",
        "solmolt" => "Boundary/VictorySolmolt", _ => null
    };

    internal static string SkinFor(BoundaryPlayerState winner)
    {
        string skin = winner && winner.TryGetComponent(out PlayerAbilities abilities) ? abilities.EquippedSkinId : null;
        return AccentPath(skin) != null ? skin : "beard";
    }

    internal static VictoryCinematic TryBegin(Transform owner, string skin, string menuScene = "Menu",
        Transform winner = null, BoundaryPlayerState teammate = null)
    {
        if (active || AccentPath(skin)==null) return null;
        if (!winner)
        {
            var survivor = BoundaryPlayerState.LocalHuman(SceneManager.GetActiveScene());
            if (!survivor) return null;
            winner = survivor.transform;
        }
        var root = new GameObject("Victory Cinematic");
        root.transform.SetParent(owner,false);
        var film = root.AddComponent<VictoryCinematic>();
        try
        {
            active = film;
            film.Initialize(skin,winner,menuScene,teammate);
            return film;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Victory] Could not start " + skin + ": " + e.Message);
            film.Cancel();
            return null;
        }
    }

    private void Initialize(string skin,Transform winner,string menuScene,BoundaryPlayerState teammate)
    {
        resultScene = menuScene;
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        gameObject.AddComponent<GraphicRaycaster>();
        int width = Mathf.Clamp(Screen.width, 2, 1600);
        int height = Mathf.Max(1, Mathf.RoundToInt(width * (float)Screen.height / Mathf.Max(1, Screen.width)));
        left.Initialize(transform, skin, winner, width, height, teammate ? -1 : 0);
        duration = left.Duration;
        if (teammate)
        {
            right = new Shot();
            right.Initialize(transform, SkinFor(teammate), teammate.transform, width, height, 1);
            duration = Mathf.Max(duration, right.Duration);
            divider = Layer<Image>("Team divider",transform);
            divider.color = teammate.Seat > 0 ? new Color(.2f,.91f,1f) : new Color(1f,.53f,.17f);
            divider.rectTransform.anchorMin = new Vector2(.5f,0);
            divider.rectTransform.anchorMax = new Vector2(.5f,1);
            divider.rectTransform.sizeDelta = new Vector2(Mathf.Max(2f, Screen.width / 540f),0);
        }
        black = Layer<Image>("Fade",transform);
        black.color = Color.clear;
        SceneManager.sceneLoaded += SceneLoaded;
        started = Time.realtimeSinceStartupAsDouble;
        Played = true;
        Debug.Log("[Victory] Playing "+skin+(teammate ? " and "+SkinFor(teammate) : "")+" in arena");
    }

    private static T Layer<T>(string label,Transform parent) where T:Graphic
    {
        var node = new GameObject(label,typeof(RectTransform),typeof(T));
        var rect = (RectTransform)node.transform;
        rect.SetParent(parent,false);
        rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        return node.GetComponent<T>();
    }

    private void Update()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (changingScene)
        {
            float fade = Mathf.Clamp01((float)(now-reveal)/.3f);
            black.color = new Color(0,0,0,1-fade);
            if (fade>=1) Cancel();
            return;
        }
        if (ReadyForResults) return;
        float t = (float)(now-started);
        left.Advance(t);
        right?.Advance(t);
        black.color = new Color(0,0,0,Mathf.InverseLerp(duration-.3f,duration,t));
        ReadyForResults = t>=duration;
        if (ReadyForResults) StopRendering();
    }

    private void SceneLoaded(Scene scene,LoadSceneMode mode)
    {
        if (mode!=LoadSceneMode.Single) return;
        if (scene.name!=resultScene) { Cancel(); return; }
        changingScene = true;
        reveal = Time.realtimeSinceStartupAsDouble;
        StopRendering();
    }

    private void StopRendering()
    {
        left.Stop();
        right?.Stop();
        if (divider) divider.enabled = false;
    }

    internal void Cancel()
    {
        if (active==this) active=null;
        if (canvas) canvas.enabled=false;
        StopRendering();
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        if (active==this) active=null;
        left.Release();
        right?.Release();
    }

    // An independent camera target and animation per winner, driven by the
    // same clock. The shorter performance holds its final pose until the fade.
    private sealed class Shot
    {
        private RenderTexture texture;
        private StripesVictoryFlight flight;
        private ArenaVictoryPose pose;
        private CharacterVictoryScene characterScene;
        private Camera[] cameras;
        private RawImage picture;
        private AudioSource audioSource;
        private AudioClip accent, windup, impactLayer;
        private float accentAt;
        private bool sounded, woundUp, finished;
        private Renderer[] originals;
        private bool[] previousVisibility;
        internal float Duration { get; private set; }

        internal void Initialize(Transform canvas, string skin, Transform winner, int width, int height, int side)
        {
            GameObject root = canvas.gameObject;
            if (side != 0)
            {
                width /= 2;
                root = new GameObject(side < 0 ? "Left winner" : "Right winner");
                root.transform.SetParent(canvas,false);
            }
            texture = new RenderTexture(width,height,24) { name = skin+" arena victory" };
            if (!texture.Create()) throw new System.InvalidOperationException("Cannot allocate camera target");
            picture = Layer<RawImage>("Live arena",canvas);
            picture.texture = texture;
            if (side < 0) picture.rectTransform.anchorMax = new Vector2(.5f,1);
            if (side > 0) picture.rectTransform.anchorMin = new Vector2(.5f,0);
            Duration = 3.55f;
            accentAt = skin=="beard" ? 1.46f : 1.95f;
            bool rewardPose = winner.TryGetComponent<AscentAppearance>(out var appearance) && appearance.Pose>0;
            if (!rewardPose && CharacterVictoryScene.Duration(skin)>0)
            {
                characterScene = root.AddComponent<CharacterVictoryScene>();
                characterScene.Initialize(skin,winner,texture,picture);
                Duration = CharacterVictoryScene.Duration(skin);
            }
            else if (!rewardPose && skin=="stripes")
            {
                flight = root.AddComponent<StripesVictoryFlight>();
                var match = BoundaryMatchController.Instance;
                flight.Initialize(winner,match && match.Stars.active ? match.Stars.ship : winner.position,texture);
                Duration = StripesVictoryFlight.Duration;
                accentAt = 3.48f;
            }
            else
            {
                pose = root.AddComponent<ArenaVictoryPose>();
                pose.Initialize(skin,winner,texture,side);
            }
            cameras = root.GetComponentsInChildren<Camera>();
            if (side != 0)
            {
                // The two sets can occupy the same world position, including two
                // identical skins. Isolate only their local props, never the arena.
                const int leftLayer = 29, rightLayer = 30;
                foreach (var part in root.GetComponentsInChildren<Renderer>(true))
                    part.gameObject.layer = side < 0 ? leftLayer : rightLayer;
                foreach (var lens in cameras)
                {
                    lens.cullingMask &= ~(1 << (side < 0 ? rightLayer : leftLayer));
                    lens.aspect = (float)width/height;
                    if (!characterScene || (lens.clearFlags == CameraClearFlags.SolidColor && skin != "solmolt"))
                    {
                        float minAspect = flight ? 1.45f : skin == "flipshred" ? 1.25f : 1f;
                        float scale = Mathf.Max(1, minAspect / lens.aspect);
                        lens.fieldOfView = 2 * Mathf.Atan(Mathf.Tan(lens.fieldOfView * Mathf.Deg2Rad * .5f) * scale) * Mathf.Rad2Deg;
                    }
                }
            }
            originals = winner.GetComponentsInChildren<Renderer>();
            previousVisibility = new bool[originals.Length];
            for (int i=0;i<originals.Length;i++)
            {
                previousVisibility[i] = originals[i].forceRenderingOff;
                originals[i].forceRenderingOff = true;
            }
            audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0;
            audioSource.ignoreListenerPause = true;
            audioSource.volume = Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f);
            if (side != 0)
            {
                audioSource.panStereo = side * .45f;
                audioSource.volume *= .5f;
            }
            accent = Resources.Load<AudioClip>(AccentPath(skin));
            if (characterScene)
            {
                // These three tracks contain the complete, frame-timed foley including pauses.
                woundUp = sounded = true;
                if (accent) audioSource.PlayOneShot(accent);
            }
            else
            {
                var bank = ColiseumAudio.Bank;
                if (bank)
                {
                    windup = skin switch {
                        "turtle" => bank.platformBank, "sun_ducker" => bank.sliceSwing,
                        "stripes" => bank.jetCharge, _ => bank.echoActivate
                    };
                    impactLayer = skin switch {
                        "turtle" => bank.debrisImpact, "sun_ducker" => bank.structureShatter,
                        "stripes" => bank.dwarfCollapse, _ => bank.echoExpire
                    };
                }
                var intake = Resources.Load<AudioClip>("Boundary/SolarBlaster/Intake");
                if (intake) audioSource.PlayOneShot(intake,.62f);
            }
        }

        internal void Advance(float elapsed)
        {
            if (finished) return;
            float t = Mathf.Min(elapsed,Duration);
            finished = elapsed >= Duration;
            if (characterScene) characterScene.Pose(t);
            else if (flight) flight.Pose(t);
            else if (pose) pose.Pose(t);
            if (!woundUp && t >= .5f)
            {
                woundUp = true;
                if (windup) audioSource.PlayOneShot(windup, .55f);
            }
            if (!sounded && t>=accentAt)
            {
                sounded = true;
                if (accent) audioSource.PlayOneShot(accent);
                if (impactLayer) audioSource.PlayOneShot(impactLayer, .48f);
            }
        }

        internal void Stop()
        {
            if (picture) picture.enabled = false;
            if (cameras != null)
                foreach (var lens in cameras) if (lens) lens.enabled = false;
        }

        internal void Release()
        {
            if (originals != null)
                for (int i=0; i<originals.Length; i++)
                    if (originals[i]) originals[i].forceRenderingOff = previousVisibility[i];
            if (texture) Destroy(texture);
        }
    }
}
