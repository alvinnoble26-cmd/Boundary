using System;
using System.Threading.Tasks;
using PurrNet;
using PurrNet.Authentication;
using PurrNet.Transports;
using UnityEngine;

// The allocator passes all seat keys only to its server. A client gets one key.
// PurrNet's reconnect cookie is a non-secret seat label chosen by the server.
public sealed class ColiseumAdmission : AuthenticationBehaviour<string>, IProvideSpawnPoints, IProvidePrefabInstantiated, IReclaimPlayer
{
    private static readonly string[] Seats = Environment.GetEnvironmentVariable("BOUNDARY_SEATS")?.Split(',');
    internal static int Capacity => Seats?.Length is 2 or 4 ? Seats.Length : 0;
    // A local practice host supplies its own roster. Never use it to validate online credentials.
    internal static int MatchSeats => GameManager.I && GameManager.I.TeamPractice ? 4 : Capacity;
    internal static int MatchCpus => GameManager.I && GameManager.I.TeamPractice ? 3 : CpuCount;
    // Only the allocator can reserve CPUs. A marker can never pass the 48-character login check.
    internal static readonly int DuelCpuTrophies = ReadDuelSetting("BOUNDARY_CPU_TROPHIES", 50000);
    internal static readonly int DuelCpuName = ReadDuelSetting("BOUNDARY_CPU_NAME", BoundaryCpuRules.NameCount - 1);
    internal static readonly int CpuCount = CountCpus();
    private static int ReadDuelSetting(string key, int maximum)
    {
        if (Capacity != 2 || Seats[0].Length != 48 || Seats[1] != "cpu") return -1;
        return int.TryParse(Environment.GetEnvironmentVariable(key),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value)
            && value >= 0 && value <= maximum ? value : -1;
    }

    private static int CountCpus()
    {
        if (Capacity == 2 && DuelCpuTrophies >= 0 && DuelCpuName >= 0) return 1;
        if (Capacity != 4) return 0;
        int count = 0;
        for (int i = 3; i > 0 && Seats[i] == "cpu"; i--) count++;
        return count;
    }
    internal static string Credential { get; set; }
    private static readonly string[] SkinRoster = Environment.GetEnvironmentVariable("BOUNDARY_SKINS")?.Split(',');

    internal static string OriginalSkin(PlayerID? player, string requested)
    {
        // Local practice and existing allocations predate the optional roster.
        if (SkinRoster == null) return SkinAssetCatalog.Normalize(requested);
        return SkinForSeat(SkinRoster, Capacity, player.HasValue ? Seat(player.Value) : -1, requested);
    }

    private static string SkinForSeat(string[] roster, int capacity, int seat, string requested)
    {
        if (roster.Length != capacity || seat < 0 || seat >= capacity) return "beard";
        string id = SkinAssetCatalog.Normalize(requested);
        return Array.IndexOf(roster[seat].Split('|'), id) >= 0 ? id : "beard";
    }

    private static readonly string[] Looks = Environment.GetEnvironmentVariable("ASCENT_LOOKS")?.Split(',');
    private static readonly string[] Loadouts = Environment.GetEnvironmentVariable("ASCENT_LOADOUTS")?.Split(',');
    internal static string Look(PlayerID? player)
    {
        if ((Loadouts == null && Looks == null) || Capacity == 0 || !player.HasValue) return "";
        return LookForSeat(Loadouts ?? Looks, Capacity, Seat(player.Value));
    }

    private static string LookForSeat(string[] roster, int capacity, int seat)
    {
        if (capacity is not (2 or 4) || roster?.Length != capacity || seat < 0 || seat >= capacity) return "";
        return ValidLook(roster[seat]);
    }

    internal static string PracticeLook(AscentProgress inventory, bool localOwner, bool cpu)
    {
        if (!localOwner || cpu || inventory == null) return "";
        var ids = new[] {inventory.Feature,inventory.Trail,inventory.Emote,inventory.Banner};
        return ValidLook(string.Join("|",Array.FindAll(ids,id=>!string.IsNullOrEmpty(id))));
    }

    private static string ValidLook(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length>100) return "";
        int used=0;
        foreach (string part in id.Split('|'))
        {
            var item = AscentCatalog.Load().Find(part);
            if (item == null || item.name == "Shards" || item.name == "Capsule") return "";
            int mask = 1 << AscentStyle.Slot(part);
            if ((used & mask)!=0) return "";
            used |= mask;
        }
        return id;
    }

    protected override Task<AuthenticationRequest<string>> GetClientPayload() =>
        Task.FromResult(new AuthenticationRequest<string>(Credential ?? ""));

    protected override Task<AuthenticationResponse> ValidateClientPayload(Connection conn, string key)
    {
#if UNITY_EDITOR || !UNITY_SERVER
        // CPU, tutorial and local development hosts do not use a cloud allocation.
        if (Seats == null) return Task.FromResult<AuthenticationResponse>(true);
#endif
        bool invalidDuel = Capacity == 2 && (Seats[0] == "cpu" || (Seats[1] == "cpu" && CpuCount != 1));
        int index = Capacity != 0 && !invalidDuel && key?.Length == 48 ? Array.IndexOf(Seats, key) : -1;
        var match = BoundaryMatchController.Instance;
        if (index >= 0 && match && !match.AdmitReturningSeat(index)) index = -1;
        return Task.FromResult(new AuthenticationResponse {
            success = index >= 0, cookie = index >= 0 ? "seat-" + index : null
        });
    }

    protected override void UnAuthenticateClient(Connection conn) { }

    public bool TryReclaim(PlayerID player, SceneID scene)
    {
        var match = BoundaryMatchController.Instance;
        return Capacity > 0 && match && match.ReclaimFighter(Seat(player), player);
    }

    internal static int Seat(PlayerID player)
    {
        if (NetworkManager.main.playerModule.TryGetCookie(player, out string cookie) &&
            cookie.StartsWith("seat-", StringComparison.Ordinal) &&
            int.TryParse(cookie.Substring(5), out int index) && index >= 0 && index < Capacity)
            return index;
        throw new InvalidOperationException("Missing authenticated seat.");
    }

    public SpawnPoint NextSpawnPoint(PlayerID player, SceneID scene) => SpawnForSeat(Seat(player));

    internal static SpawnPoint SpawnForSeat(int index)
    {
        bool cyan = index % 2 == 0;
        Vector3 position = ColiseumMap.Spawn(cyan);
        Vector3 forward = Vector3.ProjectOnPlane(ColiseumMap.Spawn(!cyan) - position, Vector3.up).normalized;
        if (MatchSeats == 4)
            position += Vector3.Cross(Vector3.up, forward) * (index < 2 ? -1.65f : 1.65f);
        return new SpawnPoint { position = position, rotation = Quaternion.LookRotation(forward) };
    }

    public void OnPrefabInstantiated(GameObject instance, PlayerID player, SceneID scene) =>
        instance.GetComponent<BoundaryPlayerState>().AssignSeat(Seat(player));
}
