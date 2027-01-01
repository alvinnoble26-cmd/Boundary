using System;
using System.Collections;
using System.Text;
using PurrNet;
using PurrNet.Packing;
using PurrNet.Transports;
using UnityEngine;
using UnityEngine.Networking;

// Additive broadcasts. Legacy builds still use the original movement and ability RPCs.
public struct MatchPulse : IPackedAuto
{
    public const byte Active = 0, Away = 1, Resume = 2, Leave = 3;
    public uint serial;
    public byte kind;
}

public struct MatchReceipt : IPackedAuto
{
    public uint serial;
}

public sealed partial class BoundaryMatchController
{
    private int ascentInputs, ascentRecoveries;
    private bool ascentSubmitted;
    private readonly string ascentSlot = Environment.GetEnvironmentVariable("ASCENT_SLOT");

    internal const double ReconnectSeconds = 10;
    private struct Presence
    {
        internal double deadline, nextAllowed;
        internal bool away, optedIn;
        internal PlayerID? connected;
        internal uint serial;
        internal BoundaryPlayerState fighter;
    }
    private readonly Presence[] seats = new Presence[4];
    private int forfeitWinner;

    internal static bool SeatExpired(double deadline, double now) => deadline > 0 && now >= deadline;

    internal bool CanReturnToSeat(int index)
    {
        if (!roundStarted) return true;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (resultDelivered) return false;
#endif
        return !SeatExpired(seats[index].deadline, Time.realtimeSinceStartupAsDouble);
    }

    // A network change may leave the old UDP endpoint alive long after the
    // phone has switched addresses. Only a valid seat key may replace it, and
    // only once that endpoint has stopped renewing its lease.
    internal bool AdmitReturningSeat(int index)
    {
        if (!CanReturnToSeat(index)) return false;
        ref Presence seat = ref seats[index];
        if (!seat.connected.HasValue || !ascentNetwork) return true;
        if (!seat.away && Time.realtimeSinceStartupAsDouble < seat.deadline - ReconnectSeconds + 2) return false;
        if (ascentNetwork.playerModule.TryGetConnection(seat.connected.Value, out var old))
        {
            ascentNetwork.currentTransport.CloseConnection(old);
            return false; // Let pre-leave detach ownership before the next attempt.
        }
        return true;
    }

