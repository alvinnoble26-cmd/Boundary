# CPU practice implementation and testing

## Find Match and practice

Find Match keeps one ticket while the player enters Practice, plays against a CPU or uses Playground. The top-left timer cancels the search while leaving practice running. Once the allocator commits a roster, the match takes priority. The client stops its local host, waits for network cleanup and enters the assigned mode and team size. Leaving practice without cancelling restores the same search.

Public 1v1 can reserve a dedicated CPU after 90 seconds. The allocator selects one of 5,000 display names and reads the player's trophy count. Find Match uses the opponent name throughout the duel. Manual Practice keeps its CPU labels. Hosted ranked duels can advance Trophy Road and Goals. Manual practice, 2v2 and the local two-minute fallback are unranked. Play Again after a fallback starts a fresh public search.

Public duel opponents start with a combat loadout. Skill rises from 0.62 to 1.0 with the square root of trophies divided by 50,000. Higher skill improves observed-motion prediction, engagement range, Rift leader pressure and shot timing. At 50,000 trophies the CPU makes decisions as often as every 60 ms, subject to the physics tick. Normal movement, damage, visibility checks, cooldowns and win conditions still apply.

The owner sends movement transitions sooner and uses a short transform buffer. Dash gives immediate local audiovisual feedback. The server starts the actual Dash from its own position, validates ownership, direction, equipment and cooldown, and replicates each accepted cast. The owner suppresses a duplicate preview. Focus loss releases held inputs. After a mobile resume, a connected online client returns to Menu if no fresh server traffic arrives within eight seconds.

The current team route keeps its request and response fields, seat format, RPCs and save data. Only the backend handles placement hints. Authenticated joins can put the request IP under `coliseumQueues/coliseum-teams-1/placement/{uid}`. Provisioning consumes these server-only hints and passes human addresses to Edgegap. With no usable address, placement falls back to Detroit. Hints expire after 150 seconds for public searches and 630 seconds for rooms. Cancellation, departure, account deletion and scheduled cleanup remove unused hints. Verify the trusted forwarding chain in staging before enabling this placement change.

Roll out the updated client with a matching Linux server build, immutable image and approved Edgegap version update. The Firebase changes affect `teamMatch`, `provisionTeamMatch`, `cleanupTeamMatches` and `deletePlayerAccount`. Roll out cleanup and consumption before collecting hints. No change is required to the legacy v21 or v22 routes.

### iPhone multiplayer follow-up, 31 December 2026

The symbolicated 1.17 (43) crash stopped in `BitPacker.ReadBits` while reading a compressed NetworkTransform rotation. An unaligned read could fetch eight bytes at the end of a short buffer. PurrNet now checks the packet slice and uses byte operations at its tail. Transform entries must consume the declared bit count before they can change the replication baseline.

Movement snapshots and ability confirmations share a reliable ordered channel. A lost packet can block both. LiteNetLib now retries the oldest missing packet once when the same acknowledgement bitmap confirms three later sequences. Repeated acknowledgements cannot schedule repeated early retries. The original timeout remains available. The wire format, RPCs, ownership, cooldowns and saved data are unchanged.

The joining player's camera predicts steering and grounded jump onset locally. It uses the current look direction, caps prediction at 140 ms and limits total movement and Dash lead to 2.6 world units with an obstruction check. A delayed or denied action can still cause a visible correction. The server alone decides body motion, collisions, damage and results. The client requests Dash before creating effects, preloads the sound and lights up touch sectors on contact.

Run `python3 tools/test-team-loopback.py /path/to/Boundary.app --response` with a Mac development build. Add `--humans 1` for the 50,000-trophy opponent. The default relay adds 60 ms each way, up to 12 ms jitter and 1% loss. The test checks local camera response before replicated movement, immediate turning, a kinematic client body, a shared round and one confirmed Dash across two attempts. Timing includes rendering and OS scheduling. Repeat on two phones over Wi-Fi and cellular, including a wall, a moving platform, jumping, a mid-cast interruption and a rematch.

The phone needs a new client build. Ship the shared packet fixes and server-side retry with a new Linux dedicated-server build, immutable image and approved Edgegap version update. This follow-up has no Firebase changes. The placement rollout above is separate.

