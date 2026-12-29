using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Follows the existing Menu scene routes and highlights their current tutorial action.</summary>
internal sealed class StarTutorialWalkthrough : MonoBehaviour
{
    private static readonly Color Signal = new Color(.42f, .96f, 1f);
    private static StarTutorialWalkthrough active;
    private static bool offeredThisSession;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOffer() => offeredThisSession = false;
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
        play.onClick.AddListener(() =>
        {
            // The scene's original Play action opens StartMenu before runtime listeners.
            var game = GameManager.I;
            if (!game || game.State != GameManager.GameState.Menu || StartedFromHome ||
                game.HasStarTutorialFeat || game.LocalMatchesStarted > 0 || offeredThisSession) return;
            ShowChoice(mainMenu, play, true);
        });
        var button = EZRestyle.MakeButton(safe, "Tutorial", "TUTORIAL", new Vector2(skinsLength, 52),
            EZRestyle.Variant.Secondary, () => ShowChoice(mainMenu, play, false));
        var rect = (RectTransform)button.transform;
        // Keep the tutorial entry in the same column as Play and the secondary actions.
        rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
        rect.pivot = new Vector2(0, .5f);
        float leftMargin = Mathf.Max(96f, mainMenu.rect.width * .05f);
        rect.anchoredPosition = new Vector2(leftMargin, -350f);
        FitButtonLabel(button);
    }

    private static void ShowChoice(RectTransform mainMenu, Button play, bool fromPlay)
    {
        if (!GameManager.I || GameManager.I.State != GameManager.GameState.Menu ||
            mainMenu.parent.Find("EZ First Match")) return;

        offeredThisSession = true;
        var root = CreateRect(mainMenu.parent, "EZ First Match");
        EZ.Stretch(root);
        var canvas = root.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 195;
        root.gameObject.AddComponent<GraphicRaycaster>();
        var shade = EZ.Img(root, "Backdrop", null, new Color(.01f, .023f, .065f, 1f));
        EZ.Stretch(shade.rectTransform);
        shade.raycastTarget = true;
        var safe = CreateRect(root, "Choices");
        EZ.Stretch(safe);
        safe.gameObject.AddComponent<SafeAreaFitter>();
        var card = EZ.Img(safe, "Lesson panel", EZSprites.Rounded, new Color32(8, 19, 39, 255), true);
        EZ.Center(card.rectTransform, new Vector2(836, 566), new Vector2(0, 17));
        card.raycastTarget = false;
        var title = EZ.Txt(safe, "Learn by playing", "LEARN BY PLAYING", 48, Signal, TextAlignmentOptions.Center, true);
        EZ.Center(title.rectTransform, new Vector2(850, 74), new Vector2(0, 235));
        var detail = EZ.Txt(safe, "Practice only", "Guided practice  /  No trophies at stake", 23, Color.white, TextAlignmentOptions.Center, false);
        EZ.Center(detail.rectTransform, new Vector2(850, 44), new Vector2(0, 179));

        void Choice(string id, string label, float x, float y, float width, bool primary, UnityEngine.Events.UnityAction action)
        {
            var button = EZRestyle.MakeButton(safe, id, label, new Vector2(width, 78),
                EZRestyle.Variant.Secondary, () =>
                {
                    if (!root.gameObject.activeSelf || !GameManager.I || GameManager.I.State != GameManager.GameState.Menu) return;
                    root.gameObject.SetActive(false);
                    Destroy(root.gameObject);
                    action();
                });
            FitButtonLabel(button);
            if (primary)
            {
                // Configure the animated states as well as the initial frame.
                var face = button.image;
                var border = button.transform.Find("EZ Border").GetComponent<Image>();
                var text = button.transform.Find("Label").GetComponent<TMP_Text>();
                face.color = new Color32(14, 53, 79, 255);
                border.color = new Color32(67, 167, 200, 255);
                button.GetComponent<EZButtonFX>().Configure(false, face, border, null,
                    face.color, new Color32(19, 73, 103, 255), border.color);
                EZRestyle.SetupAbilityName(text);
                text.color = Color.white;
                text.fontSize = text.fontSizeMax = 26;
                EZ.Stretch(text.rectTransform, 18, 0, 18, 0);
            }
            ((RectTransform)button.transform).anchoredPosition = new Vector2(x, y);
        }
        Choice("Learn Dyson", "DYSON    /    Throw the star into the sphere twice", 0, 92, 760, true,
            () => GameManager.I.PlayStarTutorial());
        Choice("Learn Rift", "RIFT RINGS    /    Reach 10 and lead for 10 seconds", 0, -4, 760, true,
            () => GameManager.I.PlayStarTutorial(true));
        Choice("Play now", "PLAY NOW", 0, -100, 760, false, () =>
        {
            if (!fromPlay) play.onClick.Invoke();
        });
        Choice("Menu tour", "MENU TOUR", -194, -196, 372, false, () =>
        {
            if (active) Destroy(active.gameObject);
            active = CreateRect(mainMenu.parent, "EZ Tutorial Walkthrough").gameObject.AddComponent<StarTutorialWalkthrough>();
            active.Build(mainMenu);
            if (!fromPlay) play.onClick.Invoke();
        });
        Choice("Back", "BACK", 194, -196, 372, false, () =>
        {
            var startPanel = mainMenu.parent.Find("StartMenu");
            if (startPanel) startPanel.gameObject.SetActive(false);
            mainMenu.gameObject.SetActive(true);
        });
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

    private RectTransform previousTarget;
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
                message = "Start Tutorial for a guided round. Launch the Star Ball into the Dyson Sphere twice to complete the tutorial.";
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
                message = "Press Dash, Grapple or Echo. Slide from Move onto Dash or Grapple. Release to use Slice, Fire or other tactics. Tap Gravity Well to place it. Hold again to aim and release to fire, or it fires at 10s.";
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
        if (target && target != previousTarget) SfxManager.Cue(Fx.Guide, .27f);
        previousTarget = target;
        spotlight.Focus(target, allowInputOutside: choosingTactics);
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
    }
}
