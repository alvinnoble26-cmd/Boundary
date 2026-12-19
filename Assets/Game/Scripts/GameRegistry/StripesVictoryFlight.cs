using UnityEngine;

// Presentation-only figures share the live arena scenery and have no physics or network identity.
internal sealed class StripesVictoryFlight : MonoBehaviour
{
    internal const float Duration = 6.6f;
    private Vector3 winnerPosition, launch, inward, side, release;
    private readonly Vector3 core = Vector3.up * ColiseumVortex.CoreY;
    private Transform actor, arm, orb, nova;
    private Camera lens;
    private LineRenderer[] bolts, shock;
    private Material dark, electric;

    internal void Initialize(Transform winner, Vector3 ship, RenderTexture screen)
    {
        launch = ship + Vector3.up * 1.5f;
        winnerPosition = winner ? winner.position : launch;
        inward = Vector3.ProjectOnPlane(core-launch, Vector3.up).normalized;
        side = Vector3.Cross(inward,Vector3.up);
        release = core - inward * 32f + Vector3.up * 35f;
        lens = new GameObject("Stripes chase camera").AddComponent<Camera>();
        lens.transform.SetParent(transform,false);
        lens.targetTexture = screen;
        lens.nearClipPlane = .15f;
        lens.farClipPlane = 750f;
        lens.fieldOfView = 48;
        actor = new GameObject("Stripes diver").transform;
        actor.SetParent(transform,false);
        dark = SkinAssetCatalog.CreateRuntimeColorMaterial("Charged obsidian",new Color(.018f,.014f,.03f),.6f,.32f);
        electric = SkinAssetCatalog.CreateRuntimeColorMaterial("Ionized violet",new Color(.85f,.52f,2.4f),.3f,0,true);
        var skin = SkinAssetCatalog.Load().stripesBodyMaterial;
        var body = Shape(PrimitiveType.Capsule,"Stripes",actor,new Vector3(1,1,1),skin);
        var eye = Shape(PrimitiveType.Sphere,"Eye",body,new Vector3(.42f,.25f,.25f),electric);
        eye.localPosition = new Vector3(0,.35f,.43f);
        if (winner)
        {
            var source = winner.Find("Visual/Tilt/Capsule");
            var sourceEye = winner.Find("eye");
            if (source && source.TryGetComponent<MeshFilter>(out var bodyMesh))
                body.GetComponent<MeshFilter>().sharedMesh = bodyMesh.sharedMesh;
            if (sourceEye && sourceEye.TryGetComponent<MeshRenderer>(out var eyeSkin))
                eye.GetComponent<MeshRenderer>().sharedMaterial = eyeSkin.sharedMaterial;
        }
        arm = new GameObject("Throwing shoulder").transform;
        arm.SetParent(actor,false);
        arm.localPosition = new Vector3(.49f,.32f,0);
        Shape(PrimitiveType.Cube,"Throwing arm",arm,new Vector3(.28f,.76f,.31f),skin).localPosition = Vector3.down*.35f;
        Shape(PrimitiveType.Cube,"Trailing arm",actor,new Vector3(.27f,.74f,.31f),skin).localPosition = new Vector3(-.5f,0,0);
        orb = Shape(PrimitiveType.Sphere,"Striped singularity",transform,Vector3.one,dark);
        for (int i=-1;i<=1;i++)
            Shape(PrimitiveType.Cylinder,"Plasma band",orb,new Vector3(i==0?1.016f:.91f,.023f,i==0?1.016f:.91f),electric).localPosition = Vector3.up*(i*.22f);
        bolts = new LineRenderer[4];
        shock = new LineRenderer[5];
        for (int i=0;i<bolts.Length;i++) bolts[i] = Line(orb,15,.036f,false);
        for (int i=0;i<shock.Length;i++) shock[i] = Line(transform,80,1.3f,true);
        nova = Shape(PrimitiveType.Sphere,"Core eruption",transform,Vector3.one,electric);
        nova.position = core;
        Pose(0);
    }

    private Transform Shape(PrimitiveType type,string label,Transform parent,Vector3 size,Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = label;
        part.GetComponent<Collider>().enabled = false;
        part.transform.SetParent(parent,false);
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
        return part.transform;
    }

