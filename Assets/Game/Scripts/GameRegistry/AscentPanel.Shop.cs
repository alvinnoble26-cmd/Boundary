using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Item = AscentCatalog.Item;
using Design = AscentShopArt.Design;

public sealed partial class AscentPanel
{
    static readonly string[] Shelves={"SKINS","TINTS","EMOTES","TRAILS + POSES","ICONS","BANNERS"};
    static readonly Color[] OriginalColors={
        new Color32(58,187,255,255),new Color32(102,232,118,255),new Color32(255,120,51,255),
        new Color32(180,120,255,255),new Color32(52,224,213,255),new Color32(255,81,154,255),
        new Color32(255,186,52,255),new Color32(166,115,255,255),new Color32(255,93,42,255)
    };
    const float SkinPitch=314;
    Row[] cards;
    RectTransform shelf;
    int shelfIndex;
    RectTransform cachedSkins;
    TMP_Text skinTitle;
    Image[] skinDots;
    float skinCursor,nextSkinScroll;
    bool slidingSkins;
    Coroutine skinSnap;

    static int Shelf(Item item)
    {
        if(OriginalIndex(item)>=0) return 0;
        if(item.id.StartsWith("tint-",StringComparison.Ordinal)) return 1;
        if(item.id.StartsWith("emote-",StringComparison.Ordinal)) return 2;
        if(item.id.StartsWith("icon-",StringComparison.Ordinal)) return 4;
        if(item.id.StartsWith("banner-",StringComparison.Ordinal)) return 5;
        return 3;
    }

    static Color CardColor(Item item)
    {
        int index=OriginalIndex(item);
        return index>=0 ? OriginalColors[index] : AscentStyle.Tint(item.id);
    }

    internal static bool GalleryMotion => EZTheme.MotionEnabled && SettingsMenu.ScreenShakeEnabled && PlayerPrefs.GetInt("ascent.motion",1)!=0;

    static string CategoryLabel(Item item) => Shelf(item) switch {
        1 => "DRAG TO ROTATE BEARD",
        0 => "DRAG TO ROTATE",
        2 => "AUTOMATIC ARENA EMOTE",
        3 => AscentStyle.Pose(item.id) switch {
            1 => "SPIN LANDING VICTORY POSE",
            2 => "SOMERSAULT VICTORY POSE",
            3 => "WAVE RIDE VICTORY POSE",
            _ => "MOVEMENT TRAIL"
        },
        4 => "SHOWN IN THE ASCENT HEADER", _ => "DUEL NAMEPLATE BANNER"
    };

    RectTransform DetailPanel()
    {
        if(tab!=1) return Art(page,EZSprites.Rounded,Panel,341,-15,830,660).rectTransform;
        var rim=Art(page,EZSprites.Rounded,Color.Lerp(Panel,CardColor(list[selected]),.65f),464,-15,596,660);
        Art(rim.transform,EZSprites.Rounded,new Color32(12,26,62,255),0,0,588,652);
        return rim.rectTransform;
    }

