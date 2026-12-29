using UnityEngine;

// The match owns both trajectories. Presentation has no authority or fracture colliders.
[DefaultExecutionOrder(200)]
public sealed class DysonObjectiveView : MonoBehaviour
{
    [SerializeField] private bool showDysonPedestal = true;
    [SerializeField] private Transform flagshipCore;
    private Transform absorption;
    private Material lineMaterial;
    private LineRenderer beam;
    private readonly LineRenderer[] helices = new LineRenderer[3];
    private readonly LineRenderer[] streaks = new LineRenderer[12];
    private readonly LineRenderer[] waves = new LineRenderer[3];
    private readonly LineRenderer[] flagshipRings = new LineRenderer[3];
    private readonly LineRenderer[] conduits = new LineRenderer[12];
    private readonly Vector3[] helixPoints = new Vector3[48];
    private AudioSource absorptionAudio;
    private float ringSpin;
    private bool coreCuePlayed, previousRimFlare;
    private Cam scoreCamera;
    private Vector3 cameraApproach;
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static readonly Color Violet = new(1.55f, .44f, 3.8f);
    private DysonLotusPresentation lotus;
    private Transform disk, star;
    private ColiseumRespawnPod bubble;
    private TrailRenderer solarTrail;
    private SkinAssetCatalog.FeatCosmetics appliedFeat;
    private Renderer featSkinRenderer;
    private MaterialPropertyBlock featSkinProperties;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private ParticleSystem loosePlasma;
    private AudioSource flightAudio;
    private AudioHighPassFilter flightFilter;
    private Material starCore;
    private static readonly int DrawHeat = Shader.PropertyToID("_DrawHeat");
    private Vector3 previousBall;
    private int previousCarrier;
    private float caughtAt, leftHandAt = float.NegativeInfinity;
    private StarBowView lastReceiver;
    private StarBowView predictedShot;
    private Vector3 releaseCorrection, flightSample, flightVelocity;
    private float sampleAt;
    private bool lastHeldLocally;
    private Vector3 catchOrigin;
    private double lastIgnition = -1;
    private Renderer[] hullPanels;
    private MaterialPropertyBlock illumination;
    private static readonly int Energized = Shader.PropertyToID("_EnergizedEdges");
    private Camera view;
    private LineRenderer ballRim, hullRim;
    private LineRenderer Rim(Transform parent,string label,Color color)
    {
        var obj=new GameObject(label);
        obj.transform.SetParent(parent,false);
        var line=obj.AddComponent<LineRenderer>();
        line.useWorldSpace=false;
        line.loop=true;
        line.positionCount=64;
        line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows=false;
        var mat=new Material(Resources.Load<Shader>("Boundary/ObjectiveRim"));
        mat.SetColor("_Color",color);
        parent.GetComponentInParent<ColiseumMeshLifetime>().Own(mat);
        line.sharedMaterial=mat;
        for(int i=0;i<64;i++)
        {
            float angle=i*2*Mathf.PI/64;
            line.SetPosition(i,new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0));
        }
        return line;
    }

    private void UpdateRims(bool held, bool grappleHighlight)
    {
        if (!view || !view.isActiveAndEnabled) view=Camera.main;
        if (!view) return;
        float unitsPerPixel=2*Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f)/Mathf.Max(1,view.pixelHeight);
        if (star.gameObject.activeSelf)
        {
            float ballPixel=unitsPerPixel*Vector3.Distance(view.transform.position,star.position);
            ballRim.transform.rotation=view.transform.rotation;
            float diameter=star.lossyScale.x;
            ballRim.transform.localScale=Vector3.one*Mathf.Max(grappleHighlight ? .72f : .54f,ballPixel*7f/Mathf.Max(.01f, diameter));
            ballRim.widthMultiplier=Mathf.Max(grappleHighlight ? .11f : held ? .006f : .035f,ballPixel*2.4f);
            ballRim.sharedMaterial.SetColor("_Color", grappleHighlight
                ? new Color(.38f,2.4f,3f,1f) : new Color(1.9f,1.35f,.31f,.98f));
        }
        float diskPixel=unitsPerPixel*Vector3.Distance(view.transform.position,disk.position);
        hullRim.widthMultiplier=Mathf.Max(.075f,diskPixel*2.8f);
        hullRim.transform.rotation=view.transform.rotation;
    }
    private BoundaryPlayerState localFighter, presentedCarrier;
    private PlayerAbilities localKit, carrierKit;
    private Cam localCamera;
    private static readonly Color Gold = new(2.2f, .92f, .13f);

    internal void Build(ColiseumGeometry city)
    {
        if (!flagshipCore && city.Fracture && city.Fracture.Flagship)
            flagshipCore = city.Fracture.Flagship.absorptionAnchor;
        illumination=new MaterialPropertyBlock();
        bubble=ColiseumRespawnPod.Create(gameObject.scene);
        bubble.transform.SetParent(transform,false);
        bubble.gameObject.SetActive(false);
        disk = new GameObject("Dyson scoring ship").transform;
        disk.SetParent(transform, false);
        lotus = DysonLotusPresentation.Create(disk, showDysonPedestal);
        if (lotus == null) BuildFallbackHull();
        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "Star Ball";
        var collider = core.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        star = core.transform;
        star.SetParent(transform,false);
        star.localScale = Vector3.one * (2 * StarMatchState.BallRadius);
        var solarShader=Resources.Load<Shader>("Boundary/SolarCorona");
        var lifetime=star.GetComponentInParent<ColiseumMeshLifetime>();
        for(int layer=0;layer<3;layer++)
        {
            var shell=layer==0 ? core : GameObject.CreatePrimitive(PrimitiveType.Sphere);
            if(layer!=0)
            {
                shell.name=layer==1 ? "Inner plasma" : "Outer solar corona";
                shell.transform.SetParent(star,false);
                shell.transform.localScale=Vector3.one*(layer==1 ? 1.40f : 2.05f);
                var shellCollider=shell.GetComponent<Collider>();
                shellCollider.enabled=false;
                Destroy(shellCollider);
            }
            var material=new Material(solarShader);
            material.SetFloat("_Layer",layer);
            if (layer==0) starCore=material;
            lifetime.Own(material);
            var surface=shell.GetComponent<Renderer>();
            surface.sharedMaterial=material;
            surface.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            surface.receiveShadows=false;
            surface.sortingOrder=layer;
        }
        var glow = loosePlasma = core.AddComponent<ParticleSystem>();
        glow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = glow.main;
        main.maxParticles = 42;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1,.33f,.04f,.88f), new Color(1,.92f,.51f,.9f));
        main.startSize = new ParticleSystem.MinMaxCurve(.08f,.23f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.6f,2.1f);
        main.startLifetime = .38f;
        var emission = glow.emission;
        emission.rateOverTime = 65;
        var shape = glow.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .52f;
        glow.GetComponent<ParticleSystemRenderer>().sharedMaterial = ImpactJuice.GlowMaterial();
        glow.Play();
        flightAudio = StarBowView.Source(star.gameObject, "Flight", true);
        flightFilter = star.gameObject.AddComponent<AudioHighPassFilter>();
        solarTrail=star.gameObject.AddComponent<TrailRenderer>();
        solarTrail.time=.2f; solarTrail.minVertexDistance=.15f;
        solarTrail.startWidth=.42f; solarTrail.endWidth=.025f;
        solarTrail.startColor=new Color(1,.96f,.58f,.85f); solarTrail.endColor=new Color(1,.28f,.12f,0);
        solarTrail.sharedMaterial=ImpactJuice.GlowMaterial(); solarTrail.emitting=false;
        ballRim=Rim(star,"Solar outline",new Color(1.9f,1.35f,.31f,.98f));
        hullRim=Rim(disk,"Dyson outer outline",new Color(.08f,1.65f,2f,1));
        hullRim.forceRenderingOff = lotus != null;
        hullRim.transform.localScale = Vector3.one * StarMatchState.DysonRadius;
        BuildAbsorption();
        disk.gameObject.SetActive(false);
        star.gameObject.SetActive(false);
    }

    private void BuildFallbackHull()
    {
        var hull = new ColiseumGeometry(disk, true);
        for (int i = 0; i < 24; i++)
        {
            float a = i * 15f;
            for (int band = 0; band < 3; band++)
            {
                float inner = 1.65f + band * 1.06f;
                float outer = inner + .95f;
                float height = .3f - band * .12f;
                Vector3 p = ColiseumGeometry.Polar(a + .5f, inner, height);
                Vector3 q = ColiseumGeometry.Polar(a + 14.5f, inner, height);
                Vector3 r = ColiseumGeometry.Polar(a + 14.1f, outer, height - .12f);
                Vector3 s = ColiseumGeometry.Polar(a + .9f, outer, height - .12f);
                hull.Quad(s,r,q,p, band == 1 ? ColiseumFinish.Obsidian : ColiseumFinish.Slate);
                Vector3 depth = Vector3.up * .28f;
                hull.Quad(s,r,r-depth,s-depth,ColiseumFinish.Metal);
                hull.Quad(q,p,p-depth,q-depth,band == 0 ? ColiseumFinish.Amber : ColiseumFinish.Edge);
                hull.Quad(q-depth,r-depth,s-depth,p-depth,ColiseumFinish.Obsidian);
                if (i % 3 == 0)
                    hull.Box(ColiseumGeometry.Polar(a, inner + .4f, height + .02f),
                        new Vector3(.09f,.1f,1.32f),Quaternion.Euler(0,a,0),ColiseumFinish.Gold);
            }
        }
        hull.Bake();
        hullPanels = hull.Root.GetComponentsInChildren<Renderer>();
        var solarShader = Resources.Load<Shader>("Boundary/SolarCorona");
        var dyson = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dyson.name = "Dyson scoring sphere";
        dyson.transform.SetParent(disk, false);
        dyson.transform.localScale = Vector3.one * (2f * StarMatchState.DysonRadius);
        var dysonCollider = dyson.GetComponent<Collider>();
        dysonCollider.enabled = false;
        Destroy(dysonCollider);
        var dysonMaterial = new Material(solarShader);
        dysonMaterial.SetFloat("_Layer", 3f);
        disk.GetComponentInParent<ColiseumMeshLifetime>().Own(dysonMaterial);
        var dysonRenderer = dyson.GetComponent<Renderer>();
        dysonRenderer.sharedMaterial = dysonMaterial;
        dysonRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dysonRenderer.receiveShadows = false;
    }

    private void UpdateFeatCosmetics()
    {
        var feat = SkinAssetCatalog.LocalPracticeFeat();
        if (feat != appliedFeat)
        {
            appliedFeat = feat;
            solarTrail.startColor = feat?.trailStart ?? new Color(1, .96f, .58f, .85f);
            solarTrail.endColor = feat?.trailEnd ?? new Color(1, .28f, .12f, 0f);
            hullRim.sharedMaterial.SetColor("_Color", feat?.dysonRim ?? new Color(.08f, 1.65f, 2f, 1f));
        }

        if (feat == null || featSkinRenderer) return;
        var local = localFighter;
        if (!local || !local.isOwner || local.IsCpu) return;
        var capsule = local.transform.Find("Visual/Tilt/Capsule");
        if (!capsule || !capsule.TryGetComponent(out Renderer body)) return;
        featSkinRenderer = body;
        featSkinProperties ??= new MaterialPropertyBlock();
        body.GetPropertyBlock(featSkinProperties);
        featSkinProperties.SetColor(BaseColor, feat.skinTint);
        body.SetPropertyBlock(featSkinProperties);
    }

    private StarMatchState lastAudioState;
    private bool fullyCharged, bounced;
    private Vector3 lastTravel;
    private PlayerAbilities releasedBy;
    private float releaseAt;
    private Vector3 releasePoint;

    private void ObjectiveAudio(BoundaryMatchController match, StarMatchState state, bool local, float progress)
    {
        var old = lastAudioState;
        lastAudioState = state;
        if (!localFighter || Time.timeScale == 0 || !state.active) return;
        int side = match.Side(localFighter);
        if (state.bubble && !old.bubble) SfxManager.At(Fx.Spawn, state.ball, .55f, 95);
        if (old.active && state.carrier != old.carrier)
        {
            bounced = false;
            if (state.carrier != 0)
            {
                SfxManager.At(Fx.Catch, state.ball, .39f, 32);
                if (!local) SfxManager.Cue(side * state.carrier > 0 ? Fx.Possess : Fx.Opponent, .37f);
            }
        }
        if (releasedBy && Time.unscaledTime >= releaseAt)
        {
            // Allow the existing throw presentation to arrive before classifying a drop.
            if (releasedBy.LastDischarge < releaseAt - .42f && state.carrier == 0 && !state.energized && !state.bubble)
                SfxManager.At(Fx.Fumble, releasePoint,.5f,58);
            releasedBy = null;
        }
        bool full = local && progress >= .999f;
        if (full && !fullyCharged) SfxManager.Cue(Fx.Full,.34f);
        fullyCharged = full;
        if (old.active && !state.WinningIgnition && (state.cyanScore > old.cyanScore || state.orangeScore > old.orangeScore))
        {
            bool ours = side > 0 ? state.cyanScore > old.cyanScore : state.orangeScore > old.orangeScore;
            SfxManager.Cue(ours ? Fx.Score : Fx.Concede,.43f);
        }
        if (old.energized && !state.energized && !state.WinningIgnition &&
            (state.cyanScore == 1 || state.orangeScore == 1)) SfxManager.Cue(Fx.Point,.47f);
        Vector3 delta = state.ball - old.ball;
        if (!state.energized && !state.bubble && state.carrier == 0 && old.carrier == 0 &&
            !bounced && lastTravel.y < -.07f && delta.y > .03f && delta.sqrMagnitude < 9)
        {
            bounced = true;
            SfxManager.At(Fx.Bounce, state.ball,.32f,42);
        }
        if (delta.sqrMagnitude > .00001f) lastTravel = delta;
    }

    private void LateUpdate()
    {
        var match = BoundaryMatchController.Instance;
        if (!match || !disk)
        {
            ClearCarrier();
            return;
        }
        var state = match.Stars;
        if (match.CinematicPaused && !state.energized) return;
        bool fresh = disk.gameObject.activeSelf != state.active;
        if (fresh) disk.gameObject.SetActive(state.active);
        bubble.Contain(state.ball,state.active && state.bubble && !state.energized);
        if (!state.active)
        {
            ClearCarrier();
            previousCarrier = 0;
            lastAudioState = default;
            releasedBy = null;
            star.gameObject.SetActive(false);
            ResetAbsorption();
            return;
        }
        float age = state.IgnitionAge(match.CinematicTime);
        bool showStar = !state.energized || age < StarMatchState.IgnitionEnd;
        if (star.gameObject.activeSelf != showStar) star.gameObject.SetActive(showStar);
        if(state.carrier!=previousCarrier && state.carrier!=0)
        {
            caughtAt=Time.time; catchOrigin=star.position;
            ImpactJuice.Sparks(state.ball,Vector3.up,Color.white,Gold,14,4,12,.1f,.23f);
        }
        if(fresh || state.bubble || Vector3.Distance(previousBall,state.ball)>12f || previousCarrier!=state.carrier)
            solarTrail.Clear();
        solarTrail.emitting=state.carrier==0 && !state.bubble && !state.energized && !fresh;
        previousBall=state.ball;
        bool justReleased = previousCarrier != 0 && state.carrier == 0;
        if (justReleased && !state.energized && !state.bubble)
        {
            releasedBy = carrierKit;
            releaseAt = Time.unscaledTime + .14f;
            releasePoint = state.ball;
        }
        previousCarrier=state.carrier;
        float smooth = 1 - Mathf.Exp(-24 * Time.unscaledDeltaTime);
        bool resetAnchor = fresh || (!state.energized && lastIgnition >= 0);
        if (!state.energized)
            disk.position = resetAnchor || (disk.position - state.ship).sqrMagnitude > 225 ? state.ship :
                Vector3.Lerp(disk.position, state.ship, smooth);
        Vector3 lastPosition = star.position;
        star.position = fresh || (star.position - state.ball).sqrMagnitude > 144 ? state.ball :
            Vector3.Lerp(star.position, state.ball, smooth);
        if (!localFighter || !localFighter.isSpawned || !localFighter.isOwner)
        {
            localFighter = BoundaryPlayerState.LocalHuman(gameObject.scene);
            localKit = localFighter ? localFighter.GetComponent<PlayerAbilities>() : null;
            localCamera = localFighter ? localFighter.GetComponentInChildren<Cam>(true) : null;
        }
        UpdateFeatCosmetics();
        if (!presentedCarrier || !presentedCarrier.isSpawned || !match.CarryingStar(presentedCarrier))
        {
            ClearCarrier();
            var roster = BoundaryPlayerState.Fighters;
            for (int i = 0; state.carrier != 0 && i < roster.Count; i++)
            {
                var candidate = roster[i];
                if (!candidate || !candidate.isSpawned || candidate.gameObject.scene != gameObject.scene ||
                    !match.CarryingStar(candidate)) continue;
                presentedCarrier = candidate;
                carrierKit = candidate.GetComponent<PlayerAbilities>();
                break;
            }
        }
        bool charging = state.chargeStarted > 0;
        float progress = charging ? Mathf.Clamp01((float)(match.NetworkTime-state.chargeStarted)/StarMatchState.ChargeSeconds) : 0;
        bool heldLocally = presentedCarrier && presentedCarrier == localFighter;
        ObjectiveAudio(match, state, heldLocally, progress);
        var heldBow = carrierKit ? carrierKit.PresentBow(true, heldLocally ? localCamera : null, charging, progress) : null;
        star.localScale = Vector3.one * (heldBow ? (heldLocally ? .092f : .16f) : 2*StarMatchState.BallRadius);
        if (heldBow && heldBow.PreviewingShot)
        {
            star.position = heldBow.PreviewPosition;
            float distance = Vector3.Distance(heldBow.Muzzle, star.position);
            star.localScale = Vector3.one * Mathf.Clamp(.092f + distance * .13f, .092f, 2f * StarMatchState.BallRadius);
            solarTrail.emitting = true;
        }
        else if (heldBow)
        {
            float settle = Mathf.SmoothStep(0,1,(Time.time-caughtAt)/.13f);
            star.position = Vector3.Lerp(catchOrigin, heldBow.Chamber, settle);
        }
        if (justReleased)
        {
            predictedShot = lastReceiver && lastReceiver.PreviewingShot ? lastReceiver : null;
            if (lastHeldLocally) leftHandAt = predictedShot ? predictedShot.ReleasedAt : Time.time;
            if (predictedShot)
            {
                flightSample = state.ball;
                flightVelocity = predictedShot.PreviewVelocity;
                sampleAt = Time.time;
                releaseCorrection = predictedShot.PreviewPosition - flightSample;
            }
        }
        if (heldBow || state.bubble || state.energized || fresh) predictedShot = null;
        if (match.isServer && !heldBow && !state.energized && !state.bubble)
        {
            // Host and Playground already have the current physics state on every fixed tick.
            float ahead = Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime);
            Vector3 delta = StarMatchState.BallisticDisplacement(match.ServerBallVelocity, StarMatchState.BallGravity, ahead);
            if (predictedShot)
            {
                // Start at the visible bore, then converge to the server path in flight.
                if (justReleased) releaseCorrection = predictedShot.PreviewPosition - (state.ball + delta);
                float blend = Mathf.SmoothStep(1f, 0f, (Time.time - sampleAt) / .12f);
                if (blend <= 0f || Vector3.Dot(match.ServerBallVelocity, predictedShot.PreviewVelocity) <= 0f)
                    predictedShot = null;
                else
                    delta += releaseCorrection * blend;
            }
            float distance = delta.magnitude;
            star.position = state.ball;
            if (distance > .0001f)
            {
                Vector3 direction = delta / distance;
                if (match.CastObjectiveSurface(state.ball, StarMatchState.BallRadius, direction, distance, out var hit))
                    distance = Mathf.Max(0f, hit.distance - .005f);
                star.position += direction * distance;
            }
        }
        else if (predictedShot)
        {
            float elapsed = Time.time - sampleAt;
            if (state.ball != flightSample)
            {
                // Restart the prediction from each accepted sample, retaining the visible
                // position on receipt. The correction dissipates between server updates.
                flightVelocity = Vector3.ClampMagnitude((state.ball-flightSample)/Mathf.Max(.0125f,elapsed),90f);
                releaseCorrection = lastPosition + flightVelocity * Time.deltaTime - state.ball;
                sampleAt = Time.time;
                flightSample = state.ball;
                elapsed = 0;
            }
            Vector3 step = StarMatchState.BallisticDisplacement(flightVelocity, StarMatchState.BallGravity, elapsed);
            // Limit reconciliation speed so an early local preview cannot cancel the launch velocity.
            releaseCorrection = Vector3.MoveTowards(releaseCorrection, Vector3.zero, 8f * Time.deltaTime);
            step += releaseCorrection;
            float length = step.magnitude;
            if (length > .0001f && match.CastObjectiveSurface(flightSample, StarMatchState.BallRadius,
                step / length, length, out var contact))
                step *= Mathf.Max(0f, contact.distance - .005f) / length;
            star.position = flightSample + step;
            if (elapsed > .16f) predictedShot = null;
        }
        lastReceiver = heldBow;
        lastHeldLocally = heldLocally;
        if (!heldBow && !state.energized && !state.bubble)
        {
            // The first-person nock is within arm's reach. Grow back to arena size
            // after it clears the eye so the corona never covers the flight path.
            float clearance = view ? Vector3.Distance(view.transform.position,star.position) : 6f;
            float expand = Mathf.Min(Mathf.InverseLerp(.55f,5f,clearance),
                Mathf.InverseLerp(0,.055f,Time.time-leftHandAt));
            float diameter = Mathf.Lerp(.091f,2*StarMatchState.BallRadius,expand);
            if (Time.time-leftHandAt < .35f) diameter = Mathf.Min(diameter, Mathf.Max(.016f,clearance*.13f));
            star.localScale = Vector3.one * diameter;
        }
        bool showPlasma = !heldBow && (!view || (view.transform.position-star.position).sqrMagnitude > 16);
        if (showPlasma && !loosePlasma.isPlaying) loosePlasma.Play();
        else if (!showPlasma && loosePlasma.isPlaying) loosePlasma.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        starCore.SetFloat(DrawHeat, heldBow ? heldBow.Tension : 0);
        float speed = (star.position-lastPosition).magnitude / Mathf.Max(.001f,Time.unscaledDeltaTime);
        if (solarTrail.emitting && speed > .6f && flightAudio.clip)
        {
            if (!flightAudio.isPlaying) flightAudio.Play();
            float verticalSpeed = Mathf.Abs(star.position.y-lastPosition.y) / Mathf.Max(.001f,Time.unscaledDeltaTime);
            float rush = Mathf.InverseLerp(1,32,speed) * Mathf.Lerp(.22f,1f,Mathf.InverseLerp(.3f,6f,verticalSpeed));
            flightFilter.cutoffFrequency = Mathf.Lerp(1300f,120f,rush);
            flightAudio.volume = Mathf.Lerp(.08f,.6f,rush);
            flightAudio.pitch = Mathf.Lerp(.82f,1.5f,rush);
        }
        else if (flightAudio.isPlaying) flightAudio.Stop();
        double shotTime = state.energized ? match.CinematicTime : match.NetworkTime;
        float shotDelta = state.energized ? Time.unscaledDeltaTime : Time.deltaTime;
        disk.Rotate(0, (lotus == null && state.energized ? 70 : 3) * shotDelta, 0);
        float visualTime = (float)(shotTime % 360d);
        if (state.energized)
        {
            star.position = state.ship;
            star.localScale *= 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(0f, StarMatchState.IgnitionEnd, age));
            PresentIgnition(state, age, visualTime, match.OverthrowActive && state.WinningIgnition);
        }
        else
        {
            ResetAbsorption();
            RenderFlagship(visualTime, 0f, 0f);
        }
        lotus?.Render(shotDelta, shotTime, state.energized && age < StarMatchState.CoreAbsorbed,
            age, appliedFeat?.dysonRim);
        bool grappleHighlight = state.carrier == 0 && !state.energized &&
            localKit && localKit.HighlightGrappleStar;
        UpdateRims(heldLocally, grappleHighlight);
        bool flaring = state.energized && age < StarMatchState.CoreAbsorbed;
        hullRim.forceRenderingOff = lotus != null && !flaring;
        if (flaring)
        {
            illumination.Clear();
            illumination.SetColor(Tint, Color.Lerp(Gold, Violet, .45f + .35f * Mathf.Sin(age * 12f)));
            hullRim.SetPropertyBlock(illumination);
        }
        else if (previousRimFlare) hullRim.SetPropertyBlock(null);
        previousRimFlare = flaring;
    }

    private void ResetAbsorption()
    {
        if (lastIgnition < 0) return;
        lastIgnition = -1;
        scoreCamera = null;
        disk.localScale = Vector3.one;
        absorption.gameObject.SetActive(false);
        if (hullPanels != null)
            foreach (var panel in hullPanels) panel.SetPropertyBlock(null);
    }

    private void ClearCarrier()
    {
        if (carrierKit) carrierKit.PresentBow(false, presentedCarrier == localFighter ? localCamera : null, false, 0);
        presentedCarrier = null;
        carrierKit = null;
    }

    private void OnDisable()
    {
        ClearCarrier();
        if (disk) ResetAbsorption();
        if (absorptionAudio) absorptionAudio.Stop();
    }

    private void PresentIgnition(StarMatchState state, float age, float visualTime, bool winning)
    {
        Vector3 home = state.ship;
        Vector3 core = AbsorptionCore(home, flagshipCore);
        if (lastIgnition != state.ignitionTime)
        {
            lastIgnition = state.ignitionTime;
            coreCuePlayed = false;
            var local = BoundaryPlayerState.LocalHuman(gameObject.scene);
            scoreCamera = local ? local.GetComponentInChildren<Cam>(true) : null;
            var camera = scoreCamera ? scoreCamera.GameplayCamera : null;
            cameraApproach = camera ? Vector3.ProjectOnPlane(camera.transform.position - home, Vector3.up).normalized
                : Vector3.back;
            if (cameraApproach.sqrMagnitude < .1f)
                cameraApproach = Vector3.ProjectOnPlane(home - core, Vector3.up).normalized;
            if (cameraApproach.sqrMagnitude < .1f) cameraApproach = Vector3.back;
        }
        disk.position = AbsorptionPosition(home, core, age);
        disk.localScale = Vector3.one * AbsorptionScale(age);
        float power = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StarMatchState.IgnitionEnd, .78f, age)) *
            (1f - Mathf.InverseLerp(StarMatchState.CoreAbsorbed, StarMatchState.AbsorptionEnd, age));
        float surge = age < StarMatchState.CoreAbsorbed ? 0f :
            1f - Mathf.InverseLerp(StarMatchState.CoreAbsorbed, StarMatchState.AbsorptionEnd, age);
        float ramp = Mathf.Clamp(age - StarMatchState.IgnitionEnd, 0f, StarMatchState.AbsorptionEnd - StarMatchState.IgnitionEnd);
        ringSpin = Mathf.Repeat(ringSpin + power * (35f + 155f * ramp) * Time.unscaledDeltaTime, 360f);
        RenderFlagship(visualTime, power, surge);
        RenderAbsorption(home, core, age);
        if (hullPanels != null)
        {
            illumination.Clear();
            illumination.SetVector(Energized, new Vector4(Gold.r, Gold.g, Gold.b,
                (1f - Mathf.InverseLerp(StarMatchState.SiphonStart, StarMatchState.CoreAbsorbed, age)) * 5f));
            foreach (var panel in hullPanels) panel.SetPropertyBlock(illumination);
        }
        if (!coreCuePlayed && age >= StarMatchState.CoreAbsorbed)
        {
            coreCuePlayed = true;
            if (age < StarMatchState.CoreAbsorbed + .25f)
                ColiseumAudio.PlayDysonAbsorption(absorptionAudio, core);
        }
        if (scoreCamera)
            scoreCamera.ApplyDysonShot(home, core, cameraApproach, age, winning);
    }

    private void BuildAbsorption()
    {
        var effects = new GameObject("Dyson absorption");
        effects.transform.SetParent(transform, false);
        absorption = effects.transform;
        lineMaterial = ImpactJuice.CreateLineMaterial(effects);
        beam = MakeLine(absorption, "Tractor plasma", 2);
        for (int i = 0; i < helices.Length; i++)
            helices[i] = MakeLine(absorption, "Tractor helix", 48);
        for (int i = 0; i < streaks.Length; i++)
            streaks[i] = MakeLine(absorption, "Plasma streak", 2);
        for (int i = 0; i < waves.Length; i++)
            waves[i] = MakeRing(absorption, "Siphon distortion");
        var audio = new GameObject("Flagship absorption audio");
        audio.transform.SetParent(transform, false);
        absorptionAudio = ColiseumAudio.PrepareDysonAbsorption(audio);
        effects.SetActive(false);

        if (flagshipCore) return;
        // The runtime-built arena has no authored flagship binding.
        var flagship = new GameObject("Central void flagship").transform;
        flagship.SetParent(transform, false);
        flagship.position = new Vector3(0f, 101f, 0f);
        var armor = new ColiseumGeometry(flagship, true);
        for (int i = 0; i < 24; i++)
        {
            float a = 15f * i + .6f;
            float b = 15f * (i + 1) - .6f;
            Vector3 innerA = ColiseumGeometry.Polar(a, 6f, -3f);
            Vector3 innerB = ColiseumGeometry.Polar(b, 6f, -3f);
            Vector3 edgeA = ColiseumGeometry.Polar(a, 28f, 2f);
            Vector3 edgeB = ColiseumGeometry.Polar(b, 28f, 2f);
            Vector3 upperA = ColiseumGeometry.Polar(a, 12f, 10f);
            Vector3 upperB = ColiseumGeometry.Polar(b, 12f, 10f);
            armor.Quad(innerA, innerB, edgeB, edgeA, i % 3 == 0 ? ColiseumFinish.Metal : ColiseumFinish.Violet);
            armor.Quad(edgeA, edgeB, upperB, upperA, ColiseumFinish.Obsidian);
            armor.Tri(upperA, upperB, Vector3.up * 12f, ColiseumFinish.Slate);
            if (i % 2 == 0)
            {
                var conduit = conduits[i / 2] = MakeLine(flagship, "Ventral conduit", 3);
                conduit.SetPosition(0, innerA + Vector3.down * .18f);
                conduit.SetPosition(1, Vector3.Lerp(innerA, edgeA, .64f) + Vector3.down * .2f);
                conduit.SetPosition(2, Vector3.Lerp(innerB, edgeB, .9f) + Vector3.down * .2f);
            }
        }
        armor.Bake();
        flagshipCore = new GameObject("Ventral core").transform;
        flagshipCore.SetParent(flagship, false);
        flagshipCore.localPosition = Vector3.down * 3.2f;
        for (int i = 0; i < flagshipRings.Length; i++)
            flagshipRings[i] = MakeRing(flagshipCore, "Suspended flagship ring");
    }

    private LineRenderer MakeLine(Transform parent, string label, int count)
    {
        var obj = new GameObject(label);
        obj.transform.SetParent(parent, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = count;
        line.sharedMaterial = lineMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private LineRenderer MakeRing(Transform parent, string label)
    {
        var line = MakeLine(parent, label, 48);
        line.loop = true;
        for (int i = 0; i < line.positionCount; i++)
            line.SetPosition(i, ColiseumGeometry.Polar(i * 360f / line.positionCount, 1f, 0f));
        return line;
    }

    private void LightLine(LineRenderer line, Color tint, float alpha, float width)
    {
        line.enabled = alpha > .001f;
        if (!line.enabled) return;
        illumination.Clear();
        tint.a = alpha;
        illumination.SetColor(Tint, tint);
        line.SetPropertyBlock(illumination);
        line.widthMultiplier = width;
    }

    public static Vector3 AbsorptionCore(Vector3 home, Transform core) =>
        core ? core.position : home + Vector3.up * 55f;

    public static Vector3 AbsorptionPosition(Vector3 home, Vector3 core, float age)
    {
        float lift = Mathf.InverseLerp(StarMatchState.SiphonStart, StarMatchState.CoreAbsorbed, age);
        if (age >= StarMatchState.CoreAbsorbed)
            return age == StarMatchState.CoreAbsorbed ? core : home;
        // Lift clear of the scoring deck before converging on a low ventral anchor.
        float clearance = Mathf.Max(0f, 7f - (core.y - home.y));
        return Vector3.Lerp(home, core, lift * lift) + Vector3.up * (4f * lift * (1f - lift) * clearance);
    }

    public static float AbsorptionScale(float age)
    {
        if (age < StarMatchState.IgnitionEnd)
            return 1f + .24f * Mathf.Sin(Mathf.PI * age / StarMatchState.IgnitionEnd);
        if (age < StarMatchState.CoreAbsorbed)
            return Mathf.Lerp(1f, .07f, Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(.77f, StarMatchState.CoreAbsorbed, age)));
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.26f, StarMatchState.AbsorptionEnd, age));
    }

    private void RenderFlagship(float time, float power, float surge)
    {
        if (!flagshipRings[0]) return;
        Color energy = Color.Lerp(Gold, Violet, Mathf.Clamp01(power + surge));
        for (int i = 0; i < flagshipRings.Length; i++)
        {
            var ring = flagshipRings[i];
            float turn = time * (13f + i * 6f) + ringSpin;
            ring.transform.localRotation = Quaternion.Euler(11f * i, turn * (i % 2 == 0 ? 1f : -1f), 0);
            ring.transform.localPosition = Vector3.down * (.6f + i * 1.3f);
            ring.transform.localScale = Vector3.one * (3.3f + i * 5f + power * (1.5f + i * .55f));
            LightLine(ring, energy * (1f + 1.4f * surge), .66f, .16f + .22f * power);
        }
        for (int i = 0; i < conduits.Length; i++)
        {
            float pulse = power * (.55f + .45f * Mathf.Sin(time * 13f - i * .7f));
            LightLine(conduits[i], Color.Lerp(Gold, Violet, pulse) * (1f + surge), .82f, .24f + surge * .2f);
        }
    }

    private void RenderAbsorption(Vector3 home, Vector3 core, float age)
    {
        bool active = age < StarMatchState.AbsorptionEnd;
        if (absorption.gameObject.activeSelf != active) absorption.gameObject.SetActive(active);
        if (!active) return;
        Vector3 orb = disk.position;
        float ignition = 1f - Mathf.InverseLerp(0f, StarMatchState.IgnitionEnd, age);
        float power = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StarMatchState.IgnitionEnd, .78f, age));
        float after = Mathf.InverseLerp(StarMatchState.CoreAbsorbed, StarMatchState.AbsorptionEnd, age);
        float beamAlpha = power * (1f - after);
        Vector3 endpoint = age < StarMatchState.CoreAbsorbed ? orb : Vector3.Lerp(core, home, Mathf.Min(1f, after * 2f));
        beam.SetPosition(0, absorption.InverseTransformPoint(core));
        beam.SetPosition(1, absorption.InverseTransformPoint(endpoint));
        LightLine(beam, new Color(2.3f, 1.28f, 3.25f), beamAlpha * .8f, .2f + beamAlpha * 1.05f);
        Vector3 axis = (home - core).normalized;
        Vector3 side = Vector3.Cross(axis, Vector3.forward).normalized;
        Vector3 up = Vector3.Cross(axis, side);
        for (int i = 0; i < helices.Length; i++)
        {
            var ribbon = helices[i];
            LightLine(ribbon, i % 2 == 0 ? Violet : Gold, beamAlpha * .85f, .23f + power * .24f);
            if (!ribbon.enabled) continue;
            for (int n = 0; n < helixPoints.Length; n++)
            {
                float f = n / (helixPoints.Length - 1f);
                float angle = f * 32f + i * 2.0944f - age * 11f;
                float radius = Mathf.Sin(f * Mathf.PI) * (2.3f + f * 2f);
                Vector3 offset = radius * (Mathf.Cos(angle) * side + Mathf.Sin(angle) * up);
                helixPoints[n] = absorption.InverseTransformPoint(Vector3.Lerp(core, endpoint, f) + offset);
            }
            ribbon.SetPositions(helixPoints);
        }

        bool lifting = age >= StarMatchState.SiphonStart && age < StarMatchState.CoreAbsorbed;
        for (int i = 0; i < streaks.Length; i++)
        {
            float phase = Mathf.Repeat((age - StarMatchState.SiphonStart) * 3.3f + i / 12f, 1f);
            Vector3 spark = lifting ? orb + axis * (1f + phase * 12f) : home;
            float radius = lifting ? .4f + phase * 3.3f : 2f + ignition * 12f;
            Vector3 tip = ColiseumGeometry.Polar(i * 30f + age * 38f, radius, i % 3 * .42f);
            streaks[i].SetPosition(0, absorption.InverseTransformPoint(spark + tip));
            streaks[i].SetPosition(1, absorption.InverseTransformPoint(spark + tip * .56f +
                (lifting ? axis * 2.7f : Vector3.zero)));
            LightLine(streaks[i], i % 2 == 0 ? Gold : Violet, lifting ? 1f - phase : ignition, .21f);
        }
        for (int i = 0; i < waves.Length; i++)
        {
            float phase = Mathf.Repeat(age * 2.6f + i / 3f, 1f);
            float opacity = lifting ? (1f - phase) * .7f : ignition;
            float radius = lifting ? 1f + phase * 7f : 1f + ignition * (9f + 3f * i);
            Vector3 center = lifting ? orb + axis * (phase * 15f + i * 1.4f) : home;
            if (age >= StarMatchState.CoreAbsorbed)
            {
                float wave = Mathf.Clamp01(after * 1.45f - i * .16f);
                radius = 6f + wave * 76f;
                center = core + Vector3.up * i * 1.4f;
                opacity = wave > 0f ? (1f - wave) * .92f : 0f;
            }
            waves[i].transform.position = center;
            waves[i].transform.localScale = Vector3.one * radius;
            LightLine(waves[i], i % 2 == 0 ? Violet : Gold, opacity, .36f + after * .8f);
        }
    }
}
