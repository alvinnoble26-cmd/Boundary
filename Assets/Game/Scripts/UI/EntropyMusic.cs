using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Local soundtrack that persists across scenes.</summary>
public sealed class EntropyMusic : MonoBehaviour
{
    private static EntropyMusic active;
    private AudioSource source;
    private float musicLevel;
    private static float duckUntil;
    internal static void DuckForReveal(float duration) => duckUntil = Mathf.Max(duckUntil,Time.unscaledTime+duration);

    internal static void SetVolumePercent(float percent)
    {
        if (active) active.musicLevel = Mathf.Clamp01(percent / 100f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
#if !UNITY_SERVER
        if (Application.isBatchMode ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
            System.Array.Exists(System.Environment.GetCommandLineArgs(), arg => arg == "-dedicatedServer") ||
            active != null) return;
        var host = new GameObject("Entropy Music");
        DontDestroyOnLoad(host);
        host.AddComponent<EntropyMusic>();
#endif
    }

    private void Awake()
    {
        if (active != null && active != this)
        {
            Destroy(gameObject);
            return;
        }
        active = this;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        musicLevel = SettingsMenu.GetSavedVolume() / 100f;
        source.volume = musicLevel;
        source.clip = Resources.Load<AudioClip>("Entropy Cinematic Intro");
        source.ignoreListenerPause = true;
        source.ignoreListenerVolume = true;
        source.loop = true;
        SceneManager.activeSceneChanged += OnSceneChanged;
        OnSceneChanged(default, SceneManager.GetActiveScene());
    }

    private void OnSceneChanged(Scene previous, Scene next)
    {
        if (next.name == "Game")
            source.Stop();
        else if (source.clip && !source.isPlaying)
        {
            if (previous.name == "Game") source.volume = 0;
            source.Play();
        }
    }

    internal static AudioSource PlayDuelCue(GameObject preview, bool rift)
    {
        if (!active) return null;
        var cue = preview.AddComponent<AudioSource>();
        cue.playOnAwake = false;
        cue.ignoreListenerPause = true;
        cue.ignoreListenerVolume = true;
        cue.spatialBlend = 0f;
        cue.volume = active.musicLevel;
        cue.clip = Resources.Load<AudioClip>(rift ? "Boundary/RiftRingsDuel" : "Boundary/DysonDuel");
        if (cue.clip) cue.Play();
        return cue;
    }

    private void Update()
    {
        if (source == null) return;
        float target = VictoryCinematic.DuckMusic ? 0f : Time.unscaledTime<duckUntil ? musicLevel*.17f : musicLevel;
        if (source.volume != target)
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 3f);
    }

    private void OnDestroy()
    {
        SceneManager.activeSceneChanged -= OnSceneChanged;
        if (active == this) active = null;
    }
}
