# Floor duel playtest

![Map of the practice court](../Artifacts/CityDuelPlaytest/transit-court-plan.png)

## How to play the layouts

In Unity 6000.3.6f1, open **Entropy → Practice Autopilot** before entering a match. Choose **Use Transit Court in Practice** for the compact deck or **Use Test Floor in Practice** for the existing skyline with a lower floor. Open **Boot**, enter Play, and choose **Practice → Playground** or **Practice → CPU**. Turn the checked item off at the menu to return to the original city. The switches are local to this Editor session. The timed mechanics below are design proposals.

The skyline test floor sits at Y −16, two units below the lowest megastructure galleries. Its radius is 224. Its outer edge remains open and the city horizon still kills at Y −64. The compact court has a 52 × 36 deck, two ramps up to a three-unit crossing, and three individually breakable cover panels. Its west and east lines mark the two ends of the firing lane.

## Eight matched skyline duels

Two live CPU pilots fought on a local PurrNet host in the graphical Unity Editor. Each of four routes used the same starting positions, kits and decision seeds with and without the floor. The order alternated across pairs. All eight reached a normal result within the 120-second limit. The sight and distance percentages use the combined fight time in each group. The seeds repeat the initial conditions, while frame scheduling and physics contacts can vary.

| Measure | Open skyline | Skyline with floor |
| --- | ---: | ---: |
| Final Soul Bar finishes | 2 of 4 | 4 of 4 |
| Abyss finishes | 2 of 4 | 0 of 4 |
| Median first damage | 2.09 s | 1.99 s |
| Median fight length | 34.01 s | 30.88 s |
| Time with an unobstructed sightline | 28.1% | 39.9% |
| Time within 18 units | 9.9% | 31.6% |
| Credited opponent damage | 550 HP | 750 HP |
| Accepted ability casts | 123 | 155 |

| Route | Open skyline | Skyline with floor |
| --- | --- | --- |
| Station concourse | 28.0 s, Soul Bar | 25.9 s, Soul Bar |
| Split-level gallery | 112.9 s, abyss | 65.3 s, Soul Bar |
| Station to Cyan | 40.0 s, Soul Bar | 32.9 s, Soul Bar |
| Orange span | 6.4 s, abyss, 20 credited damage | 28.9 s, Soul Bar, 135 credited damage |

On the gallery route both health totals stayed unchanged for a continuous 77.5 seconds in the open city. The longest such stretch with the floor was 28.3 seconds. Even with ground underneath, the fighters spent much of that duel on separate levels. In the four floor matches combined, Slice contributed 115 HP and Spider 91 HP, compared with 56 and 45 in the open city. Bullseye remained the largest contributor in both sets. This small sample favors testing a floor, shorter sightlines between routes, and a reason to meet at a predictable place.

[Round tracks, loadouts, damage and results](../Artifacts/CityDuelPlaytest/floor-comparison.json) · [Native Game view on the grounded Cyan approach](../Artifacts/CityDuelPlaytest/floor-trial-cyan-opening.png)

## Compact court results and stopping point

Two CPU duels on the court used the same kits and decision seed. The first landed damage at 2.06 seconds and ended on a Soul Bar at 13.82 seconds. The second landed damage at 2.06 seconds and ended in the abyss at 16.70 seconds after the loser had taken 90 damage. Four corner recovery shelves are a possible next experiment for that fall. The playable version has open corners.

The focused Playground void and retry test passed. All three court scenarios passed in the broader run, including a fighter standing on fractured cover, running up a ramp, and falling off the edge. The owner stopped playtesting before the full suite completed. Its progress log recorded 238 passes and two failures: the CPU win-card test failed a Dash loadout assertion, and the gallery sightline test timed out waiting for Boot to reach Menu. Neither failure was rerun.

[First court duel](../Artifacts/CityDuelPlaytest/transit-court-duel-1.json) · [Second court duel](../Artifacts/CityDuelPlaytest/transit-court-duel-2.json) · [Native court screenshot](../Artifacts/CityDuelPlaytest/transit-court-game-view.png)

## Rules I would try first

Keep the three 45-HP Soul Bars. The first fighter to break the opponent’s final bar wins. Keep a lethal outer edge, give the middle of the arena a permanent floor, and let a shattered kiosk leave a temporary firing lane or a solid step. Someone spiked into the middle should land close enough for either fighter to make the next decision.

**Pulse Court** would add one interaction to a small transit hall. Mark two gates about 32 units apart. Every ten seconds, one gate briefly opens after a two-second warning. Cross its threshold to store one directional shove for three seconds. Your next confirmed attack, or a close running body-check, spends it. The public arrow on the floor shows the shove direction. A charge expires, cannot stack and never scores by itself. The body-check would give a mobility-only loadout a way to fight without a fourth HUD slot. All durations and distances are initial tuning proposals.

