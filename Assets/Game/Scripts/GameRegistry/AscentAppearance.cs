using UnityEngine;

// Clients receive the cosmetic selected in the allocator's authenticated roster.
public sealed class AscentAppearance : MonoBehaviour
{
    internal int Pose { get; private set; }
    private Material material;
    private TrailRenderer[] trails;
    private AscentCatalog.Item reward;
    internal AscentCatalog.Item Banner { get; private set; }
    internal AscentCatalog.Item Emote { get; private set; }
    internal AscentCatalog.Item Trail { get; private set; }
    internal string BodyId { get; private set; }
    private BoundaryPlayerState fighter;
    private bool waiting, openingReaction;
    private RectTransform streaks;
    private CanvasGroup intensity;
    private Vector3 previous;
    private bool allowMotion;
    private void Awake()
    {
        fighter=GetComponent<BoundaryPlayerState>();
        allowMotion=EZTheme.MotionEnabled && PlayerPrefs.GetInt("ascent.motion",1)!=0;
        previous=transform.position;
    }
#if DEVELOPMENT_BUILD && UNITY_STANDALONE
    internal string AppliedItemId => reward?.id ?? Trail?.id ?? Emote?.id ?? Banner?.id ?? "";
#endif
    private AscentMark reaction;

    internal void Apply(AscentCatalog.Item item, bool tint)
    {
        var color = AscentStyle.Tint(item.id);
        switch (AscentStyle.Slot(item.id))
        {
            case 1: Trail=item; break;
            case 2:
                if (Emote==item) return;
                Emote=item;
                if (fighter && Time.timeScale==0) openingReaction=true;
                else React();
                return;
            case 3: Banner=item; return;
            default:
                reward=item;
                Pose=AscentStyle.Pose(item.id);
                BodyId=tint || item.Skin ? item.id : null;
                break;
        }
        if (item.Skin)
        {
            var tilt = transform.Find("Visual/Tilt");
            if (!tilt) return;
            var capsule = tilt.Find("Capsule");
            var eye = transform.Find("eye");
            if (capsule) capsule.gameObject.SetActive(false);
            if (eye) eye.gameObject.SetActive(false);
            AscentSuit.Create(tilt,item.id);
        }
        else if (tint)
        {
            var body = transform.Find("Visual/Tilt/Capsule");
            if (!body || !body.TryGetComponent<Renderer>(out var renderer)) return;
            if (!material) material = SkinAssetCatalog.CreateRuntimeColorMaterial("Ascent finish",color,.62f,.05f);
            if (material) renderer.sharedMaterial = material;
        }
        else if (item.id == "road-100" || item.id.StartsWith("trail-",System.StringComparison.Ordinal))
        {
            if (trails!=null) return;
            int kind=item.id=="road-100" ? 0 : item.id[^1]-'0';
            trails=new TrailRenderer[kind switch {1=>3, 4=>1, _=>2}];
            for(int i=0;i<trails.Length;i++)
            {
                var wake = new GameObject("Ascent wake").transform;
                wake.SetParent(transform,false);
                float side=(i-(trails.Length-1)*.5f);
                wake.localPosition = new Vector3(side*.48f,-.24f+(kind==3?side*.32f:0),-.28f);
                var trail = trails[i] = wake.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = ImpactJuice.GlowLineMaterial();
                trail.time = kind switch {1=>.38f,2=>.44f,3=>.54f,4=>.32f,_=>.42f};
                trail.minVertexDistance = .09f;
                trail.numCornerVertices=3;
                trail.numCapVertices=3;
                trail.emitting=!waiting;
                var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.Lerp(color,Color.white,.8f),0f),
                        new GradientColorKey(color,.19f),new GradientColorKey(color,.99f)},
                    new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.87f,.45f),new GradientAlphaKey(0,1)});
                trail.colorGradient=gradient;
                trail.widthCurve=kind switch {
                    3=>new AnimationCurve(new Keyframe(0,.19f),new Keyframe(.5f,.28f),new Keyframe(1,0)),
                    4=>new AnimationCurve(new Keyframe(0,.42f),new Keyframe(.25f,.14f),new Keyframe(.6f,.24f),new Keyframe(1,0)),
                    _=>AnimationCurve.Linear(0,kind==1?.17f:.26f,1,0)
                };
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
            }
        }
    }

    bool Local => fighter && fighter.isOwner && !fighter.IsCpu;

    void LateUpdate()
    {
        if (waiting || Time.timeScale<=0) return;
        if (openingReaction) { openingReaction=false; React(); }
        if (Trail==null || !allowMotion || !Local) return;
        if (!streaks)
        {
            streaks=BoundaryHUD.CreateTrailEdges(fighter,Trail);
            if (!streaks) return;
            intensity=streaks.GetComponent<CanvasGroup>();
            previous=transform.position;
        }
        float speed=(transform.position-previous).magnitude/Mathf.Max(.001f,Time.deltaTime);
        previous=transform.position;
        float target=Mathf.InverseLerp(1f,9f,speed)*.78f;
        intensity.alpha=Mathf.MoveTowards(intensity.alpha,target,Time.deltaTime*4);
        streaks.localScale=new Vector3(1,.86f+.14f*intensity.alpha,1);
    }

    void React()
    {
        if (waiting || Emote==null) return;
        if (reaction) { reaction.Restart(); return; }
        reaction=Local ? BoundaryHUD.ShowLocalReaction(fighter,Emote) : AscentMark.InWorld(transform,Emote,false);
        if (!reaction && Local) openingReaction=true;
    }

    internal void SetRespawning(bool waiting)
    {
        this.waiting=waiting;
        previous=transform.position;
        if (intensity) intensity.alpha=0;
        if (trails!=null) foreach(var trail in trails)
        {
            trail.Clear();
            trail.emitting=!waiting;
        }
        if (waiting && reaction) Destroy(reaction.transform.parent.gameObject);
    }

    internal void OnOpponentEliminated(Transform victim)
    {
        if (reward?.id=="road-400") AscentMark.InWorld(victim,reward,true);
        if (Emote!=null) React();
    }

    void OnDestroy()
    {
        if (streaks) Destroy(streaks.gameObject);
        if (reaction && reaction.transform.parent && reaction.transform.parent.parent!=transform)
            Destroy(reaction.transform.parent.gameObject);
        if (!material) return;
        if (Application.isPlaying) Destroy(material);
        else DestroyImmediate(material);
    }
}
