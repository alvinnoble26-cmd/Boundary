using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>Only the two local film cameras see this set. No network or simulation objects are moved.</summary>
internal sealed class CharacterVictoryScene : MonoBehaviour
{
    // Screen-space choreography is in units of frame height. Keep the full action on a 4:3 display.
    private const float FrameHeight = 3.5f;
    private const float CameraDistance = 6f;
    private static readonly int Clock = Shader.PropertyToID("_Shot");
    private static readonly int Focus = Shader.PropertyToID("_Focus");
    private string skin;
    private Camera arena, portrait;
    private Transform stage, actor, opponent, mouth, jet;
    private GameObject model;
    private CharacterSkinArt rig;
    private float lastPose;
    private Material composite, paper;
    private RenderTexture cast;
    private Mesh jetMesh;
    private readonly Vector3[] folds = new Vector3[9];
    private bool blinked, coliseum;
    private float safeWidth;
    private Vector3 oldArenaCenter;

    internal static float Duration(string id) => id switch
    {
        "burponaut" => 6.2f, "flipshred" => 6f, "solmolt" => 6.6f, _ => 0f
    };

    internal void Initialize(string id, Transform winner, RenderTexture target, RawImage screen)
    {
        skin = id;
        float aspect = (float)target.width / target.height;
        safeWidth = Mathf.Min(aspect, 1.85f);
        oldArenaCenter = winner.position;
        coliseum = ColiseumMap.Selected;
        arena = NewLens("Victory skyline", transform, target);
        arena.farClipPlane = 750f;

        // A separate RGBA pass lets the black hole swallow the actual city without warping
        // the winner. The cast is well outside the play space and beyond the arena camera.
        int width = Mathf.Min(target.width,1280);
        cast = new RenderTexture(width,Mathf.Max(1, Mathf.RoundToInt(width/aspect)),24,
            RenderTextureFormat.ARGB32) { name = id+" victory cast" };
        if (!cast.Create()) throw new System.InvalidOperationException("Cannot allocate victory cast");
        stage = Node("Victory stage",transform);
        stage.position = new Vector3(0,2200,0);
        stage.rotation = Quaternion.identity;
        portrait = NewLens("Victory portrait",stage,cast);
        portrait.clearFlags = CameraClearFlags.SolidColor;
        portrait.backgroundColor = Color.clear;
        portrait.farClipPlane = 26f;
        portrait.fieldOfView = 2*Mathf.Atan(FrameHeight/(2*CameraDistance))*Mathf.Rad2Deg;
        portrait.transform.localPosition = Vector3.back * CameraDistance;
        actor = Node("Victory performer",stage);
        model = CharacterSkinArt.Create(id,actor);
        if (!model) throw new System.InvalidOperationException("Missing victory skin: "+id);
        rig = model.GetComponent<CharacterSkinArt>();
        rig.enabled = false; // Drive animation from the film clock, even if gameplay is paused.
        composite = new Material(Resources.Load<Shader>("Boundary/CharacterVictory"));
        composite.SetTexture("_CastTex",cast);
        screen.material = composite;
        if (id == "burponaut")
        {
            composite.EnableKeyword("BURPONAUT");
            foreach (var part in model.GetComponentsInChildren<Transform>(true))
                if (part.name == "Mouth") { mouth = part; break; }
        }
        else if (id == "flipshred")
        {
            composite.EnableKeyword("FLIPSHRED");
            BuildSketchOpponent(winner);
            BuildGlider(target);
        }
        Pose(0f);
    }

    private static Transform Node(string label, Transform parent)
    {
        var result = new GameObject(label).transform;
        result.SetParent(parent,false);
        return result;
    }

    private static Camera NewLens(string label, Transform parent, RenderTexture target)
    {
        var camera = Node(label,parent).gameObject.AddComponent<Camera>();
        camera.targetTexture = target;
        camera.nearClipPlane = .08f;
        camera.allowHDR = camera.allowMSAA = camera.useOcclusionCulling = false;
        camera.aspect = (float)target.width/target.height;
        return camera;
    }