    private void AscentDeparture(PlayerID player, bool server)
    {
        if (!server || !roundStarted || forfeitWinner != 0) return;
        int index = ColiseumAdmission.Seat(player);
        ref Presence seat = ref seats[index];
        if (seat.deadline == 0) seat.deadline = Time.realtimeSinceStartupAsDouble + ReconnectSeconds;
        seat.away = true;
        seat.connected = null;
        var fighters = BoundaryPlayerState.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var fighter = fighters[i];
            if (!fighter || !fighter.isSpawned || fighter.IsCpu || fighter.owner != player ||
                fighter.gameObject.scene != gameObject.scene) continue;
            // Before PurrNet despawns owner objects, make this actor server-owned.
            // It stays vulnerable. No respawn, refill or second copy on return.
            seat.fighter = fighter;
            fighter.RemoveOwnership(propagateToChildren: true);
            break;
        }
    }

    internal bool ReclaimFighter(int index, PlayerID player)
    {
        if (!isServer || !roundStarted) return false;
        if (!CanReturnToSeat(index)) return true;
        ref Presence seat = ref seats[index];
        if (!seat.fighter || !seat.fighter.isSpawned) return false;
        if (seat.fighter.owner.HasValue) return true;
        seat.fighter.GiveOwnership(player, propagateToChildren: true);
        if (!seat.optedIn) { seat.away = false; seat.deadline = 0; }
        return true;
    }

    private void ReceivePulse(PlayerID sender, MatchPulse pulse, bool server)
    {
        if (!server || !isServer || !roundStarted || pulse.kind > MatchPulse.Leave ||
            !ascentNetwork.playerModule.TryGetConnection(sender, out _)) return;
        int index = ColiseumAdmission.Seat(sender);
        if (!CanReturnToSeat(index)) return;
        ref Presence seat = ref seats[index];
        if (seat.optedIn && unchecked((int)(pulse.serial - seat.serial)) <= 0) return;
        if (pulse.kind == MatchPulse.Leave) { FinishForfeit(index); return; }
        double now = Time.realtimeSinceStartupAsDouble;
        if (!seat.away && pulse.kind != MatchPulse.Away && now < seat.nextAllowed) return;
        seat.nextAllowed = now + .15;
        seat.optedIn = true;
        seat.connected = sender;
        seat.serial = pulse.serial;
        if (pulse.kind == MatchPulse.Away)
        {
            if (!seat.away) seat.deadline = now + ReconnectSeconds;
            seat.away = true;
            return;
        }
        // Delayed traffic from before the pause cannot renew an absent seat.
        if (seat.away && pulse.kind != MatchPulse.Resume) return;
        seat.away = false;
        seat.deadline = now + ReconnectSeconds;
        ascentNetwork.Send(sender, new MatchReceipt { serial = pulse.serial }, Channel.Unreliable);
        if (pulse.kind != MatchPulse.Resume) return;
        var fighters = BoundaryPlayerState.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var fighter = fighters[i];
            if (fighter && fighter.isSpawned && !fighter.IsCpu && fighter.owner == sender &&
                fighter.TryGetComponent<PlayerAbilities>(out var kit))
                kit.SendOwnerCooldowns(sender, pulse.serial);
        }
    }

    internal bool WantsMotion(int signedSeat)
    {
        int index = (Mathf.Abs(signedSeat) - 1) * 2 + (signedSeat < 0 ? 1 : 0);
        return (uint)index < seats.Length && seats[index].optedIn && !seats[index].away && forfeitWinner == 0;
    }

    private bool CheckForfeit()
    {
        if (forfeitWinner != 0) return true;
        double now = Time.realtimeSinceStartupAsDouble;
        int expired = -1;
        for (int i = 0; i < ColiseumAdmission.Capacity - ColiseumAdmission.CpuCount; i++)
            if (SeatExpired(seats[i].deadline, now) &&
                (expired < 0 || seats[i].deadline < seats[expired].deadline)) expired = i;
        if (expired < 0) return false;
        FinishForfeit(expired);
        return forfeitWinner != 0;
    }

    private void FinishForfeit(int index)
    {
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (resultDelivered || !OverthrowActive) return;
        resultDelivered = true;
        forfeitWinner = index % 2 == 0 ? -1 : 1;
        SubmitDuel(forfeitWinner);
        Debug.Log($"[Boundary] Match ended by forfeit. Winning side {forfeitWinner}.");
        ShowOverthrowResult(forfeitWinner, "Match ended by forfeit");
#endif
    }

    internal void NoteDuelInput(BoundaryPlayerState player)
    {
        if (ascentSlot == null || !roundStarted || !isServer || !player || player.IsCpu) return;
        if (player.Seat == 1) ascentInputs |= 1;
        if (player.Seat == -1) ascentInputs |= 2;
    }

    // A successful grapple followed by a legal pickup can count once per seat per duel.
    internal void NoteAscentRecovery(BoundaryPlayerState player)
    {
        if (ascentSlot == null || !roundStarted || !isServer || !player || player.IsCpu ||
            ColiseumAdmission.Capacity != 2 || ascentSubmitted) return;
        if (player.Seat == 1) ascentRecoveries |= 1;
        if (player.Seat == -1) ascentRecoveries |= 2;
    }

    [Serializable] private class Duel
    {
        public string slot;
        public long ended;
        public int side, inputs, recoveries, forfeit;
        public bool interrupted;
    }

    private void SubmitDuel(int side)
    {
        if (ascentSubmitted || !isServer || ascentSlot == null || ColiseumAdmission.Capacity != 2) return;
        ascentSubmitted = true;
        var duel = new Duel { slot = ascentSlot, ended = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            side = side, inputs = ascentInputs, interrupted = false, forfeit = -forfeitWinner,
            recoveries = ascentRecoveries };
        StartCoroutine(DeliverDuel(Encoding.UTF8.GetBytes(JsonUtility.ToJson(duel))));
    }

    private static IEnumerator DeliverDuel(byte[] body)
    {
        var key = Environment.GetEnvironmentVariable("ASCENT_KEY");
        if (key?.Length != 64) yield break;
        for (int i = 0; i < 6; i++)
        {
            using var req = new UnityWebRequest("https://us-central1-entropy-7c113.cloudfunctions.net/ascentResult", "POST");
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("X-Ascent-Key", key);
            req.timeout = 8;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success) yield break;
            yield return new WaitForSecondsRealtime(1 << i);
        }
        Debug.LogWarning("[Ascent] Duel result could not be confirmed.");
    }
}
