# Alien Metropolis playtest

The duel starts on opposite balconies of Magenta Sphere Station, 33 Unity units apart. From there, either player can shoot across the central atrium, drop to a lower skyway, or run to a gondola platform. The eastern cyan line goes to Cyan Tower. The western orange line goes to Orange Terminus. The Magenta interchange serves both lines. Each trip takes eight seconds and each stop lasts three. A gondola's floor, roof and boarding fin support players. Its sides are open to gunfire.

![From left to right, the Long Orange Skybridge, Magenta Sphere Station, and Cyan Tower above the black hole](metropolis/overview.png)

![The approach to the transit interchange](metropolis/transit.png)

![Inside the Magenta interchange](metropolis/interchange.png)

## Reading the map

- **Cyan Tower** has split obsidian spires and a cyan iris on all four sides. Its glass-walled atrium gives a pursuer a second route to the eastern dock.
- **Magenta Sphere Station** has a cutaway spherical shell. The illuminated equator leaves the approach and interchange visible from neighboring sectors.
- **The Long Orange Skybridge** gives players a direct upper crossing between the station and western terminus. Bullseye can release it, as can a heavy impact reaching the coupling or orange span. The six-unit jump between the middle balconies runs eight units to one side of the elevated span, giving a Slide jump a clear arc even before the bridge breaks.
- The starting ring has a radius of about 237 units, five times the stadium's area. There are 37 playable structures. Seven of the largest contain multilevel atriums and continuous stair ramps. The other 30 have solid, breakable combat-height shafts and exterior ledges. The 72 marked jump crossings have six-unit gaps.
- Lower skyways and floors erode into the black hole at Y = −64. Mid-level decks carry most foot and gondola traffic. Suspended rafts lead upward. Distant spires, observatories, freighters and the crescent planet are backdrop geometry or shader effects.
- Each solid tower has a five-unit-wide firing aperture through one half of its shaft. The 1.23-unit opening passes a Bullseye and preserves solid cover on the opposite flank. A runner can cross to that flank to break line of sight.
- Each atrium floor has a ten-unit crosswalk with illuminated edges. It is 2.8 units wide and alternates sides between floors. Players can watch the next balcony through the open well, drop onto the lower crosswalk, or break one half of the shortcut. The two side galleries and outer circulation remain usable after a crosswalk break.
- At either Magenta hub dock, look for the cyan arrows four units below the train. A five-by-three-unit catch ledge leads to a narrower step and then the boarding platform in two ordinary jumps. Both routes are visible from the station and disappear when the lower galleries erode. A fighter who misses the marked ledge is still over the abyss.

## Combat and round progression

Each fighter starts with three 45-HP Soul Bars. A single damaging hit can deplete one bar. On a surviving bar break the server shortens the ring immediately, pauses the fighters for 0.4 seconds, then launches the victim and fractures the impact corridor. Crossing the black-hole kill plane is lethal.

| Rule | Playtest behavior |
| --- | --- |
| Ring pacing | The outer ring lasts 38 seconds and the middle ring lasts 36 at the default settings. |
| Act 2 | Losing the first bar or entering the Inner Ring advances the act. Fracture Lines, Orbital Strike and Cube Storm can occur only while both Act 2 and the Inner Ring are active. |
| Act 3 | When either fighter reaches their final bar, both use the Sudden Death rules. Cooldowns are multiplied by 0.7 and Domain charge gain by 1.5. |
| Impact presentation | Confirmed hits request local hitstop, a short field-of-view punch and a synthesized low bass thump. The normal cue is 60 ms in the 40–80 ms hitstop range. |
| Wall slams | A confirmed impulse and high-speed contact can deal 15 bonus damage, fracture the surface and redirect the victim toward the arena center. A single launch can spend its slam once. |
| Repel reflection | Eligible Black Hole, Bullseye and Charge attacks can be returned at twice their incident speed. |
| Void | Dealing or taking damage fills the 40-point Domain gauge. Domain halves cooldowns. If both competitors have an active Domain, the first confirmed hit ends the loser's Domain and stuns them. |
| Slice and Hollow | Tap Slice for a melee swing. Opposing swings can clash. Hold Slice to launch a traveling shear wave. Hollow carves a corridor, vaporizes its core and leaves glowing rim fragments. |
| Attract and Repel | Loose fragments can orbit a fighter as a two-second shield and launch as a barrage. Repel can direct fragments away from the fighter. |
| Base and Spider | Base provides an upward and forward spring impulse and intercepts supported shots crossing its underside. Spider lifts both fighters on its first two strikes, then spikes the victim down on strike three. |

