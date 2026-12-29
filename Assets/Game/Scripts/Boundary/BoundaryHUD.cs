using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(1000)]
public sealed partial class BoundaryHUD : MonoBehaviour
{
    public const float EventBannerWidth = 650f;
    public const float EventBannerHeight = 142f;
    public const int EventTitleFontSize = 29;
    public const int EventCountdownFontSize = 23;
    public const int EventHintFontSize = 15;
    public const float LowHealthPulseThreshold = 20f;
    private const float HealthBarWidth = 540f;
    private const float HealthBarHeight = 18f;
    private const float HealthBarInset = 2f;

    private static readonly Color Deep = new Color(0.025f, 0.008f, 0.05f, 0.94f);
    private static readonly Color Purple = new Color(0.52f, 0.10f, 0.88f, 1f);
    private static readonly Color Cyan = new Color(0.18f, 0.78f, 1f, 1f);
    private static readonly Color Danger = new Color(1f, 0.13f, 0.48f, 1f);
    private static BoundaryHUD activeInstance;

    private Canvas canvas;
    private Text phaseText;
    private Text timerText;
    private Text bannerTitle;
    private Text bannerCountdown;
    private Text bannerHint;
    private Text horizonText;
    private Image phaseFill;
    private Image bannerPanel;
    private Image horizonOverlay;
    private Transform safeAreaRoot;
    private Image healthFill;
    private Image healthTrail;
    private Text healthText;
    private GameObject healthOutline;
    private DamageGradientGraphic damageGradient;
    private SpiderStunGradientGraphic spiderStunGradient;
    private float spiderStunStartedAt;
    private float spiderStunDuration;
    private readonly RectTransform[] healthParticles = new RectTransform[12];
    private readonly Vector2[] healthParticleVelocity = new Vector2[12];
    private readonly float[] healthParticleLife = new float[12];
    private float lastHealthLabel = -1f;
    private float displayedHealth = -1f;
    private float trailingHealth = BoundaryMath.MaximumHealth;
    private float trailCatchupStartsAt;
    private float trailCatchupRate;
    private float damageTintRemaining;
    private AudioSource audioSource;
    private AudioClip phaseCue;
    private AudioClip disasterCue;
    private AudioClip horizonCue;
    private BoundaryMatchController match;
    private BoundaryPlayerState localState;
    private BoundaryPhase previousPhase = BoundaryPhase.Waiting;
    private BoundaryTransition previousTransition = BoundaryTransition.None;
    private BoundaryDisaster previousDisaster = BoundaryDisaster.None;
    private BoundaryKnockoutState previousKnockout = BoundaryKnockoutState.Grounded;
    private int lastEscapeLabel;
    private float escapeTint;

    private void Awake()
    {
        if (activeInstance == null)
            activeInstance = this;
        if (!TryBindAuthoredHierarchy())
            Build();

        EnsureHealthPresentation();
        EnsureSpiderStunPresentation();
        EnsureRuntimeAudio();
    }

    private void OnDestroy()
    {
        if (activeInstance == this)
            activeInstance = null;
        ReleaseRingArt();
        if (phaseCue != null) Destroy(phaseCue);
        if (disasterCue != null) Destroy(disasterCue);
        if (horizonCue != null) Destroy(horizonCue);
    }

    private void Update()
    {
        UpdateSpiderStunPresentation();
        if (match == null)
            match = BoundaryMatchController.Instance;
        if (localState == null)
            localState = FindLocalState();

        UpdateArenaAudio();
        UpdateActionHint();
        UpdateLastSighting();
        bool ready = match != null;
        if (!ready || !localState || !match.Rings.active) HideRiftHeader();
        canvas.enabled = ready;
        if (!ready)
            return;

        bool playground = GameManager.I != null && GameManager.I.IsPlayground;
        GameObject phaseHeader = phaseText.transform.parent.gameObject;
        bool rift = match.Rings.active || (GameManager.I && GameManager.I.RiftMatch);
        bool showHeader = !rift && (!playground || match.StarObjectivesEnabled);
        if (phaseHeader.activeSelf != showHeader)
            phaseHeader.SetActive(showHeader);
        if (rift)
        {
            bannerPanel.gameObject.SetActive(false);
            if (localState && match.Rings.active) UpdateRiftHeader();
        }
        else if (match.StarObjectivesEnabled && localState != null)
            UpdateOverthrowHeader();
        else if (playground)
            bannerPanel.gameObject.SetActive(false);
        else
        {
            UpdatePhaseHeader();
            UpdateBanner();
        }
        UpdateHorizon();
        UpdateHealthPresentation();
        PlayStateCues(playground);
    }

    public static void ShowSpiderStunOverlay(float durationSeconds)
    {
        if (activeInstance != null)
            activeInstance.BeginSpiderStunOverlay(durationSeconds);
    }

