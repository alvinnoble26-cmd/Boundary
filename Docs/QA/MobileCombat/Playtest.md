# Mobile combat playtest · 5 December 2026

Unity 6000.3.6f1, graphical PlayMode, Boot → Menu → Game, local PurrNet authority. The touchscreen fixture added an Input System touchscreen and queued finger contacts through the scene’s actual UI input module. The match fixtures used both fighters’ combat brains, normal spawns, ordinary cooldowns and the authoritative score. Ability interaction fixtures staged geometry and positions to reproduce the same shot or collision.

## Playtest scorecard

These are design judgments from the graphical simulator. There was no physical phone session or independent first-time player.

| Category | Score | What earned or cost points |
|---|---:|---|
| Mobile Controls & Touch Ergonomics | 8/10 | Two concurrent contacts moved and aimed independently. Grapple casts on release and the smallest tested action is 8.18 mm across. Thumb reach and touch latency still need hands-on testing. |
| Movement Flow & Map Traversal | 7/10 | Releasing Grapple preserves measured velocity. Actual capsules rode the boost routes, boarded moving coaches and jumped to the roof. Vertical separation can still interrupt pursuit. |
| Combat Feel & Anime Spectacle | 7/10 | The moving Starquake pulled a rival into a 10-damage slash. Dwarf and Jet now signal their final second clearly. Bot footage cannot establish tactile impact. |
| 0–10s Strategic Depth | 8/10 | The wall blocked a straight beam and the 90° lens shot reached the target. The 103 m live tether and timed bus beacon both converted setup into damage. |
| Visual Readability on a 6-inch Screen | 7/10 | The center remained open in the three landscape captures. The final HUD gives each tactical a one-word combat label and keeps full names and descriptions in the loadout. Reading status while moving still needs human testing. |
| Balance & Counterplay | 6/10 | Passive income cannot seal a round alone. Clashes pay 1.5%, both heavy finishers give a full second of final warning, and both tested archetypes engaged promptly. The match sample is too small to establish matchup parity. |
| Overall Fun Factor | 7/10 | Moving-platform setups produced repeatable payoffs. Long breaks between damaging exchanges cost more than the spectacle gave back. |

## Pacing measurements

The playtests timed consecutive server-accepted damage events from the start of the round. Adjacent hits less than one second apart were treated as a continuing exchange and excluded from the downtime average. A damage event can be a crescent, beam tick, trap or melee hit. A sword or reflection award is a separate event. Starting control was the normal 50/50. Endpoints were 100/0 or 0/100 without point injection.

| Match | First damage | Mean quiet interval | Longest quiet interval | Duration | Damage events |
|---|---:|---:|---:|---:|---:|
| Brawler, first verification | 5.21 s | 4.37 s | 23.43 s | 201.98 s | 66 |
| Zoner, first verification | 2.92 s | 5.40 s | 16.28 s | 189.93 s | 148 |
| Brawler, elevated recovery grapple | 2.76 s | 3.96 s | 17.38 s | 207.27 s | 137 |
| Zoner, elevated recovery grapple | 3.13 s | 6.15 s | 19.82 s | 127.18 s | 94 |
| **Brawler, final pursuit changes** | **2.16 s** | **4.89 s** | **14.78 s** | **191.08 s** | **88** |
| **Zoner, final pursuit changes** | **4.19 s** | **4.94 s** | **18.81 s** | **193.60 s** | **256** |

In the final pair, the brawler received the first actual clash award at 23.57 s, with three awards overall. The zoner received the first at 5.07 s, with nine awards overall. Cyan won the brawler matchup and Orange won the zoner matchup. The maximum intervals improved in both after the pursuit changes, and both still exceeded eight seconds. [Final brawler and touch run](brawler-pursuit.xml) · [Final zoner and HUD run](zoner-pursuit.xml)

In the elevated-grapple pair, the first awarded brawler clash occurred at 17.50 s, with three awards in total. The zoner match ended without a clash award. Both opened with hostile damage inside four seconds. Cyan won the brawler matchup and Orange won the zoner matchup. All six recorded rounds fell within the two-to-four-minute window. The recovery change improved the longest brawler gap in this sample. The zoner's longest gap grew, so an eight-second ceiling remains unverified and was exceeded in every measured match. [Brawler retest](brawler-catch.xml) · [Zoner retest](zoner-catch.xml)