#### Local validation

Unity 6000.3.6f1 ran 38 EditMode checks across `ColiseumDeviceTests`, `BoundaryPlayerStateTests`, `ColiseumCombatKitTests` and the Black Hole gravity policy, including 520 packet width and alignment combinations. All passed. An additional transport check passed across 16 ordered and unordered channels, including repeated acknowledgements and sequence wraparound.

The initial PlayMode run exposed a stale isolated joystick callback when a touchscreen disappeared. The stick now uses the scene's EventSystem. All 13 tests passed on the rerun with zero logged errors, exceptions or assertions. The run included the four search and resume scenarios below, `ResultRequeuesOnceWithModeSizeAndFreshAttempt`, `LoadingAndMotionWhilePaused`, `PhoneTouchAndSafeAreas`, `CustomJoystickSlide`, `TouchMovementAndJumps`, `ArenaDashSpeedAndDurations`, `PermanentActionsAndIntercept`, `TouchFiresBlasterOnRelease` and `TouchGravityWellRelease`. The gameplay checks used an isolated project with editor Firebase initialization bypassed and local test seats.

Final rendered Mac development runs used a separate headless server. Times are individual samples in milliseconds, rounded to the nearest millisecond.

| Opponent and simulated network | First local movement | Replicated body movement | Confirmed Dash |
| --- | ---: | ---: | ---: |
| Second client, 60 ms each way, ±12 ms jitter, 1% loss | 16 | 214 | 181 |
| 50k opponent, 45 ms each way, ±5 ms jitter, 0.3% loss | 15 | 176 | 127 |
| 50k opponent, 75 ms each way, three forced ordered packet drops | 15 | 227 | 176 |

Each run turned the view 19.2° in the input frame, moved it on the first frame after stick input and recorded one accepted Dash. In the forced-loss test an initial retry took 526 ms before the transport change. Final retries took 200–226 ms. Earlier development runs saw Dash confirmation take up to 732 ms. These results do not establish a latency ceiling or measure physical iPhone rendering.

Dedicated loopback matches finished with the same score on server and clients for Dyson 1v1, a four-client departure and rejoin, mixed 2v2 and Rift Rings through a 10–10 tie to 11–10. The physical device, a live allocation running this patch, mixed release builds and backgrounding across a real network change still need release testing.

The Mac development player built successfully. Unity compiled 67 iOS player assemblies with the release feature define. This did not create a signed iPhone app. The isolated Linux x86-64 dedicated-server build succeeded with 31 warnings. Build logs include deprecated APIs and shader warnings. The running loopback servers used the Mac player in headless mode. Edgegap's API returned 200 for the enabled v23 version using `teams-v23-1.17-b42-4f4bd6d9`. No image or service was updated.

#### Files changed in this follow-up

* Packet handling changed in `ReliableChannel.cs`, `BitPacker.cs`, `PackByteData.cs`, `NetworkTransform.cs` and `NetworkTransformModule.cs`.
* Movement and touch handling changed in `Cam.cs`, `PlayerInputReader.cs`, `PlayerMovement.cs`, `PlayerMovementCityInput.cs`, `ControlLayoutSettings.cs` and `FixedJoystickLayout.cs`.
* Ability feedback and projectile setup changed in `PlayerAbilities.cs`, `PlayerAbilities.ColiseumKit.cs`, `SfxManager.cs` and `NetworkProjectilePhysics.cs`.
* Validation changed in `MetroLoopbackSmoke.cs`, `ColiseumDeviceTests.cs`, `ColiseumRenderedPlaytest.cs`, `test-team-loopback.py` and this document.

### Find Match checks

