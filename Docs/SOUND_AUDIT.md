# Entropy Zero audio audit

Unity 6000.3.6f1 · December 28, 2026 · Dyson and Rift Rings

## ElevenLabs implementation

The client now includes **132 original ElevenLabs effects** in [OrbitFX](../Assets/Game/Resources/Boundary/OrbitFX). The 116 one-shots and 16 loops are mono 44.1 kHz WAVs. The clips share a palette of cushioned metal contacts, clear glass transients, air pressure and plasma textures. Short UI sounds leave room for gameplay alerts. Loops have crossfaded seams. No ElevenLabs credentials or generation requests are used in the game.

[The playback code](../Assets/Game/Scripts/SfxManager.Orbit.cs) uses the existing SfxManager. It reuses up to 24 event sources and keeps four slots available for local cues. Loops follow the object that owns them. The Sound Effects setting controls both types, along with existing Unity effects. Only the music sources bypass listener volume. The music assets and the four-second matchup arrangements are unchanged.

### What to listen for

| Audit items | Changes and decisions |
|---|---|
| 1–16 | Softer navigation, back, switches, controls, positioning, reset, saved settings, purchase recovery and destructive-action warnings. Release the effects slider to sample the new level. Music changes stay free of ticks. |
| 17–32 | Slot-dependent equip and removal, guide steps, mode selection, search, cancellation, room population, fallback, ready, failed connection and replay. The current loadout replaces the oldest skill at capacity. Replacement sounds successful. There is no new automatic reconnect flow. |
| 33–54 | Grounded footsteps, landings, stops, surface changes, station, wind, tower, current, undercity, gravity, boundaries, coaches, express cars, lifts, rail states, jump pads and release. Surface identification uses the collider name and coach support. Unrecognized surfaces use stone. Ambient zones crossfade near the local fighter. |
| 55–72 | Grapple attachment, cable load and release, dash tails, charged blade threshold, rejection and cancellation, rapid-hit attenuation, teammate and enemy knockouts, pod recovery, shield release, tower and hull damage, and exit hold. The team assist accent uses the confirmed winning pass. There is no individual assist event. |
| 73–82 | Gravity Well gathering and captured rubble, sustained Star Flare, active Singularity and expiry, platform spring and absorbed shots, Void entry, separated Charge levels, Echo expiry and Magnetar pairing. Wormhole already emits at both ends. Jet retains its existing warning timing. |
| 83–105 | Start impact, Star Ball spawn, catches, possession, charge, drop, bounce, score, match point, sudden death where supported, Rift opening, team and rival pickups, grouped rings, spills, transfers, recovery, hold changes, ties, and results. The existing final three strikes take priority. |
| 106–127 | New victory layers for Beard, Turtle, Sun Ducker, Stripes, Nova and Ember. The three complete timed tracks remain intact. Gallery selection, deliberate spins, suit and tint actions, pressure valve, paper fold and wing changes use character-specific accents. Automatic portrait movement and decorative trails remain silent. |
| 128–142 | Gallery browsing, end stops, equip and remove, pending and rejected actions, confirmed rewards, daily capsule, mastery, chapter and bundle completion. Replay skips the wallet credit accent. Existing tier sounds and guided swipes stay in use. |
| 143–150 | Music stays out of combat. Both match intros still use Music. The menu track fades back in on return. Optional new musical themes and variations remain listening proposals. |
| 151–157 | Mute, independent level, source routing, clip integrity and scene transition checks are covered below. Phone speakers, headphones, online conditions and subjective mix balance need hardware listening. |

**Limits of the current signals.** The client uses existing replicated state and local presentation events. It estimates a fumble from an unaccompanied release, a bounce from descending then rising motion, and a recovered spill from pickup location. Network delay can affect those distinctions. The sustained beam follows the active cast. It has no separate replicated contact track. Ride capture is available on the simulating fighter. Nearby clients hear spatial movement and transport sounds from locally available state. The game sends no new audio messages.

### Client files


<details>
<summary>Playback, event and test files</summary>

