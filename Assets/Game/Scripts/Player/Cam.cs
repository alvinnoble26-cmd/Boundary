using System.Collections;
using System.Collections.Generic;
using PurrNet;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public partial class Cam : NetworkBehaviour
{
    public const float DefaultFirstPersonNearClip = 0.05f;
    public const float DefaultFirstPersonFieldOfView = 80f;
    public const float DefaultLookDegreesPerPixel = 0.32f;
    public const float MinimumFirstPersonEyeHeight = 0.72f;
    public static readonly Vector3 DefaultEyeOffset = new Vector3(0f, 0.90f, 0.28f);
    public Vector3 ScaledEyeOffset => new Vector3(firstPersonEyeOffset.x,
        Mathf.Max(firstPersonEyeOffset.y, minimumFirstPersonEyeHeight), firstPersonEyeOffset.z) * PlayerMovement.CharacterScale;
    public float WallRunEyeOffset => PlayerMovement.ScaleDistance(wallRunCameraWallOffset);

    [Header("Sensitivity")]
    public float xSens = ControlLayoutSettings.DefaultCameraSensitivity;
    public float ySens = ControlLayoutSettings.DefaultCameraSensitivity;

    [Header("Refs")]
    public Transform orientation;
    public Transform cam;
    public Transform camPivot;

    // The camera is a sibling of this controller in Player.prefab.
    public Camera GameplayCamera => cam != null ? cam.GetComponent<Camera>() : null;

    internal Ray CrosshairRay()
    {
        // FixedUpdate can turn the parent body between the rendered frame and
        // pointer-up. Aim at the crosshair the owner actually saw.
        if (isReady && localBodyFilter && localBodyFilter.TryGetRenderedRay(out var rendered))
            return rendered;
        var view = GameplayCamera;
        return view ? view.ViewportPointToRay(new Vector3(.5f, .5f, 0f)) :
            new Ray(transform.position, transform.forward);
    }

    [Header("Mobile Settings")]
    public TouchLookHandler swipe;

    [Header("First Person View")]
    [SerializeField] private Vector3 firstPersonEyeOffset = DefaultEyeOffset;
    [SerializeField, Min(MinimumFirstPersonEyeHeight)]
    private float minimumFirstPersonEyeHeight = 0.90f;
    [SerializeField, Range(-89f, -45f)] private float firstPersonMinPitch = -85f;
    [SerializeField, Range(45f, 89f)] private float firstPersonMaxPitch = 85f;
    [SerializeField, Range(0.01f, 0.2f)] private float firstPersonNearClip = DefaultFirstPersonNearClip;
    [SerializeField, Range(60f, 110f)] private float firstPersonFieldOfView = DefaultFirstPersonFieldOfView;
    [SerializeField, Range(0.05f, 0.5f)] private float lookDegreesPerPixelAtDefault = DefaultLookDegreesPerPixel;
    [SerializeField, Range(0f, 60f)] private float wallRunCameraTiltAngle = 18f;
    [SerializeField, Min(1f)] private float wallRunCameraTiltResponse = 16f;
    [SerializeField, Range(0f, 1f)] private float wallRunCameraWallOffset = 0.4f;

    [Header("First Person Obstruction Protection")]
    [SerializeField, Range(0.02f, 0.2f)] private float obstructionRadius = 0.07f;
    [SerializeField, Range(0.005f, 0.1f)] private float obstructionPadding = 0.025f;
    [SerializeField] private LayerMask obstructionMask = ~0;

    private readonly RaycastHit[] obstructionHits = new RaycastHit[16];
    private readonly List<Renderer> localBodyRenderers = new List<Renderer>();
    private Transform playerRoot;
    private float pitch;
    private float yaw;
    private float wallRunCameraRoll;
    private bool isReady;
    internal bool DrivesOwnerInput => isReady && isActiveAndEnabled && isOwner;
    private bool setupRoutineRunning;
    private bool ownerViewWasUnexpectedlyDisabled;
    private bool cursorLockedByThisCamera;
    private PlayerMovement playerMovement;
    private FirstPersonArmPresentation firstPersonArm;
    private string equippedSkinId = "beard";
    private bool lookInputSuppressed;
    private float damageShakeEndsAt;
    private float damageShakeStartedAt;
    private float screenShakeStrength;
    private Vector3 recoilAxis;
    private float recoilUntil;
    internal void CastRecoil(Vector3 direction,float strength)
    {
        if (!isOwner || !cam || !SettingsMenu.ScreenShakeEnabled) return;
        recoilAxis = -cam.InverseTransformDirection(direction.normalized)*Mathf.Min(.16f,strength);
        recoilUntil=Time.unscaledTime+.16f;
        RequestImpactShake(.14f,strength*.55f);
    }
    private float impactPunchStartedAt = -10f;
    private float impactPunchDuration;
    private float impactPunchDegrees;
    private LocalPlayerCameraBodyFilter localBodyFilter;

    protected override void OnSpawned()
    {
        SetCameraComponentsEnabled(false);
        BeginOwnerSetup();
    }

    protected override void OnOwnerChanged(PlayerID? oldOwner, PlayerID? newOwner, bool asServer)
    {
        if (asServer)
            return;

        if (isOwner)
        {
            BeginOwnerSetup();
        }
        else
        {
            StopAllCoroutines();
            setupRoutineRunning = false;
            DeactivateOwnerView();
        }
    }

    private void OnDisable()
    {
        setupRoutineRunning = false;
        DeactivateOwnerView();
    }

    private void BeginOwnerSetup()
    {
        PlayerMovement player = GetComponentInParent<PlayerMovement>();
        if (player != null && player.IsCpuControlled) return;
        if (!isActiveAndEnabled || isReady || setupRoutineRunning)
            return;

        StartCoroutine(SetupCameraRoutine());
    }

    private IEnumerator SetupCameraRoutine()
    {
        setupRoutineRunning = true;

        // Ownership can arrive shortly after the network object itself. A
        // non-owned clone simply times out with its camera disabled; it is not
        // an error and must remain visible to the actual owner.
        float timeoutAt = Time.realtimeSinceStartup + 10f;
        while (!isOwner && Time.realtimeSinceStartup < timeoutAt)
            yield return new WaitForSecondsRealtime(0.05f);

        if (!isOwner)
        {
            setupRoutineRunning = false;
            yield break;
        }

        ResolveReferences();
        if (cam == null)
        {
            Debug.LogError("[Cam] The player prefab has no assigned first-person Camera transform.");
            setupRoutineRunning = false;
            yield break;
        }

        float savedSensitivity = ControlLayoutSettings.LoadCameraSensitivity();
        xSens = savedSensitivity;
        ySens = savedSensitivity;

        DisableOtherCamerasAndListeners();

        GameObject fallback = GameObject.Find("FallbackCamera");
        if (fallback != null)
            fallback.SetActive(false);

        if (swipe == null)
            swipe = Object.FindFirstObjectByType<TouchLookHandler>();

        Camera unityCamera = cam.GetComponent<Camera>();
        if (unityCamera == null)
        {
            Debug.LogError("[Cam] The assigned first-person Camera transform has no Camera component.");
            setupRoutineRunning = false;
            yield break;
        }

        cam.gameObject.SetActive(true);
        firstPersonFieldOfView = ControlLayoutSettings.LoadCameraFieldOfView();
        ConfigureFirstPersonCamera(unityCamera, firstPersonNearClip, firstPersonFieldOfView);
        unityCamera.gameObject.tag = "MainCamera";
        unityCamera.targetDisplay = 0;
        unityCamera.targetTexture = null;
        unityCamera.depth = 10f;

        if (cam.TryGetComponent<UniversalAdditionalCameraData>(out UniversalAdditionalCameraData data))
        {
            data.renderType = CameraRenderType.Base;
            // Slice's dimensional fracture samples the scene color to invert
            // and distort the air inside the cut. Force the opaque texture on
            // for each owning gameplay camera so the effect works on both
            // clients even when a quality-level URP asset overrides defaults.
            data.requiresColorOption = CameraOverrideOption.On;
        }

        yaw = orientation != null ? orientation.eulerAngles.y : playerRoot.eulerAngles.y;
        pitch = 0f;
        isReady = true;

        // Establish the eye pose and hide the local body before the camera is
        // enabled, preventing a one-frame flash of the old third-person pose.
        UpdateFirstPersonPose(Vector2.zero);
        SetLocalVisualVisibility(true);
        RefreshLocalFirstPersonVisuals();
        SetCameraComponentsEnabled(true);

        setupRoutineRunning = false;
        Debug.Log("[Cam] Owner first-person camera enabled.");
    }

    private BoundaryPlayerState respawnState;
    private UniversalRenderPipelineAsset phonePipeline;
    private float originalScale, qualityWindow;
    private int qualityFrames, fastWindows;

    private void TrackPhoneFrameTime()
    {
        if (!Application.isMobilePlatform || isServer || !Application.isFocused || Time.timeScale <= 0f) return;
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f || dt > .2f) return; // Ignore app switches and loading stalls.
        qualityWindow += dt;
        qualityFrames++;
        if (qualityWindow < 2f) return;
        float fps = qualityFrames / qualityWindow;
        qualityFrames = 0;
        qualityWindow = 0f;
        if (!phonePipeline)
        {
            phonePipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!phonePipeline) return;
            originalScale = phonePipeline.renderScale;
        }
        fastWindows = fps > 57f ? fastWindows + 1 : 0;
        float scale = phonePipeline.renderScale;
        if (fps < 48f) scale = Mathf.Max(originalScale * .75f, scale - .1f);
        else if (fastWindows >= 4)
        {
            scale = Mathf.Min(originalScale, scale + .05f);
            fastWindows = 0;
        }
        if (!Mathf.Approximately(scale, phonePipeline.renderScale)) phonePipeline.renderScale = scale;
    }

    private void LateUpdate()
    {
        if (!isOwner || !isReady)
            return;

        // Player objects can finish spawning after ownership is assigned.
        // Some of those spawn-time components toggle cameras/listeners while
        // they establish their own local view. Keep this player's view alive
        // without ever enabling a remote player's camera.
        MaintainOwnerView();
        TrackPhoneFrameTime();
        if (!respawnState && playerMovement) respawnState=playerMovement.GetComponent<BoundaryPlayerState>();
        if (respawnState && respawnState.Respawning && BoundaryMatchController.Instance &&
            BoundaryMatchController.Instance.ClashOutcome==0)
        {
            EndVoidShot();
            wallRunCameraRoll = 0f;
            // A quick pullback on elimination settles into the normal arrival view.
            float impact = respawnState.DeathImpactWeight;
            if (GameplayCamera) GameplayCamera.fieldOfView = ControlLayoutSettings.LoadCameraFieldOfView() +
                13f * impact * impact;
            var ship=BoundaryMatchController.Instance.Stars.ship;
            var landing=respawnState.RespawnSite;
            var away=Vector3.ProjectOnPlane(landing-ship,Vector3.up).normalized;
            if(away.sqrMagnitude<.1f) away=Vector3.back;
            var focus=landing+Vector3.up*.28f;
            var eye=landing+away*4.7f+Vector3.up*2.2f;
            if (Physics.Linecast(focus,eye,out var wall,1<<3,QueryTriggerInteraction.Ignore))
                eye=wall.point+(focus-wall.point).normalized*.27f;
            // The death camera starts beside the objective even for a deep void fall.
            cam.position=(cam.position-focus).sqrMagnitude>35*35 ? eye :
                Vector3.Lerp(cam.position,eye,1-Mathf.Exp(-12*Time.unscaledDeltaTime));
            if ((focus-cam.position).sqrMagnitude>.01f)
                cam.rotation=Quaternion.LookRotation(focus-cam.position);
            return;
        }

        Vector2 lookDelta = Vector2.zero;
        if (VoidShotActive || BoundaryMatchController.GameplayPaused)
        {
            if (swipe != null) swipe.ConsumeLookDelta();
        }
        else if (!lookInputSuppressed)
        {
            if (!Application.isMobilePlatform && Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
                lookDelta = Mouse.current.delta.ReadValue();
            else if (swipe != null)
                lookDelta = swipe.ConsumeLookDelta();
        }
        UpdateFirstPersonPose(lookDelta);
        if (playerMovement && !isServer && BoundarySkyline.Enabled) playerMovement.SendOwnerInput();
        UpdateVoidShot();
    }

    public static float DysonShotWeight(float age, bool winning)
    {
        float end = winning ? StarMatchState.WinningResultDelay : StarMatchState.PointCameraEnd;
        float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .46f, age));
        float blendOut = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(end - .34f, end, age));
        return blendIn * (1f - blendOut);
    }

    // This layers a pose over the normal follow frame. There is no camera
    // ownership or input lock to release if the objective disappears.
    internal void ApplyDysonShot(Vector3 home, Vector3 core, Vector3 approach, float age, bool winning)
    {
        if (!isOwner || !isReady) return;
        float weight = DysonShotWeight(age, winning);
        if (weight <= 0f || !GameplayCamera) return;
        EndVoidShot();
        float impactOffset = 0f;
        if (winning)
        {
            impactOffset = ImpactJuice.DysonImpactOffset(age - StarMatchState.CoreAbsorbed, out float hold);
            age -= hold;
        }

        Vector3 bottom = winning ? new Vector3(0f, ColiseumVortex.CoreY, 0f) : home;
        float tracking = Mathf.InverseLerp(0f, StarMatchState.CoreAbsorbed, age);
        // Look down the radial lane from the far side of the flagship. From
        // street level the skyscrapers can fill the entire 44-degree frame.
        Vector3 radial = Vector3.ProjectOnPlane(core - home, Vector3.up).normalized;
        if (radial.sqrMagnitude < .1f) radial = approach;
        float distance = winning ? Mathf.Lerp(108f, 123f, tracking) : Mathf.Lerp(87f, 98f, tracking);
        Vector3 eye = core + radial * distance;
        eye.y = winning ? core.y + Mathf.Lerp(172f, 191f, tracking) :
            Mathf.Max(core.y + Mathf.Lerp(36f, 26f, tracking), home.y + 70f);

        float bottomPitch = DysonElevation(eye, bottom);
        float corePitch = DysonElevation(eye, core + Vector3.up * 12f);
        float homePitch = DysonElevation(eye, home);
        float lowest = Mathf.Min(bottomPitch, Mathf.Min(corePitch, homePitch));
        float highest = Mathf.Max(bottomPitch, Mathf.Max(corePitch, homePitch));
        float pitch = Mathf.Lerp(lowest, highest, winning ? .5f : Mathf.Lerp(.43f, .58f, tracking));
        pitch += impactOffset * Mathf.Deg2Rad;
        Vector3 forward = -radial * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        float fov = winning ? 44f : 58f;
        cam.SetPositionAndRotation(Vector3.Lerp(cam.position, eye, weight),
            Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(forward), weight));
        GameplayCamera.fieldOfView = Mathf.Lerp(GameplayCamera.fieldOfView, fov, weight);
    }

    private static float DysonElevation(Vector3 eye, Vector3 point)
    {
        Vector3 delta = point - eye;
        return Mathf.Atan2(delta.y, Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z));
    }

    private void Update()
    {
        if (!isOwner || !isReady)
            return;

        if (VoidShotActive && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space)))
        {
            EndVoidShot();
            return;
        }

        if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
            SetCursorLocked(Cursor.lockState != CursorLockMode.Locked);
        else if (Input.GetKeyDown(KeyCode.Escape) && Cursor.lockState == CursorLockMode.Locked)
            SetCursorLocked(false);
    }

    private void SetCursorLocked(bool locked)
    {
        if (locked && !isOwner)
            return;

        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
        cursorLockedByThisCamera = locked;
    }

    private void MaintainOwnerView()
    {
        if (cam == null)
            return;

        if (!cam.gameObject.activeSelf)
        {
            cam.gameObject.SetActive(true);
            ownerViewWasUnexpectedlyDisabled = true;
        }

        bool cameraWasDisabled = cam.TryGetComponent<Camera>(out Camera unityCamera) && !unityCamera.enabled;
        bool listenerWasDisabled = cam.TryGetComponent<AudioListener>(out AudioListener listener) && !listener.enabled;
        if (!cameraWasDisabled && !listenerWasDisabled)
            return;

        SetCameraComponentsEnabled(true);
        if (!ownerViewWasUnexpectedlyDisabled)
        {
            ownerViewWasUnexpectedlyDisabled = true;
            Debug.LogWarning("[Cam] Restored the local owner camera after a spawn-time component disabled it.");
        }
    }

    private void ResolveReferences()
    {
        playerMovement = GetComponentInParent<PlayerMovement>();
        playerRoot = playerMovement != null ? playerMovement.transform : transform.root;

        if (orientation == null)
            orientation = playerMovement != null && playerMovement.orientation != null
                ? playerMovement.orientation
                : playerRoot;
        if (camPivot == null)
            camPivot = transform;
    }

    private Vector3 dashOrigin, dashHeading;
    private float dashStarted;
    internal void PreviewDash(Vector3 direction)
    {
        if (!isReady || !isOwner || isServer || !playerRoot || !EZTheme.MotionEnabled) return;
        dashOrigin = playerRoot.position;
        dashHeading = direction.normalized;
        dashStarted = Time.unscaledTime;
        RequestImpactFovPunch(5f);
    }

    internal void CancelDashPreview() => dashHeading = Vector3.zero;

    // Bounded first-person anticipation. Replicated travel consumes the offset
    // one-for-one. Hold through typical network delay, then ease out on rejection.
    private Vector3 DashLead()
    {
        if (dashHeading == Vector3.zero) return Vector3.zero;
        float age = Time.unscaledTime - dashStarted;
        float travelled = Vector3.Dot(playerRoot.position - dashOrigin, dashHeading);
        float hold = Mathf.Clamp((float)(networkManager.tickModule?.rtt ?? 0) + .025f, .12f, .28f);
        if (age >= hold + .13f || travelled >= 2.4f || travelled < -.5f || isServer || !isOwner)
        {
            CancelDashPreview();
            return Vector3.zero;
        }
        float lead = 2.4f * Mathf.Clamp01((age + .012f) / .065f) * (1f - Mathf.SmoothStep(0, 1, (age - hold) / .13f));
        return dashHeading * Mathf.Max(0, lead - Mathf.Max(0, travelled));
    }

    private void UpdateFirstPersonPose(Vector2 lookDelta)
    {
        if (playerRoot == null)
            ResolveReferences();

        float activeSensitivity = ControlLayoutSettings.LoadCameraSensitivity();
        xSens = activeSensitivity;
        ySens = activeSensitivity;
        float sensitivityScale = activeSensitivity / ControlLayoutSettings.DefaultCameraSensitivity;
        float degreesPerPixel = lookDegreesPerPixelAtDefault * sensitivityScale;

        if (cam.TryGetComponent<Camera>(out Camera unityCamera))
        {
            firstPersonFieldOfView = ControlLayoutSettings.LoadCameraFieldOfView();
            unityCamera.fieldOfView = Mathf.Clamp(firstPersonFieldOfView + ImpactPunchFovOffset(),
                42f, 110f);
        }

        if (playerMovement != null && playerMovement.IsPracticeAutopilot &&
            playerMovement.PracticeAutopilotAim.sqrMagnitude > 0.001f)
        {
            Vector3 aim = playerMovement.PracticeAutopilotAim.normalized;
#if UNITY_EDITOR
            float targetYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            float targetPitch = PracticeCapturePitch(aim);
            yaw = StepPracticeCameraAngle(yaw, targetYaw, Time.deltaTime, 240f);
            pitch = StepPracticeCameraAngle(pitch, targetPitch, Time.deltaTime, 140f);
#else
            yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
#endif
            lookDelta = Vector2.zero;
        }
        yaw += lookDelta.x * degreesPerPixel;
        pitch = Mathf.Clamp(
            pitch - lookDelta.y * degreesPerPixel,
            firstPersonMinPitch,
            firstPersonMaxPitch);

        Quaternion yawRotation = Quaternion.Euler(0f, yaw, 0f);
        float targetWallRunRoll = playerMovement != null && playerMovement.IsWallRunning
            ? Mathf.Sign(playerMovement.CurrentWallRunTilt) * wallRunCameraTiltAngle
            : 0f;
        float rollBlend = 1f - Mathf.Exp(-wallRunCameraTiltResponse * Time.deltaTime);
        wallRunCameraRoll = Mathf.Lerp(wallRunCameraRoll, targetWallRunRoll, rollBlend);
        Quaternion viewRotation = CalculateFirstPersonViewRotation(pitch, yaw, wallRunCameraRoll);
        if (orientation != null)
            orientation.rotation = yawRotation;
        if (playerMovement != null)
            playerMovement.SetViewYaw(yaw);

        Vector3 desiredEyePosition = CalculateFirstPersonEyePosition(
            playerRoot.position,
            yaw,
            ScaledEyeOffset);
        if (playerMovement != null && playerMovement.IsWallRunning)
            desiredEyePosition += playerMovement.WallRunNormal *
                PlayerMovement.ScaleDistance(wallRunCameraWallOffset);
        Vector3 lead = DashLead();
        if (playerMovement && !isServer && BoundarySkyline.Enabled && !VoidShotActive)
            lead = Vector3.ClampMagnitude(lead + playerMovement.OwnerViewOffset(), 3.25f);
        Vector3 safeEyePosition = ResolveObstructionSafeEyePosition(desiredEyePosition + lead);
        float recoil = Mathf.Clamp01((recoilUntil-Time.unscaledTime)/.16f);
        Vector3 shakeOffset = DamageShakeOffset() + recoilAxis * (recoil * recoil);
        safeEyePosition += viewRotation * shakeOffset;
        if (shakeOffset.sqrMagnitude > 0f)
            viewRotation *= Quaternion.Euler(shakeOffset.y * 14f, shakeOffset.x * 12f, shakeOffset.x * -18f);

        if (camPivot != null)
            camPivot.SetPositionAndRotation(safeEyePosition, viewRotation);
        cam.SetPositionAndRotation(safeEyePosition, viewRotation);
    }

