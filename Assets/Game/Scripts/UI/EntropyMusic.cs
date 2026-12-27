using UnityEngine;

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
        source.loop = true;
        if (source.clip != null) source.Play();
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
        if (active == this) active = null;
    }
}
