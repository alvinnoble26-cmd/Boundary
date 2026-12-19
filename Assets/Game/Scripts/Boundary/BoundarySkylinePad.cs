using UnityEngine;

// Contact impulses follow the existing human-owner / server-CPU movement authority.
public sealed class BoundarySkylinePad : MonoBehaviour
{
    public Vector3 LocalLaunchVelocity { get; set; }

    private void OnCollisionEnter(Collision collision)
    {
        Rigidbody body = collision.rigidbody;
        if (body == null || !body.TryGetComponent(out PlayerMovement player) ||
            !player.HasSimulationAuthority || body.linearVelocity.y > 2f) return;
        for (int i = 0; i < collision.contactCount; i++)
        {
            if (collision.GetContact(i).normal.y > -0.65f) continue;
            Vector3 launch = transform.TransformDirection(LocalLaunchVelocity);
            launch.y = Mathf.Max(0f, launch.y - body.linearVelocity.y);
            player.ApplyBoundaryImpulse(launch);
            return;
        }
    }
}