In the brawler's longest gap the fighters were 100.0 m apart at 150 s, with one at Y −47.56 m. In the zoner's opening gap they were 65.8 m apart at 15 s. Both exceeded the eight-second limit for the longest damage-free interval. The traces drove a further change to recovery grappling. [First brawler test](brawler.xml) · [First zoner test](zoner.xml) · [Hit timestamps](combat-timeline.csv)

On the final brawler trace, the 14.78 s quiet stretch ran from 37.83 to 52.61 s. The fighters were just 5.1 m apart at 45 s, on different elevations. In the final zoner match, the 18.81 s gap ran from 73.65 to 92.46 s. At 75 s the fighters were 76.1 m apart, and by 90 s they were 12.3 m apart. These are damage-free intervals. The trace cannot establish that every second was spent disengaged. The replay data does establish that first contact and average downtime met their targets in all six rounds.

## Three most frustrating moments and balance audit

1. **Impatient first-timer** — A press launched Grapple before the same thumb could aim. The old saved controls also overlapped. The fix moved the cast to release, preserved drag motion and gave each action a separate safe-area target.
2. **Ranked grinder** — One uncontested pillar could close a round, and eight clash awards could yield 40 points in 45.80 s. The territory and clash changes below removed the passive finish and cut that eight-clash payout to 12 points. This was the strongest repeatable strategy found.
3. **Anime hype seeker** — White Dwarf advertised a 2 m danger zone before striking at least 18 m out. Matching the warning to the blast radius and giving the final second its own ring made the danger legible. Grapple was the clumsiest touch action, and the separate two-finger regression verifies its revised controls.

## Phone evidence

| Landscape viewport | Simulated insets, pixels (left, bottom, right, top) | Smallest combat or jump target on a six-inch diagonal |
|---|---|---|
| [19.5:9, 1950 × 900](mobile-hud-1950.png) | 84, 28, 84, 0 | 8.35 mm |
| [20:9, 2000 × 900](mobile-hud-2000.png) | 84, 28, 84, 0 | 8.18 mm |
| [16:9, 1600 × 900](mobile-hud-1600.png) | 84, 28, 84, 0 | 9.77 mm |

A separate 2000 × 900 touch-input run tapped a well, held for 0.40 s to snap it, tapped North, South and Surge, held for a Wormhole anchor, dashed over 3 m and tapped to return within 2 m of the anchor. All actions passed through the actual owner HUD. The fixture set a repeatable starting camera pitch. [Touch reactivations](phone-reactivation.xml)

The test checked all seven rectangles for full containment and pairwise overlap. It pressed the movement stick with one finger, dragged Grapple with a second finger, checked that the owner camera rotated, released both fingers, then tapped Slice and observed the server-confirmed cooldown. It selected three cards, tapped CPU, and tapped Play Again on the result screen. The fixture supplied the result for the button test. A separate CPU match reached the result naturally in 159.03 seconds and started a fresh round at 50/50. [Menu](mobile-main-menu.png) · [Loadout](mobile-loadout-notch.png) · [Result](mobile-result.png) · [Natural rematch](natural-rematch.xml)

## Reproductions and fixes

