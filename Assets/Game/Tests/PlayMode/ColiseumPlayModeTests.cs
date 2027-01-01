#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// The project uses the predefined Assembly-CSharp assembly. A test asmdef
// cannot reference it directly. Only this single editor-fixture seam is late bound.
public sealed class ColiseumPlayModeTests
{
    [TestCase("coliseum-dyson-1", "1.17", "v22", true)]
    [TestCase("coliseum-dyson-1", "1.16", "v22", false)]
    [TestCase("coliseum-dyson-1", "1.17", "v21", false)]
    [TestCase("legacy", "1.17", "v22", false)]
    public void PrivateAndQueueRouting(string protocol, string version, string server, bool expected)
    {
        var type = Type.GetType("FirebaseLobbyManager, Assembly-CSharp", true);
        var check = type.GetMethod("Compatible", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.AreEqual(expected, check.Invoke(null, new object[] { protocol, version, server }));
    }

    private int consoleErrors, consoleExceptions, consoleAssertions;

    [OneTimeSetUp]
    public void CountConsoleMessages() => Application.logMessageReceived += CountConsoleMessage;

    private void CountConsoleMessage(string message, string stack, LogType type)
    {
        switch (type)
        {
            case LogType.Error: consoleErrors++; break;
            case LogType.Exception: consoleExceptions++; break;
            case LogType.Assert: consoleAssertions++; break;
        }
    }

    [OneTimeTearDown]
    public void ReportConsoleCounts()
    {
        Application.logMessageReceived -= CountConsoleMessage;
        string directory = Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "coliseum-console-counts.txt"),
            $"errors={consoleErrors} exceptions={consoleExceptions} assertions={consoleAssertions}");
    }

    private static IEnumerator Run(string scenario)
    {
        var fixture = Type.GetType("ColiseumPlayScenarios, Assembly-CSharp-Editor", true);
        MethodInfo method = fixture.GetMethod(scenario, BindingFlags.Public | BindingFlags.Static);
        Assert.That(method, Is.Not.Null, scenario);
        return (IEnumerator)method.Invoke(null, null);
    }

    [UnityTest] public IEnumerator LoadingAndMotionWhilePaused() => Run("LoadingAndMotionWhilePaused");
    [UnityTest] public IEnumerator AscentButtonOpensRoadAndShopWithAudio() => Run("AscentButtonOpensRoadAndShopWithAudio");
    [UnityTest, Timeout(120000)] public IEnumerator DuelShowsEquippedFlairBeforePlay() => Run("DuelShowsEquippedFlairBeforePlay");
    [UnityTest] public IEnumerator MenuOpensWithoutLegacyFlash() => Run("MenuOpensWithoutLegacyFlash");
    [UnityTest, Timeout(120000)] public IEnumerator ResumeAfterTransportLoss() => Run("ResumeAfterTransportLoss");

