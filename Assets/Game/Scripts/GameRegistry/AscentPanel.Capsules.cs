using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Item=AscentCatalog.Item;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed partial class AscentPanel
{
    const string SealName="EZ Opening seal";
    const string RevealName="EZ Capsule reveal";
    static string TierName(int tier) => AscentCatalog.Load().capsuleLevels[tier].name;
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

    // Use the same upright pip layout in the scrolling list and on the large seal.
    static Image[] CapsuleDots(Transform parent,float diameter)
    {
        var dots=new Image[TierColors.Length];
        for(int i=0;i<dots.Length;i++)
        {
            dots[i]=Art(parent,EZSprites.Disc,Snow,0,0,diameter,diameter);
            dots[i].name="EZ Tier dot";
        }
        return dots;
    }

    static void SetDots(Image[] dots,int count,float offset,bool horizontal=false)
    {
        for(int i=0;i<dots.Length;i++)
        {
            var dot=dots[i];
            dot.gameObject.SetActive(i<count);
            if(i>=count) continue;
            var position=horizontal ? new Vector2(i-(count-1)*.5f,0) :
                count==1 || i==4 ? Vector2.zero :
                count==2 ? new Vector2(i==0?-1:1,0) :
                count==3 ? (i==0 ? Vector2.up : new Vector2(i==1?-1:1,-.8f)) :
                new Vector2(i%2==0?-1:1,i<2?1:-1);
            dot.rectTransform.anchoredPosition=position*offset;
        }
    }

    static string RoadOdds(Item node)
    {
        var levels=AscentCatalog.Load().capsuleLevels;
        var odds=node.Level.odds;
        string line="";
        for(int i=0;i<levels.Length;i++)
        {
            if(odds[i]==0) continue;
            if(line.Length>0) line+="     /     ";
            line+=$"{levels[i].shards}  ({odds[i]}%)";
        }
        return line;
    }

    static RectTransform CapsuleArt(Transform parent,Color color,int variant,float x,float y,float scale,bool ranked=false)
    {
        var root=Box(parent,"EZ Capsule",x,y,270,270);
        root.localScale=Vector3.one*scale;
        Art(root,EZSprites.SoftGlow,color,0,0,448,448);
        Art(root,EZSprites.Disc,Color.Lerp(color,Ink,.48f),0,0,261,261);
        Art(root,EZSprites.Disc,Ink,0,0,249,249);
        Art(root,EZSprites.Disc,Color.Lerp(color,Snow,.35f),0,0,211,211);
        Art(root,EZSprites.Disc,Color.Lerp(Ink,color,.24f),0,0,201,201);
        Art(root,EZSprites.Disc,Color.Lerp(Ink,color,.08f),0,0,178,178);
        var rotor=Box(root,"EZ Rotor",0,0,1,1);
        int count=ranked ? 4+2*variant : 4+variant;
        for(int i=0;i<count;i++)
        {
            float angle=Mathf.PI*2*i/count;
            var wing=Box(rotor,"EZ Latch",117*Mathf.Cos(angle),117*Mathf.Sin(angle),44,56);
            wing.localRotation=Quaternion.Euler(0,0,angle*Mathf.Rad2Deg);
            Art(wing,EZSprites.Rounded,Color.Lerp(color,Ink,.45f),0,0,46,54);
            Art(wing,EZSprites.Rounded,color,6,0,32,44);
            Art(wing,EZSprites.Rounded,Snow,10,0,5,22);
            if(ranked && variant>=3 && i%2==0)
            {
                var tip=Art(wing,null,color,29,0,19,19);
                tip.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                if(variant==4) Art(wing,EZSprites.Flare,Snow,33,0,47,47);
            }
        }
        var core=Art(root,EZSprites.Rounded,color,0,0,132,132);
        core.rectTransform.localRotation=Quaternion.Euler(0,0,45);
        Art(core.transform,EZSprites.Rounded,Ink,0,0,116,116);
        if(ranked)
        {
            SetDots(CapsuleDots(root,variant==0?38:variant<3?27:22),variant+1,24);
            if(GalleryMotion) core.StartCoroutine(Turn());
        }
        else
        {
            Art(core.transform,EZSprites.RingThin,color,0,0,94,94);
            Art(core.transform,EZSprites.Flare,Snow,0,0,87,87);
        }
        IEnumerator Turn()
        {
            while(rotor)
            {
                float t=Time.unscaledTime;
                rotor.localRotation=Quaternion.Euler(0,0,t*(9+variant*4));
                root.anchoredPosition=new Vector2(x,y+5*scale*Mathf.Sin(t*2));
                yield return null;
            }
        }
        return root;
    }

    // Start the opening as soon as the player taps. Only the wallet can supply the prize.
    static Image OpeningSeal(RectTransform parent,int dots)
    {
        var curtain=Curtain(parent,SealName);
        int tier=Mathf.Clamp(dots-1,0,TierColors.Length-1);
        var color=TierColors[tier];
        Art(curtain.transform,EZSprites.SoftGlow,EZTheme.WithAlpha(color,.45f),0,36,900,900);
        CapsuleArt(curtain.transform,color,tier,0,36,1.22f,true);
        Text(curtain.transform,"OPENING CAPSULE…",34,IceBlue,0,-216,750,70);
        Cue(curtain.transform,"Lock",.42f);
        return curtain;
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

    // The server receipt is immutable. Gestures only advance this presentation.
    internal static void Reveal(RectTransform parent,AscentProgress.Capsule drop,Action closed=null,AscentProgress prior=null)
    {
        if(drop==null || string.IsNullOrEmpty(drop.id) || AscentClient.State?.Pending(drop.id)!=true) return;
        PlayOpening(parent,drop,closed,prior,true);
    }

    static void PlayOpening(RectTransform parent,AscentProgress.Capsule drop,Action closed,AscentProgress prior,bool acknowledge)
    {
        if(!parent || !parent.gameObject.activeInHierarchy || parent.Find(RevealName)) return;
        string account=AscentClient.Uid;
        int tier=Mathf.Clamp(drop.tier,0,4);
        Item node=Lookup(drop.id);
        int at=node?.at??0;
        int chapter=AscentCatalog.Chapter(at>0?at:AscentClient.State.trophies);
        bool daily=drop.ShopDaily;
        bool summit=at==50000;
        bool ranked=at>0 && node.capsule;
        // Older saved openings still pay their original result, even below today's floor.
        int startTier=ranked ? Mathf.Min(tier,node.dots-1) : 0;
        bool special=ranked && node.dots>=4;
        var modal=Curtain(parent,RevealName);
        var stage=Box(modal.transform,"EZ Capsule stage",0,0,1280,804);
        FitScreen(stage,parent);
        bool motion=GalleryMotion;
        bool flashes=motion && SettingsMenu.ScreenFlashesEnabled;
        var title=Text(stage,daily?"DAILY CAPSULE":ranked?TierName(startTier).ToUpperInvariant()+" CAPSULE":"SEALED CAPSULE",
            54,ranked?Color.Lerp(TierColors[startTier],Snow,.24f):Snow,0,337,850,70);
        var rankDots=ranked ? CapsuleDots(Box(stage,"EZ Opening rank",0,288,172,20),14) : null;
        if(ranked) SetDots(rankDots,startTier+1,26,true);
        Text(stage,at>0?$"{AscentCatalog.Chapters[chapter].ToUpperInvariant()}    /    {at:N0} TROPHIES":
            daily?"FREE    /    10–40 SHARDS":node!=null?"GOAL REWARD":"THE ASCENT",21,IceBlue,0,391,890,34);
        var core=Box(stage,"EZ Core",0,44,520,520);
        var model=core.gameObject.AddComponent<SkinPreview3D>();
        model.BuildReactor(daily?8:chapter);
        var sky=model.ReactorSky();
        modal.material=sky;
        var ripple=Art(stage,EZSprites.RingThick,IceBlue,0,44,286,286);
        // A daily charge pulls three waves of crystals into the core, then ejects them on impact.
        var orbit=daily && motion ? new RectTransform[15] : null;
        if(orbit!=null)
        {
            for(int i=0;i<orbit.Length;i++)
            {
                var chip=orbit[i]=AscentShopArt.Draw(stage,AscentShopArt.Design.Shard,i%3==0?Gold:IceBlue,0,0,27,32);
                chip.SetSiblingIndex(core.GetSiblingIndex());
            }
        }
        var progress=new Image[drop.Swipes];
        for(int i=0;i<progress.Length;i++)
            progress[i]=Art(stage,EZSprites.Rounded,Selected,(i-(progress.Length-1)*.5f)*69,-213,58,10);
        var caption=Text(stage,"",39,Snow,0,-268,900,62);
        var instruction=Text(stage,"",21,Mist,0,-369,1040,43);
        var guide=Box(stage,"EZ Swipe guide",0,-321,10,10);
        Art(guide,EZSprites.Rounded,Selected,0,0,196,9);
        var cursor=Art(guide,EZSprites.Disc,IceBlue,-96,0,23,23);
        var arrows=new RectTransform[3];
        for(int j=0;j<3;j++)
        {
            var arrow=arrows[j]=Box(stage,"Direction",0,0,1,1);
            for(int k=-1;k<=1;k+=2)
            {
                var tip=Art(arrow,EZSprites.Rounded,IceBlue,0,k*11,42,10);
                tip.rectTransform.localRotation=Quaternion.Euler(0,0,-k*38);
            }
        }
        var strokes=new RectTransform[14];
        var trails=new RectTransform[14];
        var life=new float[trails.Length];
        for(int i=0;i<trails.Length;i++)
        {
            strokes[i]=Art(stage,EZSprites.Rounded,new Color(.24f,.85f,1,.74f),0,0,0,0).rectTransform;
            trails[i]=Art(stage,EZSprites.Flare,i%2==0?IceBlue:Snow,0,0,46,46).rectTransform;
            trails[i].localScale=Vector3.zero;
        }
        int done=0,trail=0,level=startTier;
        float pulse=0,lastReject=-2,clock=0;
        bool opening=false;
        Vector2 aim=Vector2.zero;
        void Prompt()
        {
            var dir=Directions[done];
            caption.text="SWIPE "+DirectionLabels[done];
            instruction.text=$"{done} / {drop.Swipes}     •     Swipe anywhere along the arrows";
            float angle=Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg;
            guide.gameObject.SetActive(dir.y==0);
            guide.localScale=new Vector3(dir.x,1,1);
            for(int i=0;i<3;i++)
            {
                arrows[i].localRotation=Quaternion.Euler(0,0,angle);
                arrows[i].anchoredPosition=dir.y==0?Vector2.up*44+dir*(248+i*36):new Vector2(295,44)+dir*((i-1)*36);
            }
        }
        var trigger=modal.gameObject.AddComponent<EventTrigger>();
        void Hook(EventTriggerType type,UnityEngine.Events.UnityAction<BaseEventData> act)
        {
            var entry=new EventTrigger.Entry{eventID=type};
            entry.callback.AddListener(act);
            trigger.triggers.Add(entry);
        }
        Vector2 Local(PointerEventData p,Vector2 point)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage,point,p.pressEventCamera,out var pos);
            return pos;
        }
        Vector2 prev=Vector2.zero;
        Hook(EventTriggerType.BeginDrag,e=>{
            if(opening || e is not PointerEventData p) return;
            prev=Local(p,p.pressPosition);
            Cue(core,"Swipe",.52f,1.24f);
        });
        Hook(EventTriggerType.Drag,e=>{
            if(opening || !motion || e is not PointerEventData p) return;
            var pos=Local(p,p.position);
            aim=Vector2.ClampMagnitude((pos-Vector2.up*44)/190,1);
            var stroke=strokes[trail];
            var delta=pos-prev;
            stroke.anchoredPosition=(pos+prev)*.5f;
            stroke.sizeDelta=new Vector2(delta.magnitude+6,12);
            stroke.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            prev=pos;
            trails[trail].anchoredPosition=pos;
            life[trail]=1;
            trail=(trail+1)%trails.Length;
        });
        Hook(EventTriggerType.EndDrag,e=>{
            if(e is PointerEventData p && p.button==PointerEventData.InputButton.Left)
                TrySwipe(Local(p,p.position)-Local(p,p.pressPosition));
        });
        void TrySwipe(Vector2 delta)
        {
            if(opening || AscentClient.Uid!=account || !modal || !modal.isActiveAndEnabled) return;
            if(!ValidSwipe(delta,done))
            {
                instruction.text="Try a longer swipe following the arrows";
                if(clock-lastReject>.23f) Cue(modal,"Lock",.34f,.67f);
                lastReject=clock;
                return;
            }
            aim=delta.normalized;
            pulse=1;
            done++;
            int lastTier=level;
            level=Mathf.Min(tier,Mathf.Max(startTier,done-1));
            if(done==drop.Swipes) level=tier;
            for(int i=0;i<done;i++) progress[i].color=TierColors[level];
            Cue(core,done==1?"Lock":done==2?"Motor":"Split",.59f,1+done*.075f);
            if(level!=lastTier)
            {
                Cue(core,level==1?"Crest":level==2?"Motor":level==3?"Arrival":"Charge",
                    .43f,level==1?1.34f:level==2?1.49f:level==3?.79f:1.12f);
                Impact(1);
            }
            else Impact(done==drop.Swipes?1:0);
            if(daily)
            {
                for(int i=0;i<done;i++) progress[i].color=Gold;
                title.color=Color.Lerp(Snow,Gold,done/3f);
                Cue(core,"Confirm",.38f,.93f+.23f*done);
            }
            else if(done>=2)
            {
                if(ranked) SetDots(rankDots,level+1,26,true);
                title.text=TierName(level).ToUpperInvariant()+" CAPSULE";
                title.color=Color.Lerp(TierColors[level],Snow,.24f);
            }
            if(done<drop.Swipes) { Prompt(); return; }
            opening=true;
            modal.StartCoroutine(Release());
        }
        float collapse=0,burst=0;
        Prompt();
        Cue(core,"Arrival",.72f);
        var hum=core.gameObject.AddComponent<AudioSource>();
        hum.clip=Resources.Load<AudioClip>("Boundary/AscentHum");
        hum.loop=true;
        hum.volume=.14f;
        hum.Play();
        modal.StartCoroutine(Animate());


        IEnumerator Animate()
        {
            while(modal && stage && stage.gameObject.activeSelf)
            {
                if(AscentClient.Uid!=account) { Clear(modal.rectTransform); yield break; }
                FitScreen(stage,parent);
                if(!opening && Keyboard.current is { } keys)
                {
                    if(keys.rightArrowKey.wasPressedThisFrame) TrySwipe(Vector2.right*130);
                    else if(keys.leftArrowKey.wasPressedThisFrame) TrySwipe(Vector2.left*130);
                    else if(keys.upArrowKey.wasPressedThisFrame) TrySwipe(Vector2.up*130);
                    else if(keys.downArrowKey.wasPressedThisFrame) TrySwipe(Vector2.down*130);
                }
                float dt=Time.unscaledDeltaTime;
                clock+=dt;
                pulse=motion?Mathf.Max(0,pulse-dt*2.4f):0;
                aim=Vector2.Lerp(aim,Vector2.zero,dt*4);
                Color color=summit && opening ? Color.HSVToRGB(motion?Mathf.Repeat(clock*.32f,1):.5f,.45f,1):TierColors[level];
                if(daily)
                {
                    color=Color.Lerp(Blue,IceBlue,done*.33f);
                    if(orbit!=null)
                    {
                        for(int i=0;i<orbit.Length;i++)
                        {
                            float phase=i*Mathf.PI*2/orbit.Length+clock*(.6f+.15f*done)+collapse*1.5f;
                            float radius=(277+20*Mathf.Sin(i+clock*2))*(1-collapse)+burst*(384+41*(i%4));
                            var chip=orbit[i];
                            chip.anchoredPosition=Vector2.up*44+new Vector2(Mathf.Cos(phase)*1.27f,Mathf.Sin(phase)*.8f)*radius;
                            chip.localRotation=Quaternion.Euler(0,0,phase*Mathf.Rad2Deg+burst*180);
                            chip.localScale=Vector3.one*(.62f+.14f*done+.18f*Mathf.Sin(phase*3))*(1-burst*burst);
                        }
                    }
                }
                sky.color=color;
                sky.SetVector("_Phase",new Vector4(motion?clock:0,daily && opening?2:level,flashes?Mathf.Max(pulse,4*burst*(1-burst)):0,motion?collapse*(1-burst):0));
                model.Charge(clock,done/(float)drop.Swipes,pulse,motion?collapse:0,aim,color,motion);
                hum.pitch=1+done*.11f;
                ripple.rectTransform.localScale=Vector3.one*(1+1.44f*(1-pulse));
                ripple.color=EZTheme.WithAlpha(color,pulse*(flashes?.76f:.21f));
                cursor.rectTransform.anchoredPosition=Vector2.right*(motion?Mathf.SmoothStep(-96,96,Mathf.Repeat(clock*1.4f,1)):0);
                for(int j=0;j<3;j++)
                    arrows[j].localScale=Vector3.one*(motion ? .84f+.17f*Mathf.Sin(clock*8-j*1.4f):1);
                for(int i=0;i<trails.Length;i++)
                {
                    life[i]=Mathf.Max(0,life[i]-dt*4.6f);
                    trails[i].localScale=Vector3.one*life[i];
                    strokes[i].localScale=new Vector3(1,life[i],1);
                }
                yield return null;
            }
        }

        IEnumerator Release()
        {
            foreach(var arrow in arrows) arrow.gameObject.SetActive(false);
            guide.gameObject.SetActive(false);
            instruction.text="";
            caption.text=daily?"SHARD SURGE":summit?"SINGULARITY":special?"MILESTONE REACHED":"BOUNDARY COLLAPSE";
            EntropyMusic.DuckForReveal(2.25f);
            float duration=motion ? special?1.16f:daily?.88f:.75f : .16f;
            if(motion) Cue(core,"Charge",.55f,1.3f/duration);
            else Cue(core,"Lock",.48f,1.3f);
            for(float t=0;t<duration;t+=Time.unscaledDeltaTime)
            {
                collapse=Mathf.SmoothStep(0,1,t/duration);
                yield return null;
            }
            core.gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(.15f);
            if(AscentClient.Uid!=account) yield break;
            Impact(2);
            Cue(modal,"Collapse",daily?.63f:.51f,daily?.93f:1.24f-tier*.1f);
            yield return new WaitForSecondsRealtime(.12f);
            if(daily) Cue(modal,"Crest",.64f,1.22f);
            else Cue(modal,summit?"Singularity":TierName(tier),.82f);
            var pieces=new List<Item>();
            void Add(string id)
            {
                var item=Lookup(id);
                if(item!=null && item.name!="Shards" && item.name!="Capsule" && !pieces.Contains(item)) pieces.Add(item);
            }
            Add(drop.skin);
            Add(drop.crest);
            if(at>0)
            {
                if(prior?.Owns(node.skin)!=true) Add(node.skin);
                if(prior?.Owns(node.crest)!=true) Add(node.crest);
                Add(node.id);
            }
            if(motion)
            {
                var fragments=Box(stage,"EZ Fragments",0,44,1,1);
                modal.StartCoroutine(Scatter(fragments,IceBlue,535,38));
                int count=1+pieces.Count;
                var shards=new RectTransform[count];
                if(count>1) { Cue(stage,"Split",.42f); Impact(1); }
                for(int i=0;i<count;i++) shards[i]=count==1 ? Crystal(fragments,0,0,1):
                    CapsuleArt(fragments,TierColors[tier],i%5,0,0,.46f);
                for(float t=0;t<1;t+=Time.unscaledDeltaTime*1.85f)
                {
                    if(daily) burst=1-Mathf.Pow(1-t,2);
                    for(int i=0;i<count;i++)
                    {
                        float a=(i-(count-1)*.5f)*.79f;
                        shards[i].anchoredPosition=new Vector2(Mathf.Sin(a)*310,(Mathf.Cos(a)-.82f)*150)*Mathf.Sin(t*Mathf.PI);
                        shards[i].localScale=Vector3.one*((count==1?1.36f:.5f)*Mathf.Sin(t*Mathf.PI));
                    }
                    yield return null;
                }
            }
            if(AscentClient.Uid!=account) yield break;
            stage.gameObject.SetActive(false);
            sky.SetVector("_Phase",new Vector4(clock,tier,0,0));
            var host=parent.GetComponentInParent<AscentPanel>();
            var set=host?host.catalog.bundles?.FirstOrDefault(b=>pieces.Exists(x=>Array.IndexOf(b.items,x.id)>=0) && host.Complete(b)):null;
            ShowPrizes(parent,modal,pieces.ToArray(),drop.shards,at,false,()=>{
                closed?.Invoke();
                if(host && host.overlay && set!=null) host.SetFinale(set);
            },
                acknowledge:acknowledge ? ()=>AscentClient.Send("opened",drop.id) : null,daily:daily,priorBalance:prior?.Balance);
        }
    }
}