    void Gallery()
    {
        Clear(shelf);
        shelf=Box(page,"EZ Gallery",0,0,1540,850);
        shelfIndex=Shelf(list[selected]);
        MarketRail(shelf,shelfIndex+Departments,Navigate);
        var grid=Box(shelf,"EZ Rack",-212,-14,910,660);
        grid.localScale=Vector3.one*.8f;
        var items=Array.FindAll(list,x=>Shelf(x)==shelfIndex);
        cards=new Row[items.Length];
        var title=Text(grid,Shelves[shelfIndex]+"   ("+items.Length+")",34,Snow,-196,326,500,50,TextAlignmentOptions.Left);
        Text(grid,"SWIPE TO BROWSE",23,IceBlue,260,326,370,47,TextAlignmentOptions.Right);
        if(shelfIndex==0)
        {
            SkinRack(grid,title);
            return;
        }
        content=Box(grid,"EZ Cards",0,-20,910,585);
        var swipe=content.gameObject.AddComponent<SkinCarouselSwipe>();
        swipe.Initialize(()=>ShiftShelf(-1),()=>ShiftShelf(1));
        int columns=items.Length>6 ? 4 : 3;
        for(int i=0;i<items.Length;i++)
        {
            // Four trails above three wider victory poses.
            int across=shelfIndex==3 && items.Length==7 && i>=columns ? 3 : columns;
            float pitch=910f/across;
            var row=cards[i]=new Row();
            row.root=Box(content,"EZ Card",pitch*(i%columns-(across-1)*.5f),i<columns?148:-148,pitch-14,280);
            row.data=Array.IndexOf(list,items[i]);
            Card(row,items[i],pitch-14);
            if(GalleryMotion) EZCascade.Reveal(row.root,i);
        }
        SelectCard();
        if(Application.isPlaying) StartCoroutine(Portraits(content));
    }

    void SkinRack(RectTransform grid,TMP_Text title)
    {
        skinTitle=title;
        skinCursor=selected;
        slidingSkins=false;
        cachedSkins=Box(grid,"EZ Offstage skins",0,0,1,1);
        cachedSkins.gameObject.SetActive(false);
        Art(grid,EZSprites.SoftGlow,new Color(.32f,.64f,1f,.65f),0,55,720,540);
        var viewport=Art(grid,null,Color.clear,0,43,914,512);
        viewport.raycastTarget=true;
        viewport.gameObject.AddComponent<RectMask2D>();
        content=Box(viewport.transform,"EZ Cards",0,12,910,490);
        skinDots=new Image[cards.Length];
        for(int i=0;i<cards.Length;i++)
            skinDots[i]=Art(grid,EZSprites.Disc,Mist,(i-(cards.Length-1)*.5f)*40,-205,15,15);
        RoadCard(Box(grid,"EZ Road shortcut",0,-291,890,108));

        var swipe=viewport.gameObject.AddComponent<SkinCarouselSwipe>();
        float start=0;
        bool grabbed=false;
        swipe.BeginSlide=()=>{
            StopSkinSnap();
            slidingSkins=true;
            grabbed=false;
            start=skinCursor;
        };
        swipe.Slide=dx=>{
            if(!slidingSkins || busy) return;
            skinCursor-=dx/SkinPitch;
            if(!grabbed && Mathf.Abs(skinCursor-start)>.1f)
            {
                grabbed=true;
                SfxManager.Cue(Fx.Grab,.18f,1.08f);
            }
            int nearest=WrapSkin(Mathf.FloorToInt(skinCursor+.5f));
            if(nearest!=selected) BrowseSkin(nearest);
            else PositionSkins();
        };
        swipe.EndSlide=()=>{
            slidingSkins=false;
            float travel=skinCursor-start;
            // A short, deliberate flick should still advance one skin. Longer drags
            // already selected each passing card and snap to the nearest center.
            if(!busy && Mathf.Abs(travel)>=.22f && Mathf.Abs(travel)<.5f &&
                WrapSkin(Mathf.FloorToInt(start+.5f))==selected)
                BrowseSkin(WrapSkin(selected+(travel>0 ? 1 : -1)));
            else SnapSkin();
        };
        swipe.ScrollCards=delta=>{
            if(busy || Time.unscaledTime<nextSkinScroll) return;
            float amount=Mathf.Abs(delta.x)>Mathf.Abs(delta.y) ? delta.x : -delta.y;
            if(Mathf.Abs(amount)<.01f) return;
            nextSkinScroll=Time.unscaledTime+.16f;
            BrowseSkin(WrapSkin(selected+(amount>0 ? 1 : -1)));
        };
        SelectCard();
    }

