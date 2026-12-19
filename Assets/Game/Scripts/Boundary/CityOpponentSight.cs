using UnityEngine;
using UnityEngine.UI;

// A sighting records what the local camera actually saw. While the rival is
// hidden the client reprojects this fixed point, even if the rival has moved.
public struct CityLastSighting
{
    public const float Lifetime = 2f;
    public Vector3 Position { get; private set; }
    private float lastSeen;
    private bool acquired, visible;

    public void Sample(bool canSee, Vector3 point, float time)
    {
        visible = canSee;
        if (!canSee) return;
        acquired = true;
        Position = point;
        lastSeen = time;
    }

    public bool ShowDistantCue(float distance) => acquired && visible && distance >= 18f && distance <= 85f;

    public float Opacity(float time) => acquired && !visible
        ? Mathf.Clamp01(1f - (time - lastSeen) / Lifetime) : 0f;
}

public sealed partial class BoundaryHUD
{
    private CityLastSighting sighting;
    private Camera sightCamera;
    private BoundaryPlayerState seenRival;
    private RectTransform sightMarker;
    private CanvasGroup sightAlpha;
    private GameObject lastSeenVisual, distantVisual;
    private readonly RaycastHit[] sightObstacles = new RaycastHit[12];
    private float nextSightSample;

    private void UpdateLastSighting()
    {
        if (!BoundarySkyline.Enabled || Application.isBatchMode || localState == null ||
            !localState.isOwner || match == null || match.Phase == BoundaryPhase.Waiting ||
            localState.CurrentHealth <= 0f)
        {
            sighting = default;
            seenRival = null;
            if (sightAlpha != null) sightAlpha.alpha = 0f;
            return;
        }

        float now = Time.unscaledTime;
        if (now >= nextSightSample)
        {
            nextSightSample = now + 0.10f;
            if (sightCamera == null || !sightCamera.isActiveAndEnabled)
                sightCamera = Camera.main;
            BoundaryPlayerState.TryGetOpponent(localState, out var rival);
            if (seenRival != rival) sighting = default;
            seenRival = rival;
            if (rival == null || rival.CurrentHealth <= 0f) sighting = default;
            else if (sightCamera != null)
            {
                Vector3 point = rival.transform.position;
                bool visible = CanSeeRivalPoint(point);
                if (!visible)
                {
                    point += Vector3.up * (PlayerMovement.StandingCenterHeight * 0.68f);
                    visible = CanSeeRivalPoint(point);
                }
                sighting.Sample(visible, point, now);
            }
        }
        bool distant = sightCamera != null && sighting.ShowDistantCue(
            Vector3.Distance(sightCamera.transform.position, sighting.Position));
        float alpha = distant ? 0.92f : sighting.Opacity(now);
        if (alpha <= 0f || sightCamera == null || !sightCamera.isActiveAndEnabled)
        {
            if (sightAlpha != null) sightAlpha.alpha = 0f;
            return;
        }
        var safe = (RectTransform)safeAreaRoot;
        Vector3 screen = sightCamera.WorldToScreenPoint(sighting.Position);
        if (screen.z <= 0f || !RectTransformUtility.RectangleContainsScreenPoint(safe, screen))
        {
            if (sightAlpha != null) sightAlpha.alpha = 0f;
            return;
        }
        if (sightMarker == null) CreateSightMarker(safe);
        RectTransformUtility.ScreenPointToWorldPointInRectangle(safe, screen, null, out var markerWorld);
        if (distantVisual.activeSelf != distant)
        {
            distantVisual.SetActive(distant);
            lastSeenVisual.SetActive(!distant);
        }
        sightMarker.position = markerWorld;
        sightAlpha.alpha = alpha;
    }

    private bool CanSeeRivalPoint(Vector3 point)
    {
        Vector3 viewport = sightCamera.WorldToViewportPoint(point);
        if (viewport.z <= 0f || viewport.x <= 0f || viewport.x >= 1f || viewport.y <= 0f || viewport.y >= 1f)
            return false;
        Vector3 origin = sightCamera.transform.position;
        Vector3 delta = point - origin;
        if (delta.sqrMagnitude > 85f * 85f) return false;
        int hits = Physics.RaycastNonAlloc(origin, delta.normalized, sightObstacles,
            delta.magnitude, 1 << 3, QueryTriggerInteraction.Ignore);
        if (hits == sightObstacles.Length) return false;
        for (int i = 0; i < hits; i++)
            if (!BoundarySkyline.IsPressureGlass(sightObstacles[i].collider)) return false;
        return true;
    }

    private void CreateSightMarker(RectTransform parent)
    {
        sightMarker = CreateRect(parent, "Last seen position");
        sightAlpha = sightMarker.gameObject.AddComponent<CanvasGroup>();
        sightAlpha.blocksRaycasts = false;
        sightAlpha.interactable = false;
        var amber = new Color(1f, 0.76f, 0.28f);
        var anchor = new Vector2(0.5f, 0.5f);
        var last = CreateRect(sightMarker, "Lost contact");
        lastSeenVisual = last.gameObject;
        var far = CreateRect(sightMarker, "Visible distant opponent");
        distantVisual = far.gameObject;
        distantVisual.SetActive(false);
        // A small chevron above the body leaves the target and aim reticle clear.
        for (int side = -1; side <= 1; side += 2)
        {
            var tick = CreateImage(far, "Sight tick", new Color(0.56f, 1f, 0.98f));
            tick.raycastTarget = false;
            SetRect(tick.rectTransform, anchor, new Vector2(side * 4f, 23f), new Vector2(10f, 3f));
            tick.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side * 35f);
            var edge = tick.gameObject.AddComponent<Shadow>();
            edge.effectColor = Color.black;
            edge.effectDistance = new Vector2(1.5f, -1.5f);
        }
        for (int i = 0; i < 4; i++)
        {
            Quaternion rotation = Quaternion.Euler(0f, 0f, 45f + i * 90f);
            var stroke = CreateImage(last, "Bracket", amber);
            stroke.raycastTarget = false;
            SetRect(stroke.rectTransform, anchor, rotation * (Vector3.up * 9f), new Vector2(10f, 2.5f));
            stroke.rectTransform.localRotation = rotation;
        }
        var caption = CreateText(last, "LAST SEEN", 15, TextAnchor.MiddleCenter, amber);
        SetRect(caption.rectTransform, anchor, new Vector2(0f, -24f), new Vector2(100f, 20f));
        var shadow = caption.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1f, -1f);
    }
}