1. Open Boot, choose Rift Rings 1v1, then enter Dyson Practice while searching. Confirm the top-left timer continues. Tap it twice. Practice must continue, with one cancellation and no later transfer.
2. Search again and enter Playground. Queue a second client in the original mode. Confirm that both join one Rift match, with two seats, one camera per client and no leftover practice host or timer. Repeat with a server-filled duel and with the unranked timeout. Check the opening, scores, result and Play Again.
3. On an iPhone, hold a movement or ability control while switching away. Return during startup and during play. Confirm no stuck input. Try a moving Dash twice and verify that the other device sees one burst. Interrupt the connection, resume, and start another match from Menu.
4. Run the Unity Test Runner cases `PracticeDuringSearchCancels`, `PlaygroundHandsOffToDuel`, `PlaygroundHandsOffToServer` and `ResumeAfterTransportLoss`. The server transfer test defaults to interrupting a loopback connection. To exercise the full transfer, set `BOUNDARY_TEST_DUEL_PORT` to a disposable local Rift server with test seat 1 (48 lowercase a characters), a CPU in seat 2 and name index 17. Use no settlement credentials.

### Find Match implementation and validation, 30 December 2026

| Area | Files changed |
| --- | --- |
| Queue, handoff, recovery and labels | `ColiseumMatchSearch.cs`, `PracticeModePanel.cs`, `GameManager.cs`, `FirebaseManager.cs`, `AscentClient.cs`, `AscentPanel.cs` |
| Owner feedback and input | `PlayerAbilities.cs`, `PlayerAbilities.ColiseumKit.cs`, `Cam.cs`, `TouchLookHandler.cs`, `PlayerInputReader.cs`, `PlayerMovementCityInput.cs`, `PlayerMovementColiseum.cs`, `BoundaryHUD.Overthrow.cs`, PurrNet's `NetworkTransform.cs` |
| Opponents and results | `BoundaryCpuController.cs`, `BoundaryCpuRules.cs`, `BoundaryPlayerState.cs` |
| Server placement | `functions/index.js`, `team-match.js`, `coliseum-routing.js`, `player-accounts.js` |
| Validation | `BoundaryCpuTests.cs`, `ColiseumPlayScenarios.cs`, `StarMatchTests.cs`, `ColiseumPlayModeTests.cs`, `MetroLoopbackSmoke.cs`, `team-match.test.cjs`, this document |

Unity 6000.3.6f1 ran in a separate copy with Editor Firebase startup bypassed. All 102 EditMode tests in BoundaryCpuTests, BoundaryPlayerStateTests, ColiseumCombatKitTests, ColiseumDeviceTests, MenuResultTests and StarMatchTests passed. All 19 selected ColiseumPlayModeTests passed with zero console errors, exceptions or assertions. These included both objectives, queue cancellation and transfer, replay, touch input, ability use and interrupted startup. An additional run transferred Playground into a real local dedicated Rift match at 50,000 trophies. Resuming with a live server preserved the session. Suspending the server process during a second resume returned the client to Menu.

The Mac development build passed `tools/test-team-loopback.py` with `--size 2`, `--humans 2`, `--rejoin-only` and `--rift --size 2`. The two-client hosted Dash check with 90 ms of added delay per direction observed one confirmed cast in 214 ms. One temporary `entropy` v23 deployment of `teams-v23-1.17-b42-4f4bd6d9` reached ready in about eight seconds. Two rendered clients agreed on the round and movement. A moving Dash followed by a cooldown attempt produced one confirmation in 53.6 ms. Shutdown was verified. These are single samples using clients on one Mac. The live test used the existing server image and Detroit placement.

The Auth and Firestore emulators passed all 21 team-match tests and six focused Ascent tests covering private and public scoring, retries, invalid authority, ranked fill and v23 provisioning. Anonymous and authenticated client reads and writes to placement records all returned HTTP 403. Live IP placement, physical iPhone suspend and resume, and win rates against experienced players still need device or staging validation.

The Mac development build succeeded with 23 warnings and the Linux dedicated-server build succeeded with 18 warnings. Unity compiled 67 iOS player assemblies with the release gameplay define. This check did not build, sign or install an iPhone app. No container, Edgegap version, Firebase function or client release was published.

## Requested behavior

Open Practice and select Dyson or Rift Rings. Practice starts with the highlighted
Multiplayer mode. Changing it here leaves the online selection alone.
In 1v1 you face one CPU. In 2v2
you and one CPU play Cyan against two Orange CPUs. Playground stays available
for local free play. Play Again retains the selected objective and team size.
Practice uses a local host and starts immediately. It creates no new online search.
The local host assigns all four seats before the first team round starts.
The normal team objective, damage protection and opponent highlights apply.

