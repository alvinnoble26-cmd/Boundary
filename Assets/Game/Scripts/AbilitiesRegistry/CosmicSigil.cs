using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CosmicSigil : MaskableGraphic
{
    public AbilityId ability;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = GetPixelAdjustedRect();
        Vector2 origin = bounds.center;
        float radius = Mathf.Min(bounds.width,bounds.height) * 0.40f;
        if (radius <= 0) return;
        int id = (int)ability;
        int points = 3 + id % 6;
        float tilt = id * 0.34f;
        Vector2 Point(float angle,float distance) =>
            origin + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)) * (radius * distance);
        for (int i=0;i<points;i++)
        {
            float a = tilt + i * 2f*Mathf.PI/points;
            float b = a + 2f*Mathf.PI/points;
            Stroke(mesh,Point(a,1),Point(b,1),radius * 0.09f);
            if ((id & 1) == 0) Stroke(mesh,Point(a,0.88f),Point(b,0.29f),radius * 0.07f);
            else Stroke(mesh,Point(a,0.45f),Point(a,0.76f),radius * 0.10f);
        }
        Stroke(mesh,Point(tilt,0.4f),Point(tilt+Mathf.PI,0.4f),radius*0.14f);
    }

    private void Stroke(VertexHelper mesh,Vector2 a,Vector2 b,float width)
    {
        Vector2 n = Vector2.Perpendicular((b-a).normalized)*width;
        int i = mesh.currentVertCount;
        mesh.AddVert(a-n,color,Vector2.zero); mesh.AddVert(a+n,color,Vector2.zero);
        mesh.AddVert(b+n,color,Vector2.zero); mesh.AddVert(b-n,color,Vector2.zero);
        mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
    }
}