| Finding | Change | Evidence |
|---|---|---|
| Grapple activated before the right thumb could drag. A release could also discard pending look motion. | Touch-down arms Grapple and exposes its valid-target reticle. Release casts at the chosen point. The look surface tracks its initiating pointer and accumulates deltas until the camera consumes them. | Real two-contact movement and camera rotation at all three resolutions. Separate physics fixture verified grapple acceleration and momentum on release. |
| In a saved standard layout, tactical slot 3 intersected the new base row. The earlier bounds-only screenshot check missed it. | Right-side combat rows use the safe area. The game recognizes the old four default anchors in memory and preserves deliberate custom positions. The safe-area fitter reacts to changes in the simulated inset. | All seven targets cleared the overlap and 7 mm tests. The project’s saved layout schema stayed intact. |
| A phone view showed keyboard hints, an unlabelled jump glyph, and an old loadout tip under the new roster. Small influence changes could repeatedly show a milestone around 50/50. | Touchscreen presence selects touch hints. Added a Jump caption, removed the obsolete loadout text in the coliseum and enlarged the territory figures. Milestone announcements use 25% and 75% thresholds with a reset margin. | Captures show the owner HUD, fourteen distinct selectable tacticals, and the base kit. White Dwarf is the evolved Charge slot. |
| An uncontested pillar could take control from 50% to victory in 50 seconds. In a recorded ranged duel, eight clashes gave 40 percentage points and ended the round at 45.80 s. | Pillar income changed from 1%/s to 0.25%/s per uncontested pillar. A clash now pays 1.5% and a central knock-in still pays 15%. The leading side needs hostile contact within eight seconds to seal passive income. Otherwise control holds at 99%, announces a clash and recalls distant fighters after three seconds. | A passive outer capture stopped at 99%. Two distant fighters returned 12.68 m apart. A server-accepted hit resolved the round. |
| A late reversal could erase almost an entire round of earned territory. In the first overtime revision, the two sides could cancel each other’s hits indefinitely. | Overtime retains territory. Beginning at 190 s the first confirmed hit of a three-second exchange claims 25%, increasing to 50% at 215 s and 75% at 230 s. A simultaneous exchange can credit both sides, once per side per tick. The HUD shows the current claim value. | An instrumented earlier ranged run still had no winner at 270 s. The focused exchange test checks repeated hits, the reply inside the lockout, and the next available claim. |
| The melee brain and rival could spend long stretches on separate routes. A distant knockout returned a fighter to the original crossing even if a supported re-entry near the duel was available. | Bots pursue the opponent after four seconds without contact, finish captures they are standing on, distinguish ranged spacing, lead their crescent and aim targeted fields at a visible opponent away from a pillar. Respawn checks eight nearby approaches 23 m from the rival for ground, clearance and line of sight before using the original crossing. | Server traces record positions, actual damage timestamps and terminal control for natural matches. |
| White Dwarf displayed a 2 m perimeter for a blast reaching at least 18 m. Jet and Dwarf repeated the same visual pulse into impact. | Dwarf shows the replicated siphon radius. The final second brightens and widens the perimeter and contracts a second ring. Jet transitions its overhead spiral to the ground warning. Existing six- and ten-second setup timers are intact. Static ring coordinates are cached. | Both final warnings were measured 1.00 s before impact. Dwarf damage and lifetime, Jet damage through a second floor, and effect cleanup passed. |

A moving-bus pole and a destructible atrium-glass pole formed a measured 103.0 m tether. Its surge dealt 22 damage. The eight-second bus beacon pulled the rival into a 10-damage Slice. A separate beam test blocked the direct shot with a solid wall and observed a 90.0° turn after 14.7 m, then damage on an 18.0 m second leg. Dark Matter, lane interception, domain thresholds, mirrored shots, orb consumption and Wormhole recall ran in the same graphical test environment. [Combat and touch tests](combat-and-touch.xml)

## Follow-up review

Gemini issued **STOP for release sign-off**. It identified pursuit gaps, small matchup samples, two-line tactical labels and missing physical-device and live-server evidence. The follow-up changed CPU pursuit to intercept a distant rival's incoming coach at its berth, to hold a supported cross-floor firing lane when the fighter can attack, and to choose an elevated grapple anchor only when it closes substantially on the rival. Ability buttons now use short combat labels such as “Parry” and “Lens”. The loadout keeps the full names. Only the macOS Unity playback module is installed, and the paired iPhone is unreachable. The Gemini conversation returned STOP on the four-match evidence. Its browser session disappeared before the final six-match update could be delivered. There is no approval for this revision. Ego Lite also reported an available browser update.

## Editor frame timings

Four-second graphical Unity Editor samples at 2000 × 900 measured the PlayMode frame interval. Idle produced 1,965 samples at 1.86 ms median, 2.79 ms p95 and 13.26 ms maximum. Six armed fields produced 1,634 samples at 2.36 ms median, 3.33 ms p95 and 9.13 ms maximum. These short desktop samples measure the Editor loop. On-device GPU cost, presentation latency and sustained thermals remain unmeasured. [Frame profile](frame-profile.xml)