The shared city kit uses a 28.35-unit moving dash and an 8.1-unit stationary dash
at 54 units per second before collisions or carried momentum. Dash has a 3.90625-second base cooldown. Grapple reaches
63.75 units with a 4.6875-second base cooldown. Solid surfaces inside the arena
include the recovery towers and platforms below the void rim. A hook that catches
inside the normal release distance gives one shorter pull scaled to the gap.
The server still checks the actual ray hit, facing, range and cooldown. The first release
deploys Gravity Well and starts a ten-second charge. Hold again and drag to aim, then
release to fire at the crosshair. At ten seconds the server fires automatically along
the original aim. Damage builds from 18 to 54 over this window. These rules require matching
client and server builds. The RPC signatures and replicated fields are unchanged.

Three orbital coaches run a third of a lap apart. Five outer express coaches run a fifth of a cycle apart.
All peers reconstruct them from the existing transit clock. Original coach attachment
IDs 1–3 still refer to the first two orbital coaches and the first express. The added
coaches use −2 through −6, leaving player, network object and fracture IDs intact.
The new recovery structures are appended after existing city infill. Keep this
simulation isolated from older clients and servers because they lack these surfaces
and extra coaches. No changes to the released queue, saves or Firebase are required.

Inside the central void, each of the four jump pads has three new building roofs
and four standalone platforms. The lowest landing is at radius 14 and height −19.
The routes climb in steps of at most 2.5 units toward the pad ring, leaving the
center open and the existing pad flight paths above the new roofs.

Spawn and respawn clear the previous wall lean. Respawn models and victory
poses omit the root lean and temporary hit reaction from the copied meshes.
Wall running and authored victory animations still use their own rotations.

The CPU receives three distinct random enabled abilities on every new round; disabled Slide is excluded without changing its serialized ID. It uses the additive Base ability as a recovery tool when airborne, outside safety, or approaching missing floor, and consumes either independently cooling charge through the same server handler as a human player. Winning or losing shows the existing result screen. Play Again immediately starts another CPU round with a fresh loadout, without lobby/rematch negotiation. Back reopens the practice chooser. CPU matches do not write wins, losses, purchases, or lobby records.

Base's standable platform and matching visual now use an 8.25-unit radius (1.5 times the former 5.5 units), giving players a larger landing area for its one-second lifetime.

The opponent uses normal player health, damage, movement speed, jumping, wall jumping, environmental forces, cooldowns, immunity and throwing ammunition. It uses utility scores, predictive aiming, moving-threat avoidance, short- and long-range floor checks, wall escape steering, and inward retreat before and during ring collapses. It treats a missing landing surface or a position below the current arena tier as an emergency and favors inward traversal abilities. Decisions run at 10 Hz with reused physics buffers. A new round rerolls three abilities and rejects the immediately previous three-ability set. No external AI service, model download, new package, or dedicated CPU server is used.

The 2026-09-19 playtest follow-up also increases every player root and skin to 1.3×, scales camera/ground/wall/ability geometry with it, uses continuous collision detection for simulated players, darkens arena floors and walls, and adds a red depth-tested outline to each player. Void temporarily makes the opponent outline stronger and visible through walls. Ability audio now uses finite-distance 3D emitters; jump audio is quieter and local-owner-only. Charge projectile speed is 54 (1.5×), BlackThrow horizontal force is 1.5× its configured value, and both Bullseye target circles are 1.3×. Teleport rechecks a world-scaled capsule after its wind-up. Overlapping Void presentations share the original render-state snapshot so the final cleanup cannot leave the arena dark.