    private void BeginSpiderStunOverlay(float durationSeconds)
    {
        if (durationSeconds <= 0f || spiderStunGradient == null)
            return;

        spiderStunStartedAt = Time.unscaledTime;
        spiderStunDuration = durationSeconds;
        spiderStunGradient.SetIntensity(0.88f);
    }

    private void UpdateSpiderStunPresentation()
    {
        if (spiderStunGradient == null || spiderStunDuration <= 0f)
            return;

        float progress = Mathf.Clamp01((Time.unscaledTime - spiderStunStartedAt) / spiderStunDuration);
        spiderStunGradient.SetIntensity(0.88f * (1f - progress));
    }

    private void EnsureSpiderStunPresentation()
    {
        if (canvas == null)
            canvas = GetComponent<Canvas>();
        if (canvas == null)
            return;

        Transform existing = canvas.transform.Find("Spider Stun Vignette");
        if (existing != null)
            spiderStunGradient = existing.GetComponent<SpiderStunGradientGraphic>();
        if (spiderStunGradient == null)
        {
            GameObject overlay = new GameObject("Spider Stun Vignette",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(SpiderStunGradientGraphic));
            overlay.layer = 5;
            overlay.transform.SetParent(canvas.transform, false);
            RectTransform rect = overlay.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            spiderStunGradient = overlay.GetComponent<SpiderStunGradientGraphic>();
        }
        spiderStunGradient.raycastTarget = false;
        spiderStunGradient.GradientWidth = 150f;
        spiderStunGradient.SetIntensity(0f);
        spiderStunGradient.transform.SetAsLastSibling();
    }

    private void Build()
    {
        canvas = GetComponent<Canvas>();
        if (canvas == null)
            canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 250;
        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        RectTransform safeArea = CreateRect(transform, "Safe Area");
        safeAreaRoot = safeArea;
        Stretch(safeArea);
        safeArea.gameObject.AddComponent<SafeAreaFitter>();
        GameExitButton.Create(safeArea);

        Image header = CreateImage(safeArea, "Phase Header", Deep);
        SetRect(header.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(520f, 78f));
        phaseText = CreateText(header.transform, "OUTER RING", 26, TextAnchor.MiddleLeft, Color.white);
        phaseText.name = "Phase Text";
        RectTransform phaseRect = phaseText.rectTransform;
        phaseRect.anchorMin = new Vector2(0f, 0f);
        phaseRect.anchorMax = new Vector2(0.72f, 1f);
        phaseRect.offsetMin = new Vector2(28f, 8f);
        phaseRect.offsetMax = new Vector2(-5f, -8f);
        timerText = CreateText(header.transform, "01:00", 29, TextAnchor.MiddleCenter, Cyan);
        timerText.name = "Timer Text";
        RectTransform timerRect = timerText.rectTransform;
        timerRect.anchorMin = new Vector2(0.72f, 0f);
        timerRect.anchorMax = Vector2.one;
        timerRect.offsetMin = new Vector2(0f, 8f);
        timerRect.offsetMax = new Vector2(-18f, -8f);

        Image progressBackground = CreateImage(header.transform, "Progress Background", new Color(0.12f, 0.04f, 0.18f, 1f));
        progressBackground.rectTransform.anchorMin = new Vector2(0f, 0f);
        progressBackground.rectTransform.anchorMax = new Vector2(1f, 0f);
        progressBackground.rectTransform.pivot = new Vector2(0f, 0f);
        progressBackground.rectTransform.anchoredPosition = Vector2.zero;
        progressBackground.rectTransform.sizeDelta = new Vector2(0f, 6f);
        phaseFill = CreateImage(progressBackground.transform, "Progress", Purple);
        phaseFill.type = Image.Type.Filled;
        phaseFill.fillMethod = Image.FillMethod.Horizontal;
        phaseFill.fillOrigin = 0;
        Stretch(phaseFill.rectTransform);

        bannerPanel = CreateImage(safeArea, "Event Banner", new Color(0.06f, 0.01f, 0.09f, 0.96f));
        SetRect(bannerPanel.rectTransform, new Vector2(0.5f, 0.78f), Vector2.zero,
            new Vector2(EventBannerWidth, EventBannerHeight));
        bannerTitle = CreateText(bannerPanel.transform, string.Empty, EventTitleFontSize,
            TextAnchor.MiddleCenter, Color.white);
        bannerTitle.name = "Banner Title";
        SetRect(bannerTitle.rectTransform, new Vector2(0.5f, 0.73f), Vector2.zero, new Vector2(606f, 46f));
        bannerCountdown = CreateText(bannerPanel.transform, string.Empty, EventCountdownFontSize,
            TextAnchor.MiddleCenter, Danger);
        bannerCountdown.name = "Banner Countdown";
        SetRect(bannerCountdown.rectTransform, new Vector2(0.5f, 0.44f), Vector2.zero, new Vector2(606f, 39f));
        bannerHint = CreateText(bannerPanel.transform, string.Empty, EventHintFontSize,
            TextAnchor.MiddleCenter, new Color(0.82f, 0.72f, 1f));
        bannerHint.name = "Banner Hint";
        SetRect(bannerHint.rectTransform, new Vector2(0.5f, 0.15f), Vector2.zero, new Vector2(600f, 44f));

        horizonOverlay = CreateImage(safeArea, "Event Horizon Distortion", new Color(0.42f, 0.01f, 0.40f, 0f));
        Stretch(horizonOverlay.rectTransform);
        horizonOverlay.raycastTarget = false;
        horizonText = CreateText(horizonOverlay.transform, "EVENT HORIZON\nESCAPE NOW", 54, TextAnchor.MiddleCenter, Color.white);
        horizonText.name = "Horizon Text";
        SetRect(horizonText.rectTransform, new Vector2(0.5f, 0.68f), Vector2.zero, new Vector2(900f, 180f));

        bannerPanel.gameObject.SetActive(false);
        horizonOverlay.gameObject.SetActive(false);
    }

