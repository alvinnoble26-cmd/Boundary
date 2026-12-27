using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using System.Threading.Tasks;
using Item=AscentCatalog.Item;

public sealed partial class AscentPanel
{
    static readonly Dictionary<string,AudioClip> CueBank=new();
    static void Cue(Component owner,string key,float gain=.7f,float pitch=1)
    {
        if(!owner || !owner.gameObject.activeInHierarchy) return;
        if(!CueBank.TryGetValue(key,out var clip))
            CueBank[key]=clip=Resources.Load<AudioClip>("Boundary/Ascent"+key);
        if(!clip) return;
        // Separate pitched voices keep a later swipe from retuning a playing announcement.
        var host=new GameObject("Ascent "+key);
        host.transform.SetParent(owner.transform,false);
        var source=host.AddComponent<AudioSource>();
        source.playOnAwake=false;
        source.clip=clip;
        source.pitch=pitch;
        source.volume=gain;
        source.Play();
        // Tied to the UI lifetime, including when the game clock is paused.
        var runner=owner.GetComponent<MonoBehaviour>();
        if(runner && runner.isActiveAndEnabled) runner.StartCoroutine(Release());
        else Destroy(host,clip.length/pitch+.04f);
        IEnumerator Release()
        {
            yield return new WaitForSecondsRealtime(clip.length/pitch+.04f);
            if(host) Destroy(host);
        }
    }
#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void AscentImpact(int level);
#endif
    static void Impact(int level)
    {
#if UNITY_IOS && !UNITY_EDITOR
        if(GalleryMotion && SettingsMenu.ScreenShakeEnabled) AscentImpact(level);
#endif
    }

    static Image Curtain(RectTransform parent,string title,int order=205)
    {
        var panel=Art(parent,null,Ink,0,0,0,0);
        panel.name=title;
        panel.raycastTarget=true;
        EZ.Stretch(panel.rectTransform,-1200,-1200,-1200,-1200);
        var canvas=panel.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting=true;
        canvas.sortingOrder=order;
        panel.gameObject.AddComponent<GraphicRaycaster>();
        return panel;
    }

    static void FitScreen(RectTransform stage,RectTransform parent)
    {
        var area=parent.rect;
        stage.localScale=Vector3.one*Mathf.Clamp(Mathf.Min(area.width/1320f,area.height/842f),.05f,1);
    }

    static Item Lookup(string id)
    {
        if(string.IsNullOrEmpty(id)) return null;
        var c=AscentCatalog.Load();
        return c.Character(id)??c.Find(id);
    }

    static IEnumerator Scatter(RectTransform root,Color paint,float radius,int count=18)
    {
        if(!GalleryMotion || !SettingsMenu.ScreenFlashesEnabled) yield break;
        var rays=new RectTransform[count];
        for(int i=0;i<count;i++)
        {
            rays[i]=Art(root,i%3==0?EZSprites.Flare:EZSprites.Rounded,i%4==0?Snow:paint,0,0,
                i%3==0?42:7,i%3==0?42:72).rectTransform;
        }
        for(float t=0;t<1;t+=Time.unscaledDeltaTime*1.5f)
        {
            if(!root || !root.gameObject.activeInHierarchy) yield break;
            for(int i=0;i<count;i++)
            {
                float a=i*2.4f+t*.26f;
                float r=(.24f+.76f*(1-Mathf.Pow(1-t,3)))*radius*(.7f+.15f*(i%4));
                rays[i].anchoredPosition=new Vector2(Mathf.Cos(a)*r,Mathf.Sin(a)*r*.81f);
                rays[i].localScale=Vector3.one*(1-t*t);
                rays[i].localRotation=Quaternion.Euler(0,0,a*Mathf.Rad2Deg-90);
            }
            yield return null;
        }
        foreach(var ray in rays) Clear(ray);
    }

