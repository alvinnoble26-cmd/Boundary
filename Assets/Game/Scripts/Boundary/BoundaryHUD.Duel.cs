using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class BoundaryHUD
{
    private bool duelShown;

    static Transform LocalCanvas(BoundaryPlayerState fighter)
    {
        return activeInstance && fighter && fighter.isOwner && !fighter.IsCpu &&
            activeInstance.gameObject.scene==fighter.gameObject.scene ? activeInstance.safeAreaRoot : null;
    }

    internal static RectTransform CreateTrailEdges(BoundaryPlayerState fighter, AscentCatalog.Item item)
    {
        var parent=LocalCanvas(fighter);
        if (!parent) return null;
        var edges=CreateRect(parent,"First-person trail");
        Stretch(edges);
        edges.SetAsFirstSibling();
        var fade=edges.gameObject.AddComponent<CanvasGroup>();
        fade.alpha=0;
        fade.blocksRaycasts=fade.interactable=false;
        for (int i=0;i<2;i++)
        {
            var streak=AscentMark.Draw(edges,item);
            streak.SpeedLines();
            SetRect(streak.rectTransform,new Vector2(i,.47f),new Vector2(i==0 ? 62 : -62,0),new Vector2(240,210));
            streak.rectTransform.localScale=new Vector3(i==0 ? .54f : -.54f,1,1);
        }
        return edges;
    }

    internal static AscentMark ShowLocalReaction(BoundaryPlayerState fighter, AscentCatalog.Item item)
    {
        var parent=LocalCanvas(fighter);
        if (!parent) return null;
        var bubble=CreateRect(parent,"My auto emote");
        SetRect(bubble,new Vector2(.29f,.68f),Vector2.zero,new Vector2(240,210));
        var mark=AscentMark.Draw(bubble,item);
        mark.ShowBriefly();
        return mark;
    }

    internal static bool ShowDuelOpening(float start, bool teams)
    {
        var hud = activeInstance;
        if (!hud || !hud.isActiveAndEnabled || !hud.safeAreaRoot) return false;
        if (hud.duelShown) return true;
        var me = BoundaryPlayerState.LocalHuman(hud.gameObject.scene);
        if (!me || !me.isSpawned) return false;

        BoundaryPlayerState[] roster;
        if (teams)
        {
            // Replicated seat signs identify teams, independent of spawn order or distance.
            if (me.Seat == 0) return false;
            BoundaryPlayerState cyan = null, orange = null, cyanPartner = null, orangePartner = null;
            var fighters = BoundaryPlayerState.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                if (!fighter || !fighter.isSpawned || fighter.gameObject.scene != hud.gameObject.scene) continue;
                switch (fighter.Seat)
                {
                    case 1: cyan = fighter; break;
                    case -1: orange = fighter; break;
                    case 2: cyanPartner = fighter; break;
                    case -2: orangePartner = fighter; break;
                }
            }
            if (!cyan || !orange || !cyanPartner || !orangePartner) return false;
            roster = new[] { cyan, orange, cyanPartner, orangePartner };
        }
        else
        {
            if (!BoundaryPlayerState.TryGetOpponent(me, out var rival) || !rival.isSpawned) return false;
            roster = me.Seat < 0 ? new[] { rival, me } : new[] { me, rival };
        }
        hud.duelShown = true;
        hud.StartCoroutine(hud.PlayDuel(start, roster));
        return true;
    }

    private IEnumerator PlayDuel(float start, BoundaryPlayerState[] roster)
    {
        var root = CreateRect(transform, "Orbital duel");
        Stretch(root);
        var group = root.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = group.interactable = false;
        var sky = CreateImage(root, "Deep space", new Color(.012f,.016f,.069f,.98f));
        Stretch(sky.rectTransform);
        var arena = CreateRect(root, "Face off");
        SetRect(arena, Vector2.one * .5f, Vector2.zero, new Vector2(1600,900));
        var bounds = ((RectTransform)safeAreaRoot).rect.size;
        arena.localScale = Vector3.one * Mathf.Min(bounds.x / 1600f, bounds.y / 900f);
        var cards = new DuelSide[roster.Length];
        for (int i = 0; i < roster.Length; i++)
        {
            bool cyan = i % 2 == 0;
            float offset = roster.Length == 2 ? 396f : i < 2 ? 266f : 620f;
            cards[i] = new DuelSide(arena, roster[i], cyan ? -1 : 1, cyan ? Ice : Ember,
                offset, roster.Length == 2 ? 1f : .51f);
        }
        var vs = CreateText(arena,"VS",108,TextAnchor.MiddleCenter,Color.white);
        vs.fontStyle = FontStyle.BoldAndItalic;
        SetRect(vs.rectTransform,Vector2.one*.5f,Vector2.zero,new Vector2(260,170));
        var flare = CreateImage(arena,"Starlight",Color.white);
        SetRect(flare.rectTransform,Vector2.one*.5f,Vector2.zero,new Vector2(500,4));
        flare.rectTransform.SetAsFirstSibling();
        flare.rectTransform.localRotation = Quaternion.Euler(0,0,9);
        const float duration = GameManager.DuelOpeningSeconds;
        bool motion = EZTheme.MotionEnabled && PlayerPrefs.GetInt("ascent.motion",1) != 0;
        bool flashes = SettingsMenu.ScreenFlashesEnabled;
        var match = BoundaryMatchController.Instance;
        bool rift = (match && match.Rings.active) || (GameManager.I && GameManager.I.RiftMatch);
        var cue = EntropyMusic.PlayDuelCue(root.gameObject, rift);
        while (true)
        {
            float t = Time.unscaledTime - start;
            var round = BoundaryMatchController.Instance;
            if (t >= duration || (round && round.Phase != BoundaryPhase.Waiting)) break;
            bool complete = true;
            foreach (var fighter in roster)
                if (!fighter || !fighter.isSpawned) complete = false;
            if (!complete) break;
            float enter = motion ? 1f - Mathf.Pow(1f - Mathf.Clamp01(t / .27f), 3) : 1f;
            float clear = Mathf.SmoothStep(0,1,Mathf.InverseLerp(duration-.65f,duration-.16f,t));
            float exit = Mathf.SmoothStep(0,1,Mathf.InverseLerp(duration-.36f,duration,t));
            float flash = flashes && motion ? Mathf.Max(0,1f - Mathf.Abs(t-.235f)/.125f) : 0;
            group.alpha = Mathf.Min(1f,t*15f) * (1f-exit);
            sky.color = new Color(.012f,.016f,.069f,.98f*(1-clear));
            vs.rectTransform.localScale = Vector3.one * (1f-clear) * (.4f+.6f*enter+.22f*flash);
            flare.color = new Color(.8f,.95f,1f,flash);
            flare.rectTransform.localScale = new Vector3(enter,1f+flash*1.5f,1);
            foreach (var card in cards)
                card.Present(enter,motion ? clear : 0,motion ? exit : 0,flash);
            yield return null;
        }
        if (cue) cue.Stop();
        if (Time.unscaledTime - start >= duration - .15f || (match && match.Phase != BoundaryPhase.Waiting))
            SfxManager.Cue(Fx.Start, .57f);
        if (root) Destroy(root.gameObject);
    }

    private sealed class DuelSide
    {
        private readonly BoundaryPlayerState fighter;
        private readonly PlayerAbilities outfit;
        private readonly RectTransform card;
        private readonly Text label;
        private readonly Image plate, edge;
        private AscentCatalog.Item banner, emote, trail;
        private readonly int side;
        private readonly float offset, scale;
        private string skin;
        private RectTransform portrait;

        public DuelSide(Transform parent, BoundaryPlayerState state, int direction, Color tint, float offset, float scale)
        {
            fighter = state;
            outfit = state.GetComponent<PlayerAbilities>();
            side = direction;
            this.offset = offset;
            this.scale = scale;
            card = CreateRect(parent, "Fighter");
            SetRect(card,Vector2.one*.5f,Vector2.zero,new Vector2(680,760));
            var halo = CreateRect(card,"Orbit").gameObject.AddComponent<DuelOrbit>();
            Stretch(halo.rectTransform);
            halo.color = tint;
            halo.raycastTarget = false;
            plate = CreateImage(card,"Nameplate",new Color(.016f,.024f,.078f,.96f));
            SetRect(plate.rectTransform,Vector2.one*.5f,new Vector2(0,-258),new Vector2(642,120));
            edge = CreateImage(plate.transform,"Edge",tint);
            SetRect(edge.rectTransform,new Vector2(.5f,1f),Vector2.zero,new Vector2(642,6));
            label = CreateText(plate.transform,"",64,TextAnchor.MiddleCenter,Color.white);
            label.supportRichText = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 30;
            label.resizeTextMaxSize = 64;
            Stretch(label.rectTransform,9);
        }

        void Dress(AscentAppearance style)
        {
            if (style.Banner!=null && banner==null)
            {
                banner=style.Banner;
                var accent=AscentStyle.Tint(banner.id);
                plate.color=Color.Lerp(new Color(.016f,.024f,.078f),accent,.27f);
                edge.color=accent;
                var flag=AscentMark.Draw(plate.transform,banner);
                flag.rectTransform.anchoredPosition=new Vector2(side*237,0);
                flag.rectTransform.localScale=Vector3.one*.68f;
                if(side<0) label.rectTransform.offsetMin=new Vector2(166,9);
                else label.rectTransform.offsetMax=new Vector2(-166,-9);
            }
            if (style.Emote!=null && emote==null)
            {
                emote=style.Emote;
                var face=AscentMark.Draw(card,emote);
                face.rectTransform.anchoredPosition=new Vector2(side*213,219);
                face.rectTransform.localScale=Vector3.one*1.08f;
            }
            if (style.Trail!=null && trail==null)
            {
                trail=style.Trail;
                var mark=AscentMark.Draw(card,trail);
                mark.rectTransform.anchoredPosition=new Vector2(0,-373);
                mark.rectTransform.localScale=new Vector3(1.4f,.66f,1);
            }
        }

        public void Present(float enter,float clear,float exit,float flash)
        {
            string name = FirebaseManager.FighterName(fighter);
            if (label.text != name) label.text = name;
            var style=outfit ? outfit.Appearance : null;
            if (style) Dress(style);
            string id = style && style.BodyId!=null ? style.BodyId : outfit ? outfit.EquippedSkinId : "beard";
            if (!portrait || id != skin)
            {
                if (portrait) Destroy(portrait.gameObject);
                skin = id;
                portrait = CreateRect(card,"Skin");
                portrait.SetSiblingIndex(1);
                SetRect(portrait,Vector2.one*.5f,new Vector2(0,64),new Vector2(382,510));
                var preview = portrait.gameObject.AddComponent<SkinPreview3D>();
                preview.Initialize(id);
                preview.PoseForDuel(side);
            }
            card.anchoredPosition = new Vector2(side * (offset + 770*(1-enter) + 172*clear + 515*exit),82*clear);
            card.localScale = Vector3.one * scale * (1f-.41f*clear+.035f*flash);
            portrait.localScale = Vector3.one * (.8f+.2f*enter+.065f*flash);
        }
    }
}

