#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using UnityEngine;

public sealed class CosmicFieldVisual : MonoBehaviour
{
    private LineRenderer ring, line, secondRing;
    private Transform core, ribbons, upperBlades;
    private static readonly Color Ember = new(1f,.28f,.065f);
    private static readonly Color Ice = new(.19f,.94f,1f);
    private static readonly Color Orchid = new(.92f,.21f,.76f);
    private static readonly Color Violet = new(.44f,.24f,1f);
    private static readonly Color Gold = new(1f,.72f,.15f);
    private LineRenderer[] fieldLoops;
    private LineRenderer wireGlow, northHalo, southHalo;
    private Transform southCore;
    private Material material;
    private AudioSource gather, zone;
    private bool expiring;
    private AudioSource jetHum;
    private bool jetStarted, fieldActiveSound, poleCharged;
    private AudioSource wellEmitter;
    private AudioClip wellRelease;
    private bool wellFired, wellArrived;
    private int wellSerial = -1;
    private MeshRenderer wellCore;
    private MaterialPropertyBlock chargedCore;
    private LineRenderer[] stormBands, fluxArcs;
    private static readonly Vector2[] circle = MakeCircle();

    private static Vector2[] MakeCircle()
    {
        var points = new Vector2[49];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = i * 2f * Mathf.PI / (points.Length - 1);
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return points;
    }

