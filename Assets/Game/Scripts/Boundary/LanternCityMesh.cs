using System.Collections.Generic;
using UnityEngine;

// One mesh and one material per cullable or independently falling section.
// UV0 measures surface distance in world units. UV1 selects the finish in the city atlas shader.
internal enum CityFinish { Obsidian, Titanium, Windows, Panel, Cyan, Magenta, Orange, Graphite, Reactor, Cable, Deck, Crosswalk }

internal sealed class LanternCityMesh
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector2> uv = new List<Vector2>();
    private readonly List<Vector2> finish = new List<Vector2>();
    private readonly List<int> indices = new List<int>();

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, CityFinish surface)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        float w = (b-a).magnitude, h = (d-a).magnitude;
        uv.Add(Vector2.zero); uv.Add(new Vector2(w,0)); uv.Add(new Vector2(w,h)); uv.Add(new Vector2(0,h));
        for (int j = 0; j < 4; j++) finish.Add(new Vector2((int)surface, 0));
        indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        indices.Add(i); indices.Add(i+2); indices.Add(i+3);
    }

    // Bevelled extrusion. Clipped corners catch the warm rim under grazing light.
    public void Panel(Matrix4x4 pose, Vector3 size, CityFinish surface,float maxCorner=0.19f)
    {
        float x=size.x/2, y=size.y/2, z=size.z/2;
        float cut = Mathf.Min(maxCorner, Mathf.Min(x,z)*0.3f);
        Vector3 last = new Vector3(-x,0,-z+cut);
        for (int i=0; i<8; i++)
        {
            Vector3 next;
            switch(i)
            {
                case 0: next=new Vector3(-x+cut,0,-z); break;
                case 1: next=new Vector3(x-cut,0,-z); break;
                case 2: next=new Vector3(x,0,-z+cut); break;
                case 3: next=new Vector3(x,0,z-cut); break;
                case 4: next=new Vector3(x-cut,0,z); break;
                case 5: next=new Vector3(-x+cut,0,z); break;
                case 6: next=new Vector3(-x,0,z-cut); break;
                default: next=new Vector3(-x,0,-z+cut); break;
            }
            Vector3 up=Vector3.up*y;
            Vector3 a=pose.MultiplyPoint3x4(last-up), b=pose.MultiplyPoint3x4(next-up);
            Vector3 c=pose.MultiplyPoint3x4(next+up), d=pose.MultiplyPoint3x4(last+up);
            Quad(b,a,d,c,surface);
            last=next;
        }
        // Three rectangles/trapezoids close each octagonal cap without internal faces.
        for (int sign=-1; sign<=1; sign+=2)
        {
            float sy=sign*y;
            CapStrip(pose, -z, -z+cut, x-cut,x,sy,sign,surface);
            CapStrip(pose, -z+cut,z-cut,x,x,sy,sign,surface);
            CapStrip(pose, z-cut,z,x,x-cut,sy,sign,surface);
        }
    }

    private void CapStrip(Matrix4x4 m,float z0,float z1,float x0,float x1,float y,int side,CityFinish s)
    {
        Vector3 a=m.MultiplyPoint3x4(new Vector3(-x0,y,z0)), b=m.MultiplyPoint3x4(new Vector3(-x1,y,z1));
        Vector3 c=m.MultiplyPoint3x4(new Vector3(x1,y,z1)), d=m.MultiplyPoint3x4(new Vector3(x0,y,z0));
        if (side>0) Quad(a,b,c,d,s); else Quad(d,c,b,a,s);
    }

    public void Panel(Vector3 p, Vector3 size, CityFinish finish,float maxCorner=0.19f)
    {
        Panel(Matrix4x4.Translate(p),size,finish,maxCorner);
    }

    public void Beam(Vector3 a, Vector3 b,float thickness,CityFinish s)
    {
        Vector3 v=b-a;
        Panel(Matrix4x4.TRS((a+b)*0.5f,Quaternion.FromToRotation(Vector3.up,v.normalized),Vector3.one),
            new Vector3(thickness,v.magnitude,thickness),s);
    }

    // Revolved architectural shell. Two matching profiles also make spheres,
    // machined annuli, flared crowns and needle spires without primitive objects.
    public void Shell(Matrix4x4 pose, float lowerY, float upperY, float lowerRadius,
        float upperRadius, CityFinish surface, int sides=16)
    {
        for (int i=0; i<sides; i++)
        {
            float a=(i+0.5f)*Mathf.PI*2/sides, b=(i+1.5f)*Mathf.PI*2/sides;
            Vector3 u=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            Vector3 v=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
            Quad(pose.MultiplyPoint3x4(v*lowerRadius+Vector3.up*lowerY),
                pose.MultiplyPoint3x4(u*lowerRadius+Vector3.up*lowerY),
                pose.MultiplyPoint3x4(u*upperRadius+Vector3.up*upperY),
                pose.MultiplyPoint3x4(v*upperRadius+Vector3.up*upperY),surface);
        }
    }

    public void Belt(Matrix4x4 pose,float y,float radius,float thickness,CityFinish finish,int sides=24)
    {
        Shell(pose,y-thickness,y,radius-thickness,radius,finish,sides);
        Shell(pose,y,y+thickness,radius,radius-thickness,finish,sides);
    }

    public Mesh MakeMesh(string label)
    {
        var mesh=new Mesh {name=label};
        if(vertices.Count>65535) mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices); mesh.SetUVs(0,uv); mesh.SetUVs(1,finish); mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
        return mesh;
    }

    public Mesh Attach(Transform root,Material material)
    {
        var mesh=MakeMesh("Alien metropolis • "+root.name);
        root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=root.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=material;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        return mesh;
    }
}
