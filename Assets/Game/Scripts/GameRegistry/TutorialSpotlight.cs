using UnityEngine;
using UnityEngine.UI;

/// <summary>Dimming panels leave a rectangular opening over the real control.</summary>
internal sealed class TutorialSpotlight
{
    private readonly RectTransform root;
    private readonly bool blockOutside;
    private readonly Image[] shades = new Image[4];
    private readonly RectTransform[] edges = new RectTransform[4];
    private readonly CanvasGroup outline;
    internal static readonly Color Signal = new(.30f, .96f, 1f);

    internal TutorialSpotlight(RectTransform root, bool blockOutside)
    {
        this.root = root;
        this.blockOutside = blockOutside;
        var dim = new Color(.006f, .009f, .027f, blockOutside ? .84f : .68f);
        for (int i = 0; i < shades.Length; i++)
        {
            var shade = EZ.Img(root, "Tutorial shade", null, dim);
            shade.raycastTarget = blockOutside;
            shades[i] = shade;
        }
        var frame = new GameObject("Tutorial spotlight edge", typeof(RectTransform), typeof(CanvasGroup));
        frame.transform.SetParent(root, false);
        EZ.Stretch((RectTransform)frame.transform);
        outline = frame.GetComponent<CanvasGroup>();
        outline.blocksRaycasts = false;
        for (int i = 0; i < edges.Length; i++)
        {
            var edge = EZ.Img((RectTransform)frame.transform, "Cyan edge", null, Signal);
            edge.raycastTarget = false;
            edges[i] = edge.rectTransform;
        }
    }

    internal void Focus(RectTransform target, bool allowInputOutside = false)
    {
        if (!target || !target.gameObject.activeInHierarchy)
        {
            Hide();
            return;
        }
        var bounds = ToLocalRect(target);
        Focus(bounds.center, bounds.size + Vector2.one * 18f, allowInputOutside);
    }

    internal void Focus(Vector2 center, Vector2 size, bool allowInputOutside = false)
    {
        Rect outer = root.rect;
        Vector2 min = Vector2.Max(outer.min, center - size * .5f);
        Vector2 max = Vector2.Min(outer.max, center + size * .5f);
        if (max.x <= min.x || max.y <= min.y)
        {
            Hide();
            return;
        }
        foreach (var shade in shades)
        {
            shade.raycastTarget = blockOutside && !allowInputOutside;
            shade.gameObject.SetActive(true);
        }
        outline.gameObject.SetActive(true);
        Place(shades[0].rectTransform, outer.xMin, outer.yMin, min.x, outer.yMax);
        Place(shades[1].rectTransform, max.x, outer.yMin, outer.xMax, outer.yMax);
        Place(shades[2].rectTransform, min.x, outer.yMin, max.x, min.y);
        Place(shades[3].rectTransform, min.x, max.y, max.x, outer.yMax);
        const float stroke = 5f;
        Place(edges[0], min.x, min.y, max.x, min.y + stroke);
        Place(edges[1], min.x, max.y - stroke, max.x, max.y);
        Place(edges[2], min.x, min.y, min.x + stroke, max.y);
        Place(edges[3], max.x - stroke, min.y, max.x, max.y);
        outline.alpha = EZTheme.MotionEnabled ? .82f + .18f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;
    }

    internal void Hide()
    {
        foreach (var shade in shades) shade.gameObject.SetActive(false);
        outline.gameObject.SetActive(false);
    }

    private Rect ToLocalRect(RectTransform target)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root,
            RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.min)), null, out var min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root,
            RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.max)), null, out var max);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
        rect.anchoredPosition = new Vector2((left + right) * .5f, (bottom + top) * .5f) - root.rect.center;
        rect.sizeDelta = new Vector2(right - left, top - bottom);
    }
}
