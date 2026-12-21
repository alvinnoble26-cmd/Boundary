using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Follows the existing Menu scene routes and highlights their current tutorial action.</summary>
internal sealed class StarTutorialWalkthrough : MonoBehaviour
{
    private static readonly Color Signal = new Color(.42f, .96f, 1f);
    private static StarTutorialWalkthrough active;
    private Transform main, start, abilities, multiplayer;
    private Button openAbilities, closeAbilities, openMultiplayer, openPractice;
    private RectTransform loadout;
    private PracticeModePanel practice;
    private RectTransform panel, baseKit;
    private TMP_Text prompt;
    private Button next;
    private TutorialSpotlight spotlight;
    private int loadoutStep;
    private string lastTactic;
    internal static bool StartedFromHome => active && active.isActiveAndEnabled;

    internal static void InstallEntry(RectTransform mainMenu, Button play, float skinsLength)
    {
        const string name = "EZ Tutorial Entry";
        if (!ColiseumMap.Selected || !play || mainMenu.Find(name)) return;

        var safe = CreateRect(mainMenu, name);
        EZ.Stretch(safe);
        safe.gameObject.AddComponent<SafeAreaFitter>();
        var button = EZRestyle.MakeButton(safe, "Tutorial", "TUTORIAL", new Vector2(skinsLength, 52),
            EZRestyle.Variant.Secondary, () =>
            {
                if (!GameManager.I || GameManager.I.State != GameManager.GameState.Menu) return;
                if (active) Destroy(active.gameObject);
                var root = CreateRect(mainMenu.parent, "EZ Tutorial Walkthrough");
                active = root.gameObject.AddComponent<StarTutorialWalkthrough>();
                active.Build(mainMenu);
                play.onClick.Invoke();
            });
        var rect = (RectTransform)button.transform;
        // Keep the tutorial entry in the same column as Play and the secondary actions.
        rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
        rect.pivot = new Vector2(0, .5f);
        float leftMargin = Mathf.Max(96f, mainMenu.rect.width * .05f);
        rect.anchoredPosition = new Vector2(leftMargin, -350f);
        FitButtonLabel(button);
    }

    private void Build(Transform mainMenu)
    {
        main = mainMenu;
        start = main.parent.Find("StartMenu");
        abilities = main.parent.Find("AbilitiesMenu");
        multiplayer = main.parent.Find("MuiltiplayerMenu");
        openAbilities = ButtonIn(start, "AbilitiesButton");
        closeAbilities = FindBack(abilities);
        openMultiplayer = ButtonIn(start, "ServerSelectorButton");
        openPractice = ButtonIn(multiplayer, "PracticeButton");

        panel = (RectTransform)transform;
        EZ.Stretch(panel);
        var canvas = panel.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 190;
        panel.gameObject.AddComponent<GraphicRaycaster>();
        spotlight = new TutorialSpotlight(panel, true);

        var safe = CreateRect(panel, "Tutorial safe area");
        EZ.Stretch(safe);
        safe.gameObject.AddComponent<SafeAreaFitter>();
        var exit = EZRestyle.MakeButton(safe, "Escape Tutorial", "EXIT TUTORIAL", new Vector2(185, 52),
            EZRestyle.Variant.Secondary, Escape);
        FitButtonLabel(exit);
        Pin(exit, Vector2.one, new Vector2(-12, -12));
        next = EZRestyle.MakeButton(safe, "Continue Tutorial", "CONTINUE", new Vector2(170, 52),
            EZRestyle.Variant.Secondary, () => loadoutStep++);
        FitButtonLabel(next);
        Pin(next, new Vector2(1, 0), new Vector2(-14, 16));

        var strip = EZ.Img(safe, "Alien transmission", null, new Color(.025f, .05f, .12f, .98f));
        strip.raycastTarget = false;
        var stripRect = strip.rectTransform;
        stripRect.anchorMin = new Vector2(.12f, 0);
        stripRect.anchorMax = new Vector2(.80f, 0);
        stripRect.pivot = new Vector2(.5f, 0);
        stripRect.anchoredPosition = new Vector2(0, 12);
        stripRect.sizeDelta = new Vector2(0, 102);
        AddLine(stripRect, Vector2.up, Vector2.one, new Vector2(0, 3));
        prompt = EZ.Txt(stripRect, "Instructions", "", 29, Signal, TextAlignmentOptions.Center, true);
        EZ.Stretch(prompt.rectTransform, 12, 0, 12, 0);
        prompt.enableAutoSizing = true;
        prompt.fontSizeMin = 17;
        prompt.fontSizeMax = 29;
        prompt.raycastTarget = false;
    }

