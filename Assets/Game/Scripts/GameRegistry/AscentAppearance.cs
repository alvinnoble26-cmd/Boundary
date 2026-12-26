using UnityEngine;

// Clients receive the cosmetic selected in the allocator's authenticated roster.
public sealed class AscentAppearance : MonoBehaviour
{
    internal int Pose { get; private set; }
    private Material material;
    private TrailRenderer[] trails;
    private AscentCatalog.Item reward;
#if DEVELOPMENT_BUILD && UNITY_STANDALONE
    internal string AppliedItemId => reward?.id ?? "";
#endif
    private AscentMark reaction;

    internal void Apply(AscentCatalog.Item item, bool tint)
    {
        var color = AscentStyle.Tint(item.id);
        bool changed=reward!=item;
        reward=item;
        Pose=AscentStyle.Pose(item.id);
        if (changed && IsEmote) React();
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
            material = SkinAssetCatalog.CreateRuntimeColorMaterial("Ascent wake",color,.5f,.2f,true);
            if (!material) return;
            int kind=item.id=="road-100" ? 0 : item.id[^1]-'0';
            trails=new TrailRenderer[kind switch {1=>3, 2 or 3=>2, _=>1}];
            for(int i=0;i<trails.Length;i++)
            {
                var wake = new GameObject("Ascent wake").transform;
                wake.SetParent(transform,false);
                float side=(i-(trails.Length-1)*.5f);
                wake.localPosition = new Vector3(side*.31f,-.35f+(kind==3?side*.21f:0),-.2f);
                var trail = trails[i] = wake.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = material;
                trail.time = kind switch {1=>.14f,2=>.18f,3=>.24f,4=>.12f,_=>.16f};
                trail.minVertexDistance = .18f;
                trail.numCornerVertices=2;
                trail.widthCurve=kind switch {
                    3=>new AnimationCurve(new Keyframe(0,.055f),new Keyframe(.5f,.09f),new Keyframe(1,0)),
                    4=>new AnimationCurve(new Keyframe(0,.14f),new Keyframe(.25f,.035f),new Keyframe(.6f,.071f),new Keyframe(1,0)),
                    _=>AnimationCurve.Linear(0,kind==1?.04f:.066f,1,0)
                };
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
            }
        }
    }

    bool IsEmote => reward!=null && (reward.id=="road-150" || reward.id.StartsWith("emote-",System.StringComparison.Ordinal));

    void React()
    {
        if (!reaction) reaction=AscentMark.InWorld(transform,reward,false);
    }

    internal void SetRespawning(bool waiting)
    {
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
        else if (IsEmote) React();
    }

    void OnDestroy()
    {
        if (!material) return;
        if (Application.isPlaying) Destroy(material);
        else DestroyImmediate(material);
    }
}
