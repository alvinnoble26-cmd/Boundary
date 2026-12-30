using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public sealed class SkinShopUI : MonoBehaviour
{
    private static readonly Color NavyPanel = new Color(0.018f, 0.045f, 0.12f, 0.98f);
    private static readonly Color NavyCard = new Color(0.035f, 0.085f, 0.18f, 1f);
    private static readonly Color NavyPreview = new Color(0.008f, 0.022f, 0.065f, 1f);
    private static readonly Color AccentBlue = new Color(0.10f, 0.40f, 0.82f, 1f);

    public static Color PanelColor => NavyPanel;

    private readonly List<GameObject> cards = new List<GameObject>();
    private readonly TMP_Text[] states = new TMP_Text[SkinAssetCatalog.Skins.Length];
    private readonly Button[] buttons = new Button[SkinAssetCatalog.Skins.Length];
    private GameObject panel;
    private TMP_Text pageLabel;
    private int currentPage;
    private Coroutine pageAnimation;
    private Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded += (_, __) => EnsureInstalled();
        EnsureInstalled();
    }

    public static void EnsureInstalled()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.name != "Menu")
            return;

        // FindObjectsByType excludes inactive objects. StartMenu begins inactive,
        // so use Resources to prevent a second shop from being installed later.
        foreach (SkinShopUI existing in Resources.FindObjectsOfTypeAll<SkinShopUI>())
        {
            if (existing != null && existing.gameObject.scene == activeScene)
                return;
        }

        GameObject skins = null;
        foreach (Button candidate in Resources.FindObjectsOfTypeAll<Button>())
        {
            if (candidate.name == "SkinButton" && candidate.gameObject.scene == activeScene)
            {
                skins = candidate.gameObject;
                break;
            }
        }

        if (skins == null)
        {
            Debug.LogWarning("[SkinShop] Menu SkinButton was not found.");
            return;
        }

        // Keep the serialized button reference, but only build the shared Ascent UI.
        if (Application.isPlaying && skins.transform.parent is RectTransform main && main.name == "MainMenu")
        {
            AscentPanel.Install(main);
            return;
        }

        SkinShopUI shop = skins.AddComponent<SkinShopUI>();
        Button openButton = skins.GetComponent<Button>();
        if (openButton != null)
        {
            openButton.onClick.RemoveAllListeners();
            openButton.onClick.AddListener(SfxManager.PlayAscentClick);
            openButton.onClick.AddListener(shop.Open);
        }
    }

    private void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildPanel();
    }

    private void OnEnable()
    {
        if (FirebaseManager.I != null) FirebaseManager.I.SkinDataChanged += Refresh;
        if (SkinPurchaseManager.I != null) SkinPurchaseManager.I.Changed += Refresh;
    }

    private void OnDisable()
    {
        if (FirebaseManager.I != null) FirebaseManager.I.SkinDataChanged -= Refresh;
        if (SkinPurchaseManager.I != null) SkinPurchaseManager.I.Changed -= Refresh;
    }

    public async void Open()
    {
        // MainMenu installs the gallery at runtime. Older layouts retain the carousel.
        var gallery = transform.parent ? transform.parent.GetComponentInChildren<AscentPanel>() : null;
        if (gallery)
        {
            gallery.OpenShop();
            return;
        }
        panel.SetActive(true);
        SelectEquippedPage();
        Refresh();
        if (FirebaseManager.I != null)
        {
            try { await FirebaseManager.I.RefreshSkinDataAsync(); }
            catch (Exception e) { Debug.LogError("[SkinShop] Could not load skins: " + e.Message); }
        }
        SelectEquippedPage();
        Refresh();
    }

    private void BuildPanel()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return;

        panel = Ui("SkinsPanel", canvas.transform, NavyPanel);
        panel.AddComponent<SafeAreaFitter>();
        panel.transform.SetAsLastSibling();
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        // Hide before constructing previews. If any individual preview fails,
        // the shop must never cover the main menu automatically.
        panel.SetActive(false);
        SkinCarouselSwipe swipe = panel.AddComponent<SkinCarouselSwipe>();
        swipe.Initialize(PreviousPage, NextPage);

        Label("SKINS", panel.transform, 54, new Vector2(0, 440), new Vector2(600, 70));
        pageLabel = Label("", panel.transform, 22, new Vector2(0, 390), new Vector2(500, 35));
        pageLabel.color = new Color(.68f, .84f, 1f, 1f);
        Button close = MakeButton("Close", panel.transform, "X", new Vector2(430, 430), new Vector2(70, 62));
        close.onClick.AddListener(() => panel.SetActive(false));

        for (int i = 0; i < SkinAssetCatalog.Skins.Length; i++)
        {
            var skin = SkinAssetCatalog.Skins[i];
            buttons[i] = MakeSkinCard(skin.name.Replace(" ", "") + "Card",
                skin.name.ToUpperInvariant(), skin.id, out states[i]);
            buttons[i].onClick.AddListener(() => SelectSkin(skin.id, skin.product));
        }

        Button previous = MakeButton("PreviousSkin", panel.transform, "‹", new Vector2(-720, 25), new Vector2(90, 110));
        previous.GetComponentInChildren<TMP_Text>().fontSize = 58;
        previous.onClick.AddListener(PreviousPage);
        Button next = MakeButton("NextSkin", panel.transform, "›", new Vector2(720, 25), new Vector2(90, 110));
        next.GetComponentInChildren<TMP_Text>().fontSize = 58;
        next.onClick.AddListener(NextPage);
        previous.gameObject.SetActive(false);
        next.gameObject.SetActive(false);
        pageLabel.gameObject.SetActive(false);

        ShowPage(0, false);
    }

    private Button MakeSkinCard(string objectName, string title, string skinId, out TMP_Text state)
    {
        GameObject card = Ui(objectName, panel.transform, NavyCard);
        card.AddComponent<CanvasGroup>();
        RectTransform cardRect = card.GetComponent<RectTransform>();
        cardRect.sizeDelta = new Vector2(430, 650);
        cardRect.anchoredPosition = new Vector2(0, 20);
        Label(title, card.transform, 38, new Vector2(0, 275), new Vector2(400, 58));

        GameObject preview = Ui("Preview", card.transform, NavyPreview);
        RectTransform previewRect = preview.GetComponent<RectTransform>();
        previewRect.sizeDelta = new Vector2(320, 395);
        previewRect.anchoredPosition = new Vector2(0, 30);
        GameObject livePreview = new GameObject("Live3DPreview", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(RawImage), typeof(SkinPreview3D));
        livePreview.transform.SetParent(preview.transform, false);
        RectTransform liveRect = livePreview.GetComponent<RectTransform>();
        liveRect.anchorMin = Vector2.zero;
        liveRect.anchorMax = Vector2.one;
        liveRect.offsetMin = new Vector2(8, 8);
        liveRect.offsetMax = new Vector2(-8, -8);
        livePreview.GetComponent<SkinPreview3D>().Initialize(skinId);
        TMP_Text hint = Label("DRAG HERE TO ROTATE", preview.transform, 15,
            new Vector2(0, -175), new Vector2(300, 25));
        hint.raycastTarget = false;

        Button button = MakeButton("StateButton", card.transform, "", new Vector2(0, -270), new Vector2(300, 70));
        state = button.GetComponentInChildren<TMP_Text>();
        cards.Add(card);
        return button;
    }

    private void PreviousPage() => ShowPage(currentPage - 1, true);
    private void NextPage() => ShowPage(currentPage + 1, true);

    private void ShowPage(int page, bool animate)
    {
        if (cards.Count == 0) return;
        currentPage = (page % cards.Count + cards.Count) % cards.Count;
        if (panel.TryGetComponent(out EZSkinCarousel carousel))
        {
            carousel.Focus(currentPage);
            return;
        }
        pageLabel.text = $"{currentPage + 1} OF {cards.Count}   •   SWIPE LEFT OR RIGHT";
        if (pageAnimation != null)
        {
            StopCoroutine(pageAnimation);
            pageAnimation = null;
        }
        if (animate)
            pageAnimation = StartCoroutine(AnimateCardsToPage());
        else
            ApplyCardLayoutImmediately();
    }

    private IEnumerator AnimateCardsToPage()
    {
        int count = cards.Count;
        Vector2[] startPositions = new Vector2[count];
        Vector3[] startScales = new Vector3[count];
        float[] startAlphas = new float[count];
        Vector2[] targetPositions = new Vector2[count];
        Vector3[] targetScales = new Vector3[count];
        float[] targetAlphas = new float[count];

        for (int i = 0; i < count; i++)
        {
            RectTransform rect = (RectTransform)cards[i].transform;
            CanvasGroup group = cards[i].GetComponent<CanvasGroup>();
            startPositions[i] = rect.anchoredPosition;
            startScales[i] = rect.localScale;
            startAlphas[i] = group.alpha;
            GetCardLayout(i, out targetPositions[i], out targetScales[i], out targetAlphas[i]);
            cards[i].SetActive(true);
            group.blocksRaycasts = true;
            group.interactable = true;
        }

        cards[currentPage].transform.SetAsLastSibling();
        float elapsed = 0f;
        const float duration = .28f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float amount = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            for (int i = 0; i < count; i++)
            {
                RectTransform rect = (RectTransform)cards[i].transform;
                CanvasGroup group = cards[i].GetComponent<CanvasGroup>();
                rect.anchoredPosition = Vector2.Lerp(startPositions[i], targetPositions[i], amount);
                rect.localScale = Vector3.Lerp(startScales[i], targetScales[i], amount);
                group.alpha = Mathf.Lerp(startAlphas[i], targetAlphas[i], amount);
            }
            yield return null;
        }
        ApplyCardLayoutImmediately();
        pageAnimation = null;
    }

    private void ApplyCardLayoutImmediately()
    {
        for (int i = 0; i < cards.Count; i++)
        {
            GetCardLayout(i, out Vector2 position, out Vector3 scale, out float alpha);
            GameObject card = cards[i];
            card.SetActive(true);
            RectTransform rect = (RectTransform)card.transform;
            rect.anchoredPosition = position;
            rect.localScale = scale;
            CanvasGroup group = card.GetComponent<CanvasGroup>();
            group.alpha = alpha;
            group.blocksRaycasts = true;
            group.interactable = true;
        }
        cards[currentPage].transform.SetAsLastSibling();
    }

    private void GetCardLayout(int cardIndex, out Vector2 position, out Vector3 scale, out float alpha)
    {
        position = new Vector2((cardIndex - currentPage) * 470f, 10f);
        scale = Vector3.one * 0.92f;
        alpha = 1f;
    }

    private void SelectEquippedPage()
    {
        string selected = FirebaseManager.I?.SelectedSkin ?? "beard";
        int page = Array.FindIndex(SkinAssetCatalog.Skins, skin => skin.id == selected);
        ShowPage(page < 0 ? 0 : page, false);
    }

    internal static int CharacterIndex(string id)
    {
        for (int i=0; i<SkinAssetCatalog.Skins.Length; i++)
            if (SkinAssetCatalog.Skins[i].id == id) return i;
        return -1;
    }

    internal static bool AscentOverridesSkin
    {
        get
        {
            var active = AscentClient.State?.Feature;
            if (string.IsNullOrEmpty(active)) return false;
            var reward = AscentCatalog.Load().Find(active);
            return reward != null && (reward.Skin || reward.name.EndsWith("tint", StringComparison.OrdinalIgnoreCase));
        }
    }

    internal static async System.Threading.Tasks.Task<bool> EquipOriginal(string id)
    {
        var firebase = FirebaseManager.I;
        if (!firebase || CharacterIndex(id)<0) return false;
        var uid = firebase.CurrentUser?.UserId;
        try
        {
            if (!firebase.IsOwnedSkin(id) && AscentClient.State?.Owns(id)==true)
                await firebase.RefreshSkinDataAsync();
            if (!firebase || uid!=firebase.CurrentUser?.UserId || !firebase.IsOwnedSkin(id)) return false;
            // An emote, pose or trail can stay equipped over the original character.
            if (AscentOverridesSkin && !await AscentClient.Send("unequip",AscentClient.State.Feature)) return false;
            return firebase && firebase.CurrentUser?.UserId == uid && await firebase.EquipSkinAsync(id);
        }
        catch (Exception e)
        {
            Debug.LogError("[SkinShop] Could not equip skin: " + e.Message);
            return false;
        }
    }

    private async void Equip(string id)
    {
        await EquipOriginal(id);
        if (this) Refresh();
    }

    private void SelectSkin(string id, string product)
    {
        var firebase = FirebaseManager.I;
        if (product == null || (firebase && firebase.IsOwnedSkin(id)) || AscentClient.State?.Owns(id)==true)
        {
            Equip(id);
            return;
        }
        // A legacy carousel may have no Ascent entry. Route its purchase action
        // through the same live quote and ownership checks as the main gallery.
        if (!(transform.parent is RectTransform root) || CharacterIndex(id)<0) return;
        var gallery=root.GetComponentInChildren<AscentPanel>();
        if (!gallery)
        {
            AscentPanel.Install(root);
            gallery=root.GetComponentInChildren<AscentPanel>();
        }
        if (!gallery) return;
        panel.SetActive(false);
        gallery.OpenCharacter(id);
    }

    private void Refresh()
    {
        if (!states[0]) return;
        var firebase = FirebaseManager.I;
        var purchases = SkinPurchaseManager.I;
        string selected = firebase?.SelectedSkin ?? "beard";
        for (int i = 0; i < states.Length; i++)
        {
            var skin = SkinAssetCatalog.Skins[i];
            var offer = AscentCatalog.Load().Character(skin.id);
            bool owned = skin.product == null || (firebase && firebase.IsOwnedSkin(skin.id)) || AscentClient.State?.Owns(skin.id)==true;
            bool equipped = owned && selected == skin.id && !AscentOverridesSkin;
            string status = purchases?.StatusForProduct(skin.product);
            EZTextRoll.Set(states[i], equipped ? "EQUIPPED" : owned ? "OWNED" :
                !string.IsNullOrEmpty(status) ? status :
                offer?.amount > 0 ? $"{offer.amount:N0} SHARDS" +
                    (offer.at>0 ? $"\nFREE AT {offer.at:N0} T" : "") : "VIEW IN SHOP");
            states[i].enableAutoSizing=true;
            states[i].fontSizeMin=15;
            states[i].fontSizeMax=24;
            buttons[i].interactable = !equipped && (owned || !purchases || !purchases.PurchaseBusy);
        }
    }

    private GameObject Ui(string name, Transform parent, Color color)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        gameObject.transform.SetParent(parent, false);
        Image image = gameObject.GetComponent<Image>();
        UITheme theme = UITheme.Current;
        image.color = color;
        if (theme != null)
        {
            image.sprite = theme.roundedFill;
            image.type = Image.Type.Sliced;
            if (name == "SkinsPanel") image.color = new Color(theme.background.r, theme.background.g, theme.background.b, 0.78f);
            else if (name.EndsWith("Card")) image.color = theme.panel;
        }
        return gameObject;
    }

    private TMP_Text Label(string value, Transform parent, int size, Vector2 position, Vector2 dimensions)
    {
        GameObject gameObject = new GameObject(value, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        gameObject.transform.SetParent(parent, false);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.sizeDelta = dimensions;
        rect.anchoredPosition = position;
        TMP_Text text = gameObject.GetComponent<TMP_Text>();
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        UITheme theme = UITheme.Current;
        if (theme != null && theme.font != null) text.font = theme.font;
        if (theme != null && theme.fontMaterial != null) text.fontSharedMaterial = theme.fontMaterial;
        text.color = theme != null ? theme.text : Color.white;
        text.text = value;
        return text;
    }

    private Button MakeButton(string name, Transform parent, string text, Vector2 position, Vector2 size)
    {
        UITheme theme = UITheme.Current;
        GameObject gameObject = Ui(name, parent, theme != null ? theme.raisedPanel : AccentBlue);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Button button = gameObject.AddComponent<Button>();
        button.targetGraphic = gameObject.GetComponent<Image>();
        Label(text, gameObject.transform, theme != null ? Mathf.RoundToInt(theme.buttonSize) : 23, Vector2.zero, size);
        gameObject.AddComponent<UIAnimator>().ConfigureButton(false);
        return button;
    }
}