    private bool TryBindAuthoredHierarchy()
    {
        canvas = GetComponent<Canvas>();
        Transform safeArea = transform.Find("Safe Area");
        if (canvas == null || safeArea == null)
            return false;
        safeAreaRoot = safeArea;

        Transform header = safeArea.Find("Phase Header");
        Transform progressBackground = header != null ? header.Find("Progress Background") : null;
        Transform eventBanner = safeArea.Find("Event Banner");
        Transform eventHorizon = safeArea.Find("Event Horizon Distortion");
        if (header == null || progressBackground == null || eventBanner == null || eventHorizon == null)
            return false;

        phaseText = FindText(header, "Phase Text", 0);
        timerText = FindText(header, "Timer Text", 1);
        phaseFill = progressBackground.Find("Progress")?.GetComponent<Image>();
        bannerPanel = eventBanner.GetComponent<Image>();
        bannerTitle = FindText(eventBanner, "Banner Title", 0);
        bannerCountdown = FindText(eventBanner, "Banner Countdown", 1);
        bannerHint = FindText(eventBanner, "Banner Hint", 2);
        horizonOverlay = eventHorizon.GetComponent<Image>();
        horizonText = FindText(eventHorizon, "Horizon Text", 0);

        return phaseText != null && timerText != null && phaseFill != null &&
               bannerPanel != null && bannerTitle != null && bannerCountdown != null &&
               bannerHint != null && horizonOverlay != null && horizonText != null;
    }

    private void EnsureHealthPresentation()
    {
        if (safeAreaRoot == null || healthFill != null)
            return;

        // The bar is deliberately transparent behind its fill. Health loss
        // therefore removes visible bar area instead of revealing a solid UI
        // background on the right.
        Image background = CreateImage(safeAreaRoot, "Health Bar", Color.clear);
        background.raycastTarget = false;
        SetRect(background.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 48f),
            new Vector2(HealthBarWidth, HealthBarHeight));

        healthTrail = CreateImage(background.transform, "Chip Damage", new Color(1f, 0.28f, 0.12f, 1f));
        ConfigureLeftWidthFill(healthTrail);
        healthFill = CreateImage(background.transform, "Health", Color.white);
        ConfigureLeftWidthFill(healthFill);
        healthOutline = CreateHealthOutline(background.transform);
        if (BoundarySkyline.Enabled && !ColiseumMap.Selected)
            BoundaryWorldHealthBar.AddSoulDividers(background.transform, 6f);

        healthText = CreateText(safeAreaRoot, "100.0 / 100", 19, TextAnchor.MiddleRight, Color.white);
        healthText.name = "Health Value";
        SetRect(healthText.rectTransform, new Vector2(0.5f, 0f), new Vector2(205f, 70f), new Vector2(150f, 28f));

        RectTransform particleArea = CreateRect(safeAreaRoot, "Health Damage Particles");
        SetRect(particleArea, new Vector2(0.5f, 0f), new Vector2(0f, 48f),
            new Vector2(HealthBarWidth, 54f));
        for (int index = 0; index < healthParticles.Length; index++)
        {
            Image particle = CreateImage(particleArea, "Particle", Color.white);
            particle.raycastTarget = false;
            RectTransform particleRect = particle.rectTransform;
            particleRect.anchorMin = particleRect.anchorMax = new Vector2(0.5f, 0.5f);
            particleRect.sizeDelta = Vector2.one * 6f;
            particle.gameObject.SetActive(false);
            healthParticles[index] = particleRect;
        }

