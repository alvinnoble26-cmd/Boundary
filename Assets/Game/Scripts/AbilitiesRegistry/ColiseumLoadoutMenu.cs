#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class ColiseumLoadoutMenu : MonoBehaviour
{
    private readonly Image[] cards = new Image[ColiseumCosmicAbility.Tactical.Length];
    private TextMeshProUGUI selection;
    private readonly TextMeshProUGUI[] baseTitles = new TextMeshProUGUI[3];
    private static readonly string[] actions = { $"Dash · {DashAbility.ColiseumCooldownSeconds:0.##}s", $"Grapple · {GrappleAbility.CooldownSeconds:0.##}s", "Slice · 1s" };


    internal static void Install(Transform parent)
    {
        if (parent.GetComponentInChildren<ColiseumLoadoutMenu>(true) != null) return;
        foreach (var old in parent.GetComponentsInChildren<AbilitiesSelectUI>(true)) old.gameObject.SetActive(false);
        parent.Find("AbilitiesHeading/Subtitle")?.gameObject.SetActive(false);
        parent.Find("TIP")?.gameObject.SetActive(false);
        var panel = Rect(parent,"EZ Cosmic loadout",new Vector2(0.045f,0.07f),new Vector2(0.955f,0.84f));
        panel.gameObject.AddComponent<Image>().color = new Color(0.023f,0.034f,0.055f,0.99f);
        panel.gameObject.AddComponent<ColiseumLoadoutMenu>().Build();
    }

    private void Build()
    {
        var baseKit = Rect(transform, "Base kit controls", new Vector2(0, .755f), Vector2.one);
        var baseRow=Label(baseKit,"Universal base kit",new Vector2(0.025f,0.59f),new Vector2(0.98f,0.96f),26);
        baseRow.text="<b>UNIVERSAL BASE KIT</b>";
        for (int i=0;i<3;i++)
        {
            var id=i==0 ? AbilityId.Dash : i==1 ? AbilityId.Grapple : AbilityId.Slice;
            float x=0.025f+i*0.32f;
            var card=Rect(baseKit,id+" base move",new Vector2(x,0),new Vector2(x+0.31f,0.59f));
            var icon=Rect(card,"Icon",new Vector2(0,0.18f),new Vector2(0.15f,0.86f)).gameObject.AddComponent<CosmicSigil>();
            icon.ability=id; icon.color=ColiseumResonancePillar.Cyan; icon.raycastTarget=false;
            var title=Label(card,"Action",new Vector2(0.16f,0.47f),Vector2.one,32);
            EZRestyle.SetupAbilityName(title);
            var hint=Label(card,"Action description",new Vector2(0.16f,0),new Vector2(1,0.48f),18);
            baseTitles[i] = title;
            hint.text=id==AbilityId.Dash ? "Burst on the ground or in the air." : id==AbilityId.Grapple ? "Aim, then press to hook. Jump to let go." : "Slash, or hold for a crescent.";

        }
        selection = Label(transform,"Tactical selection",new Vector2(0.025f,0.675f),new Vector2(0.98f,0.75f),24);
        var viewport = Rect(transform,"Tactical abilities",new Vector2(0.02f,0.02f),new Vector2(0.98f,0.67f));
        viewport.gameObject.AddComponent<Image>().color = new Color(0.04f,0.055f,0.075f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 45;
        scroll.viewport = viewport;
        var content = Rect(viewport,"Cards",Vector2.up,Vector2.one);
        content.pivot = new Vector2(0.5f,1);
        content.sizeDelta = new Vector2(0,((cards.Length + 1) / 2) * 128f);
        scroll.content = content;
        for (int i=0;i<cards.Length;i++)
        {
            var entry=ColiseumCosmicAbility.Tactical[i];
            float x=(i%2)*0.5f;
            var card=Rect(content,entry.Name,new Vector2(x,1),new Vector2(x+0.5f,1));
            card.offsetMin = new Vector2(4,-128*(i/2+1)+4);
            card.offsetMax = new Vector2(-4,-128*(i/2)-4);
            cards[i]=card.gameObject.AddComponent<Image>();
            var select=card.gameObject.AddComponent<Button>();
            select.targetGraphic=cards[i];
            var sigil=Rect(card,"Icon",new Vector2(0.025f,0.54f),new Vector2(0.13f,0.93f)).gameObject.AddComponent<CosmicSigil>();
            select.onClick.AddListener(() =>
            {
                var loadout = LoadoutManager.I;
                if (loadout)
                {
                    bool before = loadout.IsSelected(entry.Id);
                    Vector3 source=before ? SlotPoint(entry.Id) : sigil.transform.position;
                    loadout.Toggle(entry.Id);
                    bool equipped = loadout.IsSelected(entry.Id);
                    int slot = System.Array.IndexOf(loadout.GetSelectedAbilities(), entry.Id);
                    if (before != equipped && EZTheme.MotionEnabled && isActiveAndEnabled)
                        StartCoroutine(Fly(sigil,source,equipped ? SlotPoint(entry.Id) : sigil.transform.position));
                    SfxManager.Cue(equipped == before ? Fx.Reject : equipped ? Fx.Equip : Fx.Remove,
                        .44f, 1f + .07f * (slot + 1));
                }
                StarTutorialWalkthrough.InspectAbility(entry.Name, entry.Tactics);
            });
            sigil.ability=entry.Id;
            sigil.color=ColiseumResonancePillar.Cyan;
            sigil.raycastTarget=false;
            var title=Label(card,"Ability",new Vector2(0.14f,0.46f),new Vector2(0.83f,0.98f),38);
            EZRestyle.SetupAbilityName(title);
            title.text = entry.Name;
            title.fontSizeMin = 28;
            title.enableWordWrapping = false;
            var cooldown=Label(card,"Cooldown",new Vector2(0.84f,0.46f),new Vector2(0.97f,0.98f),23);
            cooldown.alignment=TextAlignmentOptions.MidlineRight;
            cooldown.text=entry.Id == AbilityId.Void ? "Gauge" : entry.CooldownDuration.ToString("0.#")+"s";
            var hint=Label(card,"Tactics",new Vector2(0.04f,0.03f),new Vector2(0.96f,0.46f),23);
            hint.text=entry.Tactics;
        }
        Refresh();
        RevealCards();
    }

    private Vector3 SlotPoint(AbilityId ability)
    {
        selection.ForceMeshUpdate();
        int at = selection.text.IndexOf(AbilityRegistry.DisplayName(ability), System.StringComparison.Ordinal);
        if (at < 0 || at >= selection.textInfo.characterCount) return selection.transform.position;
        var glyph = selection.textInfo.characterInfo[at];
        return selection.transform.TransformPoint((glyph.bottomLeft + glyph.topRight) * .5f);
    }

    private System.Collections.IEnumerator Fly(CosmicSigil icon, Vector3 from, Vector3 to)
    {
        var rect = Rect(transform,"EZ Flying ability",Vector2.one*.5f,Vector2.one*.5f);
        rect.sizeDelta = Vector2.one * 55;
        var glyph = rect.gameObject.AddComponent<CosmicSigil>();
        glyph.raycastTarget = false;
        glyph.ability = icon.ability;
        glyph.color = icon.color;
        Vector3 start = transform.InverseTransformPoint(from), end = transform.InverseTransformPoint(to);
        for (float t=0; t<1 && EZTheme.MotionEnabled; t+=Time.unscaledDeltaTime/.38f)
        {
            float u = Mathf.SmoothStep(0,1,t);
            rect.localPosition = Vector3.Lerp(start,end,u) + Vector3.up * (280*u*(1-u));
            rect.localScale = Vector3.one * (1-u*u);
            yield return null;
        }
        Destroy(rect.gameObject);
    }

    private void RevealCards()
    {
        for (int i=0;i<cards.Length;i++)
            if (cards[i]) EZCascade.Reveal(cards[i].rectTransform,i);
    }

    private void OnEnable()
    {
        if (LoadoutManager.I != null) LoadoutManager.I.OnLoadoutChanged += Refresh;
        Refresh();
        RevealCards();
    }
    private void OnDisable()
    {
        if (LoadoutManager.I != null) LoadoutManager.I.OnLoadoutChanged -= Refresh;
        StopAllCoroutines();
        foreach (Transform child in transform)
            if (child.name == "EZ Flying ability") Destroy(child.gameObject);
    }
    private void Refresh()
    {
        if (selection == null || LoadoutManager.I == null) return;
        for (int i = 0; i < baseTitles.Length; i++)
            baseTitles[i].text = actions[i];
        var selected = LoadoutManager.I.GetSelectedAbilities();
        selection.text = selected.Length == 0 ? "TACTICAL SLOTS   •   Pick up to 3 in order" : "TACTICAL SLOTS";
        for (int i = 0; i < selected.Length; i++)
            selection.text += $"    {i + 1}. {AbilityRegistry.DisplayName(selected[i])}";
        for(int i=0;i<cards.Length;i++)
            cards[i].color = LoadoutManager.I.IsSelected(ColiseumCosmicAbility.Tactical[i].Id) ?
                new Color(0.03f,0.32f,0.42f) : new Color(0.075f,0.095f,0.13f);
    }

    private static RectTransform Rect(Transform parent,string name,Vector2 min,Vector2 max)
    {
        var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
        rect.SetParent(parent,false);
        rect.anchorMin=min; rect.anchorMax=max;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        return rect;
    }
    private static TextMeshProUGUI Label(Transform parent,string title,Vector2 min,Vector2 max,int size)
    {
        var label=Rect(parent,title,min,max).gameObject.AddComponent<TextMeshProUGUI>();
        UIStyle.ApplyText(label,size,Color.white);
        label.enableWordWrapping=true;
        label.enableAutoSizing=true;
        label.fontSizeMin=12; label.fontSizeMax=size;
        label.raycastTarget=false;
        label.alignment=TextAlignmentOptions.MidlineLeft;
        return label;
    }
}
#endif
