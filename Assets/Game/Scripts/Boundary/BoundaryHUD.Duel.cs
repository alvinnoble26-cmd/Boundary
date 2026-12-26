using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class BoundaryHUD
{
    private bool duelShown;

    internal static void ShowDuelOpening()
    {
        var hud = activeInstance;
        if (!hud || hud.duelShown || !hud.isActiveAndEnabled) return;
        var round = BoundaryMatchController.Instance;
        // Objective snapshots can already be active on the first rendered frame.
        if (round && round.Phase != BoundaryPhase.Waiting && round.PhaseElapsed > 2f) return;
        hud.duelShown = true;
        hud.StartCoroutine(hud.PlayDuel());
    }

    private IEnumerator PlayDuel()
    {
        // Ownership and the buffered outfit RPC may arrive after object creation.
        float deadline = Time.unscaledTime + .4f;
        BoundaryPlayerState me, rival;
        while (true)
        {
            me = BoundaryPlayerState.LocalHuman(gameObject.scene);
            if (me && BoundaryPlayerState.TryGetOpponent(me, out rival) && rival.isSpawned) break;
            if (Time.unscaledTime >= deadline) yield break;
            yield return null;
        }
        if (!safeAreaRoot) yield break;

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
        bool orange = me.Seat < 0;
        var left = new DuelSide(arena, orange ? rival : me, -1, Ice);
        var right = new DuelSide(arena, orange ? me : rival, 1, Ember);
        var vs = CreateText(arena,"VS",108,TextAnchor.MiddleCenter,Color.white);
        vs.fontStyle = FontStyle.BoldAndItalic;
        SetRect(vs.rectTransform,Vector2.one*.5f,Vector2.zero,new Vector2(260,170));
        var flare = CreateImage(arena,"Starlight",Color.white);
        SetRect(flare.rectTransform,Vector2.one*.5f,Vector2.zero,new Vector2(500,4));
        flare.rectTransform.SetAsFirstSibling();
        flare.rectTransform.localRotation = Quaternion.Euler(0,0,9);
        float start = Time.unscaledTime;
        while (me && rival && me.isSpawned && rival.isSpawned)
        {
            float t = Time.unscaledTime - start;
            if (t >= 1.68f) break;
            float enter = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / .27f), 3);
            float clear = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.31f,.60f,t));
            float exit = Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.34f,1.68f,t));
            float flash = Mathf.Max(0,1f - Mathf.Abs(t-.235f)/.125f);
            group.alpha = Mathf.Min(1f,t*15f) * (1f-exit);
            sky.color = new Color(.012f,.016f,.069f,.98f*(1-clear));
            vs.rectTransform.localScale = Vector3.one * (1f-clear) * (.4f+.6f*enter+.22f*flash);
            flare.color = new Color(.8f,.95f,1f,flash);
            flare.rectTransform.localScale = new Vector3(enter,1f+flash*1.5f,1);
            left.Present(enter,clear,exit,flash);
            right.Present(enter,clear,exit,flash);
            yield return null;
        }
        if (root) Destroy(root.gameObject);
    }

    private sealed class DuelSide
    {
        private readonly BoundaryPlayerState fighter;
        private readonly PlayerAbilities outfit;
        private readonly RectTransform card;
        private readonly Text label;
        private readonly int side;
        private string skin;
        private RectTransform portrait;

        public DuelSide(Transform parent, BoundaryPlayerState state, int direction, Color tint)
        {
            fighter = state;
            outfit = state.GetComponent<PlayerAbilities>();
            side = direction;
            card = CreateRect(parent, "Fighter");
            SetRect(card,Vector2.one*.5f,Vector2.zero,new Vector2(680,760));
            var halo = CreateRect(card,"Orbit").gameObject.AddComponent<DuelOrbit>();
            Stretch(halo.rectTransform);
            halo.color = tint;
            halo.raycastTarget = false;
            var plate = CreateImage(card,"Nameplate",new Color(.016f,.024f,.078f,.96f));
            SetRect(plate.rectTransform,Vector2.one*.5f,new Vector2(0,-254),new Vector2(580,98));
            var edge = CreateImage(plate.transform,"Edge",tint);
            SetRect(edge.rectTransform,new Vector2(.5f,1f),Vector2.zero,new Vector2(580,5));
            label = CreateText(plate.transform,"",64,TextAnchor.MiddleCenter,Color.white);
            label.supportRichText = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 30;
            label.resizeTextMaxSize = 64;
            Stretch(label.rectTransform,9);
        }

        public void Present(float enter,float clear,float exit,float flash)
        {
            string name = FirebaseManager.FighterName(fighter);
            if (label.text != name) label.text = name;
            string id = outfit ? outfit.EquippedSkinId : "beard";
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
            card.anchoredPosition = new Vector2(side * (396 + 770*(1-enter) + 172*clear + 515*exit),82*clear);
            card.localScale = Vector3.one * (1f-.41f*clear+.035f*flash);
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
