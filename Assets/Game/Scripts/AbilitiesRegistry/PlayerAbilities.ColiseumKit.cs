using PurrNet;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public partial class PlayerAbilities
{
    internal const int PermanentSlot = -1;
    private static Sprite coliseumButtonSprite;
    internal static Sprite ColiseumButtonSprite
    {
        get
        {
            if (coliseumButtonSprite == null)
            {
                var white = Texture2D.whiteTexture;
                coliseumButtonSprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f));
                coliseumButtonSprite.hideFlags = HideFlags.HideAndDontSave;
            }
            return coliseumButtonSprite;
        }
    }
    private ColiseumBaseControls coliseumControls;
    private float clashFollowupUntil = float.NegativeInfinity;
    private void ShowSwordContest()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        ShowColiseumClashPrompt();
#endif
    }
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    [ObserversRpc(runLocally:true)]
    private void ShowColiseumClashPrompt() => BoundaryHUD.ShowSwordClash();
#endif


    internal bool OverlapsDomain(PlayerAbilities other) => other != null && CityDomainActive && other.CityDomainActive &&
        (serverVoidPosition-other.serverVoidPosition).sqrMagnitude <= 4f*VoidAbility.GravityRadius*VoidAbility.GravityRadius;

    internal bool ReleasePermanentGrapple()
    {
        if (!ColiseumMap.Selected || !isServer || serverGrappleRoutine == null) return false;
        ServerCancelCpuGrapple();
        return true;
    }

    private bool ValidCombatSlot(int slot, AbilityId id) =>
        (ColiseumMap.Selected && slot == PermanentSlot && LoadoutManager.IsBaseMove(id)) ||
        (slot >= 0 && slot < slots.Length && slots[slot] == id);

    internal RectTransform FirstAbilityControl => abilityButton1 ? (RectTransform)abilityButton1.transform : null;
    internal RectTransform TutorialBaseControl(AbilityId id) => coliseumControls?.FindControl(id);

    private void BindColiseumControls()
    {
        if (coliseumControls == null && abilityButton1 != null)
        {
            var canvas = abilityButton1.GetComponentInParent<Canvas>();
            if (canvas != null) coliseumControls = new ColiseumBaseControls(this, canvas);
        }
    }

    private bool ExplainCastLock(RectTransform control)
    {
        if (!isOwner || !ColiseumMap.Selected || !CityCastLocked) return false;
        var match = BoundaryMatchController.Instance;
        if (cityState && match && match.CarryingStar(cityState))
            BoundaryHUD.ActionHint(this, "Throw the star first", control);
        else if (Time.time < cityStunnedUntil)
            BoundaryHUD.ActionHint(this, "Stunned", control);
        else if (match && match.PhaseBreakFrozen)
            BoundaryHUD.ActionHint(this, "Wait for the next round", control);
        return true;
    }

    private float dashPreviewAt = float.NegativeInfinity;
    private bool DashPreviewPending => Time.unscaledTime - dashPreviewAt <= 2f;
    private float bladeReadyAt;
    internal void BasePress(AbilityId id)
    {
        if (!isOwner || VoidShotActive || ExplainCastLock(TutorialBaseControl(id)) || CityCastLocked) return;
        bool releasing = id == AbilityId.Grapple && grappleAbility && grappleAbility.IsActive;
        // The server still receives each attempt. A displayed cooldown can be
        // slightly behind when a field accelerates recovery.
        bool cooling = !releasing && coliseumControls != null && coliseumControls.Cooling(id);
        if (cooling) BoundaryHUD.ActionHint(this, "Cooling down", TutorialBaseControl(id));
        if (id == AbilityId.Slice)
        {
            if (!cooling) bladeReadyAt = Time.time + CityCombatKit.WaveHold;
            RequestSetSliceHold(true);
        }
        else if (id == AbilityId.Grapple)
        {
            if (grappleAbility && grappleAbility.IsActive)
            {
                if (isServer) ReleasePermanentGrapple();
                else RequestCancelGrapple();
                return;
            }
            if (TryCaptureGrappleRequest(out var eye, out var point, out var target))
                RequestGrapple(eye, point, target, PermanentSlot);
            else if (!cooling) BoundaryHUD.ActionHint(this, "Aim at a reachable surface", TutorialBaseControl(id));
        }
        else if (id == AbilityId.Dash)
        {
            var movement = GetComponent<PlayerMovement>();
            var aim = localCameraController != null ? localCameraController.CrosshairRay().direction : movement.CityFacing;
            var direction = movement.ColiseumDashAim(aim);
            if (isServer)
            {
                ServerActivateAbility(id, transform.position, direction);
                return;
            }
            // Queue the request before creating any local particle or audio effects.
            RequestActivateAbility(id, transform.position, direction);
            // Speculate only on the owner view. Do not consume a cooldown,
            // move a body, record a cast, or send a second RPC on confirmation.
            if (!cooling && !CityTeleportWinding && !movement.IsStunned &&
                !DashPreviewPending && registry != null &&
                registry.TryGet(id, out var ability) && ability is DashAbility dash)
            {
                dashPreviewAt = Time.unscaledTime;
                if (!Application.isBatchMode)
                {
                    GetLocalCameraController()?.PreviewDash(direction);
                    dash.PlayObserverPresentation(direction);
                }
            }
        }
    }

    internal void ReleaseBaseSlice(bool cancel)
    {
        bladeReadyAt = 0;
        if (!isOwner) return;
        if (cancel || CityCastLocked || VoidShotActive) { RequestSetSliceHold(false); return; }
        var aim = localCameraController != null ? localCameraController.transform.forward : transform.forward;
        GetLocalCameraController()?.SwingSliceSword(aim, sliceSwordPrefab);
        RequestSlice(aim, PermanentSlot);
    }

    internal void ResetOverthrowLife()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (!isServer || !isSpawned) return;
        if (fieldCaster == null) fieldCaster = GetComponent<BoundaryPlayerState>();
        NetworkProjectilePhysics.ClearFighterOrbs(fieldCaster);
        var city = CityFractureWorld.InScene(gameObject.scene);
        city?.ClearFighterOrbit(fieldCaster);
        EndOverthrowLife();
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    [ObserversRpc(runLocally:true)]
    private void EndOverthrowLife()
    {
        dashPreviewAt = float.NegativeInfinity;
        clashFollowupUntil = float.NegativeInfinity;
        if (TryGetComponent<BlackThrow>(out var orb))
        {
            orb.ResetColiseumCharges();
            if (isServer) { remainingOrbs.value = orb.Charges; parryUntil.value = 0; }
        }
        if (TryGetComponent<DashAbility>(out var dash)) dash.ResetColiseumDash();
        ClearActiveCasts();
    }
