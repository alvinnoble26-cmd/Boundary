using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Local presentation only. NetworkTime drives the same preview and hold clocks on every viewer.
public sealed partial class BoundaryHUD
{
    private static readonly Color Ice = new Color32(71,229,255,255);
    private static readonly Color Ember = new Color32(255,151,66,255);
    private static readonly Color Lilac = new Color32(211,172,255,255);
    private readonly Text[] ringTotals = new Text[2], ringCarriers = new Text[2], ringEvents = new Text[2];
    private readonly Image[,] ringPips = new Image[2,RiftRound.Target];
    private readonly float[] notifyTime = new float[2];
    private readonly int[] notifySeat = new int[2], notifyCount = new int[2];
    private Text ringDial, dialTitle, holdCaption;
    private Image ringSweep, ringHalo;
    private Graphic siteIcon;
    private bool beaconLive;
    private int shownLeader, shownTick = -1, shownPreview = -1, shownSite, shownSeat;
    private RiftRound displayed;
    private AudioClip collectCue, spillCue, beaconCue, tickCue;
    private Material liveRing, previewRing, cyanRing, orangeRing;
    private Mesh ringQuad;
    private struct Flight { public int seat; public Vector3 start; public float time; }
    private readonly List<Flight> flying = new(12);

    private void BuildRiftHeader()
    {
        collectCue = Resources.Load<AudioClip>("Boundary/RingCollect");
        spillCue = Resources.Load<AudioClip>("Boundary/RingSpill");
        beaconCue = Resources.Load<AudioClip>("Boundary/RingBeacon");
        tickCue = Resources.Load<AudioClip>("Boundary/RingTick");
        var shader = Resources.Load<Shader>("Boundary/RiftRing");
        Material Ring(Color color)
        {
            var material = new Material(shader);
            material.SetColor("_Tint",color);
            return material;
        }
        liveRing = Ring(new Color(1,.57f,.09f,1));
        previewRing = Ring(new Color(.59f,.25f,1,.72f));
        cyanRing = Ring(Ice);
        orangeRing = Ring(Ember);
        ringQuad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var root = CreateRect(safeAreaRoot,"Rift Rings");
        SetRect(root,new Vector2(.5f,1),new Vector2(0,-67),new Vector2(638,108));
        Image Art(string label,Sprite sprite,Color color,float x,float y,float w,float h)
        {
            var art = CreateImage(root,label,color);
            art.sprite = sprite;
            art.raycastTarget = false;
            SetRect(art.rectTransform,Vector2.one*.5f,new Vector2(x,y),new Vector2(w,h));
            return art;
        }
        Text Label(string name,float x,float y,float width,int size,Color color)
        {
            var label = CreateText(root,"",size,TextAnchor.MiddleCenter,color);
            label.name = name;
            SetRect(label.rectTransform,Vector2.one*.5f,new Vector2(x,y),new Vector2(width,size+14));
            return label;
        }
        var ink = new Color32(8,12,32,235);
        for (int i=0; i<2; i++)
        {
            int sign = i==0 ? -1 : 1;
            var tint = i==0 ? Ice : Ember;
            var panel = Art("Team",EZSprites.Rounded,ink,sign*174,0,288,82);
            panel.type = Image.Type.Sliced;
            Art("Trim",EZSprites.RoundedRing,new Color(tint.r,tint.g,tint.b,.7f),sign*174,0,288,82).type = Image.Type.Sliced;
            ringTotals[i] = Label("Team rings",sign*97,6,76,43,tint);
            var side = Label("Side",sign*215,20,180,21,tint);
            side.text = i==0 ? "CYAN" : "ORANGE";
            ringCarriers[i] = Label("Carriers",sign*215,-3,190,17,Color.white);
            for (int j=0; j<RiftRound.Target; j++)
                ringPips[i,j] = Art("Ring progress",EZSprites.Rounded,Color.clear,sign*(81+22*j),-26,18,6);
            var toast = Label("Ring event",sign*220,-68,284,21,tint);
            if (GameManager.I && GameManager.I.CpuOpponentName != null)
            {
                ringCarriers[i].resizeTextForBestFit = toast.resizeTextForBestFit = true;
                ringCarriers[i].resizeTextMinSize = toast.resizeTextMinSize = 12;
                ringCarriers[i].resizeTextMaxSize = 17;
                toast.resizeTextMaxSize = 21;
            }
            toast.gameObject.AddComponent<Outline>().effectColor = Color.black;
            ringEvents[i] = toast;
        }
        ringHalo = Art("Halo",EZSprites.SoftGlow,Lilac,0,0,143,143);
        Art("Clock",EZSprites.Disc,ink,0,0,111,111);
        // EZ ring sprites have their bright band at 44 percent of the texture radius.
        Art("Orbit",EZSprites.RingThin,new Color(.8f,.75f,1,.42f),0,0,222,222);
        ringSweep = Art("Hold time",EZSprites.RingThick,Lilac,0,0,222,222);
        ringSweep.type = Image.Type.Filled;
        ringSweep.fillMethod = Image.FillMethod.Radial360;
        ringSweep.fillOrigin = (int)Image.Origin360.Top;
        dialTitle = Label("Clock title",0,22,90,16,Lilac);
        ringDial = Label("Countdown",0,-10,93,41,Color.white);
        holdCaption = Label("Objective",0,-76,435,21,Color.white);
        holdCaption.gameObject.AddComponent<Outline>().effectColor = Color.black;
        shipMarker = Marker(false);
        shipMarker.name = "Rift location";
        shipMarker.rectTransform.sizeDelta = new Vector2(260,34);
        var icon = (RectTransform)shipMarker.transform.GetChild(0);
        icon.anchoredPosition = Vector2.up*36f;
        icon.localScale = new Vector3(1.85f,1.48f,1);
        shipMarker.transform.GetChild(0).localRotation = Quaternion.Euler(0,0,22);
        siteIcon = icon.GetComponent<Graphic>();
        siteIcon.color = Lilac;
    }

