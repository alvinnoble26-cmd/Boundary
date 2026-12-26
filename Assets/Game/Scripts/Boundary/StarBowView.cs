using UnityEngine;

// Runtime-only carrier/observer presentation. The match owns the single playable star.
internal sealed class StarBowView : MonoBehaviour
{
    const string ModelFolder = "Boundary/SolarBlaster/";
    static readonly int Pulse = Shader.PropertyToID("_Pulse");
    static readonly int CellPosition = Shader.PropertyToID("_CellPosition");
    static readonly int BorePosition = Shader.PropertyToID("_BorePosition");
    static readonly int Load = Shader.PropertyToID("_Load");
    readonly System.Random variation = new System.Random();
    readonly AudioClip[] shots = new AudioClip[4];
    Material casing, armMaterial, switchMaterial;
    Transform support, trigger, fireSwitch, model, cell, bore;
    Transform leftGlove, rightGlove, port, starboard;
    Quaternion portRest, starboardRest;
    Vector3 portScale, starboardScale;
    AudioClip skinIntake, skinRelease;
    PlayerAbilities fighter;
    AudioSource loop, cue;
    AudioClip idle, charge, intake, vent;
    int lastShot = -1;
    string equipped;
    float released = float.NegativeInfinity, strength, gain, recoil, loadedAt;
    bool held, drawing, awaitingFree, predictedTap;
    float tappedAt = float.NegativeInfinity;

    private Vector3 predictedOrigin, predictedVelocity;
    private Transform heldFrame;
    private Vector3 boreInFrame;
    internal bool PreviewingShot => predictedTap && Firing;
    internal float ReleasedAt => released;
    internal Vector3 PreviewVelocity => predictedVelocity;
    internal Vector3 PreviewPosition => predictedOrigin + StarMatchState.BallisticDisplacement(
        predictedVelocity,StarMatchState.BallGravity,Mathf.Clamp(Time.time-released,0,.32f));

    internal void TapSwitch(Vector3 aim, Vector3 motion, float seconds = 0f)
    {
        if (!held || PreviewingShot) return;
        predictedOrigin = heldFrame ? heldFrame.TransformPoint(boreInFrame) : Muzzle;
        predictedVelocity = StarMatchState.BowVelocity(aim,seconds,motion);
        PlayRelease(aim);
        predictedTap = true;
    }
    public Vector3 Chamber => cell.position;
    public Vector3 Muzzle => bore.position;
    public float Tension => strength;
    internal bool Firing => Time.time - released < .32f;

    internal static AudioSource Source(GameObject emitter, string clip, bool looped)
    {
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1;
        source.dopplerLevel = 0;
        source.minDistance = 3;
        source.maxDistance = 65;
        source.loop = looped;
        if (clip != null) source.clip = Resources.Load<AudioClip>("Boundary/StarBow/" + clip);
        return source;
    }

    void Awake()
    {
        fighter = GetComponentInParent<PlayerAbilities>();
        casing = new Material(Resources.Load<Shader>("Boundary/StarBowSurface"));
        armMaterial = FirstPersonArmPresentation.CreateMobileSafeMaterial();
        support = CubeArm("Support forearm");
        trigger = CubeArm("Trigger forearm");
        fireSwitch = CubeArm("Fire switch");
        switchMaterial = FirstPersonArmPresentation.CreateMobileSafeMaterial();
        switchMaterial.color = new Color(1f,.48f,.06f);
        fireSwitch.GetComponent<MeshRenderer>().sharedMaterial = switchMaterial;
        fireSwitch.localScale = new Vector3(.055f,.09f,.13f);
        loop = Source(gameObject,null,true);
        // Discharge audio can finish after possession hides the receiver and hands.
        var audioRoot = new GameObject("Solar blaster cue");
        audioRoot.transform.SetParent(transform.parent,false);
        cue = Source(audioRoot,null,false);
        idle = Resources.Load<AudioClip>(ModelFolder+"Idle");
        charge = Resources.Load<AudioClip>(ModelFolder+"Charge");
        intake = Resources.Load<AudioClip>(ModelFolder+"Intake");
        vent = Resources.Load<AudioClip>(ModelFolder+"Vent");
        for (int i=0;i<shots.Length;i++)
            shots[i] = Resources.Load<AudioClip>(ModelFolder+"Discharge"+(char)('A'+i));
    }

