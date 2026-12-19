#ifndef VOID_FLAGSHIP_SINGULARITY_RIM
#define VOID_FLAGSHIP_SINGULARITY_RIM
half3 SingularityRim(half3 normal, half rim, float3 worldPosition)
{
    half facing = saturate(dot(normal, normalize(float3(0, -93, 0) - worldPosition)));
    return lerp(half3(.12,.023,.23), half3(.30,.12,.035), rim) * facing * (.10h + .55h*rim);
}
#endif