    private static RectTransform CreateRect(Transform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Button ButtonIn(Transform parent, string name) =>
        parent ? parent.Find(name)?.GetComponent<Button>() : null;

    private static Button FindBack(Transform parent)
    {
        if (parent)
            foreach (var button in parent.GetComponentsInChildren<Button>(true))
                if (button.name.IndexOf("Back", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    button.name.IndexOf("Close", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return button;
        return null;
    }

    private static void AddLine(RectTransform parent, Vector2 min, Vector2 max, Vector2 size)
    {
        var line = EZ.Img(parent, "Signal edge", null, Signal);
        line.raycastTarget = false;
        line.rectTransform.anchorMin = min;
        line.rectTransform.anchorMax = max;
        line.rectTransform.sizeDelta = size;
        line.rectTransform.anchoredPosition = Vector2.zero;
    }

    internal static void FitButtonLabel(Button button)
    {
        var label = button.transform.Find("Label").GetComponent<TMP_Text>();
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.characterSpacing = 0;
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSize = label.fontSizeMax = 24f;
        EZ.Stretch(label.rectTransform, 8, 0, 8, 0);
    }

    internal static void Pin(Button button, Vector2 corner, Vector2 inset)
    {
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = corner;
        rect.pivot = corner;
        rect.anchoredPosition = inset;
        button.transform.SetAsLastSibling();
    }

    internal static void InspectAbility(string name, string description)
    {
        if (active && active.abilities && active.abilities.gameObject.activeInHierarchy)
            active.lastTactic = name + " — " + description;
    }

    internal static void TrackPractice(PracticeModePanel practicePanel)
    {
        if (active) active.practice = practicePanel;
    }

    private void Escape()
    {
        if (practice && practice.StartingMatch) return;
        if (practice) practice.CloseAndRestoreSource();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void LateUpdate()
    {
        if (!main || main.gameObject.activeInHierarchy)
        {
            Escape();
            return;
        }

        RectTransform target = null;
        string message = null;
        bool showNext = false;
        bool choosingTactics = false;
        if (practice)
        {
            if (!practice.StartingMatch)
            {
                target = practice.TutorialButton;
                message = "Start Tutorial for a guided round. Grab the Star Ball and fire it into the Dyson Sphere. In a full match, two ignitions win.";
            }
        }
        else if (abilities && abilities.gameObject.activeInHierarchy)
        {
            if (!loadout) loadout = abilities.Find("EZ Cosmic loadout/Tactical abilities") as RectTransform;
            if (!baseKit) baseKit = abilities.Find("EZ Cosmic loadout/Base kit controls") as RectTransform;
            if (loadoutStep == 0)
            {
                target = baseKit;
                showNext = true;
                message = "You always have Dash (burst forward), Grapple (aim and press to pull yourself or the Star Ball), and Slice (close-range slash; hold to charge a crescent).";
            }
            else if (loadoutStep == 1)
            {
                target = baseKit;
                showNext = true;
                message = "Press Dash, Grapple or Echo to activate. You can also slide from Move onto Dash or Grapple. Release to use Slice, Fire or other tactics. Release Gravity Well to place it, then press again to launch.";
            }
            else if (loadoutStep == 2)
            {
                target = loadout;
                choosingTactics = true;
                showNext = true;
                message = lastTactic ?? "Swipe to browse and tap up to three tactical abilities in slot order. Tap a selected card to remove it. Tap Continue when ready.";
            }
            else
            {
                target = closeAbilities ? (RectTransform)closeAbilities.transform : null;
                message = "Your tactical slots are separate from the base kit. Go back to Play to continue.";
            }
        }
        else if (start && start.gameObject.activeInHierarchy)
        {
            var button = loadoutStep >= 3 ? openMultiplayer : openAbilities;
            if (button) target = (RectTransform)button.transform;
            message = loadoutStep >= 3
                ? "Open Servers, then Practice, to launch the guided round."
                : "Star Ball is a two-player match. Get the ball into the Dyson Sphere twice to win. Open Abilities to learn your controls and loadout.";
        }
        else if (multiplayer && multiplayer.gameObject.activeInHierarchy)
        {
            if (openPractice) target = (RectTransform)openPractice.transform;
            message = "Open Practice. The Tutorial option appears here during this walkthrough.";
        }

        prompt.transform.parent.gameObject.SetActive(message != null);
        next.gameObject.SetActive(showNext);
        if (prompt.text != message) prompt.text = message;
        spotlight.Focus(target, allowInputOutside: choosingTactics);
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
    }
}