#endif

    internal bool TryFindCosmicThreat(Vector3 position,out Vector3 center)
    {
        center = default;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        foreach (int key in threatKeys)
        {
            if (!cosmicFields.TryGetValue(key,out var field) ||
                !field.first.TryResolve(transform,fieldOpponent != null ? fieldOpponent.transform : null,out center)) continue;
            float radius = key == 0 ? 24f : key == 4 ? 19f : 8f;
            Vector3 d = position-center;
            if (key == 7) d.y = 0;
            if (d.sqrMagnitude < radius*radius) return true;
        }
#endif
        return false;
    }
    private static readonly int[] threatKeys = { 0, 4, 7 };

    private void ConfirmPermanentSlice()
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (owner.HasValue) ConfirmPermanentSliceCooldown(owner.Value, CityCooldown(SliceAbility.CooldownSeconds));
#endif
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    [TargetRpc]
    private void ConfirmPermanentSliceCooldown(PlayerID recipient, float seconds) =>
        coliseumControls?.MarkUsed(AbilityId.Slice, seconds);
#endif

    private void UnbindColiseumControls()
    {
        coliseumControls?.Dispose();
        coliseumControls = null;
    }

    private sealed class ColiseumBaseControls
    {
        private readonly PlayerAbilities owner;
        private readonly GameObject root;
        private readonly CircleGraphic[] recharge = new CircleGraphic[3];
        private readonly float[] readyAt = new float[3];
        private readonly float[] durations = new float[3];
        private bool mouseSlice;
        private ColiseumStickSlide stickSlide;
        private readonly Canvas canvas;
        private Rect safeArea;
        private Vector2Int screen;
        private float canvasHeight;
        private bool directGrappleAim;
        internal bool AimingGrapple => directGrappleAim || (stickSlide && stickSlide.ArmedForGrapple);
        internal RectTransform FindControl(AbilityId id) =>
            (RectTransform)root.transform.GetChild(id == AbilityId.Dash ? 0 : id == AbilityId.Grapple ? 1 : 2);

        internal ColiseumBaseControls(PlayerAbilities owner, Canvas canvas)
        {
            this.owner = owner;
            this.canvas = canvas;
            root = new GameObject("Universal Base Kit", typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(canvas.transform, false);
            var cancel = canvas.transform.Find("AbilityCancelZone") as RectTransform;
            for (int i = 0; i < 3; i++)
            {
                var id = i == 0 ? AbilityId.Dash : i == 1 ? AbilityId.Grapple : AbilityId.Slice;
                string label = i == 0 ? "DASH" : i == 1 ? "GRAPPLE" : "SLICE";
                var button = new GameObject(id.ToString(), typeof(RectTransform), typeof(CircleGraphic), typeof(AbilityReleaseButton));
                var box = (RectTransform)button.transform;
                box.SetParent(rect, false);
                box.anchorMin = new Vector2(i / 3f, 0);
                box.anchorMax = new Vector2((i + 1) / 3f, 1);
                box.offsetMin = new Vector2(3f, 0);
                box.offsetMax = new Vector2(-3f, 0);
                button.GetComponent<CircleGraphic>().color = new Color(0.035f, 0.085f, 0.12f, 0.9f);
                var fill = new GameObject("Cooldown", typeof(RectTransform), typeof(CircleGraphic));
                var fillRect = (RectTransform)fill.transform;
                fillRect.SetParent(box,false);
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
                var shade = fill.GetComponent<CircleGraphic>();
                shade.raycastTarget = false;
                shade.color = new Color(0.1f, 0.65f, 0.82f, 0.55f);
                recharge[i] = shade;
                var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                var caption = text.GetComponent<TextMeshProUGUI>();
                caption.rectTransform.SetParent(box, false);
                caption.rectTransform.anchorMin = Vector2.zero;
                caption.rectTransform.anchorMax = Vector2.one;
                caption.rectTransform.offsetMin = caption.rectTransform.offsetMax = Vector2.zero;
                UIStyle.ApplyText(caption,24,Color.white,FontStyles.Bold);
                caption.text = Application.isMobilePlatform || UnityEngine.InputSystem.Touchscreen.current != null ? id.ToString().ToUpperInvariant() : label;
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 9;
                caption.fontSizeMax = 24;
                caption.alignment = TextAlignmentOptions.Center;
                caption.raycastTarget = false;
                var input = button.GetComponent<AbilityReleaseButton>();
                input.SetCancelZone(cancel);
                input.Configure(() =>
                {
                    if (id == AbilityId.Grapple) directGrappleAim = false;
                    if (id == AbilityId.Slice) owner.ReleaseBaseSlice(false);
                }, () =>
                {
                    if (id == AbilityId.Grapple) directGrappleAim = true;
                    owner.BasePress(id);
                }, () =>
                {
                    if (id == AbilityId.Grapple) directGrappleAim = false;
                    if (id == AbilityId.Slice) owner.ReleaseBaseSlice(true);
                });
            }
            RefreshLayout();
            var joystick=canvas.transform.Find("Image");
            if(joystick)
            {
                stickSlide = joystick.GetComponent<ColiseumStickSlide>() ?? joystick.gameObject.AddComponent<ColiseumStickSlide>();
                stickSlide.buttons = new[] { rect.GetChild(0).GetComponent<CircleGraphic>(), rect.GetChild(1).GetComponent<CircleGraphic>() };
                stickSlide.trigger = i => owner.BasePress(i == 0 ? AbilityId.Dash : AbilityId.Grapple);
            }
        }

        private void RefreshLayout()
        {
            safeArea = SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea;
            screen = new Vector2Int(Screen.width,Screen.height);
            var rect = (RectTransform)root.transform;
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            canvasHeight=((RectTransform)canvas.transform).rect.height;
            float u=canvasHeight*(safeArea.height/Mathf.Max(1,Screen.height))*0.10f;
            ControlLayoutSettings.ApplyToGameCanvas(canvas);
            var layout = ControlLayoutSettings.Load();
            var move=canvas.transform.Find("Image") as RectTransform;
            for(int i=0;i<rect.childCount;i++)
            {
                var box=(RectTransform)rect.GetChild(i);
                var saved = layout.Find(box.name);
                if (saved != null)
                {
                    box.anchorMin = box.anchorMax = Vector2.zero;
                    box.sizeDelta = Vector2.one * ControlLayoutSettings.BaseControlDiameter(i, u) * saved.scale;
                    ControlLayoutSettings.PlaceInViewport(box, saved, rect.rect.size);
                    continue;
                }
                bool left=i<2;
                box.anchorMin=box.anchorMax=left && move ? move.anchorMin :
                    ControlLayoutSettings.SafeScreenAnchor(left ? new Vector2(.15f,.266f) : new Vector2(1,0));
                box.anchoredPosition = ControlLayoutSettings.BaseControlOffset(i, u, move ? move.rect.height * .5f : u);
                box.sizeDelta = Vector2.one * ControlLayoutSettings.BaseControlDiameter(i, u) * ControlLayoutSettings.DefaultBaseControlScale(i);
            }
        }

        internal void SetStarDimmed(bool carrying)
        {
            SetStarDim(root, carrying);
            for (int i = 0; i < 3; i++)
                owner.SetCarryInput(root.transform.GetChild(i).gameObject, carrying);
        }

        internal void CancelHeldInput()
        {
            foreach (var button in root.GetComponentsInChildren<AbilityReleaseButton>())
                button.OnCancel(null);
            directGrappleAim = false;
            if (stickSlide) stickSlide.OnCancel(null);
            if (!mouseSlice) return;
            mouseSlice = false;
            owner.ReleaseBaseSlice(true);
        }

        internal void ResetTimers()
        {
            System.Array.Clear(readyAt,0,readyAt.Length);
            mouseSlice = false;
        }

        internal void AdvanceRecovery(float extra)
        {
            for (int i=0;i<readyAt.Length;i++) if (readyAt[i]>Time.time) readyAt[i] -= extra;
        }

        internal bool Cooling(AbilityId id) =>
            Time.time < readyAt[id == AbilityId.Dash ? 0 : id == AbilityId.Grapple ? 1 : 2];

        internal void MarkUsed(AbilityId id, float duration)
        {
            BoundaryHUD.ActionHint(owner, null);
            int index = id == AbilityId.Dash ? 0 : id == AbilityId.Grapple ? 1 : 2;
            durations[index] = duration;
            readyAt[index] = Time.time + duration;
        }

        internal void ReadKeyboard()
        {
            if (!Mathf.Approximately(canvasHeight,((RectTransform)canvas.transform).rect.height) || screen.x != Screen.width || screen.y != Screen.height ||
                safeArea != (SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea))
                RefreshLayout();
            if (!Application.isMobilePlatform)
            {
                if (Input.GetKeyDown(KeyCode.Q)) owner.BasePress(AbilityId.Dash);
                if (Input.GetKeyDown(KeyCode.F)) owner.BasePress(AbilityId.Grapple);
                if (Input.GetMouseButtonDown(0) &&
                    (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                {
                    mouseSlice = true;
                    owner.BasePress(AbilityId.Slice);
                }
                if (mouseSlice && Input.GetMouseButtonUp(0))
                {
                    mouseSlice = false;
                    owner.ReleaseBaseSlice(false);
                }
            }
            for (int i = 0; i < recharge.Length; i++)
            {
                float remaining = durations[i] > 0f ? Mathf.Clamp01((readyAt[i] - Time.time) / durations[i]) : 0f;
                recharge[i].enabled = remaining > 0f;
                recharge[i].VerticalFill = 1f - remaining;
            }
        }

        internal void Dispose()
        {
            if (stickSlide)
            {
                stickSlide.OnCancel(null);
                stickSlide.buttons = null;
                stickSlide.trigger = null;
            }
            if (root != null) Object.Destroy(root);
        }
    }
}

public sealed class ColiseumStickSlide : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, ICancelHandler
{
    internal CircleGraphic[] buttons;
    internal System.Action<int> trigger;
    private int? finger;
    private int armed = -1;
    private Color normal;
    internal bool ArmedForGrapple => armed == 1;

    public void OnPointerDown(PointerEventData e)
    {
        if (!finger.HasValue)
            finger = e.pointerId;
    }

    public void OnDrag(PointerEventData e)
    {
        if (finger != e.pointerId)
            return;

        int hovered = FindTarget(e);
        if (hovered == armed)
            return;

        ClearHighlight();
        if (hovered < 0)
            return;

        armed = hovered;
        normal = buttons[armed].color;
        buttons[armed].color = Color.cyan;
        trigger?.Invoke(armed);
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (finger != e.pointerId)
            return;

        OnCancel(null);
    }

    public void OnCancel(BaseEventData e)
    {
        ClearHighlight();
        finger = null;
    }

    private int FindTarget(PointerEventData e)
    {
        if (buttons == null)
            return -1;

        for (int i = 0; i < buttons.Length; i++)
        {
            var button = buttons[i];
            if (!button || !button.isActiveAndEnabled ||
                !button.IsRaycastLocationValid(e.position, e.pressEventCamera) ||
                button.GetComponent<AbilityReleaseButton>().IsHolding)
                continue;

            var group = button.GetComponentInParent<CanvasGroup>();
            if (!group || group.blocksRaycasts)
                return i;
        }
        return -1;
    }

    private void ClearHighlight()
    {
        if (armed >= 0 && buttons[armed])
            buttons[armed].color = normal;
        armed = -1;
    }

    private void OnDisable() => OnCancel(null);
}
