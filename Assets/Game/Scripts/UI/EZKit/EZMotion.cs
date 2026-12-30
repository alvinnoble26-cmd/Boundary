// ============================================================================
// ENTROPY ZERO UI KIT  (4 of 5)  EZMotion.cs
//   EZPanelFX     - every panel: fade + rise, children cascade in 50 ms apart,
//                   title letter-spacing tightens; hides menu pages that sit under
//                   full-screen overlays (Skins, Practice, Ability Info...).
//   EZButtonFX    - hover 1.04x, press 0.95x, glow, breathing pulse on primary buttons.
//   EZLogoFX      - ENTROPY / ZERO intro (tracking + fade), idle float, rare glitch.
//   EZTogglePill  - replaces the tiny checkmark with an animated pill switch.
// All motion uses unscaled time and respects EZTheme.MotionEnabled.
// ============================================================================
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class EZPanelFX : MonoBehaviour
{
    struct Item
    {
        public RectTransform rt;
        public CanvasGroup cg;
        public Vector2 rest;
        public bool move;
    }

    public static int OverlayCount;

    CanvasGroup group;
    bool isFlow, isOverlay, counted;
    float enterAlpha = 1f, sup = 1f;
    readonly List<Item> items = new List<Item>();
    TMP_Text title;
    float titleSpacing;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
    }

    void Classify()
    {
        isFlow = EZLayouts.IsFlow(name);
        Canvas main = EZRunner.Main;
        Canvas own = GetComponentInParent<Canvas>();
        bool secondary = main != null && own != null && own.rootCanvas != main;
        string u = name.ToUpperInvariant();
        bool keyword = u.Contains("SKIN") || u.Contains("OTHERINFO") || u.Contains("OTHER INFO") ||
                       u.Contains("ABILITY INFORMATION") || u.Contains("CONTROLLAYOUT") || u.Contains("PRACTICE");
        isOverlay = !isFlow && transform.childCount >= 2 && GetComponent<Button>() == null && (secondary || keyword);
    }

    void OnEnable()
    {
        Classify();
        if (isOverlay && !counted) { OverlayCount++; counted = true; }
        StartCoroutine(Enter());
    }

    void OnDisable()
    {
        if (counted) { OverlayCount = Mathf.Max(0, OverlayCount - 1); counted = false; }
        Restore();
    }

    void LateUpdate()
    {
        float targetSup = (isFlow && OverlayCount > 0) ? 0f : 1f;
        sup = Mathf.MoveTowards(sup, targetSup, Time.unscaledDeltaTime * 6f);
        group.alpha = enterAlpha * sup;
        group.blocksRaycasts = sup > 0.5f;
    }

    void Restore()
    {
        for (int i = 0; i < items.Count; i++)
        {
            Item it = items[i];
            if (it.rt == null) continue;
            if (it.cg != null) it.cg.alpha = 1f;
            if (it.move) it.rt.anchoredPosition = it.rest;
        }
        items.Clear();
        if (title != null) title.characterSpacing = titleSpacing;
        title = null;
        enterAlpha = 1f;
    }

    IEnumerator Enter()
    {
        enterAlpha = 0f;
        yield return null;                                   // let the owner script finish its own OnEnable/Start work
        var rt = transform as RectTransform;
        Canvas.ForceUpdateCanvases();
        if (rt != null) EZLayouts.Apply(rt);
        Canvas c = GetComponentInParent<Canvas>();
        if (c != null) EZRestyle.All(c.rootCanvas);
        yield return null;
        Canvas.ForceUpdateCanvases();
        Collect();

        if (!EZTheme.MotionEnabled || items.Count == 0)
        {
            enterAlpha = 1f;
            yield break;
        }

        for (int i = 0; i < items.Count; i++)
        {
            Item it = items[i];
            if (it.cg != null) it.cg.alpha = 0f;
            if (it.move) it.rt.anchoredPosition = it.rest + new Vector2(0f, -32f);
        }
        if (title != null) title.characterSpacing = titleSpacing + 26f;

        float t0 = Time.unscaledTime;
        while (true)
        {
            float e = Time.unscaledTime - t0;
            enterAlpha = Mathf.Clamp01(e / 0.16f);
            bool done = true;
            for (int i = 0; i < items.Count; i++)
            {
                Item it = items[i];
                if (it.rt == null) continue;
                if (EZSkinCarousel.Owns(it.rt)) continue;    // the carousel positions those itself
                float local = (e - Mathf.Min(i * 0.05f, 0.45f)) / 0.38f;
                float k = EZ.EaseOutCubic(local);
                if (it.cg != null) it.cg.alpha = k;
                if (it.move) it.rt.anchoredPosition = it.rest + new Vector2(0f, -32f * (1f - k));
                if (local < 1f) done = false;
            }
            if (title != null)
                title.characterSpacing = Mathf.Lerp(titleSpacing + 26f, titleSpacing, EZ.EaseOutCubic(e / 0.8f));
            if (done && e > 0.3f) break;
            yield return null;
        }
        for (int i = 0; i < items.Count; i++)
        {
            Item it = items[i];
            if (it.rt == null) continue;
            if (it.cg != null) it.cg.alpha = 1f;
            if (it.move) it.rt.anchoredPosition = it.rest;
        }
        if (title != null) title.characterSpacing = titleSpacing;
        enterAlpha = 1f;
    }

    void Collect()
    {
        items.Clear();
        var panel = transform as RectTransform;
        if (panel == null) return;
        bool hasLayout = panel.GetComponent<LayoutGroup>() != null;
        foreach (Transform ch in transform)
        {
            var rt = ch as RectTransform;
            if (rt == null || !rt.gameObject.activeSelf) continue;
            if (rt.GetComponentInChildren<EZCarouselHandle>(true) != null) continue;   // skin cards
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
            bool pointAnchored = rt.anchorMin == rt.anchorMax;
            items.Add(new Item { rt = rt, cg = cg, rest = rt.anchoredPosition, move = pointAnchored && !hasLayout });
        }

        // title = largest non-button text near the top
        title = null;
        float best = 0f;
        foreach (var t in GetComponentsInChildren<TMP_Text>(false))
        {
            if (EZ.IsEZ(t.transform) || t.GetComponentInParent<Selectable>() != null) continue;
            if (t.fontSize > best) { best = t.fontSize; title = t; }
        }
        if (title != null && best < 40f) title = null;
        if (title != null) titleSpacing = title.characterSpacing;
    }
}