    int WrapSkin(int index) => (index%cards.Length+cards.Length)%cards.Length;
    float SkinDistance(int index) => Mathf.Repeat(index-skinCursor+cards.Length*.5f,cards.Length)-cards.Length*.5f;

    void BrowseSkin(int index)
    {
        bool forward=WrapSkin(index-selected)<=cards.Length/2;
        SfxManager.Cue(Fx.Browse,.34f,forward ? 1.04f : .96f);
        Select(index);
    }

    void StopSkinSnap()
    {
        if(skinSnap!=null) StopCoroutine(skinSnap);
        skinSnap=null;
    }

    void SnapSkin()
    {
        StopSkinSnap();
        float distance=SkinDistance(selected);
        if(!Application.isPlaying || !GalleryMotion || Mathf.Abs(distance)<.001f || Mathf.Abs(distance)>1.6f)
        {
            skinCursor=selected;
            PositionSkins();
            return;
        }
        skinSnap=StartCoroutine(Settle(content,skinCursor,distance));

        IEnumerator Settle(RectTransform rack,float from,float travel)
        {
            float duration=Mathf.Lerp(.12f,.25f,Mathf.Abs(travel));
            for(float t=0;t<1;t+=Time.unscaledDeltaTime/duration)
            {
                if(!rack || rack!=content || !rack.gameObject.activeInHierarchy) yield break;
                skinCursor=from+travel*(1-(1-t)*(1-t)*(1-t));
                PositionSkins();
                yield return null;
            }
            if(!rack || rack!=content || !rack.gameObject.activeInHierarchy) yield break;
            skinCursor=selected;
            PositionSkins();
            skinSnap=null;
        }
    }

    void PositionSkins()
    {
        // The first and last skins are neighbors. At each half-step the departing
        // card is already clipped, so only three live slots are ever needed.
        for(int i=0;i<cards.Length;i++)
        {
            float offset=SkinDistance(i);
            var row=cards[i];
            if(offset<=-1.5f || offset>1.5f)
            {
                if(row!=null && row.root.parent==content) row.root.SetParent(cachedSkins,false);
                continue;
            }
            bool entering=row==null || row.root.parent!=content;
            if(row==null)
            {
                row=cards[i]=new Row { data=i, root=Box(content,"EZ Card",0,0,216,280) };
                Card(row,list[i],216);
                var frame=Box(row.face.transform,"EZ Portrait",0,5,132,176);
                row.portrait=frame.gameObject.AddComponent<SkinPreview3D>();
                row.portrait.Initialize(list[i].id,true,true);
            }
            else if(entering) row.root.SetParent(content,false);

            // Cached cards retain the rendered texture, not a running second camera.
            if(entering && Application.isPlaying)
            {
                if(row.portrait.enabled) row.face.StartCoroutine(FreezeSkin(row.portrait));
                var image=(RectTransform)row.portrait.transform;
                image.anchoredPosition=Vector2.up*5;
                if(GalleryMotion) row.face.StartCoroutine(Bob(image,i*1.6f,4));
            }
            float d=Mathf.Abs(offset);
            float focus=1-Mathf.SmoothStep(0,1,d);
            float edge=Mathf.Max(0,d-1);
            row.root.anchoredPosition=new Vector2(offset*SkinPitch+Mathf.Sign(offset)*edge*180,-14*(1-focus));
            row.root.localScale=Vector3.one*(1.09f+.51f*focus-.3f*edge);
            row.face.color=Color.Lerp(Color.Lerp(Panel,OriginalColors[row.data],.82f),Gold,focus);
            row.jewel.gameObject.SetActive(row.data==selected);
        }

        static IEnumerator FreezeSkin(SkinPreview3D preview)
        {
            yield return null;
            if(preview && preview.isActiveAndEnabled) preview.FreezePortrait();
        }
    }

