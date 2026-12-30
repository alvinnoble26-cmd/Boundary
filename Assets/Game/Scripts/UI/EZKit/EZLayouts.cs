// ============================================================================
// ENTROPY ZERO UI KIT  (5 of 5)  EZLayouts.cs
//   EZLayouts       - re-positions the known panels (by their existing object names) so
//                     nothing overlaps: same Back button + title position on every screen.
//                     Objects are MOVED, never destroyed or re-parented, so every
//                     serialized reference and OnClick stays intact. The one
//                     addition: Options clones the Screen Shake row into a
//                     "Screen Flashes" row (see EnsureScreenFlashesToggle).
//   EZSkinCarousel  - brings back the "one skin in front at a time" carousel:
//                     swipe / arrows / tap a neighbour; focused card is 100% interactive.
//   EZCarouselHandle- small drag/click forwarder used by the carousel.
// Layout runs every time a panel is enabled (after other scripts have done their own layout).
// ============================================================================
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class EZLayouts
{
    static readonly HashSet<string> Flow = new HashSet<string>
    {
        "MainMenu", "StartMenu", "MuiltiplayerMenu", "JoinLobbyPanel", "HostLobbyPanel", "OptionsMenu", "AbilitiesMenu"
    };

    public static bool IsFlow(string n) { return Flow.Contains(n); }
    public static bool IsResult(string n) { return n == "Lost" || n == "Won"; }

    public static void Apply(RectTransform panel)
    {
        if (panel == null || panel.rect.width < 10f || panel.rect.height < 10f) return;
        try
        {
            switch (panel.name)
            {
                case "MainMenu": MainMenu(panel); break;
                case "StartMenu": StartMenu(panel); break;
                case "MuiltiplayerMenu": Multiplayer(panel); break;
                case "JoinLobbyPanel":
                case "HostLobbyPanel":
                    Header(panel);
                    if (ColiseumMap.Selected) Lobby(panel);
                    break;
                case "OptionsMenu": Options(panel); break;
                case "AbilitiesMenu": Abilities(panel); break;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[EZ] Layout of '" + panel.name + "' skipped: " + e.Message);
        }
    }

    // ------------------------------------------------------------------ helpers
    static Button Find(RectTransform p, params string[] keys)
    {
        foreach (var b in p.GetComponentsInChildren<Button>(false))
        {
            if (EZ.IsEZ(b.transform)) continue;
            string k = (b.name + " " + EZ.LabelOf(b.transform)).ToUpperInvariant();
            foreach (var key in keys)
                if (k.Contains(key)) return b;
        }
        return null;
    }

    static TMP_Text FindText(RectTransform p, params string[] keys)
    {
        foreach (var t in p.GetComponentsInChildren<TMP_Text>(false))
        {
            if (EZ.IsEZ(t.transform) || t.GetComponentInParent<Selectable>() != null) continue;
            string u = t.text.ToUpperInvariant();
            foreach (var k in keys)
                if (u.Contains(k)) return t;
        }
        return null;
    }

    static void Own(RectTransform rt)
    {
        Transform parent = rt.parent;
        if (parent != null)
        {
            foreach (var lg in parent.GetComponents<LayoutGroup>()) lg.enabled = false;
            var csfp = parent.GetComponent<ContentSizeFitter>();
            if (csfp != null) csfp.enabled = false;
        }
        var csf = rt.GetComponent<ContentSizeFitter>();
        if (csf != null) csf.enabled = false;
    }

    /// <summary>Puts a UI element at (cx, cy) from the panel centre with the given size (works even if it lives in another parent).</summary>
    static void Place(RectTransform panel, Component c, float cx, float cy, float w, float h)
    {
        if (c == null) return;
        var rt = c.transform as RectTransform;
        if (rt == null) return;
        Own(rt);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        Vector3 wp = panel.TransformPoint(new Vector3(panel.rect.center.x + cx, panel.rect.center.y + cy, 0f));
        wp.z = rt.position.z;
        rt.position = wp;
    }

    static void FitLabel(TMP_Text t, float min, float max, TextAlignmentOptions align)
    {
        if (t == null) return;
        t.enableAutoSizing = true;
        t.fontSizeMin = min;
        t.fontSizeMax = max;
        t.alignment = align;
        t.overflowMode = TextOverflowModes.Ellipsis;
    }

    /// <summary>Title (bigger) + caption (smaller) inside a button get their own non-overlapping bands.</summary>
    static void LayoutButtonTexts(Button b, float? singleLabelSize = null)
    {
        if (b == null) return;
        var texts = new List<TMP_Text>();
        foreach (var t in b.GetComponentsInChildren<TMP_Text>(true))
            if (!EZ.IsEZ(t.transform)) texts.Add(t);
        if (texts.Count == 0) return;
        texts.Sort((x, y) => y.fontSize.CompareTo(x.fontSize));

        if (texts.Count == 1)
        {
            EZ.Stretch(texts[0].rectTransform, 20f, 8f, 20f, 8f);
            FitLabel(texts[0], 22f, 46f, TextAlignmentOptions.Center);
            if (singleLabelSize.HasValue)
            {
                texts[0].enableAutoSizing = false;
                texts[0].fontSize = singleLabelSize.Value;
            }
            return;
        }
        RectTransform tr = texts[0].rectTransform;
        tr.anchorMin = new Vector2(0f, 0.42f); tr.anchorMax = new Vector2(1f, 0.90f);
        tr.offsetMin = new Vector2(24f, 0f); tr.offsetMax = new Vector2(-24f, 0f);
        FitLabel(texts[0], 24f, 56f, TextAlignmentOptions.Center);

        RectTransform cr = texts[1].rectTransform;
        cr.anchorMin = new Vector2(0f, 0.08f); cr.anchorMax = new Vector2(1f, 0.38f);
        cr.offsetMin = new Vector2(24f, 0f); cr.offsetMax = new Vector2(-24f, 0f);
        FitLabel(texts[1], 16f, 28f, TextAlignmentOptions.Center);
    }

    /// <summary>Same header on every sub-screen: BACK top-left, title + subtitle to its right.</summary>
    static void Header(RectTransform p)
    {
        float w = p.rect.width, h = p.rect.height;
        float left = -w * 0.5f + 56f, top = h * 0.5f - 48f;
        Button back = Find(p, "BACK", "CLOSE");
        if (back != null)
        {
            Place(p, back, left + 125f, top - 42f, 250f, 84f);
            LayoutButtonTexts(back);
        }

        float limitY = p.rect.center.y + h * 0.18f;
        TMP_Text title = null;
        foreach (var t in p.GetComponentsInChildren<TMP_Text>(false))
        {
            if (EZ.IsEZ(t.transform) || t.GetComponentInParent<Selectable>() != null) continue;
            if (p.InverseTransformPoint(t.transform.position).y < limitY) continue;
            if (title == null || t.fontSize > title.fontSize) title = t;
        }
        if (title == null || title.fontSize < 36f) return;

        TMP_Text sub = null;
        // This project names every panel's caption text "Subtitle" (a child of a "*Heading"
        // container that also holds the title). That exact name is a far more reliable signal
        // than the position guess below, which can miss it when the heading container's own
        // anchoring puts the caption outside the expected band (seen on OptionsMenu, where the
        // untouched "Subtitle" ended up overlapping "ACCESSIBILITY").
        foreach (var t in p.GetComponentsInChildren<TMP_Text>(false))
        {
            if (t == title || EZ.IsEZ(t.transform)) continue;
            if (t.gameObject.name == "Subtitle") { sub = t; break; }
        }
        if (sub == null)
        {
            float titleY = p.InverseTransformPoint(title.transform.position).y;
            float bestGap = float.MaxValue;
            foreach (var t in p.GetComponentsInChildren<TMP_Text>(false))
            {
                if (t == title || EZ.IsEZ(t.transform) || t.GetComponentInParent<Selectable>() != null) continue;
                if (t.fontSize > title.fontSize * 0.75f) continue;
                float y = p.InverseTransformPoint(t.transform.position).y;
                if (y < limitY - h * 0.1f) continue;
                float gap = titleY - y;
                if (gap > 0f && gap < bestGap) { bestGap = gap; sub = t; }
            }
        }

        float tx = (back != null ? left + 250f + 40f : left) + 480f;
        Place(p, title, tx, top - 34f, 960f, 84f);
        FitLabel(title, 28f, 64f, TextAlignmentOptions.Left);
        if (sub != null)
        {
            Place(p, sub, tx, top - 100f, 960f, 40f);
            FitLabel(sub, 18f, 28f, TextAlignmentOptions.Left);
        }
    }

    // ------------------------------------------------------------------ panels
    static EZLogoFX EnsureLogo(RectTransform p)
    {
        Transform existing = p.Find("EZ Logo");
        if (existing != null) return existing.GetComponent<EZLogoFX>();

        var go = new GameObject("EZ Logo", typeof(RectTransform));
        go.transform.SetParent(p, false);
        var fx = go.AddComponent<EZLogoFX>();
        var a = EZ.Txt(go.transform, "EZ Entropy", "ENTROPY", 120f, EZTheme.Ink, TextAlignmentOptions.Left, true);
        var b = EZ.Txt(go.transform, "EZ Zero", "ZERO", 120f, EZTheme.Accent, TextAlignmentOptions.Left, true);
        var c = EZ.Txt(go.transform, "EZ Tagline", "CONTAIN THE INSTABILITY", 26f, EZTheme.Muted, TextAlignmentOptions.Left, false);
        c.characterSpacing = 10f;
        EZ.Center(a.rectTransform, new Vector2(1200f, 150f), new Vector2(0f, 150f));
        EZ.Center(b.rectTransform, new Vector2(1200f, 150f), new Vector2(0f, 22f));
        EZ.Center(c.rectTransform, new Vector2(1200f, 44f), new Vector2(0f, -108f));
        fx.entropy = a;
        fx.zero = b;
        fx.tagline = c;
        return fx;
    }

    static void MainMenu(RectTransform p)
    {
        float w = p.rect.width;
        float leftX = -w * 0.5f + Mathf.Max(96f, w * 0.05f);

        // hide the previous attempt's title / tagline (we draw our own animated logo)
        foreach (var t in p.GetComponentsInChildren<TMP_Text>(true))
        {
            if (EZ.IsEZ(t.transform) || t.GetComponentInParent<Button>(true) != null) continue;
            string u = t.text.ToUpperInvariant();
            if (u.Contains("ENTROPY") || u.Contains("BOUNDARY") || u.Contains("CONTAIN THE INSTABILITY"))
                t.gameObject.SetActive(false);
        }

        var logo = EnsureLogo(p);
        Place(p, logo, leftX + 600f, 130f, 1200f, 480f);

        Button play = null;
        foreach (var b in p.GetComponentsInChildren<Button>(false))
        {
            if (EZ.IsEZ(b.transform)) continue;
            string k = (b.name + " " + EZ.LabelOf(b.transform)).ToUpperInvariant();
            if (k.Contains("PLAY") && !k.Contains("AGAIN")) { play = b; break; }
        }
        Button ascent = Find(p, "ASCENT", "SKIN");
        Button options = Find(p, "OPTION", "SETTING");

        float centerX = leftX + 260f;
        const float actionLabelSize = 34f;
        Place(p, play, centerX, -110f, 520f, 120f);
        Place(p, ascent, centerX - 135f, -235f, 250f, 96f);
        Place(p, options, centerX + 135f, -235f, 250f, 96f);
        AscentPanel.Install(p);
        Place(p, StarTutorialWalkthrough.InstallEntry(p, play), centerX, -327f, 280f, 52f);
        LayoutButtonTexts(play);
        LayoutButtonTexts(ascent, actionLabelSize);
        LayoutButtonTexts(options, actionLabelSize);
    }

    static void StartMenu(RectTransform p)
    {
        Header(p);
        float cw = Mathf.Min(960f, p.rect.width - 160f);
        Button a = Find(p, "SERVER", "MULTI");
        Button b = Find(p, "ABILIT");
        Button c = Find(p, "SKIN");
        Place(p, a, 0f, 185f, cw, 150f);
        Place(p, b, 0f, 0f, cw, 150f);
        Place(p, c, 0f, -185f, cw, 150f);
        LayoutButtonTexts(a);
        LayoutButtonTexts(b);
        LayoutButtonTexts(c);
    }

    static void MatchBackdrop(RectTransform panel)
    {
        if (panel.Find("EZ Match Shade")) return;
        var shade = EZ.Img(panel, "EZ Match Shade", null, new Color(.018f, .034f, .087f, .83f));
        EZ.Stretch(shade.rectTransform);
        shade.transform.SetAsFirstSibling();
    }

    static void Lobby(RectTransform panel)
    {
        MatchBackdrop(panel);
        var status = panel.Find("ERROR TEXT")?.GetComponent<TMP_Text>() ??
                     panel.Find("LobbyPresentationContent/Status")?.GetComponent<TMP_Text>();
        if (!status) return;
        status.transform.localScale = Vector3.one;
        status.color = EZTheme.Ink;
        status.raycastTarget = false;
        Place(panel, status, 0, panel.name == "HostLobbyPanel" ? -15 : -130,
            Mathf.Min(1200, panel.rect.width - 120), 84);
        FitLabel(status, 26, 40, TextAlignmentOptions.Center);
    }

    static void Multiplayer(RectTransform p)
    {
        Header(p);
        if (!ColiseumMap.Selected)
        {
            Button create = Find(p, "HOST", "CREATE");
            Button join = Find(p, "JOIN");
            Button practice = Find(p, "PRACTICE");
            float cw = Mathf.Min(640f, (p.rect.width - 240f) * 0.5f);
            Place(p, create, -(cw * 0.5f + 24f), 40f, cw, 320f);
            Place(p, join, cw * 0.5f + 24f, 40f, cw, 320f);
            Place(p, practice, 0f, -205f, cw * 2f + 48f, 96f);
            LayoutButtonTexts(create);
            LayoutButtonTexts(join);
            LayoutButtonTexts(practice);
            return;
        }

        MatchBackdrop(p);
        p.Find("MultiplayerHeading/Subtitle")?.gameObject.SetActive(false);
        Button host = p.Find("HOST").GetComponent<Button>();
        Button code = p.Find("JOIN").GetComponent<Button>();
        Button offline = p.Find("PracticeButton").GetComponent<Button>();
        var menu = p.GetComponent<ColiseumMatchSearch>() ?? p.gameObject.AddComponent<ColiseumMatchSearch>();
        menu.Build(host, code, offline);

        var (right, rightWidth, top, find, other, gap) = MatchModes(p, menu.Dyson, menu.Grab);

        MatchAction(p, menu.FindDuel, right, top - find / 2, rightWidth, find, 48, rightWidth * .145f);
        MatchAction(p, menu.FindTeams, right, top - find * 1.5f - gap, rightWidth, find, 48, rightWidth * .145f);
        float hostY = top - 2 * (find + gap) - other / 2;
        float dx = (rightWidth + gap) / 4;
        MatchAction(p, menu.HostDuel, right - dx, hostY, (rightWidth - gap) / 2, other, 42);
        MatchAction(p, menu.HostTeams, right + dx, hostY, (rightWidth - gap) / 2, other, 42);
        code.transform.Find("StyleCaption")?.gameObject.SetActive(false);
        code.transform.Find("Text (TMP)").GetComponent<TMP_Text>().text = "Join with code";
        MatchAction(p, code, right, hostY - other - gap, rightWidth, other, 40);
        MatchAction(p, offline, p.rect.width / 2 - 212, p.rect.height / 2 - 90, 312, 84, 34);
    }

    static void MatchAction(RectTransform p, Button button, float x, float y, float w, float h, float size, float inset = 0f)
    {
        Place(p, button, x, y, w, h);
        var text = button.GetComponentInChildren<TMP_Text>();
        EZ.Stretch(text.rectTransform, 20 + inset, 8, 20 + inset, 8);
        FitLabel(text, 21, size, TextAlignmentOptions.Center);
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;
    }

    static (float right, float rightWidth, float top, float primary, float secondary, float gap) MatchModes(
        RectTransform p, Button dyson, Button rift)
    {
        float width = Mathf.Min(1610f, p.rect.width - 160f);
        float height = Mathf.Min(580f, p.rect.height - 290f);
        float gap = Mathf.Min(24f, height * .04f);
        float leftWidth = (width - 2 * gap) * .405f;
        float rightWidth = width - leftWidth - 2 * gap;
        float left = (leftWidth - width) / 2;
        float right = (width - rightWidth) / 2;
        float top = height / 2 - 55f;
        float tile = (height - gap) / 2;
        void Mode(Button button, float y)
        {
            Place(p, button, left, y, leftWidth, tile);
            var title = button.GetComponentInChildren<TMP_Text>();
            EZ.Stretch(title.rectTransform, .435f * leftWidth, 12, .15f * leftWidth, 12);
            FitLabel(title, 21, 52, TextAlignmentOptions.Left);
            title.fontStyle = FontStyles.Bold;
            title.characterSpacing = 5;
        }

        Mode(dyson, top - tile / 2);
        Mode(rift, top - tile * 1.5f - gap);
        float primary = (height - 3 * gap) * .281f;
        float secondary = (height - 3 * gap) / 2 - primary;
        return (right, rightWidth, top, primary, secondary, gap);
    }

    internal static void Practice(RectTransform panel, Button dyson, Button rift, Button duel,
        Button teams, Button playground, Button tutorial)
    {
        Header(panel);
        var (x, width, top, primary, secondary, gap) = MatchModes(panel, dyson, rift);
        // Center the shorter stack without stretching the CPU or Playground buttons.
        float y = top - (secondary + gap) * .5f;
        if (tutorial)
        {
            MatchAction(panel, tutorial, x, top - secondary / 2, width, secondary, 38);
            y = top - secondary - gap;
        }
        MatchAction(panel, duel, x, y - primary / 2, width, primary, 48, width * .145f);
        MatchAction(panel, teams, x, y - primary * 1.5f - gap, width, primary, 48, width * .145f);
        MatchAction(panel, playground, x, y - 2 * (primary + gap) - secondary / 2, width, secondary, 40);
    }

    static void Options(RectTransform p)
    {
        Header(p);
        float h = p.rect.height;
        float col = Mathf.Min(760f, p.rect.width - 200f);
        TMP_Text optionsTitle = p.Find("OptionsHeading/Title")?.GetComponent<TMP_Text>();
        if (optionsTitle != null)
        {
            float titleY = p.InverseTransformPoint(optionsTitle.transform.position).y;
            Place(p, optionsTitle, 0f, titleY, col + 100f, 84f);
            FitLabel(optionsTitle, 28f, 64f, TextAlignmentOptions.Center);
        }

        // background card first, so the controls placed afterwards sit on top of it
        Image card = null;
        float bestArea = 0f;
        foreach (var img in p.GetComponentsInChildren<Image>(false))
        {
            if (EZ.IsEZ(img.transform) || img.GetComponentInParent<Selectable>() != null) continue;
            Vector2 s = img.rectTransform.rect.size;
            if (s.x >= p.rect.width * 0.9f && s.y >= p.rect.height * 0.9f) continue;   // full-screen backdrop
            float area = s.x * s.y;
            if (area > bestArea) { bestArea = area; card = img; }
        }

        // The original scene captions otherwise render behind the two volume rows.
        p.Find("OppText (TMP)")?.gameObject.SetActive(false);
        p.Find("OppText (TMP) (1)")?.gameObject.SetActive(false);
        TMP_Text volHead = p.Find("VolumeLabel")?.GetComponent<TMP_Text>();
        TMP_Text subtitle = p.Find("OptionsHeading/Subtitle")?.GetComponent<TMP_Text>();
        TMP_Text accHead = p.Find("AccessibilityLabel")?.GetComponent<TMP_Text>();
        var settings = p.GetComponent<SettingsMenu>();
        Slider slider = settings?.MusicSlider ?? p.Find("Slider")?.GetComponent<Slider>();
        Button shake = Find(p, "SHAKE", "DAMAGE");
        Button flashes = EnsureScreenFlashesToggle(shake);
        Canvas ownerCanvas = p.GetComponentInParent<Canvas>();
        Button edit = ownerCanvas?.transform.Find("Edit ControlsButton")?.GetComponent<Button>();
        Button other = ownerCanvas?.transform.Find("OtherInformationButton")?.GetComponent<Button>();

        // Lay out every row from one cursor. The subtitle includes the word
        // "ACCESSIBILITY", so broad text searches must not select it as the heading.
        // Effects and music each have a title and a full-width touch target.
        float[] heights = { 44f, 76f, 44f, 76f, 32f, 40f, 88f, 88f, 96f, 96f };
        float[] gaps = { 6f, 18f, 6f, 16f, 12f, 18f, 16f, 34f, 34f };
        float totalHeight = 0f;
        foreach (float rowHeight in heights) totalHeight += rowHeight;
        foreach (float rowGap in gaps) totalHeight += rowGap;
        float scale = Mathf.Min(1f, (h - 230f) / totalHeight);
        float y = h * 0.5f - 180f * scale;
        float[] centers = new float[heights.Length];
        for (int i = 0; i < heights.Length; i++)
        {
            heights[i] *= scale;
            y -= heights[i] * 0.5f;
            centers[i] = y;
            y -= heights[i] * 0.5f;
            if (i < gaps.Length) y -= gaps[i] * scale;
        }

        if (settings && settings.EffectsSlider)
        {
            Place(p, settings.EffectsHeading, 0f, centers[0], col, heights[0]);
            FitLabel(settings.EffectsHeading, 20f, 30f, TextAlignmentOptions.Left);
            Place(p, settings.EffectsSlider, 0f, centers[1], col, heights[1]);
        }
        Place(p, volHead, 0f, centers[2], col, heights[2]);
        FitLabel(volHead, 20f, 30f, TextAlignmentOptions.Left);
        Place(p, slider, 0f, centers[3], col, heights[3]);
        Place(p, subtitle, 0f, centers[4], col, heights[4]);
        FitLabel(subtitle, 18f, 28f, TextAlignmentOptions.Left);
        Place(p, accHead, 0f, centers[5], col, heights[5]);
        FitLabel(accHead, 18f, 26f, TextAlignmentOptions.Left);
        Place(p, shake, 0f, centers[6], col, heights[6]);
        Place(p, flashes, 0f, centers[7], col, heights[7]);
        Place(p, edit, 0f, centers[8], col, heights[8]);
        Place(p, other, 0f, centers[9], col, heights[9]);
        float cardTop = centers[0] + heights[0] * 0.5f + 48f * scale;
        float cardBottom = centers[9] - heights[9] * 0.5f - 48f * scale;
        Place(p, card, 0f, (cardTop + cardBottom) * 0.5f, col + 100f, cardTop - cardBottom);
        LayoutButtonTexts(edit);
        LayoutButtonTexts(other);

        StyleToggleRow(shake, ShakeCaption, null);
        StyleToggleRow(flashes, SettingsMenu.ScreenFlashesLabel, () => SettingsMenu.ScreenFlashesEnabled);
    }

    const string ShakeCaption = "DAMAGE SCREEN SHAKE";
    const string FlashesButtonName = "ScreenFlashesButton";

    /// <summary>
    /// The Options scene only authors a Screen Shake row. Build a matching
    /// "Screen Flashes" row at runtime by cloning it, so no scene or prefab
    /// edit is needed. Idempotent: an existing clone is reused.
    /// </summary>
    static Button EnsureScreenFlashesToggle(Button shake)
    {
        if (shake == null) return null;
        Transform parent = shake.transform.parent;
        Transform existing = parent != null ? parent.Find(FlashesButtonName) : null;
        if (existing != null) return existing.GetComponent<Button>();

        GameObject clone = Object.Instantiate(shake.gameObject, parent, false);
        clone.name = FlashesButtonName;
        clone.transform.SetSiblingIndex(shake.transform.GetSiblingIndex() + 1);
        // The clone may carry the shake row's pill (bound to screen shake);
        // remove it now so a fresh one bound to flashes can be built.
        var clonedPill = clone.GetComponent<EZTogglePill>();
        if (clonedPill != null) Object.DestroyImmediate(clonedPill);
        Transform clonedTrack = clone.transform.Find("EZ Pill");
        if (clonedTrack != null) Object.DestroyImmediate(clonedTrack.gameObject);

        Button button = clone.GetComponent<Button>();
        // Drop any listeners copied from the shake row (persistent ones too).
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(SettingsMenu.ToggleScreenFlashes);
        foreach (var l in clone.GetComponentsInChildren<Text>(true))
        {
            if (EZ.IsEZ(l.transform) || (l.text ?? "").Trim() != ShakeCaption) continue;
            l.text = SettingsMenu.ScreenFlashesLabel;
        }
        // Hidden leftover TMP labels are part of the label text Find() matches
        // on; relabel them so a later Find("SHAKE") can never pick the clone.
        foreach (var t in clone.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!EZ.IsEZ(t.transform)) t.text = SettingsMenu.ScreenFlashesLabel;
        }
        return button;
    }

    static void StyleToggleRow(Button row, string caption, System.Func<bool> binding)
    {
        if (row == null) return;
        var pill = row.GetComponent<EZTogglePill>();
        if (pill == null)
        {
            pill = row.gameObject.AddComponent<EZTogglePill>();
            pill.Build(row, binding);
        }
        // The scene uses a legacy Text caption; its leftover TMP labels are stray.
        foreach (var t in row.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!EZ.IsEZ(t.transform)) t.gameObject.SetActive(false);
        }
        // Size the legacy caption to match the other Options labels.
        foreach (var l in row.GetComponentsInChildren<Text>(true))
        {
            if (EZ.IsEZ(l.transform) || (l.text ?? "").Trim() != caption) continue;
            EZ.Stretch(l.rectTransform, 32f, 8f, 150f, 8f);
            l.alignment = TextAnchor.MiddleLeft;
            l.resizeTextForBestFit = false;
            l.fontSize = 32;
            break;
        }
    }

    static void Abilities(RectTransform p)
    {
        Header(p);
        float w = p.rect.width, h = p.rect.height;
        Button back = Find(p, "BACK", "CLOSE");
        Button info = Find(p, "INFO");

        var list = new List<Button>();
        Button slice = null;
        foreach (var b in p.GetComponentsInChildren<Button>(false))
        {
            if (EZ.IsEZ(b.transform) || b == back || b == info) continue;
            string k = (b.name + " " + EZ.LabelOf(b.transform)).ToUpperInvariant();
            if (k.Contains("BACK") || k.Contains("CLOSE")) continue;
            if (k.Contains("SLICE") || k.Contains("SLIDE")) { slice = b; continue; }
            list.Add(b);
        }
        list.Sort((x, y) => x.transform.GetSiblingIndex().CompareTo(y.transform.GetSiblingIndex()));
        if (slice != null) list.Add(slice);

        int n = list.Count;
        if (n > 0)
        {
            float gridW = w - 200f;
            int cols = gridW >= 1500f ? 4 : 3;
            float gap = 24f, chh = 116f;
            float cw = Mathf.Min(400f, (gridW - gap * (cols - 1)) / cols);
            int rows = Mathf.CeilToInt(n / (float)cols);
            if (n > 13)
            {
                // Reserve the header and the Info/tip row on short landscape phones.
                float available = Mathf.Max(180f, h - 405f);
                gap = Mathf.Min(gap, available / (rows * 5f));
                chh = Mathf.Min(chh,(available - (rows-1)*gap)/rows);
            }
            float totalH = rows * chh + (rows - 1) * gap;
            float y0 = -10f;
            for (int i = 0; i < n; i++)
            {
                int r = i / cols, c = i % cols;
                int inRow = Mathf.Min(cols, n - r * cols);
                float x = (c - (inRow - 1) * 0.5f) * (cw + gap);
                float y = y0 + totalH * 0.5f - chh * 0.5f - r * (chh + gap);
                Place(p, list[i], x, y, cw, chh);
                LayoutButtonTexts(list[i]);
            }
        }

        Place(p, info, 0f, -h * 0.5f + 100f, 300f, 88f);
        LayoutButtonTexts(info);
        TMP_Text tip = FindText(p, "TIP");
        Place(p, tip, 0f, -h * 0.5f + 190f, Mathf.Min(1200f, w - 200f), 40f);
        FitLabel(tip, 16f, 26f, TextAlignmentOptions.Center);
    }
}