    static IEnumerator WalletFlow(RectTransform root,TMPro.TMP_Text label,Vector2 from,Vector2 to,int before,int after)
    {
        if(!label || !root) yield break;
        label.text=$"{before:N0} SHARDS";
        if(!GalleryMotion || before==after) { label.text=$"{after:N0} SHARDS"; yield break; }
        const int count=12;
        var chips=new RectTransform[count];
        for(int i=0;i<count;i++) chips[i]=AscentShopArt.Draw(root,AscentShopArt.Design.Shard,i%3==0?Gold:IceBlue,0,0,33,40);
        int last=0;
        for(float t=0;t<1.1f;t+=Time.unscaledDeltaTime)
        {
            if(!root || !label || !root.gameObject.activeInHierarchy) yield break;
            int arrived=0;
            for(int i=0;i<count;i++)
            {
                float q=Mathf.Clamp01((t-.032f*i)/.66f);
                var dir=new Vector2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f));
                var middle=from+dir*(150+i%4*30)+Vector2.up*86;
                chips[i].anchoredPosition=Vector2.Lerp(Vector2.Lerp(from,middle,q),Vector2.Lerp(middle,to,q),q);
                chips[i].localScale=Vector3.one*(q==1?0:Mathf.Clamp01(q*9));
                chips[i].localRotation=Quaternion.Euler(0,0,180*q);
                if(q>=1) arrived++;
            }
            if(arrived!=last)
            {
                label.text=$"{Mathf.RoundToInt(Mathf.Lerp(before,after,arrived/(float)count)):N0} SHARDS";
                label.transform.localScale=Vector3.one*1.1f;
                if(arrived/4!=last/4) Cue(root,"Confirm",.34f,1+arrived*.035f);
                last=arrived;
            }
            label.transform.localScale=Vector3.Lerp(label.transform.localScale,Vector3.one,Time.unscaledDeltaTime*11);
            yield return null;
        }
        if(!label || !root) yield break;
        label.transform.localScale=Vector3.one;
        label.text=$"{after:N0} SHARDS";
        foreach(var chip in chips) Clear(chip);
    }
    static void ShowPrizes(RectTransform parent,Image curtain,Item[] items,int shards,int at,bool replay,Action dismissed,
        int spent=0,bool complete=false,Func<Task<bool>> acknowledge=null,bool daily=false,int? priorBalance=null)
    {
        var account=AscentClient.Uid;
        var host=parent.GetComponentInParent<AscentPanel>();
        var screen=Box(curtain.transform,"EZ Prize stage",0,0,1280,804);
        var count=items.Length+(shards>0?1:0);
        int pageIndex=0;
        Item chosen=null;
        RectTransform slide=null;
        bool closing=false;
        curtain.StartCoroutine(Watch());
        IEnumerator Watch()
        {
            float check=0;
            while(curtain && screen)
            {
                if(Time.unscaledTime>=check)
                {
                    if(AscentClient.Uid!=account) { Clear(curtain.rectTransform); yield break; }
                    check=Time.unscaledTime+.33f;
                }
                FitScreen(screen,parent);
                yield return null;
            }
        }
        async void Finish(Item equip=null)
        {
            if(closing || !curtain || account!=AscentClient.Uid) return;
            closing=true;
            equip??=chosen;
            if(acknowledge!=null)
            {
                // Finish the existing receipt before any Equip request changes the wallet sequence.
                var saved=await acknowledge();
                if(!curtain || !screen || account!=AscentClient.Uid) return;
                if(!saved)
                {
                    closing=false;
                    Text(screen,"Still saved. Reopen this capsule to resume.",22,Gold,0,-387,933,45);
                    ButtonAt(screen,"CLOSE",0,-319,774,76,true,()=>Clear(curtain.rectTransform));
                    return;
                }
            }
            Clear(curtain.rectTransform);
            dismissed?.Invoke();
            if(equip!=null && host && host.overlay)
            {
                if(OriginalIndex(equip)>=0) host.EquipOriginal(equip);
                else host.Commit("equip",equip);
            }
        }
        void Page()
        {
            Clear(slide);
            slide=Box(screen,"EZ Reward reveal",0,0,1280,804);
            bool summary=pageIndex==count;
            bool money=shards>0 && pageIndex==0;
            var item=summary || money?null:items[pageIndex-(shards>0?1:0)];
            var tone=item==null?Gold:CardColor(item);
            Art(slide,EZSprites.SoftGlow,Color.Lerp(Ink,tone,.4f),0,25,1360,1070);
            Text(slide,summary ? "REWARD SUMMARY" : replay ? "LOCKER REPLAY" :
                at==50000?"ZENITH    /    50,000 TROPHIES":at>0?$"TROPHY ROAD    /    {at:N0}":
                daily?"DAILY SHARDS":money?"CAPSULE REWARD":LockerGroup(item)==1?"NEW SKIN":"NEW COSMETIC",36,IceBlue,0,349,742,62);
            if(!summary && count>1)
                Text(slide,$"{count-pageIndex-1} REMAINING",21,Mist,-492,347,242,44);
            var hold=Box(slide,"EZ Showcase",0,62,760,414);
            var name=Text(slide,summary?complete?"COLLECTION COMPLETE":"ALL REWARDS SAVED":
                money?$"+{shards:N0} SHARDS":item.Label.ToUpperInvariant(),51,Snow,0,-175,1100,76);
            if(summary)
            {
                int cols=items.Length+(shards>0?1:0);
                for(int i=0;i<cols;i++)
                {
                    float x=(i-(cols-1)*.5f)*Mathf.Min(260,1160f/cols);
                    var cell=Box(hold,"EZ Summary item",x,0,212,300);
                    Art(cell,EZSprites.Rounded,Panel,0,0,202,270);
                    if(i==items.Length)
                    {
                        Crystal(cell,0,20,.87f);
                        Text(cell,$"+{shards:N0} SHARDS",21,Gold,0,-99,196,42);
                    }
                    else
                    {
                        var reward=items[i];
                        if(UsesModel(reward)) Model(cell,reward,0,20,126,168,true);
                        else Emblem(Box(cell,"EZ Emblem",0,20,142,144),reward);
                        Text(cell,reward.Label,21,Snow,0,-99,186,42);
                    }
                }
                if(complete) { Cue(slide,"Flourish"); curtain.StartCoroutine(Scatter(hold,Gold,510,32)); }
            }
            else if(money)
            {
                if(daily)
                {
                    var cluster=Box(hold,"EZ Daily crystals",0,0,360,287);
                    Art(cluster,EZSprites.SoftGlow,Gold,0,0,565,477);
                    for(int j=-2;j<=2;j++)
                    {
                        var crystal=AscentShopArt.Draw(cluster,AscentShopArt.Design.Shard,j==0?Gold:IceBlue,
                            j*65,18-27*Mathf.Abs(j),132-18*Mathf.Abs(j),183-25*Mathf.Abs(j));
                        crystal.localRotation=Quaternion.Euler(0,0,-j*23);
                        if(j==0) crystal.SetAsLastSibling();
                    }
                    if(GalleryMotion) curtain.StartCoroutine(FocusPreview(cluster));
                    Text(slide,"Saved to your wallet",23,IceBlue,0,-233,665,42);
                }
                else Crystal(hold,0,0,1.75f);
                Cue(slide,"Shards",daily?.92f:.7f);
                curtain.StartCoroutine(Scatter(hold,Gold,365));
            }
            else
            {
                Demonstrate(hold,item,name,false);
                Cue(slide,LockerGroup(item)==8?"Crest":"Flourish",.64f);
                Impact(1);
            }
            int balance=AscentClient.State?.Balance??0;
            int before=pageIndex==0 && !replay?Mathf.Max(0,balance-shards+spent):balance;
            if(daily) before=priorBalance.HasValue && balance-priorBalance.Value==shards ? priorBalance.Value : balance;
            var total=Text(slide,$"{before:N0} SHARDS",25,Gold,479,347,301,56);
            if(before!=balance)
                curtain.StartCoroutine(WalletFlow(slide,total,spent>0?new Vector2(479,347):Vector2.up*60,
                    spent>0?Vector2.up*60:new Vector2(479,347),before,balance));
            bool equip=item!=null && host && host.overlay && !host.busy &&
                (OriginalIndex(item)>=0 ? OwnsOriginal(item) : AscentClient.State?.Owns(item.id)==true) &&
                !replay && (chosen==null || OriginalIndex(item)>=0 || item.Skin);
            bool last=summary || count==1;
            if(item!=null)
            {
                string kind=OriginalIndex(item)>=0 ? item.at>0?"TROPHY ROAD SKIN":"ORIGINAL SKIN" :
                    item.Skin ? item.id.StartsWith("epic-",StringComparison.Ordinal)?"EPIC SUIT":
                    item.id.StartsWith("rare-",StringComparison.Ordinal)?"RARE SUIT":"TROPHY ROAD SUIT":null;
                Text(slide,kind??Usage(item)??"Available in your Locker",22,Mist,0,-235,966,42);
            }
            var frame=slide;
            if(equip) ButtonAt(slide,count==1?"EQUIP NOW":"EQUIP ON FINISH",183,-320,336,69,true,()=>{
                if(closing || !frame || !frame.gameObject.activeInHierarchy) return;
                if(count==1) Finish(item);
                else { chosen=item; pageIndex++; Page(); }
            });
            if(summary && chosen!=null) Text(slide,"Equipping "+chosen.Label+" on finish",22,IceBlue,0,-235,960,44);
            ButtonAt(slide,last?"DONE":pageIndex==count-1?"SUMMARY":"CONTINUE",equip?-183:0,-320,336,69,!equip,()=>{
                if(closing || !frame || !frame.gameObject.activeInHierarchy) return;
                if(last) Finish();
                else { pageIndex++; Page(); }
            });
        }
        Page();
    }

    static SkinPreview3D Model(Transform root,Item item,float x,float y,float width,float height,bool portrait=false)
    {
        var preview=Box(root,"EZ Reward model",x,y,width,height).gameObject.AddComponent<SkinPreview3D>();
        preview.Initialize(item.id,true,portrait);
        return preview;
    }

    // Preview controls move only the offscreen display, never a player or replicated loadout.
    static void Demonstrate(RectTransform root,Item item,TMPro.TMP_Text title,bool practice)
    {
        int kind=LockerGroup(item);
        Color tint=CardColor(item);
        var deck=Art(root,EZSprites.RingThin,tint,0,-153,514,101);
        var shadow=Art(root,EZSprites.Disc,Color.Lerp(Ink,tint,.15f),0,-152,456,84);
        var actor=Box(root,"EZ Demonstration",0,0,1,1);
        bool fighter=kind==1 || kind==2 || kind==3 || kind==4 || kind==6 || kind==7;
        var subject=item;
        if(kind==3 || kind==4)
        {
            var active=Lookup(AscentClient.State?.Feature);
            subject=active!=null && (active.Skin || LockerGroup(active)==2) ? active :
                Originals.FirstOrDefault(WearingOriginal)??Lookup("beard");
        }
        if(kind==7) subject=Lookup("beard");
        var preview=fighter ? Model(actor,subject,0,12,248,332) : null;
        RectTransform emblem=null;
        AscentMark mark=null;
        if(!fighter || kind==4 || kind==7)
        {
            emblem=Box(actor,"EZ Emblem",kind==4?131:0,kind==4?112:10,240,210);
            mark=AscentMark.Draw(emblem,item);
            if(kind==5)
            {
                var display=FirebaseManager.I && FirebaseManager.I.IsReady ? FirebaseManager.I.CurrentUser?.DisplayName : null;
                var plate=Art(emblem,EZSprites.Rounded,Ink,0,-81,227,44);
                var username=Text(plate.transform,string.IsNullOrWhiteSpace(display)?"PLAYER":display,22,Snow,0,0,209,39);
                username.richText=false;
            }
            if(kind==11)
            {
                var selected=Lookup(AscentClient.State?.Feature);
                if(selected!=null && LockerGroup(selected)==9)
                    AscentMark.Draw(emblem,selected).rectTransform.localScale=Vector3.one*.52f;
                else AscentShopArt.Draw(emblem,AscentShopArt.Design.Cup,Gold,0,0,74,74);
            }
            if(kind==7) emblem.gameObject.SetActive(false);
            if(item.at>=2000) Text(emblem,(item.at/1000).ToString(),44,Snow,0,0,90,90);
        }
        if(item.id=="sun_ducker" || item.id=="solmolt")
        {
            var sun=Art(root,EZSprites.SoftGlow,Gold,0,30,640,610);
            sun.transform.SetAsFirstSibling();
            for(int i=0;i<10;i++)
            {
                var ray=Art(root,EZSprites.Slash,Color.Lerp(tint,Gold,.5f),0,10,20,380);
                ray.rectTransform.localRotation=Quaternion.Euler(0,0,i*18);
                ray.transform.SetSiblingIndex(1);
            }
        }
        var rivets=kind==8 || kind==11 ? new RectTransform[8] : null;
        if(rivets!=null)
            for(int i=0;i<rivets.Length;i++)
            {
                rivets[i]=Art(actor,EZSprites.Rounded,i%2==1?Gold:IceBlue,0,0,16,28).rectTransform;
                rivets[i].localRotation=Quaternion.Euler(0,0,i*45+90);
            }
        var trail=new RectTransform[14];
        if(kind==3 || item.id=="stripes" || item.id=="burponaut")
            for(int i=0;i<trail.Length;i++)
            {
                trail[i]=Art(root,EZSprites.Flare,Color.Lerp(tint,IceBlue,i/14f),0,0,28,28).rectTransform;
                trail[i].SetSiblingIndex(2);
            }
        bool move=GalleryMotion;
        float start=Time.unscaledTime;
        Vector2 cursor=Vector2.zero;
        if(practice)
        {
            var pad=Art(root,null,new Color(0,0,0,.001f),0,0,1010,440);
            pad.raycastTarget=true;
            var input=pad.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var drag=new UnityEngine.EventSystems.EventTrigger.Entry{eventID=UnityEngine.EventSystems.EventTriggerType.Drag};
            drag.callback.AddListener(e=>{
                var p=(UnityEngine.EventSystems.PointerEventData)e;
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(root,p.position,p.pressEventCamera,out var pos))
                    cursor=new Vector2(Mathf.Clamp(pos.x,-336,336),Mathf.Clamp(pos.y,-108,108));
            });
            input.triggers.Add(drag);
            ButtonAt(root,"REPLAY",438,-186,195,55,true,()=>{
                start=Time.unscaledTime;
                cursor=Vector2.zero;
                if(mark) mark.Restart();
                Cue(root,"Motor");
            });
        }
        deck.StartCoroutine(Act());
        IEnumerator Act()
        {
            var portrait=preview?preview.GetComponent<RawImage>():null;
            var paint=title?title.color:Snow;
            bool fired=false;
            float previous=0;
            while(root && root.gameObject.activeInHierarchy)
            {
                float time=Time.unscaledTime-start;
                if(practice && Keyboard.current is { } keys)
                {
                    var dir=new Vector2(keys.rightArrowKey.ReadValue()-keys.leftArrowKey.ReadValue(),
                        keys.upArrowKey.ReadValue()-keys.downArrowKey.ReadValue());
                    cursor+=dir*Time.unscaledDeltaTime*346;
                    cursor=new Vector2(Mathf.Clamp(cursor.x,-336,336),Mathf.Clamp(cursor.y,-108,108));
                }
                if(time<previous) fired=false;
                previous=time;
                float entry=move?Mathf.Clamp01(time/.94f):1;
                float reveal=move?Mathf.SmoothStep(0,1,(time-.36f)/.24f):1;
                if(title) title.color=EZTheme.WithAlpha(paint,reveal);
                if(portrait)
                {
                    portrait.color=Color.Lerp(kind==2?new Color(.28f,.39f,.72f):new Color(.025f,.044f,.12f),Snow,reveal);
                    preview.Entrance(entry,item.id);
                }
                if(!fired && reveal>.52f)
                {
                    fired=true;
                    if(kind==7) { Cue(root,"Collapse"); mark.Restart(); }
                    deck.StartCoroutine(Scatter(actor,tint,kind==7?408:290));
                }
                if(kind==7)
                {
                    if(preview.gameObject.activeSelf==fired) preview.gameObject.SetActive(!fired);
                    if(emblem.gameObject.activeSelf!=fired) emblem.gameObject.SetActive(fired);
                }
                if(emblem)
                {
                    float pop=1+.18f*Mathf.Sin(entry*Mathf.PI);
                    emblem.localScale=kind==5?new Vector3(Mathf.Max(.03f,reveal),1,1):
                        Vector3.one*pop*(kind==4?.58f:kind==7?1.75f:1);
                    if(rivets!=null) for(int i=0;i<rivets.Length;i++)
                    {
                        float angle=i*Mathf.PI/4;
                        rivets[i].anchoredPosition=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(111+(1-entry)*235)+Vector2.up*10;
                        rivets[i].localScale=Vector3.one*(1-entry);
                    }
                }
                float run=move?Mathf.Sin(time*2.6f):0;
                float x=cursor.x!=0?cursor.x:kind==3?run*238:0;
                float y=cursor.y*.45f+(move && kind==3?Mathf.Abs(Mathf.Sin(time*11))*12:0);
                actor.anchoredPosition=new Vector2(x,y);
                float scale=.57f+.43f*entry+.16f*Mathf.Sin(Mathf.PI*entry);
                actor.localScale=Vector3.one*scale;
                deck.rectTransform.anchoredPosition=new Vector2(x,-153+y);
                shadow.rectTransform.anchoredPosition=new Vector2(x,-152+y);
                if(trail[0])
                {
                    for(int i=trail.Length-1;i>=0;i--)
                    {
                        var point=trail[i];
                        if(item.id=="burponaut")
                            point.anchoredPosition=new Vector2(x+(i%2==0?42:-42),y-67-i*6);
                        else point.anchoredPosition=move && i>0?trail[i-1].anchoredPosition:
                            new Vector2(x-(move?0:i*10),y-45);
                        point.localScale=Vector3.one*(1.7f-i*.1f);
                    }
                }
                if(!move && !practice) yield break;
                if(!practice && time>1.05f && kind!=3 && item.id!="burponaut") yield break;
                yield return null;
            }
        }
    }
}
