using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Item = AscentCatalog.Item;
using Design = AscentShopArt.Design;

public sealed partial class AscentPanel
{
    static readonly string[] Shelves={"SKINS","SUITS","TINTS","EMOTES","TRAILS + POSES","ICONS","BANNERS"};
    static readonly Color[] OriginalColors={
        new Color32(58,187,255,255),new Color32(102,232,118,255),new Color32(255,120,51,255),
        new Color32(180,120,255,255),new Color32(52,224,213,255),new Color32(255,81,154,255),
        new Color32(255,186,52,255)
    };
    RectTransform shelf;
    int shelfIndex;

    static int Shelf(Item item)
    {
        if(OriginalIndex(item)>=0) return 0;
        if(item.Skin) return 1;
        if(item.id.StartsWith("tint-",StringComparison.Ordinal)) return 2;
        if(item.id.StartsWith("emote-",StringComparison.Ordinal)) return 3;
        if(item.id.StartsWith("icon-",StringComparison.Ordinal)) return 5;
        if(item.id.StartsWith("banner-",StringComparison.Ordinal)) return 6;
        return 4;
    }

    static Color CardColor(Item item)
    {
        int index=OriginalIndex(item);
        return index>=0 ? OriginalColors[index] : AscentStyle.Tint(item.id);
    }

    internal static bool GalleryMotion => EZTheme.MotionEnabled && SettingsMenu.ScreenShakeEnabled && PlayerPrefs.GetInt("ascent.motion",1)!=0;

    static string CategoryLabel(Item item) => Shelf(item) switch {
        1 => item.id.StartsWith("epic-",StringComparison.Ordinal) ? "EPIC     /     DRAG TO ROTATE" : "RARE     /     DRAG TO ROTATE",
        2 => "BEARD TINT     /     DRAG TO ROTATE",
        0 => "SKIN     /     DRAG TO ROTATE",
        3 => GalleryMotion ? "AUTO EMOTE    /    TAP FACE TO TRY" : "AUTOMATIC ARENA EMOTE",
        4 => AscentStyle.Pose(item.id) switch {
            1 => "VICTORY POSE    /    SPIN LANDING",
            2 => "VICTORY POSE    /    SOMERSAULT",
            3 => "VICTORY POSE    /    WAVE RIDE",
            _ => "MOVEMENT TRAIL"
        },
        5 => "ICON   /   SHOWN BESIDE THE ASCENT", _ => "BANNER   /   DUEL NAMEPLATE"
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
        Text(grid,Shelves[shelfIndex]+"    /    "+Array.FindAll(list,x=>Shelf(x)==shelfIndex).Length,34,Snow,-196,326,500,50,TextAlignmentOptions.Left);
        Text(grid,"SWIPE TO BROWSE",23,IceBlue,260,326,370,47,TextAlignmentOptions.Right);
        content=Box(grid,"EZ Cards",0,-20,910,585);
        var swipe=content.gameObject.AddComponent<SkinCarouselSwipe>();
        swipe.Initialize(()=>ShiftShelf(-1),()=>ShiftShelf(1));
        var indices=Array.FindAll(list,x=>Shelf(x)==shelfIndex);
        int columns=indices.Length>6 ? 4 : 3;
        for(int i=0;i<rows.Length;i++)
        {
            // Four trails above three wider victory poses. Only Skins gets a Road shortcut.
            int across=shelfIndex==4 && indices.Length==7 && i>=columns ? 3 : columns;
            float pitch=910f/across;
            var row=rows[i]=new Row();
            row.root=Box(content,"EZ Card",pitch*(i%columns-(across-1)*.5f),i<columns?148:-148,pitch-14,280);
            if(i>=indices.Length)
            {
                if(i==7 && shelfIndex==0) RoadCard(row.root);
                else row.root.gameObject.SetActive(false);
                continue;
            }
            row.data=Array.IndexOf(list,indices[i]);
            Card(row,indices[i],pitch-14);
        }
        SelectCard();
        if(Application.isPlaying) StartCoroutine(Portraits(content));
    }

    void ShiftShelf(int step)
    {
        if(shelfIndex==0 && step<0) { Market(Departments-1); return; }
        if(shelfIndex==Shelves.Length-1 && step>0) { OpenWallet(); return; }
        int group=shelfIndex+step;
        int n=Array.FindIndex(list,x=>Shelf(x)==group);
        if(n<0) return;
        SfxManager.PlayAscentBrowse();
        Select(n);
    }

