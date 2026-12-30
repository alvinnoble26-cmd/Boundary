using UnityEngine;
using UnityEngine.UI;

// Resource names are shared with the audio import and PlayMode checks.
internal enum Fx
{
    Tap,
    Back,
    Open,
    On,
    Off,
    Grab,
    Drop,
    Reset,
    Confirm,
    Reject,
    Pending,
    Caution,
    Equip,
    Remove,
    Page,
    Guide,
    Lesson,
    Dyson,
    Rift,
    Pair,
    Found,
    Fallback,
    Join,
    Leave,
    Ready,
    Stone,
    Metal,
    Hull,
    Glass,
    Land,
    Skid,
    CurrentLoop,
    WindLoop,
    StationLoop,
    TowerLoop,
    MachineryLoop,
    PullLoop,
    Bounds,
    Safe,
    CoachLoop,
    ExpressLoop,
    Dock,
    Depart,
    LiftLoop,
    Floor,
    RailReady,
    RailLoss,
    Capture,
    GlideLoop,
    Release,
    Launch,
    RushLoop,
    Hook,
    Miss,
    BladeReady,
    Assist,
    AllyDown,
    EnemyDown,
    Rescue,
    Shield,
    Groan,
    Tear,
    HoldLoop,
    GatherLoop,
    Debris,
    BeamLoop,
    ZoneLoop,
    Expire,
    Spring,
    Block,
    Cross,
    Anchor,
    Start,
    Spawn,
    Possess,
    Opponent,
    Fumble,
    Full,
    Catch,
    Bounce,
    Score,
    Concede,
    Point,
    Sudden,
    Beacon,
    RivalRing,
    TeamRing,
    Cluster,
    Drain,
    Recover,
    Lead,
    Behind,
    Tie,
    Win,
    Loss,
    Visor,
    Shell,
    Blade,
    Ignition,
    Valve,
    Fold,
    Wing,
    Clasp,
    Cable,
    Nova,
    Solar,
    Tidal,
    Ember,
    NovaEpic,
    SolarEpic,
    Swatch,
    Spin,
    Browse,
    End,
    Chapter,
    Daily,
    Ignite,
    Orbit,
    Return,
    Seal,
    TensionLoop, DashStop, DashTail, Denied, Unavailable, Empty, HullStrain, Dampen,
    NovaSpin, NovaSettle, EmberLeap, EmberLand,
    Reassembly,
    InductionCharge, InductionLift,
    Count
}

public partial class SfxManager
{
    private readonly AudioClip[] effects = new AudioClip[(int)Fx.Count];
    private readonly float[] availableAt = new float[(int)Fx.Count];
    private readonly AudioSource[] voices = new AudioSource[24];
    private int nextVoice;

    internal static bool Audible => I && I.isActiveAndEnabled && !Application.isBatchMode &&
        AudioListener.volume > 0f;

    internal static AudioClip Clip(Fx id) => I && !Application.isBatchMode ? I.Effect(id) : null;

    private AudioClip Effect(Fx id)
    {
        int i = (int)id;
        if (!effects[i]) effects[i] = Resources.Load<AudioClip>("Boundary/OrbitFX/" + id);
        return effects[i];
    }

    private void StopArenaSounds()
    {
        if (source) source.Stop();
        foreach (var voice in voices) if (voice) voice.Stop();
        System.Array.Clear(availableAt, 0, availableAt.Length);
        if (voidLoopSource) voidLoopSource.Stop();
    }

    internal static void Cue(Fx id, float gain = .39f, float pitch = 1f) =>
        Emit(id, Vector3.zero, gain, 0, pitch);

    internal static void At(Fx id, Vector3 point, float gain = .44f, float range = 38f, float pitch = 1f) =>
        Emit(id, point, gain, range, pitch);

    private static void Emit(Fx id, Vector3 point, float gain, float range, float pitch)
    {
        if (!Audible || gain <= 0) return;
        int i = (int)id;
        if (Time.unscaledTime < I.availableAt[i]) return;
        var clip = I.Effect(id);
        if (!clip) return;
        I.availableAt[i] = Time.unscaledTime + (id == Fx.Groan ? .75f : id == Fx.Debris ? .27f : range > 0 ? .038f : .075f);
        // Reuse idle voices. Keep the last four available for non-spatial feedback.
        int count = range > 0 ? I.voices.Length - 4 : I.voices.Length;
        for (int j = 0; j < count; j++)
        {
            int index = (I.nextVoice + j) % count;
            var voice = I.voices[index];
            if (voice && voice.isPlaying) continue;
            if (!voice)
            {
                voice = I.voices[index] = NewVoice(I.transform, false);
            }
            I.nextVoice = (index + 1) % count;
            voice.transform.position = point;
            voice.spatialBlend = range > 0 ? 1 : 0;
            voice.maxDistance = Mathf.Max(6, range);
            voice.priority = range > 0 ? 145 : 80;
            voice.pitch = pitch;
            voice.volume = gain;
            voice.clip = clip;
            voice.Play();
            return;
        }
    }