// ----------------------------------------------------------------------------
// Skin carousel
// ----------------------------------------------------------------------------
public sealed class EZCarouselHandle : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public EZSkinCarousel owner;
    public int index = -1;

    public void OnPointerClick(PointerEventData e) { if (owner != null && index >= 0) owner.Focus(index); }
    public void OnBeginDrag(PointerEventData e) { if (owner != null) owner.BeginDrag(); }
    public void OnDrag(PointerEventData e) { if (owner != null) owner.Drag(e.delta.x); }
    public void OnEndDrag(PointerEventData e) { if (owner != null) owner.EndDrag(); }
}

public sealed class EZSkinCarousel : MonoBehaviour
{
    static readonly string[] Names = System.Array.ConvertAll(SkinAssetCatalog.Skins, skin => skin.name.ToUpperInvariant());
    static EZSkinCarousel instance;

    readonly List<RectTransform> cards = new List<RectTransform>();
    readonly List<CanvasGroup> groups = new List<CanvasGroup>();
    readonly List<Image> catchers = new List<Image>();
    readonly List<SkinPreview3D> previews = new List<SkinPreview3D>();
    readonly List<Vector3> baseScales = new List<Vector3>();
    readonly List<Image> dots = new List<Image>();
    // Buttons that already lived on the panel before the carousel attached (e.g. a
    // Close/Back button). The full-panel "EZ Swipe" catcher added below needs to sit
    // above the plain background to catch drags, but that put it - and, after
    // ApplyOrder() reshuffles cards/prev/next/dots on top of it, everything the
    // carousel doesn't own - permanently underneath it, so its Close button stopped
    // receiving clicks. Re-elevating these every time ApplyOrder() runs keeps them
    // clickable regardless of how the carousel's own pieces get reordered.
    readonly List<Transform> chromeButtons = new List<Transform>();
    RectTransform box, swipe;
    Button prev, next;
    Canvas rootCanvas;
    float current, vel, spacing, lastVel, cardH;
    int target = -1;
    bool dragging;

