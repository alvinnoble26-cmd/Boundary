# Concentric city implementation and verification

The new arena loads through the normal Boot → Menu → Game path in Unity Editor and development builds. Choose CPU Practice to spawn on the orange span facing the other fighter. The skyline frames the fight with a cyan aperture on the left and the spherical magenta terminus on the right. Below the span, the orbital route and the inclined station express can be used independently.

## Playable changes

The city has a 432-unit-diameter outer promenade, three descending walkable rings, eight radial crossings and a separate 181-unit orange skybridge. Six switchback flights reach its inner end and three reach the outer end. Four glass atriums provide pass-through routes. Cyan jambs at eye height and violet spill on the floor identify their usable openings. The inner slabs are staggered so a player can jump outward after dropping below the terraces. Between the eight junctions, the 24 intermediate slabs have four types of broken floor. Their solid wings add 12.37–17.41 square units per slab. A 1,001-sample sweep on each of the 32 centerlines measured a maximum unsupported interval of 1.984 units. The route’s original landing positions are supported as well. Below them, the fractured silhouettes range from thin floor plates to tilted, severed building sections. The widest calculated uncovered gap on the inward routes is 3.34 units. Central falls cross the existing city kill plane at Y −64. The visible black hole is lower at Y −93. Three large torn building sections flank the vortex below the kill plane. They frame the core without presenting a false landing.

Two open-sided coaches serve eight orbital berths. A third coach links the outer promenade to the sphere. The coaches have a cabin deck, a walkable roof and a nose ramp. On a lower terrace, a player can board the orbit to chase an opponent clockwise. A runner can instead cut across a radial bridge and arrive ahead. Eight temporary rails, eight calibrated pads, four corkscrew updrafts and four drift lanes give both players predictable transfer points. A drift landing feeds a pad, the pad lands on a rail, and the rail carries the player along the upper middle tier.

## Bugs exercised in the editor

- The old spawn offset left a fighter airborne above the duel. The new case checks a supported spawn on the high span, accounting for the scaled player capsule. The eighth capture shows what the Practice owner actually sees.
- A rise on a switchback triggered the controller's downward slope force. The coliseum controller now preserves uphill traction. A tower and the eastern glass wall of the south atrium also occupied the first outer flight. Moving the tower and opening the entire atrium flank created a usable concourse along the stairs.
- The nose steps on a transit car caught the moving capsule. A continuous ramp replaced the steps. The moving support now settles a neutral rider 5 mm above the actual surface. This fixes an intermittent landing that held the feet above the real grounding probe.
- The station express originally intersected the orange span and dropped neutral riders on descent. Its grade now dips under the span. A later downhill retest isolated a one-tick ordering error. PurrNet fighters ran at execution priority −1000, before the coach at −200. The coach now prepares its fixed-step pose at −1200. The passenger also requests that same pose before applying transport, once per physics tick. Native Rigidbody coordinates are used for server-side footing.
- An owner snapshot during network initialization could replace the server's fighter pose. The existing PurrNet transform now retains that authoritative pose for server-simulated fighters in city builds. The regression case covers the guarded initialization method. No new RPC or change to its payload was introduced here.
- From the outer walk at the 45° approach, overlapping opaque terrace edges hid the passing coach roof. The outer walkway and middle fascia now use framed, load-bearing glass at those side sightlines. The server keeps the original collision triangles. The native test stands at radius 190, waits for a real car at 55°, pauses the same frame and compares a small roof sample with and without that car’s meshes. It requires at least twelve changed pixels. It restores the car’s renderers before the review captures.
- The original review camera used a different highlight path from the player. The capture fixture now loads real Practice and uses the owner's URP camera settings, an HDR render target, and a single output conversion. The capture and timing probe submit a full URP camera request to refresh the active volume stack for each viewpoint. The separate spawn capture includes the live HUD.

## Files and assets

Paths below are relative to the repository. New Unity assets have matching .meta files.

