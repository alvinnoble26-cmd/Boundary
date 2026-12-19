# Alien city combat playtest

The question for this pass was whether two fighters can find each other, land a deliberate hit and use the damaged city to continue the fight. The previous alien-city build is preserved in `Exports/Alien-Metropolis-Mac.zip`. The [before-playtest source overlay](../Exports/Metropolis-Before-Combat-Playtest-Source-Overlay.zip) restores the earlier metropolis sources into a separate project copy using its included manifest. The legacy stadium remains selectable with `BOUNDARY_LEGACY_STADIUM`.

## What the duels showed

Across eight four-match series, the CPU pilots played **32 duels** for 452.95 seconds of active combat. The last two series used identical gameplay assemblies, routes and kits. In their eight duels the median first damage arrived at **2.06 seconds**, versus **2.44 seconds** across the four original baseline duels. The pilots made 152 accepted casts with **zero offensive casts against a completely occluded target**, versus four such casts in the baseline.

**Eight of nine air brakes led to a grounded landing. Five of the eight duels still ended in the abyss.** Three of those five losers had at least 100 of 135 HP at their last positive sample. Bullseye opened six duels and contributed about 60% of credited opponent damage. Overall credited damage was 5.35 HP per second versus 7.67 on the baseline. On **both Orange Skybridge repeats**, Spider first hit at about two seconds and the victim fell at about 6.3 seconds with 115/135 HP in the last positive sample. By contrast, one split-level gallery duel lasted 56.61 seconds. Sustaining the chase after a hit remains the higher-priority balance problem.

## What changed in a duel

- A Bullseye aimed at a breakable vertical facade can open a firing lane in one or two hits and leave a solid foothold on the shooter's side. Players can land on that fragment and jump again. The 32-slot pool protects occupied fragments and fragments in an active telekinesis shield.
- Bullseye keeps its 12-damage precision hit. A visible near miss at longer ranges can register as a 7-damage graze. The extra allowance is about 0.43 units at 40 units and 0.79 at 60, capped at 0.85. The sight and server use the same scoring rules. Solid cover still blocks the shot.
- A Bullseye that hits within three units of the victim’s camera now gives compact sparks, sound and shake. Other viewers see the full impact. A Hollow caster sees a narrower ribbon start six units forward and can see the endpoint of the beam.
- Black Hole now follows the crosshair. A shot clipped against its owner cannot drain that owner’s Soul Bars before the orb has cleared them. Re-entering it or getting hit by a reflected orb remains dangerous. The core shrinks visually as it approaches the camera. Its natural expiry emits one implosion and returning to Menu silently clears a live orb. The Attract and Repel orbs use the actual pitch of the throw. Solid walls stop forces, and an obstruction beside the muzzle cannot be used to throw through a wall. An intercepted Charge shows a small cyan impact.
- Held Slice flashes cyan on contact with hard cover and stops there. It can continue through a newly cut opening. A small cyan chevron marks a visible distant rival between 18 and 85 units. City hit flashes retain their full edge brightness with one-fifth the opacity at the crosshair. A player who ducks around a corner leaves a fading, two-second amber LAST SEEN bracket at the last position the local camera actually saw. It reveals no later movement.
- Each of 30 solid pillars has one low firing opening. Twenty-eight destructible interior catwalks give the seven megastructures staggered sightlines across floors. The west jump route has more overhead clearance, and lower bridges lose collision when their supporting gallery falls.
- Two cyan-lit pairs of ledges below the central interchange offer a risky recovery. Land on the lower step, jump to the upper step, then jump to the dock. They erode with their galleries.
- During a fast fall, press **Jump** once to turn the descent into a short upward catch while preserving horizontal momentum. The air brake is available once per Soul Bar. The next Soul Bar restores it. At 8 units/s downward, the existing Jump control displays **TAP · AIR BRAKE**. Spending it gives 12 units/s upward velocity and a **BRAKE SPENT** confirmation for 1.2 seconds. The server checks the fall, current stock, phase and movement restrictions.
- Practice bots more carefully distinguish a ceiling from a landing, check where a gap ends, and look for a route around obstructed shots. Result cards preserve the actual reason for a loss or win while displaying rematch status.
- Sever, Wheel and Meteor Drop have been removed from selection and combat. Their numeric IDs are reserved for old loadouts. Three equipped slots remain.

## What the player saw

These are unedited Game-view frames from the same split-level opening on two runs. The camera moved differently in each duel. A separate controlled test has the owner receive the knife, return it, then view Hollow as caster and opponent.

| Before the close-range impact fix | After the close-range impact fix |
| --- | --- |
| ![Gold impact obscuring the gallery](../Artifacts/CityDuelPlaytest/gallery-before-impact-fix.png) | ![Stair edge and rival visible after the knife hit](../Artifacts/CityDuelPlaytest/gallery-after-impact-fix.png) |

## Reproducing the checks