    public static bool Owns(RectTransform rt)
    {
        return instance != null && instance.cards.Contains(rt);
    }

    // ---------------------------------------------------------------- discovery
    public static void EnsureAttached()
    {
        if (instance != null) return;
        var labels = new Transform[Names.Length];
        foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas) continue;
            System.Array.Clear(labels, 0, labels.Length);
            foreach (var t in canvas.GetComponentsInChildren<TMP_Text>(true)) Match(t.text, t.transform, labels);
            foreach (var t in canvas.GetComponentsInChildren<Text>(true)) Match(t.text, t.transform, labels);
            bool allFound = true;
            Transform lca = labels[0];
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) { allFound = false; break; }
                lca = Lca(lca, labels[i]);
            }
            if (!allFound) continue;
            if (lca == null || !(lca is RectTransform)) continue;

            var found = new List<RectTransform>();
            bool ok = true;
            for (int i = 0; i < Names.Length; i++)
            {
                Transform c = labels[i];
                while (c != null && c.parent != lca) c = c.parent;
                var rt = c as RectTransform;
                if (rt == null || found.Contains(rt)) { ok = false; break; }
                found.Add(rt);
            }
            if (!ok) continue;

            var comp = lca.gameObject.AddComponent<EZSkinCarousel>();
            comp.Init(found);
            instance = comp;
            Debug.Log("[EZ] Skin carousel attached to '" + EZ.PathOf(lca) + "'.");
            return;
        }
    }

    static void Match(string text, Transform t, Transform[] labels)
    {
        if (string.IsNullOrEmpty(text)) return;
        string u = text.Trim().ToUpperInvariant();
        for (int i = 0; i < Names.Length; i++)
            if (labels[i] == null && u == Names[i]) labels[i] = t;
    }

    static Transform Lca(Transform a, Transform b)
    {
        if (a == null || b == null) return null;
        var set = new HashSet<Transform>();
        for (Transform t = a; t != null; t = t.parent) set.Add(t);
        for (Transform t = b; t != null; t = t.parent) if (set.Contains(t)) return t;
        return null;
    }

    // ---------------------------------------------------------------- setup
    void Init(List<RectTransform> list)
    {
        box = (RectTransform)transform;
        rootCanvas = GetComponentInParent<Canvas>().rootCanvas;
        foreach (var lg in GetComponents<LayoutGroup>()) lg.enabled = false;
        var csf = GetComponent<ContentSizeFitter>();
        if (csf != null) csf.enabled = false;

        // Snapshot every button already on the panel (Close/Back, page arrows, etc.)
        // before the carousel adds its own swipe catcher/dots/arrows below.
        foreach (var btn in box.GetComponentsInChildren<Button>(true))
            chromeButtons.Add(btn.transform);

        float maxW = 0f;
        int start = 0;
        for (int i = 0; i < list.Count; i++)
        {
            RectTransform rt = list[i];
            Vector2 size = rt.rect.size;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            maxW = Mathf.Max(maxW, size.x);
            cardH = Mathf.Max(cardH, size.y);
            cards.Add(rt);
            baseScales.Add(rt.localScale);
            previews.Add(rt.GetComponentInChildren<SkinPreview3D>(true));

            var cg = rt.GetComponent<CanvasGroup>();
            if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
            groups.Add(cg);

            var catcher = EZ.Img(rt, "EZ Catcher", null, new Color(0f, 0f, 0f, 0f));
            catcher.canvasRenderer.cullTransparentMesh = false;
            catcher.raycastTarget = true;
            EZ.Stretch(catcher.rectTransform);
            EZ.Ignore(catcher.gameObject);
            var handle = catcher.gameObject.AddComponent<EZCarouselHandle>();
            handle.owner = this;
            handle.index = i;
            catchers.Add(catcher);

            if (EZ.LabelOf(rt).Contains("EQUIPPED")) start = i;
        }
        spacing = maxW * 1.06f;

        swipe = EZ.Img(box, "EZ Swipe", null, new Color(0f, 0f, 0f, 0f)).rectTransform;
        var swImg = swipe.GetComponent<Image>();
        swImg.canvasRenderer.cullTransparentMesh = false;
        swImg.raycastTarget = true;
        EZ.Stretch(swipe);
        EZ.Ignore(swipe.gameObject);
        var sh = swipe.gameObject.AddComponent<EZCarouselHandle>();
        sh.owner = this;
        sh.index = -1;

        prev = EZRestyle.MakeButton(box, "SkinPrev", "<", new Vector2(96f, 96f), EZRestyle.Variant.Secondary, () => Focus(target - 1));
        next = EZRestyle.MakeButton(box, "SkinNext", ">", new Vector2(96f, 96f), EZRestyle.Variant.Secondary, () => Focus(target + 1));
        float ax = spacing * 1.62f;
        EZ.Center((RectTransform)prev.transform, new Vector2(96f, 96f), new Vector2(-ax, 0f));
        EZ.Center((RectTransform)next.transform, new Vector2(96f, 96f), new Vector2(ax, 0f));

        for (int i = 0; i < cards.Count; i++)
        {
            var d = EZ.Img(box, "EZ Dot", EZSprites.Disc, EZTheme.Muted);
            EZ.Center(d.rectTransform, new Vector2(16f, 16f),
                new Vector2((i - (cards.Count - 1) * 0.5f) * 32f, -(cardH * 0.62f + 44f)));
            dots.Add(d);
        }

        target = start;
        current = start;
        ApplyOrder();
    }

    void ApplyOrder()
    {
        if (cards.Count == 0) return;
        swipe.SetAsLastSibling();
        var order = new List<int>();
        for (int i = 0; i < cards.Count; i++) order.Add(i);
        order.Sort((a, b) => Mathf.Abs(b - target).CompareTo(Mathf.Abs(a - target)));   // farthest first, focused card last = on top
        foreach (int i in order) cards[i].SetAsLastSibling();
        prev.transform.SetAsLastSibling();
        next.transform.SetAsLastSibling();
        foreach (var d in dots) d.transform.SetAsLastSibling();
        // Always finish on top so a pre-existing Close/Back button never ends up
        // stuck behind the swipe catcher (see the chromeButtons field comment).
        foreach (var t in chromeButtons) if (t != null) t.SetAsLastSibling();
    }

    // ---------------------------------------------------------------- input
    public void Focus(int i)
    {
        int t = Mathf.Clamp(i, 0, cards.Count - 1);
        if (t == target) return;
        target = t;
        ApplyOrder();
    }

    public void BeginDrag() { dragging = true; vel = 0f; lastVel = 0f; }

    public void Drag(float deltaX)
    {
        float d = deltaX / Mathf.Max(0.01f, rootCanvas.scaleFactor);
        current = Mathf.Clamp(current - d / spacing, -0.35f, cards.Count - 0.65f);
        lastVel = Mathf.Lerp(lastVel, d / Mathf.Max(Time.unscaledDeltaTime, 0.001f), 0.5f);
    }

    public void EndDrag()
    {
        dragging = false;
        int t = Mathf.Clamp(Mathf.RoundToInt(current - lastVel / spacing * 0.12f), 0, cards.Count - 1);
        lastVel = 0f;
        if (t != target) { target = t; ApplyOrder(); }
    }

    // ---------------------------------------------------------------- animation
    void Update()
    {
        if (cards.Count == 0) return;
        float dt = Time.unscaledDeltaTime;
        if (!dragging) current = Mathf.SmoothDamp(current, target, ref vel, 0.18f, Mathf.Infinity, dt);

        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] == null) continue;
            float o = i - current, ao = Mathf.Abs(o);
            // Suspend off-screen preview cameras and their animated models.
            float near = Mathf.Clamp01(ao);
            float x = o * spacing;
            // Fade the outer cards away before they reach the navigation arrows.
            float edge = Mathf.Clamp01(2f - ao);
            bool visible = edge > 0f;
            if (previews[i] && previews[i].enabled != visible) previews[i].enabled = visible;
            cards[i].anchoredPosition = new Vector2(x, 0f);
            cards[i].localScale = baseScales[i] * Mathf.Lerp(1.10f, 0.78f, near);
            bool focus = ao < 0.5f;
            groups[i].alpha = edge * Mathf.Lerp(1f, 0.52f, near);
            groups[i].interactable = focus;
            groups[i].blocksRaycasts = visible;
            if (catchers[i].raycastTarget == focus) catchers[i].raycastTarget = !focus;   // neighbours: tap to focus
        }

        prev.interactable = target > 0;
        next.interactable = target < cards.Count - 1;
        for (int i = 0; i < dots.Count; i++)
        {
            float f = 1f - Mathf.Clamp01(Mathf.Abs(i - current));
            dots[i].color = Color.Lerp(EZTheme.WithAlpha(EZTheme.Muted, 0.5f), EZTheme.Accent, f);
            dots[i].rectTransform.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.5f, f);
        }
    }
}

