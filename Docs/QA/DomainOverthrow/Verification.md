# Domain Overthrow verification

The [5 December mobile playtest and live-fix report](../MobileCombat/Playtest.md) contains the subsequent territory tuning, phone controls and new match results. The figures below describe the 4 December build.

**Gemini Gate 2 approved the local implementation on 4 December 2026.** Gate 1 returned `CONTINUE`. Gemini reviewed the test counts, gameplay evidence and screenshot descriptions and hashes. Its signed-out file upload control was disabled. The four original PNGs are linked below. Ranked persistence, authenticated online rematch, physical iPhone testing and native Linux server qualification remain open.

The concentric coliseum uses territorial control for its round result. Both fighters start at 50%. Each of the three pillars takes two uncontested seconds to capture and pays one percentage point per second. A resolved clash or reflection earns five points. A central black-hole knock-in following an attributable hostile displacement earns fifteen. Health depletion respawns the fighter. A threshold tie or overlapping domains at the threshold opens sudden death.

Both players always have Dash, Grapple and Slice. The three loadout slots offer 14 unique tacticals. White Dwarf Collapse occupies the existing Charge ID and appears once. The six appended IDs are Pulsar, Dark Matter, Lensing Dome, Magnetar, Horizon Line and Accretion Jet. The previous roster and saved loadouts remain available on legacy maps.

## Implementation files

Paths below are relative to the Unity project. The branch also contains pre-existing work on the city, transit and other systems.

| Area | Principal files |
| --- | --- |
| Registry, input and menu | `Assets/Game/Scripts/AbilitiesRegistry/AbilityId.cs`, `AbilityRegistry.cs`, `LoadoutManager.cs`, `ColiseumLoadoutMenu.cs`, `CosmicSigil.cs`, `PlayerAbilities.cs`, `PlayerAbilities.CityKit.cs`, `PlayerAbilities.ColiseumKit.cs`, `AbilityInformationUI.cs`, `AbilityCooldownButton.cs`, `DualChargeCooldownButton.cs` |
| Casts and presentation | `Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.CosmicFields.cs`, `PlayerAbilities.ColiseumShots.cs`, `Assets/Game/Scripts/Abilities/ColiseumCosmicAbility.cs`, `CosmicFieldVisual.cs`, `DashAbility.cs`, `GrappleAbility.cs`, `HollowAbility.cs`, `AttractThrow.cs`, `RepelThrow.cs`, `TeleportAbility.cs`, `BlackThrow.cs`, `BlackHoleKill.cs`, `ForceField.cs`, `NetworkProjectilePhysics.cs` |
| World and objectives | `Assets/Game/Scripts/Boundary/BoundaryMatchController.cs`, `BoundaryMatchController.Overthrow.cs`, `DomainOverthrowRules.cs`, `BoundaryPlayerState.cs`, `ColiseumResonancePillar.cs`, `CityFractureWorld.cs`, `ColiseumTowers.cs`, `ColiseumMap.cs`, `ColiseumHoverBus.cs`, `ColiseumGeometry.cs`, `CityCombatImpact.cs`, `Assets/Game/Resources/Boundary/ColiseumSurface.shader` |
| Movement, CPU and HUD | `Assets/Game/Scripts/Player/PlayerMovement.cs`, `PlayerMovementColiseum.cs`, `PlayerMovementTransit.cs`, `Assets/Game/Scripts/Boundary/BoundaryCpuController.cs`, `BoundaryCpuRules.cs`, `BoundaryHUD.cs`, `BoundaryHUD.Overthrow.cs`, `Assets/Game/Scripts/GameRegistry/GameManager.cs` |
| Integration and QA | `Assets/Game/Scenes/Game.unity` (cleared a dangling Canvas Animator controller reference), `Assets/Game/Scripts/Boundary/MetroLoopbackSmoke.cs`, `tools/test-metro-loopback.py`, `Assets/Game/Tests/PlayMode/ColiseumPlayModeTests.cs` and the editor fixtures `ColiseumPlayScenarios.cs`, `ColiseumCombatKitTests.cs`, `DomainOverthrowRuleTests.cs`, `ColiseumReferenceTests.cs`, `ColiseumOverthrowScenarios.cs`, `ColiseumInteractionScenarios.cs` and `CosmicCombatScenarios.cs` |

## Measured runs

Unity 6000.3.6f1. All player builds and Unity caches for these runs were generated in disposable copies outside the checkout. The XML files retain Unity's individual results, durations and test names. They omit diagnostic output, machine paths and environment properties.