    internal static CosmicFieldVisual Create(Transform owner, CosmicFieldState field)
    {
        var go = new GameObject(field.ability.ToString());
        go.transform.SetParent(owner, false);
        var visual = go.AddComponent<CosmicFieldVisual>();
        visual.material = new Material(Shader.Find("Sprites/Default"));
        visual.ring = visual.MakeLine("Field perimeter", circle.Length, 0.13f);
        visual.line = visual.MakeLine("Trajectory", 2, 0.27f);
        visual.secondRing = visual.MakeLine("Pulse", circle.Length, 0.08f);
        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.transform.SetParent(go.transform, false);
        var collider = core.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        core.GetComponent<Renderer>().sharedMaterial = visual.material;
        visual.core = core.transform;
        if (field.ability == AbilityId.AttractThrow || field.ability == AbilityId.AccretionJet)
        {
            bool well = field.ability == AbilityId.AttractThrow;
            var mesh = Resources.Load<GameObject>(well ? "Boundary/Fields/GravityWellSpirals" : "Boundary/Fields/CrescentJetBlades");
            var paint = Resources.Load<Material>("Boundary/Fields/IonRibbons");
            var scale = owner.lossyScale;
            go.transform.localScale = new Vector3(1f/scale.x,1f/scale.y,1f/scale.z);
            visual.ribbons = new GameObject(well ? "Attract spiral blades" : "Jet crescents").transform;
            visual.ribbons.SetParent(go.transform,false);
            Instantiate(mesh,visual.ribbons,false);
            MaterialPropertyBlock spectrum = null;
            if (well)
            {
                spectrum = new MaterialPropertyBlock();
                spectrum.SetFloat("_Well",1f);
            }
            foreach (var renderer in visual.ribbons.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = paint;
                if (well) renderer.SetPropertyBlock(spectrum);
            }
            if (!well) visual.upperBlades = Instantiate(visual.ribbons,go.transform,false);
            else core.GetComponent<Renderer>().sharedMaterial = Resources.Load<Material>("Boundary/Fields/AttractCore");
        }
        if (field.ability == AbilityId.AttractThrow)
        {
            visual.wellCore = core.GetComponent<MeshRenderer>();
            visual.chargedCore = new MaterialPropertyBlock();
            visual.chargedCore.SetColor("_BaseColor", new Color(1.65f, .08f, 3.5f));
            visual.wellEmitter = ColiseumAudio.PrepareGravityWellEmitter(go);
            var audio = ColiseumAudio.Bank;
            visual.wellRelease = Resources.Load<AudioClip>("Boundary/WellImplosion");
            if (!visual.wellRelease && audio) visual.wellRelease = audio.gravityWellRelease;
            visual.stormBands = new LineRenderer[4];
            for (int i=0;i<visual.stormBands.Length;i++)
                visual.stormBands[i]=visual.MakeLine("Infall filament",circle.Length,.17f);
            visual.line.enabled = false;
        }
        if (field.ability == AbilityId.Magnetar)
        {
            var south = new GameObject("South pole", typeof(MeshFilter), typeof(MeshRenderer));
            south.GetComponent<MeshFilter>().sharedMesh = core.GetComponent<MeshFilter>().sharedMesh;
            south.GetComponent<MeshRenderer>().sharedMaterial = visual.material;
            visual.southCore = south.transform;
            visual.southCore.SetParent(go.transform, false);
            south.SetActive(false);
            visual.northHalo = visual.MakeLine("North corona", circle.Length, 1.65f);
            visual.southHalo = visual.MakeLine("South corona", circle.Length, 1.65f);
            visual.northHalo.sharedMaterial = visual.southHalo.sharedMaterial = ImpactJuice.GlowLineMaterial();
            visual.northHalo.startColor = visual.northHalo.endColor = Ice;
            visual.southHalo.startColor = visual.southHalo.endColor = new Color(.64f,.32f,1f);
            visual.southHalo.enabled = false;
            visual.line.positionCount=33;
            visual.wireGlow = visual.MakeLine("Ionized air", 33, 1.8f);
            visual.wireGlow.sharedMaterial = ImpactJuice.GlowLineMaterial();
            visual.wireGlow.startColor = new Color(.05f,.7f,1f,.55f);
            visual.wireGlow.endColor = new Color(.37f,.12f,1f,.55f);
            visual.wireGlow.enabled = false;
            visual.fieldLoops = new LineRenderer[4];
            for (int i=0; i<visual.fieldLoops.Length; i++)
            {
                var loop = visual.MakeLine("Magnetic field line", 33, .48f);
                SetFlow(loop, -1);
                loop.startColor = Ice;
                loop.endColor = Violet;
                loop.enabled = false;
                visual.fieldLoops[i] = loop;
            }
            visual.fluxArcs = new LineRenderer[4];
            for (int i = 0; i < visual.fluxArcs.Length; i++)
            {
                var arc = visual.MakeLine("Corona branch", 9, 1f);
                arc.startWidth = .19f;
                arc.endWidth = .018f;
                arc.enabled = false;
                visual.fluxArcs[i] = arc;
            }
            visual.stormBands=new[] { visual.MakeLine("Flux boundary", 35, .14f),
                visual.MakeLine("Flux depth", 35, .14f), visual.MakeLine("Flux pulse", circle.Length, .2f) };
            foreach (var band in visual.stormBands) band.enabled=false;
        }
        if (field.ability == AbilityId.AccretionJet)
        {
            visual.line.positionCount = 49;
            SetFlow(visual.line, 1);
            visual.stormBands = new LineRenderer[3];
            for (int i = 0; i < visual.stormBands.Length; i++)
            {
                var band = visual.MakeLine("Orbital storm band", circle.Length, 2f+i*.45f);
                band.sharedMaterial = ImpactJuice.GlowLineMaterial();
                band.startColor = i==0 ? Color.white : Gold;
                band.endColor = new Color(1f,.14f,.01f,.06f);
                visual.stormBands[i] = band;
            }
        }
        return visual;
    }
    private static void SetFlow(LineRenderer beam, float mode)
    {
        beam.sharedMaterial = Resources.Load<Material>("Boundary/Fields/IonRibbons");
        var properties = new MaterialPropertyBlock();
        properties.SetFloat("_Flow", mode);
        beam.SetPropertyBlock(properties);
    }

