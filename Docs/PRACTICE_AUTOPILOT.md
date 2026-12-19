# Editor practice autopilot

Use **Entropy → Practice Autopilot → Start Random CPU Match** to launch local CPU practice with three random enabled abilities. This opens Boot when outside Play Mode; save any scene edits when prompted. It preserves the normal player camera, skin, identity, and loadout while attaching the existing BoundaryCpuController decision logic to the owned player.

For a different loadout after a result, use **Start Random CPU Match** again from the menu. **Play Again** reuses the player's loadout. Fresh random starts avoid immediately repeating the previous trio.

Press **F8** or choose **Entropy → Practice Autopilot → Toggle** to return to manual control immediately. Toggle again to resume. You can also start CPU practice normally with your own three abilities, then toggle the pilot. Log Status reports movement, owner identity, loadout count and camera state for inspection. Exit Play Mode to stop the pilot.

The pilot uses the same range selection, circling, floor checks, recovery, predictive aim, utility scoring and ability cooldown checks as the opponent CPU. It drives movement in arena coordinates while the capture camera eases toward its target at a capped turn rate. A short aim hold keeps a cast from immediately cutting back to target tracking. F8 restores manual movement, look and casting.

For editor-only capture, camera tracking uses the opponent's center relative to the player's eye, limits extreme vertical angles, and keeps its view on the fight during ground-targeted traversal. The ability itself still receives its normal aim. When the opponent is obstructed, the practice pilot prefers moving toward and around the obstruction; arena and hazard avoidance still take priority. This is a framing aid, not a guarantee that the opponent stays visible.

Both practice fighters briefly sidestep, close in, then reset their spacing. They alternate the sidestep direction and start at different points in the sequence to break sustained circling. Charge-focused loadouts keep enough distance to use Charge safely. Arena and hazard checks still take priority. Base is reserved for a fall without a nearby landing. Once on a Base platform, the CPU favors a safe route toward arena floor. It cannot cast Base again until it has regained stable footing on arena floor and the original platform lifetime has elapsed.

For a directed recording, open **Entropy → Practice Autopilot → Ability Showcase**:

- **Start Showcase Match** equips the selected ability and two distinct random abilities. The pilot drives the round and prioritizes the selected ability when the normal safety, targeting and cooldown rules allow.
- **Request in Current Match** queues a demonstration of an already-equipped ability for up to 20 seconds of match time. Read the Console for a cooldown confirmation or timeout, then verify the effect in the recording. Situational abilities such as Base and Void still need their normal conditions.
- **Request Route in Current Match** asks the pilot to approach a world-space floor waypoint for up to 20 seconds. It still handles combat, ledges and the shrinking ring. Unsafe waypoints yield to normal navigation.
- Editor scripts can call `BoundaryPracticeAutopilotEditor.StartMatch`, `RequestShowcase`, or `RequestWaypoint` for shot setup. Requests and overrides are local to the editor session.

This is an opt-in Editor tool for locally hosted CPU practice. The launcher is excluded from builds, activation is rejected outside owned local CPU practice, and release builds cannot activate it. It does not change RPCs, online matchmaking, save data, or server configuration. No dedicated server, container, Edgegap or Firebase deployment is required.

Manual check: start a random match, confirm three abilities and player-camera combat; use Log Status twice to confirm changing position; toggle off and move/look/cast manually; toggle on and confirm combat resumes. Exit and start another random match to confirm fresh setup. Online host/join, mobile touch, disconnect, and remote-client behavior are not covered by this editor-only tool's live check.

## Capture controls validation (November 9, 2026)

Unity 6000.3.6f1 EditMode filters `BoundaryCpuTests;BoundaryPracticeAutopilotTests`: 16 passed. The new tests cover shortest-path angle wrap and the camera turn cap. Live editor checks started a random three-ability match, restored manual control via F8, and started a Dash showcase with two other abilities. The directed Dash entered cooldown. Waypoint following, every ability in live combat, and final recorded-video smoothness have yet to be measured.

## Validation (November 6, 2026)

Changed files: BoundaryCpuController.cs (attach existing brain and aim), PlayerMovement.cs (input handoff), PlayerAbilities.cs (practice brain access and manual input exclusion), Cam.cs (follow brain aim), Assets/Editor/BoundaryPracticeAutopilotEditor.cs (launcher/toggle/status), and Assets/Game/Tests/Editor/BoundaryPracticeAutopilotTests.cs (authority guards). No scene, prefab, RPC or serialized-field changes were required by this task. Existing unrelated working-tree changes were preserved.

Unity 6000.3.6f1 Test Runner, EditMode filter `BoundaryCpuTests;BoundaryPracticeAutopilotTests`: **14 passed, 0 failed**, results `/tmp/entropy-autopilot-final-tests.xml`. No compilation errors or test exceptions appeared in that run. Focused `git diff --check` passed.

Live Editor checks: random three-ability matches launched; brain attachment logged; status confirmed active autopilot, owner=true, CPU identity=false, three abilities and enabled main camera. Player-camera screenshots showed combat effects and changed views. Both a loss and a win returned to the menu. F8 disabled an active brain, and toggling again attached a new brain during the same round. Manual movement input was sent during the handoff, but quantitative manual steering and casting were not separately instrumented.

A script reload during an earlier live iteration invalidated PurrNet's runtime state and produced repeated NetworkTransform null exceptions; stop Play Mode before recompiling and start a fresh match. Subsequent fresh rounds ran without those exceptions. Existing Spider collision diagnostics and shader warnings were also present. A full online two-client session, mobile input, dedicated server build and release client build were not tested.

Optional screen recording attempts captured another visible desktop, so they were labeled INVALID_NOT_GAMEPLAY and must not be used as footage. Unity was closed after validation; iPhone Mirroring was not opened.

## Comparing metropolis CPU duels

From a graphical Unity 6000.3.6f1 Editor outside Play mode, choose **Entropy → Practice Autopilot → Run City Duel Series**. To measure an older revision with the same instrumentation, use **Open Baseline Project and Run Series…** and choose the isolated baseline project. Run one series at a time so CPU Practice can bind its local PurrNet port. Each uses Boot, Menu, the normal practice host, ordinary player physics and the authoritative ability handlers.

| Decision seed | Opening | Owned pilot | CPU |
|---|---|---|---|
| 571 | Station concourse, normal spawns | Bullseye, Slice, Base | Charge, Bullseye, Dash |
| 1123 | Opposite gallery levels | Spider, Slice, Repel | Hollow, Attract, Bullseye |
| 8059 | Station and Cyan approach | Grapple, Bullseye, Hollow | Charge, Spider, Base |
| 13331 | Upper Orange span | Teleport, Black Hole, Void | Spider, Repel, Slice |

The harness fixes each loadout, decision seed and opening. After setup both brains play until an actual KO or 120 simulated seconds. The city seed stays fixed across runs. Physics scheduling and presentation timing can still vary. The Editor logs the JSON path and saves Game view captures at spawn and first opponent damage. Actual ability cooldown or charge changes confirm cast acceptance. Damage counts include individual beam and field ticks. A fall counts when a fighter drops below −18 units, beneath the lowest intact gallery. The knockout cause and remaining HP distinguish falling from losing the last Soul Bar.

`python3 tools/compare-city-duels.py BASELINE.json CANDIDATE.json` verifies matching cases and prints damage per second, first contact, closing distance, line of sight, casts, damage sources and outcomes. These are tactical comparisons across four starting situations. On-device frame rate and network latency need separate measurements.
