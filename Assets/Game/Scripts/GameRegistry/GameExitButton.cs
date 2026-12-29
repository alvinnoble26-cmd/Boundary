using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class GameExitButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ICancelHandler
{
    public const float HoldDuration = 1.5f;

    private static readonly Color IdleColor = new Color(0.20f, 0.68f, 0.96f, 0.98f);
    private static readonly Color ArmedColor = new Color(0.08f, 0.38f, 0.66f, 0.98f);
    private static readonly Color IdleLabelColor = new Color(0.015f, 0.045f, 0.08f, 1f);
    private static readonly Color HoldGradientColor = new Color(0.008f, 0.02f, 0.045f, 0.92f);

    private enum ExitState
    {
        Idle,
        Armed,
        Leaving
    }

    private ExitState state;
    private Image background;
    private Text label;
    private GameExitHoldGradientGraphic holdGradient;
    private bool pointerInside;
    private bool holding;
    private int holdingPointerId = int.MinValue;
    private float holdElapsed;

    private void Awake()
    {
        // The Game HUD is scene-authored. These references used to be assigned
        // only when the button was constructed at runtime, so they are null
        // after loading the saved scene on device or in the Editor.
        background = GetComponent<Image>();
        label = GetComponentInChildren<Text>(true);
        if (background != null)
        {
            background.raycastTarget = true;
            background.color = state == ExitState.Armed ? ArmedColor : IdleColor;
        }
        if (label != null)
            label.color = state == ExitState.Armed ? Color.white : IdleLabelColor;
        ApplyTopLeftLayout();
    }

    private void Start()
    {
        EnsureHoldGradient();
    }

    public static void Create(Transform safeArea)
    {
        if (safeArea == null || Application.isBatchMode ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;

        GameObject buttonObject = new GameObject(
            "Game Exit Button",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(GameExitButton));
        buttonObject.layer = 5;
        buttonObject.transform.SetParent(safeArea, false);

        GameExitButton exitButton = buttonObject.GetComponent<GameExitButton>();
        exitButton.ApplyTopLeftLayout();

        exitButton.background = buttonObject.GetComponent<Image>();
        exitButton.background.color = IdleColor;

        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelObject.layer = 5;
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = (RectTransform)labelObject.transform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        exitButton.label = labelObject.GetComponent<Text>();
        exitButton.label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        exitButton.label.fontStyle = FontStyle.Bold;
        exitButton.label.fontSize = 38;
        exitButton.label.alignment = TextAnchor.MiddleCenter;
        exitButton.label.color = IdleLabelColor;
        exitButton.label.raycastTarget = false;
        exitButton.label.text = "X";
    }

    private void EnsureHoldGradient()
    {
        if (holdGradient != null || Application.isBatchMode ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
            return;

        Transform existing = canvas.transform.Find("Exit Hold Gradient");
        if (existing != null)
        {
            holdGradient = existing.GetComponent<GameExitHoldGradientGraphic>();
        }
        else
        {
            GameObject overlay = new GameObject("Exit Hold Gradient",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(GameExitHoldGradientGraphic));
            overlay.layer = canvas.gameObject.layer;
            overlay.transform.SetParent(canvas.transform, false);
            RectTransform rect = (RectTransform)overlay.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            holdGradient = overlay.GetComponent<GameExitHoldGradientGraphic>();
            holdGradient.color = HoldGradientColor;
            holdGradient.raycastTarget = false;
        }

        if (holdGradient != null)
        {
            holdGradient.SetProgress(0f);
            holdGradient.transform.SetAsFirstSibling();
        }
    }

    private AudioSource holdTone;
    private void Update()
    {
        if (!holding || state != ExitState.Armed)
            return;

        holdElapsed += Time.unscaledDeltaTime;
        SfxManager.Sustain(ref holdTone, transform, Fx.HoldLoop, .25f, 0, .83f + .54f * holdElapsed / HoldDuration);
        holdGradient?.SetProgress(Mathf.Clamp01(holdElapsed / HoldDuration));
        if (HasCompletedHold(holdElapsed))
            BeginExit();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        pointerInside = true;

        if (state != ExitState.Armed)
            return;

        if (holding && holdingPointerId != eventData.pointerId)
        {
            ResetHold();
            return;
        }

        holding = true;
        holdingPointerId = eventData.pointerId;
        holdElapsed = 0f;
        holdGradient?.SetProgress(0f);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (state == ExitState.Idle)
        {
            if (ShouldArmAfterTap(pointerInside))
                Arm();
            pointerInside = false;
            return;
        }

        if (eventData.pointerId == holdingPointerId)
            ResetHold();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        if (eventData.pointerId == holdingPointerId)
            ResetHold();
    }

    public void OnCancel(BaseEventData eventData)
    {
        pointerInside = false;
        ResetHold();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            ResetHold();
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
            ResetHold();
    }

    private void OnDisable()
    {
        ResetHold();
    }

    private void Arm()
    {
        if (background == null || label == null)
            return;

        SfxManager.Cue(Fx.Caution);
        state = ExitState.Armed;
        background.color = ArmedColor;
        label.text = "Hold to exit";
        label.color = Color.white;
        label.fontSize = 18;
        ((RectTransform)transform).sizeDelta = new Vector2(180f, 64f);
    }

    private void BeginExit()
    {
        if (background == null || label == null)
            return;

        if (holdTone) holdTone.Stop();
        SfxManager.Cue(Fx.Confirm);
        state = ExitState.Leaving;
        holding = false;
        holdGradient?.SetProgress(1f);
        background.raycastTarget = false;
        label.text = "Leaving...";

        if (GameManager.I != null)
            GameManager.I.ExitGameToPlayPanel();
    }

    private void ResetHold()
    {
        if (holdTone) holdTone.Stop();
        if (holding && isActiveAndEnabled) SfxManager.Cue(Fx.Back);
        holding = false;
        holdingPointerId = int.MinValue;
        holdElapsed = 0f;
        holdGradient?.SetProgress(0f);
    }

    private void ApplyTopLeftLayout()
    {
        if (!(transform is RectTransform rect))
            return;

        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -24f);
        if (rect.sizeDelta.sqrMagnitude < 0.01f)
            rect.sizeDelta = new Vector2(64f, 64f);
    }

    public static bool ShouldArmAfterTap(bool releasedInsideButton)
    {
        return releasedInsideButton;
    }

    public static bool HasCompletedHold(float elapsedSeconds)
    {
        return elapsedSeconds >= HoldDuration;
    }
}

internal sealed class GameExitHoldGradientGraphic : MaskableGraphic
{
    private const int GradientSegments = 48;
    private const float EdgeFeather = 0.09f;

    private float progress;

    public void SetProgress(float value)
    {
        float next = Mathf.Clamp01(value);
        if (Mathf.Approximately(progress, next))
            return;

        progress = next;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();
        if (progress <= 0f)
            return;

        Rect rect = GetPixelAdjustedRect();
        for (int segment = 0; segment < GradientSegments; segment++)
        {
            float u0 = progress * segment / GradientSegments;
            float u1 = progress * (segment + 1) / GradientSegments;
            float x0 = Mathf.Lerp(rect.xMin, rect.xMax, u0);
            float x1 = Mathf.Lerp(rect.xMin, rect.xMax, u1);
            float alpha0 = AlphaAt(u0);
            float alpha1 = AlphaAt(u1);
            int first = vertexHelper.currentVertCount;

            vertexHelper.AddVert(CreateVertex(new Vector2(x0, rect.yMin), alpha0));
            vertexHelper.AddVert(CreateVertex(new Vector2(x0, rect.yMax), alpha0));
            vertexHelper.AddVert(CreateVertex(new Vector2(x1, rect.yMax), alpha1));
            vertexHelper.AddVert(CreateVertex(new Vector2(x1, rect.yMin), alpha1));
            vertexHelper.AddTriangle(first, first + 1, first + 2);
            vertexHelper.AddTriangle(first + 2, first + 3, first);
        }
    }

    private float AlphaAt(float horizontalPosition)
    {
        if (progress >= 1f)
            return color.a;

        float behindLeadingEdge = progress - horizontalPosition;
        return color.a * Mathf.SmoothStep(0f, 1f,
            Mathf.Clamp01(behindLeadingEdge / EdgeFeather));
    }

    private UIVertex CreateVertex(Vector2 position, float alpha)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = new Color(color.r, color.g, color.b, alpha);
        return vertex;
    }
}