    private LineRenderer MakeLine(string label, int count, float width)
    {
        var obj = new GameObject(label);
        obj.transform.SetParent(transform, false);
        var renderer = obj.AddComponent<LineRenderer>();
        renderer.sharedMaterial = material;
        renderer.positionCount = count;
        renderer.widthMultiplier = width;
        renderer.useWorldSpace = true;
        return renderer;
    }
    private static void Circle(LineRenderer r, Vector3 center, Vector3 a, Vector3 b, float radius)
    {
        for (int i = 0; i < r.positionCount; i++)
        {
            r.SetPosition(i, center + radius * (a * circle[i].x + b * circle[i].y));
        }
    }
    internal void DrawGravityWell(CosmicFieldState well, double now)
    {
        SfxManager.Sustain(ref gather, transform, Fx.GatherLoop, well.launched ? 0 : .21f, 48);
        if (wellSerial != well.serial)
        {
            wellSerial = well.serial;
            wellFired = wellArrived = false;
            if (wellEmitter) wellEmitter.Stop();
            line.enabled = false;
            core.gameObject.SetActive(true);
            ring.enabled = secondRing.enabled = true;
        }
        if (well.launched)
        {
            float burstAge = (float)(now - well.launchTime);
            if (!wellFired)
            {
                wellFired = true;
                if (wellEmitter) wellEmitter.Stop();
                core.gameObject.SetActive(false);
                if (burstAge < .35f)
                {
                    AbilityFeedback.GravityWellDetonation(wellEmitter, wellRelease, well.first.point, 1f);
                    ImpactJuice.Burst(well.first.point, Orchid, 15f, .5f, 23f);
                    ImpactJuice.Sparks(well.first.point, well.velocity, Ice, Orchid, 48, 12f, 38f, .17f, .55f);
                }
            }
            Vector3 travel = well.second.point - well.first.point;
            float speed = CityFractureWorld.WellFlightSpeed(travel.magnitude);
            float reach = Mathf.Min(travel.magnitude, Mathf.Max(0f,burstAge)*speed);
            bool inFlight = reach < travel.magnitude;
            Vector3 head = well.first.point + well.velocity*reach;
            if (!inFlight && !wellArrived)
            {
                wellArrived = true;
                if (burstAge < travel.magnitude/speed + .2f)
                {
                    ImpactJuice.Burst(head,new Color(1.55f,.38f,2f),14f,.48f,22f);
                }
            }
            core.gameObject.SetActive(inFlight);
            ribbons.gameObject.SetActive(inFlight);
            ribbons.SetPositionAndRotation(head,Quaternion.LookRotation(well.velocity)*Quaternion.Euler(75f,burstAge*280f,0));
            ribbons.localScale = Vector3.one*1.75f;
            foreach (var band in stormBands) band.enabled=false;
            core.position = head;
            core.localScale = Vector3.one * 1.24f;
            line.enabled = inFlight;
            line.widthMultiplier=.48f;
            line.SetPosition(0,head-well.velocity*Mathf.Min(reach,11f));
            line.SetPosition(1,head);
            line.startColor = new Color(.48f,.12f,1f,.12f);
            line.endColor = new Color(1f,.8f,1f);
            bool visible = burstAge < .62f;
            ring.enabled = secondRing.enabled = visible;
            if (!visible) return;
            float progress = Mathf.Clamp01(burstAge / .62f);
            material.color = new Color(1.6f,.8f,2f,Mathf.Max(inFlight ? .86f : 0f,1f - progress));
            ring.widthMultiplier = Mathf.Lerp(.72f, .04f, progress);
            float radius = Mathf.Lerp(.4f, CityFractureRules.WellRadius, Mathf.Sqrt(progress));
            Circle(ring, well.first.point, Vector3.right, Vector3.forward, radius);
            Circle(secondRing, well.first.point, Vector3.right, Vector3.up, radius * .8f);
            return;
        }

        Vector3 center = PlayerAbilities.GravityWellPosition(well, now);
        float phase = Mathf.Repeat((float)(now - well.started) * 1.1f, 1f);
        bool full = well.siphon >= CityFractureWorld.WellVolleyCount;
        Color glow = full ? new Color(.68f, .08f, 1f) : Ice;
        wellCore.SetPropertyBlock(full ? chargedCore : null);
        material.color = full ? Color.Lerp(new Color(1.5f, .12f, 3.5f), Color.white, .18f + .12f * Mathf.Sin(phase * Mathf.PI * 2f)) : Color.white;
        ribbons.gameObject.SetActive(true);
        transform.position = center;
        ribbons.SetPositionAndRotation(center,Quaternion.Euler(24f,(float)(now-well.started)*95f,18f));
        float age=(float)(now-well.started);
        float bloom=Mathf.SmoothStep(.12f,1f,Mathf.Clamp01(age*2.5f));
        float disc=bloom;
        for (int j=0;j<stormBands.Length;j++)
        {
            var band=stormBands[j];
            band.enabled=true;
            float sign=j<2 ? 1f : -1f;
            var plane=Quaternion.Euler(j<2 ? 24f : -38f,0f,j<2 ? 18f : -12f);
            float sweep=age*sign*2.5f+j*Mathf.PI;
            band.widthMultiplier=(full ? .26f : .11f)*bloom;
            band.startColor=Color.Lerp(j<2 ? Ice : Orchid,Color.white,.5f);
            band.endColor=new Color(.43f,.17f,1f,0);
            for (int k=0;k<circle.Length;k++)
            {
                float u=k/(float)(circle.Length-1);
                float theta=sweep+sign*4.8f*u;
                float r=(1.1f+u*u*(j<2 ? 10f : 7.8f))*disc;
                band.SetPosition(k,center+plane*new Vector3(r*Mathf.Cos(theta),0,r*Mathf.Sin(theta)));
            }
        }
        core.rotation = Quaternion.Euler(15,(float)(now-well.started)*95,20);
        ring.startColor = full ? glow : Ember; ring.endColor = glow;
        secondRing.startColor = Ice; secondRing.endColor = Orchid;
        ring.widthMultiplier = full ? .32f : .08f;
        core.position = center;
        core.localScale = Vector3.one * 2.38f*bloom;
        Circle(ring, center, Vector3.right, Vector3.forward, Mathf.Lerp(6.4f, .8f, phase)*disc);
        // Forked arcs collapse into the original Attract core from opposite poles.
        secondRing.loop = false;
        secondRing.widthMultiplier = .13f;
        for (int i=0;i<secondRing.positionCount;i++)
        {
            float u = i/(float)(secondRing.positionCount-1)*2f-1f;
            float jitter = Mathf.Sin(i*13.1f+Mathf.Floor((float)now*15f));
            secondRing.SetPosition(i,center+Vector3.up*(u*4.2f*disc)+
                new Vector3(jitter*.48f,0,Mathf.Sin(i*7.8f+phase*6f)*.34f)*Mathf.Abs(u));
        }
    }