    void ShiftShelf(int step)
    {
        if(shelfIndex==0 && step<0) { Market(Departments-1); return; }
        if(shelfIndex==Shelves.Length-1 && step>0) { SfxManager.Cue(Fx.End); return; }
        int group=shelfIndex+step;
        int n=Array.FindIndex(list,x=>Shelf(x)==group);
        if(n<0) return;
        SfxManager.PlayAscentBrowse();
        Select(n);
    }

    void SelectCard()
    {
        if(Shelf(list[selected])!=shelfIndex) { Gallery(); return; }
        if(shelfIndex==0)
        {
            skinTitle.text=$"SKINS   {selected+1} OF {cards.Length}";
            for(int i=0;i<skinDots.Length;i++)
            {
                skinDots[i].color=i==selected ? Gold : Mist;
                skinDots[i].rectTransform.localScale=Vector3.one*(i==selected ? 1.55f : 1);
            }
            if(slidingSkins) PositionSkins();
            else SnapSkin();
            return;
        }
        foreach(var row in cards)
        {
            if(row.data<0) continue;
            bool focus=row.data==selected;
            row.face.color=focus ? Gold : Color.Lerp(Panel,CardColor(list[row.data]),.82f);
            row.jewel.gameObject.SetActive(focus);
        }
    }

    void Card(Row row,Item item,float width)
    {
        int index=OriginalIndex(item);
        Color tone=CardColor(item);
        bool owned=index>=0 ? OwnsOriginal(item) : user.Owns(item.id);
        bool equipped=owned && (index>=0 ? WearingOriginal(item) : user.Equipped(item.id));
        var root=row.root;
        Art(root,EZSprites.Rounded,new Color32(2,6,26,255),0,-6,width,280);
        row.face=Art(root,EZSprites.Rounded,tone,0,0,width,280);
        Action(row.face,()=>
        {
            Vector3 source=row.root.position;
            Select(row.data);
            if(detail && Application.isPlaying && GalleryMotion)
                StartCoroutine(Genie(detail,source,false));
        },true);
        if(GalleryMotion)
            row.face.gameObject.AddComponent<EZButtonFX>().Configure(false,null,null,null,Ink,Blue,Blue);
        var card=row.face.transform;
        Art(card,EZSprites.Rounded,Color.Lerp(NightBlue,tone,.33f),0,0,width-10,270);
        AscentShopArt.Draw(card,Design.Card,tone,0,0,width-10,270);
        Art(card,EZSprites.SoftGlow,Color.Lerp(tone,Color.white,.26f),0,7,width-12,202);
        AscentShopArt.Draw(card,Design.Spark,Snow,-width*.33f,38,23,23);
        AscentShopArt.Draw(card,Design.Spark,Color.Lerp(tone,Snow,.72f),width*.34f,-26,16,16);
        if(index>=0) Atmosphere(card,item,width,1);
        int pose=AscentStyle.Pose(item.id);
        if(pose>0)
        {
            var path=pose==1 ? Design.Spin : pose==2 ? Design.Flip : Design.Wave;
            AscentShopArt.Draw(card,path,Snow,0,2,178,134);
        }
        if(!UsesModel(item))
            AscentMark.Draw(Box(card,"EZ Miniature",0,6,240,210),item).rectTransform.localScale=Vector3.one*.81f;
        string name=index>=0 ? SkinAssetCatalog.Skins[index].name : item.name.Replace(" skin","");
        var title=Text(card,name.ToUpperInvariant(),28,Snow,0,107,width-35,38);
        title.fontStyle|=FontStyles.Italic;

        int price=index<0 ? item.amount : SkinPrice(item);
        bool goal=index>=0 && item.at>0;
        bool affordable=!owned && price>0 && WalletReady && user.Balance>=price;
        Color plate=equipped ? IceBlue : owned ? new Color32(33,78,99,255) : affordable ? Gold : Ink;
        Color text=equipped || affordable ? Ink : owned ? IceBlue : Gold;
        bool dual=goal && price>0 && !owned;
        Art(card,EZSprites.Rounded,NightBlue,0,dual?-96:-107,width-22,dual?73:50);
        Art(card,EZSprites.Rounded,plate,0,dual?-93:-103,width-22,dual?71:48);
        string label=equipped ? "EQUIPPED" : owned ? "OWNED" :
            price>0 ? $"{price:N0} SHARDS" : goal ? $"{item.at:N0} TROPHIES" : "VIEW DETAILS";
        float iconX=owned ? (equipped?-62:-51) : price>=1000 ? -77 : -65;
        AscentShopArt.Draw(card,owned ? Design.Check : goal && !dual ? Design.Cup : Design.Shard,text,iconX,dual?-78:-103,24,24);
        Text(card,label,dual?18:20,text,14,dual?-78:-103,Mathf.Min(155,width-58),dual?29:37);
        if(dual) Text(card,$"FREE AT {item.at:N0} T",17,text,0,-108,width-32,31);
        row.jewel=Art(card,EZSprites.Disc,Gold,width*.5f-14,124,30,30);
        AscentShopArt.Draw(row.jewel.transform,Design.Spark,NightBlue,0,0,22,22);
    }

