using UnityEngine;
using UnityEngine.Audio;

[DefaultExecutionOrder(-1000)]
public sealed class AudioSettingsInitializer : MonoBehaviour
{
    [SerializeField] private AudioMixer audioMixer;

    public static AudioMixerGroup Master { get; private set; }

    private void Awake()
    {
        if (audioMixer != null)
        {
            var groups = audioMixer.FindMatchingGroups("Master");
            if (groups.Length > 0) Master = groups[0];
            audioMixer.SetFloat("volume", SettingsMenu.VolumePercentToDecibels(SettingsMenu.GetSavedVolume()));
        }
    }
}