| Check | Result |
| --- | --- |
| Full graphical PlayMode | 25 of 25 passed in 616.42 s, zero failed, skipped or inconclusive. This includes eight existing coliseum camera, collision, coach and traversal regressions. The defended duel in this run ended naturally after 81.56 s. Both sides captured territory, the CPU moved up to 99.46 m from its start, and its opponent placed 37 tactical fields. [Full results](playmode.xml) |
| Focused Unity EditMode | 184 passed, zero failed, skipped or inconclusive. Includes roster/IDs, input, abilities, fracture, projectile geometry, CPU routing, transit, capture and threshold math. The graphical rerun exercised the impact-rendering case skipped by Unity in headless mode. [Results](editmode.xml) |
| Serialized dependencies | Boot, Menu and Game, plus 28 referenced prefabs. Zero missing script components or dangling serialized references detected. The same scan passed with the legacy stadium define. [Legacy run](legacy-scene-references.xml) |
| Core, timers and touch | A modest enemy knockback increased the Dwarf’s siphon. The eight-second line expired first. The core, lens, unpaired pole, anchor and well expired at the end of their ten-second windows. The core applied one amplified supernova. Simultaneous Unity pointer events held Slice independently during a tactical anchor recall. A mismatched pointer could not trigger the slash. [Results](fuses-and-touch.xml) |
| Two autonomous fighters | One continuous 111.80-second round ended naturally. Both sides captured, the CPU moved up to 156.29 m from its starting point, and the opposing practice autopilot registered 49 cosmic field placements. The 105-second sample had all three pillars owned. [Results](autonomous-rounds.xml) |
| Boot through rematch | A separate ordinary CPU match ended naturally after 42.97 s. The player saw the result, returned to Menu and started a fresh 50/50 match. The test observed 90.10 s of autonomous gameplay across the two rounds. A separate two-brain run finished after 196.96 s, with both teams capturing, a maximum rival displacement of 109.23 m, and 83 observed field placements by the practice autopilot. [Round and rematch](autonomous-rounds.xml) · [Second duel](multitouch-and-duel.xml) |
| Lensing and kinetic snap | A launched White Dwarf and a launched debris shard crossed a real dome. Both turned. The core retained its original fuse and the shard retained its original lifetime. A Dark Matter snap also turned an enemy barrage shard 90°. Actual glass carving, orb parry and rendered mirage checks passed in the same run. [Results](projectile-redirection.xml) |
| Standalone development players | Two independent macOS processes joined the same local UDP game. Both received the same ownership and score, all eight field types, and four moving attachments after a fresh PurrNet observer snapshot. Both measured a maximum attachment error of 0.000 m against their own synchronized coach poses. The host received one win and the guest one loss. A second run disconnected and rejoined the guest during active fields. The epoch (304), the survivor’s side, pillar control and coach attachments survived the transport reconnection. A client-side loss declaration cannot terminate a territory match. At round end the guest disconnected again, the host removed the fighter, and both saw cleared fields. Server-injected influence pulses exercise replication. Separate PlayMode tests exercise the gameplay events that earn them. [Peer and build records](standalone-check.txt) |
| Released protocol comparison | Compiled stripped, non-city runtime assemblies. Compared generated RPC dispatch IDs and handler signatures for PlayerAbilities, BoundaryPlayerState, BoundaryMatchController and PlayerMovement against the v1.16 build 25 server assembly. All 56 existing entries matched, including on the final stripped compile (67 assemblies). |
| Builds | macOS Development player and Linux x86-64 Dedicated Server builds succeeded. The local Apple Silicon Docker VM aborted while initializing x86-64 Unity Mono before game code loaded. The same assertion occurred on a second attempt and is documented in the release runbook. Native Linux runtime qualification is outstanding. |

The full PlayMode log, graphical EditMode log and final focused reruns contained zero C# compiler errors, unhandled managed exception headers or Unity gameplay Debug.LogError entries. Unity licensing, device-discovery and existing asset warnings appear in the raw editor logs.

## Ability coverage

