# CPU practice implementation and testing

## Find Match in build 31

Public 1v1 can reserve a dedicated CPU if a compatible human has not joined after 90 seconds. The allocator draws one of 5,000 names and reads the player’s trophy count. Reaction time, predictive aim and engagement range scale with the square root of the fraction of 50,000 trophies earned. From 18,000 trophies, opponents favor ranged interrupts and pressure the Rift leader. Movement, damage, abilities and cooldowns use the normal rules. These hosted games can advance Trophy Road and Goals. Manual practice, 2v2 and the local two-minute fallback when no server can be reserved are unranked. The practice-only behavior below applies to local sessions.

## Requested behavior

Open Practice and select Dyson or Rift Rings. Practice starts with the highlighted
Multiplayer mode. Changing it here leaves the online selection alone.
In 1v1 you face one CPU. In 2v2
you and one CPU play Cyan against two Orange CPUs. Playground stays available
for local free play. Play Again retains the selected objective and team size.
Practice uses a local host and no online queue, Firebase allocation or wait.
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

The orbital and station express routes each run three coaches a third of a cycle apart.
All peers reconstruct them from the existing transit clock. Original coach attachment
IDs 1–3 still refer to the first two orbital coaches and the first express. The added
coaches use −2 through −4, leaving player, network object and fracture IDs intact.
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
