using UnityEngine;
using UnityEngine.EventSystems;

public class EditableControlWidget : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public string ControlId { get; private set; }
    public float BaseSize { get; private set; }
    public float Scale { get; private set; } = 1f;

    private RectTransform rect;
    private RectTransform workspace;
    private Vector2 dragOffset;
    private bool canMove = true;
    private int fanSlot;
    private Vector2 fanAnchorOffset;
    private Vector2 fanWorkspaceSize;
    private bool fullScreen;

    internal void ApplyScreenCenter(Vector2 center, float scale)
    {
        fullScreen = true;
        Scale = scale;
        fanWorkspaceSize = workspace.rect.size;
        UpdateSize();
        SetAnchor(center);
    }

    internal void ApplyScreenPosition(ControlLayoutSettings.ControlEntry entry)
    {
        fullScreen = true;
        Scale = Mathf.Clamp(entry.scale, .55f, 1.8f);
        fanWorkspaceSize = workspace.rect.size;
        UpdateSize();
        ControlLayoutSettings.PlaceInViewport(rect, entry, fanWorkspaceSize);
        SetAnchor(rect.anchorMin);
    }

    internal ControlLayoutSettings.ControlEntry ScreenPosition()
    {
        var travel = ControlLayoutSettings.Travel(rect, fanWorkspaceSize);
        Vector2 position = Rect.PointToNormalized(travel, rect.anchorMin);
        return new ControlLayoutSettings.ControlEntry(ControlId, position.x, position.y, Scale);
    }
    private ControlLayoutSettings.ControlEntry fanDefault;

    internal void UseFanSlot(int slot)
    {
        fanSlot = slot;
        fanDefault = ControlLayoutSettings.DefaultFanEntry(slot);
    }

    internal void RefreshFanViewport()
    {
        if (workspace.rect.size == fanWorkspaceSize) return;
        if (fullScreen) ApplyScreenPosition(ScreenPosition());
        else if (fanDefault != null) Apply(Capture());
    }

    public void Initialize(string controlId, float baseSize, RectTransform parentWorkspace, bool allowMovement = true)
    {
        ControlId = controlId;
        BaseSize = baseSize;
        workspace = parentWorkspace;
        rect = (RectTransform)transform;
        canMove = allowMovement;
    }

    public void Apply(ControlLayoutSettings.ControlEntry entry)
    {
        if (entry == null)
            return;

        fullScreen = false;
        Scale = Mathf.Clamp(entry.scale, 0.55f, 1.8f);
        Vector2 anchor = canMove
            ? new Vector2(Mathf.Clamp01(entry.x), Mathf.Clamp01(entry.y))
            : Vector2.one * 0.5f;
        if (fanDefault != null)
        {
            fanWorkspaceSize = workspace.rect.size;
            Vector2 center = ControlLayoutSettings.FanCenter(fanSlot, ControlLayoutSettings.FanUnit(fanWorkspaceSize.y));
            fanAnchorOffset = new Vector2(1f + center.x / Mathf.Max(1f, fanWorkspaceSize.x) - fanDefault.x,
                center.y / Mathf.Max(1f, fanWorkspaceSize.y) - fanDefault.y);
            anchor += fanAnchorOffset;
        }
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        UpdateSize();
        SetAnchor(rect.anchorMin);
    }

    public ControlLayoutSettings.ControlEntry Capture()
    {
        Vector2 anchor = canMove ? rect.anchorMin : Vector2.one * 0.5f;
        if (fanDefault != null) anchor -= fanAnchorOffset;
        return new ControlLayoutSettings.ControlEntry(ControlId, anchor.x, anchor.y, Scale);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!canMove || workspace == null)
            return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            workspace,
            eventData.pressPosition,
            eventData.pressEventCamera,
            out Vector2 pointerPosition);
        SfxManager.Cue(Fx.Grab);
        dragOffset = (Vector2)rect.localPosition - pointerPosition;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (canMove && workspace) SfxManager.Cue(Fx.Drop);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!canMove || workspace == null || workspace.rect.width <= 0f || workspace.rect.height <= 0f)
            return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            workspace,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 pointerPosition);

        Vector2 localPosition = pointerPosition + dragOffset;
        Vector2 normalized = new Vector2(
            (localPosition.x - workspace.rect.xMin) / workspace.rect.width,
            (localPosition.y - workspace.rect.yMin) / workspace.rect.height);

        SetAnchor(normalized);
    }

    private void SetAnchor(Vector2 anchor)
    {
        if (!canMove || workspace == rect || workspace.rect.width <= 0 || workspace.rect.height <= 0) return;
        Rect travel = ControlLayoutSettings.Travel(rect, workspace.rect.size);
        rect.anchorMin = rect.anchorMax = Vector2.Max(travel.min, Vector2.Min(travel.max, anchor));
        rect.anchoredPosition = Vector2.zero;
        var handle = rect.Find("ResizeHandle") as RectTransform;
        if (handle)
        {
            Vector2 half = handle.rect.size * .5f;
            Vector2 corner = rect.anchorMin * workspace.rect.size + new Vector2(rect.rect.xMax, rect.rect.yMin);
            handle.anchoredPosition = Vector2.Max(half, Vector2.Min(workspace.rect.size - half, corner)) - corner;
        }
    }

    public void ResizeFromPointerDelta(Vector2 pointerDelta)
    {
        float referenceDelta = Mathf.Abs(pointerDelta.x) >= Mathf.Abs(pointerDelta.y)
            ? pointerDelta.x
            : -pointerDelta.y;
        float oldScale = Scale;
        Scale = Mathf.Clamp(Scale + referenceDelta / Mathf.Max(80f, BaseSize), 0.55f, 1.8f);
        if (Scale != oldScale && (Scale == .55f || Scale == 1.8f)) SfxManager.Cue(Fx.End);
        UpdateSize();
        SetAnchor(rect.anchorMin);
    }

    private void UpdateSize()
    {
        if (fanDefault != null)
        {
            ControlLayoutSettings.ConfigureFanControl(rect, fanSlot,
                ControlLayoutSettings.FanUnit(fullScreen ? ControlLayoutSettings.SafeHeight(workspace.rect.height) : workspace.rect.height), Scale / fanDefault.scale);
            rect.anchoredPosition = Vector2.zero;
            return;
        }

        float size = (fullScreen ? ControlLayoutSettings.ControlDiameter(ControlId, workspace.rect.height, BaseSize) : BaseSize) * Scale;
        rect.sizeDelta = new Vector2(size, ControlId == ControlLayoutSettings.CancelControlId
            ? size * ControlLayoutSettings.CancelHeightRatio : size);
    }
}
