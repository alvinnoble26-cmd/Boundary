using PurrNet;
using PurrNet.Packing;
using UnityEngine;

// Signed seats are the same ones used by the existing Cyan / Orange team spawner.
// One snapshot keeps both totals and the absolute end time coherent on late joins.
public struct RiftRound : IPackedAuto
{
    public const int Target = 10, SiteCount = 20;
    public const double PreviewSeconds = 5, HoldSeconds = 20;
    public bool active;
    public Vector3 site;
    public double opensAt, endsAt;
    public int cyan1, cyan2, orange1, orange2, leader, winner, sequence;
    public int Cyan => cyan1 + cyan2;
    public int Orange => orange1 + orange2;
    public int Count(int seat) => seat switch { 1 => cyan1, 2 => cyan2, -1 => orange1, -2 => orange2, _ => 0 };

    public void Add(int seat, int amount)
    {
        if (winner != 0 || amount <= 0) return;
        switch (seat)
        {
            case 1: cyan1 += amount; break;
            case 2: cyan2 += amount; break;
            case -1: orange1 += amount; break;
            case -2: orange2 += amount; break;
        }
    }

    public int Take(int seat)
    {
        if (winner != 0) return 0;
        int amount = Count(seat);
        switch (seat)
        {
            case 1: cyan1 = 0; break;
            case 2: cyan2 = 0; break;
            case -1: orange1 = 0; break;
            case -2: orange2 = 0; break;
        }
        return amount;
    }

    public void Transfer(int amount, int first, int second)
    {
        if (second == 0) { Add(first,amount); return; }
        int extra = Count(first) <= Count(second) ? first : second;
        Add(first,amount/2);
        Add(second,amount/2);
        Add(extra,amount%2);
    }

    public void Resolve(double now, bool finish = true)
    {
        if (winner != 0) return;
        int next = Cyan >= Target && Cyan > Orange ? 1 : Orange >= Target && Orange > Cyan ? -1 : 0;
        if (next != leader)
        {
            leader = next;
            endsAt = leader == 0 ? 0 : now + HoldSeconds;
        }
        if (finish && leader != 0 && now >= endsAt) winner = leader;
    }

    public static Vector3 DeckPoint(int index)
    {
        // Eight inner promenade sites, eight middle crossings and four outer overlooks.
        if (index < 8) return ColiseumGeometry.Polar(index*45f,101f,-3f);
        if (index < 16) return ColiseumGeometry.Polar((index-8)*45f+22.5f,144f,5f);
        // Leave the full landing clear of the station ramp on the southeast crossing.
        return ColiseumGeometry.Polar((index-16)*90f+45f+(index == 17 ? 2.5f : 0f),187f,12f);
    }
}

internal static class RiftLandings
{
    internal const float Radius = 3.6f, LessonRadius = 2.3f;
    internal const float LessonOffset = 6f;
    // The terrace arrows and light strips sit up to 8 cm above the floor.
    internal static Vector3 Top(int index) => RiftRound.DeckPoint(index) + Vector3.up * .10f;