#if UNITY_EDITOR
    public static float PracticeCapturePitch(Vector3 aim)
    {
        if (aim.sqrMagnitude < 0.001f) return 0f;
        float pitch = -Mathf.Asin(Mathf.Clamp(aim.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        return Mathf.Clamp(pitch, -35f, 20f);
    }

    public static float StepPracticeCameraAngle(float current, float target, float deltaTime, float maxSpeed)
    {
        float delta = Mathf.DeltaAngle(current, target);
        float step = delta * (1f - Mathf.Exp(-12f * deltaTime));
        return current + Mathf.Clamp(step, -maxSpeed * deltaTime, maxSpeed * deltaTime);
    }
#endif

    public void RequestDamageShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(0.18f, 0.055f);
    }

    public void RequestBullseyeHitShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(0.2f, 0.07f);
    }

    public void RequestChargeHitShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(0.28f, 0.085f);
    }

    public void RequestSliceHitShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(0.24f, 0.075f);
    }

    /// <summary>Quick local FOV punch used at the confirmed Slice impact.</summary>
    public void RequestSliceImpactPunch(float degrees)
    {
        if (degrees > 0f)
            RequestImpactFovPunch(-degrees);
    }

    internal void RequestImpactFovPunch(float degrees)
    {
        if (!isOwner || !isReady || Mathf.Approximately(degrees, 0f))
            return;

        impactPunchStartedAt = Time.unscaledTime;
        impactPunchDuration = 0.16f;
        impactPunchDegrees = Mathf.Clamp(degrees, -26f, 26f);
    }

    private float ImpactPunchFovOffset()
    {
        if (impactPunchDuration <= 0f)
            return 0f;

        float progress = (Time.unscaledTime - impactPunchStartedAt) / impactPunchDuration;
        if (progress >= 1f)
            return 0f;

        // Hold the impact framing through hit-stop, then return to the selected FOV.
        const float holdFraction = 0.625f;
        float envelope = progress < holdFraction ? 1f :
            1f - Mathf.SmoothStep(0f, 1f, (progress - holdFraction) / (1f - holdFraction));
        return impactPunchDegrees * envelope;
    }

    public void RequestBoundaryCollapseShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(0.36f, 0.12f);
    }

    public void RequestHollowShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(HollowAbility.ChargeDuration + HollowAbility.BlastDuration, 0.132f);
    }

    /// <summary>
    /// A short impact shake for ability feedback (hit-stop moments, attach and
    /// release snaps, detonations). Same rules as every other shake: owner
    /// only, respects the screen shake setting, never cuts off a stronger one.
    /// </summary>
    public void RequestImpactShake(float duration, float strength)
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled || duration <= 0f || strength <= 0f)
            return;

        StartScreenShake(Mathf.Min(duration, 1.5f), Mathf.Min(strength, 0.2f));
    }

    public void RequestVoidShake()
    {
        if (!isOwner || !SettingsMenu.ScreenShakeEnabled)
            return;

        StartScreenShake(3f, 0.18f);
    }

    /// <summary>
    /// Finds the camera belonging to whichever player THIS CLIENT controls,
    /// regardless of which networked object's script is asking. An
    /// ObserversRpc runs the same code on both clients, but only the local
    /// player's own camera should ever shake - "am I the owner of the object
    /// this script happens to live on" is the wrong question when that
    /// object is the caster's and the answer needs to work out for the
    /// victim too. Every Cam on a client is checked for isOwner rather than
    /// assumed, since only one - the local player's - is ever true.
    /// </summary>
    public static Cam FindLocalOwner()
    {
        Camera mainCamera = Camera.main;
        Cam localCameraController = mainCamera != null
            ? mainCamera.GetComponentInParent<Cam>()
            : null;
        if (localCameraController != null && localCameraController.isOwner)
            return localCameraController;

        Cam[] cameraControllers = FindObjectsByType<Cam>(FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        for (int index = 0; index < cameraControllers.Length; index++)
            if (cameraControllers[index].isOwner)
                return cameraControllers[index];

        return null;
    }

    /// <summary>
    /// A weaker shake must not cut off a stronger one that is still decaying
    /// - Hollow's sustained 2.75s beam-landing shake would otherwise get
    /// stomped within a fraction of a second by the small, frequent, generic
    /// per-tick damage shake the same beam's own damage triggers. Only a
    /// request at least as strong as what is left of the current shake is
    /// allowed to restart the timer; anything already finished is always
    /// replaced.
    /// </summary>
    private void StartScreenShake(float duration, float strength)
    {
        float now = Time.unscaledTime;
        if (now < damageShakeEndsAt)
        {
            float remainingFraction = 1f - Mathf.Clamp01((now - damageShakeStartedAt) /
                Mathf.Max(0.01f, damageShakeEndsAt - damageShakeStartedAt));
            if (strength < screenShakeStrength * remainingFraction)
                return;
        }

        damageShakeStartedAt = now;
        damageShakeEndsAt = now + duration;
        screenShakeStrength = strength;
    }

    private Vector3 DamageShakeOffset()
    {
        float now = Time.unscaledTime;
        if (now >= damageShakeEndsAt)
            return Vector3.zero;

        float duration = Mathf.Max(0.01f, damageShakeEndsAt - damageShakeStartedAt);
        float strength = 1f - Mathf.Clamp01((now - damageShakeStartedAt) / duration);
        float x = Mathf.PerlinNoise(now * 54f, 2.31f) * 2f - 1f;
        float y = Mathf.PerlinNoise(7.17f, now * 61f) * 2f - 1f;
        return new Vector3(x, y, 0f) * (screenShakeStrength * strength);
    }

    private Vector3 ResolveObstructionSafeEyePosition(Vector3 desiredEyePosition)
    {
        Vector3 castOrigin = playerRoot != null ? playerRoot.position : desiredEyePosition;
        Vector3 castVector = desiredEyePosition - castOrigin;
        float castDistance = castVector.magnitude;
        if (castDistance <= 0.001f)
            return desiredEyePosition;

        Vector3 castDirection = castVector / castDistance;
        float nearestDistance = castDistance;
        int hitCount = Physics.SphereCastNonAlloc(
            castOrigin,
            PlayerMovement.ScaleDistance(obstructionRadius),
            castDirection,
            obstructionHits,
            castDistance,
            obstructionMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = obstructionHits[i].collider;
            if (hitCollider == null || hitCollider.transform.root == playerRoot)
                continue;
            if (hitCollider.GetComponentInParent<NetworkProjectilePhysics>() != null)
                continue;

            nearestDistance = Mathf.Min(nearestDistance, obstructionHits[i].distance);
        }

        if (nearestDistance >= castDistance)
            return desiredEyePosition;

        float safeDistance = Mathf.Max(0f,
            nearestDistance - PlayerMovement.ScaleDistance(obstructionPadding));
        return castOrigin + castDirection * safeDistance;
    }

    private void DisableOtherCamerasAndListeners()
    {
        foreach (Camera otherCamera in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam != null && otherCamera.transform == cam)
                continue;
            otherCamera.enabled = false;
        }

        foreach (AudioListener otherListener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
        {
            if (cam != null && otherListener.transform == cam)
                continue;
            otherListener.enabled = false;
        }
    }

    private void SetCameraComponentsEnabled(bool enabled)
    {
        if (cam == null)
            return;

        if (cam.TryGetComponent<Camera>(out Camera unityCamera))
            unityCamera.enabled = enabled;
        if (cam.TryGetComponent<AudioListener>(out AudioListener listener))
            listener.enabled = enabled;
    }

    private void DeactivateOwnerView()
    {
        if (phonePipeline)
        {
            phonePipeline.renderScale = originalScale;
            phonePipeline = null;
        }
        qualityWindow = 0;
        qualityFrames = fastWindows = 0;
        EndVoidShot();
        if (cursorLockedByThisCamera)
            SetCursorLocked(false);
        isReady = false;
        ownerViewWasUnexpectedlyDisabled = false;
        SetCameraComponentsEnabled(false);
        SetLocalVisualVisibility(false);
        firstPersonArm?.Hide();
    }

    public void RefreshLocalFirstPersonVisuals(string skinId = null)
    {
        if (!string.IsNullOrEmpty(skinId))
            equippedSkinId = skinId;

        if (isOwner && isReady)
        {
            SetLocalVisualVisibility(true);
            GetFirstPersonArm()?.SetSkin(equippedSkinId);
        }
    }

    public void ShowThrowArm(Vector3 aimDirection)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.ShowThrow(aimDirection);
    }

    public void SetBullseyeKnifeActive(bool active, GameObject knifePrefab)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetBullseyeKnifeActive(active, knifePrefab);
    }

    public void ThrowBullseyeKnife(Vector3 aimDirection, GameObject knifePrefab)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.ThrowBullseyeKnife(aimDirection, knifePrefab);
    }

    public void SetChargeSwordActive(bool active, GameObject swordPrefab, GameObject lightningAuraPrefab)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetChargeSwordActive(active, swordPrefab, lightningAuraPrefab);
    }

    public Vector3 GetChargeBallWorldPosition(Vector3 fallback)
    {
        if (!isOwner || !isReady)
            return fallback;
        FirstPersonArmPresentation presentation = GetFirstPersonArm();
        return presentation != null ? presentation.GetChargeBallWorldPosition() : fallback;
    }

    public void SetSliceSwordActive(bool active, GameObject swordPrefab,
        System.Action<Vector3, Vector3> airFractureEmitter = null)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetSliceSwordActive(active, swordPrefab, airFractureEmitter);
    }

    public void SwingSliceSword(Vector3 aimDirection, GameObject swordPrefab)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SwingSliceSword(aimDirection, swordPrefab);
    }

    public void ShowTeleportArm()
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.ShowTeleport();
    }

    public void SetStarArms(bool carrying)
    {
        if (isOwner && isReady) GetFirstPersonArm()?.SetStarActive(carrying);
    }

    public void SetHollowArmsActive(bool active, Vector3 worldTarget)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetHollowActive(active, worldTarget);
    }

    public void SetGrappleArmActive(bool active, Vector3 aimDirection)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetGrappleActive(active, aimDirection);
    }

    public void PlayGrappleYank()
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.PlayGrappleYank();
    }

    public Vector3 GetGrappleArmOrigin()
    {
        return isOwner && isReady && GetFirstPersonArm() != null
            ? GetFirstPersonArm().GrappleOrigin
            : transform.position;
    }

    public void SetMovementArmActive(bool active)
    {
        if (isOwner && isReady)
            GetFirstPersonArm()?.SetMovementActive(active);
    }

    public void SetLookInputSuppressed(bool suppressed)
    {
        if (isOwner)
            lookInputSuppressed = suppressed;
    }

    private FirstPersonArmPresentation GetFirstPersonArm()
    {
        if (firstPersonArm == null && cam != null)
            firstPersonArm = cam.GetComponent<FirstPersonArmPresentation>() ??
                cam.gameObject.AddComponent<FirstPersonArmPresentation>();
        return firstPersonArm;
    }

    public void SetLocalVisualVisibility(bool hiddenFromOwner)
    {
        if (playerRoot == null)
        {
            PlayerMovement movement = GetComponentInParent<PlayerMovement>();
            playerRoot = movement != null ? movement.transform : transform.root;
        }

        if (!hiddenFromOwner)
        {
            localBodyRenderers.Clear();
            localBodyFilter?.SetBodyRenderers(localBodyRenderers);
            return;
        }

        localBodyRenderers.Clear();
        AddRenderer(playerRoot.GetComponent<Renderer>());
        AddRenderersUnder(playerRoot.Find("Visual"));
        AddRenderersUnder(playerRoot.Find("eye"));

        if (cam != null)
        {
            localBodyFilter = cam.GetComponent<LocalPlayerCameraBodyFilter>() ??
                cam.gameObject.AddComponent<LocalPlayerCameraBodyFilter>();
            localBodyFilter.Initialize(cam.GetComponent<Camera>());
            localBodyFilter.SetBodyRenderers(localBodyRenderers);
        }
    }

    private void AddRenderersUnder(Transform visualRoot)
    {
        if (visualRoot == null)
            return;

        foreach (Renderer renderer in visualRoot.GetComponentsInChildren<Renderer>(true))
            AddRenderer(renderer);
    }

    private void AddRenderer(Renderer renderer)
    {
        if (renderer == null || localBodyRenderers.Contains(renderer))
            return;
        localBodyRenderers.Add(renderer);
    }

    public static Vector3 CalculateFirstPersonEyePosition(
        Vector3 playerPosition,
        float yawDegrees,
        Vector3 localEyeOffset)
    {
        return playerPosition + Quaternion.Euler(0f, yawDegrees, 0f) * localEyeOffset;
    }

    public static Quaternion CalculateFirstPersonViewRotation(float pitchDegrees, float yawDegrees)
    {
        return CalculateFirstPersonViewRotation(pitchDegrees, yawDegrees, 0f);
    }

    public static Quaternion CalculateFirstPersonViewRotation(float pitchDegrees, float yawDegrees, float rollDegrees)
    {
        return Quaternion.Euler(pitchDegrees, yawDegrees, rollDegrees);
    }

    public static void ConfigureFirstPersonCamera(Camera unityCamera, float nearClip, float fieldOfView)
    {
        if (unityCamera == null)
            return;

        unityCamera.orthographic = false;
        unityCamera.nearClipPlane = Mathf.Clamp(nearClip, 0.01f, 0.2f);
        unityCamera.fieldOfView = Mathf.Clamp(fieldOfView, 60f, 110f);
    }
}

