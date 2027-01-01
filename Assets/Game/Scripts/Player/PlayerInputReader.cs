using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.OnScreen;
using PurrNet;
using System.Collections;

public class PlayerInputReader : NetworkBehaviour
{
    public InputActionReference move;
    public InputActionReference jump;

    private Cam ownerView;
    private PlayerMovement player;
    private OnScreenButton jumpButton;
    private OnScreenStick moveStick;
    private Vector2 moveValue;
    private bool CinematicInputSuppressed => BoundaryMatchController.GameplayPaused || VictoryCinematic.BlocksMatchInput ||
        (ownerView && ownerView.VoidShotActive);
    public Vector2 Move => CinematicInputSuppressed ? Vector2.zero : moveValue;
    public bool IsJumpHeld => isOwner && !CinematicInputSuppressed && jump != null && jump.action.IsPressed();
    bool jumpQueued;
    bool bound;
    bool enabledActions;

    protected override void OnSpawned()
    {
        StartCoroutine(SetupLocalInput());
    }

    IEnumerator SetupLocalInput()
    {
        player = GetComponent<PlayerMovement>();
        if (player != null && player.IsCpuControlled) yield break;
        // Wait until ownership is actually assigned
        yield return new WaitUntil(() => isOwner);

        ownerView = GetComponentInChildren<Cam>(true);

        RebindOwner();
        ConfigureJumpLookDrag(player);
        Debug.Log("[Input] Enabled for owner.");
    }

    private void OnEnable()
    {
        if (isSpawned && isOwner && player) RebindOwner();
    }

    internal void RebindOwner()
    {
        if (!isActiveAndEnabled || !isOwner || !player || player.IsCpuControlled) return;
        jumpQueued = false;
        moveValue = Vector2.zero;
        move?.action.Enable();
        jump?.action.Enable();
        enabledActions = true;

        if (jump != null && !bound)
        {
            jump.action.performed += OnJump;
            bound = true;
        }
    }

    void OnDisable()
    {
        if (jump != null && bound)
        {
            jump.action.performed -= OnJump;
            bound = false;
        }

        // Remote/CPU copies share the InputAction assets but never enabled them.
        if (enabledActions)
        {
            enabledActions = false;
            move?.action.Disable();
            jump?.action.Disable();
        }
    }

    void Update()
    {
        if (!isOwner || !enabledActions) return;
        moveValue = move != null ? move.action.ReadValue<Vector2>() : Vector2.zero;
        // A rendered owner sends after Cam has applied this frame's touch yaw.
        if (player && !isServer && BoundarySkyline.Enabled && (!ownerView || !ownerView.DrivesOwnerInput))
            player.SendOwnerInput();
    }

    internal void ReleaseControls()
    {
        if (!isOwner || !enabledActions) return;
        jumpQueued = false;
        moveValue = Vector2.zero;
        if (ownerView)
        {
            if (ownerView.swipe) ownerView.swipe.CancelLook();
            ownerView.CancelDashPreview();
        }
        // The OS can suspend us before the event system sees a pointer-up.
        if (jumpButton)
        {
            jumpButton.GetComponent<AbilityTouchTransferSource>()?.OnCancel(null);
            jumpButton.OnPointerUp(null);
        }
        if (moveStick)
        {
            moveStick.GetComponent<AbilityTouchTransferSource>()?.OnCancel(null);
            moveStick.OnPointerUp(null);
        }
        if (player) player.ReleaseOwnerInput();
    }


    void OnJump(InputAction.CallbackContext ctx)
    {
        if (!isOwner || CinematicInputSuppressed) return;
        if (!jumpQueued && player && !isServer) player.PreviewOwnerJump();
        jumpQueued = true;
    }

    public bool ConsumeJump()
    {
        if (!jumpQueued) return false;
        jumpQueued = false;
        return !CinematicInputSuppressed;
    }

    private void ConfigureJumpLookDrag(PlayerMovement ownerMovement)
    {
        foreach (OnScreenButton button in Object.FindObjectsByType<OnScreenButton>(FindObjectsSortMode.None))
        {
            if (button.controlPath != "<Gamepad>/rightTrigger")
                continue;

            jumpButton = button;
            var look = button.GetComponent<JumpLookButton>();
            if (look == null) look = button.gameObject.AddComponent<JumpLookButton>();
            if (BoundarySkyline.Enabled) look.ShowCityAirBrakeFor(ownerMovement);
            if (button.GetComponent<AbilityTouchTransferSource>() == null)
                button.gameObject.AddComponent<AbilityTouchTransferSource>();
        }

        foreach (OnScreenStick stick in Object.FindObjectsByType<OnScreenStick>(FindObjectsSortMode.None))
        {
            if (stick.controlPath != "<Gamepad>/leftStick")
                continue;
            moveStick = stick;
            if (stick.GetComponent<AbilityTouchTransferSource>() == null)
                stick.gameObject.AddComponent<AbilityTouchTransferSource>();
        }
    }
}
