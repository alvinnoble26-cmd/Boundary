using UnityEngine;
using PurrNet.Packing;

// Preserve existing impact codes. Values 2 and 7 belonged to retired playtest casts.
public enum CityImpactKind { Bullseye = 0, Slice = 1, Charge = 3, Hollow, Attract, Repel, Spider = 8, Slam, SoulBreak, Jet, Dwarf }
public enum CityChunkMotion : byte { Stasis, Shield, Barrage }

public struct CityPanelState : IPackedAuto
{
    public float strain;
    public Vector3 impulse;
    public double changedAt;
    public bool broken;
}

public struct CityChunkState : IPackedAuto
{
    public CityChunkMotion motion;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    public CityImpactKind impact;
#endif
    public Vector3 origin, velocity, size, aim;
    public Quaternion rotation;
    public double startedAt;
    public int seed;
    public PurrNet.NetworkID fighterId;
    [PurrNet.DontPack] public BoundaryPlayerState fighter;
}

// All poses are sampled analytically from a server-issued impulse and synchronized time.
// A headless server and a client at a different frame rate therefore get the same platform.
public static class CityFractureRules
{
    public const float JetColumnHeight=60f;
    public const float JetRadius = 9.25f;

    public static bool IsInsideJetRadius(Vector3 offset) =>
        offset.x * offset.x + offset.z * offset.z <= JetRadius * JetRadius;
    public const float ResidueSeconds=32f;
    public static bool SupportsFighter(Vector3 size) =>
        (size.x>=1.15f && size.z>=1.15f) || (size.x>=1.15f && size.y>=1.15f) || (size.z>=1.15f && size.y>=1.15f);
    public const int ChunkCap = 32;
    public const float BurstEnd = 0.35f, StasisEnd = 0.75f, ShieldSeconds = 2f;

    public static float Reach(CityImpactKind kind)
    {
        switch(kind)
        {
            case CityImpactKind.Slice: return 38;
            case CityImpactKind.Charge: return 9;
            case CityImpactKind.Hollow: return 105;
            default: return 0;
        }
    }

    public static float Radius(CityImpactKind kind)
    {
        switch(kind)
        {
            case CityImpactKind.Bullseye: return 2.9f;
            case CityImpactKind.Charge: return 2.1f;
            case CityImpactKind.Slam: return 4.5f;
            case CityImpactKind.Slice: return 5.5f;
            case CityImpactKind.Hollow: return 7;
            case CityImpactKind.Spider: return 8;
            case CityImpactKind.SoulBreak: return 17;
            default: return 14;
        }
    }

    public static int Budget(CityImpactKind kind)
    {
        switch(kind)
        {
            case CityImpactKind.Bullseye: return 2;
            case CityImpactKind.Jet: return 64;
            case CityImpactKind.Hollow: return 144;
            case CityImpactKind.Slice: return 48;
            case CityImpactKind.Charge: return 44;
            case CityImpactKind.SoulBreak: return 48;
            default: return 20;
        }
    }

    public static float Weight(CityImpactKind kind, Vector3 delta, Vector3 forward, float travel)
    {
        if (kind==CityImpactKind.Jet && delta.y>0 && delta.y<=JetColumnHeight)
            return Mathf.Clamp01(1f-new Vector2(delta.x,delta.z).magnitude/JetRadius);
        float along=Vector3.Dot(delta, forward);
        float distance;
        if (Reach(kind)>0)
        {
            Vector3 perpendicular=delta-forward*Mathf.Clamp(along, 0, travel);
            if (kind==CityImpactKind.Slice)
            {
                Vector3 side=Vector3.Cross(Vector3.up,forward);
                if (side.sqrMagnitude<0.0001f) side=Vector3.right;
                Vector3 normal=Vector3.Cross(forward,side).normalized;
                float planeDistance=Mathf.Abs(Vector3.Dot(perpendicular,normal));
                if (planeDistance>0.85f) return 0;
            }
            distance=perpendicular.magnitude;
        }
        else
        {
            distance=delta.magnitude;
            if (kind==CityImpactKind.Repel && !ColiseumMap.Selected && distance>2 && along<distance*0.28f) return 0;
            if (kind==CityImpactKind.Spider && along < -1.4f) return 0;
        }
        return Mathf.Clamp01(1-distance/Radius(kind));
    }

    public static float Damage(float force, float proximity)
    {
        if (!(force>=12) || !(proximity>0)) return 0;
        return Mathf.Min(2.8f,force/28f)*Mathf.SmoothStep(0,1,proximity);
    }

