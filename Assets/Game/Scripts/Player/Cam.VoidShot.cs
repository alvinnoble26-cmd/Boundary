using UnityEngine;
using UnityEngine.UI;

public partial class Cam
{
    public const float VoidImpactTime = .32f;
    public const float VoidExpansionTime = .39f;
    public const float VoidShotDuration = 2f;
    private const float VoidWideTime = .86f;
    private const float VoidReturnTime = 1.65f;

    private Transform voidShotCaster;
    private Vector3 voidShotOrigin;
    private Vector3 voidShotHeading;
    private float voidShotStartedAt;
    private int voidShotSeed;
    private bool voidImpactPlayed;
    private bool restoreBodyFilter;
    private SliceImpactInversionFlash voidImpact;
    private GameObject voidSkipOverlay;

    internal bool VoidShotActive => voidShotCaster &&
        Time.unscaledTime - voidShotStartedAt < VoidShotDuration;

    internal void BeginVoidShot(Transform caster, Vector3 domainGround, int seed)
    {
        if (!isOwner || !isReady || !caster || !SettingsMenu.ScreenShakeEnabled) return;
        if (voidShotCaster == caster && voidShotSeed == seed) return;
        EndVoidShot();
        voidShotCaster = caster;
        voidShotOrigin = caster.position;
        voidShotHeading = Vector3.ProjectOnPlane(domainGround - voidShotOrigin, Vector3.up).normalized;
        if (voidShotHeading.sqrMagnitude < .1f) voidShotHeading = caster.forward;
        voidShotSeed = seed;
        voidShotStartedAt = Time.unscaledTime;
        restoreBodyFilter = localBodyFilter && localBodyFilter.enabled;
        if (restoreBodyFilter) localBodyFilter.enabled = false;
        if (playerRoot && playerRoot.TryGetComponent<PlayerAbilities>(out var abilities))
            abilities.CancelHeldInputForVoidShot();
        firstPersonArm?.SetCinematicHidden(true);
        ShowVoidSkip();
        HitStopDriver.BeginVoidHold();
    }

    private void UpdateVoidShot()
    {
        if (!voidSkipOverlay) return;
        if (!VoidShotActive)
        {
            EndVoidShot();
            return;
        }

        float age = Time.unscaledTime - voidShotStartedAt;
        SampleVoidShot(age, voidShotOrigin, voidShotHeading,
            out var eye, out var focus, out var fov);
        if (Physics.Linecast(focus, eye, out var wall, 1 << 3, QueryTriggerInteraction.Ignore))
            eye = Vector3.MoveTowards(wall.point, focus, .12f);
        var camera = GameplayCamera;
        if (!camera || (focus - eye).sqrMagnitude < .01f)
        {
            EndVoidShot();
            return;
        }
        float weight = Mathf.SmoothStep(0f, 1f, age / .14f) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(VoidReturnTime, VoidShotDuration, age)));
        cam.SetPositionAndRotation(Vector3.Lerp(cam.position, eye, weight),
            Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(focus - eye), weight));
        camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, fov, weight);

        if (voidImpactPlayed || age < VoidImpactTime) return;
        voidImpactPlayed = true;
        if (age < VoidImpactTime + .18f)
            voidImpact = AnimeImpactRig.PresentDomainFrame(camera, voidShotCaster, focus, voidShotSeed);
    }

    // The prerendered opening samples this same camera move on its delivery clock.
    public static void SampleVoidShot(float age, Vector3 caster, Vector3 heading,
        out Vector3 eye, out Vector3 focus, out float fov)
    {
        float push = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, VoidImpactTime, age));
        float expand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(VoidExpansionTime, VoidWideTime, age));
        Vector3 side = Vector3.Cross(Vector3.up, heading);
        focus = caster + Vector3.up * Mathf.Lerp(.68f, 1.5f, expand) + side * .12f;
        eye = focus + heading * Mathf.Lerp(3.5f - 1.9f * push, 7.8f, expand) +
            side * Mathf.Lerp(1.65f, -2.85f, expand) + Vector3.up * (.2f + 2.25f * expand);
        fov = Mathf.Lerp(61f - 16f * push, 81f, expand);
    }

    private void ShowVoidSkip()
    {
        voidSkipOverlay = new GameObject("Void cutscene", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = voidSkipOverlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = voidSkipOverlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;

        var blocker = EZ.Img(voidSkipOverlay.transform, "Cinematic input", null, Color.clear);
        EZ.Stretch(blocker.rectTransform);
        blocker.raycastTarget = true;
        var safe = new GameObject("Safe area", typeof(RectTransform));
        safe.transform.SetParent(voidSkipOverlay.transform, false);
        safe.AddComponent<SafeAreaFitter>();
        var skip = EZRestyle.MakeButton(safe.transform, "Skip", "Skip", new Vector2(190, 80),
            EZRestyle.Variant.Secondary, EndVoidShot);
        var rect = (RectTransform)skip.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.right;
        rect.anchoredPosition = new Vector2(-26, 26);
    }

    private void EndVoidShot()
    {
        if (voidSkipOverlay)
        {
            HitStopDriver.EndVoidHold();
            firstPersonArm?.SetCinematicHidden(false);
            voidSkipOverlay.SetActive(false);
            Destroy(voidSkipOverlay);
        }
        if (voidImpact) Destroy(voidImpact.gameObject);
        if (restoreBodyFilter && localBodyFilter) localBodyFilter.enabled = true;
        voidSkipOverlay = null;
        voidShotCaster = null;
        voidImpact = null;
        voidImpactPlayed = false;
        restoreBodyFilter = false;
    }
}