public sealed class EZButtonFX : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    bool primary, hover, down, wasInteractable = true, selected;
    Image fill, border, glow;
    Color fillCol, hoverCol, borderCol;
    Button btn;
    Vector3 baseScale = Vector3.one;
    float k = 1f, phase, squeeze;

    public void Configure(bool isPrimary, Image fillImg, Image borderImg, Image glowImg, Color fillC, Color hoverC, Color borderC)
    {
        primary = isPrimary;
        fill = fillImg;
        border = borderImg;
        glow = glowImg;
        fillCol = fillC;
        hoverCol = hoverC;
        borderCol = borderC;
    }

    /// <summary>Gives the button a persistent "selected" look (bright border + glow + tinted
    /// fill) that survives this component's own per-frame hover/press animation. Safe to call
    /// every frame; only reacts to changes.</summary>
    public void SetSelected(bool value) { selected = value; }

    void Awake()
    {
        btn = GetComponent<Button>();
        baseScale = transform.localScale;
        phase = Random.value * 6.28f;
    }

    void OnEnable()
    {
        hover = down = false;
        k = 1f;
        squeeze = 0;
        transform.localScale = baseScale;
    }

    void OnDisable() { transform.localScale = baseScale; }

    public void OnPointerEnter(PointerEventData e) { hover = true; }
    public void OnPointerExit(PointerEventData e) { hover = false; down = false; }
    public void OnPointerDown(PointerEventData e) { down = true; }
    public void OnPointerUp(PointerEventData e) { down = false; }

    void SetVisualAlpha(float a)
    {
        foreach (var g in GetComponentsInChildren<Graphic>(true)) g.canvasRenderer.SetAlpha(a);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;
        bool interact = btn == null || btn.IsInteractable();
        if (interact != wasInteractable)
        {
            wasInteractable = interact;
            SetVisualAlpha(interact ? 1f : 0.4f);
        }

        float target = !interact ? 1f : down ? 0.95f : hover ? 1.04f : 1f;
        k = Mathf.Lerp(k, target, 1f - Mathf.Exp(-18f * dt));
        float breathe = (primary && interact && EZTheme.MotionEnabled) ? 1f + 0.012f * Mathf.Sin(t * 2.4f + phase) : 1f;
        squeeze = EZTheme.MotionEnabled ? Mathf.Lerp(squeeze, down && interact ? .05f : 0, 1 - Mathf.Exp(-26 * dt)) : 0;
        transform.localScale = Vector3.Scale(baseScale, new Vector3(1 + squeeze, 1 - squeeze, 1)) * (k * breathe);

        if (glow != null)
        {
            float ga = !interact ? 0f : selected ? 0.55f : primary ? 0.42f + 0.22f * Mathf.Sin(t * 2.4f + phase) : (hover || down ? 0.5f : 0f);
            Color gc = glow.color;
            gc.a = Mathf.Lerp(gc.a, ga, 1f - Mathf.Exp(-10f * dt));
            glow.color = gc;
        }
        if (border != null)
        {
            Color targetBorder = selected ? EZTheme.Accent : borderCol;
            float targetA = selected ? 1f : (hover || down ? 1f : borderCol.a);
            Color bc = border.color;
            bc = Color.Lerp(bc, targetBorder, 1f - Mathf.Exp(-12f * dt));
            bc.a = Mathf.Lerp(border.color.a, targetA, 1f - Mathf.Exp(-12f * dt));
            border.color = bc;
        }
        if (fill != null)
        {
            Color targetFill = selected ? EZTheme.WithAlpha(EZTheme.Accent, 0.30f) : (hover || down ? hoverCol : fillCol);
            fill.color = Color.Lerp(fill.color, targetFill, 1f - Mathf.Exp(-14f * dt));
        }
    }
}