The fracture server samples position, travel direction, force, proximity and attack shape when it chooses structural cells. Bullseye selects a small local group. Slice shears a plane. Charge clears its path. Hollow cuts a wider corridor. Spider’s third strike concentrates force downward. Most affected cells break under one or two heavy hits. Glass, structural hull and breakable decks each have a removable collider and a matching visible surface.

A released fragment ejects for the first 0.35 seconds, decelerates through 0.75 seconds, then holds a low-drift solid pose. The city reserves 32 reusable network slots. The server publishes cell state, fragment trajectories and sector blackout expiry. Each peer reconstructs moving solid surfaces against the synchronized clock. Project-owned URP shaders render neon, pressure glass and debris. The impact and shatter audio are synthesized. This playtest adds no external assets or packages.

## Inspector tuning

Select the lighting asset at `Assets/Game/Resources/Boundary/LanternCityLighting.asset`. Its existing asset identity is preserved. The controls update during Play Mode.

| Inspector controls | Defaults | Effect |
| --- | --- | --- |
| Neon Emission, City Window Glow | 2.6, 1.1 | Landmark/edge brightness and facade window luminance |
| Obsidian Fill, Rim Light | 0.42, 0.35 | Brightness on dark metal and separation at grazing angles |
| Glass Opacity, Bloom Intensity | 0.19, 0.33 | Visibility through pressure glass and the width/intensity impression of light sources |
| Horizon Glow, Distance Haze | 1.25, 0.35 | Amount of horizon radiance and distant atmospheric color |
| Ambient Fill, Horizon Color | Cool slate, rose dusk | Scene ambient illumination and the warm part of the sky |

Select `Assets/Game/Resources/Boundary/CityFractureTuning.asset` for the following server-side settings. Use a matching copy when building the playtest server and clients.

| Inspector controls | Defaults | Effect |
| --- | --- | --- |
| Active Platforms | 32 | Active debris limit, adjustable from 8 to 32 |
| Hull Resistance, Ejection Speed | 1, 1 | Structural energy threshold and initial debris velocity multipliers |
| Barrage Speed | 62 | Debris launch speed in units per second |
| Shortest Blackout, Longest Blackout | 5 s, 8 s | Duration bounds for affected sectors |

Select `Assets/Game/Resources/Boundary/BoundaryMatchDirector.prefab`, then the **Boundary Match Controller** component.

| Inspector group | Controls | Defaults |
| --- | --- | --- |
| Alien City Pacing | City Outer Seconds, City Middle Seconds | 38 s, 36 s, each adjustable from 35 to 40 |
| Soul Break | Break Ring Multiplier | 0.88 of the current radius per surviving break |
| Soul Break | Soul Launch Speed, Soul Launch Lift | 45 horizontal, 12 vertical |

Transit travel/dwell time, Soul Bar rules and ability timings are code constants in `AlienTransit.cs`, `SoulStockRules.cs` and `CityCombatKit.cs`.

## Running and hosting

Use Unity **6000.3.6f1**, URP **17.3.0**, the project's PurrNet **1.18.1-beta.3**, and Unity Test Framework **1.6.0**. The build scenes remain Boot → Menu → Game. CPU practice uses the local PurrNet server. In the Editor, choose **Entropy → Practice Autopilot → Start Random CPU Match**. Press **F8** to take control. For a standalone Mac player, choose **Boundary → Build Mac Development Player**.

