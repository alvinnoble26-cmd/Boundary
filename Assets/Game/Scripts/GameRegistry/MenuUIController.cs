using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class MenuUIController : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject serverSelectorPanel;
    [SerializeField] private GameObject losePanel;
    [SerializeField] private GameObject winPanel;

    [Header("Lose Screen UI")]
    [SerializeField] private TMP_Text loseReasonText;

    [Header("Win Screen UI")]
    [SerializeField] private TMP_Text winReasonText;

    private TMP_Text winRematchText;
    private TMP_Text loseRematchText;
    private bool leavingResultScreen;

    private void Start()
    {
        if (GameManager.I == null)
        {
            ShowMainMenu();
            return;
        }

        if (GameManager.I.ConsumeReturnToServerSelector())
        {
            ShowServerSelector();
        }
        else if (GameManager.I.lastMatchResult == GameManager.MatchResult.Loss)
        {
            ShowLose(GameManager.I.lastEndReason);
        }
        else if (GameManager.I.lastMatchResult == GameManager.MatchResult.Win)
        {
            ShowWin(GameManager.I.lastEndReason);
        }
        else
        {
            ShowMainMenu();
        }
    }

    private void OnEnable()
    {
        if (GameManager.I != null)
            GameManager.I.RematchStatusChanged += ShowRematchStatus;
    }

    private void OnDisable()
    {
        if (GameManager.I != null)
            GameManager.I.RematchStatusChanged -= ShowRematchStatus;
    }

    private void ShowMainMenu()
    {
        leavingResultScreen = false;
        if (mainMenuPanel != null)
            mainMenuPanel.SetActive(true);

        if (serverSelectorPanel != null)
            serverSelectorPanel.SetActive(false);

        if (losePanel != null)
            losePanel.SetActive(false);

        if (winPanel != null)
            winPanel.SetActive(false);
    }

    private void ShowServerSelector()
    {
        leavingResultScreen = false;
        if (mainMenuPanel != null)
            mainMenuPanel.SetActive(false);

        if (serverSelectorPanel != null)
            serverSelectorPanel.SetActive(true);

        if (losePanel != null)
            losePanel.SetActive(false);

        if (winPanel != null)
            winPanel.SetActive(false);
    }

    private void ShowWin(string reason) => ShowResult(true, reason);

    private void ShowLose(string reason) => ShowResult(false, reason);

    private void ShowResult(bool won, string reason)
    {
        leavingResultScreen = false;
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (serverSelectorPanel != null) serverSelectorPanel.SetActive(false);
        if (winPanel != null) winPanel.SetActive(won);
        if (losePanel != null) losePanel.SetActive(!won);

        EnsureResultLabels();
        TMP_Text cause = won ? winReasonText : loseReasonText;
        string detail = reason?.Trim() ?? string.Empty;
        string heading = detail.TrimEnd('!', '.', ' ');
        if (heading.Equals(won ? "You won" : "You lost", System.StringComparison.OrdinalIgnoreCase) ||
            heading.Equals("Game over", System.StringComparison.OrdinalIgnoreCase))
            detail = string.Empty;
        SetResultText(cause, FormatResultDetail(detail, won));
        ShowRematchStatus(GameManager.I != null ? GameManager.I.RematchStatus : string.Empty);
    }

    private static string FormatResultDetail(string detail, bool won)
    {
        // The existing result message carries the final score on every client.
        var score = Regex.Match(detail, @"^Dyson ignition \(Cyan ([0-9]+), Orange ([0-9]+)\)$");
        if (!score.Success || !int.TryParse(score.Groups[1].Value, out int cyan) ||
            !int.TryParse(score.Groups[2].Value, out int orange))
            return detail;

        int winner = Mathf.Max(cyan, orange);
        int runnerUp = Mathf.Min(cyan, orange);
        return won ? $"Me: {winner}\nRival: {runnerUp}" : $"Me: {runnerUp}\nRival: {winner}";
    }

    // The shipped Menu can have the card and headings but no serialized reason labels.
    // The menu authoring action also uses this layout, so both paths share the same slots.
    public void EnsureResultLabels()
    {
        EnsureResultLabels(winPanel, ref winReasonText, ref winRematchText);
        EnsureResultLabels(losePanel, ref loseReasonText, ref loseRematchText);
    }

    private static void EnsureResultLabels(GameObject panel, ref TMP_Text reason, ref TMP_Text status)
    {
        if (panel == null) return;
        Transform card = panel.transform.Find("ResultCard") ?? panel.transform;
        if (reason == null)
            reason = card.Find("ResultReason")?.GetComponent<TMP_Text>() ??
                panel.transform.Find("ResultReason")?.GetComponent<TMP_Text>();
        if (status == null)
            status = card.Find("RematchStatus")?.GetComponent<TMP_Text>();
        ConfigureResultLine(ref reason, card, "ResultReason", false);
        ConfigureResultLine(ref status, card, "RematchStatus", true);
    }

    private static void ConfigureResultLine(ref TMP_Text label, Transform card, string name, bool status)
    {
        if (label == null)
        {
            var line = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            line.layer = card.gameObject.layer;
            line.transform.SetParent(card, false);
            label = line.GetComponent<TMP_Text>();
            label.text = string.Empty;
        }

        UITheme theme = UIStyle.Theme;
        float size = status ? (theme != null ? theme.captionSize : 24f) : (theme != null ? theme.bodySize : 32f);
        Color color = theme != null ? (status ? theme.muted : theme.text) : Color.white;
        UIStyle.ApplyText(label, size, color);
        if (Application.isPlaying) EZRestyle.SetupText(label, false);
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.enableAutoSizing = true;
        label.fontSizeMax = size;
        label.fontSizeMin = Mathf.Min(20f, size);
        label.richText = false;
        label.raycastTarget = false;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
        rect.anchoredPosition = new Vector2(0f, status ? -84f : -10f);
        rect.sizeDelta = new Vector2(760f, status ? 56f : 72f);
    }

    private static void SetResultText(TMP_Text label, string value)
    {
        if (label == null) return;
        label.text = value ?? string.Empty;
        label.gameObject.SetActive(!string.IsNullOrWhiteSpace(value));
    }

    public void ContinueToMainMenu()
    {
        if (leavingResultScreen) return;
        leavingResultScreen = true;
        HideResultPanel(losePanel);
        HideResultPanel(winPanel);
        bool wasPractice = GameManager.I != null && (GameManager.I.LastMatchWasCpu || GameManager.I.LastMatchWasPlayground);
        if (GameManager.I != null)
            GameManager.I.ClearLastResult();
        if (wasPractice)
        {
            ShowServerSelector();
            PracticeModePanel.Show(serverSelectorPanel);
            return;
        }

        // A completed multiplayer match returns to its multiplayer selector,
        // not the play/start panel. This keeps the two menu stacks mutually
        // exclusive after pressing Back on the loss or win screen.
        ShowServerSelector();
    }

    private static void HideResultPanel(GameObject panel)
    {
        if (panel == null) return;
        CanvasGroup group = panel.GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
        }
        panel.SetActive(false);
    }

    public void PlayAgain()
    {
        if (GameManager.I != null)
            GameManager.I.RequestPlayAgain();
    }

    private void ShowRematchStatus(string message)
    {
        if (winPanel != null && winPanel.activeSelf)
            SetResultText(winRematchText, message);
        if (losePanel != null && losePanel.activeSelf)
            SetResultText(loseRematchText, message);
    }
}