public sealed class SkinCarouselSwipe : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    private const float SwipeThreshold = 70f;
    private Action previous;
    private Action next;
    private Vector2 dragTotal;
    internal Action<Vector2> ScrollCards;
    internal Action BeginSlide, EndSlide;
    internal Action<float> Slide;
    private int pointer;
    private bool tracking;

    public void OnScroll(PointerEventData eventData)
    {
        if (!tracking) ScrollCards?.Invoke(eventData.scrollDelta);
    }

    public void Initialize(Action previousPage, Action nextPage)
    {
        previous = previousPage;
        next = nextPage;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (tracking) return;
        pointer = eventData.pointerId;
        tracking = true;
        dragTotal = Vector2.zero;
        BeginSlide?.Invoke();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!tracking || pointer != eventData.pointerId) return;
        dragTotal += eventData.delta;
        if (Slide == null || Mathf.Abs(dragTotal.x) < Mathf.Abs(dragTotal.y)) return;
        // Measure in rack space so a swipe travels the same distance on phone and desktop.
        var rect = (RectTransform)transform;
        var camera = eventData.pressEventCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, camera, out var to) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position - eventData.delta, camera, out var from))
            Slide(to.x - from.x);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!tracking || pointer != eventData.pointerId) return;
        tracking = false;
        if (EndSlide != null) { EndSlide(); return; }
        if (Mathf.Abs(dragTotal.x) < SwipeThreshold || Mathf.Abs(dragTotal.x) < Mathf.Abs(dragTotal.y))
            return;
        if (dragTotal.x < 0f) next?.Invoke();
        else previous?.Invoke();
    }

    private void OnDisable() => tracking = false;

    public void SwipeFromPreview(float horizontalDelta)
    {
        if (horizontalDelta < 0f) next?.Invoke();
        else previous?.Invoke();
    }
}
