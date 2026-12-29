using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>Provides account, support, privacy, and restore actions from Options.</summary>
public sealed class OtherInformationUI : MonoBehaviour
{
    private const string PrivacyUrl = "https://entropy-7c113.web.app/privacy";
    private const string SupportUrl = "https://entropy-7c113.web.app/support";

    private static readonly Color PanelColor = new Color(0.018f, 0.045f, 0.12f, 0.98f);
    private static readonly Color AccentBlue = new Color(0.10f, 0.40f, 0.82f, 1f);
    private static readonly Color OptionsTextColor = new Color(0.90f, 0.20f, 0.02f, 1f);

    private GameObject optionsMenu;
    private GameObject informationPanel;
    private Button optionsButton;
    private Button restoreButton;
    private TMP_Text restoreStatus;
    private SkinPurchaseManager store;
    private Button deleteAccountButton;
    private TMP_Text deleteAccountText;
    private float deleteConfirmationExpiresAt;
    private Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded += (_, __) => EnsureInstalled();
        EnsureInstalled();
    }

    private static void EnsureInstalled()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != "Menu") return;

        foreach (OtherInformationUI existing in Resources.FindObjectsOfTypeAll<OtherInformationUI>())
            if (existing != null && existing.gameObject.scene == scene) return;

        Canvas canvas = null;
        GameObject options = null;
        foreach (Canvas candidate in Resources.FindObjectsOfTypeAll<Canvas>())
            if (candidate != null && candidate.gameObject.scene == scene && candidate.name == "Canvas")
                canvas = candidate;
        foreach (Transform candidate in Resources.FindObjectsOfTypeAll<Transform>())
            if (candidate != null && candidate.gameObject.scene == scene && candidate.name == "OptionsMenu")
                options = candidate.gameObject;

        if (canvas == null || options == null) return;
        OtherInformationUI ui = canvas.gameObject.AddComponent<OtherInformationUI>();
        ui.Build(options);
    }

    private void Build(GameObject options)
    {
        optionsMenu = options;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        optionsButton = CreateOptionsTextButton();
        optionsButton.onClick.AddListener(Open);

        informationPanel = Ui("OtherInformationPanel", transform, PanelColor);
        informationPanel.AddComponent<SafeAreaFitter>();
        RectTransform panelRect = informationPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        informationPanel.transform.SetAsLastSibling();
        informationPanel.SetActive(false);

        UITheme theme = UITheme.Current;
        Label("OTHER INFORMATION", informationPanel.transform, theme != null ? Mathf.RoundToInt(theme.headerSize) : 48, new Vector2(0, 410), new Vector2(900, 90));
        Label("ACCOUNT, PURCHASE, AND SUPPORT SETTINGS", informationPanel.transform, 19,
            new Vector2(0, 355), new Vector2(720, 35)).color = new Color(.68f, .84f, 1f, 1f);

        Label("Only skins bought directly on the App Store can be restored.\nSign in to your game account for Shards and in-game unlocks.",
            informationPanel.transform, 21, new Vector2(0, 301), new Vector2(1000, 62)).raycastTarget = false;
        restoreStatus = Label("", informationPanel.transform, 21, new Vector2(0, 246), new Vector2(900, 40));
        restoreStatus.color = new Color(.54f, .88f, 1f);
        restoreStatus.raycastTarget = false;
        restoreButton = MakeButton("RestorePurchases", informationPanel.transform, "RESTORE PURCHASES",
            new Vector2(0, 175), new Vector2(560, 88));
        restoreButton.onClick.AddListener(() => store?.RestorePurchases());
        MakeButton("PrivacyPolicy", informationPanel.transform, "PRIVACY POLICY",
            new Vector2(0, 63), new Vector2(560, 88)).onClick.AddListener(() => Application.OpenURL(PrivacyUrl));
        MakeButton("Support", informationPanel.transform, "SUPPORT",
            new Vector2(0, -49), new Vector2(560, 88)).onClick.AddListener(() => Application.OpenURL(SupportUrl));
        deleteAccountButton = MakeButton("DeleteAccount", informationPanel.transform, "DELETE ACCOUNT",
            new Vector2(0, -161), new Vector2(560, 88));
        deleteAccountText = deleteAccountButton.GetComponentInChildren<TMP_Text>();
#if UNITY_IOS && !UNITY_EDITOR
        deleteAccountText.text = "MANAGE ACCOUNT";
        deleteAccountButton.onClick.AddListener(() => FirebaseManager.I?.OpenAccount(true));
#else
        deleteAccountButton.onClick.AddListener(DeleteAccountClicked);
#endif
        MakeButton("Back", informationPanel.transform, "BACK", new Vector2(0, -290), new Vector2(250, 88))
            .onClick.AddListener(Close);
    }

    private void Update()
    {
        if (optionsButton == null || optionsMenu == null || informationPanel == null)
            return;

        if (deleteConfirmationExpiresAt > 0f && Time.unscaledTime >= deleteConfirmationExpiresAt)
            CancelDeleteConfirmation();

        bool shouldShow = optionsMenu.activeInHierarchy && !informationPanel.activeSelf;
        if (optionsButton.gameObject.activeSelf != shouldShow)
            optionsButton.gameObject.SetActive(shouldShow);
    }

    private Button CreateOptionsTextButton()
    {
        GameObject gameObject = new GameObject("OtherInformationButton", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image), typeof(Button));
        gameObject.transform.SetParent(transform, false);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, -310f);
        rect.sizeDelta = new Vector2(560f, 88f);

        Image hitArea = gameObject.GetComponent<Image>();
        UITheme theme = UITheme.Current;
        if (theme != null)
        {
            hitArea.sprite = theme.roundedFill;
            hitArea.type = Image.Type.Sliced;
            hitArea.color = theme.raisedPanel;
        }
        Button button = gameObject.GetComponent<Button>();
        button.targetGraphic = hitArea;

        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(gameObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        TMP_Text label = labelObject.GetComponent<TMP_Text>();
        label.text = "OTHER INFORMATION";
        label.alignment = TextAlignmentOptions.Center;
        UIStyle.ApplyText(label, theme != null ? theme.buttonSize : 40f, theme != null ? theme.text : Color.white, FontStyles.Bold);
        label.raycastTarget = false;
        gameObject.AddComponent<UIAnimator>().ConfigureButton(false);

        return button;
    }

    private void Open()
    {
        optionsMenu.SetActive(false);
        informationPanel.SetActive(true);
        store = SkinPurchaseManager.I;
        if (store) store.Changed += RefreshRestore;
        RefreshRestore();
    }

    private void RefreshRestore()
    {
        restoreButton.interactable = store && !store.PurchaseBusy;
        restoreStatus.text = store ? store.RestoreMessage ?? "" : "App Store unavailable.";
    }

    private void OnDestroy()
    {
        if (store) store.Changed -= RefreshRestore;
    }

    private void Close()
    {
        if (store) store.Changed -= RefreshRestore;
        store = null;
        CancelDeleteConfirmation();
        informationPanel.SetActive(false);
        optionsMenu.SetActive(true);
    }

    private void CancelDeleteConfirmation()
    {
        if (deleteConfirmationExpiresAt <= 0f) return;
        deleteConfirmationExpiresAt = 0f;
        deleteAccountText.text = "DELETE ACCOUNT";
    }

    private async void DeleteAccountClicked()
    {
        if (FirebaseManager.I == null || !deleteAccountButton || !deleteAccountButton.isActiveAndEnabled ||
            !deleteAccountButton.interactable) return;
        if (Time.unscaledTime >= deleteConfirmationExpiresAt)
        {
            deleteConfirmationExpiresAt = Time.unscaledTime + 6f;
            deleteAccountText.text = "TAP AGAIN TO DELETE";
            return;
        }

        deleteConfirmationExpiresAt = 0f;
        deleteAccountButton.interactable = false;
        deleteAccountText.text = "DELETING...";
        try
        {
            await FirebaseManager.I.DeletePlayerAccountAsync();
            if (deleteAccountText) deleteAccountText.text = "ACCOUNT DELETED";
        }
        catch (Exception exception)
        {
            Debug.LogError("[Account] Could not delete account: " + exception.Message);
            if (deleteAccountText) deleteAccountText.text = "DELETE FAILED — TRY AGAIN";
        }
        finally { if (deleteAccountButton) deleteAccountButton.interactable = true; }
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
            image.color = name == "OtherInformationPanel" ? new Color(theme.background.r, theme.background.g, theme.background.b, 0.94f) : theme.raisedPanel;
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
        GameObject gameObject = Ui(name, parent, name == "DeleteAccount" && theme != null ? theme.danger : theme != null ? theme.raisedPanel : AccentBlue);
        RectTransform rect = gameObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Button button = gameObject.AddComponent<Button>();
        button.targetGraphic = gameObject.GetComponent<Image>();
        int fontSize = theme != null ? Mathf.RoundToInt(theme.buttonSize) : 23;
        var label = Label(text, gameObject.transform, fontSize, Vector2.zero, size - new Vector2(28f, 8f));
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = fontSize;
        label.fontSizeMin = Mathf.Min(20, fontSize);
        label.enableAutoSizing = true;
        gameObject.AddComponent<UIAnimator>().ConfigureButton(false);
        return button;
    }
}