    private void ReleaseRingArt()
    {
        if (liveRing) Destroy(liveRing);
        if (previewRing) Destroy(previewRing);
        if (cyanRing) Destroy(cyanRing);
        if (orangeRing) Destroy(orangeRing);
    }

    private string CarrierName(int seat)
    {
        if (seat == match.RingSeat(localState)) return "YOU";
        if (!GameManager.I || !GameManager.I.TeamMatch)
            return GameManager.I && GameManager.I.CpuOpponentName != null ? GameManager.I.CpuOpponentName : "RIVAL";
        return (seat>0 ? "C" : "O") + Mathf.Abs(seat);
    }

    internal static void RingPickup(int seat,Vector3 point)
    {
        var hud = activeInstance;
        if (!hud || !hud.ringDial) return;
        hud.flying.Add(new Flight { seat=seat, start=point, time=Time.unscaledTime });
        int i = seat>0 ? 0 : 1;
        bool batch = hud.notifySeat[i]==seat && Time.unscaledTime-hud.notifyTime[i]<.22f;
        hud.notifyCount[i] = batch ? hud.notifyCount[i]+1 : 1;
        hud.notifySeat[i] = seat;
        hud.Notify(i,hud.CarrierName(seat)+"  +"+hud.notifyCount[i]);
        if (!batch) hud.Play(hud.collectCue,seat==hud.match.RingSeat(hud.localState) ? 1f : .55f);
    }

    internal static void RingLoss(int seat,int count,bool transfer)
    {
        var hud = activeInstance;
        if (!hud || !hud.ringDial) return;
        int i = seat>0 ? 0 : 1;
        hud.notifySeat[i] = 0;
        hud.Notify(i,hud.CarrierName(seat)+(transfer ? "  VOID  -" : "  DROPPED  ")+count);
        if (transfer) hud.Notify(1-i,"TRANSFER  +"+count);
        hud.Play(hud.spillCue,1f);
    }

    private void Notify(int i,string message)
    {
        notifyTime[i] = Time.unscaledTime;
        ringEvents[i].text = message;
    }

