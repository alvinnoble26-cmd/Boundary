using UnityEngine;

public sealed class ColiseumResonancePillar : MonoBehaviour
{
    private int ring;
    private Renderer[] accents;
    private MaterialPropertyBlock properties;
    private Material districtGeometry;
    private int districtProperty;
    private int previous = int.MinValue;
    internal static readonly Color Cyan = new(0.05f, 1.2f, 1.7f);
    internal static readonly Color Orange = new(2f, 0.42f, 0.08f);

    internal static void Build(ColiseumGeometry geometry)
    {
        if (!geometry.Visuals) return;
        for (int ring = 0; ring < 3; ring++)
        {
            var pillar = new GameObject("Resonance Pillar " + (ring + 1)).AddComponent<ColiseumResonancePillar>();
            pillar.transform.SetParent(geometry.Root, false);
            pillar.transform.localPosition = DomainOverthrowRules.LocalPillar(ring);
            pillar.ring = ring;
            pillar.districtGeometry = geometry.PackedOpaque();
            pillar.districtProperty = Shader.PropertyToID("_DomainDistrict" + ring);
            pillar.properties = new MaterialPropertyBlock();
            pillar.accents = new Renderer[10];
            for (int i = 0; i < pillar.accents.Length; i++)
            {
                bool trim = i >= 2;
                float angle = (i - 2) * 45f;
                var shape = GameObject.CreatePrimitive(trim ? PrimitiveType.Cube : PrimitiveType.Cylinder);
                var collider = shape.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                shape.transform.SetParent(pillar.transform, false);
                shape.transform.localPosition = trim ? ColiseumGeometry.Polar(angle, 7f, 0.1f) :
                    Vector3.up * (i == 0 ? 0.18f : 3.4f);
                shape.transform.localRotation = Quaternion.Euler(0, angle, 0);
                shape.transform.localScale = trim ? new Vector3(5.15f, 0.12f, 0.14f) :
                    i == 0 ? new Vector3(2.4f, 0.18f, 2.4f) : new Vector3(0.25f, 3.3f, 0.25f);
                pillar.accents[i] = shape.GetComponent<Renderer>();
                pillar.accents[i].sharedMaterial = geometry.Material(ColiseumFinish.Cyan);
            }
        }
    }

    private void Update()
    {
        var match = BoundaryMatchController.Instance;
        if (match == null) return;
        var state = match.Pillar(ring);
        int visual = state.contested ? 2 : state.owner;
        if (visual == previous) return;
        previous = visual;
        Color tint = visual == 2 ? Color.white : visual == 1 ? Cyan :
            visual == -1 ? Orange : new Color(0.47f, 0.45f, 0.68f);
        Vector3 district = transform.position;
        districtGeometry.SetVector(districtProperty,new Vector4(district.x,district.y,district.z,state.owner));
        properties.SetColor("_BaseColor", tint);
        properties.SetColor("_EmissionColor", tint);
        foreach (var accent in accents) accent.SetPropertyBlock(properties);
    }
}