1. Use Unity 6000.3.6f1. Open **Entropy → Practice Autopilot → Run City Duel Series** for four fixed openings, kits and decision seeds. This runs the real local host on the city. The local fighter is piloted by the practice autopilot and its opponent by the CPU. A seed does not reproduce frame scheduling or every physics contact.
2. Use **Boundary → Playtest → Run Ability Scenarios** for the controlled gameplay checks. They enter through Boot and Menu, start CPU Practice and operate the local ability buttons. Positioning the fighters and panels makes it possible to test a specific hit or obstruction reliably.
3. Use **Boundary → Playtest → Run All EditMode Tests** for the full regression. For an independent client, build the Mac player, then run **Boundary → Validate Two-Player Mac Loopback**.
4. In a human practice round, equip Bullseye, Grapple and Repel. Find the opponent across the Magenta concourse, mark where they disappear, shoot a panel to open a second angle, and use Grapple or a jump to land on the new foothold. Have a second person alternate peeking and staying behind the surviving wall. Repeat on a phone to judge thumb aim and indicator size.

The paired CPU results, original captures and raw telemetry are in [the duel evidence folder](../Artifacts/CityDuelPlaytest/README.md). A damage tick can be one pulse of a beam. It is not a count of aimed shots that hit. Vertical falls can follow an opponent's knockback or an unforced movement error.

## Final test results

Unity 6000.3.6f1 ran the complete EditMode suite on Metal in **175.10 seconds**. **340 passed, 0 failed, 0 skipped, 0 inconclusive.** Seven of those cases entered the real Boot → Menu → CPU Practice game and exercised owned controls against a PurrNet-spawned opponent. All 14 skyline cases and all 11 projectile sightline/aim cases passed. Development and legacy-stadium assemblies also compiled. The [per-case results](../Artifacts/CityDuelPlaytest/editmode-results.xml) preserve the names, outcomes and durations from Unity Test Runner.

## Mac player and independent multiplayer check

The new universal Mac development build is `Exports/Alien-Metropolis-Combat-Playtest-Mac.zip`. Unity reported 646,249,264 build bytes and 18 warnings. The build log contains existing obsolete Unity API diagnostics. Both arm64 and x86_64 are present. Deep strict signature verification and the ZIP integrity check passed. The 224,994,291-byte archive has SHA-256 `d3e69ae7a1f52f19c7f2df7384bdac8d237a4942eb4f56d2f323ccf6466ff9d9`.

A standalone host and guest each found two human fighters and one local owner. Both received departure epoch 361, 128 HP and three chunks at the synchronized checkpoint. The guest rode 5.07 units on the roof. The remote player's first falling Jump was accepted, the second on the same Soul Bar was rejected, and both processes observed the refill on the next bar. Both also observed the breakaway bridge, Soul freeze and ring change. See [independent process results](../Artifacts/CityDuelPlaytest/two-player-loopback.txt).

## Release scope

The physics, server cast resolution and CPU logic require paired client and Linux dedicated-server builds for hosted play. Hosting this revision also requires a new container image and a compatible Edgegap test version. Firebase configuration and data models do not change. A phone and real internet session are needed to judge touch feel, frame rate, network latency and reconnect behavior.

## What each equipped ability does in the checks

| Ability | Action exercised |
| --- | --- |
| Bullseye | Aim directly, miss into hard cover, break a facade in at most two hits, then damage the rival through the new opening. Separate physics cases check graze versus precision scoring. |
| Slice | Tap for melee, clash with another tap, hold for a ranged wave across a gap, and try the wave through an intact wall. |
| Dash | Release a directional dash using the local touch slot and measure actual fighter displacement. |
| Grapple | Aim at a solid wall and verify the server-simulated body travels toward the hook. |
| Teleport | Have the CPU aim through a wall and verify its windup ends with the body on the near side. |
| Base | Trigger the air-step, measure upward and forward movement, then fire a real Bullseye up through the plate. |
| Charge | Cast down a clear lane and measure the victim's health after each of two detonations. |
| Spider | Land the three-stage chain. The first two lift both bodies. The third sends the victim downward. |
| Hollow | Fire through registered pressure glass and verify the glass collider disappears and the player behind it takes damage. |
| Black Hole | Throw into a live CPU capsule and measure contact damage. |
| Attract | Pull breakable facade panels into orbit and use the fragments to absorb a knife. |
| Repel | Release captured debris and verify a flying fragment reaches the opposing body and causes damage. |
| Void | Earn charge by dealing and receiving real damage, open both Domains, then resolve their clash with a confirmed hit. |

## Two loadouts to try

- **Bullseye, Grapple, Slice.** Pressure the opponent through an opening, break a panel when they retreat, and hook across to the foothold. Tap Slice if they commit to the balcony. Hold it if they take the next bridge.
- **Attract, Repel, Base.** Enter the atrium beside breakable panels and pull them into a shield. The opponent can wait for it to decay or spend an attack on it. Launch the chunks with Repel when they cross into the open. Keep Base for a climbing route or a shot from below.

## Next playtest experiments