    internal static void Build(ColiseumGeometry geometry, bool lesson)
    {
        // One static Ground collider per site. Keep it outside panel registration
        // so even a direct strike can only fracture the terrace around it.
        var mesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        var extent = mesh.bounds.extents;
        Material alloy = null;
        if (geometry.Visuals)
        {
            alloy = new Material(geometry.Material(ColiseumFinish.Metal)) { name = "Rift jade alloy" };
            alloy.SetColor("_BaseColor", new Color(.13f, .73f, .59f));
            alloy.SetFloat("_PanelDetail", 1f);
            alloy.SetFloat("_ArmorSheen", .65f);
            alloy.SetFloat("_Ink", 0f);
            geometry.Root.GetComponent<ColiseumMeshLifetime>().Own(alloy);
        }
        for (int i = 0; i < RiftRound.SiteCount; i++) Add(Top(i), Radius);
        if (lesson) Add(Top(0) + Vector3.right * LessonOffset, LessonRadius);

        void Add(Vector3 top, float radius)
        {
            var pad = new GameObject("Rift landing") { layer = 3 };
            pad.transform.SetParent(geometry.Root, false);
            pad.transform.localPosition = top - Vector3.up * .45f;
            pad.transform.localScale = new Vector3(radius / extent.x, .45f / extent.y, radius / extent.z);
            pad.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (!geometry.Visuals) return;
            pad.AddComponent<MeshFilter>().sharedMesh = mesh;
            pad.AddComponent<MeshRenderer>().sharedMaterial = alloy;

            // Inlay the gold ring motif into the static city batch, without adding
            // seams to the walkable surface or extra targets for the grapple.
            Vector3 At(float angle, float r) => top + ColiseumGeometry.Polar(angle, r * radius, .012f);
            for (int i = 0; i < 24; i++)
            {
                float a = 15f * i, b = a + 15f;
                geometry.Quad(At(a,.84f), At(a,.95f), At(b,.95f), At(b,.84f), ColiseumFinish.Obsidian);
                geometry.Quad(At(a,.79f), At(a,.84f), At(b,.84f), At(b,.79f), ColiseumFinish.Gold);
                if (i % 3 == 0)
                    geometry.Quad(At(a+5,.63f), At(a+5,.76f), At(b-5,.76f), At(b-5,.63f), ColiseumFinish.Gold);
            }
        }
    }
}

public struct RiftDrop : IPackedAuto
{
    public Vector3 origin, point;
    public double landedAt;
}

public sealed partial class BoundaryMatchController
{
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    private readonly SyncVar<RiftRound> ringState = new(default(RiftRound),ownerAuth:false);
    private readonly SyncList<RiftDrop> looseRings = new(ownerAuth:false);
    private readonly Vector3[] ringSites = new Vector3[RiftRound.SiteCount];
    private readonly int[] siteOrder = new int[RiftRound.SiteCount];
    private readonly Vector3[] lastRingPositions = new Vector3[4];
    private System.Random ringRandom;
    private int nextSite, occupiedSeats;
    private readonly int[] roofOrder = new int[ColiseumUndercity.DistrictRoofs.Length];
    private int nextRoof, slotsLeft, roofsLeft;
    private Collider ringRoof;
    private RiftRound rings;
    public RiftRound Rings => isServer ? rings : ringState.value;
    public int LooseRingCount => looseRings.Count;
    public RiftDrop LooseRing(int i) => looseRings[i];

    private void ResetRings()
    {
        ringRoof = null;
        rings = default;
        ringState.value = default;
        if (looseRings.Count != 0) looseRings.Clear();
        occupiedSeats = 0;
    }

    private void PrepareRingSites()
    {
        ringRandom = new System.Random(BoundaryMath.StableHash(System.Environment.TickCount,(int)CurrentTick));
        nextSite = siteOrder.Length;
        nextRoof = roofOrder.Length;
        slotsLeft = 0;
        ringRoof = null;
        for (int i=0; i<roofOrder.Length; i++) roofOrder[i] = i;
        for (int i=0; i<ringSites.Length; i++)
        {
            siteOrder[i] = i;
            ringSites[i] = RiftLandings.Top(i) + Vector3.up * 1.35f;
        }
    }

    private void ShuffleSites(int[] order)
    {
        for (int i=order.Length-1; i>0; i--)
        {
            int j = ringRandom.Next(i+1);
            (order[i],order[j]) = (order[j],order[i]);
        }
    }

