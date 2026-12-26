using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed partial class AscentPanel
{
    const string RevealName="EZ Capsule reveal";
    static readonly string[] TierNames={"ION","PRISM","NOVA","ECLIPSE","SUPERNOVA"};
    static readonly string[] TierOdds={"10  •  55%","20  •  27%","50  •  12%","125  •  5%","500  •  1%"};
    // The unearned road shows different multicolour seals. Only the server roll determines the tier.
    static Color CapsuleColor(int n) => Color.HSVToRGB(Mathf.Repeat(.53f+n*.113f,1),.49f,1);
    static readonly Color[] TierColors={
        new Color32(64,196,255,255),new Color32(45,248,180,255),new Color32(176,109,255,255),
        new Color32(255,84,151,255),new Color32(255,193,51,255)
    };
    static readonly Vector2[] Directions={Vector2.right,Vector2.up,Vector2.left,Vector2.down,Vector2.up};
    static readonly string[] DirectionLabels={"RIGHT","UP","LEFT","DOWN","UP"};

    static RectTransform Crystal(Transform parent,float x,float y,float scale)
    {
        var prize=Box(parent,"EZ Crystal",x,y,160,180);
        var facet=Art(prize,EZSprites.Rounded,Gold,0,0,98,98);
        facet.rectTransform.localRotation=Quaternion.Euler(0,0,45);
        Art(facet.transform,EZSprites.Rounded,Ink,0,0,79,79);
        Art(facet.transform,EZSprites.Rounded,Gold,0,0,61,61);
        Art(facet.transform,EZSprites.Dot,Snow,-16,15,18,18);
        prize.localScale=Vector3.one*scale;
        return prize;
    }

    static RectTransform CapsuleArt(Transform parent,Color color,int variant,float x,float y,float scale)
    {
        var root=Box(parent,"EZ Capsule",x,y,270,270);
        root.localScale=Vector3.one*scale;
        Art(root,EZSprites.SoftGlow,color,0,0,448,448);
        Art(root,EZSprites.Disc,Ink,0,0,255,255);
        Art(root,EZSprites.RingThick,color,0,0,252,252);
        Art(root,EZSprites.RingThin,Color.Lerp(color,Snow,.5f),0,0,222,222);
        int count=4+variant;
        for(int i=0;i<count;i++)
        {
            float angle=Mathf.PI*2*i/count;
            var wing=Box(root,"EZ Latch",122*Mathf.Cos(angle),122*Mathf.Sin(angle),44,56);
            wing.localRotation=Quaternion.Euler(0,0,angle*Mathf.Rad2Deg);
            Art(wing,EZSprites.Rounded,Color.Lerp(color,Ink,.45f),0,0,46,54);
            Art(wing,EZSprites.Rounded,color,6,0,32,44);
            Art(wing,EZSprites.Rounded,Snow,10,0,5,22);
        }
        var core=Art(root,EZSprites.Rounded,color,0,0,132,132);
        core.rectTransform.localRotation=Quaternion.Euler(0,0,45);
        Art(core.transform,EZSprites.Rounded,Ink,0,0,116,116);
        Art(core.transform,EZSprites.RingThin,color,0,0,94,94);
        Art(core.transform,EZSprites.Flare,Snow,0,0,87,87);
        return root;
    }

    internal static void CloseReveal(Transform parent)
    {
        if(parent) Clear(parent.Find(RevealName) as RectTransform);
    }

    internal static bool ValidSwipe(Vector2 delta,int step)
    {
        if(step<0 || step>=Directions.Length) return false;
        float along=Vector2.Dot(delta,Directions[step]);
        return along>=72 && along>=.68f*delta.magnitude;
    }

    // The reward is permanent before the first swipe. The final acknowledgement only
    // removes the presentation from the signed-in player's pending list.
    internal static void Reveal(RectTransform parent,AscentProgress.Capsule drop,Action closed=null)
    {
        if(!parent || !parent.gameObject.activeInHierarchy || parent.Find(RevealName) ||
           drop==null || string.IsNullOrEmpty(drop.id) || AscentClient.State?.Pending(drop.id)!=true) return;
        string account=AscentClient.Uid;
        int tier=Mathf.Clamp(drop.tier,0,TierNames.Length-1);
        var color=TierColors[tier];
        var modal=Art(parent,null,new Color(.005f,.018f,.07f,1f),0,0,0,0);
        modal.name=RevealName;
        modal.raycastTarget=true;
        EZ.Stretch(modal.rectTransform,-1200,-1200,-1200,-1200);
        var canvas=modal.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting=true;
        canvas.sortingOrder=205;
        modal.gameObject.AddComponent<GraphicRaycaster>();
        var stage=Box(modal.transform,"EZ Capsule stage",0,0,880,740);
        var audio=stage.gameObject.AddComponent<AudioSource>();
        audio.playOnAwake=false;
        audio.spatialBlend=0;
        audio.volume=SettingsMenu.GetSavedVolume()/100f;
        var tick=Resources.Load<AudioClip>("Boundary/RingTick");
        var open=Resources.Load<AudioClip>("Boundary/RingCollect");
        var sparkle=Resources.Load<AudioClip>("Boundary/VictoryGlint");
        bool motion=EZTheme.MotionEnabled && SettingsMenu.ScreenShakeEnabled && PlayerPrefs.GetInt("ascent.motion",1)!=0;
        var aura=Art(stage,EZSprites.SoftGlow,Color.Lerp(Ink,color,.44f),0,38,1030,880);
        var stars=new RectTransform[24];
        for(int i=0;i<stars.Length;i++)
            stars[i]=Art(stage,i%3==0?EZSprites.Flare:EZSprites.Burst,i%2==0?color:Snow,0,0,28,28).rectTransform;
        Text(stage,TierNames[tier]+" CAPSULE",49,color,0,309,840,78);
        var ripple=Art(stage,EZSprites.RingThick,color,0,55,276,276);
        var orb=CapsuleArt(stage,color,tier,0,55,1);
        var progress=new Image[drop.Swipes];
        for(int i=0;i<progress.Length;i++)
            progress[i]=Art(stage,EZSprites.Rounded,Panel,(i-(progress.Length-1)*.5f)*66,242,56,10);
        var caption=Text(stage,"",40,Snow,0,-179,840,67);
        var instruction=Text(stage,"",23,Mist,0,-236,840,46);
        var guide=Box(stage,"EZ Swipe guide",0,55,10,10);
        Art(guide,EZSprites.Rounded,Ink,0,0,210,22);
        Art(guide,EZSprites.Rounded,Snow,0,0,202,10);
        for(int i=-1;i<=1;i+=2)
        {
            var arrow=Art(guide,EZSprites.Rounded,Snow,84,i*15,50,12);
            arrow.rectTransform.localRotation=Quaternion.Euler(0,0,-i*42);
        }
        var cursor=Art(guide,EZSprites.Disc,color,-100,0,38,38);
        Art(cursor.transform,EZSprites.Disc,Snow,0,0,24,24);
        int done=0;
        float pulse=0;
        bool syncing=false;
        bool opened=false;
        var trigger=modal.gameObject.AddComponent<EventTrigger>();
        var swipe=new EventTrigger.Entry {eventID=EventTriggerType.EndDrag};
        swipe.callback.AddListener(e=>{
            if(e is not PointerEventData p || p.button!=PointerEventData.InputButton.Left) return;
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(stage,p.pressPosition,p.pressEventCamera,out var start) &&
               RectTransformUtility.ScreenPointToLocalPointInRectangle(stage,p.position,p.pressEventCamera,out var end))
                TrySwipe(end-start);
        });
        trigger.triggers.Add(swipe);
        Prompt();
        modal.StartCoroutine(Animate());

        void Prompt()
        {
            var direction=Directions[done];
            guide.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
            caption.text="SWIPE "+DirectionLabels[done];
            instruction.text=$"{done} / {drop.Swipes}    •    "+(Keyboard.current!=null ?
                "Swipe along the arrow or use the arrow keys" : "Swipe anywhere along the arrow");
        }

        void TrySwipe(Vector2 delta)
        {
            if(opened || AscentClient.Uid!=account || !modal || !modal.gameObject.activeInHierarchy) return;
            if(!ValidSwipe(delta,done))
            {
                instruction.text=$"{done} / {drop.Swipes}    •    Follow the arrow with a longer swipe";
                return;
            }
            progress[done++].color=color;
            pulse=1;
            audio.pitch=1+.09f*done;
            if(tick) audio.PlayOneShot(tick);
            if(done<drop.Swipes) { Prompt(); return; }

            opened=true;
            guide.gameObject.SetActive(false);
            var skin=AscentCatalog.Load().Character(drop.skin);
            if(skin!=null)
            {
                var model=Box(stage,"EZ Skin prize",0,46,246,319);
                model.gameObject.AddComponent<SkinPreview3D>().Initialize(skin.id,true);
                caption.text=skin.name.ToUpperInvariant()+"    +    "+drop.shards+" SHARDS";
            }
            else
            {
                Crystal(stage,0,55,1.6f);
                caption.text=$"+{drop.shards:N0} SHARDS";
            }
            caption.color=Gold;
            audio.pitch=1;
            if(open) audio.PlayOneShot(open,.8f);
            if(sparkle) audio.PlayOneShot(sparkle,.6f);
            ButtonAt(stage,"DONE",0,-313,270,64,true,()=>{
                Clear(modal.rectTransform);
                closed?.Invoke();
            });
            Acknowledge();
        }

        async void Acknowledge()
        {
            if(!modal || syncing || AscentClient.Uid!=account) return;
            syncing=true;
            instruction.text="Credited    /    Syncing opening...";
            bool ok=await AscentClient.Send("opened",drop.id);
            if(AscentClient.Uid!=account) return;
            if(ok) closed?.Invoke();
            if(!modal) return;
            syncing=false;
            instruction.text=ok && AscentClient.State?.Pending(drop.id)==false ?
                "Added to your account" : "Reward saved. Return to the Road to sync this opening.";
        }

        IEnumerator Animate()
        {
            float clock=0;
            while(true)
            {
                if(AscentClient.Uid!=account) { Clear(modal.rectTransform); yield break; }
                var area=parent.rect;
                stage.localScale=Vector3.one*Mathf.Clamp(Mathf.Min(area.width/920f,area.height/780f),.1f,1f);
                if(!opened && Keyboard.current is { } keyboard)
                {
                    if(keyboard.rightArrowKey.wasPressedThisFrame) TrySwipe(Vector2.right*120);
                    else if(keyboard.upArrowKey.wasPressedThisFrame) TrySwipe(Vector2.up*120);
                    else if(keyboard.leftArrowKey.wasPressedThisFrame) TrySwipe(Vector2.left*120);
                    else if(keyboard.downArrowKey.wasPressedThisFrame) TrySwipe(Vector2.down*120);
                }
                clock+=Time.unscaledDeltaTime;
                pulse=motion ? Mathf.Max(0,pulse-Time.unscaledDeltaTime*2.3f) : 0;
                float burst=opened ? 1-pulse*pulse : 0;
                float sway=motion ? Mathf.Sin(clock*3.8f)*.031f : 0;
                float wave=motion ? Mathf.SmoothStep(0,1,Mathf.Repeat(clock*.91f,1)) : .18f;
                cursor.rectTransform.anchoredPosition=new Vector2(-96+wave*189,0);
                orb.localRotation=Quaternion.Euler(0,0,motion ? clock*9+(1-pulse)*58+done*58 : 0);
                orb.localScale=Vector3.one*((1+.13f*pulse+sway)*(1-burst));
                aura.rectTransform.localScale=Vector3.one*(1+sway+.16f*pulse);
                ripple.rectTransform.localScale=Vector3.one*(1+(1-pulse)*(opened?1.9f:.67f));
                ripple.color=EZTheme.WithAlpha(color,pulse*.68f);
                for(int i=0;i<stars.Length;i++)
                {
                    float angle=i*Mathf.PI/12+(motion ? clock*.23f : 0)+burst*.7f;
                    float radius=177+i%4*11+30*pulse+burst*(88+i%3*31);
                    stars[i].anchoredPosition=new Vector2(Mathf.Cos(angle)*radius,55+Mathf.Sin(angle)*radius*.78f);
                    stars[i].localScale=Vector3.one*((i%3==0 ? 1 : .46f)+.24f*pulse);
                    stars[i].localRotation=Quaternion.Euler(0,0,angle*Mathf.Rad2Deg);
                }
                yield return null;
            }
        }
    }
}