    internal void Draw(CosmicFieldState f, Vector3 point, Vector3 second, double now,
        BoundaryPlayerState owner, BoundaryPlayerState enemy, float energy)
    {
        float age = Mathf.Max(0, (float)(now - f.started));
        if (f.launched)
        {
            float t = (float)(now - f.launchTime);
            point += f.velocity * t + Physics.gravity * (0.5f * t * t);
        }
        line.enabled = false;
        var color = f.ability == AbilityId.WhiteDwarf || f.ability == AbilityId.AccretionJet ?
            ColiseumResonancePillar.Orange : ColiseumResonancePillar.Cyan;
        ring.startColor = ring.endColor = line.startColor = line.endColor = color;
        secondRing.startColor = secondRing.endColor = color * 0.8f;
        core.position = point;
        float radius = f.ability == AbilityId.AccretionJet ? CityFractureRules.JetRadius : 2f;
        float fuse = f.ability == AbilityId.WhiteDwarf || f.ability == AbilityId.AccretionJet
            ? ColiseumCosmicAbility.Lifetime(f.ability) : 0f;
        bool finalWarning = fuse > 0f && age >= fuse - 1f;
        if (f.ability == AbilityId.WhiteDwarf) radius = 18f + energy;
        if (f.ability == AbilityId.WhiteDwarf)
        {
            SfxManager.Sustain(ref zone,core,Fx.ZoneLoop,.17f,36,finalWarning ? 1.17f : 1);
            if (finalWarning && !expiring) SfxManager.At(Fx.Expire,point,.55f,49);
            expiring = finalWarning;
        }
        if (finalWarning)
        {
            float contrast = Mathf.SmoothStep(0f, 1f, (age - (fuse - .45f)) / .45f);
            ring.startColor = ring.endColor = Color.Lerp(color, Color.white, .55f + .45f * contrast);
            ring.widthMultiplier = Mathf.Lerp(.4f, .45f, contrast);
            secondRing.startColor = secondRing.endColor = Color.Lerp(color * .8f, new Color(.08f, .04f, .14f), contrast);
            secondRing.widthMultiplier = Mathf.Lerp(.08f, .32f, contrast);
        }
        float pulse = 0.5f + 0.5f * Mathf.Cos(age * Mathf.PI * 4f);
        float size = f.ability == AbilityId.WhiteDwarf ? 0.6f + age * 0.22f + energy * 0.1f : 0.38f + pulse * 0.12f;
        core.localScale = Vector3.one * size;
        Circle(ring,point,Vector3.right,Vector3.forward,radius);
        Circle(secondRing,point + Vector3.up * 0.08f,Vector3.right,Vector3.forward,radius * (finalWarning ? Mathf.Clamp01(fuse - age) : 0.6f + 0.36f * pulse));
        Vector3 from = point, to = point;
        switch (f.ability)
        {
            case AbilityId.Magnetar:
                if (!poleCharged)
                {
                    poleCharged = true;
                    if (age < 1f) ColiseumAudio.FieldCue("MagnetarCharge", point);
                }
                if (!f.paired)
                {
                    core.localScale = Vector3.one * (1f+.25f*pulse);
                    Circle(northHalo,point,Vector3.right,Vector3.forward,1.1f+.18f*pulse);
                }
                if (f.paired)
                {
                    to = second;
                    DrawFluxBoundary(point, second, age, pulse);
                    if (!fieldActiveSound)
                    {
                        SfxManager.At(Fx.Anchor,second,.36f,44);
                        ColiseumAudio.FieldCue("MagnetarActive", second);
                    }
                    fieldActiveSound = true;
                }
                break;
            case AbilityId.AccretionJet:
                to += Vector3.up * CityFractureRules.JetColumnHeight;
                float windup = Mathf.Clamp01(age/fuse);
                ribbons.SetPositionAndRotation(point + Vector3.up*.2f, Quaternion.Euler(0,-age*(90f+windup*110f),0));
                ribbons.localScale = new Vector3(radius*.88f,1.7f+windup*1.4f,radius*.88f);
                upperBlades.SetPositionAndRotation(point+Vector3.up*Mathf.Lerp(9f,2.2f,windup),Quaternion.Euler(9,-age*(146f+windup*152f),11));
                upperBlades.localScale = new Vector3(radius*.65f,3.3f,radius*.65f);
                line.startColor = Color.white;
                line.endColor = Ember;
                core.localScale = Vector3.one * (.55f + windup * windup * 1.4f + pulse * .2f);
                if (!jetStarted && age < fuse)
                {
                    jetStarted = true;
                    jetHum = age < .9f ? ColiseumAudio.FieldCue("JetCharge",point,core) : null;
                    if (jetHum) jetHum.time = Mathf.Min(age, jetHum.clip.length - 0.01f);
                }
                if (!fieldActiveSound && age >= .8f && age < fuse)
                {
                    fieldActiveSound = true;
                    ColiseumAudio.FieldCue("JetActive",point);
                }
                for (int band = 0; band < stormBands.Length; band++)
                {
                    var ribbon = stormBands[band];
                    for (int i = 0; i < ribbon.positionCount; i++)
                    {
                        float u = i / (float)(ribbon.positionCount - 1);
                        // The inner edge rotates faster and draws inward before ignition.
                        float theta = band*2.094f + u*5.8f - (age + windup*windup) * (3.2f - 1.9f*u);
                        float r = Mathf.Lerp(2f, radius - ribbon.widthMultiplier*.5f, u) * (1f - .66f*windup*windup);
                        float height = 1.5f + u*(5f-3f*windup) + Mathf.Sin(theta*2f)*u*.7f;
                        ribbon.SetPosition(i,point + new Vector3(Mathf.Cos(theta)*r,height,Mathf.Sin(theta)*r));
                    }
                }
                if (finalWarning) break;
                for (int i=0;i<secondRing.positionCount;i++)
                {
                    float progress=(float)i/(secondRing.positionCount-1);
                    float angle=progress*Mathf.PI*5f-age*3f;
                    float width=(radius-0.7f*age)*(1f-progress);
                    secondRing.SetPosition(i,to+new Vector3(Mathf.Cos(angle)*width,-12f*progress,Mathf.Sin(angle)*width));
                }
                break;
        }
        if ((to-from).sqrMagnitude > 0.001f)
        {
            line.enabled = true;
            if (f.ability == AbilityId.Magnetar)
            {
                Vector3 axis=(to-from).normalized;
                Vector3 across=Vector3.Cross(axis,Mathf.Abs(axis.y)>.98f ? Vector3.right : Vector3.up).normalized;
                Vector3 depth=Vector3.Cross(axis,across);
                for(int i=0;i<line.positionCount;i++)
                {
                    float t=(float)i/(line.positionCount-1);
                    float seed = Mathf.Floor(age*13f);
                    float envelope = Mathf.Sin(t*Mathf.PI) * Mathf.Min(1f, (to-from).magnitude*.12f);
                    float drift = Mathf.Sin(t*11f+seed) * .61f + Mathf.Sin(i*23.7f+seed*5.3f)*.43f;
                    float jitter = Mathf.Cos(i*13.1f+seed*3.6f)*.58f;
                    Vector3 step = Vector3.Lerp(from,to,t) + (across*drift + depth*jitter)*envelope;
                    line.SetPosition(i,step);
                    wireGlow.SetPosition(i,step);
                }
            }
            else if (f.ability == AbilityId.AccretionJet)
            {
                float charge = Mathf.Clamp01(age/fuse);
                for (int i = 0; i < line.positionCount; i++)
                {
                    float t = i / (line.positionCount - 1f);
                    float phase = t * 22f + age * (7f + 4f*charge);
                    float width = Mathf.Sin(t*Mathf.PI) * (2.4f - 2f*charge);
                    line.SetPosition(i, Vector3.Lerp(from,to,t) +
                        new Vector3(Mathf.Cos(phase),0,Mathf.Sin(phase))*width);
                }
                line.widthMultiplier = 1.3f + charge*charge*3.6f + pulse*.25f;
                return;
            }
            else
            {
                for (int i = 0; i < line.positionCount; i++)
                {
                    float t = i / (line.positionCount - 1f);
                    float phase = i * 3.7f + Mathf.Floor(age * 18f);
                    var arc = new Vector3(Mathf.Sin(phase), 0, Mathf.Cos(phase * 1.3f));
                    line.SetPosition(i, Vector3.Lerp(from,to,t) + arc * (Mathf.Sin(t*Mathf.PI) * 2f));
                }
            }
            line.widthMultiplier = f.ability == AbilityId.Magnetar ? .14f + pulse*.13f : .16f + pulse*.20f;
        }
    }