## Continuous traversal and final touch retest

One fighter took a ground Dash into a live Grapple, detached at 130.00 m/s, followed a middle-ring rail, descended to an inner jump pad, linked a second rail, boarded the orbital coach and landed a Slice on a rival aboard. The 70.32 s course included waiting for transit. The fixture placed the fighter once at the start and staged the rival for the final slash. Steering at intersections uses counter-input to brake, and the pedestrian route passes inside the next automatic pad's pickup radius. [Continuous route and touch retest](final-phone-chain.xml) · [Six other routes and the bent beam](routes.xml)

Two further visual corrections came from reading the screenshots. The menu now refreshes its base action names when opened with touch input. Tactical controls and Jump now use a plain dark backing, removing old pictograms behind the new icons. The retest checked the visible Grapple label, the seven hit regions and the touch-to-rematch flow. CPU grapple selection now checks for a reachable surface above its current deck when chasing a higher opponent. The cast still goes through the normal range, collision and cooldown checks.

## Verification and release scope

The defended-district test ran for 180.66 seconds. Both sides captured, the CPU travelled 138.94 m from its start and the observed kit registered 85 field casts or placements. Eight combat and UI regression scenarios also passed after the control art change. [Defended district](defended-phone.xml) · [Eight regressions](presentation-confirm.xml)

Across the measured matches there were zero C# errors, unhandled managed exceptions or gameplay Console errors. One additional Editor run of the field touch test emitted three Unity Package Manager Asset Store sign-in errors and still passed. This was an Editor service failure. A second run stopped when Unity Test Runner observed an Asset Store sign-in error during setup. A diagnostic attempt with the package manager disabled crashed the disposable Editor before PlayMode. Neither counts as a passing test. A fresh graphical Editor then reran the same touch test with the normal package manager enabled. It passed with zero gameplay or Editor Console errors. [Clean retest](phone-reactivation-final.xml)

The scene-reference check examined Boot, Menu, Game and 28 dependent prefabs. Two macOS Development players agreed on the pillar owner, round epoch, four moving attachment positions, eight field types, terminal result and guest disconnect. The transport test also disconnected and rejoined the guest mid-match. [EditMode results](editmode.xml) · [Two-client log](two-client.txt)

Gameplay and presentation files touched in this pass are `AbilityCooldownButton`, `ColiseumLoadoutMenu`, `PlayerAbilities`, `PlayerAbilities.ColiseumKit`, `PlayerAbilities.CosmicFields`, `TouchLookHandler`, `SafeAreaFilter`, `ControlLayoutSettings`, `CosmicFieldVisual`, `BoundaryCpuController`, `BoundaryHUD.Overthrow`, `BoundaryMatchController.Overthrow`, `BoundaryPlayerState` and `DomainOverthrowRules`. The local network smoke check is in `MetroLoopbackSmoke`. The changed fixtures are `ColiseumPlayScenarios`, `ColiseumOverthrowScenarios`, `ColiseumInteractionScenarios`, `CosmicCombatScenarios`, `ColiseumMobilityScenarios` and `ColiseumPlayModeTests`. This directory holds the captures, event timelines and condensed Unity results. [Runtime excerpts and error counts](runtime.txt)

To reproduce in the Unity Test Runner, run the PlayMode fixture `ColiseumPlayModeTests`. The phone controls and results flow are in `PhoneTouchAndSafeAreas`. The natural matchups are `MobileBrawlerRound` and `MobileZonerRound`. For device confirmation, open the city-enabled client in landscape, hold the stick, drag Grapple with the other thumb, chain into Slice, then finish a CPU round and tap Play Again. Physical touch latency, perceived glare, sustained GPU performance and thermal throttling require a connected phone. Xcode reported the paired iPhone 17 unavailable.

The gameplay change requires matching city-enabled mobile clients and a rebuilt Linux dedicated server for online release. Shipping that server requires a new container image and an Edgegap version update. These changes require no Firebase deployment. No production release, Firebase change, Edgegap change or source commit was made.