The city runs in Editor Play Mode and Development players by default. For an optimized non-Development build, add `BOUNDARY_ALIEN_METROPOLIS` to **Scripting Define Symbols** for both the client build profile and the Linux Dedicated Server build profile. The effective condition is `(UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM`. Defining `BOUNDARY_LEGACY_STADIUM` always selects the stadium, including when both custom symbols are present. An ordinary non-Development build with neither custom symbol selects the stadium. No project-wide symbol is set by this implementation.

Compile both peers with matching city settings. The standalone QA transport and loopback harness remain exclusive to Development players. The metropolis adds paired-build network state and server simulation of player movement. The three experimental abilities have been retired. IDs 14–16 remain reserved for old serialized data. Loading a saved selection discards those IDs and preserves the order of the remaining abilities. The server rejects loadout requests containing a retired ID. Human clients submit movement intent, jump edges and aim. The server validates casts, integrates the player rigidbody, assigns damage, and drives release/stock state. The transit server publishes a departure tick so a late client can reconstruct the car's phase.

**Local two-process check.** After building the Mac development player, select **Boundary → Validate Two-Player Mac Loopback**. The equivalent command is `python3 tools/test-metro-loopback.py /tmp/boundary-mac-validation/Boundary.app`. This launches an independent local host and guest on loopback. The checked-in harness contains the exact assertions.

**Hosted testing.** A matching Linux dedicated-server build, immutable container image and separate Edgegap test application/version are required. Choose a Development server or an optimized server with the city symbol enabled. Pair it with the corresponding clients. Keep the public App Store client on its compatible server. The playtest requires no Firebase deployment. See [DEPLOYMENT.md](../DEPLOYMENT.md) for production release and rollback requirements. Phone frame rate, input latency and internet-hosted conditions require measurements on the target devices and service.

## Changed files

Paths below are relative to the repository. New Unity assets and scripts include their corresponding `.meta` files.

- `Assets/Game/Backend/PurrNet/Runtime/Components/NetworkBehaviour` — `INetworkTransform.cs`, `NetworkTransform.cs`.
- `Assets/Game/Backend/PurrNet/Runtime/Transports` — `UDPTransport.cs`.
- `Assets/Game/Backend/PurrNet/Runtime/UnityProxy` — `UnityProxy.cs` cancels delayed VFX cleanup when an Editor Play Mode session ends.
- `Assets/Game/Editor` — `MetroLoopbackValidator.cs`.
- `Assets/Game/Resources/Boundary` — `CityFractureTuning.asset`, `LanternCityLighting.asset`, `MetropolisGlass.shader`, `Skyline.shader`, `StasisShard.shader`.
- `Assets/Game/Scripts/Abilities` — `AttractThrow.cs`, `BaseAbility.cs`, `BlackHoleKill.cs`, `BlackThrow.cs`, `ChargeAbility.cs`, `CityCombatKit.cs`, `DashAbility.cs`, `ForceField.cs`, `GrappleAbility.cs`, `NetworkProjectilePhysics.cs`, `RepelThrow.cs`, `TeleportAbility.cs`, `VoidAbility.cs`.
- `Assets/Game/Scripts/Abilities/Feedback` — `AbilityFeedbackCatalog.cs`, `ImpactJuice.cs`.
- `Assets/Game/Scripts/AbilitiesRegistry` — `AbilityCooldownButton.cs`, `AbilityId.cs`, `AbilityInformationUI.cs`, `AbilityRegistry.cs`, `LoadoutManager.cs`, `PlayerAbilities.CityKit.cs`, `PlayerAbilities.CityProjectiles.cs`, `PlayerAbilities.cs`.
- `Assets/Game/Scripts/Boundary` — `AlienTransit.cs`, `BoundaryCpuController.cs`, `BoundaryHUD.cs`, `BoundaryHazard.cs`, `BoundaryMatchController.Fracture.cs`, `BoundaryMatchController.Soul.cs`, `BoundaryMatchController.cs`, `BoundaryMatchTransit.cs`, `BoundaryPlayerState.cs`, `BoundarySkyline.cs`, `CityCombatImpact.cs`, `CityFractureEffects.cs`, `CityFractureRules.cs`, `CityFractureTuning.cs`, `CityFractureWorld.cs`, `LanternCityLayout.cs`, `LanternCityLighting.cs`, `LanternCityMesh.cs`, `MetroLoopbackSmoke.cs`, `SoulStockRules.cs`.
- `Assets/Game/Scripts/Player` — `PlayerMovement.cs`, `PlayerMovementCityInput.cs`, `PlayerMovementTransit.cs`.
- `Assets/Game/Scripts/UI/EZKit` — `EZLayouts.cs`.
- `Assets/Game/Tests/Editor` — `AlienTransitTests.cs`, `BoundaryMathTests.cs`, `BoundaryPlayerStateTests.cs`, `BoundarySkylineTests.cs`, `CityCombatImpactTests.cs`, `CityCombatKitTests.cs`, `CityDuelAbilityTests.cs`, `CityFractureTests.cs`.
- `tools` — `test-metro-loopback.py`.
- `Docs` — `ALIEN_METROPOLIS.md`, `metropolis/overview.png`, `metropolis/interchange.png`, `metropolis/transit.png`.
- `Exports/Alien-Metropolis-Mac.zip` contains the universal Mac development app. The earlier Lantern City Mac archives are still available.

