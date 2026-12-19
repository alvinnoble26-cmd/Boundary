using UnityEngine;

[CreateAssetMenu(menuName="Boundary/Alien City Lighting")]
public sealed class LanternCityLighting : ScriptableObject
{
    [InspectorName("Neon Emission"), Range(0.2f,5)] public float lanternEmission=2.6f;
    [InspectorName("City Window Glow"), Range(0.2f,3)] public float paperWarmth=1.1f;
    [InspectorName("Obsidian Fill"), Range(0,1)] public float timberFill=0.42f;
    [Range(0,1)] public float rimLight=0.35f;
    [Range(0.05f,0.5f)] public float glassOpacity=0.19f;
    [Range(0,2)] public float bloomIntensity=0.33f;
    [Range(0,3)] public float horizonGlow=1.25f;
    [Range(0,1)] public float distanceHaze=0.35f;
    public Color ambientFill=new Color(0.31f,0.37f,0.52f);
    public Color horizonColor=new Color(0.82f,0.34f,0.41f);
    [System.NonSerialized] public int revision;
    private void OnValidate() { revision++; }
}