    private LineRenderer Line(Transform parent,int count,float width,bool loop)
    {
        var line = new GameObject(loop ? "Core shockwave" : "Electric arc").AddComponent<LineRenderer>();
        line.transform.SetParent(parent,false);
        line.sharedMaterial = electric;
        line.useWorldSpace = false;
        line.loop = loop;
        line.positionCount = count;
        line.widthMultiplier = width;
        return line;
    }

    internal void Pose(float t)
    {
        float leap = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,2.55f,t));
        actor.position = Vector3.Lerp(launch,release,leap) + Vector3.up*(42f*Mathf.Sin(Mathf.PI*leap));
        if (t < .55f)
        {
            float board = Mathf.SmoothStep(0,1,Mathf.Clamp01(t/.40f));
            actor.position = Vector3.Lerp(winnerPosition,launch,board)+Vector3.up*(2.5f*Mathf.Sin(Mathf.PI*board));
        }
        actor.rotation = Quaternion.LookRotation(inward) * Quaternion.Euler(159f*leap,0,-9f*leap);
        float toss = Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.25f,2.58f,t));
        arm.localRotation = Quaternion.Euler(70f*leap-170f*toss,0,-16f);
        // Recover from the dive, watch the impact, then turn through profile toward the camera.
        if (t > 2.58f)
        {
            float recover = Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.58f,3.45f,t));
            float turn = Mathf.SmoothStep(0,1,Mathf.InverseLerp(4.48f,5.76f,t));
            Quaternion watching = Quaternion.LookRotation(core-release,Vector3.up);
            Quaternion away = Quaternion.LookRotation(-inward + side*.32f,Vector3.up);
            actor.rotation = Quaternion.Slerp(actor.rotation,Quaternion.Slerp(watching,away,turn),recover);
            arm.localRotation = Quaternion.Slerp(arm.localRotation,Quaternion.Euler(5f,0,-8f),recover);
        }
        Vector3 hand = arm.TransformPoint(Vector3.down*.84f);
        float flight = Mathf.InverseLerp(2.55f,3.48f,t);
        orb.position = Vector3.Lerp(hand,core,flight*flight);
        orb.localScale = Vector3.one*Mathf.Lerp(.72f,4.4f,flight);
        orb.rotation = Quaternion.Euler(25,t*180,20);
        orb.gameObject.SetActive(t<3.48f);
        for (int i=0;i<bolts.Length;i++)
        for (int j=0;j<bolts[i].positionCount;j++)
        {
            float a = j*.24f+i*1.6f;
            float r = .61f+.12f*Mathf.Sin(j*9+i+Mathf.Floor(t*22));
            bolts[i].SetPosition(j,Quaternion.Euler(i*42,0,0)*new Vector3(Mathf.Cos(a)*r,.08f*Mathf.Sin(j*5+t*25),Mathf.Sin(a)*r));
        }
        float boom = Mathf.InverseLerp(3.48f,Duration,t);
        nova.gameObject.SetActive(boom>0 && boom<.82f);
        nova.localScale = Vector3.one*(1+73*Mathf.Sin(Mathf.PI*Mathf.Pow(Mathf.Clamp01(boom/.82f),.57f)));
        for (int i=0;i<shock.Length;i++)
        {
            var ring = shock[i];
            float wave = Mathf.Clamp01((boom-i*.045f)/(1f-i*.045f));
            ring.enabled = wave>0;
            if (!ring.enabled) continue;
            ring.transform.SetPositionAndRotation(core,Quaternion.Euler(17+i*48,i*36,18));
            ring.widthMultiplier = 4.8f*(1-wave);
            for (int j=0;j<ring.positionCount;j++)
            {
                float a = 2*Mathf.PI*j/ring.positionCount;
                ring.SetPosition(j,new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(3+155*Mathf.Sqrt(wave))*(1-.15f*i));
            }
        }
        float widen = Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.38f,3.45f,t));
        Vector3 sightline = (core-release).normalized;
        Vector3 shoulderCamera = release - sightline*5.1f + side*1.65f;
        Vector3 focus = Vector3.Lerp(actor.position,release + sightline*2f - side*.35f,widen);
        Vector3 chase = actor.position + side*Mathf.Lerp(4.4f,7f,leap) + inward*2.6f + Vector3.up*1.9f;
        lens.transform.position = Vector3.Lerp(chase,shoulderCamera,widen);
        lens.transform.LookAt(focus);
    }

    private void OnDestroy()
    {
        if (lens) lens.targetTexture = null;
        Destroy(electric);
        Destroy(dark);
    }
}