    public static float TravelIntegral(float age)
    {
        age=Mathf.Max(0,age);
        if (age<=BurstEnd) return age;
        float dampingTime=Mathf.Min(age,StasisEnd)-BurstEnd;
        return BurstEnd+(1-Mathf.Exp(-12*dampingTime))/12f;
    }

    public static Vector3 Drift(float age,int seed)
    {
        float t=Mathf.Max(0,age-StasisEnd);
        float phase=(seed & 31)*0.2f;
        return new Vector3(Mathf.Sin(t*0.29f),Mathf.Sin(t*0.42f+phase)-Mathf.Sin(phase),
            Mathf.Sin(t*0.22f)) * 0.065f;
    }

    // A direct Bullseye wall breach peels a foothold out toward the entry face.
    // Adjacent blast cells and roofs keep their normal directional impulse.
    public static bool TryPeelFoothold(ref CityChunkState shard, Vector3 center, Vector3 panelSize,
        Quaternion orientation, Vector3 impact, Vector3 direction)
    {
        Quaternion inverse = Quaternion.Inverse(orientation);
        Vector3 point = inverse * (impact - center);
        Vector3 incoming = inverse * direction;
        Vector3 half = panelSize * 0.5f;
        const float tolerance = 0.065f;
        if (panelSize.y < 1.8f || Mathf.Abs(point.x) > half.x + tolerance ||
            Mathf.Abs(point.y) > half.y + tolerance || Mathf.Abs(point.z) > half.z + tolerance)
            return false;

        // At an edge choose the face hit most squarely, including the top/bottom.
        int face = -1;
        float incidence = 0.12f;
        for (int axis = 0; axis < 3; axis++)
        {
            float approach = -Mathf.Sign(point[axis]) * incoming[axis];
            if (Mathf.Abs(Mathf.Abs(point[axis]) - half[axis]) <= tolerance && approach > incidence)
            {
                face = axis;
                incidence = approach;
            }
        }
        if (face < 0) return false;
        Vector3 localNormal = Vector3.zero;
        localNormal[face] = Mathf.Sign(point[face]);
        Vector3 normal = orientation * localNormal;
        if (Mathf.Abs(normal.y) > 0.25f) return false;

        normal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
        Quaternion landing = RestRotation(shard.seed);
        float width = (Mathf.Abs(Vector3.Dot(normal, landing * Vector3.right)) * shard.size.x +
            Mathf.Abs(Vector3.Dot(normal, landing * Vector3.forward)) * shard.size.z +
            Mathf.Abs(Vector3.Dot(normal, landing * Vector3.up)) * shard.size.y) * 0.5f;
        float clearance = Mathf.Clamp(shard.velocity.magnitude * 0.025f, 0.18f, 0.65f);
        // Leave the breach at eye level open for return fire or a jump through it.
        shard.origin = impact - Vector3.up * (0.75f + shard.size.y * 0.5f);
        shard.velocity = (normal * (width + clearance) + Vector3.up * 0.12f) / TravelIntegral(StasisEnd);
        return true;
    }

    private static Quaternion RestRotation(int seed) => Quaternion.Euler(2, seed % 360, -3);

    public static void Pose(CityChunkState state,double now,Vector3 carrier,out Vector3 position,out Quaternion rotation)
    {
        float age=Mathf.Max(0,(float)(now-state.startedAt));
        if (state.motion==CityChunkMotion.Shield)
        {
            // Keep phase small enough to retain sub-frame motion even after many pool generations.
            float angle=(state.seed%1021)*2.399963f+age*5f;
            Vector3 orbit=new Vector3(Mathf.Cos(angle)*2.85f,0.45f+0.85f*Mathf.Sin(angle*2),
                Mathf.Sin(angle)*2.85f);
            position=Vector3.Lerp(state.origin,carrier+orbit,Mathf.SmoothStep(0,1,Mathf.Clamp01(age*(ColiseumMap.Selected ? 8f : 4f))));
            rotation=Quaternion.Euler(0,-angle*Mathf.Rad2Deg,14);
            return;
        }
        float integral=TravelIntegral(age);
        position=state.origin+state.velocity*integral+Drift(age,state.seed);
        float spin=((state.seed%121)-60)*integral*Mathf.Clamp(state.velocity.magnitude/12f,.2f,5f);
        Vector3 spinAxis=Vector3.Cross(state.velocity,state.rotation*new Vector3(.41f,.76f,-.49f));
        Quaternion tumble=spinAxis.sqrMagnitude>.0001f ? Quaternion.AngleAxis(spin,spinAxis)*state.rotation : state.rotation;
        Quaternion landing=RestRotation(state.seed);
        rotation=Quaternion.Slerp(tumble,landing,Mathf.SmoothStep(0,1,Mathf.InverseLerp(BurstEnd,StasisEnd,age)));
    }
}
