using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Client-side victory shot photographed in the current arena.</summary>
internal sealed class VictoryCinematic : MonoBehaviour
{
    private static VictoryCinematic active;
    private RenderTexture texture;
    private StripesVictoryFlight flight;
    private ArenaVictoryPose pose;
    private Canvas canvas;
    private RawImage picture;
    private Image black;
    private AudioSource audioSource;
    private AudioClip accent, windup, impactLayer;
    private float accentAt, duration;
    private double started, reveal;
    private bool changingScene, sounded, woundUp;
    private string resultScene;
    private Renderer[] originals;
    private bool[] previousVisibility;
    internal static bool BlocksMatchInput => active && !active.changingScene;
    internal static bool DuckMusic => BlocksMatchInput;
    internal bool ReadyForResults { get; private set; }
    internal bool Played { get; private set; }

    internal static string AccentPath(string skin) => skin switch
    {
        "beard" => "Boundary/VictoryGlint", "turtle" => "Boundary/VictoryLanding",
        "sun_ducker" => "Boundary/VictoryBlade", "stripes" => "Boundary/VictoryNova", _ => null
    };

    internal static VictoryCinematic TryBegin(Transform owner,string skin,string menuScene = "Menu",Transform winner = null)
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
            film.Initialize(skin,winner,menuScene);
            return film;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Victory] Could not start " + skin + ": " + e.Message);
            film.Cancel();
            return null;
        }
    }

    private void Initialize(string skin,Transform winner,string menuScene)
    {
        resultScene = menuScene;
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        gameObject.AddComponent<GraphicRaycaster>();
        texture = new RenderTexture(Mathf.Min(Screen.width,1600),Mathf.Max(1,Mathf.RoundToInt(Mathf.Min(Screen.width,1600)*(float)Screen.height/Screen.width)),24)
            { name = skin+" arena victory" };
        if (!texture.Create()) throw new System.InvalidOperationException("Cannot allocate camera target");
        picture = Layer<RawImage>("Live arena",transform);
        picture.texture = texture;
        black = Layer<Image>("Fade",transform);
        black.color = Color.clear;
        duration = 3.55f;
        accentAt = skin=="beard" ? 1.46f : 1.95f;
        if (skin=="stripes")
        {
            flight = gameObject.AddComponent<StripesVictoryFlight>();
            var match = BoundaryMatchController.Instance;
            flight.Initialize(winner,match && match.Stars.active ? match.Stars.ship : winner.position,texture);
            duration = StripesVictoryFlight.Duration;
            accentAt = 3.48f;
        }
        else
        {
            pose = gameObject.AddComponent<ArenaVictoryPose>();
            pose.Initialize(skin,winner,texture);
        }
        originals = winner.GetComponentsInChildren<Renderer>();
        previousVisibility = new bool[originals.Length];
        for (int i=0;i<originals.Length;i++)
        {
            previousVisibility[i] = originals[i].forceRenderingOff;
            originals[i].forceRenderingOff = true;
        }
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0;
        audioSource.ignoreListenerPause = true;
        audioSource.volume = Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f);
        accent = Resources.Load<AudioClip>(AccentPath(skin));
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
        SceneManager.sceneLoaded += SceneLoaded;
        started = Time.realtimeSinceStartupAsDouble;
        Played = true;
        Debug.Log("[Victory] Playing "+skin+" in arena");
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
        if (flight) flight.Pose(t); else if (pose) pose.Pose(t);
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
        black.color = new Color(0,0,0,Mathf.InverseLerp(duration-.3f,duration,t));
        ReadyForResults = t>=duration;
    }

    private void SceneLoaded(Scene scene,LoadSceneMode mode)
    {
        if (mode!=LoadSceneMode.Single) return;
        if (scene.name!=resultScene) { Cancel(); return; }
        changingScene = true;
        reveal = Time.realtimeSinceStartupAsDouble;
        picture.enabled = false;
        var lens = GetComponentInChildren<Camera>();
        if (lens) lens.enabled = false;
    }

    internal void Cancel()
    {
        if (active==this) active=null;
        if (canvas) canvas.enabled=false;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        if (active==this) active=null;
        if (originals!=null)
            for (int i=0;i<originals.Length;i++)
                if (originals[i]) originals[i].forceRenderingOff=previousVisibility[i];
        if (texture) Destroy(texture);
    }
}