- **Scripts** — [EffectsPreview.cs](../Assets/Game/Scripts/EffectsPreview.cs), [SfxManager.Orbit.cs](../Assets/Game/Scripts/SfxManager.Orbit.cs), [SfxManager.cs](../Assets/Game/Scripts/SfxManager.cs).
- **Abilities** — [ChargeAbility.cs](../Assets/Game/Scripts/Abilities/ChargeAbility.cs), [CosmicFieldVisual.cs](../Assets/Game/Scripts/Abilities/CosmicFieldVisual.cs), [DashAbility.cs](../Assets/Game/Scripts/Abilities/DashAbility.cs), [GrappleAbility.cs](../Assets/Game/Scripts/Abilities/GrappleAbility.cs), [HollowAbility.cs](../Assets/Game/Scripts/Abilities/HollowAbility.cs), [VoidAbility.cs](../Assets/Game/Scripts/Abilities/VoidAbility.cs).
- **Feedback** — [AbilitySfx.cs](../Assets/Game/Scripts/Abilities/Feedback/AbilitySfx.cs).
- **AbilitiesRegistry** — [ColiseumLoadoutMenu.cs](../Assets/Game/Scripts/AbilitiesRegistry/ColiseumLoadoutMenu.cs), [PlayerAbilities.CityProjectiles.cs](../Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.CityProjectiles.cs), [PlayerAbilities.ColiseumKit.cs](../Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.ColiseumKit.cs), [PlayerAbilities.Echo.cs](../Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.Echo.cs), [PlayerAbilities.cs](../Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.cs).
- **Boundary** — [BoundaryHUD.Audio.cs](../Assets/Game/Scripts/Boundary/BoundaryHUD.Audio.cs), [BoundaryHUD.Duel.cs](../Assets/Game/Scripts/Boundary/BoundaryHUD.Duel.cs), [BoundaryHUD.Overthrow.cs](../Assets/Game/Scripts/Boundary/BoundaryHUD.Overthrow.cs), [BoundaryHUD.Rift.cs](../Assets/Game/Scripts/Boundary/BoundaryHUD.Rift.cs), [BoundaryHUD.cs](../Assets/Game/Scripts/Boundary/BoundaryHUD.cs), [BoundaryMatchController.Overthrow.cs](../Assets/Game/Scripts/Boundary/BoundaryMatchController.Overthrow.cs), [BoundaryPlayerState.Respawn.cs](../Assets/Game/Scripts/Boundary/BoundaryPlayerState.Respawn.cs), [CityFractureWorld.cs](../Assets/Game/Scripts/Boundary/CityFractureWorld.cs), [ColiseumHoverBus.cs](../Assets/Game/Scripts/Boundary/ColiseumHoverBus.cs), [ColiseumMobility.cs](../Assets/Game/Scripts/Boundary/ColiseumMobility.cs), [ColiseumSkybridge.cs](../Assets/Game/Scripts/Boundary/ColiseumSkybridge.cs), [DysonObjectiveView.cs](../Assets/Game/Scripts/Boundary/DysonObjectiveView.cs), [StarBowView.cs](../Assets/Game/Scripts/Boundary/StarBowView.cs), [StarMatchState.cs](../Assets/Game/Scripts/Boundary/StarMatchState.cs).
- **GameRegistry** — [AscentPanel.Market.cs](../Assets/Game/Scripts/GameRegistry/AscentPanel.Market.cs), [AscentPanel.Rewards.cs](../Assets/Game/Scripts/GameRegistry/AscentPanel.Rewards.cs), [AscentPanel.Shop.cs](../Assets/Game/Scripts/GameRegistry/AscentPanel.Shop.cs), [AscentPanel.cs](../Assets/Game/Scripts/GameRegistry/AscentPanel.cs), [ColiseumMatchSearch.cs](../Assets/Game/Scripts/GameRegistry/ColiseumMatchSearch.cs), [ControlLayoutEditorUI.cs](../Assets/Game/Scripts/GameRegistry/ControlLayoutEditorUI.cs), [EditableControlWidget.cs](../Assets/Game/Scripts/GameRegistry/EditableControlWidget.cs), [FirebaseLobbyManager.cs](../Assets/Game/Scripts/GameRegistry/FirebaseLobbyManager.cs), [GameExitButton.cs](../Assets/Game/Scripts/GameRegistry/GameExitButton.cs), [GameManager.cs](../Assets/Game/Scripts/GameRegistry/GameManager.cs), [MenuUIController.cs](../Assets/Game/Scripts/GameRegistry/MenuUIController.cs), [PracticeModePanel.cs](../Assets/Game/Scripts/GameRegistry/PracticeModePanel.cs), [SettingsMenu.cs](../Assets/Game/Scripts/GameRegistry/SettingsMenu.cs), [SkinPreview3D.cs](../Assets/Game/Scripts/GameRegistry/SkinPreview3D.cs), [SkinPurchaseManager.cs](../Assets/Game/Scripts/GameRegistry/SkinPurchaseManager.cs), [StarTutorialWalkthrough.cs](../Assets/Game/Scripts/GameRegistry/StarTutorialWalkthrough.cs), [VictoryCinematic.cs](../Assets/Game/Scripts/GameRegistry/VictoryCinematic.cs).
- **Player** — [PlayerMovement.Audio.cs](../Assets/Game/Scripts/Player/PlayerMovement.Audio.cs).
- **UI** — [EntropyMusic.cs](../Assets/Game/Scripts/UI/EntropyMusic.cs).
- **EZKit** — [EZRestyle.cs](../Assets/Game/Scripts/UI/EZKit/EZRestyle.cs).
- **Editor** — [ColiseumPlayScenarios.cs](../Assets/Game/Tests/Editor/ColiseumPlayScenarios.cs), [StarMatchTests.cs](../Assets/Game/Tests/Editor/StarMatchTests.cs).
- **PlayMode** — [ColiseumPlayModeTests.cs](../Assets/Game/Tests/PlayMode/ColiseumPlayModeTests.cs).
- **Environment** — [VoidFlagshipController.cs](../Assets/Scripts/Environment/VoidFlagshipController.cs).

</details>

### Implementation checks

- Verified all 132 WAV files have distinct sample data, valid mono imports, unique Unity asset identifiers and a reference from the game. The bank contains about 101 seconds of audio.
- Graphical Unity PlayMode in an isolated project copy ran 24 distinct checks. 24 passed on the latest attempt.
- The bank test started all 132 clips through the game, checked mute behavior and stopped all 16 loops. The split-screen victory test included Nova and Ember.
- The repeat menu sweep recorded one immediate effect on each of 55 button invocations across 37 controls, including ten equip and ten remove events. Play Now was reached on the second route. The legacy Ability Information controls were unavailable. The current preview sweep loaded and rotated nine fighters, seven tints and six rare or epic suits. The two older road suit identifiers still have compatible cues. Unity also logged brief intervals without a listener and cached-Animator assertions during the split-screen fixture. Both occurred in pre-implementation logs. No live store transactions, online matchmaking, physical speaker checks or two-device sessions were performed.
- No new RPCs, gameplay authority changes, account data, services or release settings. This needs client validation only. No Linux server rebuild, container image, Edgegap application or version update, or Firebase deployment is required.

<details>
<summary>Unity Test Runner cases</summary>

- `AbilityAudioVoidAndMusic` — passed
- `CatalogAudio` — passed (temporary audit instrumentation)
- `DysonTeamPractice` — passed
- `EchoRecallAndTimeout` — passed
- `FirstMenuTutorialWalksThroughLoadoutAndPractice` — passed
- `GrappleReleaseModes` — passed
- `IndependentAudioSliders` — passed
- `LoadoutAndLiveHud` — passed
- `MatchIntroMusic` — passed
- `MoreButtons` — passed (temporary audit instrumentation)
- `OrbitEffectsAndMute` — passed
- `PracticeMatchesMultiplayerButtons` — passed
- `RailBoostMatchesMovementSpeed` — passed
- `RiftRingRound` — passed
- `RiftTeamPractice` — passed
- `RubbleSoundsOnlyAtContact` — passed
- `SingularityBlocksLane` — passed
- `SkinsButtonOpensAscentGalleryWithAudio` — passed
- `StarBallRound` — passed
- `SweepMenu` — passed (temporary audit instrumentation)
- `SwordContestAndCrescent` — passed
- `TeamVictorySplitScreen` — passed
- `TimedRescuePods` — passed
- `TouchMovementAndJumps` — passed

</details>

### Verify the mix on device

1. In Options, turn Music off. Drag Sound Effects from 100% to 50% and then zero. Release it at each stop. Check the sample and menu buttons. Restart to verify persistence.
2. Set Sound Effects to zero and Music above zero. Start both modes in 1v1 and 2v2. Confirm that the four-second music cue survives, with no effects or combat soundtrack. Reverse the settings to check the start impact.
3. With headphones and then the phone speaker, compare nearby steps on stone and glass, jump onto a coach, grapple, fire the beam, drop the Star Ball and interrupt a Rift hold. Exit during a loop and check that the menu is clear.
4. Use two clients with different levels. Compare teammate and opponent sounds, then disconnect, rematch and background the phone. Use sandbox store accounts for restore, cancellation and purchase checks.

## Original audit before implementation

The numbered entries and measurements below describe the initial review. The implementation notes above supersede that baseline.

