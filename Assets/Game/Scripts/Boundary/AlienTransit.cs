using System;
using UnityEngine;

// Gates and cars all use city-local coordinates. The only replicated route input
// is the departure epoch: joining halfway through the ride reconstructs the same pose.
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class AlienTransit : MonoBehaviour
{
    public const int LineCount = 2;
    public const float DwellSeconds = 3f;
    public const float TravelSeconds = 8f;
    public const float CycleSeconds = 2f * (DwellSeconds + TravelSeconds);
    public const float RoofHeight = 3.7f;
    private const float CarHalfLength = 4.6f;
    private const float CarHalfWidth = 2.85f;
    private const float FinTop = 1.6f;
    private const float PortOffset = 25.5f;
    private const float DockGap = 0.15f;

    private readonly Rigidbody[] cars = new Rigidbody[LineCount];
    private readonly Vector3[] previous = new Vector3[LineCount];
    private readonly Vector3[] current = new Vector3[LineCount];
    private readonly Mesh[] meshes = new Mesh[LineCount + 1];
    private double lastTime;
    private uint epoch;
    private bool hasTime;
    internal static AlienTransit Active { get; private set; }

    public static void Install(Transform city, bool visuals, Material material)
    {
        if (city.TryGetComponent<AlienTransit>(out _)) return;
        var transit = city.gameObject.AddComponent<AlienTransit>();
        transit.Construct(visuals, material);
    }

    public static Vector3 Stop(int line, bool outer)
    {
        int sector = !outer ? 0 : line == 0 ? 1 : 4;
        float side = line == 0 ? 1f : -1f;
        return LanternCityLayout.Courts[sector].center + Vector3.forward * (side * PortOffset);
    }

    public static Vector3 PositionAt(int line, double seconds)
    {
        // Opposite arrivals at the hub make a transfer possible every half cycle.
        double cycle = (Math.Max(0d, seconds) + line * (DwellSeconds + TravelSeconds)) % CycleSeconds;
        bool returning = cycle >= DwellSeconds + TravelSeconds;
        if (returning) cycle -= DwellSeconds + TravelSeconds;
        float t = Mathf.Clamp01(((float)cycle - DwellSeconds) / TravelSeconds);
        t = t*t*(3f-2f*t);
        return Vector3.LerpUnclamped(Stop(line,false), Stop(line,true), returning ? 1f-t : t);
    }

    private void Construct(bool visuals, Material material)
    {
        Active = this;
        Transform network = Child(transform, "Maglev transit");
        var infrastructure = visuals ? new LanternCityMesh() : null;
        for (int line=0; line<LineCount; line++)
        {
            CityFinish color = line==0 ? CityFinish.Cyan : CityFinish.Orange;
            Vector3 hub = Stop(line,false);
            Vector3 terminal = Stop(line,true);
            BuildDock(network, infrastructure, hub, line, true, color);
            BuildDock(network, infrastructure, terminal, line, false, color);
            if (visuals)
            {
                // The continuous neon conductor and repeated illuminated chevrons
                // remain visible through a crowd or a sector blackout.
                Vector3 high = Vector3.up * 8.6f;
                infrastructure.Beam(hub+high,terminal+high,0.32f,CityFinish.Graphite);
                infrastructure.Beam(hub+high+Vector3.up*0.20f,terminal+high+Vector3.up*0.20f,0.15f,color);
                for (int lamp=1; lamp<9; lamp++)
                {
                    Vector3 p=Vector3.Lerp(hub,terminal,lamp/9f)+high;
                    infrastructure.Panel(p, new Vector3(0.55f,0.40f,1.65f),color);
                }
            }
            Transform cabin=Child(network,line==0 ? "Cyan gondola" : "Orange gondola");
            cabin.localPosition=PositionAt(line,0d);
            var body=cabin.gameObject.AddComponent<Rigidbody>();
            body.isKinematic=true;
            body.useGravity=false;
            // Deliberately park the collision body at a clock sample. Contacts do
            // not supply a second friction impulse on top of validated rider carry.
            body.interpolation=RigidbodyInterpolation.None;
            cars[line]=body;
            current[line]=previous[line]=cabin.position;
            var skin=visuals ? new LanternCityMesh() : null;
            AddDeck(cabin,skin,"Cabin deck",new Vector3(0,-0.20f,0),
                new Vector3(2*CarHalfLength,0.4f,2*CarHalfWidth),CityFinish.Deck);
            AddDeck(cabin,skin,"Cabin roof",new Vector3(0,RoofHeight-0.16f,0),
                new Vector3(2*CarHalfLength,0.32f,2*CarHalfWidth),CityFinish.Graphite);
            AddDeck(cabin,skin,"Boarding fin",new Vector3(-CarHalfLength-0.65f,FinTop-0.14f,0),
                new Vector3(1.8f,0.28f,3f),CityFinish.Titanium);
            if (!visuals) continue;
            for (int end=-1; end<=1; end+=2)
            {
                for (int side=-1; side<=1; side+=2)
                {
                    Vector3 p=new Vector3(end*4.36f,0,side*2.62f);
                    skin.Beam(p, p + new Vector3(-end*0.9f,RoofHeight,0),0.17f,CityFinish.Titanium);
                    skin.Panel(p+Vector3.up*0.12f,new Vector3(0.42f,0.12f,0.44f),color);
                }
                skin.Panel(new Vector3(0,-0.12f,end*CarHalfWidth),new Vector3(8.7f,0.15f,0.14f),color);
                skin.Panel(new Vector3(0,RoofHeight,end*2.72f),new Vector3(8.5f,0.08f,0.19f),color);
            }
            skin.Beam(new Vector3(-3,-0.45f,0),new Vector3(3,-0.45f,0),0.35f,CityFinish.Magenta);
            meshes[line]=skin.Attach(cabin,material);
        }
        if (visuals) meshes[LineCount]=infrastructure.Attach(network,material);
    }

    private static Transform Child(Transform parent,string label)
    {
        var child=new GameObject(label).transform;
        child.SetParent(parent,false);
        return child;
    }

    private static void BuildDock(Transform network,LanternCityMesh skin,Vector3 stop,int line,bool hub,CityFinish color)
    {
        float side=line==0 ? 1f : -1f;
        float facade=side>0 ? 16.6f : 19.1f;
        float door=PortOffset-CarHalfWidth-DockGap;
        Vector3 station=stop-Vector3.forward*(side*PortOffset);
        Vector3 center=station+new Vector3(0,-0.16f,side*(facade+door)*0.5f);
        AddDeck(network,skin,hub ? "Interchange dock" : "Terminal dock",center,
            new Vector3(10,0.32f,door-facade),CityFinish.Deck);
        if (skin==null) return;
        for (int end=-1; end<=1; end+=2)
        {
            Vector3 post=station+new Vector3(end*5.65f,0,side*(door-1.5f));
            skin.Beam(post,post+Vector3.up*7.9f,0.45f,CityFinish.Graphite);
            skin.Beam(post+Vector3.up*2,post+Vector3.up*6.6f,0.28f,hub ? CityFinish.Magenta : color);
            skin.Beam(post+Vector3.up*7.9f,stop+Vector3.up*8.6f,0.28f,CityFinish.Titanium);
        }
        skin.Panel(station+new Vector3(0,0.014f,side*(door-0.32f)),new Vector3(9.9f,0.03f,0.42f),color);
    }

    private static void AddDeck(Transform parent,LanternCityMesh skin,string label,Vector3 center,Vector3 size,CityFinish finish)
    {
        Transform floor=Child(parent,label);
        floor.gameObject.layer=3;
        floor.tag="Wall";
        floor.localPosition=center;
        floor.gameObject.AddComponent<BoxCollider>().size=size;
        skin?.Panel(center,size,finish);
    }

    private void FixedUpdate()
    {
        var match=BoundaryMatchController.Instance;
        if (match==null || !match.TryGetTransitTime(out uint departure,out double seconds))
        {
            if (hasTime) SetTime(0,0d);
            hasTime=false;
            return;
        }
        SetTime(departure,seconds);
    }

    private void SetTime(uint departure,double seconds)
    {
        // A joining client or a reset snaps cars into the authoritative timeline
        // without teleporting passengers along the intervening route.
        bool continuous=hasTime && departure==epoch && seconds>=lastTime && seconds-lastTime<0.25d;
        for (int line=0; line<LineCount; line++)
        {
            Vector3 next=transform.TransformPoint(PositionAt(line,seconds));
            previous[line]=continuous ? current[line] : next;
            current[line]=next;
            cars[line].position=next;
        }
        lastTime=seconds;
        epoch=departure;
        hasTime=true;
    }

    // Called on the server against the same player capsule that supplies the
    // authoritative ability hit tests. The owner cannot request a ride by ID.
    internal int FindSupportingCar(Vector3 foot)
    {
        if (!hasTime) return -1;
        for (int line=0; line<LineCount; line++)
            if (Supports(previous[line],foot) || Supports(current[line],foot)) return line;
        return -1;
    }

    public static bool Supports(Vector3 car,Vector3 feet)
    {
        Vector3 p=feet-car;
        bool onMain=Mathf.Abs(p.x)<=CarHalfLength+0.08f && Mathf.Abs(p.z)<=CarHalfWidth+0.08f;
        if (onMain && (NearSurface(p.y) || NearSurface(p.y-RoofHeight))) return true;
        return Mathf.Abs(p.x+CarHalfLength+0.65f)<=0.98f && Mathf.Abs(p.z)<=1.58f && NearSurface(p.y-FinTop);
    }

    private static bool NearSurface(float feetHeight) => feetHeight>=-0.13f && feetHeight<=0.23f;

    internal Vector3 PassengerStep(int line,Vector3 foot)
    {
        if (!hasTime || line<0 || line>=LineCount || !Supports(previous[line],foot)) return Vector3.zero;
        return current[line]-previous[line];
    }

    private void OnDestroy()
    {
        if (Active==this) Active=null;
        foreach (Mesh mesh in meshes)
        {
            if (mesh==null) continue;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }
    }
}
