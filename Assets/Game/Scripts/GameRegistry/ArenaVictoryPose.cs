using UnityEngine;

// Copy only the winner's visual meshes. Gameplay authority and physics stay on the original player.
internal sealed class ArenaVictoryPose : MonoBehaviour
{
    private Transform actor, prop, glint;
    private Camera lens;
    private string skin;
    private Quaternion facing, bladeRotation;
    private Vector3 origin, bladeOffset, landing;
    private Material gleam;
    private float size;

    internal void Initialize(string id, Transform winner, RenderTexture target)
    {
        skin = id;
        origin = winner.position;
        facing = Quaternion.Euler(0,winner.eulerAngles.y,0);
        actor = new GameObject("Winner pose").transform;
        actor.SetParent(transform,false);
        actor.SetPositionAndRotation(origin,facing);
        var tilt = winner.Find("Visual/Tilt");
        var model = tilt ? tilt.Find(id == "beard" ? "Capsule" : "EquippedSkin") : null;
        if (!model && tilt) model = tilt.Find("Capsule");
        if (model) CopyMeshes(model,actor);
        var eye = winner.Find("eye");
        if (id=="beard" && eye) CopyMeshes(eye,actor);
        var bounds = new Bounds(origin,Vector3.one);
        foreach (var part in actor.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(part.bounds);
        size = Mathf.Max(1,bounds.extents.y);
        landing = origin + facing * new Vector3(size*1.5f,-size*.8f,.4f*size);
        if (Physics.Raycast(landing+Vector3.up*size,Vector3.down,out var floor,size*3,1<<3))
            landing = floor.point;
        if (prop)
        {
            bladeOffset = prop.position-origin;
            bladeRotation = prop.rotation;
            prop.SetParent(transform,true);
        }
        gleam = SkinAssetCatalog.CreateRuntimeColorMaterial("Visor glint",new Color(1.4f,2f,2.6f),.4f,0,true);
        glint = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
        glint.GetComponent<Collider>().enabled = false;
        glint.GetComponent<Renderer>().sharedMaterial = gleam;
        glint.SetParent(actor,false);
        glint.localPosition = Quaternion.Inverse(facing)*((eye ? eye.position : bounds.center)-origin) + Vector3.forward*.2f*size;
        lens = new GameObject("Arena victory camera").AddComponent<Camera>();
        lens.transform.SetParent(transform,false);
        lens.targetTexture = target;
        lens.nearClipPlane = .05f;
        lens.farClipPlane = 750;
        lens.fieldOfView = 43;
        Pose(0);
    }

    private void CopyMeshes(Transform source,Transform parent)
    {
        var node = new GameObject(source.name).transform;
        node.SetParent(parent,false);
        node.SetPositionAndRotation(source.position,source.rotation);
        var scale = source.lossyScale;
        var p = parent.lossyScale;
        node.localScale = new Vector3(scale.x/p.x,scale.y/p.y,scale.z/p.z);
        if (source.TryGetComponent<MeshFilter>(out var mesh) && source.TryGetComponent<MeshRenderer>(out var renderer))
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }
        if (source.name == "Firebrand Sword") prop = node;
        foreach (Transform child in source) if (child.gameObject.activeSelf) CopyMeshes(child,node);
    }

    internal void Pose(float time)
    {
        float t = Mathf.Clamp01((time-.5f)/1.45f);
        float arc = 4*t*(1-t);
        if (skin=="turtle")
        {
            actor.position = origin+Vector3.up*size*(1.9f*arc-.16f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(time/.5f)));
            actor.rotation = facing*Quaternion.Euler(16*arc,360*Mathf.SmoothStep(0,1,t),-15*arc);
        }
        else if (skin=="sun_ducker" && prop)
        {
            prop.position = Vector3.Lerp(origin+bladeOffset,landing+Vector3.up*size*.82f,t)+Vector3.up*arc*size*2.3f;
            prop.rotation = Quaternion.AngleAxis(540*t,facing*Vector3.forward)*bladeRotation;
        }
        else actor.rotation = facing*Quaternion.Euler(0,24*Mathf.Sin(time*1.5f),0);
        float flash = Mathf.Clamp01(1-Mathf.Abs(time-1.46f)/.22f);
        glint.gameObject.SetActive(skin=="beard" && flash>0);
        glint.localScale = new Vector3(.75f,.105f,.1f)*(flash*size);
        Vector3 focus = origin + Vector3.up*(size*(.26f+(skin=="turtle" ? arc*.72f : 0)));
        Vector3 offset = facing*new Vector3(1.8f-time*.37f,.84f,3.9f)*size;
        if (Physics.SphereCast(focus,.12f,offset.normalized,out var hit,offset.magnitude,1<<3))
            offset = offset.normalized*Mathf.Max(.22f,hit.distance-.12f);
        lens.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
    }

    private void OnDestroy()
    {
        if (lens) lens.targetTexture = null;
        Destroy(gleam);
    }
}
