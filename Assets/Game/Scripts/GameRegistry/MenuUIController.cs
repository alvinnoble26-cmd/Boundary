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
        {
            GameManager.I.RematchStatusChanged += ShowRematchStatus;
            GameManager.I.RepeatOnline += RepeatOnline;
            GameManager.I.PracticeStartFailed += PracticeFailed;
        }
    }

    private void OnDisable()
    {
        if (GameManager.I != null)
        {
            GameManager.I.RematchStatusChanged -= ShowRematchStatus;
            GameManager.I.RepeatOnline -= RepeatOnline;
            GameManager.I.PracticeStartFailed -= PracticeFailed;
        }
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
        var panel = won ? winPanel : losePanel;
        if (panel) EZEdgeGlow.Show(panel.transform, won ? EZTheme.Amber : EZTheme.Danger, true);
        Button again = ReplayButton(panel);
        if (again && GameManager.I)
        {
            again.interactable = true;
            var caption = again.GetComponentInChildren<TMP_Text>(true);
            if (caption)
            {
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 18;
                caption.fontSizeMax = 32;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
                caption.text = ReplayLabel(GameManager.I);
            }
        }
        if (Application.isPlaying && cause && ColiseumMap.Selected)
        {
            var root = (won ? winPanel : losePanel).transform;
            ConfigurePracticeLink(root, detail);
            if (GameManager.I && GameManager.I.Entry != GameManager.MatchEntry.Legacy)
                StartCoroutine(ObserveResultAccount(panel));
            var rewards = root.Find("EZ Duel rewards")?.GetComponent<TMP_Text>() ??
                EZ.Txt(root,"EZ Duel rewards","",23,new Color(.4f,1f,.86f),TextAlignmentOptions.Center,false);
            var rt = rewards.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f,1);
            rt.anchoredPosition = new Vector2(0,-85);
            rt.sizeDelta = new Vector2(1030,82);
            _ = AscentClient.LoadResult(rewards);
        }
        ShowRematchStatus(GameManager.I != null ? GameManager.I.RematchStatus : string.Empty);
    }

    private System.Collections.IEnumerator ObserveResultAccount(GameObject panel)
    {
        var interval = new WaitForSecondsRealtime(.5f);
        while (panel && panel.activeInHierarchy && GameManager.I && GameManager.I.lastMatchResult != GameManager.MatchResult.None)
        {
            if (GameManager.I.ResultOwnerChanged)
            {
                GameManager.I.ClearLastResult();
                ShowMainMenu();
                yield break;
            }
            yield return interval;
        }
    }

    private void ConfigurePracticeLink(Transform panel, string detail)
    {
        var link = panel.Find("EZ Result lesson")?.GetComponent<Button>();
        bool rift = detail.StartsWith("Rift Rings (", System.StringComparison.Ordinal);
        if (!rift && !detail.StartsWith("Dyson ignition (", System.StringComparison.Ordinal))
        {
            if (link) link.gameObject.SetActive(false);
            return;
        }
        if (!link)
        {
            link = EZRestyle.MakeButton(panel, "EZ Result lesson", "", new Vector2(460, 54),
                EZRestyle.Variant.Secondary, () =>
                {
                    if (!GameManager.I || leavingResultScreen || GameManager.I.State != GameManager.GameState.Menu) return;
                    leavingResultScreen = true;
                    GameManager.I.ClearLastResult();
                    GameManager.I.PlayStarTutorial(GameManager.I.RiftMatch);
                });
            ((RectTransform)link.transform).anchoredPosition = new Vector2(0,-259f);
            var card = panel.Find("ResultCard") as RectTransform;
            if (card && card.rect.height < 620f)
                card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 620f);
        }
        link.gameObject.SetActive(true);
        var label = link.GetComponentInChildren<TMP_Text>(true);
        label.text = rift ? "PRACTICE RIFT RINGS" : "PRACTICE STAR SHOTS";
        label.enableAutoSizing = true;
        label.fontSizeMin = 17;
        label.fontSizeMax = 25;
    }

    private static Button ReplayButton(GameObject panel)
    {
        if (!panel) return null;
        var button = panel.transform.Find("PlayAgainButton") ?? panel.transform.Find("PlayAgainButton (1)");
        return button ? button.GetComponent<Button>() : null;
    }

    private static string ReplayLabel(GameManager game) => game.Entry switch
    {
        GameManager.MatchEntry.Public => game.TeamMatch ? "FIND ANOTHER 2v2" : "FIND ANOTHER 1v1",
        GameManager.MatchEntry.Host => "CREATE ROOM",
        GameManager.MatchEntry.Guest => "JOIN WITH CODE",
        _ => game.LastMatchWasPlayground ? "PRACTICE AGAIN" : "PLAY AGAIN"
    };

    private void RepeatOnline(GameManager.MatchEntry entry, bool rift, int size)
    {
        ShowServerSelector();
        if (!serverSelectorPanel || entry == GameManager.MatchEntry.Legacy) return;
        Canvas.ForceUpdateCanvases();
        EZLayouts.Apply((RectTransform)serverSelectorPanel.transform);
        var search = serverSelectorPanel.GetComponent<ColiseumMatchSearch>();
        if (search) search.Repeat(entry, rift, size);
    }

    private void PracticeFailed()
    {
        if (!leavingResultScreen) return;
        ShowServerSelector();
        PracticeModePanel.Show(serverSelectorPanel);
    }

    private static string FormatResultDetail(string detail, bool won)
    {
        // The existing result message carries the final score on every client.
        var score = Regex.Match(detail, @"^(?:Dyson ignition|Rift Rings) \(Cyan ([0-9]+), Orange ([0-9]+)\)$");
        if (!score.Success || !int.TryParse(score.Groups[1].Value, out int cyan) ||
            !int.TryParse(score.Groups[2].Value, out int orange))
            return detail;

        if (GameManager.I && GameManager.I.TeamMatch) return $"Cyan {cyan}   ·   Orange {orange}";
        int winner = Mathf.Max(cyan, orange);
        int runnerUp = Mathf.Min(cyan, orange);
        string rival = GameManager.I && GameManager.I.CpuOpponentName != null ? GameManager.I.CpuOpponentName : "Rival";
        return won ? $"Me: {winner}\n{rival}: {runnerUp}" : $"Me: {runnerUp}\n{rival}: {winner}";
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
        // A decisive play carries information the score alone cannot explain.
        if (status) size = Mathf.Max(26f, size);
        Color color = status ? new Color(.62f, .91f, 1f) : theme != null ? theme.text : Color.white;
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
        EZTextRoll.Set(label, value ?? string.Empty);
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
        var game = GameManager.I;
        if (!game || leavingResultScreen || game.lastMatchResult == GameManager.MatchResult.None) return;
        if (game.Entry != GameManager.MatchEntry.Legacy || game.LastMatchWasCpu || game.LastMatchWasPlayground)
        {
            leavingResultScreen = true;
            var again = ReplayButton(game.lastMatchResult == GameManager.MatchResult.Win ? winPanel : losePanel);
            if (again) again.interactable = false;
        }
        SfxManager.Cue(Fx.Open);
        game.RequestPlayAgain();
    }

    private void ShowRematchStatus(string message)
    {
        if (string.IsNullOrWhiteSpace(message) && GameManager.I) message = GameManager.I.LastHighlight;
        if (winPanel != null && winPanel.activeSelf)
            SetResultText(winRematchText, message);
        if (losePanel != null && losePanel.activeSelf)
            SetResultText(loseRematchText, message);
    }
}
