using NUnit.Framework;
using UnityEngine;

public sealed class BoundaryPracticeAutopilotTests
{
    [Test]
    public void ObstructedPracticeViewMovesTowardAndAroundOpponent()
    {
        Vector3 right = BoundaryCpuRules.PracticeClearViewHeading(Vector3.forward, 1f);
        Vector3 left = BoundaryCpuRules.PracticeClearViewHeading(Vector3.forward, -1f);
        Assert.That(right.z, Is.GreaterThan(0f));
        Assert.That(right.x, Is.GreaterThan(0f));
        Assert.That(left.z, Is.GreaterThan(0f));
        Assert.That(left.x, Is.LessThan(0f));
        Assert.That(BoundaryCpuRules.PracticeClearViewHeading(Vector3.zero, 1f), Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void CaptureCameraLimitsExtremeVerticalTracking()
    {
        Assert.That(Cam.PracticeCapturePitch(Vector3.down), Is.EqualTo(20f));
        Assert.That(Cam.PracticeCapturePitch(Vector3.up), Is.EqualTo(-35f));
        Assert.That(Cam.PracticeCapturePitch(Vector3.forward), Is.EqualTo(0f).Within(0.001f));
        Assert.That(Cam.PracticeCapturePitch(Vector3.zero), Is.EqualTo(0f));
    }

    [Test]
    public void CaptureCameraCrossesAngleWrapByShortestPath()
    {
        float angle = Cam.StepPracticeCameraAngle(359f, 1f, 1f / 60f, 240f);
        Assert.That(angle, Is.GreaterThan(359f).And.LessThan(361f));
    }

    [Test]
    public void CaptureCameraCapsSuddenTurns()
    {
        Assert.That(Cam.StepPracticeCameraAngle(0f, 120f, 1f / 60f, 240f), Is.EqualTo(4f).Within(0.001f));
        Assert.That(Cam.StepPracticeCameraAngle(10f, 120f, 0f, 240f), Is.EqualTo(10f));
    }

    [Test]
    public void AutopilotRejectsMissingParticipants()
    {
        Assert.IsNull(BoundaryCpuController.CreatePracticeAutopilot(null, null));
    }

    [Test]
    public void UnspawnedPlayerCannotAcquireAutopilotAuthority()
    {
        var entity = new GameObject("Autopilot test player");
        try
        {
            var movement = entity.AddComponent<PlayerMovement>();
            movement.SetPracticeAutopilot(true);
            Assert.IsFalse(movement.IsPracticeAutopilot);
            Assert.IsFalse(movement.IsCpuControlled);
            movement.PracticeAutopilotAim = Vector3.forward;
            movement.SetPracticeAutopilot(false);
            Assert.AreEqual(Vector3.zero, movement.PracticeAutopilotAim);
        }
        finally
        {
            Object.DestroyImmediate(entity);
        }
    }
}