| Move | Exercised in Unity |
| --- | --- |
| Dash | Unslotted activation and displacement, burst still active at 0.25 s and ended after 0.6 s, owned-district recovery, and a dash intercepted by Tidal Drag. Transit regressions also drove the player through rails, pads and moving coaches. |
| Grapple | Server-validated wall contact, physical acceleration, one jump release and retained momentum. |
| Slice | Unslotted 10-damage melee, early-repeat rejection, two swords canceling, a scored follow-up and a held crescent dealing damage outside melee range. |
| Gravity Well | Tore authored atrium cells into orbit, counted live shields and launched the same shards. |
| Event Horizon Parry | Immediate invulnerability and expiry, Star Flare returning damage, a physical orb transferring allegiance and reversing direction, and a launched core changing attribution. |
| Star Flare | A 70 m trace turned through a dome. A real atrium cell lost collision after carving. |
| Singularity Orb | A throw consumed a charge, a parry changed its server caster, it consumed registered debris, prevented pad entry and reopened the pad on despawn. A networked attachment followed the moving orb and invalidated when the orb despawned. [Moving-object verification](moving-objects.xml) |
| Spatial Platform | Spent both charges, registered two active screens and removed them after expiry. EditMode also checked projectile interception geometry. |
| Wormhole Step | Placed an anchor, moved the fighter, recalled to the original location and cleared the mark. Another mark expired. The touch fixture recalled while a different finger held Slice. |
| Domain Expansion | Exercised charge rules, overlap, accelerated recovery and the transition from the shared threshold to sudden death. A confirmed follow-up chose the winner. The threshold integration fixture preloads both gauges to stage simultaneous domains. |
| White Dwarf Collapse | Attached to a moving coach, launched, was parried, bent through a lens, and gained siphon from a nearby knockback. Verified one amplified detonation and retained fuse after the bend. |
| Pulsar | Registered a coach-local anchor, swept through the opponent, and consumed the beacon at the starquake. |
| Dark Matter | Placed two wells, rejected a third, absorbed motion, snapped for increased damage, and redirected a physical orb and a debris shard. |
| Gravitational Lensing | Bent the beam by 90° within 5°, redirected a launched core and orbit shard, and produced the opposing fighter’s rendered mirage roughly 15 m from the real model. |
| Magnetar Flux | Both poles followed their moving support and a segmented lightning arc connected their endpoints. [Tether and Jet verification](beam-and-tether.xml) Reactivation consumed the paired tether. An unused pole expired. |
| Horizon Line | An enemy crossed while dashing. Its capsule stretched, its speed dropped, and its original capsule dimensions returned. |
| Accretion Jet | The targeting column had a looping positional hum and a descending spiral. The targeting interval preceded damage. A fighter behind a solid intervening floor took damage at the strike. |

The tests use real player prefabs and the server’s validated cast handlers. Fixture setup positions fighters and sets up repeatable intersections. The standalone check measures independent peers and reconnection. It checks replicated field data and outcomes. Pixel captures and pointer events come from graphical PlayMode.

## Reproduce in the Editor

1. Open the project with Unity 6000.3.6f1, load Boot, enter Play and select Play → Abilities. Check the permanent row, all 14 tacticals and selection of three or fewer. Start CPU Practice.
2. Dash with Q on land and in mid-air, grapple a surface or movable debris with F and release with jump. Tap the primary mouse button to slash, then hold and release for the crescent. Use E, R and C for the selected tacticals. On a landscape touchscreen use the corresponding HUD buttons while moving or aiming.
3. Capture an outer, bridge and inner pillar. Cross a claimed boundary while an ability is recharging. Exercise a sword clash, parry and attributable knock-in. Win on territory, read the result breakdown and select Play Again.
4. Open Window → General → Test Runner. Run the PlayMode fixture `ColiseumPlayModeTests`. For EditMode coverage use the fixtures listed in the archived XML, including BaseAbilityTests, RepelAbilityTests, HollowAbilityTests, VoidAbilityTests, ColiseumCpuRouteTests, ColiseumHoverBusTests, ColiseumDeviceTests, BoundaryMathTests and the eight combat and reference fixtures. With two matching macOS Development players, the reproducible peer check is `python3 tools/test-metro-loopback.py --overthrow --rejoin /path/to/Client.app`.

## Screens

[Loadout](01-cosmic-loadout.png) · [Desktop HUD](02-domain-hud.png) · [1792 × 828 landscape HUD](03-phone-landscape-hud.png) · [Round result](04-domain-result.png)

## Online release boundary

Live PurrNet opponents receive the authoritative result. Ranked statistics and the authenticated online rematch need a server-authenticated lobby result. The existing Firestore rules accept a losing client’s declaration, and the existing results function derives wins and losses from that field. The city client ignores the legacy loser declaration for live territorial matches. The dedicated server currently lacks a lobby-scoped result credential. An additive versioned backend contract requires owner approval. The ordinary CPU rematch is verified.

A release needs matching city-enabled clients, a Linux server rebuild, a new immutable image, separately qualified Edgegap routing and an approved Firebase change for ranked persistence. No production mutation was performed. Physical iPhone multitouch and native Linux hosting remain outside the measured evidence. The landscape capture is from the Editor. The late-observer test removed and re-added the guest as an observer of an active caster.