For example, the west gate points toward the shutter. You Dash through it. I can see the arrow and retreat into the center, but that gives up the shortest path behind cover. If I stand my ground, you can land Bullseye and send me toward the shutter for the existing 15-damage wall slam. If I expect the shot, I can reflect it with Repel. Either player can use the other gate’s warning to plan a second exchange.

| What the player wants to do | Abilities with a distinct job |
| --- | --- |
| Win a late arrival or get ahead of the runner | Dash and Teleport shorten the approach. Grapple and Base provide a high angle above the expected entrance. |
| Threaten a predictable destination | Black Hole and Charge deny a lane. Bullseye covers the open crossing and punishes a predictable exit. |
| Start or finish a close exchange | Slice contests the threshold. Spider’s last strike puts the defender on the central floor, where a follow-up is possible. |
| Change the available routes | Hollow breaches cover. Attract can commandeer loose pieces, and Repel can turn an incoming projectile back along the attacker’s lane. |
| Turn a successful fight into a retake | Combat charges Void. Its payoff comes from choosing the moment to commit to the next exchange. |

## Other objectives to test separately

| Prototype | Map and win condition | Decision it creates |
| --- | --- | --- |
| Last Train | A floored hall with two stations, an upper shortcut and an exposed lower route. A station opens for two seconds every ten. One second alone on it earns a departure. First to three wins. Ties or empty windows give neither player a point. A knockout or fall ends that life, then the fighter respawns. | Arrive early and announce your position, or wait behind cover and dislodge the rival on the chime. A slow player can win by reading the next station. |
| Echo Duel | A circular floor with two offset pieces of cover. Keep the Soul Bar win. Every six seconds each fighter leaves a visible, damageable echo for one second. An attack can hit a given fighter or their echo only once and echo hits deal capped damage. | Aim at where a faster opponent committed last beat. The runner can draw you toward the echo, then attack during your cooldown. |
| Breach Duel | A low courtyard divided by two breakable walls and a shallow trench with exit ramps. Keep the Soul Bar win. | Leave your cover intact to deny Bullseye an angle, or break it yourself with Hollow to make steps for a Grapple flank. The map records earlier decisions without another meter or timer. |

## Human playtest

First play the compact court with the current three-slot kits and the ordinary Soul Bar rules. Then prototype one timed rule. Swap loadouts and sides between games, including a mobility-heavy kit and a close-range kit. Try it on a phone so aiming and reading the gate compete for the same attention they will need in a match.

Log the lethal cause, the victim’s HP before a fall, first confirmed damage, time both fighters can see each other, and the first hit or escape after a launch. For the gate prototype also count charges won, charges converted into hits and counterattacks landed on a runner. Ask each player to describe their last death and what they could have done differently. If the winner can simply run the same circuit, change the approach or the warning before increasing damage.

## Implementation and reproduction

| Files | Change |
| --- | --- |
| [BoundaryPlayerState.cs](../Assets/Game/Scripts/Boundary/BoundaryPlayerState.cs), [GameManager.cs](../Assets/Game/Scripts/GameRegistry/GameManager.cs), [MenuUIController.cs](../Assets/Game/Scripts/GameRegistry/MenuUIController.cs) | The local PurrNet host resolves a human Playground void fall before waiting-room recovery or normal competitive death handling. A fallen dummy returns to a landing. A human gets zero HP, a local loss card with the cause, a working Playground retry, and a path back to the two Practice choices. |
| [BoundaryDuelSeriesEditor.cs](../Assets/Editor/BoundaryDuelSeriesEditor.cs) | Editor floor switch, paired comparison and collider checks at the center and perimeter. |
| [BoundaryTransitCourtEditor.cs](../Assets/Editor/BoundaryTransitCourtEditor.cs), [BoundarySkyline.cs](../Assets/Game/Scripts/Boundary/BoundarySkyline.cs) | Optional local court, opposing starts and a practice dummy recovery pad on solid ground. The court uses procedural geometry and the project's existing Universal Render Pipeline Lit shader and fracture system. |
| [CityPlaytestRunner.cs](../Assets/Editor/CityPlaytestRunner.cs), [CityPracticeAbilityTests.cs](../Assets/Game/Tests/Editor/CityPracticeAbilityTests.cs), [BoundaryTransitCourtTests.cs](../Assets/Game/Tests/Editor/BoundaryTransitCourtTests.cs) | Native runner commands and host regressions. New court script and test each include a Unity meta file. |

Use **Entropy → Practice Autopilot → Run Floor Comparison** to repeat the eight city matches. Use **Boundary → Playtest → Run Transit Court Tests** for the court and **Run Playground Void Test** for the loss and retry flow. For the latter, enter Playground through the normal menu, fall past the horizon at full health, press Play Again, and fall again. On the second loss, Back should open the Practice choices.

The fix is local to the client hosting Practice. Shipping it to players requires an updated client. The floor and court prototypes are Editor options. This change needs no Linux dedicated-server rebuild, container image, Edgegap update or Firebase deployment.