    private static float Ease(float start, float end, float t) =>
        Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));

    internal void Pose(float time)
    {
        float t = Mathf.Clamp(time,0,Duration(skin));
        composite.SetVector(Clock,new Vector4(t,arena.aspect,safeWidth,0));
        if (skin=="burponaut") Burp(t);
        else if (skin=="flipshred") Paper(t);
        else Eclipse(t);
        rig.Advance(Mathf.Max(0,t-lastPose));
        lastPose = t;
    }

    private void Skyline(float t, float rise, float zoom)
    {
        Vector3 from, aim;
        if (coliseum)
        {
            from = new Vector3(-12+4*t, 70+rise*52, 92+zoom*43);
            aim = new Vector3(-13, 47+rise*28,-107);
        }
        else
        {
            from = oldArenaCenter + new Vector3(-4+1.1f*t,8+rise*9,12+zoom*8);
            aim = oldArenaCenter + Vector3.up*2;
        }
        arena.transform.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from));
        arena.fieldOfView = 47+zoom*15;
    }

    private void Burp(float t)
    {
        float inhale = Ease(.72f,1.92f,t);
        float swell = Ease(1.72f,2.82f,t);
        float release = Ease(3.29f,3.7f,t);
        float punch = Mathf.Sin(Mathf.PI*release);
        float settle = Ease(4.65f,5.17f,t);
        float size = swell-release;
        float gasp = Ease(.29f,.63f,t)-Ease(1.87f,2.07f,t);
        float shake = .012f*size*Mathf.Sin(60*t);
        float x = Mathf.Lerp(-safeWidth*.165f,0,inhale) - .12f*punch + shake
            - safeWidth*.161f*(release-settle);
        float y = -.045f+.025f*Mathf.Sin(4.1f*t)+.054f*size;
        actor.localPosition = new Vector3(x,y,0)*FrameHeight;
        actor.localRotation = Quaternion.Euler(-14*gasp,180-22*gasp-17*(release-settle),9*gasp+21*punch);
        actor.localScale = new Vector3(1+1.08f*size,1+.34f*size-.19f*punch,1+size)
            * (1.07f-.28f*release+.27f*settle);
        CharacterSkinArt.Charge(model,inhale-release);
        CharacterSkinArt.Gulp(model,Mathf.Clamp01(.67f*gasp+.68f*size+punch));
        if (!blinked && t>=5.13f) { CharacterSkinArt.Blink(model); blinked=true; }
        Vector3 anchor = portrait.WorldToViewportPoint(mouth ? mouth.position :
            actor.TransformPoint(new Vector3(0,.19f,.53f)));
        composite.SetVector(Focus,new Vector4((anchor.x-.5f)*portrait.aspect,anchor.y-.5f,0,0));
        Skyline(t,.28f*inhale,release);
    }

    private void BuildSketchOpponent(Transform winner)
    {
        opponent = Node("Pencil opponent",stage);
        var player = winner.GetComponent<BoundaryPlayerState>();
        Transform source = BoundaryPlayerState.TryGetOpponent(player,out var rival) ? rival.transform : winner;
        Transform tilt = source.Find("Visual/Tilt");
        if (!tilt) return;
        Transform costume = tilt.Find("EquippedSkin");
        bool baseModel = !costume || !costume.gameObject.activeSelf;
        CopyModel(baseModel ? tilt.Find("Capsule") : costume, source);
        if (baseModel) CopyModel(source.Find("eye"),source);
    }

    // Snapshot the rival's actual geometry. Never duplicate NetworkBehaviours, scripts or colliders.
    private void CopyModel(Transform root,Transform source)
    {
        if (!root) return;
        foreach (var part in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!part.sharedMesh || !part.TryGetComponent(out MeshRenderer original)) continue;
            Transform copy = Node(part.name,opponent);
            copy.localPosition = source.InverseTransformPoint(part.transform.position);
            copy.localRotation = Quaternion.Inverse(source.rotation)*part.transform.rotation;
            copy.localScale = part.transform.lossyScale/Mathf.Max(.001f,source.lossyScale.x);
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
            var renderer = copy.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = original.sharedMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private void BuildGlider(RenderTexture arenaImage)
    {
        jet = Node("Folded city glider",stage);
        paper = new Material(Resources.Load<Shader>("Boundary/VictoryGlider"));
        paper.SetTexture("_City",arenaImage);
        jetMesh = new Mesh { name = "Victory folding page" };
        jetMesh.MarkDynamic();
        jetMesh.vertices = folds;
        jetMesh.uv = new [] { new Vector2(.5f,1),
            new Vector2(0,.7f), new Vector2(0,0), new Vector2(.43f,.09f),new Vector2(.49f,0),
            new Vector2(1,.7f), new Vector2(1,0), new Vector2(.57f,.09f),new Vector2(.51f,0) };
        jetMesh.triangles = new [] { 0,1,2, 0,2,3, 0,3,4, 0,4,8, 0,8,7, 0,7,6, 0,6,5 };
        jet.gameObject.AddComponent<MeshFilter>().sharedMesh = jetMesh;
        var renderer = jet.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = paper;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void Paper(float t)
    {
        float slash = Ease(.58f,.86f,t);
        float rip = Ease(2.22f,2.89f,t);
        float bank = Ease(2.90f,3.82f,t);
        float launch = Ease(3.85f,5.74f,t);
        Skyline(t,.25f*slash,bank);
        opponent.localPosition = new Vector3(.20f*safeWidth+.07f*slash+.86f*rip,
            .09f*slash-.21f*rip,.12f)*FrameHeight;
        opponent.localRotation = Quaternion.Euler(2,222+8*slash,-12*slash-47*rip);
        opponent.localScale = Vector3.one*.89f;
        opponent.gameObject.SetActive(t<2.86f);
        Vector3 seat = new Vector3((-.08f+.86f*launch*launch)*safeWidth,
            -.139f+.53f*launch+.047f*Mathf.Sin(launch*6),0)*FrameHeight;
        float tilt = Mathf.Sin(Mathf.PI*bank);
        jet.gameObject.SetActive(t>=2.82f);
        if (jet.gameObject.activeSelf)
        {
            // Fold the nose corners inward, pleat the keel, then bank away in perspective.
            float fold = Ease(2.85f,3.52f,t);
            float keel = Ease(3.26f,3.74f,t);
            jet.localPosition = seat;
            jet.localRotation = Quaternion.Euler(88-72*fold-30*launch, -5+132*bank-46*launch, -9+22*tilt-19*launch);
            jet.localScale = Vector3.one*(1-.91f*launch)*Mathf.Lerp(1.55f,1,fold);
            folds[0] = new Vector3(0,0,1.98f);
            for (int side=0;side<2;side++)
            {
                int offset = side*4;
                float sign = side==0 ? -1 : 1;
                folds[1+offset] = new Vector3(sign*(1.83f-1.29f*fold), .65f*Mathf.Sin(fold*Mathf.PI),1.98f-1.22f*fold);
                folds[2+offset] = new Vector3(sign*(1.83f-.53f*fold),.21f*keel,-1.28f);
                folds[3+offset] = new Vector3(sign*.18f,0,-1.09f);
                folds[4+offset] = new Vector3(sign*.025f,-.53f*keel,-1.31f);
            }
            jetMesh.SetVertices(folds);
            jetMesh.RecalculateBounds();
            paper.SetFloat("_Fold",fold);
        }
        Vector3 head = new Vector3((-.205f+.09f*slash)*safeWidth,.02f+.02f*Mathf.Sin(5*t),-.11f)*FrameHeight;
        float scale = Mathf.Lerp(1.04f,.54f,bank)*(1-.91f*launch);
        actor.localPosition = Vector3.Lerp(head,seat+new Vector3(0,.95f,-.16f)*scale,bank)
            + Vector3.up*(.74f*tilt);
        actor.localRotation = Quaternion.Euler(4+17*launch,156+366*slash-14*bank-52*launch,-12+18*slash-24*tilt-19*launch);
        actor.localScale = Vector3.one*scale;
    }

    private void Eclipse(float t)
    {
        float lift = Ease(.06f,1.91f,t);
        float open = Ease(1.22f,2.21f,t);
        float pull = Ease(3.49f,5.75f,t);
        float scale = (.91f-.29f*pull)*Mathf.Min(1, safeWidth*.68f);
        actor.localPosition = Vector3.up*FrameHeight*(-.32f+.40f*lift-.17f*pull+.014f*Mathf.Sin(4*t));
        actor.localRotation = Quaternion.Euler(-13+13*lift,242-62*lift+10*pull,-12+12*open);
        actor.localScale = Vector3.one*scale;
        if (t>=1.22f && lastPose<1.22f) CharacterSkinArt.SetStage(model,3);
        CharacterSkinArt.Flare(model,.28f*open-.22f*pull);
        composite.SetVector(Focus,new Vector4(0,actor.localPosition.y/FrameHeight,scale,pull));
        Skyline(t,lift,pull);
    }

    internal void StopRendering()
    {
        if (arena) arena.enabled = false;
        if (portrait) portrait.enabled = false;
    }

    private static void Release(Object resource)
    {
        if (!resource) return;
        if (Application.isPlaying) Destroy(resource);
        else DestroyImmediate(resource);
    }

    private void OnDestroy()
    {
        if (portrait) portrait.targetTexture = null;
        if (arena) arena.targetTexture = null;
        Release(cast);
        Release(composite);
        Release(jetMesh);
        Release(paper);
    }
}