    Transform CubeArm(string label)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = label;
        block.transform.SetParent(transform,false);
        var collider = block.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        block.GetComponent<MeshRenderer>().sharedMaterial = armMaterial;
        return block.transform;
    }

    internal void SetSkin(string skin)
    {
        if (equipped == skin) return;
        var asset = Resources.Load<GameObject>(ModelFolder+skin);
        if (!asset) asset = Resources.Load<GameObject>(ModelFolder+"beard");
        if (model) { model.gameObject.SetActive(false); Destroy(model.gameObject); }
        model = Instantiate(asset,transform,false).transform;
        model.name = "Receiver";
        Vector3 front = model.Find("ForwardAxis").position-model.position;
        Vector3 up = model.Find("UpAxis").position-model.position;
        model.rotation = transform.rotation * Quaternion.Inverse(Quaternion.LookRotation(front,up)) * model.rotation;
        cell = model.Find("Cell");
        bore = model.Find("Bore");
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            renderer.sharedMaterial = casing;
        casing.SetFloat("_Veins",skin=="solmolt" ? 1f : 0f);
        port = model.Find("Port");
        starboard = model.Find("Starboard");
        if (port && starboard)
        {
            portRest = port.localRotation;
            starboardRest = starboard.localRotation;
            portScale = port.localScale;
            starboardScale = starboard.localScale;
        }
        FirstPersonArmPresentation.ApplyArmSkin(armMaterial,skin);
        FirstPersonArmPresentation.FitGauntlet(trigger,ref rightGlove,skin,casing,Vector3.forward);
        FirstPersonArmPresentation.FitGauntlet(support,ref leftGlove,skin,casing,Vector3.forward);
        bool custom = FirstPersonArmPresentation.HasGauntlets(skin);
        casing.SetFloat("_SrgbInk", custom ? 1f : 0f);
        skinIntake = custom ? Resources.Load<AudioClip>(ModelFolder+skin+"Load") : null;
        skinRelease = custom ? Resources.Load<AudioClip>(ModelFolder+skin+"Fire") : null;
        equipped = skin;
    }

    void OnDestroy()
    {
        if (cue) Destroy(cue.gameObject);
        Destroy(switchMaterial);
        Destroy(casing);
        Destroy(armMaterial);
    }

    internal void Release(Vector3 aim, Vector3 motion)
    {
        if (predictedTap) return;
        if (held) TapSwitch(aim, motion, strength * StarMatchState.ChargeSeconds);
        else PlayRelease(aim);
    }

    private void PlayRelease(Vector3 aim)
    {
        // A late throw notification can play its effects but cannot equip a blaster.
        released = Time.time;
        if (!predictedTap) tappedAt = released;
        predictedTap = false;
        recoil = .55f+.45f*strength;
        awaitingFree = held;
        held = drawing = false;
        ImpactJuice.Sparks(Muzzle,aim,Color.white,new Color(1,.58f,.12f),18,4,15,.1f,.25f);
        ImpactJuice.Streak(Muzzle,Muzzle + aim * 1.5f,Color.white,Color.yellow,.12f,.14f);
        if (port && starboard) SkinCombatEffects.Discharge(equipped, Muzzle, aim);
        loop.Stop();
        cue.Stop();
        int index = lastShot < 0 ? variation.Next(shots.Length) :
            (lastShot + variation.Next(1,shots.Length)) % shots.Length;
        lastShot = index;
        cue.pitch = Mathf.Lerp(1.09f,.93f,strength);
        gain = Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f);
        if (shots[index]) cue.PlayOneShot(shots[index],gain*(.8f+.2f*strength));
        if (skinRelease) cue.PlayOneShot(skinRelease,gain*.68f);
    }

    internal void Present(Transform frame, bool local, bool carrying, bool charging, float progress)
    {
        cue.spatialBlend = local ? 0f : 1f;
        float age = Time.time-released;
        // The objective stops presenting the old carrier after this single call.
        // Never depend on another frame to stow the weapon or restore normal arms.
        if (!carrying)
        {
            held = drawing = awaitingFree = false;
            strength = 0;
            if (!Firing) cue.Stop();
            gameObject.SetActive(false);
            return;
        }
        // Keep the predicted switch tap only while this is still the replicated carrier.
        if (awaitingFree && Firing) carrying = false;
        gameObject.SetActive(true);
        if (carrying && !held)
        {
            released = float.NegativeInfinity;
            loadedAt = Time.time;
            predictedTap = false;
            tappedAt = float.NegativeInfinity;
            age = float.PositiveInfinity;
            strength = 0;
            gain = Mathf.Clamp01(SettingsMenu.GetSavedVolume()/100f);
            cue.Stop(); cue.pitch = 1;
            if (intake) cue.PlayOneShot(intake,gain*.72f);
            if (skinIntake) cue.PlayOneShot(skinIntake,gain*.66f);
        }
        if (carrying && drawing && !charging && vent) cue.PlayOneShot(vent,gain*.55f);
        held = carrying;
        drawing = carrying && charging;
        strength = Mathf.MoveTowards(strength,drawing ? progress : 0,Time.deltaTime*6);
        if (carrying)
        {
            AudioClip bed = drawing ? charge : idle;
            if (bed && (loop.clip != bed || !loop.isPlaying))
            {
                loop.clip = bed;
                loop.Play();
            }
            loop.volume = gain*(drawing ? .25f+.24f*strength : .16f);
            loop.pitch = drawing ? .86f+.5f*strength : 1;
        }
        float kick = Mathf.Exp(-age*24)*recoil;
        // The barrel converges on the center sightline. Its chamber stays visible above the keel.
        Vector3 mount = local ? new Vector3(.205f,-.19f,.65f) : new Vector3(.24f,.35f,.61f);
        mount.z -= kick*.042f;
        transform.SetPositionAndRotation(frame.TransformPoint(mount),frame.rotation*Quaternion.Euler(-8f-3f*kick,-16f,-8f));
        float form = carrying ? Mathf.SmoothStep(.75f,1f,(Time.time-loadedAt)/.12f) : 1f;
        float hide = carrying ? 1f : 1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.17f,.32f,age));
        transform.localScale = Vector3.one*((local ? .58f : .94f)*form*Mathf.Max(.0001f,hide));
        if (carrying)
        {
            heldFrame = frame;
            boreInFrame = frame.InverseTransformPoint(Muzzle);
        }
        casing.SetVector(CellPosition,Chamber);
        casing.SetVector(BorePosition,Muzzle);
        casing.SetFloat(Pulse,Mathf.Clamp01(age/.065f));
        casing.SetFloat(Load,carrying ? .55f+.45f*strength : Mathf.Exp(-age*11));
        SetArm(trigger,new Vector3(.46f,-.50f,-.96f),new Vector3(.025f,-.28f,-.28f));
        if (port && starboard)
            AnimateReceiver(carrying,age);
        // The left arm only enters the frame for the side switch. Contact starts on discharge.
        float tapAge = Time.time - tappedAt;
        bool tapping = tapAge < .13f;
        support.gameObject.SetActive(tapping);
        float contact = tapping ? 1f - Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,.13f,tapAge)) : 0;
        fireSwitch.localPosition = new Vector3(-.20f + .025f*contact,.02f,-.32f);
        if (tapping)
        {
            Vector3 shoulder = new Vector3(-.65f,-.44f,-.94f);
            Vector3 fingertip = fireSwitch.localPosition + Vector3.left*.028f;
            Vector3 rest = new Vector3(-.75f,-.50f,-.50f);
            SetArm(support,shoulder,Vector3.Lerp(rest,fingertip,contact));
        }
    }

    // The current kit fires on press. Unfold on pickup too, so even an
    // uncharged launch gets the mechanical animation. Never move Cell or Bore.
    private void AnimateReceiver(bool carrying, float age)
    {
        float settle = Mathf.SmoothStep(0,1,(Time.time-loadedAt)/.34f);
        float power = carrying ? Mathf.Max(settle*.78f,strength) : Mathf.Exp(-age*8);
        if (equipped == "solmolt")
        {
            int stage = fighter ? fighter.SolmoltStage : 2;
            float angle = Time.time*3.6f + 1.4f*power;
            Vector3 axis = new Vector3(0,.04f,.338f);
            Vector3 orbit = new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0) * (.26f+.042f*power);
            float size = stage>=2 ? 1f : stage==1 ? .72f : .52f;
            port.localScale = portScale * size;
            starboard.localScale = starboardScale * size;
            casing.SetFloat(Load,power*(stage>=2 ? 1f : .55f));
            port.position = transform.TransformPoint(axis-orbit);
            starboard.position = transform.TransformPoint(axis+orbit);
            return;
        }
        float degrees;
        if (equipped == "burponaut")
        {
            degrees = (8f+16f*power)*Mathf.Sin(15f*Time.time);
            Vector3 glove = trigger.localScale;
            glove.x = glove.y = .16f+.035f*power;
            trigger.localScale = glove;
        }
        else degrees = Mathf.Lerp(-60f,19f,power);
        Vector3 hinge = Quaternion.Inverse(model.localRotation)*Vector3.forward;
        // Derive the handedness after FBX axis conversion.
        float roll = degrees*Mathf.Sign((model.localRotation*port.localPosition).x);
        port.localRotation = Quaternion.AngleAxis(-roll,hinge)*portRest;
        starboard.localRotation = Quaternion.AngleAxis(roll,hinge)*starboardRest;
    }

    static void SetArm(Transform block,Vector3 from,Vector3 to)
    {
        Vector3 length = to-from;
        block.localPosition = (from+to)*.5f;
        block.localRotation = Quaternion.FromToRotation(Vector3.forward,length);
        block.localScale = new Vector3(.16f,.16f,length.magnitude);
    }
}
