#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using PurrNet;
using UnityEngine;

public partial class PlayerAbilities
{
    private const double EchoWindow = 10;
    private const double EchoDelay = 5;
    private readonly Pose[] echoPoses = new Pose[128];
    private readonly double[] echoTimes = new double[128];
    private int echoNext, echoCount, echoSlot;
    private double echoUntil, echoReadyAt, echoDisplayUntil, nextEchoSample;
    private EchoShadow echoShadow;

    private double echoWarnAt;
    private void TickEcho()
    {
        if (!IsAbilityEquipped(AbilityId.Echo) || fieldCaster.Respawning)
        {
            if (echoUntil > 0 || echoCount > 0 || echoShadow) ClearEcho();
            return;
        }
        double now = FieldTime;
        if (now >= nextEchoSample)
        {
            echoPoses[echoNext] = new Pose(transform.position, transform.rotation);
            echoTimes[echoNext] = now;
            echoNext = (echoNext + 1) % echoPoses.Length;
            echoCount = Mathf.Min(echoCount + 1, echoPoses.Length);
            nextEchoSample = now + .045;
        }
        if (isServer && echoUntil > 0 && now >= echoUntil)
            EndEcho(false, echoUntil);
        if (isOwner && echoShadow && echoCount > 0)
        {
            Pose pose = EchoPose(now - EchoDelay);
            echoShadow.transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
    }

    private Pose EchoPose(double target)
    {
        int newer = (echoNext + echoPoses.Length - 1) % echoPoses.Length;
        for (int i = 1; i < echoCount; i++)
        {
            int older = (newer + echoPoses.Length - 1) % echoPoses.Length;
            if (echoTimes[older] <= target)
            {
                float t = Mathf.InverseLerp((float)(echoTimes[older]-target), (float)(echoTimes[newer]-target), 0);
                return new Pose(Vector3.Lerp(echoPoses[older].position, echoPoses[newer].position, t),
                    Quaternion.Slerp(echoPoses[older].rotation, echoPoses[newer].rotation, t));
            }
            newer = older;
        }
        return echoPoses[newer];
    }

    private bool ServerPressEcho(int slot)
    {
        double now = FieldTime;
        if (echoUntil > 0 && now >= echoUntil) EndEcho(false, echoUntil);
        if (now < echoReadyAt || echoCount == 0) return false;
        if (echoUntil <= 0)
        {
            echoSlot = slot;
            echoUntil = now + EchoWindow;
            if (owner.HasValue) ShowEcho(owner.Value, slot, echoUntil, 0);
            return true;
        }
        Vector3 position = EchoPose(now - EchoDelay).position;
        var teleport = GetComponent<TeleportAbility>();
        if (!teleport || !teleport.CanRecallAt(position)) return false;
        Vector3 entryVelocity = fieldMovement.rb.linearVelocity;
        fieldMovement.rb.position = position;
        fieldMovement.rb.angularVelocity = Vector3.zero;
        teleport.RestoreCityPortalMomentum(entryVelocity);
        CityFractureWorld.InScene(gameObject.scene)?.DisplaceLoose(CityImpactKind.Attract,position,Vector3.up,7f,36f);
        EndEcho(true, now);
        return true;
    }

    private void EndEcho(bool recalled, double ended)
    {
        echoUntil = 0;
        echoReadyAt = ended + EchoWindow;
        if (owner.HasValue) ShowEcho(owner.Value, echoSlot, echoReadyAt, recalled ? 1 : 2);
    }

    [TargetRpc]
    private void ShowEcho(PlayerID recipient, int slot, double deadline, int cue)
    {
        if (!isOwner) return;
        echoDisplayUntil = deadline;
        echoWarnAt = cue == 0 ? deadline - .65 : 0;
        if (echoShadow) echoShadow.Finish(cue == 2);
        echoShadow = cue == 0 ? EchoShadow.Create(transform) : null;
        if (echoShadow && echoCount > 0)
        {
            Pose pose = EchoPose(FieldTime - EchoDelay);
            echoShadow.transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
        if (cue != 0) cooldownVisuals[slot]?.BeginCooldown(Mathf.Max(0, (float)(deadline - FieldTime)));
        string clip = cue == 0 ? "Activate" : cue == 1 ? "Recall" : "Expire";
        var bank = ColiseumAudio.Bank;
        AudioClip spatialCue = bank ? cue switch
        {
            0 => bank.echoActivate,
            1 => bank.echoRecall,
            _ => bank.echoExpire
        } : null;
        ColiseumAudio.Play(spatialCue ? spatialCue : Resources.Load<AudioClip>("Echo/" + clip),
            transform.position, 1f, transform);
    }

    private void ClearEcho()
    {
        echoCount = echoNext = 0;
        echoWarnAt = 0;
        echoReadyAt = echoUntil = nextEchoSample = echoDisplayUntil = 0;
        if (echoShadow) echoShadow.Finish(false);
        echoShadow = null;
    }
}
#endif