        GameObject gradientObject = new GameObject("Damage Gradient", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(DamageGradientGraphic));
        gradientObject.layer = 5;
        gradientObject.transform.SetParent(canvas.transform, false);
        gradientObject.transform.SetAsFirstSibling();
        damageGradient = gradientObject.GetComponent<DamageGradientGraphic>();
        damageGradient.raycastTarget = false;
        damageGradient.SetIntensity(0f);
        Stretch(damageGradient.rectTransform);
    }

    private void UpdateHealthPresentation()
    {
        if (localState == null || healthFill == null)
            return;

        float current = localState.CurrentHealth;
        if (displayedHealth < 0f)
        {
            displayedHealth = current;
            trailingHealth = current;
        }

        if (current < displayedHealth - 0.01f)
        {
            bool trailWasCaughtUp = trailingHealth <= displayedHealth + 0.01f;
            trailingHealth = Mathf.Max(trailingHealth, displayedHealth);
            if (trailWasCaughtUp)
                trailCatchupStartsAt = Time.unscaledTime + 0.16f;
            trailCatchupRate = Mathf.Max(12f, (trailingHealth - current) / 0.34f);
            damageTintRemaining = 0.28f;
            SpawnHealthParticles(current / localState.MaximumHealth);
            Cam localCamera = localState.GetComponentInChildren<Cam>(true);
            if (localCamera != null)
                localCamera.RequestDamageShake();
        }

        displayedHealth = current;
        if (Time.unscaledTime >= trailCatchupStartsAt)
            trailingHealth = Mathf.MoveTowards(trailingHealth, current, trailCatchupRate * Time.unscaledDeltaTime);
        else
            trailingHealth = Mathf.Max(trailingHealth, current);

        SetHealthBarWidth(healthFill.rectTransform, localState.Health01);
        SetHealthBarWidth(healthTrail.rectTransform, trailingHealth / localState.MaximumHealth);
        healthFill.gameObject.SetActive(current > 0.01f);
        healthTrail.gameObject.SetActive(trailingHealth > 0.01f);
        healthText.gameObject.SetActive(current > 0.01f);
        healthOutline.SetActive(current > 0.01f);
        if (BoundarySkyline.Enabled)
        {
            if (lastHealthLabel != current)
            {
                healthText.text = ColiseumMap.Selected ? $"{current:0.#} / {localState.MaximumHealth:0} HP" :
                    $"{localState.SoulBars} SOUL   {localState.SoulBarHealth:0.#} / 45";
                lastHealthLabel = current;
            }
            healthFill.color = localState.Health01 <= .30f ? Danger : Cyan;
        }
        else healthText.text = $"{current:0.0} / 100";

        damageTintRemaining = Mathf.Max(0f, damageTintRemaining - Time.unscaledDeltaTime);
        float hitTint = damageTintRemaining > 0f ? 0.15f * (damageTintRemaining / 0.28f) : 0f;
        float damageTint = CalculateDamageGradientIntensity(current, hitTint, Time.unscaledTime);
        damageGradient.SetIntensity(Mathf.Max(escapeTint, Mathf.Max(localState.DeathImpactWeight, damageTint)));

        UpdateHealthParticles();
    }

    // Coordinates run from -1 to 1 on each axis, independently of the phone aspect ratio.
    public static float DamageFalloff(float x, float y)
    {
        float horizontal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, 1f, Mathf.Abs(x)));
        float vertical = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, 1f, Mathf.Abs(y)));
        return 1f - (1f - horizontal) * (1f - vertical);
    }

    public static float CalculateDamageGradientIntensity(float health, float hitIntensity, float time)
    {
        float lowHealthIntensity = health <= LowHealthPulseThreshold
            ? 0.085f + Mathf.Sin(time * 4.5f) * 0.025f
            : 0f;
        return Mathf.Max(lowHealthIntensity, Mathf.Max(0f, hitIntensity));
    }

    private void SpawnHealthParticles(float health01)
    {
        float halfWidth = (HealthBarWidth - HealthBarInset * 2f) * 0.5f;
        float edgeX = Mathf.Lerp(-halfWidth, halfWidth, Mathf.Clamp01(health01));
        int spawned = 0;
        for (int index = 0; index < healthParticles.Length && spawned < 6; index++)
        {
            if (healthParticleLife[index] > 0f)
                continue;

            RectTransform particle = healthParticles[index];
            particle.gameObject.SetActive(true);
            particle.anchoredPosition = new Vector2(edgeX, Random.Range(-8f, 8f));
            healthParticleVelocity[index] = new Vector2(Random.Range(-75f, 75f), Random.Range(55f, 145f));
            healthParticleLife[index] = Random.Range(0.22f, 0.38f);
            particle.sizeDelta = Vector2.one * Random.Range(3f, 7f);
            spawned++;
        }
    }

    private void UpdateHealthParticles()
    {
        float delta = Time.unscaledDeltaTime;
        for (int index = 0; index < healthParticles.Length; index++)
        {
            if (healthParticleLife[index] <= 0f)
                continue;

            healthParticleLife[index] -= delta;
            if (healthParticleLife[index] <= 0f)
            {
                healthParticles[index].gameObject.SetActive(false);
                continue;
            }

            healthParticleVelocity[index].y -= 240f * delta;
            healthParticles[index].anchoredPosition += healthParticleVelocity[index] * delta;
        }
    }

    private static void ConfigureLeftWidthFill(Image image)
    {
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = new Vector2(HealthBarInset, 0f);
        rect.sizeDelta = new Vector2(HealthBarWidth - HealthBarInset * 2f, -HealthBarInset * 2f);
    }

    private static void SetHealthBarWidth(RectTransform rect, float health01)
    {
        float width = (HealthBarWidth - HealthBarInset * 2f) * Mathf.Clamp01(health01);
        rect.sizeDelta = new Vector2(width, -HealthBarInset * 2f);
    }

    private static GameObject CreateHealthOutline(Transform parent)
    {
        GameObject outline = new GameObject("Health Outline", typeof(RectTransform));
        outline.layer = 5;
        outline.transform.SetParent(parent, false);
        RectTransform root = (RectTransform)outline.transform;
        Stretch(root);
        Color gray = new Color(0.45f, 0.45f, 0.45f, 0.9f);
        CreateOutlineEdge(outline.transform, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -1f), Vector2.zero, gray);
        CreateOutlineEdge(outline.transform, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 1f), gray);
        CreateOutlineEdge(outline.transform, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f),
            Vector2.zero, new Vector2(1f, 0f), gray);
        CreateOutlineEdge(outline.transform, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f),
            new Vector2(-1f, 0f), Vector2.zero, gray);
        return outline;
    }

    private static void CreateOutlineEdge(Transform parent, string name, Vector2 anchorMin,
        Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        Image edge = CreateImage(parent, name, color);
        edge.raycastTarget = false;
        RectTransform rect = edge.rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static Text FindText(Transform parent, string authoredName, int fallbackIndex)
    {
        Transform authored = parent.Find(authoredName);
        if (authored != null && authored.TryGetComponent(out Text authoredText))
            return authoredText;

        Text[] texts = parent.GetComponentsInChildren<Text>(true);
        return fallbackIndex >= 0 && fallbackIndex < texts.Length ? texts[fallbackIndex] : null;
    }

    private void EnsureRuntimeAudio()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 0.32f;

        if (!Application.isPlaying)
            return;

        phaseCue = CreateTone("Boundary Phase Pulse", 76f, 0.7f, 0.34f);
        if (!BoundarySkyline.Enabled)
            disasterCue = CreateTone("Boundary Event Alert", 142f, 0.46f, 0.25f);
        horizonCue = CreateTone("Event Horizon Warning", 220f, 0.30f, 0.18f);
    }

