# Victory cinematics

Completed online matches use the winners' already-replicated equipped skins. In 2v2, the result notification identifies the winning side. Each client shows both winning players side by side, ordered by seat, with a Cyan or Orange divider. Each performance has its own camera and sound. Both start together, and the shorter performance holds its last pose until the shared fade. If one winner has already left, the remaining winner fills the screen. Each viewer retains their own win or loss. Duels and practice keep their single-winner presentation.

The victory overlay uses the same roster names, equipped banners and animated emotes as the match introduction. A solo winner's nameplate appears in the upper left. Two winners use the outer top corners in the same order as their cameras. A gold cup replaces a missing banner, and an empty emote slot takes no space. The nameplates stay inside the phone safe area and disappear with the shared fade. Online iOS matches leave space for the native Report button on the right.

| Registered skin | Asset used | Main cue | Results transition |
| --- | --- | --- | --- |
| Beard (`beard`) | Player prefab capsule and visor | Visor twinkle at 1.90 s | About 3 s |
| Sun Ducker (`sun_ducker`) | Game scene skin template and its runtime Firebrand Sword | Release at 0.63 s, blade impact at 2.63 s | About 4 s |
| Turtle (`turtle`) | Game scene skin template with its original material overrides | Launch at 0.67 s, landing at 2.07 s | About 3 s |
| Stripes (`stripes`) | Player prefab capsule and visor with the catalog's Stripes material | Ignition at 1.27 s, absorption at 5.56 s, eruption at 6.27 s | About 7.6 s |

The owner approved moving Beard's glint to the visor. The Firebrand Sword comes from the same visual builder as the equipped skin. Its original object starts attached and follows the flight arc with the same mesh and materials. The films are 1280×720 at 30 fps, with H.264 video and one stereo AAC track each. Sixteen ElevenLabs cues were mixed into the four tracks. Playback fits the entire authored frame inside the landscape viewport and holds the final fade while Menu loads. The audio tail can continue beneath the results fade.

## Re-rendering

Use Unity 6000.3.6f1 in an isolated copy of the project. The editor renderer opens `Game.unity` to copy its skin templates and closes it without saving. It loads the other meshes and materials straight from the player prefab and catalog. The editor shader builds the star, lensing and shockwave. Set `BOUNDARY_VICTORY_FRAMES` to an empty output directory and run Unity in batch mode with `-executeMethod VictoryCinematicRender.Render`. Set `BOUNDARY_VICTORY_SKIN` to a registered ID for one edit, or `BOUNDARY_VICTORY_FRAME_LIST` to a comma-separated list of zero-based frame numbers for shot review.

Run `tools/cinematics/finish_victory.py FRAMES STEMS Assets/Game/Resources/VictoryCinematics --previews PREVIEWS` with FFmpeg available. The cue filenames and mix timing are in the script. The project ships the mixed soundtrack inside each movie. Neither authoring keys nor raw ElevenLabs cues are client resources.

## Files

- `Assets/Game/Editor/VictoryCinematics/` stages the existing models and renders the four edits.
- `Assets/Game/Resources/VictoryCinematics/` contains the four imported movies with their mixed soundtracks.
- `Assets/Game/Scripts/GameRegistry/VictoryCinematic.cs` prepares the movie, covers the match HUD, handles decoder failure and fades into Menu.
- `Assets/Game/Scripts/GameRegistry/GameManager.cs` and `Assets/Game/Scripts/Boundary/BoundaryMatchController.Overthrow.cs` pass the confirmed winner into that presentation.
- `Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.cs`, `Assets/Game/Scripts/Player/PlayerInputReader.cs` and `Assets/Game/Scripts/UI/EntropyMusic.cs` supply the already-synced skin and gate local input and music during playback.
- `Assets/Game/Tests/Editor/VictoryCinematicTests.cs` checks the four bundled imports and fallback mapping. `tools/cinematics/finish_victory.py` reproduces the mix and export.

## Manual match check

In Unity, run the PlayMode test `TeamVictorySplitScreen` with the Game view visible. Check the solo dance and both sides of each split screen. Then play a 2v2 match on two teams with different banners and emotes. Compare the winning and losing clients. Each name and both equipped items should follow the same dancer, stay clear of the iPhone Report button, and disappear before the rematch.

1. Equip different skins on two clients and complete a normal online match. Check that both see the winner's edit once and that each lands on the correct result card. Repeat until each skin has won and both clients have won at least once.
2. Select **Play Again** on both sides. After the new round starts, check that gameplay input, music, camera and HUD are active. Finish the next round with a different winner and check that only the new edit plays.
3. On a landscape phone, check full-shot framing, sound at typical speaker volume, and the transition while a sound tail is still audible. To test fallback in a disposable copy, temporarily move one movie outside Resources and finish a match with that skin. Both clients should go to their normal results.

This feature uses existing result and equipped-skin data. A client build and validation are required. A Linux dedicated-server rebuild, container image, Edgegap update and Firebase deployment are unnecessary for this feature.

## Validation

- Unity 6000.3.6f1 Test Runner EditMode, filtered to `VictoryCinematicTests|MenuResultTests|StripesSkinTests`. All 26 tests passed.
- The macOS development build completed with the final tagged movies. It reported eight warnings from existing project and package assets.
- Two rendered macOS clients at 960×444 completed five Star Ball matches against one local dedicated server. Both saw each of the four winner edits once. The winning client alternated, and both reached the corresponding result cards. The clients reconnected after each server reset and checked for stale overlay, audio pause and input blocking. In the fifth match, a forced decoder failure on one peer still led to results on both peers.
- FFmpeg decoded all four shipped videos and audio tracks. The Beard glint's midrange peak aligned at 1.90 s. The Stripes mix retained silence between absorption and eruption, with a tail extending past the results fade. The four explicitly tagged Rec. 709 clips imported without video format warnings.
- The local test reconnected directly to the server after results. The live Firebase Play Again exchange and playback on the physical iPhone remain unverified.
