using UnityEngine;

/// <summary>Local 3D lightning arcs used while Spider's stun is active.</summary>
[DisallowMultipleComponent]
public sealed class SpiderStunVisual : MonoBehaviour
{
    private const int ArcCount = 10;
    private const int ArcPoints = 13;
    private readonly JaggedLightning[] activeArcs = new JaggedLightning[ArcCount];

    public void Play(float duration, int seed)
    {
        ClearArcs();
        if (Application.isBatchMode || duration <= 0f)
            return;

        System.Random random = new System.Random(seed);
        for (int arcIndex = 0; arcIndex < ArcCount; arcIndex++)
        {
            int arcSeed = random.Next();
            JaggedLightning arc = JaggedLightning.Create(transform,
                "Spider Stun Lightning " + (arcIndex + 1), false, ArcPoints, 0.4f,
                new Color(0.002f, 0.001f, 0.004f, 1f),
                new Color(0.24f, 0.025f, 0.48f, 1f),
                0.085f, 0.34f, duration, arcSeed);
            if (arc == null)
                continue;

            Vector3[] path = new Vector3[ArcPoints];
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float phase = (float)random.NextDouble() * Mathf.PI * 2f;
            float radius = 0.64f + (float)random.NextDouble() * 0.26f;
            float turns = (float)random.NextDouble() * 0.62f + 0.9f;
            for (int point = 0; point < path.Length; point++)
            {
                float t = point / (float)(path.Length - 1);
                float stepAngle = angle + t * Mathf.PI * 2f * turns;
                float jag = (float)random.NextDouble() * 0.24f - 0.12f;
                path[point] = new Vector3(
                    Mathf.Cos(stepAngle) * (radius + jag),
                    Mathf.Lerp(-0.92f, 1.02f, t) + Mathf.Sin(t * Mathf.PI * 3f + phase) * 0.2f + jag,
                    Mathf.Sin(stepAngle) * (radius + jag));
            }
            arc.SetPath(path, path.Length);
            activeArcs[arcIndex] = arc;
        }
    }

    private void ClearArcs()
    {
        for (int index = 0; index < activeArcs.Length; index++)
        {
            if (activeArcs[index] != null)
                Destroy(activeArcs[index].gameObject);
            activeArcs[index] = null;
        }
    }

    private void OnDestroy()
    {
        ClearArcs();
    }
}