/// <summary>
/// Hides the owning player's body only for its gameplay camera. Scene view and
/// observer cameras render the normal model, while physics layers stay intact.
/// </summary>
public sealed class LocalPlayerCameraBodyFilter : MonoBehaviour
{
    private readonly List<Renderer> bodyRenderers = new List<Renderer>();
    private readonly Dictionary<Renderer, ShadowCastingMode> renderStates =
        new Dictionary<Renderer, ShadowCastingMode>();
    private Camera ownerCamera;
    private bool filterApplied;
    private Ray renderedRay;
    private int renderedFrame = -2;

    internal bool TryGetRenderedRay(out Ray ray)
    {
        ray = renderedRay;
        return renderedFrame >= Time.frameCount - 1;
    }

    public void Initialize(Camera camera)
    {
        if (ownerCamera != camera) renderedFrame = -2;
        ownerCamera = camera;
    }

    public void SetBodyRenderers(IReadOnlyList<Renderer> renderers)
    {
        RestoreOwnerCameraFilter();
        bodyRenderers.Clear();
        if (renderers == null)
            return;

        for (int i = 0; i < renderers.Count; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer != null && !bodyRenderers.Contains(renderer))
                bodyRenderers.Add(renderer);
        }
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void OnDisable()
    {
        renderedFrame = -2;
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        RestoreOwnerCameraFilter();
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
    {
        if (renderingCamera == ownerCamera)
        {
            renderedRay = renderingCamera.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            renderedFrame = Time.frameCount;
            ApplyOwnerCameraFilter();
        }
    }

    private void OnEndCameraRendering(ScriptableRenderContext context, Camera renderingCamera)
    {
        if (renderingCamera == ownerCamera)
            RestoreOwnerCameraFilter();
    }

    public void ApplyOwnerCameraFilter()
    {
        if (filterApplied)
            return;

        renderStates.Clear();
        foreach (Renderer renderer in bodyRenderers)
        {
            if (renderer == null || renderer.forceRenderingOff)
                continue;
            renderStates[renderer] = renderer.shadowCastingMode;
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
        filterApplied = true;
    }

    public void RestoreOwnerCameraFilter()
    {
        if (!filterApplied)
            return;

        foreach (KeyValuePair<Renderer, ShadowCastingMode> state in renderStates)
        {
            if (state.Key != null)
                state.Key.shadowCastingMode = state.Value;
        }
        renderStates.Clear();
        filterApplied = false;
    }
}
