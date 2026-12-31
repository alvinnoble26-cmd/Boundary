#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using UnityEngine;

public sealed class CosmicFieldVisual : MonoBehaviour
{
    private LineRenderer ring, line, secondRing;
    private Transform core, ribbons, upperBlades;
    private static readonly Color Ember = new(1f,.28f,.065f);
    private static readonly Color Ice = new(.19f,.94f,1f);
    private static readonly Color Orchid = new(.92f,.21f,.76f);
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
    private LineRenderer[] stormBands;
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
            visual.line.positionCount=33;
            visual.stormBands=new[] { visual.MakeLine("Flux boundary", 35, .14f),
                visual.MakeLine("Flux depth", 35, .14f), visual.MakeLine("Flux pulse", circle.Length, .2f) };
            foreach (var band in visual.stormBands) band.enabled=false;
        }
        if (field.ability == AbilityId.AccretionJet) visual.line.positionCount=13;
        if (field.ability == AbilityId.AccretionJet)
        {
            visual.stormBands = new LineRenderer[3];
            for (int i = 0; i < visual.stormBands.Length; i++)
            {
                var band = visual.MakeLine("Orbital storm band", circle.Length, 5f+i*2f);
                band.startColor = i==0 ? Ember : i==1 ? Ice : Orchid;
                band.endColor = new Color(.16f,.07f,.28f,.04f);
                visual.stormBands[i] = band;
            }
        }
        return visual;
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
                to += Vector3.up * 100;
                float windup = Mathf.Clamp01(age/fuse);
                ribbons.SetPositionAndRotation(point + Vector3.up*.2f, Quaternion.Euler(0,age*-104f,0));
                ribbons.localScale = new Vector3(radius*.72f,2f+windup*2f,radius*.72f);
                upperBlades.SetPositionAndRotation(point+Vector3.up*Mathf.Lerp(9f,2.2f,windup),Quaternion.Euler(9,age*122,11));
                upperBlades.localScale = new Vector3(radius*.65f,3.3f,radius*.65f);
                line.startColor = Ice;
                line.endColor = Ember;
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
                        float theta = band*2.1f + u*4.8f - age*(0.7f+band*.15f);
                        float r = 7f + u*12f + 11f*Mathf.SmoothStep(0f,1f,age/fuse);
                        ribbon.SetPosition(i,to + new Vector3(Mathf.Cos(theta)*r,band*1.4f+Mathf.Sin(theta*2f)*1.8f,Mathf.Sin(theta)*r));
                    }
                }
                if (finalWarning) break;
                for (int i=0;i<secondRing.positionCount;i++)
                {
                    float progress=(float)i/(secondRing.positionCount-1);
                    float angle=progress*Mathf.PI*5f-age*3f;
                    float width=(12f-0.7f*age)*(1f-progress);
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
                    float phase=i*5.3f+Mathf.Floor(age*12f);
                    float envelope=(.75f+.6f*pulse)*Mathf.Sin(t*Mathf.PI);
                    line.SetPosition(i,Vector3.Lerp(from,to,t)+
                        (across*Mathf.Sin(phase)+depth*Mathf.Cos(phase*1.3f))*envelope);
                }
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
            line.widthMultiplier = f.ability == AbilityId.Magnetar ? .46f + pulse*.38f : .16f + pulse*.20f;
        }
    }

    private void DrawFluxBoundary(Vector3 a, Vector3 b, float age, float pulse)
    {
        const float radius = ColiseumCosmicAbility.MagnetarHitRadius;
        Vector3 axis = (b-a).sqrMagnitude > .0001f ? (b-a).normalized : Vector3.up;
        Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y)>.98f ? Vector3.right : Vector3.up).normalized;
        Vector3 y = Vector3.Cross(axis,x);
        core.localScale = Vector3.one * (1.45f + .5f*pulse);
        ring.startColor = ring.endColor = line.startColor = Ice;
        secondRing.startColor = secondRing.endColor = line.endColor = Ember;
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
        var wave=stormBands[2];
        wave.enabled=true;
        float t=Mathf.Repeat(age*.9f,1);
        wave.startColor=wave.endColor=Color.Lerp(Ice,Ember,t);
        Circle(wave,Vector3.Lerp(a,b,t),x,y,radius);
    }

    internal static void MagnetarDischarge(Vector3 a, Vector3 b)
    {
        const float radius=ColiseumCosmicAbility.MagnetarHitRadius;
        Vector3 axis=(b-a).sqrMagnitude>.0001f ? (b-a).normalized : Vector3.up;
        Vector3 x=Vector3.Cross(axis,Mathf.Abs(axis.y)>.98f ? Vector3.right : Vector3.up).normalized;
        Vector3 y=Vector3.Cross(axis,x);
        ImpactJuice.Streak(a,b,Color.white,Ice,3.2f,.52f);
        int intervals=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a,b)/18f),1,8);
        for (int i=0;i<=intervals;i++)
        {
            float t=i/(float)intervals;
            Vector3 center=Vector3.Lerp(a,b,t);
            Color color=Color.Lerp(Ice,Ember,t);
            ImpactJuice.GroundBurst(center,axis,color,radius,.5f+.15f*t,2f);
            ImpactJuice.Sparks(center,Vector3.up,color,Color.white,28,22f,105f,.18f,.64f);
            for (int j=0;j<3;j++)
            {
                float angle=i*2.4f+j*2.0944f;
                Vector3 ray=x*Mathf.Cos(angle)+y*Mathf.Sin(angle);
                Vector3 knee=center+radius*(ray*.46f+axis*.14f);
                ImpactJuice.Streak(center,knee,Color.white,color,.48f,.24f);
                ImpactJuice.Streak(knee,center+ray*radius,color,Orchid,.29f,.34f);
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
            var top = point + Vector3.up * 150;
            ImpactJuice.Streak(top, point, Color.white, color, 12f, 0.8f);
            ImpactJuice.Streak(top, point, Color.white, Color.cyan, 4f, 1.1f);
            ImpactJuice.GroundBurst(point, Vector3.up, Orchid, 22f, 0.8f, 2f);
            ImpactJuice.GroundBurst(point, Vector3.up, Color.white, 12f, 0.4f, 1f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 ray = Quaternion.AngleAxis(45f*i,Vector3.up) * Vector3.forward;
                ImpactJuice.Streak(point,point + ray*(4f+i%3) + Vector3.up*(1f+i%2),i%2==0 ? Ember : Ice,Orchid,0.35f,0.32f);
            }
            var camera = Camera.main;
            if (camera) ImpactJuice.LocalShake(0.22f, 0.35f * Mathf.Clamp01(1f - Vector3.Distance(camera.transform.position, point) / 65f));
            ColiseumAudio.FieldCue("JetBlast",point);
        }
        if (id == AbilityId.WhiteDwarf)
            ColiseumAudio.Play(ColiseumAudio.Bank.dwarfCollapse, point, 0.95f, null);
        ImpactJuice.Burst(point,color,id == AbilityId.WhiteDwarf ? 34f : 17f,0.65f,1.7f);
    }
    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
#endif
