using UnityEngine;
using UnityEngine.InputSystem.OnScreen;

/// <summary>
/// Applies the saved control layout before OnScreenStick.Start caches its rest
/// position. Without this ordering, the stick returns to its old scene origin
/// after the first touch and overwrites the player's edited position.
/// </summary>
[DefaultExecutionOrder(-1000)]
[RequireComponent(typeof(OnScreenStick))]
public sealed class FixedJoystickLayout : MonoBehaviour
{
    private void Awake()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null && ControlLayoutSettings.HasSavedLayout)
            ControlLayoutSettings.ApplyToGameCanvas(canvas);

        OnScreenStick stick = GetComponent<OnScreenStick>();
        // Allow more thumb travel without enlarging the hit area or moving saved controls.
        stick.movementRange = 100f;
        stick.behaviour = OnScreenStick.Behaviour.RelativePositionWithStaticOrigin;
        // Use the same EventSystem pointer as Jump and the stick-slide buttons.
        // Isolated actions ignore the explicit pointer-up on suspension and can
        // keep reading a touchscreen that disappeared during a scene change.
        stick.useIsolatedInputActions = false;
    }
}