public sealed class EZLogoFX : MonoBehaviour
{
    public TMP_Text entropy, zero, tagline;
    RectTransform rt;
    float t0, nextGlitch, glitchUntil, lastBob;
    bool introDone;

    void Awake() { rt = transform as RectTransform; }

    void OnEnable()
    {
        t0 = Time.unscaledTime;
        nextGlitch = t0 + Random.Range(6f, 10f);
        glitchUntil = 0f;
        lastBob = 0f;
        introDone = !EZTheme.MotionEnabled;
        if (introDone) ApplyFinal();
    }

    void OnDisable() { lastBob = 0f; }

    static void SetAlpha(TMP_Text t, float a)
    {
        if (t == null) return;
        Color c = t.color;
        c.a = Mathf.Clamp01(a);
        t.color = c;
    }

    void ApplyFinal()
    {
        if (entropy == null) return;
        entropy.characterSpacing = 16f; SetAlpha(entropy, 1f);
        zero.characterSpacing = 46f; SetAlpha(zero, 1f);
        SetAlpha(tagline, 1f);
    }

    void Update()
    {
        if (entropy == null || zero == null) return;
        float now = Time.unscaledTime;
        float e = now - t0;

        if (!introDone)
        {
            float k1 = EZ.EaseOutCubic(e / 1.1f);
            float k2 = EZ.EaseOutCubic((e - 0.2f) / 1.1f);
            float k3 = EZ.EaseOutCubic((e - 0.5f) / 0.8f);
            entropy.characterSpacing = Mathf.Lerp(40f, 16f, k1); SetAlpha(entropy, k1);
            zero.characterSpacing = Mathf.Lerp(80f, 46f, k2); SetAlpha(zero, k2);
            SetAlpha(tagline, k3);
            if (e > 1.6f) { introDone = true; ApplyFinal(); }
        }

        if (!EZTheme.MotionEnabled || e < 1.2f || rt == null) return;

        float bob = Mathf.Sin(now * 0.9f) * 5f;                      // idle float (delta-applied so it never fights layout)
        rt.anchoredPosition += new Vector2(0f, bob - lastBob);
        lastBob = bob;

        if (now >= nextGlitch)
        {
            glitchUntil = now + 0.12f;
            nextGlitch = now + Random.Range(8f, 15f);
        }
        bool glitch = now < glitchUntil;
        var zr = zero.rectTransform;
        zr.anchoredPosition = new Vector2(glitch ? Random.Range(-9f, 9f) : 0f, zr.anchoredPosition.y);
        SetAlpha(entropy, glitch ? 0.55f : 1f);
    }
}

public sealed class EZTogglePill : MonoBehaviour
{
    Image track, knob;
    float pos;
    bool built;
    System.Func<bool> isOn = () => SettingsMenu.ScreenShakeEnabled;

    public void Build(Button button)
    {
        Build(button, null);
    }