// One static mesh per portrait, including the luminous horizon and orbital debris.
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class DuelOrbit : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Vector2 center = new Vector2(0,64);
        Color dark = new Color(.014f,.022f,.095f,.97f);
        Band(mesh,center,0,232,dark,Color.Lerp(dark,color,.23f));
        Band(mesh,center,232,235,Color.white,color);
        Color glow = new Color(color.r,color.g,color.b,.24f);
        Band(mesh,center,235,251,color,glow);
        Band(mesh,center,251,310,glow,new Color(color.r,color.g,color.b,0));
        Band(mesh,center,268,270,glow,glow);
        for (int i=0; i<62; i++)
        {
            float angle = i*2.39996f;
            Vector2 p = center + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)) * (90+(i*71)%230);
            float r = i%8 == 0 ? 5 : 2;
            int n = mesh.currentVertCount;
            mesh.AddVert(p+Vector2.up*r,Color.white,Vector2.zero);
            mesh.AddVert(p+Vector2.right*r*.6f,color,Vector2.zero);
            mesh.AddVert(p-Vector2.up*r,Color.white,Vector2.zero);
            mesh.AddVert(p-Vector2.right*r*.6f,color,Vector2.zero);
            mesh.AddTriangle(n,n+1,n+2);
            mesh.AddTriangle(n,n+2,n+3);
        }
    }

    private static void Band(VertexHelper mesh,Vector2 center,float inner,float outer,Color a,Color b)
    {
        for (int i=0; i<=96; i++)
        {
            float angle = i*Mathf.PI/48;
            Vector2 dir = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            int n = mesh.currentVertCount;
            mesh.AddVert(center+dir*inner,a,Vector2.zero);
            mesh.AddVert(center+dir*outer,b,Vector2.zero);
            if (i == 0) continue;
            mesh.AddTriangle(n-2,n,n+1);
            mesh.AddTriangle(n-2,n+1,n-1);
        }
    }
}