| Area | Files |
| --- | --- |
| Map selection, spawn, CPU recovery and legacy integration | `Assets/Game/Scripts/Boundary/BoundarySkyline.cs`, `BoundaryCpuController.cs`, `BoundaryPracticeDummy.cs`, `MetroLoopbackSmoke.cs`, `Assets/Editor/ColiseumPracticePreview.cs` |
| Generation and geometry in Assets/Game/Scripts/Boundary | `ColiseumMap.cs`, `ColiseumGeometry.cs`, `ColiseumAtmosphere.cs`, `ColiseumTerraces.cs`, `ColiseumSkybridge.cs`, `ColiseumVortex.cs`, `ColiseumTowers.cs`, `ColiseumUndercity.cs`, `ColiseumLandmarks.cs`, `ColiseumAtriumLighting.cs` |
| Transit, traversal and CPU routing in the same directory | `ColiseumHoverBus.cs`, `ColiseumMobility.cs`, `ColiseumCpuRoute.cs` |
| Movement and network integration | `Assets/Game/Scripts/Player/PlayerMovement.cs`, `PlayerMovementTransit.cs`, `PlayerMovementColiseum.cs`, `Assets/Game/Backend/PurrNet/Runtime/Components/NetworkBehaviour/NetworkTransform.cs` |
| URP resources in Assets/Game/Resources/Boundary | `ColiseumSurface.shader`, `ColiseumAccretion.shader`, `ColiseumFlux.shader`, `ColiseumLandmarkGlow.shader`, `ColiseumSky.shader`, `ColiseumStardust.png` |
| Editor runner and fixtures | `Assets/Editor/CityPlaytestRunner.cs`, and in `Assets/Game/Tests/Editor` the files `BoundarySkylineTests.cs`, `CityPracticeAbilityTests.cs`, `ColiseumHoverBusTests.cs`, `ColiseumDeviceTests.cs`, `ColiseumCpuRouteTests.cs`, `ColiseumMobilityScenarios.cs`, `ColiseumPlayScenarios.cs`, `ColiseumViewProfile.cs` |
| Native PlayMode test assembly | `Assets/Game/Tests/PlayMode/Boundary.Coliseum.PlayMode.asmdef`, `Assets/Game/Tests/PlayMode/ColiseumPlayModeTests.cs` |
| Design, review and evidence | [Art bible and mobility blueprint](ConcentricMap_ArtBible.md), [supplied reference](Reference/ConcentricMap_Ref.jpeg), this report, and the captures and numerical results in `Artifacts/ColiseumCaptures` |

The Inspector preset lives at `Assets/Game/Resources/Boundary/ColiseumLightingSettings.asset`, with `Assets/Game/Scripts/Boundary/ColiseumLightingSettings.cs` and `Assets/Editor/ColiseumLightingSettingsEditor.cs` supplying the settings and selection menu.

The meshes and five URP shaders were authored for this map. A distance-sensitive violet tint separates the far skyline layers. The black hole and its western plume are world-space geometry and shading visible from moving viewpoints. The small stardust texture uses the supplied reference. No third-party asset or package was downloaded.

## How to reproduce

1. Open the project in Unity 6000.3.6f1. In **Boundary → Concentric City**, the previous-metropolis toggle should be clear. Start **Boot**, then select **Practice** and the CPU opponent.
2. For the native regression run, select **Boundary → Playtest → Run Coliseum PlayMode Tests**, followed by **Run Coliseum EditMode Tests**. The runner writes the XML and progress log to the operating system's temporary folder. **Capture Coliseum Candidate** uses the live Practice host to write the seven review angles, the separate HUD capture, and the performance JSON.
3. To repeat by hand, ride one car through all eight berths, climb its nose ramp and jump from the roof between stops. Ride the express to the sphere and back, climb both stair approaches to the orange span, and chain a drift lane into a jump pad and powered rail. Check camera clearance on each route.
4. For an independent multiplayer check, use matching city-enabled client and Linux server builds. Join with two clients, ride the same coach on cabin and roof, jump off at different berths, and reconnect during a leg. Compare both clients' occupant positions and the server's final poses. Repeat the lap on a physical target phone with GPU/CPU frame timing enabled.

## Native verification

The local host enters Boot, opens the real menu and starts CPU Practice. It starts the PurrNet UDP host on loopback, with one connected owner and two loaded fighters including the CPU. The movement tests temporarily park the CPU and extend the test round so the ring cannot end a 56-second ride. Test input drives the ordinary character controller. Only setup places the player at a boarding approach or at the start of a device. The continuous route uses the same player through each transfer. The screenshot fixture retains the normal starting positions and records the actual HUD separately.

The full graphical EditMode run passed all **360** cases with zero failures, skips or inconclusive cases in **210.35 seconds**. It finished on November 28 at 21:31:51 EST. The separately archived 16 focused coliseum cases overlap with 16 cases in that full run. [Full EditMode XML](../Artifacts/ColiseumCaptures/Coliseum-Full-EditMode.xml)

