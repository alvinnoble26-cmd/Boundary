using UnityEngine;
using UnityEngine.Rendering;

// Visual-only FBX rigs. Their parent supplies the layer and the gameplay pose.
// These oscillators never affect player physics, possession, or authority.
internal sealed class CharacterSkinArt : MonoBehaviour
{
    const string Folder = "CharacterSkins/";
    static readonly int Energy = Shader.PropertyToID("_Energy");
    static Material surface, glass;
    static int activeRigs;
    Transform body, model;
    Transform leftFin, rightFin, leftEye, rightEye, leftCheek, rightCheek, mouth, sun, bubbleA, bubbleB;
    Transform scarf, pageA, pageB, brush;
    Transform wingL, wingR, feelerL, feelerR;
    Renderer energized;
    MaterialPropertyBlock parameters;
    float energy, speed, gulp, flare, clock, blinkAt = -5, nextBlink = 3.15f;
    float deployment = 1, antennae = 1, glory;
    int stage = 2;
    bool counted;

    internal static GameObject Create(string id, Transform parent)
    {
        if (id == "nova" || id == "ember") return AscentSuit.Create(parent,id).gameObject;
        if (id != "burponaut" && id != "flipshred" && id != "solmolt") return null;
        var asset = Resources.Load<GameObject>(Folder + id);
        if (!asset) return null;
        if (!surface)
        {
            surface = new Material(Resources.Load<Shader>(Folder + "CapsuleSurface"))
            {
                name = "Character pigments",
                mainTexture = Resources.Load<Texture2D>(Folder + "CapsulePigments"),
                hideFlags = HideFlags.HideAndDontSave
            };
        }
        if (!glass && id == "burponaut")
            glass = new Material(Resources.Load<Shader>(Folder + "CapsuleGlass"))
            {
                name = "Stellar glass", hideFlags = HideFlags.HideAndDontSave
            };
        var root = new GameObject(id) { layer = parent ? parent.gameObject.layer : 0 };
        root.transform.SetParent(parent, false);
        var art = root.AddComponent<CharacterSkinArt>();
        art.counted = true;
        activeRigs++;
        art.Build(asset, id);
        return root;
    }

    void Build(GameObject asset, string id)
    {
        body = new GameObject("Body") { layer = gameObject.layer }.transform;
        body.SetParent(transform, false);
        model = Instantiate(asset, body, false).transform;
        model.name = "Form";
        model.gameObject.layer = gameObject.layer;
        // FBX axis conversion can differ by editor importer version.
        Vector3 forward = model.Find("ForwardAxis").localPosition;
        Vector3 up = model.Find("UpAxis").localPosition;
        model.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
        model.localScale = Vector3.one / up.magnitude;
        foreach (Transform part in model)
        {
            part.gameObject.layer = gameObject.layer;
            if (!part.TryGetComponent<MeshRenderer>(out var mesh)) continue;
            mesh.sharedMaterial = part.name is "Lens" or "Bubble0" or "Bubble1" ? glass : surface;
            mesh.shadowCastingMode = ShadowCastingMode.Off;
            mesh.receiveShadows = false;
            mesh.lightProbeUsage = LightProbeUsage.Off;
            mesh.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (part.name is "Sun" or "Carapace") energized = mesh;
        }
        if (energized) parameters = new MaterialPropertyBlock();
        if (id == "burponaut")
        {
            leftFin = Pivot("FinL"); rightFin = Pivot("FinR");
            leftEye = Pivot("EyeL"); rightEye = Pivot("EyeR");
            leftCheek = Pivot("CheekL"); rightCheek = Pivot("CheekR");
            sun = Pivot("Sun"); mouth = Pivot("Mouth");
            bubbleA = Pivot("Bubble0"); bubbleB = Pivot("Bubble1");
        }
        else if (id == "flipshred")
        {
            scarf = Pivot("Scarf"); brush = Pivot("InkArc");
            pageA = Pivot("Scrap0"); pageB = Pivot("Scrap1");
        }
        else
        {
            wingL = Pivot("WingL"); wingR = Pivot("WingR");
            feelerL = Pivot("AntennaL"); feelerR = Pivot("AntennaR");
        }
    }

    // Retain the FBX bind transform under a pivot in capsule-space axes.
    Transform Pivot(string label)
    {
        var part = model.Find(label);
        var pivot = new GameObject(label + " Pivot") { layer = gameObject.layer }.transform;
        pivot.SetParent(body, false);
        pivot.localPosition = model.localRotation * Vector3.Scale(model.localScale, part.localPosition);
        part.SetParent(pivot, false);
        part.localPosition = Vector3.zero;
        part.localRotation = model.localRotation * part.localRotation;
        part.localScale = Vector3.Scale(part.localScale, model.localScale);
        return pivot;
    }

    internal static void SetStage(GameObject root, int stage)
    {
        if (!root || !root.TryGetComponent<CharacterSkinArt>(out var rig) || !rig.wingL) return;
        int requested = Mathf.Clamp(stage, 0, 3);
        if (rig.stage == requested) return;
        rig.stage = requested;
        if (requested == 0 || !Application.isPlaying || (rig.clock == 0 && requested != 3))
        {
            rig.deployment = requested >= 2 ? 1 : 0;
            rig.antennae = requested >= 1 ? 1 : 0;
            rig.glory = requested == 3 ? 1 : 0;
        }
        rig.SetEnergy(requested == 0 ? -.82f : requested == 1 ? .65f : requested == 3 ? 1 : .2f);
        rig.Wings(0);
    }

    internal static void Charge(GameObject root, float amount)
    {
        if (root && root.TryGetComponent<CharacterSkinArt>(out var rig) && rig.sun)
            rig.SetEnergy(Mathf.Clamp01(amount));
    }