Design references: [Game AI Pro: utility decisions](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter10_Building_Utility_Decisions_into_Your_Existing_Behavior_Tree.pdf) and [Craig Reynolds: steering, pursuit and evasion](https://www.red3d.com/cwr/steer/gdc99/).

## Runtime and compatibility

- Boot → Menu → Game remains the scene flow. Practice starts the existing loopback PurrNet host.
- Local CPU practice waits for one connection and two player objects. Public 2v2 uses the same CPU controller on the dedicated server for seats reserved after 90 seconds in separate Dyson and Rift Rings queues. The server waits for every allocated human and four spawned fighters. In Dyson, CPUs prioritize the enemy star carrier. In Rift Rings, they navigate to the preview or a nearer dropped ring and collect on contact. Private rooms stay human-only, and a mid-match departure keeps its original seat available for reconnect.
- The CPU is instantiated from the human player's registered prefab, preserving its network identity layout, serialized ability assets, colliders and skin geometry. It uses the Game scene's dedicated `CPU Spawn Point` (`CpuSpawnPoint` tag), separate from the two player spawn points assigned to PurrNet's `PlayerSpawner`.
- The project uses PurrNet's Unsafe spawn rules, which briefly assign local ownership to host-created objects. The CPU marker is set before spawning; camera, input and loadout setup ignore that marker during ownership callbacks. Ownership is then removed with propagation. The local server simulates the CPU's existing PlayerMovement and BoundaryPlayerState.
- Human RPCs delegate to the same validated handlers the CPU calls locally. Existing released RPC attributes, payload signatures and declaration order are retained, and Base RPCs are appended after them. Existing ability numeric values remain unchanged, but Base adds numeric ID `12`; no prefab registrations, Firebase contracts or production configuration change.
- Force-field pushes use `ApplyForceFieldImpulse` for directly simulated CPU/listen-host players and retain the existing `TargetRpc` path for owned clients. CPU elimination produces a local win; human elimination produces a local loss. The existing result latch accepts only the first result.
- Attract/Repel keep their existing 220-unit radius and mass-scaled force values for arena masses and physics props. Their player-only multiplier is 12×, with a 1000-unit player impulse ceiling; even smaller impulses receive the existing 0.45-second momentum carry so grounded stopping does not erase them immediately.
- Void uses the competitive health-advantage rule in CPU mode. Only Playground keeps the free-play exemption. Void speed effects apply to both locally simulated fighters and are removed on cleanup.
- The public client is owner-reported as version 1.12 build 20. The existing impulse RPC payload remains compatible, but that client's local impulse cap prevents it from showing the new fourfold Attract/Repel strength; the updated client is required for that behavior. Compatibility has not been exercised with two physical clients in this implementation session. Do not point production matchmaking at this server until a 1.12 build 20 client has completed a full match against it, including a match where the new peer equips Base; an old client must not receive an unsupported Base presentation if that test fails.

## Changed files

New files (with new `.meta` GUIDs):

- `Assets/Game/Scripts/Boundary/BoundaryCpuController.cs`: spawn lifecycle, bounded sensing, navigation and ability decisions.
- `Assets/Game/Scripts/Boundary/BoundaryCpuRules.cs`: deterministic loadout, interception and threat/retreat math.
- `Assets/Game/Scripts/GameRegistry/PracticeModePanel.cs`: runtime practice chooser.
- `Assets/Game/Scripts/Player/PlayerOutlinePresentation.cs`: persistent and Void-strength red outlines.
- `Assets/Game/Tests/Editor/BoundaryCpuTests.cs`: ten focused EditMode tests.
- `Assets/Game/Tests/Editor/PlayerPresentationBalanceTests.cs`: scale, force, target and audio balance checks.

Existing integration files:

- `GameManager.cs`, `MenuUIController.cs`, `MainMenu.cs`, `MenuButton.cs`: practice routing, round gate and result/rematch flow.
- `PlayerMovement.cs`, `PlayerInputReader.cs`, `Cam.cs`: CPU simulation and human-only controls/camera setup.
- `PlayerAbilities.cs`: shared validated handlers and active-attack sensing.
- `BoundaryPlayerState.cs`, `BoundaryHazard.cs`, `BoundaryMatchController.cs`: CPU damage, elimination, forces and phase/terrain information.
- `GrappleAbility.cs`, `TeleportAbility.cs`, `VoidAbility.cs`: traversal and effect parity.
- `DEPLOYMENT.md`: owner release instructions and feature release impact.

No existing scene, prefab or asset sidecar was edited. The pre-existing change to `tools/update-edgegap-image.mjs` was preserved and is outside this feature.

## Validation performed — 2026-09-19

1. **C# compilation passed** using the compiler bundled with Unity 6000.3.6f1 and the current editor/iOS `Assembly-CSharp.rsp`. New sources were appended and outputs redirected to `/tmp`. It completed with exit 0 and 11 existing obsolete-API warnings; no warning originated in the new feature code. The initial CPU baseline was also compiled previously with the then-available Linux dedicated-server response file, but the playtest follow-up has not received a current Linux build. These are compiler checks, **not** full Unity/IL2CPP builds or PurrNet postprocessing tests.
2. **All EditMode test sources compiled** against the newly compiled game assembly using existing Unity/NUnit references. The stale missing WebGL editor-module reference was omitted. Exit 0, no compiler output.
3. **Static network contract review passed** for the current candidate: existing RPC signatures/attributes remain in their prior order and the new Base RPCs are appended. Base adds ability ID `12`, so mixed-version runtime validation is still mandatory.
4. **Serialized reference checks passed**: Game's spawner resolves the existing Player prefab GUID and its movement, abilities, state, input and camera scripts. Four tagged authored spawn points exist. Existing scene/prefab/asset/GUID files are unchanged.
5. **`git diff --check` passed.**
6. Rosetta 2 was installed successfully with Apple's `softwareupdate` after owner approval. A focused batch Test Runner invocation then exited with code 1 before running tests because another Unity instance already had this project open: “Multiple Unity instances cannot open the same project.” It produced no test report. The open editor log showed no C# errors from these changes. Existing unrelated imported Piloto HDRP shaders still report missing HDRP include errors in this URP project.

   ```sh
   /Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity \
     -batchmode -nographics -projectPath /Users/alvinthomasnoble/Boundary \
     -runTests -testPlatform EditMode \
     -testFilter 'BoundaryCpuTests|BoundaryMathTests|VoidAbilityTests|HollowAbilityTests|BullseyeAbilityTests|ChargeAbilityTests|SliceAbilityTests' \
     -testResults /tmp/boundary-cpu-editmode.xml \
     -logFile /tmp/boundary-cpu-editmode.log
   ```

Not run: PlayMode, actual CPU matches, mobile performance, iOS export/IL2CPP, Xcode archive, Linux executable build, PurrNet postprocessing/runtime, two-client multiplayer, disconnect/reconnect/late join and scene-transition soak tests. CPU difficulty and navigation quality need actual playtesting; compilation does not establish how hard the opponent is to beat.

**2026-09-20 follow-up:** the complete runtime assembly and Editor test assembly compiled with Unity 6000.3.6f1's Roslyn compiler (exit 0). Runtime compilation reported 12 existing obsolete-API warnings and no errors; Editor test compilation produced no output. A new focused Test Runner attempt was again blocked by the Unity process holding `Temp/UnityLockfile`, so no new tests were executed. Static review found and fixed Base receiving zero CPU utility, plus Bullseye's rendered target being scaled twice under the 1.3× player root while authoritative scoring used a different center/radius. Focused regression tests were added for both fixes.

## Owner testing checklist

1. Open this project in Unity **6000.3.6f1** after resolving Rosetta. Let scripts import. Run `BoundaryCpuTests` and the existing Boundary/ability EditMode tests using Window → General → Test Runner. Confirm no new Console errors.
2. Start from **Boot**, open Practice. Confirm Playground / CPU / Back appear and the background menu cannot receive taps. Test mouse and device touch.
3. Choose Playground. Confirm one player, unchanged free play, the selected human skin/loadout, and no CPU.
4. Return to Menu, choose CPU. Confirm exactly two player objects, one owned by the local human and one unowned Beard CPU. Only your camera, AudioListener, controls and HUD should activate. Inspect the `[CPU]` log for three distinct enabled abilities.
5. Let the CPU approach and fight. Check dodging, grounded jumps, wall jumps, wall/ledge escape, ranged prediction, and retreat from hazards and narrowing rings. Continue through Outer, Middle and Inner phases and remain near it while each platform band falls.
6. Test each human ability against the CPU. BlackThrow and arena black holes must drain health; Hollow/Bullseye/Charge/Slice must damage it; Attract/Repel and Void must move it. Charge must retain caster self-damage. Void must be unavailable at equal/lower caster health and must apply its speed/immunity rules to the correct fighter. Teleport/Grapple/Dash must preserve normal traversal and cooldown behavior for either fighter. Repeat rounds until all CPU ability types are observed.
7. Win, press Play Again, then lose and press Play Again. Each should create exactly one fresh CPU match without a lobby code, waiting-for-other-player message or stale cooldowns/effects. Repeat several times. Back should reopen the practice chooser. The in-game exit button should still return to the normal play panel.
8. Verify practice does not change online wins/losses. Exit during a cast and during startup; confirm local host cleanup and working controls on re-entry.
9. Regression-test online play with two clients: one spawn per client, only local camera/input, all equipped effects once, one result, disconnect and rematch. Exercise a 1.12 build 20 client with the release candidate/current server before any production server replacement.

## Deployment impact

The CPU opponent itself remains local-client-only, but the playtest follow-up changes shared player scale/collision, Teleport validation, Charge speed, BlackThrow force, and Attract/Repel player impulses. Releasing this complete candidate therefore requires both the updated client and a matching Linux dedicated-server rebuild, immutable container image, and Edgegap application-version image update. Human multiplayer RPC payloads and replicated fields remain unchanged. No Firebase deployment is required by these changes.

**2026-10-20 Attract/Repel playtest:** Unity Play Mode CPU Practice tests started targets at zero velocity and measured four successful cases: CPU Repel → human 952.8 units/s, CPU Attract → human 910.7, human Repel → CPU 952.9, and human Attract → CPU 890.6. The 4× Repel impulse can eject a nearby target from the arena. A second online client and physical device were not tested.

Client-only automated compilation is not sufficient validation: local host gameplay and normal two-client regression testing remain necessary because shared player scripts changed. At release preparation, compare the entire candidate against the actually deployed client/server/backend revisions. Other unreleased changes may still require a Linux rebuild and new immutable image. No commits, pushes, image builds/pushes, Firebase deployments or Edgegap updates were performed for this feature.

### Isolated online responsiveness test

Existing clients keep their seat credentials, movement RPCs, replicated transforms,
ability IDs and result format. Additional PurrNet messages are optional and use
separate type IDs. A client opts in with a session pulse. Only an authenticated
seat can renew its own presence or leave. The server owns collisions, cooldowns,
hits and results. The client predicts presentation only. New servers retain the
fighter for ten seconds without pausing the match. A missing iOS termination
callback is treated as a lost connection. The optional signed result field
`forfeit` is the losing side, or zero for a normal result. Older servers omit it.
Keep the existing participation, pairing and daily reward limits. No client result
or app restart can restore an expired seat.

The server derives the seat from PurrNet authentication. Active clients renew it
twice a second. Background and Leave messages go over the reliable channel.
A new connection reclaims the retained network object, including cooldowns and
loadout. A fresh server receipt is required after resume. The match continues
with the unattended fighter vulnerable. A forfeit awards no progression to the
leaver. Winners still need normal duel participation and pair eligibility.

The local first-person camera predicts stick input and reconciles up to 16
recent samples against owner-only server motion at up to 20 Hz while active.
The original transforms still drive all gameplay queries. Dash starts local
camera and sound feedback immediately. Observers still see the full trail.
The mobile renderer can temporarily lower 3D resolution after two seconds
below 48 FPS and recovers gradually with sustained headroom. The HUD stays
at native resolution. Camera teardown restores the prior setting.

For a macOS development build, run `tools/test-team-loopback.py` with the app
path, `--response`, and each of `--recovery resume`, `--recovery reconnect`,
`--recovery timeout`, and `--recovery exit`. The first and third tests suspend
the client process itself. Also run `--response --humans 1` and
`--response --delay-ms 85 --jitter-ms 20 --loss .03`. Use a coordinated client
and server for these checks. Do not route these tests to the ranked allocator.

In Rift Rings the server retains inventory on the original fighter during the
grace period. A knockout can still spill or transfer those rings. Reclaiming the
fighter never creates an extra copy. Run the four-client `--rift --rejoin-only`
scenario to check the same seat, seven retained rings, a subsequent void transfer,
the tie and the final score. Use `--rejoin-only` for the Dyson score handoff.
