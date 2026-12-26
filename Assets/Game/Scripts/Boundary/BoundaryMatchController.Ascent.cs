using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public sealed partial class BoundaryMatchController
{
    private int ascentInputs, ascentRecoveries;
    private bool ascentInterrupted, ascentSubmitted;
    private readonly string ascentSlot = Environment.GetEnvironmentVariable("ASCENT_SLOT");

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
        public int side, inputs, recoveries;
        public bool interrupted;
    }

    private void SubmitDuel(int side)
    {
        if (ascentSubmitted || !isServer || ascentSlot == null || ColiseumAdmission.Capacity != 2) return;
        ascentSubmitted = true;
        var duel = new Duel { slot = ascentSlot, ended = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            side = side, inputs = ascentInputs, interrupted = ascentInterrupted,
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