    /// <summary>Builds the pill bound to a preference; null keeps the screen shake binding.</summary>
    public void Build(Button button, System.Func<bool> binding)
    {
        if (binding != null) isOn = binding;
        if (built) return;
        built = true;

        track = EZ.Img(button.transform, "EZ Pill", EZSprites.Rounded, new Color(1f, 1f, 1f, 0.16f), true);
        var tr = track.rectTransform;
        tr.anchorMin = tr.anchorMax = new Vector2(1f, 0.5f);
        tr.pivot = new Vector2(1f, 0.5f);
        tr.sizeDelta = new Vector2(96f, 48f);
        tr.anchoredPosition = new Vector2(-28f, 0f);
        EZ.Ignore(track.gameObject);

        knob = EZ.Img(track.transform, "EZ Knob", EZSprites.Disc, EZTheme.Ink);
        EZ.Center(knob.rectTransform, new Vector2(36f, 36f), new Vector2(-24f, 0f));
        pos = isOn() ? 1f : 0f;
        knob.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-24f, 24f, pos), 0f);
    }

    void Update()
    {
        if (track == null || knob == null) return;
        bool on = isOn();
        float target = on ? 1 : 0;
        pos = EZTheme.MotionEnabled ? Mathf.Lerp(pos, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime)) : target;
        float stretch = .22f * Mathf.Sin(Mathf.PI * pos) - .08f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Abs(target - pos) * 8));
        knob.rectTransform.localScale = new Vector3(1 + stretch, 1 - stretch, 1);
        knob.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-24f, 24f, pos), 0f);
        track.color = Color.Lerp(new Color(1f, 1f, 1f, 0.16f), EZTheme.WithAlpha(EZTheme.Accent, 0.85f), pos);
    }
}

// Only the rendered vertices move. The label, hit area and value exposed to
// accessibility and input code always belong to the current state.
public sealed class EZTextRoll : MonoBehaviour
{
    TMP_Text label, previous;
    string destination;
    float start, direction;
    bool digits;

    public static void Set(TMP_Text text, string value, bool numbers = false, bool decreasing = false)
    {
        if (!text || text.text == value) return;
        string old = text.text;
        text.text = value;
        var roll = text.GetComponent<EZTextRoll>();
        if (roll) roll.enabled = false;
        if (!Application.isPlaying || !EZTheme.MotionEnabled || !text.isActiveAndEnabled ||
            string.IsNullOrEmpty(value) || string.IsNullOrEmpty(old)) return;
        if (!roll) roll = text.gameObject.AddComponent<EZTextRoll>();
        roll.label = text;
        roll.destination = value;
        roll.digits = numbers;
        roll.direction = decreasing ? -1 : 1;
        roll.start = Time.unscaledTime;
        if (!roll.previous)
        {
            roll.previous = EZ.Txt(text.transform, "EZ Outgoing", "", text.fontSize, text.color, text.alignment, false);
            EZ.Stretch(roll.previous.rectTransform);
            EZ.Ignore(roll.previous.gameObject);
        }
        var copy = roll.previous;
        copy.gameObject.SetActive(true);
        copy.font = text.font;
        copy.fontSharedMaterial = text.fontSharedMaterial;
        copy.fontStyle = text.fontStyle;
        copy.characterSpacing = text.characterSpacing;
        copy.fontSize = text.fontSize;
        copy.enableAutoSizing = text.enableAutoSizing;
        copy.fontSizeMin = text.fontSizeMin;
        copy.fontSizeMax = text.fontSizeMax;
        copy.margin = text.margin;
        copy.alignment = text.alignment;
        copy.textWrappingMode = text.textWrappingMode;
        copy.color = text.color;
        copy.text = old;
        roll.enabled = true;
        text.OnPreRenderText += roll.Incoming;
        copy.OnPreRenderText += roll.Outgoing;
    }

    void Incoming(TMP_TextInfo info) => Move(info, false);
    void Outgoing(TMP_TextInfo info) => Move(info, true);

    void Move(TMP_TextInfo info, bool outgoing)
    {
        float elapsed = Time.unscaledTime - start;
        // A result may include other numbers after the Shards amount (e.g. the daily limit).
        int end = digits ? info.textComponent.text.IndexOf(" Shards", System.StringComparison.Ordinal) : -1;
        int place = 0;
        for (int i = info.characterCount - 1; i >= 0; i--)
        {
            var c = info.characterInfo[i];
            if (!c.isVisible) continue;
            bool rolling = digits && (end < 0 || c.index < end) && char.IsDigit(c.character);
            float delay = rolling ? Mathf.Min(place++, 6) * .032f : 0f;
            float t = Mathf.SmoothStep(0, 1, (elapsed - delay) / (digits ? .32f : .18f));
            float offset = (outgoing ? t : t - 1) * direction * c.pointSize * (rolling ? .85f : digits ? 0 : .42f);
            var mesh = info.meshInfo[c.materialReferenceIndex];
            for (int j = c.vertexIndex; j < c.vertexIndex + 4; j++)
            {
                mesh.vertices[j].y += offset;
                mesh.colors32[j].a = (byte)(mesh.colors32[j].a * (outgoing ? 1 - t : t));
            }
        }
    }