## Verification

The results below describe the original alien-city build. The subsequent CPU combat and map playtest has its own [implementation and verification report](CPU_COMBAT_PLAYTEST.md).

On November 27, 2026, Unity 6000.3.6f1 on Metal ran the complete EditMode suite in **63.21 seconds**. **297 tests passed, 0 failed, 0 skipped, 0 inconclusive.** This included the tests that enter Play Mode and start a local PurrNet game.

| Fixture | Passed |
| --- | ---: |
| AlienTransitTests | 3/3 |
| BoundarySkylineTests | 7/7 |
| BoundaryPlayerStateTests | 20/20 |
| BoundaryMathTests | 85/85 |
| CityCombatImpactTests | 3/3 |
| CityCombatKitTests | 5/5 |
| CityDuelAbilityTests (prior to the retirement of the three experimental abilities) | 5/5 |
| CityFractureTests | 7/7 |
| Remaining fixtures | 162/162 |

- The render tests checked the city shaders, sampled three rendered views, and measured a sector blackout on the actual Cyan Tower. Magenta Sphere Station stayed illuminated. The tower recovered at the tested eight-second deadline.
- The Mac UDP test ran independent host and guest processes, each with a different human-owned fighter. Both reported departure tick 254, 5.16 units traveled on the gondola roof, 128 HP and three active chunks after the first hit. Both subsequently observed the Soul freeze, two remaining bars, 90 HP and a ring radius of 208.58. The joining client received the earlier Orange Skybridge destruction.
- The Mac development build completed with **646,225,986 bytes and 28 warnings**. The build log includes third-party VFX shader deprecations, ProBuilder serialization warnings and obsolete API warnings. The city shaders compiled on Metal. The app contains Intel and Apple silicon executables and passed `codesign --verify --deep`. The ZIP passed `unzip -tq`. Its SHA-256 is `34a01d538c6fd3ec169085b93a44f86f94ffeb0ecad9daf67b8493b76475a529`.
- Optimized PurrNet and gameplay assemblies compiled with the city opt-in, with both city and stadium symbols, and with neither symbol. The independent-player smoke harness is present only in Development players.

**Manual playtest.** In CPU Practice, cross the Magenta atrium, board a gondola, jump onto its roof and take the stairs to intercept the return trip. Target the orange bridge coupling with Bullseye. To repeat the two-peer check in the Editor, run **Boundary → Build Mac Development Player** followed by **Boundary → Validate Two-Player Mac Loopback**. The Console reports both peers' observations.

**Remaining validation.** Physical phone performance and touch feel, internet latency, disconnect/reconnect and a full online rematch still need device or hosted testing. The installed Editor has Mac Standalone support only. A hosted test requires a matching Linux server build, new container image, and a separately configured Edgegap version. No production image, Firebase deployment or App Store release was made.
