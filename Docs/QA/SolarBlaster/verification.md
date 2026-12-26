# Solar blaster playtest

[Watch the HUD-hidden gameplay recording with stereo audio](solar-blaster-playtest.mp4). This earlier capture predates the one-handed firing update and uses actual Unity cameras in CPU Practice. Fighters are repositioned between shots for repeatability. It includes four equipped skins, a tap, a half charge, a full charge, a vent, a rapid return and an observer view.

[Compare all four receivers in Unity](solar-blaster-skins.jpg). The inspection camera shows the same loaded sun and in-game materials.

## Controls and two-client spot check

1. Start a Coliseum match with two clients and equip different skins. Press T or tap Grab near the free sun. Check that the sun is visible through the receiver on both clients.
2. Aim while running or jumping. Press T or touch Fire and keep it held. Verify one shot on press, forward motion along the crosshair even while backing up, and a brief tap from the free arm. Lift and verify that possession stays with the loose star.
3. Fire ten consecutive shots and compare the release sounds. Have the guest fire across a level deck at 45 degrees and downstairs from an elevated position. Check that the star keeps moving horizontally beyond one magenta station diameter in clear air. After a shot or damage fumble, the former carrier can grab again after one second. The opponent can intercept immediately. Both must be within 9.375 units with a clear line of sight. Carrier motion contributes 20% of its capped velocity.
4. Interrupt possession with a fumble, then disconnect and reconnect. Verify that both views agree on the carrier and the final score.

## Carrier visibility regression

Only the current star carrier should show a blaster. On possession loss, the objective clears the old carrier's weapon and restores the local player's normal arms in the same presentation update. Audio can finish independently. A delayed shot event cannot equip the weapon. No match, movement, damage, shot speed, or RPC settings changed.

For a local check, run the graphical Unity PlayMode cases BlasterTracksOnlyCurrentCarrier, DamageFumblesStarAwayFromImpact, KeyboardGrabsAndThrowsStarBall, TouchFiresBlasterOnRelease, EquippedSkinColorsTheBlockArmsAndBow, StarBowCatchDrawAndReturn and UnderstructureRespawnsOnAReachableDeck. Check the rendered two-client Dyson loopback after the first goal. In a device match, start empty-handed, alternate the carrier, then force a fumble and a respawn. Check both screens and listen for exactly one shot on release.

## Station junction and firing update

- Ramp work changed `ColiseumLandmarks.cs` and regenerated `ColiseumStructureFaces.bytes`. The three gallery forks divide a common entrance edge. Side connectors have openings in the edge lights.
- Star and HUD work changed `StarMatchState.cs`, `StarBowView.cs`, `StarBowSurface.shader`, `DysonObjectiveView.cs`, `BoundaryMatchController.Overthrow.cs`, `BoundaryCpuController.cs` and `BoundaryHUD.Overthrow.cs`. The server checks pickup deadlines independently for each fighter. The owner starts the muzzle flash, predicted flight and sound on the fire press. Observers use the existing accepted-throw notification.
- Ability work changed `ColiseumCosmicAbility.cs`, `CosmicFieldVisual.cs` and the Jet warning in `Docs/DomainOverthrow_Review.md`. Jet strikes after two seconds. The charged Well shows a larger expanding ring, flash and directional sparks.
- Victory audio changed `VictoryCinematic.cs`, the mixes for the four movies under `Assets/Game/Resources/VictoryCinematics/`, and their mix recipe in `tools/cinematics/finish_victory.py`. The live animation adds a windup and a second impact sound selected for the winning skin.
- Regression coverage changed in `StarMatchTests.cs` and `ColiseumInteractionScenarios.cs`. Unity 6000.3.6f1 passed 41 EditMode checks including the structural collision audit. All 13 PlayMode executions across three runs passed, including repeated checks. These exercised the keyboard and touch controls, release and fumble locks, scoring, all four victory poses, the two-second Jet, Gravity Well and ramp contacts. Rendered views were inspected at the north, south and east forks.
- A macOS Development build succeeded with 23 warnings. A rendered host and guest completed the Star Ball loopback scenario with disconnect and rejoin. Both observed one release presentation, matching possession, two scores and the final result. Physical iPhone playback and released-client interoperability remain unverified.

## Files

- Four Blender-authored FBX receivers, eight mono WAV clips and their Unity metadata live under `Assets/Game/Resources/Boundary/SolarBlaster/`.
- `StarBowView.cs`, `StarBowSurface.shader` and `DysonObjectiveView.cs` handle the skin models, arm pose, sun chamber, discharge pulse and audio.
- `StarMatchState.cs`, `BoundaryMatchController.Overthrow.cs` and `BoundaryCpuController.cs` implement launch velocity, the swept range limit and CPU aiming.
- `BoundaryHUD.Overthrow.cs` and `StarTutorialWalkthrough.cs` carry the Fire control text. `StarMatchTests.cs`, `ColiseumOverthrowScenarios.cs` and `ColiseumPlayModeTests.cs` contain the related validation.
- `tools/generate-solar-blaster-sfx.py` uses the existing ElevenLabs helper. ElevenLabs returned HTTP 400 with `invalid_api_key`. The eight clips in this build are synthesized. Running the helper with a valid development credential regenerates the bank.

## One-handed firing verification

Unity 6000.3.6f1 passed all 29 StarMatchTests EditMode cases and four graphical PlayMode tests for keyboard input, touch on press, four skin rigs and station-diameter range. The touch test checks that the second block arm appears at discharge and withdraws. The velocity tests cover rising, falling, strafing and reversing relative to the shot. A macOS Development Player built and passed the rendered host and guest match with reconnect, both scores and terminal results (epoch 762). A retry of the ElevenLabs CLI key check returned HTTP 400. The synthesized WAV bank remains in use.

## Earlier blaster validation

Unity 6000.3.6f1 EditMode passed all 29 cases in `StarMatchTests`, including flat, elevated and downward range limits and the full-charge 45-degree trajectory. Seven distinct graphical PlayMode checks passed:

- `EquippedSkinColorsTheBlockArmsAndBow` checked four receiver meshes and the equipped skins’ block arms.
- `StarBowCatchDrawAndReturn` cycled ten launches, checked consecutive release sample indices, tested vent ownership, and exercised re-catches after a 130 ms wait.
- `SolarBlasterLandsAtOneStationDiameter` fired a live full-charge shot across a level test deck. The first rebound occurred within 0.25 units of the 54.4-unit target, and horizontal distance remained within 0.01 units of the limit throughout the flight.
- `MissedBowShotBouncesOnce`, `StarBallRound`, `KeyboardGrabsAndThrowsStarBall` and `TouchCancelsAndRedrawsStarBow` covered settling, re-catch, scoring, desktop input and a simulated touchscreen.

The final macOS Development Player built successfully. The rendered two-process host and guest test passed with reconnect enabled. Both peers agreed on possession, round epoch 621, two scores and the final result.

## Release impact

Production rollout requires a matching client, Linux dedicated-server rebuild, new container image and Edgegap application-version image update. Firebase needs no deployment. The blaster uses existing RPC signatures and possession snapshots. Physical-device play, headphone localization and rematches were outside the local verification.