    internal static void SetMotion(GameObject root, float speed01)
    {
        if (root && root.TryGetComponent<CharacterSkinArt>(out var rig)) rig.speed = Mathf.Clamp01(speed01);
    }

    internal static void Gulp(GameObject root, float amount01)
    {
        if (root && root.TryGetComponent<CharacterSkinArt>(out var rig)) rig.gulp = Mathf.Clamp01(amount01);
    }

    internal static void Blink(GameObject root)
    {
        if (root && root.TryGetComponent<CharacterSkinArt>(out var rig)) rig.blinkAt = rig.clock;
    }

    internal static void Flare(GameObject root, float amount01)
    {
        if (root && root.TryGetComponent<CharacterSkinArt>(out var rig)) rig.flare = Mathf.Clamp01(amount01);
    }

    void SetEnergy(float amount)
    {
        if (!energized || Mathf.Abs(amount - energy) < .001f) return;
        energy = amount;
        energized.GetPropertyBlock(parameters);
        parameters.SetFloat(Energy, amount);
        energized.SetPropertyBlock(parameters);
    }

    void Update() => Advance(Time.deltaTime);

    internal void Advance(float dt)
    {
        clock += dt;
        if (sun) Fish();
        else if (scarf) Paper();
        else if (wingL) Wings(dt);
    }

    void Fish()
    {
        if (clock >= nextBlink)
        {
            blinkAt = clock;
            nextBlink += 3.6f + .8f * Mathf.Sin(clock * 2.1f);
        }
        float blink = Mathf.Clamp01(Mathf.Abs(clock - blinkAt - .092f) * 11f);
        leftEye.localScale = rightEye.localScale = new Vector3(1, .062f + .938f * blink, 1);
        float wave = Mathf.Sin(clock * 2.1f + .45f * Mathf.Sin(clock * 1.34f));
        float inflate = .985f + .074f * wave + .039f * Mathf.Sin(3.4f * clock) + .14f * energy + .41f * gulp;
        leftCheek.localScale = Vector3.one * inflate;
        rightCheek.localScale = Vector3.one * (inflate + .023f * Mathf.Cos(2.55f * clock));
        mouth.localScale = new Vector3(1 + 2.1f * gulp, 1 + .13f * wave + 2.85f * gulp, 1 + 4f * gulp);
        float fan = 17 * Mathf.Sin(6.9f * clock) + 14 * speed;
        leftFin.localRotation = Quaternion.Euler(0, fan, 5 * wave);
        rightFin.localRotation = Quaternion.Euler(0, -fan, -5 * wave);
        sun.localRotation = Quaternion.Euler(0, 38 * clock, 7 * clock);
        sun.localScale = Vector3.one * (1 + .035f * wave + .17f * energy);
        Bubble(bubbleA, .23f, .53f);
        Bubble(bubbleB, .1f, .13f);
    }

    void Bubble(Transform bubble, float x, float phase)
    {
        float t = Mathf.Repeat(phase + clock * .46f, 1);
        bubble.localPosition = new Vector3(-x - .055f * Mathf.Sin(t * 5.2f + phase), .985f + .455f * t, .08f);
        bubble.localScale = Vector3.one * Mathf.SmoothStep(0,1,Mathf.Min(t * 4, (1-t) * 4));
    }

    void Paper()
    {
        float beat = Mathf.Floor(clock * 12);
        brush.localRotation = Quaternion.Euler(0,0,3.4f * Mathf.Sin(beat * 2.1f));
        scarf.localRotation = Quaternion.Euler(0, -16 * speed, 6 * Mathf.Sin(clock * 3.15f) + 17 * speed);
        float rustle = Mathf.Sin(clock * 2.3f);
        pageA.localRotation = Quaternion.Euler(21 * rustle, clock * 47, 12 * rustle);
        pageB.localRotation = Quaternion.Euler(-15 * rustle, -clock * 38, -15 * rustle);
    }

    void Wings(float dt)
    {
        deployment = Mathf.MoveTowards(deployment, stage >= 2 ? 1 : 0, 1.5f * dt);
        antennae = Mathf.MoveTowards(antennae, stage >= 1 ? 1 : 0, 2.25f * dt);
        glory = Mathf.MoveTowards(glory, stage == 3 ? 1 : 0, dt / .75f);
        float open = Mathf.SmoothStep(0,1,deployment);
        float velvet = Mathf.SmoothStep(0,1,antennae);
        float stretch = 1 + .35f * Mathf.SmoothStep(0,1,glory) + 2 * flare;
        float angle = (1-open) * 103 + open * (6 + 8 * Mathf.Sin(clock * 2.15f) + 13 * speed);
        wingL.gameObject.SetActive(deployment > 0);
        wingR.gameObject.SetActive(deployment > 0);
        wingL.localRotation = Quaternion.Euler(0, angle, -glory * 6);
        wingR.localRotation = Quaternion.Euler(0, -angle, glory * 6);
        wingL.localScale = wingR.localScale = Vector3.one * (stretch * (.14f + .86f * open));
        feelerL.localScale = feelerR.localScale = Vector3.one * Mathf.Max(.0001f,velvet);
        float wave = 3.5f * Mathf.Sin(clock * 1.8f);
        feelerL.localRotation = Quaternion.Euler(0, 0, wave);
        feelerR.localRotation = Quaternion.Euler(0, 0,-wave);
    }

    void OnDestroy()
    {
        if (!counted || --activeRigs != 0) return;
        if (Application.isPlaying) { Destroy(surface); Destroy(glass); }
        else { DestroyImmediate(surface); DestroyImmediate(glass); }
        surface = glass = null;
    }
}