1. **Give the Orange Skybridge one contestable catch.** Put a destructible salvage shelf offset below the repeated Spider ring-out. The defender must turn and spend their air brake to reach it. The attacker can follow, shoot the support or cover the climb back. Compare the same Spider opening with and without the shelf, counting surviving defenders and intentional ring-outs. This shelf is a proposed follow-up. The two existing recovery routes are under Magenta Station.
2. **Light the exit someone actually used.** When a fighter sprints out of the Magenta atrium, illuminate that doorway for one second. The pursuer can cut across the concourse to intercept or circle to the other exit. The defender can double back. Compare time to reacquire after losing sight, plus how often the defender escapes.
3. **Give a breacher a meaningful second shot.** Prototype a visibly cracked, two-panel corner at one landmark. One panel opens a firing lane. The adjacent panel drops the floor from under the shooter’s own new perch. Test whether players choose different shots when leading versus trailing. The current build already has functional facade breaches and footholds.
4. **Make one gondola a contestable objective.** Show the next arrival on both platforms, then let a player hold an exposed switch for one second to redirect one trip. An opponent can interrupt the switch, board the roof, or race through the building. Count contested boardings and station interceptions before adding more routes.
5. **Separate a forced ring-out from a missed jump.** Record the last external impulse before each fall and whether the player could see reachable support. Compare how often human players notice the new brake, use it, reach cover and return to combat. An attacker who times a second hit after a defender spends it should still be able to finish the ring-out.

## Source inventory for this pass

Paths are relative to the repository. Newly created Unity assets have matching import metadata.

- `Assets/Game/Scripts` — `TouchLookHandler.cs`.
- `Assets/Game/Scripts/Abilities` — `AttractThrow.cs`, `BlackHoleKill.cs`, `BlackThrow.cs`, `BullseyeAbility.cs`, `BullseyePresentation.cs`, `ChargeAbility.cs`, `CityCombatKit.cs`, `DashAbility.cs`, `ForceField.cs`, `HollowAbility.cs`, `NetworkProjectilePhysics.cs`, `ProjectileLaunchUtility.cs`, `RepelThrow.cs`.
- `Assets/Game/Scripts/Abilities/Feedback` — `AbilityFeedbackCatalog.cs`, `ImpactJuice.cs`.
- `Assets/Game/Scripts/AbilitiesRegistry` — `AbilityId.cs`, `AbilityInformationUI.cs`, `AbilityRegistry.cs`, `LoadoutManager.cs`, `PlayerAbilities.CityKit.cs`, `PlayerAbilities.CityProjectiles.cs`, `PlayerAbilities.cs`.
- `Assets/Game/Scripts/Boundary` — `BoundaryCpuCityRoute.cs`, `BoundaryCpuController.cs`, `BoundaryCpuRules.cs`, `BoundaryDuelProbe.cs`, `BoundaryHUD.cs`, `BoundaryMatchController.cs`, `BoundaryPlayerState.cs`, `BoundarySkyline.cs`, `CityCombatImpact.cs`, `CityFractureRules.cs`, `CityFractureWorld.cs`, `CityOpponentSight.cs`, `LanternCityLayout.cs`, `LanternCityMesh.cs`, `MetroLoopbackSmoke.cs`.
- `Assets/Game/Scripts/GameRegistry` — `GameManager.cs`, `MenuUIController.cs`.
- `Assets/Game/Scripts/Player` — `Cam.cs`, `PlayerInputReader.cs`, `PlayerMovement.cs`, `PlayerMovementCityInput.cs`.
- `Assets/Game/Tests/Editor` — `BlackHoleProjectileTests.cs`, `BoundaryCpuTests.cs`, `BoundaryMathTests.cs`, `BoundarySkylineTests.cs`, `CityCombatKitTests.cs`, `CityDuelAbilityTests.cs`, `CityFractureTests.cs`, `CityPracticeAbilityTests.cs`, `CityProjectileAimTests.cs`, `MenuResultTests.cs`.
- `Assets/Editor` — `BoundaryDuelSeriesEditor.cs`, `BoundaryPracticeAutopilotEditor.cs`, `CityPlaytestRunner.cs`, `EntropyZeroMenuVerification.cs`, `MenuUIStyler.cs`.
- Removed the retired-ability runtime files `Assets/Game/Scripts/Abilities/CityDuelAbility.cs` and `Assets/Game/Scripts/AbilitiesRegistry/PlayerAbilities.CityDuel.cs`. Their numeric IDs remain reserved.
- Validation and documentation include `tools/compare-city-duels.py`, `tools/test-metro-loopback.py`, `Docs/PRACTICE_AUTOPILOT.md`, `Docs/ALIEN_METROPOLIS.md`, this report and the evidence in `Artifacts/CityDuelPlaytest/`.

## Tuning a private test build

Select `Assets/Game/Resources/Boundary/CityFractureTuning.asset` in the Inspector. **Hull Resistance** controls how readily walls open, **Ejection Speed** controls how far shards launch before stasis, **Active Platforms** controls the simultaneous solid shard budget, and **Barrage Speed** controls a Repel volley. **Shortest Blackout** and **Longest Blackout** set the sector outage range. For a duel where players use a breach to jump, adjust resistance first and leave ejection speed constant so the landing remains comparable between runs. The existing atmosphere and lighting controls are listed in [the metropolis guide](ALIEN_METROPOLIS.md#inspector-tuning).
