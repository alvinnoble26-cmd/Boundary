using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Item=AscentCatalog.Item;
using Design=AscentShopArt.Design;

public sealed partial class AscentPanel
{
    void Features(Item item)
    {
        RectTransform menu=null;
        float x=tab==1 ? 188 : 309;
        ButtonAt(detail,"FEATURES",x,284,188,51,true,()=>{
            if(menu) { Clear(menu); menu=null; return; }
            var (look,feature,victory)=item.id switch {
                "nova" => ("Starforged armor","Orbiting halo","Double orbit spin"),
                "ember" => ("Volcanic fox","Dancing flame tail","Fireball flip"),
                "turtle" => ("Turtle shell","Green shell armor","Leaping spin"),
                "sun_ducker" => ("Solar warrior","Firebrand sword","Sword toss"),
                "stripes" => ("Striped armor","Flight sequence","Aerial flyby"),
                "burponaut" => ("Bubble helmet","Animated fins","Burponaut finale"),
                "flipshred" => ("Scarlet scarf","Animated pages","Flipshred finale"),
                "solmolt" => ("Solar wings","Evolving armor","Solmolt finale"),
                _ => ("Classic Beard","Beard tints","Visor glint")
            };
            var edge=Art(detail,EZSprites.Rounded,CardColor(item),x-110,118,408,262);
            menu=edge.rectTransform;
            menu.name="EZ Skin features";
            edge.raycastTarget=true;
            Art(menu,EZSprites.Rounded,NightBlue,0,0,400,254);
            string[] titles={"DESIGN","SIGNATURE","DEFAULT VICTORY"};
            string[] lines={look,feature,victory};
            for(int i=0;i<3;i++)
            {
                float y=96-i*79;
                Text(menu,titles[i],17,IceBlue,0,y,354,25,TMPro.TextAlignmentOptions.Left);
                Text(menu,lines[i],26,Snow,0,y-31,354,39,TMPro.TextAlignmentOptions.Left);
                if(i<2) Art(menu,null,Selected,0,y-55,354,2);
            }
        });
    }

    void RewardShow(Item[] items,int spent=0,bool complete=false)
    {
        if(!overlay || items.Length==0) return;
        var curtain=Curtain(safe,"EZ Unlock");
        var set=catalog.bundles?.FirstOrDefault(x=>items.Any(item=>x.items.Contains(item.id)) && Complete(x));
        if(spent>0) Cue(curtain,"Confirm",.78f);
        ShowPrizes(safe,curtain,items,0,0,false,()=>{
            if(set!=null && overlay && Complete(set)) SetFinale(set);
        },spent,complete || set!=null);
    }

    void SetFinale(AscentCatalog.Bundle set)
    {
        var modal=Curtain(safe,"EZ Set complete");
        var stage=Box(modal.transform,"EZ Collection podium",0,0,1500,806);
        var color=CardColor(Lookup(set.items[0]));
        Art(stage,EZSprites.SoftGlow,Color.Lerp(Panel,color,.6f),0,0,1740,1200);
        Text(stage,"COLLECTION COMPLETE",33,IceBlue,0,352,920,57);
        Text(stage,set.name.ToUpperInvariant(),64,Gold,0,272,1120,95);
        for(int i=0;i<set.items.Length;i++)
        {
            var item=Lookup(set.items[i]);
            var card=Art(stage,EZSprites.Rounded,Panel,(i-(set.items.Length-1)*.5f)*259,-11,240,383);
            if(UsesModel(item)) MerchantModel(card.transform,item,173);
            else Emblem(Box(card.transform,"EZ Insignia",0,23,198,210),item);
            Text(card.transform,item.Label,24,Snow,0,-139,225,50);
            if(GalleryMotion) card.StartCoroutine(Rise(card.rectTransform,i));
        }
        Cue(modal,"Flourish",.71f);
        modal.StartCoroutine(Scatter(stage,Gold,693,43));
        ButtonAt(stage,"DONE",0,-319,334,73,true,()=>Clear(modal.rectTransform));
        static IEnumerator Rise(RectTransform card,int index)
        {
            var point=card.anchoredPosition;
            for(float t=-.08f*index;t<1;t+=Time.unscaledDeltaTime*2)
            {
                float q=1-Mathf.Pow(1-Mathf.Max(0,t),3);
                card.anchoredPosition=Vector2.Lerp(Vector2.down*188,point,q);
                card.localScale=Vector3.one*(q+.11f*Mathf.Sin(Mathf.PI*q));
                yield return null;
            }
            card.localScale=Vector3.one;
            card.anchoredPosition=point;
        }
    }

    void History()
    {
        if(!overlay) return;
        var all=(user.recent??Array.Empty<string>()).Select(Lookup).Where(x=>x!=null && (!x.Skin || OriginalIndex(x)>=0) && Have(x)).Distinct().ToArray();
        bool fallback=all.Length==0;
        if(fallback) all=user.owned.Select(Lookup).Where(x=>x!=null && (!x.Skin || OriginalIndex(x)>=0) && Have(x)).Concat(Originals.Where(OwnsOriginal)).Distinct().Take(18).ToArray();
        var modal=Curtain(safe,"EZ History");
        var root=Box(modal.transform,"EZ Locker archive",0,0,1480,820);
        var owner=AscentClient.Uid;
        Text(root,fallback?"OWNED COSMETICS":"RECENT UNLOCKS",44,Snow,-340,358,755,64,TMPro.TextAlignmentOptions.Left);
        ButtonAt(root,"BACK",618,355,185,57,false,()=>Clear(modal.rectTransform));
        Text(root,"Tap an item to replay its entrance",24,IceBlue,202,357,602,48);
        for(int i=0;i<all.Length;i++)
        {
            var item=all[i];
            var card=Art(root,EZSprites.Rounded,Color.Lerp(Panel,CardColor(item),.27f),((i%6)-2.5f)*237,200-(i/6)*219,222,203);
            if(UsesModel(item)) card.StartCoroutine(ArchivePortrait(card,item));
            else Emblem(Box(card.transform,"EZ Item",0,21,138,132),item);
            Text(card.transform,item.Label,21,Snow,0,-74,206,40);
            Action(card,()=>{
                if(!modal || owner!=AscentClient.Uid || !Have(item)) return;
                ShowPrizes(safe,Curtain(safe,"EZ Replay",220),new[]{item},0,0,true,null);
            });
        }
    }