    void Update()
    {
        if (!label || !label.isActiveAndEnabled || label.text != destination || !EZTheme.MotionEnabled ||
            Time.unscaledTime - start >= (digits ? .52f : .18f))
        {
            enabled = false;
            return;
        }
        // TMP skips geometry generation when only the Canvas is dirty.
        label.havePropertiesChanged = true;
        previous.havePropertiesChanged = true;
    }

    void OnDisable()
    {
        if (label) { label.OnPreRenderText -= Incoming; label.havePropertiesChanged = true; }
        if (previous) { previous.OnPreRenderText -= Outgoing; previous.gameObject.SetActive(false); }
    }
}

public sealed class EZEdgeGlow : MonoBehaviour
{
    readonly Image[] lights = new Image[4];

    void OnDisable() { if (pulse && Application.isPlaying) Destroy(gameObject); }
    float started;
    bool pulse;

    public static EZEdgeGlow Show(Transform parent, Color tint, bool once = false)
    {
        if (!Application.isPlaying || !parent || !EZTheme.MotionEnabled || !SettingsMenu.ScreenFlashesEnabled) return null;
        var go = new GameObject("EZ Edge light", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        EZ.Stretch((RectTransform)go.transform);
        EZ.Ignore(go);
        var glow = go.AddComponent<EZEdgeGlow>();
        glow.pulse = once;
        glow.started = Time.unscaledTime;
        for (int i = 0; i < 4; i++)
        {
            var image = glow.lights[i] = EZ.Img(go.transform, "EZ Light", EZSprites.SoftGlow, tint);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(i == 1 ? 1 : i == 3 ? 0 : .5f, i == 0 ? 1 : i == 2 ? 0 : .5f);
            rect.sizeDelta = i % 2 == 0 ? new Vector2(1300, 310) : new Vector2(340, 950);
        }
        glow.Update();
        return glow;
    }

    void Update()
    {
        float age = Time.unscaledTime - started;
        if (!EZTheme.MotionEnabled || (pulse && age >= 1.35f))
        {
            Destroy(gameObject);
            return;
        }
        Vector2 size = ((RectTransform)transform).rect.size;
        for (int i = 0; i < 4; i++)
        {
            float phase = age * 1.85f - i * Mathf.PI * .5f;
            float pos = .42f * Mathf.Sin(phase) * (i < 2 ? 1 : -1);
            lights[i].rectTransform.anchoredPosition = i % 2 == 0 ? new Vector2(size.x * pos, 0) : new Vector2(0, -size.y * pos);
            lights[i].canvasRenderer.SetAlpha(pulse ? .72f * Mathf.Sin(age * Mathf.PI / 1.35f) : .28f + .21f * Mathf.Cos(phase));
        }
    }
}

// A short entrance on an independent child avoids changing scroll positions
// or the scale owned by a button's press feedback.
public sealed class EZCascade : MonoBehaviour
{
    CanvasGroup group;
    float start;

    public static void Reveal(RectTransform item, int index)
    {
        if (!Application.isPlaying || !EZTheme.MotionEnabled || !item || !item.gameObject.activeInHierarchy) return;
        var fx = item.GetComponent<EZCascade>();
        if (!fx) fx = item.gameObject.AddComponent<EZCascade>();
        fx.group = item.GetComponent<CanvasGroup>();
        if (!fx.group) fx.group = item.gameObject.AddComponent<CanvasGroup>();
        fx.start = Time.unscaledTime + Mathf.Min(index, 6) * .04f;
        fx.group.alpha = 0;
        fx.enabled = true;
    }

    void Update()
    {
        group.alpha = EZ.EaseOutCubic(Mathf.Clamp01((Time.unscaledTime - start) / .2f));
        if (group.alpha >= 1 || !EZTheme.MotionEnabled) enabled = false;
    }

    void OnDisable() { if (group) group.alpha = 1; }
}

// Animate only the owner HUD sigil, never the touch sector or its hit area.
public sealed class EZReadyPop : MonoBehaviour
{
    float start;

    public void Play()
    {
        if (!EZTheme.MotionEnabled || !gameObject.activeInHierarchy) return;
        start = Time.unscaledTime;
        enabled = true;
    }

    void Update()
    {
        float t = Mathf.Clamp01((Time.unscaledTime - start) / .22f);
        if (t >= 1 || !EZTheme.MotionEnabled) { enabled = false; return; }
        float bounce = Mathf.Sin(Mathf.PI * t);
        transform.localScale = new Vector3(1 + .08f * bounce, 1 + .17f * bounce, 1);
    }

    void OnDisable() => transform.localScale = Vector3.one;
}