#if !BOUNDARY_LEGACY_METROPOLIS
    [UnityTest] public IEnumerator OrbitEffectsAndMute() => Run("OrbitEffectsAndMute");
    [UnityTest] public IEnumerator IndependentAudioSliders() => Run("IndependentAudioSliders");
    [UnityTest, Timeout(300000)] public IEnumerator MatchIntroMusic() => Run("MatchIntroMusic");
    [UnityTest] public IEnumerator DysonTeamPractice() => Run("DysonTeamPractice");
    [UnityTest] public IEnumerator RiftTeamPractice() => Run("RiftTeamPractice");
    [UnityTest] public IEnumerator RiftVictoryNeedsFullHold() => Run("RiftVictoryNeedsFullHold");
    [UnityTest] public IEnumerator MagnetarBreaksWirePlatforms() => Run("MagnetarBreaksWirePlatforms");
    [UnityTest] public IEnumerator RiftRingRound() => Run("RiftRingRound");
    [UnityTest] public IEnumerator RiftLandingsSurviveFlare() => Run("RiftLandingsSurviveFlare");
    [UnityTest] public IEnumerator ResultRequeuesOnceWithModeSizeAndFreshAttempt() => Run("ResultRequeuesOnceWithModeSizeAndFreshAttempt");
    [UnityTest, Timeout(120000)] public IEnumerator PracticeDuringSearchCancels() => Run("PracticeDuringSearchCancels");
    [UnityTest, Timeout(120000)] public IEnumerator PlaygroundHandsOffToDuel() => Run("PlaygroundHandsOffToDuel");
    [UnityTest, Timeout(120000)] public IEnumerator PlaygroundHandsOffToServer() => Run("PlaygroundHandsOffToServer");
    [UnityTest] public IEnumerator TeamModeMenu() => Run("TeamModeMenu");
    [UnityTest] public IEnumerator PracticeMatchesMultiplayerButtons() => Run("PracticeMatchesMultiplayerButtons");
    [UnityTest] public IEnumerator TeamVictorySplitScreen() => Run("TeamVictorySplitScreen");
    [UnityTest] public IEnumerator TouchMovementAndJumps() => Run("TouchMovementAndJumps");
    [UnityTest] public IEnumerator FighterMovementTuning() => Run("FighterMovementTuning");
    [UnityTest] public IEnumerator ArenaDashSpeedAndDurations() => Run("ArenaDashSpeedAndDurations");
    [UnityTest] public IEnumerator VoidRecoveryClimb() => Run("VoidRecoveryClimb");
    [UnityTest] public IEnumerator StationRampAndWallContacts() => Run("StationRampAndWallContacts");
    [UnityTest] public IEnumerator FieldArtPreview() => Run("FieldArtPreview");
    [UnityTest] public IEnumerator FloorUndersides() => Run("FloorUndersides");
    [UnityTest] public IEnumerator StationRoofJumps() => Run("StationRoofJumps");
    [UnityTest] public IEnumerator FourStationEntrances() => Run("FourStationEntrances");
    [UnityTest] public IEnumerator PassiveIncomeRequiresCombatFinish() => Run("PassiveIncomeRequiresCombatFinish");
    [UnityTest, Timeout(200000)] public IEnumerator CombatTransitChain() => Run("CombatTransitChain");
    [UnityTest] public IEnumerator DysonAbsorptionRestoresFollowCamera() => Run("DysonAbsorptionRestoresFollowCamera");
    [UnityTest] public IEnumerator OvertimeClaimsOncePerExchange() => Run("OvertimeClaimsOncePerExchange");
    [UnityTest] public IEnumerator TouchFieldReactivations() => Run("TouchFieldReactivations");
    [UnityTest] public IEnumerator PhoneFieldFrameTimes() => Run("PhoneFieldFrameTimes");
    [UnityTest] public IEnumerator PlayerClimbsOntoLowRoofLip() => Run("PlayerClimbsOntoLowRoofLip");
    [UnityTest] public IEnumerator TouchFiresBlasterOnRelease() => Run("TouchFiresBlasterOnRelease");
    [UnityTest] public IEnumerator PhonePracticeColdStart() => Run("PhonePracticeColdStart");
    [UnityTest] public IEnumerator CustomJoystickSlide() => Run("CustomJoystickSlide");
    [UnityTest] public IEnumerator PhoneTouchAndSafeAreas() => Run("PhoneTouchAndSafeAreas");
    [UnityTest, Timeout(360000)] public IEnumerator MobileBrawlerRound() => Run("MobileBrawlerRound");
    [UnityTest, Timeout(360000)] public IEnumerator MobileZonerRound() => Run("MobileZonerRound");
    [UnityTest] public IEnumerator SingularityBlocksLane() => Run("SingularityBlocksLane");
    [UnityTest, Ignore("Parry is retired in Coliseum.")] public IEnumerator ParryReflectsOrb() => Run("ParryReflectsOrb");
    [UnityTest] public IEnumerator SwordContestAndCrescent() => Run("SwordContestAndCrescent");
    [UnityTest, Timeout(180000)] public IEnumerator RiftSearchCpuFallback() => Run("RiftSearchCpuFallback");
    [UnityTest, Timeout(180000)] public IEnumerator RandomSearchCpuFallback() => Run("RandomSearchCpuFallback");
    [UnityTest] public IEnumerator RenderedTransitAndTargets() => Run("RenderedTransitAndTargets");
    [UnityTest,Timeout(900000)] public IEnumerator RenderedObjectiveDuel() => Run("RenderedObjectiveDuel");
    [UnityTest] public IEnumerator OperatorCanGrabAndRelease() => Run("OperatorCanGrabAndRelease");
    [UnityTest] public IEnumerator TimedRescuePods() => Run("TimedRescuePods");
    [UnityTest] public IEnumerator ColiseumEscapeWarning() => Run("ColiseumEscapeWarning");
    [UnityTest] public IEnumerator PoolingAndLightingProfile() => Run("PoolingAndLightingProfile");
    [UnityTest] public IEnumerator ModularTerrainProfile() => Run("ModularTerrainProfile");
    [UnityTest] public IEnumerator RenderedSlabLanding() => Run("RenderedSlabLanding");
    [UnityTest] public IEnumerator FlareOnlyBreaksOwnDeckWhenAimingDown() => Run("FlareOnlyBreaksOwnDeckWhenAimingDown");
    [UnityTest] public IEnumerator StructuralCollisionAudit() => Run("StructuralCollisionAudit");
    [UnityTest] public IEnumerator FirstMenuTutorialWalksThroughLoadoutAndPractice() => Run("FirstMenuTutorialWalksThroughLoadoutAndPractice");
    [UnityTest] public IEnumerator QuickDysonLessonExplainsLockedAbilities() => Run("QuickDysonLessonExplainsLockedAbilities");
    [UnityTest, Timeout(170000)] public IEnumerator RiftLessonRestartsClockAfterEqualizer() => Run("RiftLessonRestartsClockAfterEqualizer");
    [UnityTest] public IEnumerator StarTutorialCompletesAfterTwoDysonGoals() => Run("StarTutorialCompletesAfterTwoDysonGoals");
    [UnityTest] public IEnumerator EquippedSkinColorsTheBlockArmsAndBow() => Run("EquippedSkinColorsTheBlockArmsAndBow");
    [UnityTest] public IEnumerator DamageFumblesStarAwayFromImpact() => Run("DamageFumblesStarAwayFromImpact");
    [UnityTest] public IEnumerator MovingStarRelease() => Run("MovingStarRelease");
    [UnityTest] public IEnumerator PointBlankStarRebounds() => Run("PointBlankStarRebounds");
    [UnityTest] public IEnumerator SolarBlasterCarriesBeyondOneStationDiameter() => Run("SolarBlasterCarriesBeyondOneStationDiameter");
    [UnityTest] public IEnumerator MissedBowShotBouncesOnce() => Run("MissedBowShotBouncesOnce");
    [UnityTest] public IEnumerator BlasterTracksOnlyCurrentCarrier() => Run("BlasterTracksOnlyCurrentCarrier");
    [UnityTest] public IEnumerator StarBowCatchDrawAndReturn() => Run("StarBowCatchDrawAndReturn");
    [UnityTest] public IEnumerator RiftRooftopsRelocate() => Run("RiftRooftopsRelocate");
    [UnityTest] public IEnumerator DysonFallsAndRelocates() => Run("DysonFallsAndRelocates");
    [UnityTest] public IEnumerator DysonSpawnsOnDistantRoofsAtDifferentHeights() => Run("DysonSpawnsOnDistantRoofsAtDifferentHeights");
    [UnityTest] public IEnumerator TurtleWinsInArena() => Run("TurtleWinsInArena");
    [UnityTest] public IEnumerator SunDuckerWinsInArena() => Run("SunDuckerWinsInArena");
    [UnityTest] public IEnumerator StripesWinsFromDyson() => Run("StripesWinsFromDyson");
    [UnityTest] public IEnumerator BurponautWinsInArena() => Run("BurponautWinsInArena");
    [UnityTest] public IEnumerator FlipshredWinsInArena() => Run("FlipshredWinsInArena");
    [UnityTest] public IEnumerator SolmoltWinsInArena() => Run("SolmoltWinsInArena");
    [UnityTest] public IEnumerator StarBallRound() => Run("StarBallRound");
    [UnityTest] public IEnumerator KeyboardGrabsAndThrowsStarBall() => Run("KeyboardGrabsAndThrowsStarBall");
    [UnityTest] public IEnumerator UnderstructureRespawnsOnAReachableDeck() => Run("UnderstructureRespawnsOnAReachableDeck");
    [UnityTest] public IEnumerator SliceLaunchesRubbleAndCutsPanels() => Run("SliceLaunchesRubbleAndCutsPanels");
    [UnityTest] public IEnumerator FullPoolKeepsFloorIntact() => Run("FullPoolKeepsFloorIntact");
    [UnityTest] public IEnumerator RubbleSoundsOnlyAtContact() => Run("RubbleSoundsOnlyAtContact");
    [UnityTest] public IEnumerator ForceScaledDebris() => Run("ForceScaledDebris");
    [UnityTest] public IEnumerator GravityWellShredsExposedWallsButStopsAtCover() => Run("GravityWellShredsExposedWallsButStopsAtCover");
    [UnityTest] public IEnumerator BuildingCladdingMatchesHeadlessPanelIdsAndMovesWithTheCut() => Run("BuildingCladdingMatchesHeadlessPanelIdsAndMovesWithTheCut");
    [UnityTest] public IEnumerator SeveredTowerDropsTexturedPlatforms() => Run("SeveredTowerDropsTexturedPlatforms");
    [UnityTest] public IEnumerator SouthCourtHasBreakableAlloyAndClearSkybridge() => Run("SouthCourtHasBreakableAlloyAndClearSkybridge");
    [UnityTest] public IEnumerator InfillTowersHaveDestructibleBodies() => Run("InfillTowersHaveDestructibleBodies");
    [UnityTest] public IEnumerator TouchGravityWellRelease() => Run("TouchGravityWellRelease");
    [UnityTest] public IEnumerator GravityWellBendsAnAirborneStarBall() => Run("GravityWellBendsAnAirborneStarBall");
    [UnityTest] public IEnumerator FlareBlastsDebrisAndGlassFloorClears() => Run("FlareBlastsDebrisAndGlassFloorClears");
    [UnityTest] public IEnumerator GlassOrbitAndBeamCarving() => Run("GlassOrbitAndBeamCarving");
    [UnityTest] public IEnumerator LoadoutAndLiveHud() => Run("LoadoutAndLiveHud");
    [UnityTest] public IEnumerator GrappleVoidRecoverySurfaces() => Run("GrappleVoidRecoverySurfaces");
    [UnityTest] public IEnumerator GrappleRejectsBeyondArenaEdge() => Run("GrappleRejectsBeyondArenaEdge");
    [UnityTest] public IEnumerator GrappleAcrossTerraces() => Run("GrappleAcrossTerraces");
    [UnityTest] public IEnumerator FallingGrappleRejectsRearAnchor() => Run("FallingGrappleRejectsRearAnchor");
    [UnityTest] public IEnumerator FallingGrappleKeepsConfirmedAnchor() => Run("FallingGrappleKeepsConfirmedAnchor");
    [UnityTest] public IEnumerator GrappleReleaseModes() => Run("GrappleReleaseModes");
    [UnityTest] public IEnumerator PermanentActionsAndIntercept() => Run("PermanentActionsAndIntercept");
    [UnityTest] public IEnumerator ConfirmedDamageNumbers() => Run("ConfirmedDamageNumbers");
    [UnityTest] public IEnumerator TeamDamageCredit() => Run("TeamDamageCredit");
    [UnityTest, Ignore("Parry is retired in Coliseum.")] public IEnumerator ParryBreaksStructuresRadially() => Run("ParryBreaksStructuresRadially");
    [UnityTest] public IEnumerator AbilityAudioVoidAndMusic() => Run("AbilityAudioVoidAndMusic");
    [UnityTest] public IEnumerator VoidCutsceneReturnsTheLocalCameraAfterSkipAndTimeout() => Run("VoidCutsceneReturnsTheLocalCameraAfterSkipAndTimeout");
    [UnityTest] public IEnumerator JetMovesFreeStarInsideExpandedColumn() => Run("JetMovesFreeStarInsideExpandedColumn");
    [UnityTest] public IEnumerator JetSurvivesPlatformLoss() => Run("JetSurvivesPlatformLoss");
    [UnityTest] public IEnumerator JetPiercesOverheadFloor() => Run("JetPiercesOverheadFloor");
    [UnityTest] public IEnumerator DomainThresholdAndKnockIn() => Run("DomainThresholdAndKnockIn");
    [UnityTest] public IEnumerator MovingCoachComboAndTowerTether() => Run("MovingCoachComboAndTowerTether");
    [UnityTest] public IEnumerator CoachDeployments() => Run("CoachDeployments");
    [UnityTest] public IEnumerator EchoRecallAndTimeout() => Run("EchoRecallAndTimeout");
    [UnityTest] public IEnumerator ReservedFieldsAndWormholeAnchor() => Run("ReservedFieldsAndWormholeAnchor");
    [UnityTest, Timeout(300000)] public IEnumerator DefendedDistrictDuel() => Run("DefendedDistrictDuel");
    [UnityTest, Timeout(21600000)] public IEnumerator AutonomousScoringMatrix() => Run("AutonomousScoringMatrix");
    [UnityTest, Timeout(21600000)] public IEnumerator WestRoofScoringMatrix() => Run("WestRoofScoringMatrix");
    [UnityTest, Timeout(320000)] public IEnumerator CpuScoresFromNativeSpawn() => Run("CpuScoresFromNativeSpawn");
    [UnityTest] public IEnumerator PracticePilotScoresAcrossStation() => Run("PracticePilotScoresAcrossStation");
    [UnityTest] public IEnumerator RecoverFromLowStationDeck() => Run("RecoverFromLowStationDeck");
    [UnityTest] public IEnumerator BotClimbsFromEastPromenade() => Run("BotClimbsFromEastPromenade");
    [UnityTest] public IEnumerator CarrierClearsBrokenWestBridgeAndScores() => Run("CarrierClearsBrokenWestBridgeAndScores");
    [UnityTest] public IEnumerator CarrierClearsMissingJunctionAndScores() => Run("CarrierClearsMissingJunctionAndScores");
    [UnityTest] public IEnumerator CarrierTestsDoubleGapAndScores() => Run("CarrierTestsDoubleGapAndScores");
    [UnityTest] public IEnumerator CarrierEscapesSeveredWestBridge() => Run("CarrierEscapesSeveredWestBridge");
    [UnityTest] public IEnumerator CarrierWalksIntactWestBridge() => Run("CarrierWalksIntactWestBridge");
    [UnityTest, Timeout(320000)] public IEnumerator AutonomousOverthrowAndRematch() => Run("AutonomousOverthrowAndRematch");
    [UnityTest] public IEnumerator TerritoryAndUniversalKit() => Run("TerritoryAndUniversalKit");
