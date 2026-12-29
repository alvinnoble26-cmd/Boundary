using UnityEngine;

// Copy only the winner's visual meshes. Gameplay authority and physics stay on the original player.
internal sealed class ArenaVictoryPose : MonoBehaviour
{
    private Transform actor, prop, glint;
    private Camera lens;
    private string skin;
    private Quaternion facing, bladeRotation;
    private Vector3 origin, bladeOffset, landing, bodyCenter;
    private bool onPodium;
    private Material gleam, podium, rim;
    private float size;
    private int ascentPose;

    internal void Initialize(string id, Transform winner, RenderTexture target, int pane = 0)
    {
        skin = id;
        var appearance = winner.GetComponent<AscentAppearance>();
        // Keep Ascent portraits clear of the live objective even in a single-pane duel.
        onPodium = pane != 0 || appearance;
        ascentPose = appearance && PlayerPrefs.GetInt("ascent.motion",1)!=0 ? appearance.Pose : 0;
        origin = winner.position;
        facing = Quaternion.Euler(0,winner.eulerAngles.y,0);
        actor = new GameObject("Winner pose").transform;
        actor.SetParent(transform,false);
        actor.SetPositionAndRotation(origin,facing);
        var tilt = winner.Find("Visual/Tilt");
        var model = tilt ? tilt.Find(id == "beard" ? "Capsule" : "EquippedSkin") : null;
        if (!model && tilt) model = tilt.Find("Capsule");
        if (model && !model.gameObject.activeSelf) model = tilt.Find("EquippedSkin");
        if (model && model.TryGetComponent<AscentSuit>(out var suit))
        {
            // Keep moving parts alive independently of the network fighter and
            // leave transient team outlines and hit flashes in the arena.
            var copy=AscentSuit.Create(actor,suit.Style).transform;
            PlayerMovement.UprightPartPose(winner,tilt,model,out var location,out var rotation);
            copy.SetPositionAndRotation(location,rotation);
            copy.localScale=model.lossyScale;
        }
        else if (model) CopyMeshes(model,actor,winner,tilt);
        var eye = winner.Find("eye");
        if (eye && !eye.gameObject.activeSelf) eye = null;
        if (id=="beard" && eye) CopyMeshes(eye,actor,winner,tilt);
        var bounds = new Bounds(origin,Vector3.one);
        foreach (var part in actor.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(part.bounds);
        size = Mathf.Max(1,bounds.extents.y);
        bodyCenter = actor.InverseTransformPoint(bounds.center);
        Vector3 glintWorld = bounds.center;
        if (eye) PlayerMovement.UprightPartPose(winner,tilt,eye,out glintWorld,out _);
        Vector3 glintPoint = actor.InverseTransformPoint(glintWorld);
        if (onPodium)
        {
            // A winning player may be inside the Dyson ignition or behind a wall.
            // Stage only the copied meshes above the open central void.
            origin = new Vector3(pane*12f,112f,32f);
            facing = Quaternion.identity;
            actor.SetPositionAndRotation(origin,facing);
            float floorY = origin.y + bodyCenter.y - bounds.extents.y;
            bool cyan = winner.GetComponent<BoundaryPlayerState>().Seat > 0;
            podium = SkinAssetCatalog.CreateRuntimeColorMaterial("Victory podium",new Color(.045f,.065f,.14f),.55f,.4f);
            rim = SkinAssetCatalog.CreateRuntimeColorMaterial("Victory rim",
                cyan ? new Color(.08f,.8f,1.4f) : new Color(1.4f,.4f,.04f),.4f,0,true);
            Disc(podium, floorY, 4.6f, .18f);
            Disc(rim, floorY-.16f*size, 4.65f, .05f);
        }
        landing = origin + facing * new Vector3(size*1.5f,-size*.8f,.4f*size);
        if (onPodium) landing.y = origin.y + bodyCenter.y - bounds.extents.y;
        else if (Physics.Raycast(landing+Vector3.up*size,Vector3.down,out var floor,size*3,1<<3))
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
        glint.localPosition = glintPoint + Vector3.forward*.2f*size;
        lens = new GameObject("Arena victory camera").AddComponent<Camera>();
        lens.transform.SetParent(transform,false);
        lens.targetTexture = target;
        lens.nearClipPlane = .05f;
        lens.farClipPlane = 750;
        lens.fieldOfView = 43;
        Pose(0);
    }

    private void Disc(Material material,float top,float diameter,float height)
    {
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.GetComponent<Collider>().enabled = false;
        disc.GetComponent<Renderer>().sharedMaterial = material;
        disc.transform.SetParent(transform,false);
        disc.transform.position = new Vector3(origin.x,top-height*size*.5f,origin.z);
        disc.transform.localScale = new Vector3(diameter,height*.5f,diameter)*size;
    }

    private void CopyMeshes(Transform source,Transform parent,Transform winner,Transform tilt)
    {
        if (source.GetComponent<PlayerOutlineCloneMarker>() || source.GetComponent<PlayerHitFlashCloneMarker>()) return;
        var node = new GameObject(source.name).transform;
        node.SetParent(parent,false);
        PlayerMovement.UprightPartPose(winner,tilt,source,out var position,out var rotation);
        node.SetPositionAndRotation(position,rotation);
        var scale = source.lossyScale;
        var p = parent.lossyScale;
        node.localScale = new Vector3(scale.x/p.x,scale.y/p.y,scale.z/p.z);
        if (source.TryGetComponent<MeshFilter>(out var mesh) && source.TryGetComponent<MeshRenderer>(out var renderer))
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }
        if (source.name == "Firebrand Sword") prop = node;
        foreach (Transform child in source) if (child.gameObject.activeSelf) CopyMeshes(child,node,winner,tilt);
    }