    static IEnumerator ArchivePortrait(Image card,Item item)
    {
        // The history grid can contain 18 entries. Cache one camera render per card.
        var model=Model(card.transform,item,0,21,106,141,true);
        yield return null;
        if(model && model.isActiveAndEnabled) model.FreezePortrait();
    }

    static void Atmosphere(Transform card,Item item,float width,float size)
    {
        var tone=CardColor(item);
        bool star=item.id=="sun_ducker" || item.id=="solmolt";
        if(star)
        {
            Art(card,EZSprites.Disc,item.id=="solmolt"?Ink:Gold,0,14,105*size,105*size);
            Art(card,EZSprites.RingThin,Snow,0,14,117*size,117*size);
        }
        for(int i=0;i<6;i++)
        {
            var sprite=item.id=="turtle"?EZSprites.RingThin:
                item.id=="stripes" || item.id=="flipshred"?EZSprites.Slash:star?EZSprites.Flare:EZSprites.Dot;
            var dim=(i%3*5+7)*size;
            var fleck=Art(card,sprite,Color.Lerp(tone,Snow,.6f),width*(.24f+i%3*.07f)*(i%2==0?1:-1),(i*22-49)*size,
                dim,item.id=="stripes"?dim*2.2f:dim);
            if(GalleryMotion) fleck.StartCoroutine(Bob(fleck.rectTransform,i*1.7f,9*size));
        }
    }

    static void DrawPack(RectTransform shop,int tier,int y,bool confirmation=false)
    {
        var root=Box(shop,"EZ Pack "+tier,confirmation?0:-278,y,100,101);
        root.localScale=Vector3.one*(confirmation?1.34f:.84f);
        bool vault=AscentClient.PackAmounts[tier]==AscentClient.VaultShards;
        Art(root,EZSprites.SoftGlow,vault?Gold:Blue,0,1,117,113);
        if(vault)
        {
            for(int i=-2;i<=2;i++)
            {
                var crystal=AscentShopArt.Draw(root,Design.Shard,i==0?Snow:IceBlue,i*17,13-Mathf.Abs(i)*6,27,55);
                crystal.localRotation=Quaternion.Euler(0,0,-i*18);
                if(GalleryMotion) root.GetComponentInParent<Image>().StartCoroutine(Bob(crystal,i*1.22f,4));
            }
            Art(root,EZSprites.Rounded,Gold,0,-16,104,46);
            Art(root,EZSprites.Rounded,NightBlue,0,-16,96,38);
            for(int side=-1;side<=1;side+=2) Art(root,EZSprites.Rounded,Gold,side*36,-16,10,40);
            AscentShopArt.Draw(root,Design.Spark,Gold,0,-16,33,33);
            Art(root,EZSprites.Flare,Snow,0,33,47,47);
            return;
        }
        if(tier>0)
        {
            Art(root,EZSprites.Rounded,tier==2?Gold:IceBlue,0,-8,93,70);
            Art(root,EZSprites.Rounded,NightBlue,0,-8,85,61);
        }
        int count=3+2*tier;
        for(int i=0;i<count;i++)
        {
            float p=i-(count-1)*.5f;
            var chip=AscentShopArt.Draw(root,Design.Shard,i%2==0?IceBlue:Blue,p*65/count,16-Mathf.Abs(p)*5,30,40);
            chip.localRotation=Quaternion.Euler(0,0,-p*13);
            if(GalleryMotion) root.GetComponentInParent<Image>().StartCoroutine(Bob(chip,i*.85f,4));
        }
        if(tier==0) return;
        Art(root,EZSprites.Rounded,Selected,0,-24,84,30);
        AscentShopArt.Draw(root,Design.Spark,Gold,0,-25,21,21);
        if(tier!=2) return;
        var beam=Art(root,EZSprites.Flare,Snow,0,10,79,84);
        var left=Art(root,EZSprites.Rounded,Blue,-37,0,17,74);
        var right=Art(root,EZSprites.Rounded,Blue,37,0,17,74);
        if(GalleryMotion) beam.StartCoroutine(Doors());
        IEnumerator Doors()
        {
            while(beam && GalleryMotion)
            {
                var t=Mathf.Repeat(Time.unscaledTime,3.65f);
                var q=Mathf.SmoothStep(0,1,Mathf.Min(t,3.65f-t)*2);
                left.rectTransform.anchoredPosition=Vector2.left*(12+25*q);
                right.rectTransform.anchoredPosition=Vector2.right*(12+25*q);
                beam.rectTransform.localScale=Vector3.one*(q*(.84f+.13f*Mathf.Sin(t*7)));
                yield return null;
            }
        }
    }
}
