using UnityEngine;

public sealed partial class BoundaryHUD
{
    internal static BoundaryPlayerState Listener => activeInstance && activeInstance.localState &&
        activeInstance.localState.isOwner && !activeInstance.localState.IsCpu ? activeInstance.localState : null;

    private AudioSource environment, alternate, pull;
    private Fx bed = Fx.Count, fadingBed = Fx.Count;
    private float blend, nextRailCheck;
    private int nearbyRail = -1;
    private bool powered, shielded, sudden;
    private BoundaryMatchController.StarLesson heardLesson;

    private void UpdateArenaAudio()
    {
        if (!Listener || !match || !ColiseumMap.Selected || localState.Respawning ||
            Time.timeScale == 0 || !SfxManager.Audible || (GameManager.I && GameManager.I.State == GameManager.GameState.GameOver))
        {
            if (environment && environment.isPlaying) environment.Stop();
            if (alternate && alternate.isPlaying) alternate.Stop();
            if (pull && pull.isPlaying) pull.Stop();
            return;
        }
        Vector3 p = localState.transform.position;
        float radius = new Vector2(p.x,p.z).magnitude;
        float angle = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(p.x,p.z) * Mathf.Rad2Deg % 45f, 0f));
        Fx next = (p - ColiseumLandmarks.Station).sqrMagnitude < 28 * 28 ? Fx.StationLoop :
            (p - ColiseumLandmarks.Eye).sqrMagnitude < 34 * 34 ? Fx.TowerLoop :
            p.y < -9 ? Fx.MachineryLoop : radius > 178 || p.y > 27 ? Fx.WindLoop :
            Mathf.Min(angle, 45 - angle) < 4 ? Fx.CurrentLoop : Fx.Count;
        if (next != bed)
        {
            fadingBed = bed;
            bed = next;
            (environment, alternate) = (alternate, environment);
            blend = 0;
        }
        blend = Mathf.MoveTowards(blend, 1, Time.deltaTime * 2);
        if (bed != Fx.Count) SfxManager.Sustain(ref environment, transform, bed, .085f * blend);
        else if (environment && environment.isPlaying) environment.Stop();
        if (alternate && fadingBed != Fx.Count)
            SfxManager.Sustain(ref alternate, transform, fadingBed, .085f * (1 - blend));
        float danger = Mathf.InverseLerp(73,63,radius);
        if (localState.State == BoundaryKnockoutState.EventHorizon) danger = 1;
        SfxManager.Sustain(ref pull,transform,Fx.PullLoop,danger*.17f,0,.8f+.42f*danger);
        if (!sudden && match.SuddenDeath) SfxManager.Cue(Fx.Sudden, .49f);
        sudden = match.SuddenDeath;
        bool protectedNow = match.Phase == BoundaryPhase.OuterRing && match.PhaseElapsed < 2f;
        if (shielded && !protectedNow) SfxManager.Cue(Fx.Shield,.25f);
        shielded = protectedNow;
        if (match.TutorialStep != heardLesson)
        {
            heardLesson = match.TutorialStep;
            if (heardLesson != BoundaryMatchController.StarLesson.None)
                SfxManager.Cue(heardLesson == BoundaryMatchController.StarLesson.Complete ? Fx.Lesson : Fx.Guide);
        }
        if (Time.time < nextRailCheck || !ColiseumMobility.Active) return;
        nextRailCheck = Time.time + .18f;
        int closest = -1;
        float distance = 16 * 16;
        for (int i=0; i<ColiseumMobility.Count(ColiseumDeviceKind.Rail); i++)
        {
            var entry = ColiseumMobility.Entry(ColiseumDeviceKind.Rail,i);
            float d = (entry - p).sqrMagnitude;
            if (d < distance) { closest=i; distance=d; }
        }
        bool live = closest >= 0 && ColiseumMobility.RailPoweredNow(closest) && !ColiseumMobility.RailFading(closest);
        if (closest >= 0 && (live != powered || nearbyRail != closest) && (live || closest == nearbyRail))
            SfxManager.At(live ? Fx.RailReady : Fx.RailLoss, ColiseumMobility.Entry(ColiseumDeviceKind.Rail,closest),.31f,22);
        nearbyRail = closest;
        powered = live;
    }
}