    static readonly Color NightBlue=new Color32(5,16,53,255);
    static readonly Color IceBlue=new Color32(109,255,224,255);
    static bool UsesModel(Item item) => OriginalIndex(item)>=0 || item.Skin || Shelf(item)==1 || AscentStyle.Pose(item.id)>0;

    IEnumerator Portraits(RectTransform grid)
    {
        foreach(var row in cards)
        {
            if(!grid || !grid.gameObject.activeInHierarchy || grid!=content) yield break;
            if(row.data<0) continue;
            var item=list[row.data];
            if(!UsesModel(item)) continue;
            var image=Box(row.face.transform,"EZ Portrait",0,5,132,176);
            int pose=AscentStyle.Pose(item.id);
            if(pose>0)
            {
                image.anchoredPosition=Vector2.up*15;
                image.localRotation=Quaternion.Euler(0,0,pose==2 ? 142 : pose==3 ? -32 : 0);
            }
            var view=image.gameObject.AddComponent<SkinPreview3D>();
            view.Initialize(item.id,true,true);
            yield return null;
            if(view && view.isActiveAndEnabled && grid && grid==content)
            {
                view.FreezePortrait();
                if(GalleryMotion) row.face.StartCoroutine(Bob(image,row.data*1.6f,4));
            }
        }
    }

    void RoadCard(RectTransform card)
    {
        // A prior Apple owner can jump straight to the next unowned character milestone.
        var target=Array.Find(Originals,x=>x.at>user.trophies && !OwnsOriginal(x));
        int node=target==null ? -1 : Array.FindIndex(catalog.road,x=>x.at==target.at);
        int ready=Array.FindIndex(catalog.road,x=>user.Ready(x) || user.RoadDrop(x.id)!=null);
        if(ready>=0) node=ready;
        var edge=Art(card,EZSprites.Rounded,Gold,0,0,890,108);
        Action(edge,()=>Show(0,node));
        Art(edge.transform,EZSprites.Rounded,NightBlue,0,0,882,100);
        Art(edge.transform,EZSprites.SoftGlow,Gold,-382,0,114,96);
        AscentShopArt.Draw(edge.transform,Design.Cup,Gold,-382,0,74,74);
        AscentShopArt.Draw(edge.transform,Design.Spark,Snow,-347,28,17,17);
        Text(edge.transform,"TROPHY ROAD",32,Snow,-230,0,213,52).fontStyle|=FontStyles.Italic;
        string goal=ready>=0?"REWARD READY":target==null ? $"{user.trophies:N0} TROPHIES" :
            $"{SkinAssetCatalog.Skins[OriginalIndex(target)].name.ToUpperInvariant()} IN {target.at-user.trophies:N0}";
        Text(edge.transform,goal,23,Snow,48,11,306,44);
        float progress=Mathf.Clamp01((float)user.trophies/(target?.at ?? catalog.road[^1].at));
        Art(edge.transform,EZSprites.Rounded,Selected,48,-18,276,10);
        if(progress>0) Art(edge.transform,EZSprites.Rounded,Gold,48+138*(progress-1),-18,276*progress,10);
        Art(edge.transform,EZSprites.Rounded,Gold,320,0,206,66);
        Text(edge.transform,ready>=0?"VIEW REWARD":"VIEW ROAD",23,Ink,320,0,191,50);
    }