**Start with movement, objective ownership and actions that fail silently.** Players should be able to tell what changed without looking away from the fight. Give each event one job. Reserve the brightest, most urgent sounds for imminent threats and match decisions.

The original audit introduced the independent Sound Effects slider. The following list guided the subsequent ElevenLabs work.

[First production pass](#first-production-pass) · [Options](#home-options-and-controls) · [Loadout and matchmaking](#loadout-tutorial-and-matchmaking) · [Map](#arena-surfaces-and-transit) · [Combat](#combat-feedback-and-destruction) · [Abilities](#ten-tactical-abilities) · [Game modes](#dyson-rift-rings-and-round-flow) · [Skins](#characters-suits-and-cosmetics) · [Rewards](#ascent-gallery-store-and-rewards) · [Music](#where-music-helps) · [Mix](#mix-and-accessibility-checks) · [Test coverage](#coverage-and-limits)

## What the checks showed

I muted the menu and both match cues in isolated Unity PlayMode runs. I inspected button events, clip starts, loaded prefabs, audio routing and WAV samples. These are runtime and signal checks. I did not listen to the output through headphones or phone speakers. A quiet source, a missing listener, an unobserved one-shot and a genuinely missing cue can sound identical to a player.

**55 targeted button presses produced 44 standard click events and 11 presses without one.** The counts come from the two dedicated menu passes. They exclude other gameplay and automated fixture presses. Each named control below was invoked while active. The instrumented click path recorded Candy Touch on the same frame when present.

| Control | Presses without the standard click | Recommended response |
|---|---:|---|
| Home → Tutorial | 2 | Match the other home buttons. |
| Learn by Playing → Back | 1 | Use the return sound. |
| Options → Screen Flashes | 2 | Match Damage Screen Shake, then distinguish on from off. |
| Multiplayer → Dyson and Rift Rings | 2 | Confirm an actual mode change. |
| Practice → Dyson and Rift Rings | 2 | Use the same sound as Multiplayer. |
| Practice → Back | 1 | Use the return sound. |
| Practice → Playground | 1 | Acknowledge the accepted launch before loading. |

I pressed all ten tactical cards twice. Their shared click did fire. The missing distinction is equip versus remove. Play Now invoked Play and produced one click. Avoid double binding that path. The current menu binder scans once, while several panels are created later. Inspect [SfxManager](../Assets/Game/Scripts/SfxManager.cs), [PracticeModePanel](../Assets/Game/Scripts/GameRegistry/PracticeModePanel.cs) and [StarTutorialWalkthrough](../Assets/Game/Scripts/GameRegistry/StarTutorialWalkthrough.cs) first.

**The map sweep sampled 597 positions.** I moved the practice fighter through 128 positions on each of three terraces, eight docks, five points on each spoke, all 20 Rift sites, all 24 named district roofs, the station return walk, skybridge and lift endpoints, express docks, and nine points along each of eight rails and four launch paths. These were sampled positions, including endpoints that can coincide. This was not a continuous walk over every polygon. The probe saw one distinct active assigned clip, Mech Game Item hit 3, during this sweep. It did not identify a continuous transit or environmental bed. The corresponding movement and map code also lacks dedicated footstep and vehicle loops. A source scan does not identify every PlayOneShot call.

**22 previews were loaded and rotated.** The seven named fighters, eight additional suits and seven tints all created render textures. None had an AudioSource under its preview world. A shared UI click can still play from outside that world. Keep automatic rotation quiet.

**Four source files touch full scale.** I counted integer samples at either limit of the original 16-bit WAVs. This flags limited headroom. Audible distortion still needs a listening check in Unity.

| Audio asset | Full-scale samples | Next check |
|---|---:|---|
| JetActive | 34 | Listen beside the charge and the blast before reducing its gain. |
| SwordContact | 9 | Test overlapping sword contact and local hit feedback. |
| MagnetarCharge | 1 | Check pole placement at close range. |
| MagnetarBlast | 1 | Compare with the quieter sustained arc. |

The biggest victory level difference worth checking is VictoryNova against VictoryLanding. Their raw sample peaks are approximately −1.2 and −17.4 dBFS. The mixes also include separate windup and impact layers. Compare the complete Stripes and Turtle performances before changing the files. See [VictoryCinematic](../Assets/Game/Scripts/GameRegistry/VictoryCinematic.cs).

## How to use this list

- **P1** affects a decision during play or leaves a player unsure whether an input worked.
- **P2** improves orientation, consistency or character identity.
- **P3** adds detail after the important signals are readable.
- **Add** means I found no dedicated sound for that distinction in the paths reviewed. A general click or impact may already play. **Change** identifies something to retune or separate. **Check** is a listening or device test before committing to new audio. **Keep** protects a useful behavior.

## First production pass

| Priority | Moment | Change | How to tell it works |
|---|---|---|---|
| P1 | Feet touch the ground | Give walking, landing and skidding distinct contact sounds. | Jump onto a roof, glass and a moving coach. Each contact plays once. |
| P1 | Grapple | Separate line fired, anchor caught, missed and released. | With the reticle hidden, tell whether to jump or retry. |
| P1 | Star Ball changes hands | Give pickup, forced loss, interception and recovery separate cues. | With the HUD hidden, tell who can shoot. |
| P1 | Rift lead changes | Mark the start, interruption and reversal of a hold. | A tie immediately stops the sense of an active countdown. |
| P1 | Buttons created after menu load | Route runtime buttons through the same click path once. | Each enabled press gives one response even after back and reopen. |
| P1 | Ability refused | Give one soft refusal on an intentional press. | Holding a cooling ability never produces repeated clicks. |
| P1 | Respawning | Replace the teleport sound on pod arrival. | Identify an incoming respawn separately from a Wormhole. |
| P1 | Traversal | Signal rail availability, launch, capture and release. | Approaching a broken rail never sounds like a successful boost. |

## Home, options and controls

1. **P1 · Change** — Make the existing Candy Touch click consistent on late-created buttons. The menu binding runs once after scene load. A button built after that pass needs an explicit binding. Avoid adding another click to Ascent buttons that already bind their own.
2. **P2 · Change** — Shorten the home click tail and compare a dry, soft mechanical tap with Candy Touch on a phone. Repeated navigation should not sound like collecting rewards.
3. **P2 · Add** — Give Back a lower, shorter response than entering a panel. Use it on nested dialogs too.
4. **P2 · Add** — Give Play one brief forward motion sound when the next panel actually opens. Skip it when the first-match prompt takes over.
5. **P2 · Add** — Use a quiet two-position switch for damage shake and screen flashes. High for on, low for off. Replace the generic click on those controls.
6. **P2 · Add** — Preview the Sound Effects level once on drag release using a familiar short UI sound at the new volume. Zero stays silent.
7. **P3 · Keep** — Leave Music drags free of ticks. The changing menu track is the preview. Never force music on to demonstrate a setting.
8. **P2 · Add** — In Edit Controls, give a handle one pickup tap and a short release when placed. Continuous finger motion stays quiet.
9. **P2 · Add** — Indicate each new snap or clamp boundary once during button resize. Use a duller edge tap when the control cannot move farther.
10. **P3 · Add** — Move bar gets a short slide ending in a latch at the opposite edge.
11. **P1 · Change** — Distinguish Reset, Cancel and Save. Reset previews defaults, Cancel discards and Save confirms only after persistence succeeds.
12. **P3 · Add** — One restrained center detent for default sensitivity and field of view. No sound per percentage point.
13. **P2 · Add** — Other Information and its Back action should mirror the main panel sounds. Account prompts should sound neutral.
14. **P1 · Add** — Restore Purchases needs separate pending, restored, nothing found and failed responses. Play success only for a verified restore.
15. **P2 · Add** — Use a quiet warning for a destructive account confirmation, then silence on timeout. Never use a prize or purchase sound there.
16. **P3 · Keep** — Privacy and Support need only the press response. No sound should keep playing behind the external browser.

## Loadout, tutorial and matchmaking

17. **P1 · Add** — Equip a tactical card with a latch and a pitch tied to slot one, two or three. Use the reverse on removal.
18. **P1 · Add** — If all three slots are occupied, give one low double tap on a rejected selection. Preserve the existing three-slot rule.
19. **P2 · Add** — Ability Information should open with a soft page sound. Reserve a stronger accent for a real loadout change.
20. **P3 · Keep** — Scrolling across the ten cards and looking at the fixed Dash, Grapple and Slice descriptions should not trigger cast sounds.
21. **P1 · Add** — Give the tutorial spotlight a single attention cue when the required control changes. Never repeat it each time the highlight pulses.
22. **P2 · Add** — Mark a successful lesson step with a short rising pair. A corrective hint gets one softer sound after a delay.
23. **P2 · Add** — Use a resolved version of the same pair for finishing a lesson. Do not layer it over the first sound of the next screen.
24. **P1 · Add** — Dyson and Rift Rings mode changes need immediate selection feedback in both Practice and Multiplayer. Re-selecting the active mode should not replay a transition.
25. **P2 · Add** — Give 1v1 and 2v2 one and two tightly grouped pulses respectively. Use the same language on Find Match and Host.
26. **P1 · Add** — Confirm a queue request once when accepted, with a different cue on cancellation. Avoid a looping search beep.
27. **P1 · Add** — Mark opponent found, CPU fallback and timeout differently. A timeout must not sound like a successful pairing.
28. **P2 · Add** — Distinguish a room member joining from leaving. Coalesce several roster updates from the same refresh.
29. **P1 · Add** — Host-ready gets one clear chime when the last required seat fills. Do not replay on roster refresh.
30. **P2 · Add** — Confirm a successful code copy with a soft tick. Invalid or expired room codes should receive the same gentle refusal used in settings.
31. **P1 · Add** — For disconnect and reconnect, use opposing two-note signals. Suppress them on normal exit and scene teardown.
32. **P2 · Add** — On Play Again, confirm the accepted request once. Do not replay the victory sound when the old result screen redraws.

## Arena, surfaces and transit

33. **P1 · Add** — Trigger local footsteps by distance traveled while grounded. Stop immediately on free fall, grapple, knockback, or standing still on a moving deck.
34. **P1 · Add** — Give nearby opponents directional footsteps with a short audible radius. Match distance and loudness across all paid and earned skins.
35. **P2 · Add** — Keep teammate footsteps quieter and less sharp, especially in 2v2. Avoid four equally prominent local step tracks.
36. **P1 · Add** — Use landing speed to select a soft step, solid boot impact or heavy landing. Keep the existing jump sound for takeoff.
37. **P2 · Add** — Separate dense stone on the terraces, hollow metal on bridges, ringing hull plates and light glass taps. A normal step must never imply glass broke.
38. **P2 · Add** — A short scrape on a hard stop or fast reversal should end as the player settles. Do not run a slide loop for tiny joystick corrections.
39. **P2 · Add** — Introduce a faint energy current under the eight radial aqueducts. Fade it at both ends so crossings have an audible boundary.
40. **P3 · Add** — Give outer overlooks exposure through light wind. Sheltered ramps and undercrofts should lose that high end.
41. **P3 · Add** — Use a low, sparse power pulse at the cyan tower and a more enclosed reflection in the sphere station. Crossfade as the player moves between spaces.
42. **P2 · Add** — At the four station approaches, a short acoustic change should locate the doorway. Reserve an explicit chime for real device activation.
43. **P2 · Add** — Give undercity recovery platforms a low machinery bed distinct from the open roofs. Reduce it during danger warnings.
44. **P1 · Add** — At the void edge, introduce a rising local pull sound before the existing escape warning. Fade promptly on recovery.
45. **P1 · Change** — The HUD uses the horizon cue for both void and bounds. Use a deep inward sweep for the void and a dry outward pair for the perimeter.
46. **P1 · Add** — Give a successful return to safe ground a small release sound. Cancel the warning immediately on recovery, death or exit.
47. **P2 · Add** — Hover coaches need a spatial approach, brief braking sound and subdued cabin vibration. Pool nearby sounds instead of running every vehicle at full level.
48. **P1 · Add** — Mark docking and imminent departure at the eight berths with different signals. Fire once per stop, even when the rider stays aboard.
49. **P2 · Add** — Express cars should have a faster rising drive sound and a softer deceleration at each terminal. Keep them distinct from the orbital coaches.
50. **P2 · Add** — Add lift motor start, travel and floor lock at both skybridge ends. Stop the loop when the lift stops or leaves audible range.
51. **P1 · Add** — Signal rail energizing, impending power loss and broken support. Only the nearest usable rail should advertise readiness.
52. **P1 · Add** — A rail capture needs a short magnetic snap, a speed-related glide and a clean release on dismount or interruption.
53. **P1 · Add** — Each jump pad needs a compression hit, launch impulse and airborne rush. Let the regular surface system own touchdown.
54. **P3 · Keep** — Avoid a continuous sound on every decorative light, tower and sign. Use a few local landmarks so combat stays readable.

## Combat, feedback and destruction

55. **P1 · Add** — Separate Grapple launch, anchor bite, missed target and early release. The launch cue alone cannot tell the player they are attached.
56. **P2 · Add** — Increase cable tension gently as the swing loads. Cut the tail on jump release so the landing stays distinct.
57. **P2 · Change** — Keep DashRush for motion. Give a wall stop a short contact accent and a clean dash a much softer tail.
58. **P1 · Change** — Keep SliceCut, SliceWave and SwordContact separate. A missed swing must never include the contact layer.
59. **P1 · Add** — Give the charged crescent one ready cue at the threshold. Suppress it if released early.
60. **P2 · Keep** — Parry is retired in Coliseum. Do not commission a parry cue for the current loadout. If a projectile is intercepted by a live platform, use its own short defensive impact.
61. **P1 · Add** — On cooldown, invalid aim or no legal target, play a short local refusal once per deliberate attempt. Do not broadcast it or repeat from a held touch.
62. **P2 · Add** — For touch aiming, entering the cancel area gets one soft detent. Leaving it can rearm silently. A canceled cast must never play the launch sound.
63. **P1 · Change** — Keep dealt and taken hit profiles distinct. Reduce secondary accents during rapid multi-hit fields so they cannot bury a new incoming hit.
64. **P2 · Add** — A confirmed assist should sound lighter than a knockout. Coalesce assists from repeated ticks against one target.
65. **P1 · Change** — Preserve DeathImpact for the eliminated player. Separate a teammate knockout from an enemy elimination using short, opposing pitch contours.
66. **P1 · Change** — Replace the pod's shared teleport clip with a reconstruction sequence ending in a mechanical seal. Line up the last click with control returning.
67. **P1 · Add** — Let spawn protection expire with a brief close-up shield release. Avoid a continuous invulnerability alarm.
68. **P2 · Add** — A falling tower deserves a short structural groan before the heaviest debris impact. Base it on actual separation, never on cosmetic chips.
69. **P2 · Change** — Preserve the existing glass and stone contact limits. Check glass ticks and small chips at low phone volume and keep the heavy hit audible when the five voices are busy.
70. **P2 · Change** — Give flagship plating a metallic strain and tearing sound. Its damage path uses the structure and debris bank. Distinguish a cracked module from a detached one.
71. **P3 · Keep** — Loose pieces stay silent at spawn. Use collision velocity to select the contact. Avoid playing one sound per fragment.
72. **P1 · Add** — Give a loaded exit hold a rising, local tone that cuts on cancellation. Arming, abandoning and confirming the exit should be unmistakable.

## Ten tactical abilities

| # | Ability | Priority | Recommended change |
|---|---|---|---|
| 73 | Gravity Well | P1 | Keep the implosion. Add a low gathering sound that changes when debris is captured and stops on release. Empty and loaded shots should differ. |
| 74 | Star Flare | P1 | Preserve charge and blast. Add a thin sustained beam during the two-second carve, with a short break when the beam leaves solid material. |
| 75 | Singularity Orb | P1 | Keep launch and collapse. Give the active denial zone an audible boundary and a short warning before it expires. Limit debris suction accents. |
| 76 | Spatial Platform | P1 | Give placement, spring contact and a successful intercepted shot distinct sounds. Use the existing metallic bank only for an actual ball ricochet. |
| 77 | Wormhole | P2 | Keep windup, arrival and failure. Pan departure and arrival from their own locations. Avoid a second generic teleport at the destination. |
| 78 | Void | P1 | Keep start, loop, slash and end. Mark the domain boundary crossing and stop the loop on skip, timeout, death or scene change. |
| 79 | Charge | P2 | Preserve first tick and second tick. Differentiate the delayed hit from another cast. Keep both below the local damage warning. |
| 80 | Echo | P2 | The activation, recall and expiry clips already differ. Add one low last-chance pulse near expiry, suppressed if recall already succeeded. |
| 81 | Magnetar Flux | P1 | Keep charge, active and blast. Separate a valid second anchor from an invalid one. Stop the ongoing arc sound when either support is lost. |
| 82 | Accretion Jet | P1 | Keep the existing charge-to-active handoff at 0.8 seconds for the two-second column delay. Check the vertical threat on floors above and below. The older audio manifest describes a longer warning. |

## Dyson, Rift Rings and round flow

83. **P1 · Add** — When gameplay unlocks, use one short start impact after the portraits clear. It must still work at Music 0. Skip the cue on a mid-round reconnect.
84. **P2 · Add** — For Dyson, signal the newly available Star Ball from its actual location. Limit the range and stop on pickup.
85. **P1 · Change** — Keep the local blaster intake. Add a separate, quieter team possession change so a remote steal is obvious.
86. **P1 · Add** — Mark a forced fumble with a falling sound. Throwing intentionally, being hit and losing the ball to the void should never sound identical.
87. **P2 · Change** — The blaster already has idle, charge, vent and four discharges. Reinforce full charge once and reduce the idle loop when holding without aiming.
88. **P2 · Change** — Keep the speed-sensitive flight sound. Scale a close pass by distance to the listener and cool it down per flight.
89. **P1 · Add** — Mark a catch or a stolen pass with a clean snap at the new carrier. Avoid replaying intake when predicted and confirmed ownership agree.
90. **P2 · Add** — Differentiate a first legal bounce, a bank off a temporary platform and a ball reset. Let the ricochet keep its position in space.
91. **P1 · Change** — Keep the existing Dyson ignition. Add a short favorable or unfavorable response after the ignition according to the scoring team.
92. **P1 · Add** — Signal match point once. When a second goal ends the round, clear the score tail before the victory performance.
93. **P1 · Add** — Entering sudden death needs a distinct warning with a quick decay. Do not restart it on every clock correction.
94. **P2 · Change** — Rift Rings already signals the next beacon. Give its five-second preview and actual opening a related pair of sounds with different endings.
95. **P1 · Change** — Keep the current pickup batching. Distinguish ally and opponent collections by tone as well as attenuation. Both currently use the same reduced gain for nonlocal pickups.
96. **P2 · Add** — Convey a multi-ring pickup with one richer tail after the batch. Cap it at one sound even for ten rings.
97. **P1 · Change** — Split RingSpill into a recoverable drop and an irreversible void transfer. Use a scattering texture for the former and a draining sweep for the latter.
98. **P1 · Add** — Make local recovery of spilled rings distinct from collecting a new ring. Keep the opponent's recovery less prominent.
99. **P1 · Add** — Give the first clear lead at ten or more rings a short rising confirmation, with a lower warning for the trailing team.
100. **P1 · Add** — When a tie cancels a hold, stop the rising urgency and play a clean interruption. Do not use the spill sound unless rings actually fell.
101. **P1 · Change** — Keep the final three escalating strikes. Reduce competing pickup and field tails during those strikes, then clear them at the winning instant.
102. **P2 · Add** — Team mode needs one distinct shared-total update when a teammate's collection starts the hold. Combine it with the lead cue.
103. **P2 · Check** — The legacy phase, disaster and horizon tones still exist. Only add disaster-specific warnings for rulesets that actually enable those events. Keep map ambience separate from hazard alerts.
104. **P1 · Add** — A loss deserves its own short downward result cue. Keep the sound of the final knockout separate from the match result.
105. **P2 · Change** — Replace the fallback win path's dash18 asset with a dedicated result sound. Skip it when a full victory performance already played.

## Characters, suits and cosmetics

Keep gameplay-critical timing, range and loudness equivalent across skins. Cosmetic detail should sit behind a common cast or impact. A paid skin must never make an incoming attack harder to hear.

| # | Character | Existing audio and proposed change |
|---|---|---|
| 106 | Beard | Keep VictoryGlint. Replace the Echo activation and expiry layers used in the pose with a visor servo and soft lens click. Give the basic blaster its cleanest, least embellished signature. |
| 107 | Turtle | Keep VictoryLanding. Replace the platform bank and rubble layer with a shell tuck, spring and cushioned shell landing. Add a low shell knock under close dash stops. |
| 108 | Sun Ducker | Keep VictoryBlade. Replace generic structural breakage in the sword pose with a hot blade strike and a short cooling hiss. Give the gallery turn a small hilt shift. |
| 109 | Stripes | Keep VictoryNova. Rework the Jet charge and dwarf collapse layers into a flight ignition and widening pass. Preserve a gap before the final eruption. |
| 110 | Burponaut | Keep the bubble dash, blaster load/fire and timed victory track. Use one pressure-valve pop when the suit settles after a heavy landing. Suppress repeated bubbles on short hops. |
| 111 | Flipshred | Preserve the paper grapple, slice, dash and blaster accents. Use a tight paper fold at the gallery reveal. Check that the ink swipe never hides a real sword hit. |
| 112 | Solmolt | Keep moth arrival, dash, blaster and timed victory audio. Add a soft wing unfurl when the visible stage changes. Do not replay it on every visual refresh. |
| 113 | Lower City suit | Add a short brushed-alloy clasp only when this suit is applied. Keep regular movement unchanged. |
| 114 | Nova Rare | Give preview selection a compact expanding spark, lower than a reward reveal. |
| 115 | Solar Rare | Use a warm ignition flick at equip, shorter than Sun Ducker's blade effect. |
| 116 | Tidal Rare | Use one filtered ripple on equip. Avoid a continuous water loop during movement. |
| 117 | Ember Rare | Use a two-grain crackle that ends before the next card can settle. |
| 118 | Nova Epic | Extend the Nova spark with a single delayed response. Vary the rhythm while keeping the same volume. |
| 119 | Solar Epic | Follow Solar's ignition with a short radiant chord on reveal. Keep it out of combat. |

120. **P2 · Change** — Victory split screen already pans and halves the two voices. Check simultaneous peaks on a mono phone. Stagger only nonessential accents if both winners hit at once.
121. **P2 · Change** — Beard, Turtle, Sun Ducker and Stripes share a blaster intake at victory start. Replace it with a neutral camera transition or leave the opening quiet.
122. **P2 · Keep** — Burponaut, Flipshred and Solmolt use complete timed victory tracks. Preserve their deliberate gaps. Avoid adding a second generic hit over an existing action.
123. **P3 · Add** — Give Slate, Nova, Solar, Tidal, Ember, Flux and Aurora tint previews one shared light swatch sound. Color changes do not need new movement sounds.
124. **P3 · Add** — Give a deliberately spun model a subtle release swish after a large drag. Automatic rotation, small finger corrections and idle portraits should stay silent.
125. **P3 · Keep** — Icons, frames, banners, pennants and insignia need one equip response, with no constant sound while displayed.
126. **P2 · Change** — If adding emote audio, keep it local and rate-limited. During play, trails and automated reactions must not obscure opponents or ring warnings.
127. **P3 · Add** — The Skybridge suit has its own preview, even though its road entry is a capsule. Give its reveal a brief cable tension and release distinct from the Lower City clasp.

## Ascent, gallery, store and rewards

128. **P1 · Change** — Equipping uses RingCollect plus AscentConfirm in the current success paths. Give the locker one signature clasp. Reserve RingCollect for match pickups.
129. **P2 · Change** — Separate browsing a gallery card from activating a command. A quiet card shuffle should play once on a settled change, never per drag frame.
130. **P2 · Add** — Mark the first and last valid carousel positions with a light stop only when the player pushes past the end.
131. **P2 · Add** — Distinguish previewing an item from making it active. Owned, equipped and locked states need different responses when tapped.
132. **P1 · Add** — For shard checkout use a light opening cue, a clear pending state and one final response after verification. Never trigger a purchase celebration for a retry or an interrupted checkout.
133. **P1 · Change** — Separate insufficient shards, unavailable offers and an already-owned item. Use a soft refusal followed by the appropriate on-screen explanation.
134. **P2 · Add** — When the Road crosses a chapter boundary, use a short ascending sound. Ordinary scrolling past locked milestones should stay quiet.
135. **P2 · Change** — Keep the daily reward distinct from an ordinary Road capsule. Avoid replaying the credit sound on reopening history or resuming an already credited reveal.
136. **P2 · Keep** — Preserve the existing swipe, lock, motor and split sequence. A rejected swipe must sound different from an accepted one even on small phone speakers.
137. **P2 · Check** — Compare Ion, Prism, Nova, Eclipse and Supernova at equal perceived level. Rarity should be identifiable by movement and texture even with reduced motion enabled.
138. **P2 · Change** — Keep the shard cascade grouped. When many shards arrive, reduce repeated confirms before reducing the final balance sound.
139. **P2 · Add** — A mastery unlock should identify its origin. Use an ignition accent for Ignition, a short orbit for Ringkeeper and a return sweep for Retriever.
140. **P3 · Add** — Give a completed bundle one closing seal after the last card. Do not play the full reveal for every icon, trail, emote and banner in the set.
141. **P2 · Keep** — The no-reward preview can demonstrate the opening sound but should omit the verified wallet-credit signal.
142. **P2 · Check** — Test the quietest capsule gestures without haptics. On devices without vibration, a weak swipe and a successful swipe should still be distinguishable.

## Where music helps

143. **P1 · Keep** — Keep combat free of background music by default. The first improvements belong to footsteps, traversal, possession and warnings.
144. **P2 · Keep** — Keep the restored four-second Dyson and Rift Rings previews. Use one cue for the whole matchup in either team size. Keep all four portraits from independently starting sounds.
145. **P2 · Change** — Give the menu loop a softer transition back from gameplay. Leave a short gap after the last victory accent so the first downbeat does not mask it.
146. **P3 · Check** — Try a quieter section of the existing menu track in the locker and ability descriptions. Keep the playhead moving between panels to avoid a restart on every Back press.
147. **P3 · Add** — For completing a chapter or a first mastery only, audition a short musical resolution. Route it through Music and keep the reward confirmation under Sound Effects.
148. **P3 · Keep** — Leave matchmaking free of a second looping track. Use one arrival signal that survives Music 0.
149. **P3 · Keep** — Avoid separate themes on the 20 Rift landings. A common opening cue plus positional ambience makes the objective easier to locate.
150. **P2 · Check** — In results, compare one brief team-colored win or loss phrase against the existing performance alone. If a phrase is added, never layer it over the victory accent or play it through Sound Effects.

## Mix and accessibility checks

151. **P1 · Check** — Turn Music to zero. Confirm that the start signal, directions, countdown and result remain intelligible. Any pitched cue that conveys mandatory information belongs with sound effects.
152. **P1 · Check** — Turn Sound Effects to zero. Check menu clicks, Ascent reveals, victory sounds, pooled debris, ability hit feedback and the Rift alarm. The menu soundtrack and both previews should still follow Music.
153. **P1 · Check** — At both sliders zero, retain the visible countdown, ownership, hazard and exit indicators. No action should depend on hearing a sound.
154. **P1 · Check** — On a mono phone speaker, test a last-second Rift spill during Jet, a Dyson interception near breaking glass and two winners at once. Prioritize the objective state, incoming damage and local input in that order.
155. **P2 · Check** — Use headphones to compare the nearest attacker, a teammate and a remote impact behind a roof. Avoid stereo-only distinctions for team identity.
156. **P2 · Check** — Repeat with low volume, reduced motion, screen flashes off and haptics unavailable. Check reconnect, rematch, backgrounding and scene unload for orphan loops.
157. **P2 · Check** — Measure the final mix on device before increasing any overall gains. Validate that a group of five fracture voices plus an ability hit does not clip or mask the warning.

## Coverage and limits

The two menu passes invoked Unity button events on **37 distinct active controls**. Other PlayMode scenarios used simulated touch, keyboard input, practice hosts and test doubles. An invoked event confirms the handler ran. It does not prove the touch target is unobstructed on every device.

| Area | Controls exercised in the two menu passes |
|---|---|
| Home and first match | Play, Options, Tutorial, Play Now, Back |
| Options and information | Damage Screen Shake, Screen Flashes, Edit Controls, Other Information, both Back buttons |
| Control layout | Move bar, Reset, Save, Cancel |
| Start and loadout | Server Selector, Abilities, both Back buttons, all ten cards listed in items 73–82 |
| Multiplayer | Dyson, Rift Rings, Practice, Back |
| Practice | Dyson, Rift Rings, Playground, Back |

A separate check of serialized Unity buttons found 39 components in [Menu](../Assets/Game/Scenes/Menu.unity) and four in [Game](../Assets/Game/Scenes/Game.unity). Those counts include old or hidden controls and exclude buttons generated at runtime. They cannot be used as a denominator for the two passes. The legacy Ability Information button and its Back control were unavailable during the sweep. Play Now was available on the second pass.

The same late-created button pattern appears in several paths that deserve explicit follow-up. These are code-review findings. The click counts above only cover measured controls.

| Action to check | What can go wrong | Expected result |
|---|---|---|
| Learn Dyson, Learn Rift, Continue and Exit Tutorial | The guide creates controls after the menu scan. | One click per choice, with a distinct lesson completion sound. |
| Menu Tour and Play Now | Both can forward the press to Play when opened from Home. | One response from either entry point. |
| Practice 1v1 and 2v2 | Both use the same runtime factory as Playground. | One launch response, followed by a single intro for the match. |
| Find 1v1 and Find 2v2 | The action can mean search or cancel depending on queue state. | Confirm the action the client accepted. |
| Host 1v1 and Host 2v2 | The visible control forwards to a hidden Host button. | Check for a forwarded click before adding one to the visible button. |
| Join with a room code | The visible control can forward to the scene's Join action. | One press acknowledgement and a separate response for a rejected code. |

Additional scenarios covered the tutorial, skin gallery, Ascent, reward swipes, a simulated purchase confirmation, mobile movement and aiming, combat, team previews, victory sequences and transit. I did not perform real purchases, restore or delete accounts, follow external links, queue against live players, or test every conditional dialog, device layout or cosmetic combination in combat. The logs recorded victory performances for all seven named fighters, including split-screen wins. The 22 preview checks were individual model checks. They do not establish that every skin sounds right in every action.

Unity reported intervals without an audio listener during test scene changes. Recheck the beginning and end of each transition on hardware before treating silence there as a missing asset. For listening tests, start with items 151–157.

### What changed in the client

- [SettingsMenu](../Assets/Game/Scripts/GameRegistry/SettingsMenu.cs) creates and saves the independent Sound Effects control. It defaults to 100% and restores the local level before the first scene loads. Both controls display their current percentages.
- [EZLayouts](../Assets/Game/Scripts/UI/EZKit/EZLayouts.cs) places Sound Effects above Music. [EZRestyle](../Assets/Game/Scripts/UI/EZKit/EZRestyle.cs) styles both tracks and handles.
- [EntropyMusic](../Assets/Game/Scripts/UI/EntropyMusic.cs) keeps the menu soundtrack and both match cues on Music. Other Unity audio sources follow Sound Effects, including menu clicks, spatial sounds, rewards and victory effects.
- [ColiseumPlayScenarios](../Assets/Game/Tests/Editor/ColiseumPlayScenarios.cs) and [ColiseumPlayModeTests](../Assets/Game/Tests/PlayMode/ColiseumPlayModeTests.cs) cover simulated touch, percentages, saved levels, music isolation and the preview audio path.

### Measured audio output

The isolated diagnostic played a low-level test tone through a standard Unity audio source with the soundtrack muted. The first cold meter read returned zero. After priming the listener buffer and repeating the test, the outputs were as follows.

| Setting | Peak amplitude | Relative to full |
|---|---:|---:|
| Effects 100% | 0.028283 | 100% |
| Effects 50% | 0.014141 | 50% |
| Effects 0% | 0 | Silent |
| Effects 0%, using the music bypass | 0.028283 | 100% |

This measures signal amplitude. A slider setting of 50% does not imply half the perceived loudness. The diagnostic source was removed after the check.

### Unity Test Runner results

Across 96 PlayMode executions, the latest results for 82 distinct checks were **75 passed, 5 failed and 2 skipped**. Repeated runs count once in that breakdown. Five checks used temporary instrumentation in isolated project copies.

The touch test and the four-case intro test passed. In each match, the menu track stopped, the correct cue advanced during the preview, the cue disappeared before play and menu audio resumed on return.

**Passed after a retry** — `DysonTeamPractice`, `PhysicalCapsulesFollowAllDeviceTrajectories`, `RideInnerLiftAndCrossToSouthCourt`, `RiftRingRound`, `SingularityBlocksLane`, `SphereExpressBoardsAndDisembarksAtBothStations`, `SunDuckerWinsInArena`, `SwordContestAndCrescent`, `VerifyAudioOutput`, `VoidRecoveryClimb`.

**Skipped** — `ParryBreaksStructuresRadially`, `ParryReflectsOrb`. Parry is retired in Coliseum.

**Five unresolved results**

- `TeamModeMenu`, `RandomSearchCpuFallback` and `RiftSearchCpuFallback` timed out waiting for a CPU notice. The [tests](../Assets/Game/Tests/Editor/StarMatchTests.cs) look for “Starting CPU” while the [current search screen](../Assets/Game/Scripts/GameRegistry/ColiseumMatchSearch.cs) displays “No server found · Unranked CPU practice”. The fallback transition remains unverified.
- `EverySpokeAtriumAndMonolithHasCameraClearance` reported an outer window blocked by Station hull Obsidian. Recheck listener and camera position at that location before tuning occlusion.
- `TimedRescuePods` measured 5.912 seconds remaining against 6.000 ± 0.065 seconds in the [respawn check](../Assets/Game/Tests/Editor/ColiseumRenderedPlaytest.cs). The full rescue sequence remains unverified.

These failures did not involve a volume or clip assertion. I left the underlying gameplay, queue and camera code unchanged.

<details>
<summary>All passing checks by name</summary>

- **Arena and traversal** — `BoardRideFullOrbitAndDisembark`, `ClimbRoofAndJumpOnMovingCoach`, `FourStationEntrances`, `RideInnerLiftAndCrossToSouthCourt`, `SphereExpressBoardsAndDisembarksAtBothStations`, `StationRampAndWallContacts`, `StationRoofJumps`, `UnderstructureRespawnsOnAReachableDeck`, `VoidRecoveryClimb`.
- **Audio and previews** — `AbilityAudioVoidAndMusic`, `DuelShowsEquippedFlairBeforePlay`, `IndependentAudioSliders`, `MatchIntroMusic`, `RubbleSoundsOnlyAtContact`, `SkinsButtonOpensAscentGalleryWithAudio`.
- **Combat and interaction** — `ColiseumEscapeWarning`, `ConfirmedDamageNumbers`, `EchoRecallAndTimeout`, `FallingGrappleKeepsConfirmedAnchor`, `GlassOrbitAndBeamCarving`, `GrappleReleaseModes`, `GravityWellBendsAnAirborneStarBall`, `GravityWellShredsExposedWallsButStopsAtCover`, `JetMovesFreeStarInsideExpandedColumn`, `KeyboardGrabsAndThrowsStarBall`, `RiftLandingsSurviveFlare`, `SingularityBlocksLane`, `SliceLaunchesRubbleAndCutsPanels`, `StarBowCatchDrawAndReturn`, `SwordContestAndCrescent`, `VoidCutsceneReturnsTheLocalCameraAfterSkipAndTimeout`.
- **Cosmetics and rewards** — `AllAscentCuesLoadAndPlayAtIndependentPitch`, `CardsMatchCatalogAndRoadShortcutFollowsOwnership`, `DailyCapsuleResumesOnceWithPracticeAndReadOnlyHistory`, `DailyRequiresServerOfferRefreshesOnRolloverAndAnimatesOneCredit`, `EarnedCapsulesRequireThreeToFiveGuidedSwipesAndAcknowledgeOnce`, `EmotesKnockoutAndTrailsAreVisualOnlyAndCleanUp`, `EquippedSkinColorsTheBlockArmsAndBow`, `GalleryCoversSkinsAndShardStockWithoutStandaloneCapsules`, `LockerSectionsAndGoalCapsule`, `MaxRoadClaimsOnlyChosenItemsAndResumesCapsule`, `OriginalSkinShardCheckoutRequiresConfirmationAndProtectsRoadSkins`, `PhysicalCapsulesFollowAllDeviceTrajectories`, `RoadReusesRowsAndSurvivesReopening`, `ShardWalletShowsEarningsChecksPriceAndSendsOnlyOneIntent`, `SummitUsesOneExistingDropAndReducedMotionKeepsTheSameReceipt`.
- **Matches and results** — `BurponautWinsInArena`, `DysonTeamPractice`, `FlipshredWinsInArena`, `MobileBrawlerRound`, `MobileZonerRound`, `RiftRingRound`, `RiftTeamPractice`, `SolmoltWinsInArena`, `StarBallRound`, `StripesWinsFromDyson`, `SunDuckerWinsInArena`, `TeamVictorySplitScreen`, `TurtleWinsInArena`.
- **Menu, tutorial and touch** — `FirstMenuTutorialWalksThroughLoadoutAndPractice`, `LoadoutAndLiveHud`, `MenuOpensWithoutLegacyFlash`, `PhoneTouchAndSafeAreas`, `PracticeMatchesMultiplayerButtons`, `QuickDysonLessonExplainsLockedAbilities`, `RiftLessonRestartsClockAfterEqualizer`, `StarTutorialCompletesAfterTwoDysonGoals`, `TouchFieldReactivations`, `TouchFiresBlasterOnRelease`, `TouchMovementAndJumps`.
- **Temporary diagnostics** — `CatalogAudio`, `MoreButtons`, `SweepMap`, `SweepMenu`, `VerifyAudioOutput`.

</details>

### Short manual check in Unity and on a phone

1. Launch Boot. In Options, turn Sound Effects to 0% and keep Music audible. Close and reopen Options, then restart the client. Check the saved value and verify silent menu clicks.
2. Start Dyson and Rift Rings in both 1v1 and 2v2. Check for one four-second cue alongside two or four portraits, then silence during play. Return to the menu and check the soundtrack resumes once.
3. Set Music to 0% and Sound Effects to 50%. Repeat both modes. Compare menu clicks, jumps, weapon hits, objective warnings and victory audio with the same events at 100%. Confirm the intros and menu music remain silent.
4. With both sliders at zero, check an Ascent reveal, a rematch and an app pause and resume. Restore the preferred levels. On two clients, mute effects on just one and check that the other still hears both players.

These are client-only changes. No Linux dedicated-server rebuild, container image, Edgegap application or version update, or Firebase deployment is required.
