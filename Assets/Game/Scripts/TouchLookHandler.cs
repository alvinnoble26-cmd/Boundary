using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class TouchLookHandler : MonoBehaviour, IDragHandler, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler
{
    public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

    public Vector2 LookDelta { get; private set; }
    private int draggingPointer = int.MinValue;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (draggingPointer == int.MinValue) draggingPointer = eventData.pointerId;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (draggingPointer != eventData.pointerId) return;

        SubmitLookDelta(eventData.delta);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (draggingPointer == eventData.pointerId) draggingPointer = int.MinValue;
    }

    internal void CancelLook() { draggingPointer = int.MinValue; LookDelta = Vector2.zero; }
    private void OnDisable() => CancelLook();

    public Vector2 ConsumeLookDelta()
    {
        // The camera consumes each pointer delta exactly once. Clearing this in
        // LateUpdate made look input depend on script execution order: on some
        // frames the UI cleared it before the camera could read it.
        Vector2 value = LookDelta;
        LookDelta = Vector2.zero;
        return value;
    }

    public void SubmitLookDelta(Vector2 delta)
    {
        // Kill tiny jitter.
        if (delta.sqrMagnitude < 0.25f)
            delta = Vector2.zero;

        LookDelta += delta;
    }
}

/// <summary>
/// Forwards a drag that starts on the jump button to the look area. The
/// OnScreenButton keeps its pressed state, so this supports hold-to-jump and
/// camera look with the same touch.
/// </summary>
[DisallowMultipleComponent]
public sealed class JumpLookButton : MonoBehaviour, IDragHandler, IInitializePotentialDragHandler
{
    public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

    private TouchLookHandler touchLook;

    private PlayerMovement fighter;
    private Text brakeHint;
    private bool wasReady;
    private float spentUntil;

    public void ShowCityAirBrakeFor(PlayerMovement owner)
    {
        fighter = owner;
        wasReady = owner != null && owner.CityAirBrakeReady;
        if (brakeHint != null) return;
        var label = new GameObject("Air Brake Hint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        label.layer = gameObject.layer;
        label.transform.SetParent(transform, false);
        brakeHint = label.GetComponent<Text>();
        brakeHint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        brakeHint.fontStyle = FontStyle.Bold;
        brakeHint.fontSize = 19;
        brakeHint.alignment = TextAnchor.MiddleCenter;
        brakeHint.raycastTarget = false;
        var rect = brakeHint.rectTransform;
        rect.anchorMin = new Vector2(0f, 0.68f);
        rect.anchorMax = new Vector2(1f, 1f);
        if (ColiseumMap.Selected && TryGetComponent<Image>(out var plate))
        {
            plate.sprite = PlayerAbilities.ColiseumButtonSprite;
            plate.color = AbilityCooldownButton.ColiseumButtonColor;
            rect.anchorMin = Vector2.zero;
            brakeHint.fontSize = 28;
        }
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        brakeHint.enabled = false;
    }

    private void Update()
    {
        if (fighter == null || brakeHint == null) return;
        bool ready = fighter.CityAirBrakeReady;
        if (wasReady && !ready) spentUntil = Time.unscaledTime + 1.2f;
        wasReady = ready;
        bool prompt = fighter.CityAirBrakePrompt;
        bool spent = !ready && Time.unscaledTime < spentUntil;
        brakeHint.enabled = prompt || spent || ColiseumMap.Selected;
        if (!brakeHint.enabled) return;
        brakeHint.text = prompt ? "AIR BRAKE" : spent ? "BRAKE SPENT" : "JUMP";
        brakeHint.color = prompt ? new Color(0.3f, 1f, 1f) : Color.white;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (touchLook == null)
            touchLook = FindFirstObjectByType<TouchLookHandler>();

        touchLook?.SubmitLookDelta(eventData.delta);
    }
}