The focused cases ran with zero skips. They cover the eight CPU route scenarios, rail timing including late observers, both bus trajectories and stops, solid floors and roofs on a headless copy of the map, valid passenger contact, the station express, and preservation of the authoritative initial player pose. [EditMode XML](../Artifacts/ColiseumCaptures/Coliseum-EditMode.xml)

The graphical Playground regression also passed. It drove the menu, dropped the unowned dummy, checked its recovery, then dropped the full-health player into the void. It verified the loss reason, used Play Again and repeated the fall and loss on the rematch. [Playground XML](../Artifacts/ColiseumCaptures/Playground-void.xml)

The build matrix compiled the gameplay assembly in default Editor, default development, previous-metropolis development, stadium fallback, optimized city-enabled and shipped unflagged release configurations. Each of the six compiled with zero errors. The compiler emitted twelve existing deprecation warnings per configuration in other gameplay scripts. These checks cover C# and conditional network layout. A fresh independent client/server session and a physical mobile build remain unverified. Unity Hub has the Linux server, Android and iOS build modules installed. The independent transport check could not bind a local TCP or UDP socket in this session. Xcode device discovery could not connect to CoreDevice, so a physical target phone could not be verified.

## Visual review

The 21:32:05 EST Practice overview on November 28 shows the running Game scene at 1376 × 768. Its overview camera sits at (−37, 58, −264), points at (−37, 20, −104), and uses a 48° vertical field of view. The comparison used the supplied JPEG, matched full-resolution crops of the pit and west wreck, and all eight Unity views at 344 × 192. The seven staged views came from the final camera run. The HUD view came from the full PlayMode run at 21:23:12. Art scores reflect the visible source. Readability also considers the moving-coach visibility check in the real Practice scene. [Reference](Reference/ConcentricMap_Ref.jpeg) · [Unity overview](../Artifacts/ColiseumCaptures/01-oblique-overview.png) · [Side-by-side comparison](../Artifacts/ColiseumCaptures/Reference-Comparison.jpg)

| Criterion | Score / 10 | Evidence from the captures |
| --- | ---: | --- |
| Composition | 9 | The cyan eye, magenta terminal, diagonal bridge and low vortex stay distinct at phone size. The eye’s bright center is at (366, 155), versus (346, 151) in the source. A near-left skyscraper and the open concourse at lower right frame more of the view. |
| Tier depth | 9 | At eye height, the framed overlook reveals lower transit beside the bridge. From above, all three rings descend visibly, with smaller fractured buildings clearly silhouetted against the warm pit. A curved arm of the lower loop cuts across more of the ravine than the source’s high guideway. |
| Tower silhouettes | 9 | The split crown, eye, tapered shaft, high slanted spires and articulated terminal railhead survive thumbnail reduction. More background roofs repeat at comparable heights and spacing. |
| Dark outlines | 9 | The station panels, tower edges and dark bridge shoulders hold their shapes at phone size. In the lower-guideway sample, 1,108 neutral pixels exceed display-luma 55, down from 1,469 before the material refinement. The lit rails and roof beacons remain visible. Some neighboring distant towers still merge. |
| Facades and glass | 9 | Mechanical hardware gives the station’s outer shell depth. Inside the atrium, the transparent walls frame the terminal, and inset floor tracks pass through separate lighted door frames. The windows in the outer approach show the tier below at a standing player's eye height. [Atrium interior](../Artifacts/ColiseumCaptures/04-glass-atrium.png) |
| Orange bridge | 9.5 | The bridge has dark shoulders, a bright orange deck and a distinct transit crossing. In the common lit section its median RGB is 249/138/66, versus 249/139/77 in the source. Its centerline is 9–13 pixels higher in three samples across the span. |
| Floating slabs | 9 | At the end of the inner bridge, the shoulders of neighboring landings now fork, extend diagonally or step out. Their dark toes and irregular side profiles separate against the glowing disk, while the approach chevrons remain clear. The overview also shows a detached magenta-framed hall, folded floors and a trail of shards. The 32 central landing points form a more regular circuit than the debris in the reference. [Inner bridge approach](../Artifacts/ColiseumCaptures/05-vortex.png) · [Overhead layout](../Artifacts/ColiseumCaptures/06-overhead-layout.png) |
| Vortex and plume | 9 | The dark pupil, thin lensed rim, bright equatorial band and rising western plume stay distinct at phone size. In the hot gas patch left of the pupil, median display-luma rose from 195 to 197, close to 205 in the source. The rim forms a smoother circle and the plume is narrower than the reference flame. |
| Lighting and palette | 9 | The west sky patch measures RGB 68/42/103 against the source’s 71/44/105. The disk has a brighter concentrated crest, with amber coverage down from 8.6% to 7.4%, versus 6.6% in the source. Cyan covers 1.2% in both. Differences remain in bright violet area (0.4% versus 1.3%), magenta (2.2% versus 1.8%) and display-luma P10/P50/P90 (10/32/88 versus 12/28/100). |
| Phone route readability | 9 | Paired cyan strips and chevrons mark the next landing. A native visibility check showed the moving coach through a framed approach window at standing eye height. All 105 sampled pixels changed when the coach was hidden. At 344 pixels wide the runway, bus entrance and atrium doors remain distinct. [Outer approach](../Artifacts/ColiseumCaptures/02-outer-to-core.png) · [Actual Practice HUD](../Artifacts/ColiseumCaptures/08-practice-spawn.png) |

