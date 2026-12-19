using UnityEngine;

public sealed class ColiseumAudio : ScriptableObject
{
    private static ColiseumAudio bank;
    public static ColiseumAudio Bank => bank ? bank : bank = Resources.Load<ColiseumAudio>("ColiseumAudio");

    public AudioClip jetCharge, jetImpact, polePlant, poleSurge, dwarfCollapse;

    public AudioClip structureShatter, debrisScatter, debrisImpact;

    public AudioClip echoActivate, echoRecall, echoExpire, wormholeArrival, sliceSwing, gravityWellRelease;

    public AudioClip platformBank, dysonScore;

    internal static AudioSource FieldCue(string cue, Vector3 point, Transform parent = null)
    {
        var source = Play(Resources.Load<AudioClip>("Boundary/"+cue), point, .95f, parent);
        // Long-range casts still need an audible cue at the caster's position.
        if (source) source.spatialBlend = .55f;
        return source;
    }

    internal static AudioSource PrepareGravityWellCharge(GameObject emitter)
    {
        var audio = Bank;
        if (!audio) return null;
        AudioClip clip = audio.jetCharge ? audio.jetCharge : audio.gravityWellRelease;
        if (!clip) return null;
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 65f;
        source.clip = clip;
        source.loop = true;
        return source;
    }

    internal static AudioSource PrepareDysonAbsorption(GameObject emitter)
    {
        var audio = Bank;
        if (!audio || !audio.dysonScore || Application.isBatchMode) return null;
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = audio.dysonScore;
        source.spatialBlend = .35f;
        source.dopplerLevel = 0f;
        source.minDistance = 30f;
        source.maxDistance = 360f;
        source.pitch = .78f;
        return source;
    }

    internal static void PlayDysonAbsorption(AudioSource source, Vector3 core)
    {
        if (!source) return;
        source.transform.position = core;
        source.volume = .9f * Mathf.Clamp01(SettingsMenu.GetSavedVolume() / 100f);
        source.Play();
    }

#if UNITY_EDITOR
    public static event System.Action<AudioSource> EditorPlayed;
#endif

    public static AudioSource Play(AudioClip clip, Vector3 position, float gain, Transform parent)
    {
        if (!clip || Application.isBatchMode) return null;
        var emitter = new GameObject(clip.name);
        emitter.transform.SetParent(parent, true);
        emitter.transform.position = position;
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 5f;
        source.maxDistance = 85f;
        source.volume = gain * Mathf.Clamp01(SettingsMenu.GetSavedVolume() / 100f);
        source.clip = clip;
        source.Play();
#if UNITY_EDITOR
        EditorPlayed?.Invoke(source);
#endif
        Destroy(emitter, clip.length + 0.1f);
        return source;
    }
}
