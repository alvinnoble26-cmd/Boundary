using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CircleGraphic : MaskableGraphic, ICanvasRaycastFilter
{
    [SerializeField, Range(16, 128)] private int segments = 64;

    private float fill=1;
    public float VerticalFill
    {
        get => fill;
        set { if(fill!=value){fill=value; SetVerticesDirty();} }
    }

    public bool StretchToRect { get; set; }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();

        Rect drawingRect = GetPixelAdjustedRect();
        Vector2 center = drawingRect.center;
        Vector2 radii = StretchToRect ? drawingRect.size * 0.5f
            : Vector2.one * (Mathf.Min(drawingRect.width, drawingRect.height) * 0.5f);
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;
        float cut=Mathf.Lerp(-1f,1f,fill);
        vertex.position=center+Vector2.up*Mathf.Min(0,cut)*radii.y;
        vertex.uv0 = new Vector2(0.5f, 0.5f);
        vertexHelper.AddVert(vertex);

        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            direction.y=Mathf.Min(direction.y,cut);
            vertex.position = center + Vector2.Scale(direction, radii);
            vertex.uv0 = direction * 0.5f + Vector2.one * 0.5f;
            vertexHelper.AddVert(vertex);
        }

        for (int i = 1; i <= segments; i++)
            vertexHelper.AddTriangle(0, i, i + 1);
    }

    public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform, screenPoint, eventCamera, out Vector2 localPoint))
            return false;

        Rect rect = rectTransform.rect;
        if (StretchToRect)
        {
            if (rect.width <= 0f || rect.height <= 0f) return false;
            Vector2 delta = localPoint - rect.center;
            return new Vector2(delta.x * 2f / rect.width, delta.y * 2f / rect.height).sqrMagnitude <= 1f;
        }
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
        return (localPoint - rect.center).sqrMagnitude <= radius * radius;
    }
}