    private static AudioSource NewVoice(Transform owner, bool loop)
    {
        var host = new GameObject(loop ? "Ambient SFX" : "Event SFX");
        host.transform.SetParent(owner, false);
        var voice = host.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.loop = loop;
        voice.dopplerLevel = 0;
        voice.rolloffMode = AudioRolloffMode.Linear;
        voice.minDistance = 4;
        voice.outputAudioMixerGroup = AudioSettingsInitializer.Master;
        return voice;
    }

    // The landing site can move during the scan, and multiple fighters can rebuild at once.
    internal static void PlayReassembly(ref AudioSource voice, Transform pod, float remaining)
    {
        if (!Audible || remaining <= 0f) return;
        var clip = Clip(Fx.Reassembly);
        if (!clip) return;
        if (!voice)
        {
            voice = NewVoice(pod, false);
            voice.clip = clip;
            voice.spatialBlend = 1f;
            voice.maxDistance = 34f;
            voice.volume = .56f;
        }
        // Join an in-progress scan at its current height instead of playing past release.
        voice.time = Mathf.Max(0f, clip.length - remaining);
        voice.Play();
    }

    // Use one spatial voice for the two phases so the rising tone ends on liftoff.
    internal static void PlayInduction(ref AudioSource voice, Transform car, Fx id, float elapsed)
    {
        if (!Audible) return;
        var clip = Clip(id);
        if (!clip || elapsed >= clip.length) return;
        if (!voice)
        {
            voice = NewVoice(car, false);
            voice.spatialBlend = 1f;
            voice.maxDistance = 48f;
        }
        if (voice.clip == clip && voice.isPlaying)
        {
            if (Mathf.Abs(voice.time - elapsed) > .12f) voice.time = elapsed;
            return;
        }
        voice.clip = clip;
        voice.volume = id == Fx.InductionCharge ? .39f : .52f;
        voice.time = elapsed < .05f ? 0 : elapsed;
        voice.Play();
    }

    // A sustained sound lives with its presentation object. It cannot outlive
    // the scene, even when the persistent menu audio survives a rematch.
    internal static void Sustain(ref AudioSource voice, Transform owner, Fx id, float gain,
        float range = 0, float pitch = 1f)
    {
        if (!Audible || gain <= 0 || !owner || !owner.gameObject.activeInHierarchy)
        {
            if (voice && voice.isPlaying) voice.Stop();
            return;
        }
        if (!voice)
        {
            voice = NewVoice(owner, true);
            voice.priority = 190;
            voice.spatialBlend = range > 0 ? 1 : 0;
            voice.maxDistance = Mathf.Max(6, range);
        }
        var clip = I.Effect(id);
        if (voice.clip != clip) { voice.Stop(); voice.clip = clip; }
        voice.pitch = pitch;
        voice.volume = gain;
        if (clip && !voice.isPlaying) voice.Play();
    }

    internal static void BindButton(Button button)
    {
        if (button.GetComponentInParent<AscentPanel>(true) || button.GetComponent<SkinShopUI>() ||
            button.transform.parent && button.transform.parent.name == "Cards") return;
        string key = button.name;
        // These either forward to another Button or have acceptance/state cues.
        switch (key)
        {
            case "Damage Screen Shake Checkbox": case "ScreenFlashesButton":
            case "Dyson": case "Grab": case "Random Match": case "Team Match":
            case "Host 1v1": case "Host 2v2": case "CPU": case "CPU 2v2":
            case "PlayAgainButton": case "PlayAgainButton (1)":
            case "Playground": case "SaveButton": case "RestorePurchases":
                return;
        }
        UnityEngine.Events.UnityAction play = key switch
        {
            "CancelButton" or "Escape Tutorial" => BackClick,
            "Move barButton" => MoveClick,
            "ResetButton" => ResetClick,
            "DeleteAccount" => WarnClick,
            "CopyCodeButton" => ConfirmClick,
            "HOST" or "PlayButton" or "Play now" or "Menu tour" or "Learn Dyson" or "Learn Rift" => OpenClick,
            "Continue Tutorial" => GuideClick,
            "Ability Information Button" or "OtherInformationButton" => PageClick,
            _ => key.StartsWith("Back", System.StringComparison.Ordinal) ? BackClick : PlayAscentClick
        };
        button.onClick.RemoveListener(play);
        button.onClick.AddListener(play);
    }

    private static void BackClick() => Cue(Fx.Back);
    private static void MoveClick() => Cue(Fx.Drop);
    private static void ResetClick() => Cue(Fx.Reset);
    private static void WarnClick() => Cue(Fx.Caution);
    private static void ConfirmClick() => Cue(Fx.Confirm);
    private static void OpenClick() => Cue(Fx.Open);
    private static void GuideClick() => Cue(Fx.Guide);
    private static void PageClick() => Cue(Fx.Page);
}