    void Spotlight(RectTransform hero,Color accent)
    {
        AscentShopArt.Draw(hero,Design.Stage,accent,0,0,588,390);
        Art(hero,EZSprites.SoftGlow,Color.Lerp(accent,Snow,.15f),0,41,550,328);
        var rays=Box(hero,"EZ Orbit",0,36,1,1);
        Art(rays,EZSprites.RingThin,new Color(1,1,1,.55f),0,0,273,273);
        Art(rays,EZSprites.RingThin,new Color(1,1,1,.19f),0,0,324,324);
        AscentShopArt.Draw(rays,Design.Spark,Snow,-119,67,23,23);
        AscentShopArt.Draw(rays,Design.Spark,Gold,122,-61,29,29);
        var flare=AscentShopArt.Draw(hero,Design.Spark,Snow,-178,110,47,47);
        AscentShopArt.Draw(hero,Design.Spark,accent,186,-28,31,31);
        AscentShopArt.Draw(hero,Design.Spark,Snow,208,73,23,23);
        if(Application.isPlaying && GalleryMotion)
            StartCoroutine(Spin(rays,flare));
    }

    void Celebrate(Item item)
    {
        if(!detail || selected<0 || selected>=list.Length || list[selected]!=item ||
            !GalleryMotion) return;
        var root=Box(detail,"EZ Unlock",0,90,1,1);
        var stars=new RectTransform[14];
        for(int i=0;i<stars.Length;i++)
        {
            var star=Art(root,EZSprites.Burst,i%2==0 ? Gold : Snow,0,0,36,36);
            stars[i]=star.rectTransform;
        }
        StartCoroutine(Burst());

        IEnumerator Burst()
        {
            for(float t=0;t<1;t+=Time.unscaledDeltaTime*1.3f)
            {
                if(!root || !root.gameObject.activeInHierarchy) yield break;
                float radius=60+147*(1-Mathf.Pow(1-t,3));
                for(int i=0;i<stars.Length;i++)
                {
                    float angle=2*Mathf.PI*i/stars.Length+.26f*t;
                    stars[i].anchoredPosition=new Vector2(radius*Mathf.Cos(angle),.75f*radius*Mathf.Sin(angle));
                    stars[i].localScale=Vector3.one*((i%2==0?1.4f:1f)*(1-t*t));
                    stars[i].localRotation=Quaternion.Euler(0,0,t*140);
                }
                yield return null;
            }
            Clear(root);
        }
    }

    static IEnumerator FocusPreview(RectTransform frame)
    {
        for(float t=0;t<1;t+=Time.unscaledDeltaTime*3.4f)
        {
            float size=.87f+.13f*Mathf.SmoothStep(0,1,t)+.11f*Mathf.Sin(t*Mathf.PI);
            frame.localScale=Vector3.one*size;
            yield return null;
        }
        frame.localScale=Vector3.one;
    }

    static IEnumerator Spin(RectTransform rays,RectTransform glint)
    {
        while(rays && rays.gameObject.activeInHierarchy)
        {
            rays.localRotation=Quaternion.Euler(0,0,Time.unscaledTime*7);
            glint.localScale=Vector3.one*(.73f+.27f*Mathf.Sin(Time.unscaledTime*4));
            yield return null;
        }
    }
}
