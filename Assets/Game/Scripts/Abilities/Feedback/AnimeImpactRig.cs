using UnityEngine;

// Consumes confirmed presentation events on the owning view.
public static class AnimeImpactRig
{
    public static float DistanceWeight(float distance, float range) =>
        range > 0f ? Mathf.Clamp01(1f - Mathf.Max(0f, distance) / range) : 0f;

    public static SliceImpactInversionFlash PresentDomainFrame(Camera view, Transform caster, Vector3 focus, int seed)
    {
        if (!view || !caster || !SettingsMenu.ScreenFlashesEnabled) return null;
        Vector3 viewport = view.WorldToViewportPoint(focus);
        var flash = SliceImpactInversionFlash.Show(view, viewport, seed);
        if (flash)
        {
            PlayerHitReaction.For(caster)?.FlashCinematicSilhouette(SliceImpactInversionFlash.Duration);
            HitStopDriver.Request(3f / 60f);
        }
        return flash;
    }

    public static void Present(Cam camera, Vector3 point, float weight, float hitStopSeconds,
        float fovDegrees, bool freezeCamera = false, bool flash = true)
    {
        if (Application.isBatchMode || !camera || !camera.isOwner || !camera.GameplayCamera)
            return;

        weight = Mathf.Clamp01(weight);
        if (weight <= .05f) return;

        if (hitStopSeconds > 0f)
            HitStopDriver.Request(Mathf.Clamp(hitStopSeconds, 2f / 60f, 4f / 60f), freezeCamera);
        if (SettingsMenu.ScreenShakeEnabled)
        {
            camera.CastRecoil(point - camera.GameplayCamera.transform.position, .12f * weight);
            camera.RequestImpactFovPunch(fovDegrees);
        }
        if (flash) ImpactJuice.ScreenFlash(Color.white, .14f * weight, .08f);
    }
}