    private bool TryRingRoof()
    {
        var physics = gameObject.scene.GetPhysicsScene();
        var city = CityFractureWorld.InScene(gameObject.scene);
        // Finish the current shuffle, then allow one full pass over surviving roofs.
        int attempts = roofOrder.Length - nextRoof + roofOrder.Length;
        while (attempts-- > 0)
        {
            if (nextRoof == roofOrder.Length)
            {
                ShuffleSites(roofOrder);
                nextRoof = 0;
            }
            Vector3 top = ColiseumUndercity.DistrictRoofs[roofOrder[nextRoof++]];
            if ((top - rings.site).sqrMagnitude < 4f ||
                !physics.Raycast(top + Vector3.up, Vector3.down, out var hit, 1.2f, 1<<3,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < .95f || hit.rigidbody ||
                !city || !city.TrySupport(hit.collider, out _, out _)) continue;
            Vector3 site = hit.point + Vector3.up * 1.35f;
            if (physics.OverlapSphere(site, 1.1f, objectiveOverlap, 1<<3, QueryTriggerInteraction.Ignore) != 0) continue;
            ringRoof = hit.collider;
            rings.site = site;
            return true;
        }
        return false;
    }

    private void AnnounceRing(double now, bool replaceRoof = false)
    {
        // Replacing a broken roof keeps the same slot in the two-out-of-five draw.
        bool rooftop = replaceRoof;
        if (!replaceRoof)
        {
            if (slotsLeft == 0) { slotsLeft = 5; roofsLeft = 2; }
            rooftop = ringRandom.Next(slotsLeft--) < roofsLeft;
            if (rooftop) roofsLeft--;
        }
        ringRoof = null;
        if (!rooftop || !TryRingRoof())
        {
            if (nextSite == siteOrder.Length)
            {
                ShuffleSites(siteOrder);
                if (ringSites[siteOrder[0]] == rings.site)
                    (siteOrder[0],siteOrder[1]) = (siteOrder[1],siteOrder[0]);
                nextSite = 0;
            }
            rings.site = ringSites[siteOrder[nextSite++]];
        }
        rings.opensAt = now + RiftRound.PreviewSeconds;
        rings.sequence++;
    }

    public int RingSeat(BoundaryPlayerState player) => player ? CarrierKey(player) : 0;
    private static int RingIndex(int seat) => (Mathf.Abs(seat)-1)*2 + (seat<0 ? 1 : 0);

    private int TouchingRing(Vector3 point, float landingRadius = 0f)
    {
        int selected = 0;
        float nearest = float.PositiveInfinity;
        var players = BoundaryPlayerState.Fighters;
        for (int i=0; i<players.Count; i++)
        {
            var p = players[i];
            if (!Participant(p) || p.Respawning || p.CurrentHealth <= 0 || !p.RiderCollider || !p.RiderCollider.enabled) continue;
            Vector3 delta = p.transform.position - point;
            if (delta.sqrMagnitude >= nearest) continue;
            Vector3 contact = point;
            if (landingRadius > 0f)
            {
                // Use the fighter's center for the circular footprint. Test the
                // capsule at ring height so the wider pad adds no vertical reach.
                if (delta.x * delta.x + delta.z * delta.z > landingRadius * landingRadius) continue;
                contact.x = p.transform.position.x;
                contact.z = p.transform.position.z;
            }
            else if (delta.sqrMagnitude > 12f) continue;
            if ((p.RiderCollider.ClosestPoint(contact)-contact).sqrMagnitude > .95f*.95f ||
                Physics.Linecast(p.transform.position,point,1<<3,QueryTriggerInteraction.Ignore)) continue;
            selected = RingSeat(p);
            nearest = delta.sqrMagnitude;
        }
        return selected;
    }

    // A local, unranked end-game drill. Pickups still use the real collider and
    // cover checks. Resolve controls each lead, tie and the full twenty-second hold.
    private void TickRingLesson(double now)
    {
        var human = TutorialHuman;
        var rival = TutorialOpponent;
        if (!human || !rival || human.Respawning) return;
        int seat = RingSeat(human);
        if (!rings.active)
        {
            if (rival.TryGetComponent<BoundaryCpuController>(out var brain)) brain.enabled = false;
            PrepareRingSites();
            rings = new RiftRound { active = true, site = ringSites[0], sequence = 1,
                opensAt = now + RiftRound.PreviewSeconds };
            rings.Add(seat, RiftRound.Target - 1);
            rings.Add(RingSeat(rival), RiftRound.Target - 1);
            PlaceTutorialFighter(human, rings.site + Vector3.right * 6f);
            PlaceTutorialFighter(rival, ringSites[4]);
            TutorialStep = StarLesson.RingPickup;
            ringState.value = rings;
        }
        if (TutorialStep != StarLesson.RingHold && (human.transform.position - rings.site).sqrMagnitude > 30f * 30f)
            PlaceTutorialFighter(human, rings.site + Vector3.right * 6f);
        if (TutorialStep == StarLesson.RingLead && now >= lessonResetAt)
        {
            // Demonstrate an equalizer after the player sees the active clock.
            rings.Add(RingSeat(rival), 1);
            RingAcquired(RingSeat(rival), rival.transform.position);
            TutorialStep = StarLesson.RingTie;
        }
        else if ((TutorialStep == StarLesson.RingPickup || TutorialStep == StarLesson.RingTie) &&
                 now >= rings.opensAt && TouchingRing(rings.site, TutorialStep == StarLesson.RingTie
                     ? RiftLandings.LessonRadius : RiftLandings.Radius) == seat)
        {
            rings.Add(seat, 1);
            RingAcquired(seat, rings.site);
            if (TutorialStep == StarLesson.RingPickup)
            {
                TutorialStep = StarLesson.RingLead;
                lessonResetAt = now + 2.5;
                rings.site += Vector3.right * RiftLandings.LessonOffset;
                rings.opensAt = now + RiftRound.PreviewSeconds;
            }
            else
            {
                TutorialStep = StarLesson.RingHold;
                rings.site = ringSites[2];
                rings.opensAt = now + RiftRound.HoldSeconds + RiftRound.PreviewSeconds;
            }
            rings.sequence++;
        }
        else if (TutorialStep != StarLesson.RingHold || now < rings.endsAt) return;
        rings.Resolve(now);
        ringState.value = rings;
        if (rings.winner != 0) TutorialStep = StarLesson.Complete;
    }

    private void TickRings()
    {
        double now = NetworkTime;
        if (GameManager.I && GameManager.I.IsStarTutorial)
        {
            TickRingLesson(now);
            return;
        }
        bool changed = !rings.active;
        if (!rings.active)
        {
            PrepareRingSites();
            rings.active = true;
            AnnounceRing(now);
        }
        if (LostRoof(ringRoof))
        {
            AnnounceRing(now, true);
            changed = true;
        }
        int mask = 0;
        var fighters = BoundaryPlayerState.Fighters;
        for (int i=0; i<fighters.Count; i++)
        {
            var p = fighters[i];
            if (!Participant(p)) continue;
            int index = RingIndex(RingSeat(p));
            mask |= 1 << index;
            if (!p.Respawning) lastRingPositions[index] = p.transform.position;
        }
        // Leavers drop at their last location. Reclaiming a seat cannot duplicate inventory.
        int gone = occupiedSeats & ~mask;
        for (int i=0; i<4; i++)
        {
            if ((gone & (1 << i)) == 0) continue;
            int seat = (i%2 == 0 ? 1 : -1)*(1+i/2);
            SpillRings(lastRingPositions[i],rings.Take(seat),now);
            changed = true;
        }
        occupiedSeats = mask;
        if (now >= rings.opensAt)
        {
            int seat = TouchingRing(rings.site, RiftLandings.Radius);
            if (seat != 0)
            {
                rings.Add(seat,1);
                RingAcquired(seat,rings.site);
                AnnounceRing(now);
                changed = true;
            }
        }
        for (int i=looseRings.Count-1; i>=0; i--)
        {
            var drop = looseRings[i];
            if (now < drop.landedAt) continue;
            int seat = TouchingRing(drop.point);
            if (seat == 0) continue;
            looseRings.RemoveAt(i);
            rings.Add(seat,1);
            RingAcquired(seat,drop.point);
            changed = true;
        }
        if (!changed && (rings.leader == 0 || now < rings.endsAt)) return;
        int previousLeader = rings.leader;
        rings.Resolve(now);
        decisive.Clock(previousLeader, rings);
        ringState.value = rings;
        if (rings.winner == 0) return;
        resultDelivered = true;
        for (int i=0; i<fighters.Count; i++)
            if (Participant(fighters[i])) fighters[i].GetComponent<PlayerAbilities>().ResetOverthrowLife();
        SubmitDuel(rings.winner);
        ShowOverthrowResult(rings.winner,$"Rift Rings (Cyan {rings.Cyan}, Orange {rings.Orange})\n{decisive.Rift(rings.winner)}");
    }

    internal void ServerLoseRings(BoundaryPlayerState player, bool voidFall)
    {
        if (!isServer || !rings.active || resultDelivered || !Participant(player)) return;
        if (GameManager.I && GameManager.I.IsStarTutorial)
        {
            if (player == TutorialHuman && TutorialStep != StarLesson.Complete)
            {
                rings = default;
                ringState.value = default;
                TutorialStep = StarLesson.None;
            }
            return;
        }
        int seat = RingSeat(player);
        int amount = rings.Take(seat);
        if (amount == 0) return;
        int first = 0, second = 0;
        var players = BoundaryPlayerState.Fighters;
        if (voidFall)
        {
            for (int i=0; i<players.Count; i++)
            {
                var rival = players[i];
                if (!Participant(rival) || RingSeat(rival)*seat >= 0) continue;
                if (first == 0) first = RingSeat(rival);
                else second = RingSeat(rival);
            }
        }
        if (first != 0) rings.Transfer(amount,first,second);
        else SpillRings(player.transform.position,amount,NetworkTime);
        int previousLeader = rings.leader;
        rings.Resolve(NetworkTime,finish:false);
        decisive.Clock(previousLeader, rings);
        ringState.value = rings;
        RingLost(seat,amount,first != 0);
    }

    private void SpillRings(Vector3 origin,int amount,double now)
    {
        var physics = gameObject.scene.GetPhysicsScene();
        for (int i=0; i<amount; i++)
        {
            Vector3 offset = ColiseumGeometry.Polar(i*137.51f,amount == 1 ? 0f : 1.6f + i%4*.55f,0);
            Vector3 point;
            if ((physics.Raycast(origin+offset+Vector3.up,Vector3.down,out var hit,32,1<<3,QueryTriggerInteraction.Ignore) ||
                 physics.Raycast(origin+Vector3.up,Vector3.down,out hit,32,1<<3,QueryTriggerInteraction.Ignore)) &&
                hit.normal.y > .48f && StarMatchState.InArena(hit.point))
                point = hit.point + Vector3.up*.72f;
            else
            {
                point = ringSites[0];
                for (int k=1; k<ringSites.Length; k++)
                    if ((ringSites[k]-origin).sqrMagnitude < (point-origin).sqrMagnitude) point = ringSites[k];
            }
            looseRings.Add(new RiftDrop { origin=origin, point=point, landedAt=now+.55 });
        }
    }

    [ObserversRpc(runLocally:true)]
    private void RingAcquired(int seat, Vector3 point) => BoundaryHUD.RingPickup(seat,point);

    [ObserversRpc(runLocally:true)]
    private void RingLost(int seat, int count, bool transfer) => BoundaryHUD.RingLoss(seat,count,transfer);

    internal Vector3 RingGoal(Vector3 from)
    {
        Vector3 best = rings.site;
        float range = (best-from).sqrMagnitude;
        for (int i=0; i<looseRings.Count; i++)
        {
            var point = looseRings[i].point;
            float d = (point-from).sqrMagnitude;
            if (d < range) { range = d; best = point; }
        }
        return best;
    }
#else
    public RiftRound Rings => default;
    public int LooseRingCount => 0;
    public RiftDrop LooseRing(int i) => default;
    public int RingSeat(BoundaryPlayerState player) => 0;
    internal Vector3 RingGoal(Vector3 from) => default;
#endif
}