#if UNITY_EDITOR
    public void BuildForEditorAuthoring()
    {
        if (!TryBindAuthoredHierarchy())
            Build();
        EnsureRuntimeAudio();
    }
#endif

    private void UpdatePhaseHeader()
    {
        string phaseName;
        switch (match.Phase)
        {
            case BoundaryPhase.OuterRing: phaseName = "PHASE I  •  OUTER RING"; break;
            case BoundaryPhase.MiddleRing: phaseName = "PHASE II  •  MIDDLE RING"; break;
            case BoundaryPhase.InnerRing: phaseName = "PHASE III  •  THE VORTEX"; break;
            default: phaseName = "WAITING FOR FIGHTERS"; break;
        }

        if (BoundarySkyline.Enabled && match.CityAct > 0)
        {
            switch (match.Phase)
            {
                case BoundaryPhase.OuterRing: phaseName = match.SuddenDeath ? "ACT III  •  OUTER RING" :
                    match.CityAct == 2 ? "ACT II  •  OUTER RING" : "ACT I  •  OUTER RING"; break;
                case BoundaryPhase.MiddleRing: phaseName = match.SuddenDeath ? "ACT III  •  MIDDLE RING" :
                    match.CityAct == 2 ? "ACT II  •  MIDDLE RING" : "ACT I  •  MIDDLE RING"; break;
                case BoundaryPhase.InnerRing: phaseName = match.SuddenDeath ? "ACT III  •  INNER RING" : "ACT II  •  INNER RING"; break;
            }
        }
        phaseText.text = phaseName;
        float remaining = match.PhaseTimeRemaining;
        timerText.text = match.Phase == BoundaryPhase.InnerRing
            ? (BoundarySkyline.Enabled && !match.SuddenDeath ? "ESCALATION" : "SUDDEN DEATH")
            : FormatTime(remaining);
        timerText.fontSize = match.Phase == BoundaryPhase.InnerRing ? 20 : 29;

        float fill = 1f;
        if (match.Phase == BoundaryPhase.OuterRing && match.Transition == BoundaryTransition.None)
            fill = Mathf.Clamp01(remaining / (BoundarySkyline.Enabled ? match.PhaseDuration : 60f));
        else if (match.Phase == BoundaryPhase.MiddleRing && match.Transition == BoundaryTransition.None)
            fill = Mathf.Clamp01(remaining / (BoundarySkyline.Enabled ? match.PhaseDuration : 50f));
        else if (match.Transition != BoundaryTransition.None)
            fill = Mathf.Clamp01(match.TransitionRemaining / 7f);
        phaseFill.fillAmount = fill;
        phaseFill.color = match.Phase == BoundaryPhase.InnerRing ? Danger :
            match.Phase == BoundaryPhase.MiddleRing ? Purple : Cyan;
    }

    private void UpdateBanner()
    {
        bool show = false;
        if (match.PhaseBreakFrozen)
        {
            show = true;
            bannerTitle.text = "SOUL BREAK";
            bannerCountdown.text = match.SuddenDeath ? "FINAL BAR  •  SUDDEN DEATH" : "RING CONTRACTED";
            bannerHint.text = match.SuddenDeath ? "Faster cooldowns and Domain charge." : "Brace for the shockwave.";
        }
        else if (match.Transition != BoundaryTransition.None)
        {
            show = true;
            bannerTitle.text = "BOUNDARY COLLAPSE";
            bannerCountdown.text = $"RING CLOSES IN {Mathf.CeilToInt(match.TransitionRemaining)}";
            bannerHint.text = BoundarySkyline.Enabled ? "Move toward the central towers before the ring closes." : "Move inward. The highlighted sections are being torn into the vortex.";
        }
        else if (match.DisasterStage == BoundaryDisasterStage.Warning)
        {
            show = true;
            bannerTitle.text = "BOUNDARY EVENT: " + BoundaryMath.DisasterName(match.Disaster);
            bannerCountdown.text = $"IMPACT IN {Mathf.Max(1, Mathf.CeilToInt(match.DisasterTimeRemaining))}";
            bannerHint.text = BoundaryMath.DisasterHint(match.Disaster);
        }
        else if (match.DisasterStage == BoundaryDisasterStage.Active)
        {
            show = true;
            bannerTitle.text = BoundaryMath.DisasterName(match.Disaster);
            bannerCountdown.text = match.Disaster == BoundaryDisaster.GravitySurge && match.GravitySurgePulse > 0.12f
                ? "KEEP YOUR FOOTING"
                : $"{Mathf.CeilToInt(match.DisasterTimeRemaining)} SECONDS";
            bannerHint.text = BoundaryMath.DisasterHint(match.Disaster);
        }
        else if (match.Phase == BoundaryPhase.InnerRing && match.PhaseElapsed < 4.5f)
        {
            show = true;
            bannerTitle.text = "THE VORTEX";
            bannerCountdown.text = BoundarySkyline.Enabled && !match.SuddenDeath ? "ACT II  •  ESCALATION" : "SUDDEN DEATH";
            bannerHint.text = BoundarySkyline.Enabled ? "Keep a landing in sight. The black hole is below you." : "Stay grounded. Airborne targets are easier to launch into the event horizon.";
        }

        bannerPanel.gameObject.SetActive(show);
        if (show)
        {
            float pulse = 0.90f + Mathf.Sin(Time.unscaledTime * 5f) * 0.04f;
            bannerPanel.rectTransform.localScale = Vector3.one * pulse;
        }
    }

    private void UpdateHorizon()
    {
        escapeTint = 0f;
        bool inHorizon = localState != null && localState.State == BoundaryKnockoutState.EventHorizon;
        bool outOfBounds = localState != null && localState.State == BoundaryKnockoutState.OutOfBounds;
        bool showWarning = (inHorizon || outOfBounds) && !localState.Respawning && localState.CurrentHealth > 0f;
        horizonOverlay.gameObject.SetActive(showWarning);
        if (!showWarning)
        {
            lastEscapeLabel = 0;
            return;
        }

        float progress = localState.EscapeProgress;
        if (BoundarySkyline.IsColiseum)
        {
            // Keep the reticle and touch targets clear. The edge pulse accelerates
            // smoothly from one to two beats per second as the deadline approaches.
            float flash = .5f + .5f * Mathf.Cos(2f * Mathf.PI * (4f * progress + 2f * progress * progress));
            escapeTint = .34f + .23f * progress + .39f * flash;
            horizonOverlay.color = Color.clear;
            int seconds = Mathf.Max(1, Mathf.CeilToInt((1f-progress) * localState.EscapeWindowSeconds));
            int key = inHorizon ? seconds : -seconds;
            if (lastEscapeLabel != key)
            {
                lastEscapeLabel = key;
                horizonText.supportRichText = true;
                horizonText.raycastTarget = false;
                if (!horizonText.TryGetComponent<Outline>(out var outline))
                    outline = horizonText.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.14f, .005f, .012f, .96f);
                outline.effectDistance = new Vector2(2f,-2f);
                string title = inHorizon ? "IN THE VOID" : "OUT OF BOUNDS";
                string action = inHorizon ? "GRAPPLE BACK" : "RETURN TO THE ARENA";
                horizonText.text = $"{title}   {seconds}s\n<size=29>{action}</size>";
            }
            horizonText.color = Color.Lerp(new Color(1f,.27f,.23f),Color.white,flash);
            horizonText.rectTransform.localScale = Vector3.one * (.98f + .045f * flash);
            return;
        }
        float pulse = 0.18f + Mathf.Sin(Time.unscaledTime * 14f) * 0.07f + progress * 0.34f;
        horizonOverlay.color = new Color(0.42f, 0.01f, 0.40f, Mathf.Clamp01(pulse));
        float secondsRemaining = Mathf.CeilToInt(
            (1f - progress) * localState.EscapeWindowSeconds * 10f) / 10f;
        horizonText.text = inHorizon
            ? $"EVENT HORIZON\nESCAPE NOW  •  {secondsRemaining:0.0}s"
            : $"OUT OF BOX\nRETURN NOW  •  {secondsRemaining:0.0}s";
        horizonText.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 10f) * 0.035f);
    }

    private void PlayStateCues(bool playground)
    {
        if (match.Phase != previousPhase || match.Transition != previousTransition)
        {
            if (!playground && (match.Phase != BoundaryPhase.Waiting || match.Transition != BoundaryTransition.None))
                Play(phaseCue, 0.55f);
            if (match.Transition == BoundaryTransition.ClosingOuterRing &&
                previousTransition != BoundaryTransition.ClosingOuterRing)
                SfxManager.PlayOuterRingClosing();
            if (match.Transition != BoundaryTransition.None && match.Transition != previousTransition)
                PlayBoundaryCollapseFeedback();
            previousPhase = match.Phase;
            previousTransition = match.Transition;
        }

        if (match.Disaster != previousDisaster)
        {
            if (match.Disaster != BoundaryDisaster.None)
                Play(disasterCue, 0.42f);
            previousDisaster = match.Disaster;
        }

        BoundaryKnockoutState knockout = localState != null ? localState.State : BoundaryKnockoutState.Grounded;
        if ((knockout == BoundaryKnockoutState.EventHorizon || knockout == BoundaryKnockoutState.OutOfBounds) &&
            previousKnockout != knockout)
        {
            if (knockout == BoundaryKnockoutState.EventHorizon) Play(horizonCue, .52f);
            else SfxManager.Cue(Fx.Bounds, .56f);
        }
        if ((previousKnockout == BoundaryKnockoutState.EventHorizon || previousKnockout == BoundaryKnockoutState.OutOfBounds)
            && knockout == BoundaryKnockoutState.Grounded && localState && !localState.Respawning)
            SfxManager.Cue(Fx.Safe);
        previousKnockout = knockout;
    }

    private void PlayBoundaryCollapseFeedback()
    {
        if (localState == null || !localState.isOwner)
            return;

#if UNITY_IOS && !UNITY_EDITOR
        Handheld.Vibrate();
#endif

        Cam localCamera = localState.GetComponentInChildren<Cam>(true);
        localCamera?.RequestBoundaryCollapseShake();
    }

    private void Play(AudioClip clip, float volume)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip, volume);
    }

    private static BoundaryPlayerState FindLocalState()
    {
        BoundaryPlayerState[] states = FindObjectsByType<BoundaryPlayerState>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (BoundaryPlayerState state in states)
        {
            if (state != null && state.isOwner && !state.IsCpu)
                return state;
        }
        return null;
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{total / 60:00}:{total % 60:00}";
    }

    private static AudioClip CreateTone(string name, float frequency, float duration, float decay)
    {
        const int sampleRate = 44100;
        int samples = Mathf.CeilToInt(duration * sampleRate);
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float envelope = Mathf.Exp(-t / Mathf.Max(0.05f, decay));
            data[i] = (Mathf.Sin(Mathf.PI * 2f * frequency * t) * 0.72f +
                       Mathf.Sin(Mathf.PI * 2f * frequency * 0.5f * t) * 0.28f) * envelope;
        }
        AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    public static bool TryObjectiveEdge(Vector3 viewport, Vector2 safeSize, Vector2 viewportSize, float inset,
        out Vector2 direction, out Vector2 position)
    {
        direction = position = Vector2.zero;
        if (safeSize.x <= 0f || safeSize.y <= 0f || viewportSize.x <= 0f || viewportSize.y <= 0f)
            return false;
        if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
            return false;

        direction = Vector2.Scale(new Vector2(viewport.x - .5f, viewport.y - .5f), viewportSize);
        if (viewport.z < 0f) direction = -direction;
        direction = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.down;
        Vector2 bounds = Vector2.Max(Vector2.one, safeSize * .5f - Vector2.one * inset);
        float scale = Mathf.Max(Mathf.Abs(direction.x) / bounds.x, Mathf.Abs(direction.y) / bounds.y);
        position = direction / scale;
        return true;
    }

    private static RectTransform CreateRect(Transform parent, string name)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.layer = 5;
        obj.transform.SetParent(parent, false);
        return (RectTransform)obj.transform;
    }

    private static Image CreateImage(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = 5;
        obj.transform.SetParent(parent, false);
        Image image = obj.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static Text CreateText(Transform parent, string value, int size, TextAnchor alignment, Color color)
    {
        GameObject obj = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.layer = 5;
        obj.transform.SetParent(parent, false);
        Text text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static void SetRect(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = Vector2.one * -inset;
    }
}

internal sealed class DamageGradientGraphic : RawImage
{
    private static Texture2D gradient;

    public void SetIntensity(float value)
    {
        if (gradient == null)
        {
            const int size = 128;
            gradient = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Damage falloff", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float weight = BoundaryHUD.DamageFalloff(2f * x / (size - 1) - 1f, 2f * y / (size - 1) - 1f);
                Color tint = Color.Lerp(new Color(1f, .16f, .12f), new Color(.74f, .01f, .015f), weight);
                tint.a = weight;
                gradient.SetPixel(x, y, tint);
            }
            gradient.Apply(false, true);
        }
        texture = gradient;
        color = new Color(1, 1, 1, Mathf.Clamp01(value));
    }
}