    private void DrawFluxBoundary(Vector3 a, Vector3 b, float age, float pulse)
    {
        const float radius = ColiseumCosmicAbility.MagnetarHitRadius;
        Vector3 axis = (b-a).sqrMagnitude > .0001f ? (b-a).normalized : Vector3.up;
        Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y)>.98f ? Vector3.right : Vector3.up).normalized;
        Vector3 y = Vector3.Cross(axis,x);
        if (!southCore.gameObject.activeSelf) southCore.gameObject.SetActive(true);
        southCore.position = b;
        core.localScale = southCore.localScale = Vector3.one * (1.1f + .26f*pulse);
        southHalo.enabled = true;
        Vector3 spin = x*Mathf.Cos(age*3f) + y*Mathf.Sin(age*3f);
        Vector3 sideAxis = Vector3.Cross(axis,spin);
        Circle(northHalo,a,spin,(sideAxis+axis*.74f).normalized,1.18f+.16f*pulse);
        Circle(southHalo,b,spin,(sideAxis-axis*.74f).normalized,1.34f-.16f*pulse);
        ring.startColor = ring.endColor = line.startColor = Ice;
        secondRing.startColor = secondRing.endColor = Violet;
        line.startColor = line.endColor = Color.white;
        wireGlow.enabled = true;
        // Bow out between the poles, then pinch back to each contact point.
        for (int k=0; k<fieldLoops.Length; k++)
        {
            var loop = fieldLoops[k];
            loop.enabled = true;
            float angle = k*Mathf.PI*.5f + age*.58f;
            Vector3 normal = x*Mathf.Cos(angle)+y*Mathf.Sin(angle);
            float extent = Mathf.Min(radius*.82f, (b-a).magnitude*.48f) * (.92f+.08f*pulse);
            for (int i=0; i<loop.positionCount; i++)
            {
                float u = i/(loop.positionCount-1f);
                float bend = Mathf.Sin(Mathf.PI*u);
                loop.SetPosition(i,Vector3.Lerp(a,b,u) + normal*(extent*bend));
            }
        }
        ring.widthMultiplier = secondRing.widthMultiplier = .22f + .13f*pulse;
        Circle(ring,a,x,y,radius);
        Circle(secondRing,b,x,y,radius);
        // Two perpendicular capsule outlines include the rounded damage zone beyond each pole.
        for (int k=0;k<2;k++)
        {
            var edge=stormBands[k];
            edge.enabled=true;
            edge.startColor=edge.endColor=new Color(.43f,.83f,1f,.42f+.2f*pulse);
            Vector3 side=k==0 ? x : y;
            for (int i=0;i<=16;i++)
            {
                float angle=i*Mathf.PI/16;
                Vector3 offset=(side*Mathf.Cos(angle)-axis*Mathf.Sin(angle))*radius;
                edge.SetPosition(i,a+offset);
                edge.SetPosition(17+i,b-offset);
            }
            edge.SetPosition(34,a+side*radius);
        }
        // Short, tapered leaders split from the live wire in staggered bursts.
        for (int k = 0; k < fluxArcs.Length; k++)
        {
            var arc = fluxArcs[k];
            float cycle = age * 7f + k*.37f;
            float seed = Mathf.Floor(cycle) * 4.73f + k*2.4f;
            float life = cycle - Mathf.Floor(cycle);
            arc.enabled = life < .78f;
            if (!arc.enabled) continue;
            float angle = seed * 1.7f;
            Vector3 radial = x*Mathf.Cos(angle) + y*Mathf.Sin(angle);
            Vector3 origin = Vector3.Lerp(a,b,.5f + .46f*Mathf.Sin(seed));
            arc.startColor = Color.Lerp(ImpactJuice.HotWhite, Ice, life);
            arc.endColor = new Color(.57f,.36f,1f,.7f-life*.8f);
            for (int i = 0; i < arc.positionCount; i++)
            {
                float u = i / (arc.positionCount-1f);
                float jitter = Mathf.Sin(i*17.4f + seed) * Mathf.Sin(u*Mathf.PI);
                arc.SetPosition(i, origin + radial*(radius*u*Mathf.Min(1f,life*5f)*.9f)
                    + axis*(u*Mathf.Cos(seed)*2f + jitter) + y*(jitter*.48f));
            }
        }
        var wave=stormBands[2];
        wave.enabled=true;
        float t=Mathf.Repeat(age*.9f,1);
        wave.startColor=wave.endColor=Color.Lerp(Ice,Violet,t);
        Circle(wave,Vector3.Lerp(a,b,t),x,y,radius);
    }

    internal static void MagnetarDischarge(Vector3 a, Vector3 b)
    {
        const float radius=ColiseumCosmicAbility.MagnetarHitRadius;
        Vector3 axis=(b-a).sqrMagnitude>.0001f ? (b-a).normalized : Vector3.up;
        Vector3 x=Vector3.Cross(axis,Mathf.Abs(axis.y)>.98f ? Vector3.right : Vector3.up).normalized;
        Vector3 y=Vector3.Cross(axis,x);
        ImpactJuice.Streak(a,b,ImpactJuice.HotWhite,Ice,1.3f,.23f);
        // Keep short discharges between nearby contacts compact.
        float spread = Mathf.Min(radius*.48f, Vector3.Distance(a,b)*.18f);
        for (int branch=0; branch<2 && spread>.05f; branch++)
        {
            Vector3 prior = a;
            for (int step=1; step<=10; step++)
            {
                float u = step*.1f;
                float phase = step*2.37f + branch*3.14f;
                Vector3 lateral = x*Mathf.Sin(phase) + y*Mathf.Cos(phase*1.37f);
                Vector3 next = Vector3.Lerp(a,b,u) + lateral*(Mathf.Sin(u*Mathf.PI)*spread);
                ImpactJuice.Streak(prior,next,Color.white,branch==0 ? Ice : Violet,.38f,.18f+u*.17f);
                prior = next;
            }
        }
        int intervals=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a,b)/18f),1,8);
        for (int i=0;i<=intervals;i++)
        {
            float t=i/(float)intervals;
            Vector3 center=Vector3.Lerp(a,b,t);
            Color color=Color.Lerp(Ice,Violet,t);
            ImpactJuice.GroundBurst(center,axis,color,radius,.5f+.15f*t,2f);
            ImpactJuice.Sparks(center,Vector3.up,color,Color.white,28,22f,105f,.18f,.64f);
            for (int j=0;j<2;j++)
            {
                float angle=i*2.4f+j*Mathf.PI;
                Vector3 ray=x*Mathf.Cos(angle)+y*Mathf.Sin(angle);
                Vector3 knee=center+radius*(ray*.46f+axis*.14f);
                ImpactJuice.Streak(center,knee,Color.white,color,.48f,.24f);
                Vector3 tip = center + ray*radius;
                ImpactJuice.Streak(knee,tip,color,Violet,.29f,.34f);
                Vector3 fork = Vector3.Cross(axis,ray) * (radius*.31f);
                ImpactJuice.Streak(knee,Vector3.Lerp(knee,tip,.7f)+fork,Ice,color,.13f,.17f);
            }
        }
        var local=ImpactJuice.LocalPlayerRoot();
        Vector3 near=a;
        if (local)
        {
            near+=axis*Mathf.Clamp(Vector3.Dot(local.position-a,axis),0,Vector3.Distance(a,b));
            float strength=Mathf.Clamp01(1f-Vector3.Distance(near,local.position)/40f);
            if (strength>0) ImpactJuice.LocalShake(.32f,.16f*strength);
        }
        var bank=ColiseumAudio.Bank;
        if (bank) ColiseumAudio.Play(bank.structureShatter,near,.76f,null);
        SfxManager.PlayRepelExplosion(near);
    }

    internal static void Burst(AbilityId id, Vector3 point)
    {
        var color = ColiseumResonancePillar.Orange;
        if (id == AbilityId.AccretionJet)
        {
            if (Physics.Raycast(point + Vector3.up,Vector3.down,out var floor,3f,1 << 3,QueryTriggerInteraction.Ignore))
            {
                var scorch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                scorch.name = "Jet impact scorch";
                var collider = scorch.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                scorch.transform.SetPositionAndRotation(floor.point + floor.normal * 0.02f,Quaternion.FromToRotation(Vector3.up,floor.normal));
                scorch.transform.localScale = new Vector3(7f,0.006f,7f);
                var renderer = scorch.GetComponent<Renderer>();
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_BaseColor",new Color(.045f,.018f,.033f));
                tint.SetColor("_Color",new Color(.045f,.018f,.033f));
                renderer.SetPropertyBlock(tint);
                scorch.transform.SetParent(floor.transform,true);
                Destroy(scorch,2.5f);
            }
            var top = point + Vector3.up * CityFractureRules.JetColumnHeight;
            // The bright front arrives first. Blown particles and hot ejecta outlast it.
            var column = new GameObject("Accretion plasma column").AddComponent<LineRenderer>();
            SetFlow(column, 2);
            column.positionCount = 2;
            column.SetPosition(0,point);
            column.SetPosition(1,top);
            column.startWidth = column.endWidth = CityFractureRules.JetRadius * 2f;
            Destroy(column.gameObject,.48f);
            ImpactJuice.Streak(top, point, ImpactJuice.HotWhite, Gold, 1.8f, .18f);
            ImpactJuice.Sparks(top, Vector3.down, Gold, Color.white, 72, 105f, 8f, .26f, .64f);
            ImpactJuice.Sparks(point, Vector3.up, Ember, Color.white, 64, 19f, 138f, .19f, 1.15f);
            ImpactJuice.Sparks(point, Vector3.down, Ember, Gold, 42, 26f, 68f, .23f, .8f);
            ImpactJuice.Streak(top, point, Gold, Ember, 6f, 0.8f);
            ImpactJuice.Streak(top, point, Color.white, Gold, 2.8f, .96f);
            ImpactJuice.GroundBurst(point, Vector3.up, Ember, CityFractureRules.JetRadius, 0.8f, 2f);
            ImpactJuice.GroundBurst(point, Vector3.up, Gold, 6f, 0.4f, 1f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 ray = Quaternion.AngleAxis(45f*i,Vector3.up) * Vector3.forward;
                ImpactJuice.Streak(point,point + ray*(4f+i%3) + Vector3.up*(1f+i%2),i%2==0 ? Ember : Gold,Ember,0.35f,0.32f);
            }
            var camera = Camera.main;
            if (camera) ImpactJuice.LocalShake(0.22f, 0.35f * Mathf.Clamp01(1f - Vector3.Distance(camera.transform.position, point) / 65f));
            ColiseumAudio.FieldCue("JetBlast",point);
        }
        if (id == AbilityId.WhiteDwarf)
            ColiseumAudio.Play(ColiseumAudio.Bank.dwarfCollapse, point, 0.95f, null);
        ImpactJuice.Burst(point,color,id == AbilityId.WhiteDwarf ? 34f : CityFractureRules.JetRadius,0.65f,1.7f);
    }
    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
#endif