    void SelectCard()
    {
        if(Shelf(list[selected])!=shelfIndex) { Gallery(); return; }
        foreach(var row in rows)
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
        Action(row.face,()=>Select(row.data),true);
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
    static bool UsesModel(Item item) => OriginalIndex(item)>=0 || item.Skin || Shelf(item)==2 || AscentStyle.Pose(item.id)>0;

    IEnumerator Portraits(RectTransform grid)
    {
        // Render at most one new miniature per frame. Only the large preview stays live.
        foreach(var row in rows)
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
        card.name="EZ Road shortcut";
        // A prior Apple owner can jump straight to the next unowned character milestone.
        var target=Array.Find(Originals,x=>x.at>user.trophies && !OwnsOriginal(x));
        int node=target==null ? -1 : Array.FindIndex(catalog.road,x=>x.at==target.at);
        int ready=Array.FindIndex(catalog.road,x=>user.Ready(x) || user.RoadDrop(x.id)!=null);
        if(ready>=0) node=ready;
        var edge=Art(card,EZSprites.Rounded,Gold,0,0,213,280);
        Action(edge,()=>Show(0,node));
        Art(edge.transform,EZSprites.Rounded,NightBlue,0,0,203,270);
        AscentShopArt.Draw(edge.transform,Design.Card,new Color32(82,107,252,255),0,0,203,270);
        Text(edge.transform,"TROPHY ROAD",27,Snow,0,107,182,38).fontStyle|=FontStyles.Italic;
        Art(edge.transform,EZSprites.SoftGlow,Gold,0,26,184,146);
        AscentShopArt.Draw(edge.transform,Design.Cup,Gold,0,29,105,105);
        AscentShopArt.Draw(edge.transform,Design.Spark,Snow,46,65,20,20);
        AscentShopArt.Draw(edge.transform,Design.Spark,Gold,-58,19,17,17);
        string goal=ready>=0?"REWARD READY":target==null ? $"{user.trophies:N0} TROPHIES" :
            $"{SkinAssetCatalog.Skins[OriginalIndex(target)].name.ToUpperInvariant()} IN {target.at-user.trophies:N0}";
        Text(edge.transform,goal,18,Snow,0,-39,187,30);
        float progress=Mathf.Clamp01((float)user.trophies/(target?.at ?? catalog.road[^1].at));
        Art(edge.transform,EZSprites.Rounded,Ink,0,-63,173,10);
        if(progress>0) Art(edge.transform,EZSprites.Rounded,Gold,86.5f*(progress-1),-63,173*progress,10);
        Art(edge.transform,EZSprites.Rounded,Gold,0,-103,191,48);
        Text(edge.transform,ready>=0?"FREE   /   ROAD":"VIEW ROAD",21,Ink,0,-103,180,40);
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
        if(Shelf(list[selected])==3 && GalleryMotion)
        {
            var tryFace=Art(hero,EZSprites.Disc,Color.clear,0,34,195,195);
            tryFace.name="EZ Try emote";
            Action(tryFace,()=>{
                var mark=hero.GetComponentInChildren<AscentMark>();
                if(!mark || !Application.isPlaying || !GalleryMotion) return;
                if(emotePop!=null) StopCoroutine(emotePop);
                emotePop=StartCoroutine(PreviewEmote(mark.rectTransform));
            },true);
        }
        if(Application.isPlaying && GalleryMotion)
            StartCoroutine(Spin(rays,flare));
    }

    Coroutine emotePop;
    IEnumerator PreviewEmote(RectTransform mark)
    {
        for(float t=0;t<1;t+=Time.unscaledDeltaTime*1.7f)
        {
            if(!mark || !mark.gameObject.activeInHierarchy) yield break;
            float spring=Mathf.Sin(Mathf.PI*t);
            mark.localScale=Vector3.one*(1+.38f*spring+.11f*spring*Mathf.Sin(4*Mathf.PI*t));
            mark.anchoredPosition=Vector2.up*(spring*25);
            mark.localRotation=Quaternion.Euler(0,0,12*spring*Mathf.Sin(3*Mathf.PI*t));
            yield return null;
        }
        if(mark)
        {
            mark.localRotation=Quaternion.identity;
            mark.anchoredPosition=Vector2.zero;
            mark.localScale=Vector3.one;
        }
        emotePop=null;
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