    private void UpdateRiftHeader()
    {
        if (!ringDial) BuildRiftHeader();
        if (GameManager.I && GameManager.I.IsStarTutorial)
        {
            if (!tutorialOverlay) BuildTutorialTransmission();
            if (match.TutorialStep == BoundaryMatchController.StarLesson.Complete) ShowTutorialCongratulations();
            else
            {
                tutorialSpotlight.Hide();
                tutorialTelemetry.text = match.TutorialStep switch
                {
                    BoundaryMatchController.StarLesson.RingLead => "02 / 04   •   HOLD THE LEAD",
                    BoundaryMatchController.StarLesson.RingTie => "03 / 04   •   CLOCK STOPPED",
                    BoundaryMatchController.StarLesson.RingHold => "04 / 04   •   PROTECT YOUR LEAD",
                    _ => "01 / 04   •   PICK UP A RING"
                };
                tutorialPrompt.text = match.TutorialStep switch
                {
                    BoundaryMatchController.StarLesson.RingLead => "You reached 10. Watch the clock as your practice rival catches up.",
                    BoundaryMatchController.StarLesson.RingTie => "A tie resets the clock. Walk through the next gold ring to pull ahead.",
                    BoundaryMatchController.StarLesson.RingHold => "A new lead starts a full 10 seconds. Stay on the deck until time runs out.",
                    _ => DesktopLesson ? "Start at 9 each. Use WASD to walk through the ring when it turns gold." :
                        "Start at 9 each. Use the left stick to walk through the ring when it turns gold."
                };
            }
        }
        if (!objectiveCamera || !objectiveCamera.isActiveAndEnabled)
        {
            if (!starCamera) starCamera = localState.GetComponentInChildren<Cam>(true);
            objectiveCamera = starCamera?.GameplayCamera;
        }
        if (actionLabel) starActionFace.gameObject.SetActive(false);
        if (ballMarker) ballMarker.gameObject.SetActive(false);
        UpdateRespawnLabel(localState.Respawning);
        var state = match.Rings;
        int me = match.RingSeat(localState);
        bool teams = GameManager.I && GameManager.I.TeamMatch;
        bool tied = state.Cyan == state.Orange && state.Cyan >= RiftRound.Target;
        if (shownSeat!=me || displayed.sequence==0 || state.cyan1!=displayed.cyan1 || state.cyan2!=displayed.cyan2 ||
            state.orange1!=displayed.orange1 || state.orange2!=displayed.orange2 || shownLeader!=state.leader)
        {
            shownSeat = me;
            for (int i=0; i<2; i++)
            {
                int side = i==0 ? 1 : -1;
                var tint = i==0 ? Ice : Ember;
                int count = i==0 ? state.Cyan : state.Orange;
                ringTotals[i].text = count.ToString();
                ringCarriers[i].text = teams ? $"{CarrierName(side)}  {state.Count(side)}    {CarrierName(2*side)}  {state.Count(2*side)}" :
                    CarrierName(side);
                for (int j=0; j<RiftRound.Target; j++)
                    ringPips[i,j].color = j<count ? tint : new Color(.27f,.32f,.45f,.64f);
            }
            var color = state.leader==0 ? Lilac : state.leader>0 ? Ice : Ember;
            ringSweep.color = dialTitle.color = ringHalo.color = color;
            dialTitle.text = state.leader==0 ? tied ? "TIED" : "GOAL" : state.leader>0 ? "CYAN" : "ORANGE";
            holdCaption.text = state.leader==0 ? tied ? "BREAK THE TIE" :
                state.sequence==1 ? "COLLECT 10  •  HOLD FOR 10s" : "RIFT RINGS" :
                me*state.leader>0 ? "HOLD THE LEAD" : "STOP THE HOLD";
            holdCaption.color = color;
            if (state.leader != shownLeader) shownTick = -1;
            shownLeader = state.leader;
        }
        double now = match.NetworkTime;
        float left = Mathf.Max(0,(float)(state.endsAt-now));
        int tick = state.leader==0 ? RiftRound.Target : Mathf.CeilToInt(left);
        if (tick != shownTick)
        {
            shownTick = tick;
            ringDial.text = tied ? "=" : tick.ToString();
            if (state.leader!=0 && tick>0) Play(tickCue,tick<=3 ? 1f : .62f);
        }
        ringSweep.fillAmount = state.leader==0 ? 1f : left/(float)RiftRound.HoldSeconds;
        float beat = state.leader==0 ? 0 : Mathf.Pow(Mathf.Repeat(left,1f),4f);
        ringDial.transform.localScale = Vector3.one*(1+beat*.19f);
        ringHalo.transform.localScale = Vector3.one*(1+beat*.25f);
        for (int i=0;i<2;i++)
        {
            float age = Time.unscaledTime-notifyTime[i];
            var toast=ringEvents[i];
            if (toast.enabled != (age<1.55f)) toast.enabled = age<1.55f;
            if (toast.enabled)
            {
                Color c=toast.color;
                c.a=Mathf.Clamp01((1.55f-age)*3f);
                toast.color=c;
                toast.transform.localScale=Vector3.one*(1+.24f*Mathf.Clamp01(1-age*4));
            }
        }
        int preview = Mathf.Max(0,Mathf.CeilToInt((float)(state.opensAt-now)));
        if (shownSite != state.sequence || (!beaconLive && preview==0))
        {
            Play(beaconCue,1);
            shownSite=state.sequence;
            beaconLive=preview==0;
        }
        displayed=state;
    }