internal sealed class SpiderStunGradientGraphic : MaskableGraphic
{
    private static readonly Color VignetteBlack = new Color(0f, 0f, 0.012f, 1f);
    private float gradientWidth = 150f;
    private float intensity;

    public float GradientWidth
    {
        get => gradientWidth;
        set
        {
            gradientWidth = Mathf.Max(0f, value);
            SetVerticesDirty();
        }
    }

    public void SetIntensity(float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(intensity, value))
            return;
        intensity = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();
        if (intensity <= 0f)
            return;

        Rect outer = rectTransform.rect;
        float inset = Mathf.Min(gradientWidth, Mathf.Min(outer.width, outer.height) * 0.5f);
        Rect inner = new Rect(outer.xMin + inset, outer.yMin + inset,
            Mathf.Max(0f, outer.width - inset * 2f), Mathf.Max(0f, outer.height - inset * 2f));
        Color outerColor = VignetteBlack;
        outerColor.a = intensity;
        Color innerColor = VignetteBlack;
        innerColor.a = intensity * 0.025f;

        AddVertex(vertexHelper, new Vector2(outer.xMin, outer.yMax), outerColor);
        AddVertex(vertexHelper, new Vector2(outer.xMax, outer.yMax), outerColor);
        AddVertex(vertexHelper, new Vector2(outer.xMax, outer.yMin), outerColor);
        AddVertex(vertexHelper, new Vector2(outer.xMin, outer.yMin), outerColor);
        AddVertex(vertexHelper, new Vector2(inner.xMin, inner.yMax), innerColor);
        AddVertex(vertexHelper, new Vector2(inner.xMax, inner.yMax), innerColor);
        AddVertex(vertexHelper, new Vector2(inner.xMax, inner.yMin), innerColor);
        AddVertex(vertexHelper, new Vector2(inner.xMin, inner.yMin), innerColor);

        AddQuad(vertexHelper, 0, 1, 5, 4);
        AddQuad(vertexHelper, 1, 2, 6, 5);
        AddQuad(vertexHelper, 2, 3, 7, 6);
        AddQuad(vertexHelper, 3, 0, 4, 7);
    }

    private static void AddVertex(VertexHelper vertexHelper, Vector2 position, Color color)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = color;
        vertexHelper.AddVert(vertex);
    }

    private static void AddQuad(VertexHelper vertexHelper, int outerA, int outerB, int innerB, int innerA)
    {
        vertexHelper.AddTriangle(outerA, outerB, innerB);
        vertexHelper.AddTriangle(outerA, innerB, innerA);
    }
}