#endif

    [UnityTest] public IEnumerator EverySpokeAtriumAndMonolithHasCameraClearance() => Run("Clearance");
    [UnityTest] public IEnumerator PhysicalCapsulesFollowAllDeviceTrajectories() => Run("PhysicalDeviceTrajectories");
    [UnityTest] public IEnumerator CaptureGameCameras() => Run("Capture");
    [UnityTest] public IEnumerator HoverBusAudio() => Run("HoverBusAudio");
    [UnityTest] public IEnumerator SphereInductionAudio() => Run("SphereInductionAudio");
    [UnityTest, Timeout(180000)] public IEnumerator BoardRideFullOrbitAndDisembark() => Run("Bus");
    [UnityTest, Timeout(125000)] public IEnumerator ClimbRoofAndJumpOnMovingCoach() => Run("Roof");
    [UnityTest, Timeout(175000)] public IEnumerator SphereExpressBoardsAndDisembarksAtBothStations() => Run("Express");
    [UnityTest, Timeout(180000)] public IEnumerator RideInnerLiftAndCrossToSouthCourt() => Run("Stairs");
    [UnityTest, Timeout(295000)] public IEnumerator AllDevicesAndContinuousCrossTierChain() => Run("Devices");
    [UnityTest] public IEnumerator RailBoostMatchesMovementSpeed() => Run("RailBoostMatchesMovementSpeed");
    [UnityTearDown] public IEnumerator RestoreScene() => Run("CleanUp");
}
#endif