All ten criteria scored at least 9/10 in this visual review. The source has a wider flame to the west, stronger bright violet cloud and a less regular scattering of inner debris. The lower transit loop and enterable foreground concourse also change which parts of the ravine are visible.

## PlayMode verification

The graphical Unity Test Runner completed all **eight PlayMode scenarios** in **312.54 seconds** on November 28, from 21:23:06 to 21:28:18 EST. All passed, with zero skipped or inconclusive cases. [PlayMode XML](../Artifacts/ColiseumCaptures/Coliseum-PlayMode.xml)

| Scenario | Result | Seconds |
| --- | --- | ---: |
| AllDevicesAndContinuousCrossTierChain | Passed | 66.67 |
| BoardRideFullOrbitAndDisembark | Passed | 64.91 |
| CaptureGameCameras | Passed | 7.44 |
| ClimbBothSkybridgeStairsAndCrossTheHighSpan | Passed | 69.11 |
| ClimbRoofAndJumpOnMovingCoach | Passed | 31.18 |
| EverySpokeAtriumAndMonolithHasCameraClearance | Passed | 0.13 |
| PhysicalCapsulesFollowAllDeviceTrajectories | Passed | 0.17 |
| SphereExpressBoardsAndDisembarksAtBothStations | Passed | 72.90 |

An earlier run reproduced a player sliding through the open express at 22.93 units/s after releasing movement just above its deck. Contact arrived about 121 ms later. The controller now remembers the release over that same coach for 180 ms. The deck contact check, renewed steering, jumps and gameplay impulses determine when the brake can engage. The current two-way test rides and disembarks at both stations. On the same fighter, it replays that airborne approach and requires ten consecutive grounded physics ticks after contact.

The separate final PlayMode capture passed in **11.49 seconds**. The moving coach changed **105 of 105** roof-region sample pixels when toggled in the same frame from a supported outer-terrace viewpoint. The runner restored all coach renderers and saved seven review views. [Final camera and sightline XML](../Artifacts/ColiseumCaptures/Coliseum-Final-Capture.xml)

## Editor performance

Unity 6000.3.6f1 rendered the real Game scene on Apple M5 Metal at 1280 × 720, URP render scale 1.0. Each view used 24 measured frames. The instrumentation recorded ACES, +0.8 EV and bloom 0.22. The map contained 80 enabled renderers. Time values are the median and 95th percentile in milliseconds.

| Camera | Visible renderer bounds | CPU submission | HDR render, copy and GPU readback | Whole Editor frame | Whole-frame batches, median |
| --- | ---: | ---: | ---: | ---: | ---: |
| Landmark overview | 70 | 0.52 / 0.57 | 2.39 / 3.39 | 3.40 / 4.31 | 104 |
| Outer to core, first person | 67 | 0.41 / 0.46 | 3.59 / 3.83 | 4.44 / 4.81 | 107 |

The Editor frame includes the test runner, cameras, and a deliberate GPU wait. The run used the Mac display driver. Physical phone frame times and thermal behavior require a device build. [Raw timing data](../Artifacts/ColiseumCaptures/mobile-resolution-editor-profile.json)

## Fallback and release

The editor's previous-metropolis toggle restores the previous city for local Practice. For builds, `BOUNDARY_LEGACY_METROPOLIS` retains the prior city generator in a city-enabled configuration. `BOUNDARY_LEGACY_STADIUM` selects the authored stadium. The optimized, unflagged release keeps the shipped stadium contract. To distribute this as the multiplayer main map, ship matching city-enabled clients and a rebuilt Linux dedicated server, publish a new container image, and route those clients to a compatible Edgegap version. This work made no production changes. Firebase needs no deployment.