    internal void Pose(float time)
    {
        float t = Mathf.Clamp01((time-.5f)/1.45f);
        float arc = 4*t*(1-t);
        if (ascentPose > 0)
        {
            AscentStyle.Victory(ascentPose,t,out var displacement,out var rotation);
            actor.position = origin+facing*(size*displacement);
            actor.rotation = facing*rotation;
        }
        else if (skin=="nova")
        {
            float turn = Mathf.SmoothStep(0,1,t);
            actor.position = origin+facing*new Vector3(.55f*Mathf.Sin(turn*2*Mathf.PI),1.2f*arc,-.3f*arc)*size;
            actor.rotation = facing*Quaternion.Euler(-12*arc,720*turn,30*arc);
        }
        else if (skin=="ember")
        {
            float leap = Mathf.Clamp01(t*1.28f);
            float bounce = Mathf.Sin(Mathf.PI*leap);
            float land = Mathf.Sin(Mathf.Clamp01((t-.78f)/.22f)*Mathf.PI);
            actor.position = origin + Vector3.up*size*(1.34f*bounce-.19f*land);
            actor.rotation = facing*Quaternion.Euler(360*Mathf.SmoothStep(0,1,leap)+22*land,0,-23*bounce);
        }
        else if (skin=="turtle")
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
        if (onPodium)
        {
            // Keep the jumping performer in the narrow frame at the top of the arc.
            focus = actor.TransformPoint(bodyCenter);
            if (prop)
            {
                focus = Vector3.Lerp(focus,prop.position,.35f);
                offset *= 1.16f + .22f*arc;
            }
        }
        if (!onPodium && Physics.SphereCast(focus,.12f,offset.normalized,out var hit,offset.magnitude,1<<3))
            offset = offset.normalized*Mathf.Max(.22f,hit.distance-.12f);
        lens.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
    }

    private void OnDestroy()
    {
        if (lens) lens.targetTexture = null;
        Destroy(gleam);
        if (podium) Destroy(podium);
        if (rim) Destroy(rim);
    }
}
