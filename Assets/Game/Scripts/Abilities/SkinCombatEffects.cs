using UnityEngine;

// The same local cast/observer callbacks that already render a dash, teleport,
// grapple or swipe invoke these cosmetics. They never own a hit or move a player.
internal sealed class SkinCombatEffects : MonoBehaviour
{
    private const string Bank = "Boundary/SolarBlaster/";
    internal const string ShaderPath = "Boundary/SkinCombat";
    private enum Motif { Bubble, Scrap, Scale, Moth, Ribbon, Ink, Sketch }

    private ParticleSystem trail;
    private Transform fighter;
    private Vector3 previous, forward;
    private float startTime, duration;
    private Motif motif;
    private int emitted;
    private static readonly int Style = Shader.PropertyToID("_Style");

    private static Material Finish(Motif kind)
    {
        var material = new Material(Resources.Load<Shader>(ShaderPath));
        material.SetFloat(Style,(int)kind);
        return material;
    }

    private static void Sound(string clip, Vector3 at, float gain = .63f) =>
        SfxManager.PlayWorldClip(Resources.Load<AudioClip>(Bank+clip),at,gain,-1,38f);

    private static ParticleSystem Make(Motif kind, Vector3 point, float lifetime, bool local = false)
    {
        var go = new GameObject("Skin " + kind);
        go.transform.position = point;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = lifetime;
        main.simulationSpace = local ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        var fade = ps.colorOverLifetime;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
            new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(.94f,.46f), new GradientAlphaKey(0,1) });
        fade.enabled = true;
        fade.color = gradient;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AbilityRuntimeMaterialOwner.Track(go,Finish(kind));
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = kind == Motif.Sketch ? .52f : .13f;
        ps.Play();
        Destroy(go,lifetime);
        return ps;
    }

    // No calls to UnityEngine.Random: presentation must not affect game randomness.
    private static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, float size,
        float lifetime, float rotation, float sequence)
    {
        var particle = new ParticleSystem.EmitParams {
            position = p, velocity = v, startSize = size, startLifetime = lifetime,
            rotation = rotation, startColor = new Color(sequence,1,1,1)
        };
        ps.Emit(particle,1);
    }

    internal static SkinCombatEffects Dash(PlayerMovement movement, Vector3 direction, float activeTime)
    {
        if (Application.isBatchMode || !movement ||
            !movement.TryGetComponent<PlayerAbilities>(out var abilities)) return null;
        string skin = abilities.EquippedSkinId;
        if (!FirstPersonArmPresentation.HasGauntlets(skin)) return null;
        Motif kind = skin == "burponaut" ? Motif.Bubble : skin == "solmolt" ? Motif.Scale : Motif.Sketch;
        var center = movement.transform.TransformPoint(0,.42f,0);
        var ps = Make(kind,center,activeTime+.68f);
        var fx = ps.gameObject.AddComponent<SkinCombatEffects>();
        fx.motif = kind;
        fx.fighter = movement.transform;
        fx.startTime = Time.time;
        fx.trail = ps;
        fx.forward = direction;
        fx.previous = center;
        fx.duration = Mathf.Max(.025f,activeTime);
        fx.Sample(0);
        Sound(skin+"Dash",center);
        // A forward dash moves away from its own trail. A few tiny particles
        // pass the edges of the owner's view, always outside the aiming area.
        if (movement.isOwner && !movement.IsCpuControlled)
        {
            var view = movement.GetComponentInChildren<Cam>(true);
            if (view && view.GameplayCamera)
                RiderEdge(view.GameplayCamera,kind == Motif.Sketch ? Motif.Scrap : kind);
        }
        return fx;
    }

    private static void RiderEdge(Camera view, Motif kind)
    {
        var ps = Make(kind,view.transform.position,.39f,true);
        ps.transform.SetParent(view.transform,false);
        ps.transform.localPosition = Vector3.zero;
        float half = Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f)*.65f;
        for (int i=0;i<12;i++)
        {
            float x = (i%2==0 ? -1 : 1)*half*view.aspect;
            Vector3 start = new Vector3(x*(.55f+.14f*Mathf.Sin(i)),half*Mathf.Cos(1.21f*i)*.84f,.65f);
            Emit(ps,start,new Vector3(x*2,.062f,-.34f),half*(.066f+.045f*(i%3)),
                .19f+.036f*(i%5),i*123f,i*.082f);
        }
    }

    private void LateUpdate()
    {
        if (!fighter || !fighter.gameObject.activeInHierarchy) { enabled=false; return; }
        Sample(Mathf.Clamp01((Time.time-startTime)/duration));
    }

    private void Sample(float progress)
    {
        int count = motif==Motif.Sketch ? 3 : motif==Motif.Bubble ? 38 : 62;
        int target = Mathf.Min(count,1+(int)(progress*count));
        Vector3 current = fighter.TransformPoint(0,.42f,0);
        int first = emitted;
        for (; emitted<target; emitted++)
        {
            Vector3 point = Vector3.Lerp(previous,current,(emitted-first+1f)/(target-first));
            if (motif==Motif.Sketch)
            {
                Emit(trail,point,Vector3.up*.12f,2.45f,.35f,-8f+emitted*4f,emitted*.5f);
                continue;
            }
            float a = emitted*2.39996f;
            float seed = Mathf.Repeat(emitted*.75488f,1f);
            Vector3 spread = new Vector3(Mathf.Cos(a),Mathf.Sin(a*3.2f),Mathf.Sin(a));
            Vector3 v = spread*1.4f-forward*(1.5f+2f*seed);
            bool bubble = motif==Motif.Bubble;
            Emit(trail,point+spread*(.31f+.33f*seed),v+Vector3.up*(bubble ? 1.7f : -.4f),
                (bubble ? .19f : .087f)*(1+seed),.32f+.25f*seed,emitted*137f,seed);
        }
        previous = current;
        if (emitted>=count) enabled=false;
    }

    internal static void InkWave(LineRenderer arc, Vector3 origin)
    {
        arc.sharedMaterial = AbilityRuntimeMaterialOwner.Track(arc.gameObject,Finish(Motif.Ink));
        arc.startColor = arc.endColor = Color.white;
        arc.widthMultiplier = .33f;
        InkScraps(origin,arc.transform.forward);
    }

    // The launch accents fly away from the line of aim. No additional star
    // objects, trails on the projectile or changes to its collision radius.
    internal static void Discharge(string skin, Vector3 muzzle, Vector3 direction)
    {
        if (Application.isBatchMode || !FirstPersonArmPresentation.HasGauntlets(skin)) return;
        Motif kind = skin == "burponaut" ? Motif.Bubble : skin == "flipshred" ? Motif.Scrap : Motif.Scale;
        var ps = Make(kind,muzzle,.5f);
        Quaternion aim = Quaternion.FromToRotation(Vector3.forward,direction);
        for (int i=0;i<15;i++)
        {
            float angle = i*2.39996f;
            Vector3 spoke = aim * new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            Vector3 v = spoke * (1.3f + i%4*.75f) + direction * (2.65f + i%5*.82f);
            if (kind == Motif.Bubble) v += Vector3.up*.92f;
            Emit(ps,muzzle+spoke*.097f,v,.052f+.026f*(i%4),.19f+.04f*(i%6),137f*i,i/15f);
        }
    }

    internal static void InkScraps(Vector3 origin, Vector3 direction)
    {
        if (Application.isBatchMode) return;
        var center = origin+direction*1.32f;
        var ps = Make(Motif.Scrap,center,.6f);
        Vector3 right = Vector3.Cross(Vector3.up,direction).normalized;
        for (int i=0;i<23;i++)
        {
            float side = (i-11)/11f;
            Vector3 v = right*(4f*side)+Vector3.up*(1f+2f*Mathf.Sin(2.6f*i))+direction*(2.5f+i%4);
            Emit(ps,center+right*side,v,.16f+.052f*(i%4),.28f+.061f*(i%5),i*139f,(i%6)*.2f);
        }
        Sound("flipshredSlice",origin,.65f);
    }

    internal static Material PaperCable(Vector3 start)
    {
        Sound("flipshredGrapple",start,.57f);
        return Finish(Motif.Ribbon);
    }

    internal static void Moths(Vector3 center, bool returning)
    {
        if (Application.isBatchMode) return;
        var ps = Make(Motif.Moth,center,.7f);
        for (int i=0;i<34;i++)
        {
            float a = i*2.39996f;
            var inner = new Vector3(Mathf.Cos(a)*.27f,.055f*i-.906f,Mathf.Sin(a)*.27f);
            var outer = inner*(2.1f+.28f*(i%6)) + new Vector3(Mathf.Sin(a),.32f,Mathf.Cos(a))*1.22f;
            float span = returning ? .18f + i%4*.023f : .42f + i%5*.034f;
            Vector3 v = (outer-inner)/span;
            Emit(ps,center+(returning ? outer : inner),returning ? -v : v,
                .28f+.08f*(i%4),span,34*Mathf.Sin(a),i/34f);
        }
        Sound(returning ? "solmoltArrive" : "solmoltDash",center,.5f);
    }
}
