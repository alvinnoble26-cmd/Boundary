using UnityEngine;

public sealed class ColiseumLightingSettings : ScriptableObject
{
    public const string ResourceKey = "Boundary/ColiseumLightingSettings";

    [Header("Exposure and bloom")]
    [Tooltip("Exposure adjustment in EV for cameras using the coliseum volume.")]
    [Range(-3f, 3f)] public float exposure = 0.8f;
    [Range(0f, 2f)] public float bloomIntensity = 0.22f;
    [Tooltip("Minimum brightness that contributes to the glow around signs and the accretion disk.")]
    [Range(0f, 3f)] public float bloomThreshold = 1.08f;
    [Range(0f, 1f)] public float bloomScatter = 0.48f;

    [Header("Character and sky lighting")]
    [Tooltip("Intensity of the cool directional fill on fighters and structures.")]
    [Range(0f, 2f)] public float silhouetteFill = 0.38f;
    [Tooltip("Brightness of stars against the twilight sky.")]
    [Range(0f, 2f)] public float starlight = 0.65f;
    [Tooltip("Strength of the violet dust band.")]
    [Range(0f, 1.5f)] public float nebula = 0.8f;

#if UNITY_EDITOR
    public int Revision { get; private set; }
    private void OnValidate() => Revision++;
#endif
}
