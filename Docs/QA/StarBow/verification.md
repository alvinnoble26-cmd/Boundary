# Star bow playtest

The [gameplay recording](star-bow-playtest.mp4) follows a tap, half draw, full draw, cancel and redraw, immediate return, and the defender watching a draw. It uses the gameplay camera with the HUD omitted and Unity’s captured stereo mix. The fixture positions the fighters for repeatable catches in local CPU Practice.

The [four-skin comparison](equipped-skins.jpg) shows the same fully drawn pose and camera angle for every equipped skin.

## Reproduce in Unity 6000.3.6f1

1. Open Boot and enter CPU Practice. Catch the star with T or the Grab button.
2. Tap T, hold it for about 0.58 seconds, then hold it for at least 1.15 seconds on successive possessions. Compare the spacing between the hands, limb bend, sound and distance. A level launch uses a forward speed of 8, 28 or 48 units per second at those three strengths.
3. Hold T and press Escape. Release T and confirm the star stays in the string. On touch, hold Throw, drag to aim, then lift to fire. Drag onto the visible Cancel label and lift to keep the star.
4. Strafe left and right on level ground. Compare launches with the same aim and charge. For a bounce check, shoot straight up from a clear deck, allow the star to land twice and catch it after it settles.
5. In a two-client match, equip different skins. Have the guest catch, hold, cancel, fire and re-catch. Observe the guest’s block arms, bow color and star from the host. Hit the carrier during the next draw and confirm the string and strain sound disappear. Repeat after reconnecting.

## Changed files

| Area | Files |
| --- | --- |
| Bow, arms and equipped skin | `StarBowView.cs`, `StarBowSurface.shader`, `FirstPersonArmPresentation.cs`, `PlayerAbilities.cs` |
| Star presentation and bow audio | `DysonObjectiveView.cs`, `SolarCorona.shader`, five mono WAV clips under `Assets/Game/Resources/Boundary/StarBow/`, Unity metadata for new assets |
| Authority, input and movement | `StarMatchState.cs`, `BoundaryMatchController.Overthrow.cs`, `BoundaryHUD.Overthrow.cs`, `PlayerMovement.cs` |
| Validation | `StarMatchTests.cs`, `ColiseumOverthrowScenarios.cs`, `ColiseumPlayModeTests.cs`, `MetroLoopbackSmoke.cs` |
| Documentation and captures | `Docs/DomainOverthrow_Review.md`, `Docs/QA/StarBow/` |

The [design notes and exact ElevenLabs prompts](../../DomainOverthrow_Review.md#elevenlabs-replacement-prompts) document the synthesized clips and the intended replacements. ElevenLabs rejected the configured credential as a key ID.

## Unity Test Runner results

- EditMode passed all 25 cases in `StarMatchTests`, including level-aim tap, half and full launch velocity, lateral drift, ballistic integration and goal intersection.
- Graphical PlayMode passed `EquippedSkinColorsTheBlockArmsAndBow`, `KeyboardGrabsAndThrowsStarBall`, `MissedBowShotBouncesOnce`, `StarBallRound`, `StarBowCatchDrawAndReturn` and `TouchCancelsAndRedrawsStarBow`.
- The ten-catch scenario uses the authoritative possession, draw and release handlers, exercises a non-carrier’s rejected cancel attempt, and starts the next throw as early as 20 milliseconds into a draw. The touch test drives Unity’s Input System with a simulated touchscreen. The bounce test counts upward reversals on a level test deck, checks the settled center height against the actual star radius and picks it up again.
- An additional run of the broader `PhoneTouchAndSafeAreas` scenario stopped in loadout navigation before gameplay. Its lookup for `Grapple base move/Action` returned null.
- The macOS development-player build succeeded. Unity reported 23 warnings on the final validation build. Physical iPhone performance and headphone localization still require a device playtest.

## Multiplayer validation

`python3 tools/test-metro-loopback.py /tmp/boundary-bow-verified/Boundary.app --overthrow --rejoin` passed on both independent macOS processes. The guest caught, canceled, redrew and released through its owner RPCs. Both peers observed the fumble, the same round epoch after reconnecting, both ignitions and the terminal win/loss.

The rendered run of `python3 tools/test-metro-loopback.py /tmp/boundary-bow-matched/Boundary.app --overthrow --rendered --rejoin` also passed on both processes. It counted exactly one release presentation on each peer, checked both result screens and recorded the same 2–0 score. The local test fixture arranges the re-catch, strikes a registered tile for the debris check and waits for the guest to observe the round reset before forcing the second goal. Rematches and physical-device multiplayer were outside this run.

## Shipping

Online rollout requires a matching client, Linux dedicated-server rebuild, new container image and an Edgegap application-version image update. The bow requires no Firebase deployment. Production deployment and released-client routing were outside this local playtest.