// One non-interactive mesh per tile. Artwork scales with the button, so the
// visible icon and text share a single touch target even on short screens.
public sealed class MatchMenuGlyph : MaskableGraphic
{
    private bool queue, variant, selected;
    private float swap;

    private void Update()
    {
        float target = selected ? 1 : 0;
        if (swap == target) return;
        swap = EZTheme.MotionEnabled ? Mathf.MoveTowards(swap, target, Time.unscaledDeltaTime * 6) : target;
        SetVerticesDirty();
    }

    private static MatchMenuGlyph Attach(Button button)
    {
        var art = button.GetComponentInChildren<MatchMenuGlyph>(true);
        if (art) return art;
        var go = new GameObject("EZ Match artwork", typeof(RectTransform), typeof(CanvasRenderer));
        go.transform.SetParent(button.transform, false);
        art = go.AddComponent<MatchMenuGlyph>();
        art.raycastTarget = false;
        EZ.Stretch(art.rectTransform);
        return art;
    }

    internal static void SetMode(Button button, bool grab, bool active)
    {
        var art = Attach(button);
        var surface = button.transform.Find("EZ Mode surface")?.GetComponent<Image>();
        if (!surface)
        {
            surface = EZ.Img(button.transform, "EZ Mode surface", EZSprites.Rounded, Color.white, true);
            EZ.Stretch(surface.rectTransform, 4, 4, 4, 4);
            surface.transform.SetSiblingIndex(button.transform.Find("Label").GetSiblingIndex());
        }
        surface.color = active ? new Color32(6, 33, 50, 217) : new Color32(10, 16, 35, 194);
        button.GetComponentInChildren<TMP_Text>().color = active ? EZTheme.Accent : EZTheme.Ink;
        art.variant = grab;
        art.selected = active;
        art.SetVerticesDirty();
    }