    private void DrawRiftRings()
    {
        if (!objectiveCamera || !objectiveCamera.isActiveAndEnabled || VictoryCinematic.BlocksMatchInput) return;
        bool holdingLesson = match.TutorialStep == BoundaryMatchController.StarLesson.RingHold ||
            match.TutorialStep == BoundaryMatchController.StarLesson.Complete;
        if (shipMarker.gameObject.activeSelf == holdingLesson) shipMarker.gameObject.SetActive(!holdingLesson);
        if (holdingLesson) return;
        var state=match.Rings;
        double now = match.NetworkTime;
        int seconds = Mathf.Max(0,Mathf.CeilToInt((float)(state.opensAt-now)));
        float t=Time.unscaledTime;
        Vector2 labelPosition=PlaceMarker(shipMarker,state.site,false);
        // Don't draw a second small ring over the 3D pickup at close range.
        // Keep the overlay whenever a wall hides it, even at point-blank range.
        Vector3 eye=objectiveCamera.transform.position;
        float distance=Vector3.Distance(eye,state.site);
        bool close=!shipChevron.gameObject.activeSelf && distance<24f &&
            !Physics.Linecast(eye,state.site,1<<3,QueryTriggerInteraction.Ignore);
        if (siteIcon.enabled==close) siteIcon.enabled=!close;
        var safe=((RectTransform)safeAreaRoot).rect;
        if (close)
        {
            float extent=safe.height*.8f/(Mathf.Max(1,distance)*Mathf.Tan(objectiveCamera.fieldOfView*.5f*Mathf.Deg2Rad));
            labelPosition.y-=Mathf.Clamp(extent-22,0,145);
        }
        // Leave the score and health readouts clear when the ring is directly behind us.
        float edge=safe.width*.5f-88f;
        labelPosition.x=Mathf.Clamp(labelPosition.x,-edge,edge);
        bool central=Mathf.Abs(labelPosition.x)<405f;
        labelPosition.y=Mathf.Clamp(labelPosition.y,(central ? 118 : 76)-safe.height*.5f,
            safe.height*.5f-(central ? 215 : 76));
        shipMarker.rectTransform.anchoredPosition=labelPosition;
        int meters=Mathf.RoundToInt(Vector3.Distance(localState.Respawning ? objectiveCamera.transform.position : localState.transform.position,state.site));
        if (shipMeters!=meters || shownPreview!=seconds)
        {
            shownPreview=seconds;
            shipMeters=meters;
            shipMarker.text = seconds>0 ? $"IN {seconds}s   {meters} m" : $"RIFT   {meters} m";
            shipMarker.color = seconds>0 ? Lilac : new Color(1,.83f,.36f);
            siteIcon.color = shipMarker.color;
        }
        RingMesh(state.site + Vector3.up*(.12f*Mathf.Sin(3*t)),seconds>0 ? previewRing : liveRing,
            3.55f + .18f*Mathf.Sin(t*4),t*13);
        for (int i=0; i<match.LooseRingCount; i++)
        {
            var drop=match.LooseRing(i);
            float age=1-Mathf.Clamp01((float)(drop.landedAt-now)/.55f);
            Vector3 point=Vector3.Lerp(drop.origin,drop.point,age)+Vector3.up*(5*age*(1-age)+.1f*Mathf.Sin(4*t+i));
            RingMesh(point,liveRing,2.35f,age*260+i*28);
        }
        var players=BoundaryPlayerState.Fighters;
        for (int i=0;i<players.Count;i++)
        {
            var p=players[i];
            if (!p || !p.isSpawned || p.Respawning || p.gameObject.scene!=match.gameObject.scene) continue;
            int seat=match.RingSeat(p);
            int held=state.Count(seat);
            for (int j=0;j<held;j++)
            {
                int row=j/8;
                float a=t*(row%2==0 ? 1.8f : -1.5f)+6.283185f*(j%8)/Mathf.Min(8,held-row*8);
                Vector3 center=p.transform.position;
                float height=p==localState ? -.55f : .04f;
                var orbit=new Vector3(Mathf.Cos(a)*(1.17f+.14f*row),height+.32f*Mathf.Sin(a*2+t)+.45f*row,
                    Mathf.Sin(a)*(1.17f+.14f*row));
                RingMesh(center+orbit,seat>0 ? cyanRing : orangeRing,p==localState ? .34f : .67f,a*24);
            }
            for(int j=flying.Count-1; j>=0; j--)
            {
                var shot=flying[j];
                if (shot.seat!=seat) continue;
                float u=Mathf.Clamp01((t-shot.time)/.42f);
                Vector3 point=Vector3.Lerp(shot.start,p.transform.position,u)+Vector3.up*(4.8f*u*(1-u));
                RingMesh(point,liveRing,Mathf.Lerp(2.7f,.35f,u),360*u);
            }
        }
        for(int j=flying.Count-1; j>=0; j--)
            if(t-flying[j].time>.42f) flying.RemoveAt(j);
    }

    private void RingMesh(Vector3 center,Material material,float diameter,float roll)
    {
        var config = new RenderParams(material) { camera=objectiveCamera, receiveShadows=false,
            shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off };
        var rotation=objectiveCamera.transform.rotation * Quaternion.Euler(0,0,roll);
        Graphics.RenderMesh(config,ringQuad,0,Matrix4x4.TRS(center,rotation,Vector3.one*diameter));
    }
}
