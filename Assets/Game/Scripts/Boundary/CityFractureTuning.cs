using UnityEngine;

[CreateAssetMenu(menuName="Boundary/City Fracture Tuning")]
public sealed class CityFractureTuning : ScriptableObject
{
    [Tooltip("Maximum simultaneously solid or telekinetic shards. All peers reserve 32 stable network slots.")]
    [Range(8,CityFractureRules.ChunkCap)] public int activePlatforms=32;
    [Tooltip("Scale the energy needed to cut through a hull panel.")]
    [Range(0.75f,1.4f)] public float hullResistance=1;
    [Tooltip("Scale the initial throw velocity before stasis damping takes over.")]
    [Range(0.45f,1.8f)] public float ejectionSpeed=1;
    [Range(30,90)] public float barrageSpeed=62;
    [Range(5,8)] public float shortestBlackout=5;
    [Range(5,8)] public float longestBlackout=8;
}