    internal static void SetQueue(Button button, bool teams, bool searching = false)
    {
        var art = Attach(button);
        art.queue = true;
        art.variant = teams;
        art.selected = searching;
        art.SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float scale = Mathf.Min(r.width / (queue ? 920 : 630), r.height / (queue ? 140 : 275));
        if (scale <= 0) return;
        Vector2 origin = new Vector2(r.xMin + r.width * (queue ? .092f : .215f), r.center.y);
        float right = (r.xMax - origin.x - r.width * .092f) / scale;
        void Vertex(Vector2 point, Color tint) => vh.AddVert(origin + point * scale, tint, Vector2.zero);
        void Line(Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 n = Vector2.Perpendicular(b - a).normalized * (width * .5f);
            int i = vh.currentVertCount;
            Vertex(a - n, tint); Vertex(a + n, tint); Vertex(b + n, tint); Vertex(b - n, tint);
            vh.AddTriangle(i, i+1, i+2); vh.AddTriangle(i+2, i+3, i);
        }
        void Disc(Vector2 center, float radius, Color fill, bool glow = false)
        {
            int i = vh.currentVertCount;
            Vertex(center, fill);
            if (glow) fill.a = 0;
            int steps = radius < 8 ? 12 : 40;
            for (int k = 0; k <= steps; k++)
            {
                float t = k * 2 * Mathf.PI / steps;
                Vertex(center + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * radius, fill);
                if (k > 0) vh.AddTriangle(i, i+k+1, i+k);
            }
        }
        void Arc(Vector2 center, float x, float y, float tilt, float start, float sweep, float width, Color tint)
        {
            var q = Quaternion.Euler(0, 0, tilt);
            int steps = Mathf.CeilToInt(sweep / 6);
            for (int k = 0; k <= steps; k++)
            {
                float t = (start + sweep * k / steps) * Mathf.Deg2Rad;
                var axis = new Vector3(Mathf.Cos(t), Mathf.Sin(t));
                var point = center + (Vector2)(q * new Vector3(axis.x*x, axis.y*y));
                var half = (Vector2)(q * new Vector3(axis.x*y, axis.y*x).normalized) * (width * .5f);
                int i = vh.currentVertCount;
                Vertex(point - half, tint);
                Vertex(point + half, tint);
                if (k == 0) continue;
                vh.AddTriangle(i-2, i, i-1);
                vh.AddTriangle(i-1, i, i+1);
            }
        }

        if (queue)
        {
            var ink = EZTheme.DarkOnAccent;
            void Fighter(float x)
            {
                Disc(new Vector2(x, 14), 12, ink);
                Arc(new Vector2(x, -21), 13, 10, 0, 0, 180, 14, ink);
                Line(new Vector2(x-20, -21), new Vector2(x+20, -21), 6, ink);
            }
            if (variant) { Fighter(-23); Fighter(23); }
            else Fighter(0);
            // Unfold the two arms of the chevron into the cancel cross.
            float mix = Mathf.SmoothStep(0, 1, swap);
            Vector2 Tip(float x, float y) => new Vector2(right + x, y);
            Line(Tip(Mathf.Lerp(-7,-12,mix), Mathf.Lerp(15,12,mix)),
                Tip(Mathf.Lerp(8,12,mix), Mathf.Lerp(-1,-12,mix)), 5, ink);
            Line(Tip(Mathf.Lerp(-7,-12,mix), Mathf.Lerp(-15,-12,mix)),
                Tip(Mathf.Lerp(8,12,mix), Mathf.Lerp(1,12,mix)), 5, ink);
            return;
        }

        Vector2 check = new Vector2(right, 0);
        if (swap < 1) Arc(check, 19, 19, 0, 0, 360, 3, Color.Lerp(EZTheme.Muted, EZTheme.Accent, swap));
        if (swap > 0)
        {
            Disc(check, 21 * EZ.EaseOutCubic(swap), EZTheme.Accent);
            float stroke = Mathf.SmoothStep(0, 1, (swap - .3f) / .7f);
            if (stroke > 0)
            {
                Line(check + new Vector2(-10, 1) * stroke, check + new Vector2(-2, -7) * stroke, 5 * stroke, EZTheme.DarkOnAccent);
                Line(check + new Vector2(-5, -7) * stroke, check + new Vector2(11, 8) * stroke, 5 * stroke, EZTheme.DarkOnAccent);
            }
        }

        var light = variant ? new Color32(177, 139, 255, 255) : new Color32(255, 160, 67, 255);
        Disc(Vector2.zero, 128, EZTheme.WithAlpha(light, .58f), true);
        for (int k = 0; k < 26; k++)
        {
            float a = k * 2.4f;
            Disc(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (76 + k * 17 % 43), 1 + k % 3 * .55f, light);
        }
        if (!variant)
        {
            // A solar core behind tilted, interrupted orbital bands.
            Arc(Vector2.zero, 81, 81, 0, 26, 124, 3, light);
            Arc(Vector2.zero, 81, 81, 0, 206, 124, 3, light);
            Arc(Vector2.zero, 109, 42, 26, 0, 180, 7, EZTheme.Amber);
            Disc(Vector2.zero, 48, light);
            Disc(new Vector2(-5, 6), 43, new Color32(255, 220, 113, 255));
            Disc(new Vector2(-10, 12), 35, Color.white, true);
            Arc(Vector2.zero, 66, 66, 0, 12, 336, 6, EZTheme.Ink);
            Arc(Vector2.zero, 109, 42, 26, 180, 180, 13, EZTheme.Glass);
            Arc(Vector2.zero, 109, 42, 26, 180, 180, 5, EZTheme.Amber);
            Disc(new Vector2(96, 47), 8, Color.white);
            Disc(new Vector2(-96, -47), 7, EZTheme.Amber);
        }
        else
        {
            // A dark aperture, swept by two luminous arcs of lensed light.
            Arc(Vector2.zero, 112, 29, 24, 0, 180, 9, light);
            Disc(Vector2.zero, 64, new Color32(6, 4, 22, 255));
            Arc(Vector2.zero, 63, 63, 0, 0, 360, 13, EZTheme.Violet);
            Arc(Vector2.zero, 60, 60, 0, 16, 278, 5, Color.white);
            Arc(Vector2.zero, 78, 78, 0, 65, 131, 3, light);
            Arc(Vector2.zero, 112, 29, 24, 180, 180, 11, EZTheme.Violet);
            Arc(Vector2.zero, 112, 29, 24, 180, 180, 4, Color.white);
            Disc(new Vector2(98, 33), 12, EZTheme.Accent);
            Disc(new Vector2(98, 33), 6, Color.white);
        }
    }
}
