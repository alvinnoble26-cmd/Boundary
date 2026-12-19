using UnityEngine;

// Court-to-court movement follows the same street connections that generate
// jump lips. Short-range steering still tests live colliders after a fracture.
public static class BoundaryCpuCityRoute
{
    private static readonly int[,] Next = BuildNextHops();

    private static int[,] BuildNextHops()
    {
        var courts = LanternCityLayout.Courts;
        int n = courts.Length;
        var next = new int[n,n];
        var distance = new float[n,n];
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n; j++)
        {
            bool linked = i == j || courts[i].inward == j || courts[j].inward == i ||
                courts[i].previous == j || courts[j].previous == i;
            distance[i,j] = linked ? Vector3.Distance(courts[i].center, courts[j].center) : float.PositiveInfinity;
            next[i,j] = linked ? j : -1;
        }
        for (int k = 0; k < n; k++)
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n; j++)
        {
            float via = distance[i,k] + distance[k,j];
            if (via >= distance[i,j]) continue;
            distance[i,j] = via;
            next[i,j] = next[i,k];
        }
        return next;
    }

    private static int Nearest(Vector3 feet)
    {
        feet.y = 0f;
        var courts = LanternCityLayout.Courts;
        int nearest = 0;
        float min = float.MaxValue;
        for (int i = 0; i < courts.Length; i++)
        {
            float d = (feet - courts[i].center).sqrMagnitude;
            if (d < min) { nearest = i; min = d; }
        }
        return nearest;
    }

    public static Vector3 Waypoint(Vector3 origin, Vector3 opponent, float preferredRange,
        bool visible, Vector3 directHeading, float side)
    {
        Vector3 feet = origin - Vector3.up * PlayerMovement.StandingCenterHeight;
        int here = Nearest(feet), goal = Nearest(opponent);
        var court = LanternCityLayout.Courts[here];
        Vector3 local = Quaternion.Inverse(court.Rotation) * (feet - court.center);
        Vector3 target = opponent - Vector3.up * PlayerMovement.StandingCenterHeight;
        if (here != goal)
        {
            int next = Next[here,goal];
            if (next < 0) return directHeading;
            Vector3 neighbor = LanternCityLayout.Courts[next].center;
            Vector3 axis = (neighbor - court.center).normalized;
            Vector3 centerline = court.center + LanternCityLayout.CrossingOffset(here,next);
            float projection = Vector3.Dot(feet - centerline, axis);
            // Enter this narrow lane on its centreline before steering to the far lip.
            float toward = Mathf.Max(17f, projection + 7f);
            target = centerline + axis * toward;
            target.y = 0f;
        }
        else if (visible && Mathf.Abs(opponent.y - origin.y) < 3f &&
            Vector3.Distance(opponent, origin) <= preferredRange + 5f) return directHeading;

        Vector3 localGoal = Quaternion.Inverse(court.Rotation) * (target - court.center);
        bool mega = LanternCityLayout.IsMegastructure(here);
        if (mega && Mathf.Abs(local.x) <= 20f && Mathf.Abs(local.z) <= 20f &&
            Mathf.Abs(target.y - feet.y) > 3.2f)
        {
            bool up = target.y > feet.y;
            // The ramp from -14 to -6 and the ramp from 0 to +6 run on the west.
            // The middle flight runs on the east. Every flight rises toward +Z.
            float rampX = (up ? feet.y < -7f || feet.y > -1.5f : feet.y < -4.5f || feet.y > 1.5f) ? -12.5f : 12.5f;
            float entryZ = up ? -10.5f : 10.5f;
            bool onApproach = Mathf.Abs(local.x-rampX) < 2.2f;
            if (!onApproach && Mathf.Abs(local.z) < 9f)
                localGoal = new Vector3(local.x, 0f, entryZ);
            else localGoal = new Vector3(rampX, 0f, onApproach ? -entryZ : entryZ);
        }
        else if (mega && Mathf.Abs(local.x) <= 19f && Mathf.Abs(local.z) < 10 &&
            Mathf.Abs(localGoal.x-local.x) > 6.4f)
        {
            // Cross at the continuous end gallery. The centre contains an open
            // lightwell and two stairwells; a fighter on an outer balcony cannot
            // run directly across them, even with an unobstructed firing line.
            float end = Mathf.Abs(local.z) > 1f ? Mathf.Sign(local.z) : side;
            bool oppositeInnerGallery = Mathf.Abs(local.x) <= 10f && Mathf.Sign(localGoal.x) != Mathf.Sign(local.x);
            if (oppositeInnerGallery && TryCrosswalk(court, local.y, out float crossing))
                localGoal = Mathf.Abs(local.z - crossing) > 0.75f ? new Vector3(local.x, 0f, crossing) :
                    new Vector3(Mathf.Sign(localGoal.x) * 7.5f, 0f, crossing);
            else localGoal = new Vector3(local.x, 0f, end * 12f);
        }
        else if (!mega && Mathf.Abs(local.x) < 10f && Mathf.Abs(local.z) < 17f &&
            Mathf.Sign(local.z) != Mathf.Sign(localGoal.z))
            localGoal = new Vector3((Mathf.Abs(local.x)>1f ? Mathf.Sign(local.x) : side)*12f, 0f, local.z);
        Vector3 heading = court.Rotation * (localGoal - local);
        heading.y = 0f;
        return heading.sqrMagnitude > 0.1f ? heading.normalized : directHeading;
    }
    private static bool TryCrosswalk(LanternCityLayout.Court court, float feet, out float z)
    {
        float floor = feet < -10f ? -14f : feet < -3f ? -6f : feet < 3f ? 0f : 6f;
        z = LanternCityLayout.CrosswalkZ(floor);
        if (Mathf.Abs(feet - floor) > 1.6f) return false;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 sample = court.center + court.Rotation * new Vector3(sign * 2.5f, floor + 0.5f, z);
            if (!Physics.Raycast(sample, Vector3.down, 0.85f, 1 << 3, QueryTriggerInteraction.Ignore)) return false;
        }
        return true;
    }

}
