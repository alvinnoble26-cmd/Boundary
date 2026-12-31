# The Ascent • local implementation and release checklist

## Find Match trophies

Only eligible Find Match 1v1 games can add trophies in Dyson or Rift Rings. A win earns 10 and a loss earns 3 up to 50,000, including the existing server-assigned Find Match CPU. Host and Join by code give both players zero trophies and cannot advance the Road. Their other rewards, daily and pair limits, and win records keep their existing rules. Practice and 2v2 stay unranked.

The authenticated allocator records the source in the server-only Ascent allocation. Only the public search path can set `ascentFindMatch` to true. The result function reads that value inside its settlement transaction and ignores any such claim in the request. New ledger entries carry the same marker for offline review. The marker is optional for older receipts. Existing balances, clients, seat credentials, request payloads, response requirements and game servers need no migration.

For release, update `teamMatch` first, drain older allocations, then update `ascentResult`. Unmarked in-flight results get zero trophies if they reach the new handler. Already settled results never pay again. Roll back both functions together if necessary, preserving the ledger. No production changes are part of the local tests.

## Opening recovery and shop pricing

The client uses the existing version-one requests. It checks the same account for a saved receipt after a failed reply before retrying the original claim ID. A legacy wallet can still settle a former fixed grant. The client presents that exact credit as an opening without sending an acknowledgement for a nonexistent receipt. Only the matching wallet can process the 19 newer milestones. The wallet remains authoritative for all rewards.

The 45 priced cosmetics cost 50% more Shards. Free items, capsule odds and payouts, Apple products and balances keep their prior values. Bundles sum only the unowned items. Checkout rejects stale quotes without debiting either balance. The offline audit accepts historical receipts. No schema or save migration is required. Ship the matching Firebase catalogs and client together. Older menus still submit their displayed prices and cannot buy at those stale quotes. Roll back both catalogs and the client together, preserving receipts.

## Trophy Road capsule levels

The Unity and Firebase catalogs share five capsule levels. Each Road capsule carries a dot count that guarantees its starting tier and minimum Shards. The server chooses the outcome once. A higher roll upgrades the opening. The new Road has 122 milestones, including 113 capsules and all previous cosmetic rewards. The 44 direct Shard rewards became capsules with the same IDs. Five extra openings come before 1,000 trophies and fourteen more fill the halfway points from 1,500 to 14,500.

| Dots | Capsule | Guaranteed Shards | Ion | Prism | Nova | Eclipse | Supernova |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | Ion | 10 | 55% | 27% | 12% | 5% | 1% |
| 2 | Prism | 20 | — | 82% | 12% | 5% | 1% |
| 3 | Nova | 50 | — | — | 94% | 5% | 1% |
| 4 | Eclipse | 125 | — | — | — | 90% | 10% |
| 5 | Supernova | 500 | — | — | — | — | 100% |

The first capsule at 5 trophies starts at Nova. There are 12 openings through 1,000 trophies and one every 250 from 1,000 to 15,000 inclusive, for a total of 68 through 15,000. Every 5,000 through 45,000 starts at Eclipse, as does 1,000. After Turtle at 20,000, all capsules have two or more dots. The last milestone guarantees a five-dot Supernova alongside Solmolt and the Sector 50 badge.

The Road contains 28 Ion, 45 Prism, 29 Nova, 10 Eclipse and one Supernova starting tiers. Minimum payout is 4,380 Shards, down from 4,925. Mean payout is 6,116.70, previously 6,116.75. The early portion pays fewer Shards on average. The first 1,000 trophies average 554.35 instead of 1,028.15. More openings accelerate the existing free-pick counter and give more opportunities for bonus cosmetics. A player starting with zero gameplay capsules can earn 11 picks through the Road alone, previously five. The 12-design and ownership limits still apply.

Existing requests, receipt shapes, tier indices, wallet fields and owned IDs stay unchanged. Claimed milestones never pay again. Old pending openings keep their credited result, including rolls below a newer minimum. Existing manual accounts can collect newly inserted milestones below their trophy total. Older clients with automatic settlement receive the same rolls in the normal capsule inbox. The first adoption of manual claims still marks crossed automatic rewards as settled. Release the updated `ascentAccount` and `ascentResult` together before the matching client. Older menus can show obsolete odds or labels, so verify mixed versions before rollout. Preserve both catalogs on rollback and keep all claim IDs and credits.

## Third-match capsule

Each UTC day, the third eligible 1v1 gives one bonus capsule, win or lose. Its Shard payout is capped at 100. The first two bonuses remain 20 and 10. The cap applies only to the match capsule, even when the same match also unlocks a Trophy Road capsule. The match draw pays 10 (55%), 20 (27%), 50 (12%) or 100 (6%), averaging 22.90 Shards. The tier, swipe count, bonus cosmetics and free-pick progress keep their usual rules. With 20 eligible wins and the free shop daily, repeatable rewards total at most 350 Shards per UTC day, excluding Road and goal rewards.

The server applies the limit before saving the wallet, inbox and match receipt. Existing clients already display the credited amount. The receipt shape, stored IDs and network messages stay unchanged. Old openings retain their original payouts. The reward change requires the matching `ascentResult` function. The wallet explanation ships with the client.

## Daily shop capsule

The shop uses the existing version-one read, collect and opened requests. A manual Road client can claim the ID in the optional dailyGift response. The server derives that ID and the reset from UTC. The existing wallet ledger holds one daily receipt per account and date. The existing capsule inbox retains the animation until Done, even across midnight. Old clients can ignore dailyGift and acknowledge the normal inbox ID. A wallet without the new field never offers a local payout. Rolling back the account function preserves earned balances, outstanding capsules and their original receipts.

The daily shop capsule pays a uniformly random integer from 10 through 40 earned Shards, averaging 25 per claim or 750 over 30 claims. It has no purchase cost, play requirement, bonus cosmetics or free-pick credit. The daily capsule leaves duel bonuses, Trophy Road odds and paid balances unchanged. Only the account function and a new client are needed for a future rollout.

## Capsule overhaul compatibility

The optional wallet field `recent` contains up to 18 cosmetic IDs. Only the server appends to it. Replays never call collect, buy, open or equip. The current client has no Collections tab or set checkout. The server still accepts `bundle` from compatible older clients. Each transaction checks ownership and the quoted total, spends earned Shards before paid lots and records one receipt per missing item.

Singularity is the presentation at 50,000 trophies. It pays the existing high-tier draw. Fragments visualize the same confirmed payout. The free Road shortcut still requires a separate manual claim. Goals and bonus crests retain their prior odds.

### Local capsule and shop update

| Ideas | What to try in the client |
| --- | --- |
| 1–8 | Open an earned capsule. The blue seal conceals a fixed result. Follow the arrows with a finger, mouse or arrow keys. The sensor tracks the gesture, the rotor unlocks and the shell opens in three to five steps. Multiple confirmed prizes split into individual reveals. |
| 9–13 | Listen for the motor, charge, impact, tier voice, prize cue and wallet ticks. Navigation uses the Play button sound. The music dips before the 150 ms pause in the opening. |
| 14–19 | Watch a silhouette resolve into a character entrance. Inspect the cosmetic animation, the Shard flight and the final summary. Equip on Finish waits for the opened receipt. Leaving before Done keeps the same opening available. |
| 20–25 | Swipe from Featured to Daily, claim the free capsule and finish its three swipes. Check the credited amount and countdown, then swipe to Skins. The daily receipt follows the signed-in account across devices. |
| 26–30 | Drag to rotate a character and toggle Features to inspect the design, signature detail and default victory. Check the confirmation total, animated pack art and purchase celebration. Store availability and regional quotes still come from the wallet and StoreKit. |
| 31–35 | Check the contracting boundary, distortion, floor cracks, camera and impact feedback. iPhone feedback uses the native haptic bridge. |
| 36–40 | Complete a collection, open a milestone, compare chapter seals and use Locker → History. The gallery falls back to owned items until it has a history. Turn off Screen Shake to reduce motion. Screen Flashes also gates bursts. |

The Collections tab and set purchase controls have been removed. Existing ownership is preserved. Skins supply the full character model. Tints recolor Beard and replace the active skin. Trails, emotes and banners retain their own slots.

An ordinary one-dot capsule averages 28.15 Shards. The capped third-match capsule averages 22.90.

The client uses the existing wallet contract for normal purchases. For a future rollout, update `ascentAccount` for the daily capsule and recent purchases and `ascentResult` for match-earned history, then validate the new client on device. No dedicated-server, container or Edgegap update is needed for this change.


## Manual Trophy Road collection

Clients send the additive `manualRoad` flag with account requests. On adoption, existing paid-out milestones are recorded as claimed. On subsequent duels the server credits match and daily rewards as before and unlocks the ability to collect each reached milestone individually. Older accounts that have never adopted manual collection still follow automatic settlement. After adoption, switching devices or using an older client cannot change the account back. An older client may show a reached milestone as collected and needs an update to claim it. Deploy the compatible wallet before distributing the client. Use the matching settlement logic before activating rewarded matches.

The server accepts one catalog ID per `collect` request and checks the authenticated wallet's trophy count. The wallet's `roadClaims`, balances, owned items, optional `roadReveals`, skin records and deterministic ledger receipt are written together. Retries return the same state. Daily and historical capsule receipts remain available individually in Locker. A Road capsule can resume from its own milestone until acknowledged. No client request can clear claim history, choose a reward amount or reroll a capsule.

For a private sandbox test, configure the wallet with the Sandbox Apple environment, the existing App ID secret and sales enabled. Only the designated server-side sandbox tester using the new client receives sandbox offers. Use an internal test distribution and linked account. Never enable Production for this test. Preserve existing paid lots and Apple records. No new Firestore client permissions, gameplay protocol, server image or Edgegap update is required for the claim endpoint.

## Locker, goals and crests in build 34

The Locker groups owned items into 13 categories and an All view. Free Picks opens a selection of unowned insignias, frames and pennants. Select Reward spends one pick and zero Shards. A pick accrues every ten credited free capsules until all twelve designs are owned or covered by available picks. Opening a saved receipt never increases the count again.

For manual accounts, the wallet accepts the same single-item collect request for a completed goal. It verifies the corresponding mastery counter, records the goal ID separately in `goalClaims`, and grants one ordinary capsule. A player can resume its opening from Goals. The existing mastery IDs remain wearable crests. Owning a crest never counts as finishing a goal. Legacy accounts retain their previous settlement behavior until adoption. The wallet alone cannot record new ranked results. The matching trusted result service must also be live before advertising ranked earnings.

Road 250 includes Ignition and Road 1,000 includes Ringkeeper. Each gameplay capsule independently rolls a 10% chance for a uniformly selected unowned crest, including Retriever, which is exclusive to capsules. Once all three are owned there is no replacement payout. This adds zero Shards to the capsule distribution. The three one-time goal capsules together add an expected 84.45 Shards. A duplicate guaranteed crest grants no currency and leaves other milestone rewards intact.

## Duel opening and presentation

The optional wallet fields `trail`, `emote`, `banner` and `feature` keep one owned item in each slot. The existing `equipped` string remains the most recently selected active reward for older clients. Missing slots are inferred from that legacy field. A version-one equip request updates the matching slot, and newer clients can clear a specific item with `unequip`. All changes are validated against server inventory. The existing `ASCENT_LOOKS` still carries one reward per seat. A second optional private roster `ASCENT_LOADOUTS` supplies all slots to updated servers, comma-separated by seat and pipe-separated within a seat. The existing buffered skin RPC keeps its string signature and original character prefix. An old client seeing multiple suffixes still renders the base character and ignores unknown flair. Older servers ignore the extra roster. Roll the server and clients out before the provisioner. Roll back the provisioner first and retain saved slots on rollback.

For a fresh two-player game the client and the dedicated server use the existing paused start gate for four seconds. An active round snapshot takes priority so a reconnect or a server running the shorter gate can immediately return to play. The playground, tutorial and team intro timing stay unchanged. No gameplay RPC or phase enum changes. Ship matching clients and a Linux server image for consistent online timing. The existing deployment remains unchanged until approved.

## Historical verification of the 50-capsule update

Unity 6000.3.6f1 ran in an isolated Mac project with live sign-in suppressed. The rendered duel used a local player fixture and a CPU. The screenshots show that fixture.

| Check | Result |
| --- | --- |
| EditMode `AscentTests`, `AscentLooksUseSignedSeatsAndOnlyConfirmedLocalPracticeInventory` and `OriginalSkinsRequireTheExactAuthenticatedSeatEntitlement` | 20 passed. Includes Road thresholds and authenticated seat selection. |
| PlayMode `AscentPlayTests`, `AscentGalleryTests` and `DuelShowsEquippedFlairBeforePlay` | 9 passed. Both named portraits stayed up for 4.009 seconds. Wave appeared at entry and after a knockout. Both Ion ribbons emitted, and the first-person streaks left input accessible. |
| Firestore emulator on port 18183, `node --test functions/ascent.test.cjs` | 25 passed, including simultaneous selections, rejected unowned items, retries and the five high-tier draws. |
| `node functions/ascent-unity.cjs` with the same emulator | 5,000 simulated wins over 500 days reached all 103 milestones. Unity replayed the responses, including 50 Road and 500 daily capsules. |
| `node functions/ascent-sim.cjs` and a byte comparison of the Unity and server catalogs | The simulation results appear below. Both catalogs match. |

The changes cover AscentAppearance, AscentMark, AscentClient, both AscentPanel partials, SkinShopUI, BoundaryHUD.Duel, GameManager, PlayerAbilities and ColiseumAdmission. The two Ascent catalogs, ascent.js, coliseum-routing.js, the audit and simulation scripts and the focused Unity and backend tests changed with them.

For a device check, equip Ion, Wave and Skyline in The Ascent → Locker. Restart, confirm all three, then enter a duel. Check both names, the four-second pause, movement with reduced motion on and off, a knockout and a fall. In a two-client staging match, swap roles, check the other fighter's overhead reaction and ribbons, then rematch and reconnect. Verify a shared skin and capsule threshold at 20,000 and ensure a retry grants neither reward twice.

An iPhone and a hosted two-client match were unavailable for this run. A matched rollout needs the client, a Linux dedicated-server build, a new container for Edgegap v23 and the Firebase handlers `ascentAccount`, `provisionTeamMatch` and `ascentResult`. The local checks do not authorize a deployment.

## Build 31 compatibility and rollout

An owner-authorized QA grant uses a create-only server transaction for a new wallet. It records a separate `ownerGrant` ledger entry, leaves paid currency, Apple receipts, daily limits and match records alone, and uses the standard pending capsule format. There is no grant action in the app or public API. The target starting balance includes the already credited capsule and milestone amounts. Opening a pending capsule acknowledges its display only. Existing clients read these records without a version change.

The 1.17 client keeps v23, version-one checkout, the existing skin identifiers and signed duel callback. Earlier clients ignore the optional account field `storeState`. Only the new public 1v1 search requests a hosted CPU. Its private, short-lived server reservation adds `rankedCpu`, `cpuName` and `cpuTrophies`. The assignment exposes the CPU flag and name index, never the rank input or callback key. No new player save fields, PurrNet RPC, client database permissions, v21 or v22 changes are required. Legacy searches retain their old timeout. Existing ownership, purchase restoration, historic ledger entries and pending capsule rewards remain valid. Stale Shard quotes cannot debit the wallet.

Ship the matched Linux image, provisioner and result handler before enabling rewarded reservations on v23. Keep the previous image for rollback. Disable new rewarded allocations and drain callbacks before reverting the image. Keep the wallet, refund and receipt handlers active for outstanding purchases. An iOS upload does not deploy the backend. The December 25 account rollout published the wallet endpoint only among the three Ascent endpoints. Match settlement, refunds and paid Shard pack sales remain off. The wallet returns up to 24 pending reveals per response. A full page displays as 24+ and refills as players open capsules.

## 50,000-trophy update and compatibility

The [gameplay and Ascent test report](QA/EntropyZero-2026-12-25/Feature-implementation.md) covers the updated catalog, rendered multiplayer checks, bot benchmarks and release requirements.

This update supersedes the original budget and gallery checks below. It keeps earlier fixed reward IDs, inventory, purchases, restores, signed roster assignments and v21/v22 routes. The v23 result adds an optional two-seat recovery mask from the dedicated server. Older callbacks count wins only. No gameplay RPC changes are needed for these grants. Clients retain the existing integer `drops`, `remaining`, `choices` and version-one requests. New clients read `capsules`, `pending` and `mastery`. The new `opened` request acknowledges an already credited receipt and has no authority over its outcome.

On first account access or settlement, preserve any trophy excess over 50,000 separately for reconciliation and grant earned milestone skins and new sector badges once. Previously earned receipts keep their actual values. Newly inserted random nodes and mastery begin prospectively, since older matches contain no reliable recovery evidence. A prior reveal can still be opened once. Neither client-reported values nor practice, team, interrupted or ineligible results can grant progress.

New clients offer Turtle at 20,000 and Solmolt at 50,000. Both are also available early through Shards or a localized Apple offer. Restores remain supported. A verified Apple refund must preserve independently earned ownership. The existing Firestore player skin documents are mirrored in the same transaction as an earned unlock and remain the original selection authority.

Each new v23 allocation adds a hidden `BOUNDARY_SKINS` roster. The allocator includes only known, owned skin IDs for each signed seat. The server checks the requested original against the corresponding allowlist before appending the existing `ASCENT_LOOKS` suffix. A missing roster on older allocations keeps their existing behavior. A present, malformed roster fails closed to Beard. This change preserves RPC signatures, allows local practice and does not change v21 or v22.

Appearance and settlement are independent. The allocator supplies verified `ASCENT_LOOKS` for both v23 team sizes, including matches with rewards switched off. Each CPU seat gets an empty value. Only eligible two-seat duels receive settlement credentials. Local practice reads the current owner's confirmed in-memory Ascent inventory, with no remote request or grant. Missing, switched or unverified inventory falls back to the original skin alone.

For rollout, stage the additive backend before the matching server and client. Keep the sales and reward flags unchanged until hosted QA. Roll back by pausing new rewarded allocations, draining callbacks and reverting the candidate UI. Preserve wallet documents, private capsule records, ledgers and original ownership. Keep the additive reward and refund readers in place while reconciling any open receipts. Never reroll a receipt or replay settlement from the client.

## Changes and authority

| Tasks | Implementation | Remaining checks |
| --- | --- | --- |
| A01–A04 | BoundaryMatchController and its Ascent, Overthrow and Rift partials record participation from PlayerMovementCityInput and PlayerAbilities. ColiseumAdmission binds the signed side to a credential. team-match.js and coliseum-routing.js reserve the roster and pass a per-allocation secret. functions/index.js and ascent.js handle settlement. | Validate the hosted server callback, real disconnects and the allocation lifetime in staging. |
| A05–A07 | The two Ascent.json catalogs, AscentClient and AscentPanel provide 122 milestones and 18 chapters. SkinPreview3D displays finishes. | Check device scrolling and safe areas. |
| A08–A12 | The server holds earned and paid balances, purchase lots, daily counters, ownership, one featured reward and independent trail, emote and banner slots. The shop lives inside The Ascent. SkinShopUI handles switching back to existing skins. AscentAppearance and ArenaVictoryPose handle visual changes. | Check first-person visibility and device performance on low-end hardware. |
| A13–A15 | SkinPurchaseManager supports gated consumables, localized prices, account tokens and pending transactions. The backend checks Apple signatures, product, environment, quantity, account and globally unique transaction ID. Refunds remove unused paid units and flag spent units for review. | App Store configuration, signed sandbox transactions, notification delivery, refund review and release approval remain open. |
| A16–A20 | Each free draw rolls an independent tier and bonus skin. The server credits both before the swipe animation. A private queue holds unacknowledged receipts. One selection accrues per ten draws while designs remain to claim. | Verify sound, motion and interruption on device. Author four new choices per month if the content schedule is approved. |
| A21–A23 | EZLayouts installs the menu panel, MenuUIController displays result receipts, GameManager clears practice state, and ColiseumMatchSearch and FirebaseLobbyManager accept optional assignment fields. The daily summary and next cosmetic share the top-right menu entry. | Check Boot → Menu → Game → Menu with two real accounts, including guest linking. |
| A24–A30 | ascent-sim.cjs models time to purchase. ascent-audit.cjs checks exported balances. Tests cover the yearly budget, privacy and transaction invariants. | Free pilot, abuse review, production capacity, physical QA, sandbox and staged rollout remain open. |

The current queue protocol and RPC signatures remain intact. Existing clients ignore optional assignment fields. An equipped appearance can append an allocator-selected suffix to the existing skin string. Older renderers may fall back to the default fighter. Test this combination before activation. Legacy stats, skins and older lobby routes retain their writers. The economy starts at zero and never reads client-reported results.

Only server code reads or writes ascentPlayers, its days, ledger, capsules and unlocks subcollections, ascentPairs and ascentOrders. Default-deny rules protect these and the queue. Each allocation has a fresh ID and one final result. A rewarded duel requires two distinct human seats or a server-reserved human and CPU pair. A rematch must receive a new allocation. The private deployment key authenticates the callback. Keep it out of logs, client replies and exports. The trusted server retries the same payload up to six times. The backend checks the allocation deadline and a two-minute freshness window. Human accounts, daily counters, applicable pair usage, grants and receipts commit together. The client only polls for a bounded interval after the match.

A process exit before delivery or prolonged service outage can lose an unconfirmed result. There is no durable outbound queue. Preserve server-side evidence and reconcile interrupted matches before release. A disconnect without a scored result can leave a pending label. Never issue credits from a client report.

## Cosmetic presentation

The Locker holds 83 equipable rewards and the character skins a player owns. An equipped banner appears in the Ascent header and on the four-second pre-match nameplate. A trail, emote and banner can be worn together with one featured reward such as a tint or pose. Equipping a reward leaves combat and matchmaking unchanged. The authenticated server roster supplies verified equipped IDs for 1v1 and 2v2, including mixed human and CPU rosters.

- AscentSuit and AscentEnamel build three vertex-painted mesh groups for Nova, Ember and legacy looks. The preview, arena fighter and raised victory stage share this geometry.
- The equipped reaction appears on the duel card, at entry and when the rival is knocked out. Falls do not trigger a reaction. In team play, the nearest opposing fighter reacts. The owner sees a first-person callout. Other players see the emote above the fighter. Movement leaves a world-space ribbon and shows matching speed lines at the edges of the owner’s screen when motion is enabled. Pulse appears at the defeated fighter. Both use the existing replicated respawn transition. Players need no manual in-match emote input. Trails clear during respawn.
- The winner's cinematic plays the equipped Nova, Solar, Tidal or Orbit pose using the same curve as the preview. The first three poses are in Trails + Poses. Orbit unlocks at 500 trophies.
- Goals shows server-confirmed progress toward three capsules for three Dyson wins, three Rift wins and five successful Star grapples in separate Dyson duels. Each crest has its own winged medal and objective symbol. Track a goal to select it automatically when opening Goals. Stop Tracking and Reset Goal change only the preferred display, stored locally under a per-profile key. The account keeps all three counters and earned cosmetics. Practice and team play give no career progress.

## Shop and capsules

Each of these Shop categories links to its free starter on Trophy Road or in the Locker if already collected. Shop prices are per item.

| Cosmetic | Free starter | Trophy threshold | Other designs in the Shop |
| --- | --- | ---: | ---: |
| Icon | Signal | 20 | 150 Shards |
| Tint | Slate | 50 | 750 Shards |
| Trail | Ion | 100 | 1,500 Shards |
| Emote | Wave | 150 | 300 Shards |
| Banner | Skyline | 200 | 450 Shards |
| Victory pose | Orbit | 500 | 2,250 Shards |

The Ascent button below Play opens Trophy Road. Open Shop to browse skins. Swipe the cards or tap a neighbor to center a skin, then drag its large preview to rotate it. Only the large character preview keeps its camera running. Each dynamic control uses the standard menu click. The music slider controls the persistent soundtrack alone. Capsule, shop and gameplay sounds retain their authored levels. Capsule opening respects the existing motion preference.

| Character | Earn through play | Apple purchase |
| --- | --- | --- |
| Beard | Starter | None |
| Turtle | 2,250 Shards or collect at 20,000 trophies | Direct purchase when offered by Apple |
| Sun Ducker | 7,500 Shards or the gameplay capsule bonus | Direct purchase available |
| Solmolt | 22,500 Shards or collect at 50,000 trophies | Direct purchase when offered by Apple |
| Stripes | 7,500 Shards | Direct purchase when offered by Apple |
| Burponaut | 15,000 Shards | Direct purchase when offered by Apple |
| Flipshred | 22,500 Shards | Direct purchase when offered by Apple |
| Nova | 1,000 Shards | US $0.99 in the Apple sandbox |
| Ember | 1,000 Shards | US $0.99 in the Apple sandbox |

The wallet accepts the former 15,000-Shard quote only on direct purchases of Nova or Ember at the new 1,000-Shard price. It always deducts the server catalog amount. Older builds may still display 15,000 and hide the Shard button below that balance. A matching client update shows the lower price. Past charges and ownership stay unchanged. The price change uses the existing wallet fields and request format.

Build 39 adds the permanent IDs `nova` and `ember`. The Apple products use the prefix `com.alvin.entropy.skin.` followed by the ID. StoreKit supplies the localized amount when a signed-in buyer has insufficient Shards. Both new products require a verified Sandbox transaction. Equipping requires the server-owned entitlement. Existing save keys and RPC signatures are unchanged. Dedicated servers and allocators need the updated catalog before they can recognize the two IDs in multiplayer. Older servers can fall back to Beard.

**Restore Purchases.** On iOS, use Settings → Other Information → Restore Purchases or the skin details screen with the purchasing Apple Account. Only a verified non-consumable Apple skin can be restored. A game unlock, a Shard purchase (including spending paid Shards), or general Locker ownership cannot prove an Apple purchase. The game account retains those unlocks and the unspent Shard balance. A completed Shard pack cannot be credited again. The wallet separately retries unfinished deliveries by transaction ID. An Apple refund preserves any independent game unlock.

The released client and the new client use the same verification URL, request, response and product IDs. Apple records keep the existing `apple_iap` source, product and transaction ID. Gameplay records keep `ascentOwned` and their source. The client requires a matching server reply and Apple record before confirming a skin. Existing signed transactions and legacy Apple app receipts remain supported. A conflicting product type or cancelled receipt cannot establish a valid purchase. No change to game saves, Firestore permissions or multiplayer is required for these checks.

The six suit offers are retired from the gallery and Locker. Earlier receipts and IDs remain readable. The 250 and 1,000 trophy milestones show badges and retain the crest grants and the 1,000 trophy capsule. The wallet excludes retired offers from top-up capacity. The 33 visible cosmetics total 22,950 Shards. The eight priced characters total 79,250 Shards. Together they cost 102,200 Shards before unlocks. Capsule payouts are unchanged.

The two early unlocks are optional. Collecting their milestones still grants the corresponding badge and capsule. Players keep earlier ownership regardless of how they acquired a character. A character can wear a pose, trail or emote. Switching back to a character clears a suit or tint that would hide it. The 33 standard shop cosmetics, including icons and banners, remain obtainable entirely through gameplay. The 12 free picks remain separate.

Tap the Shard balance or Get Shards to see earning rules and fixed packs. A missing account, unavailable balance, unavailable product and busy purchase lead to distinct states. Confirming a pack rechecks account, offer, localized price and current balance before reserving it. The server verifies Apple payment before delivery. Production prices come from StoreKit. No test price is a sales offer.

Press **Open** on a Road capsule, a completed goal, the daily shop capsule or a saved opening. **Collect** is reserved for standalone Road cosmetics. The third eligible daily duel awards a separate free capsule accessible from the result card or Locker. The backend chooses and credits the reward once. Follow the on-screen arrows with a swipe, a mouse drag or the corresponding arrow keys. Dots on the seal show its level. The bars below fill after each valid gesture. A short swipe or a swipe in the wrong direction leaves progress intact. Leaving before the final swipe keeps the receipt available at its original milestone or in the Locker for daily capsules. An acknowledgement only clears the presentation from the pending list.

| Capsule | One-dot draw chance | Road or goal Shards | Third-match Shards | Gestures |
| --- | ---: | ---: | ---: | ---: |
| Ion | 55% | 10 | 10 | 3 |
| Prism | 27% | 20 | 20 | 3 |
| Nova | 12% | 50 | 50 | 4 |
| Eclipse | 5% | 125 | 100 | 4 |
| Supernova | 1% | 500 | 100 | 5 |

Each gameplay draw has a separate 1% chance to award Sun Ducker until owned. Shards always pay. No other character drops from a free capsule. Every ten capsules earns a free choice while rewards remain. Use Pick Reward in the Locker to claim it. Capsules cannot be purchased.

## Economy checks

An eligible Find Match duel awards 10 trophies for a win and 3 for a loss, capped at 50,000. Code rooms award zero trophies to both players. Eligible duels continue to earn other rewards at the cap. The first ten valid duels against each human opponent per UTC day count. Hosted Find Match CPU duels count toward the same Trophy Road and Goals without a human pair cap. The first 20 eligible games per account per UTC day grant 9 base Shards for a win or 5 for a loss. The first three also give 20, 10 and a free draw respectively. Milestones continue after round 20. The Road includes 113 capsules and 35 cosmetics, with Turtle and Solmolt added to their milestone badges. The 12 selectable rewards stay available through the locker. Every tenth gameplay capsule awards a choice only while more unclaimed designs remain than unspent credits. Existing balances survive unchanged.

The server counts three Dyson victories, three Rift victories and five different Dyson duels with a legal grapple followed by pickup as three independent goals. Each completed goal makes one capsule available to collect on manual accounts. Settlement records the mode, version and actual contributions in one transaction with the validated duel. A pair-limit denial, missing input or interruption does not progress any goal.

For each starting tier, multiply the payout for each possible result by its probability and sum the five products. The five means are 28.15, 33.65, 58.25, 162.50 and 500 Shards. Swiping never changes the outcome. Every reward is committed before display and cannot be rerolled through a retry.

For an account that starts without Sun Ducker, the probability of receiving it from eligible gameplay draws by draw `n` is `1 - 0.99^n`. That gives 67.88% after all 113 Road draws, up from 39.50% after 50. The free shop daily has its own Shard-only draw. Turtle and Solmolt can be collected at their milestones. Every other Shard item can be earned through eligible duels.

| US price | Shards | Shards per dollar |
| --- | --- | --- |
| $0.49 | 500 | 1,020.41 |
| $2.49 | 2,800 | 1,124.50 |
| $4.99 | 6,000 | 1,202.40 |
| $19.99 | 32,000 | 1,600.80 |

The 32,000-Shard Vault gives 2,000 more Shards than five 6,000 packs and costs $4.96 less at US prices. Cosmetic prices and gameplay earnings are unchanged.

Get Shards always lists all four packs. StoreKit supplies the localized prices. A pack shows a Buy button only when the wallet offers it, confirms the displayed amount and the store has a current price. Otherwise the row explains why checkout is unavailable. A linked player can buy any pack even if they own every cosmetic or have more Shards than they can currently spend. Guest accounts, sales pauses and account reviews still block checkout. TestFlight receipts on the production service still require the server-side sandbox tester designation.

Keep Apple product suffixes and reservation keys `500`, `2600`, `5300` and `25000` in that order. The wallet response adds `packAmounts` in the same order, independent of filtered offers. Older clients ignore it. The new client checks the totals before checkout. The released 1.16 client needs no change. No saved wallet fields or multiplayer messages change. Pending orders keep their reservation keys and receive the increased amount on first delivery. Settled orders retain their original credit and refunds use that recorded credit.

Before releasing this client, update `ascentRefund` then `ascentAccount` and match the three larger Apple product names, descriptions and review materials to their new totals. Keep the existing prices. If rolling back, preserve delivery of pending purchases and refund handling for both sets of totals.

Verify regional prices, tax and availability in App Store Connect. Earned units are spent first. Extra Shards stay on the linked account for future purchases. Never sell capsules or accelerate draws with payments.

The wallet lists and accepts the same four product IDs. It records each checkout intent without crediting Shards. Only a verified transaction for the matching account and product can deliver a pack. A cancelled sheet or another pending order does not hide packs. Each transaction can pay once, including after deferred approval. The client rechecks a stale payout once when opening the wallet and blocks mismatched amounts. Paid pack sales remain off by default.

## Prior validation before build 31

Build 31 has no new test results. The recorded runs below describe previous code and prices. For the current controls, open Boot → Menu → Play to see the two lessons, then Shop → Get Shards and Goals. A linked iOS account needs a configured store to show active prices. Compare a hosted CPU duel with a two-client human duel, then local practice. Only a completed and eligible hosted duel should create a new receipt. Retrying a result must never credit it twice.

The local run passed 23 economy checks and 15 Apple handler cases with zero skips. These include verified per-seat original rosters, revoked Apple transactions with independent earned grants, deferred receipts, simultaneous account operations, tier boundaries, choice exhaustion and the 499-Shard offer guard. Apple handlers used mock signatures and transactions. The 5,000-win local transcript reached the cap and the ledger reconciled. The simulation covers 30,000 generated accounts. These results describe backend logic only.

Run Unity 6000.3.6f1 with graphics. Use EditMode filters AscentTests, MenuResultTests, StarMatchTests, StripesSkinTests and CharacterSkinTests. Use AscentPlayTests and AscentGalleryTests in PlayMode. Graphics are necessary for the camera and shader tests. Include VictoryCinematicTests and SkinCombatPresentationTests for visual regressions. The development loopback runs exercise match and presentation code separately from reward settlement.

From the functions directory with a disposable Firestore emulator listening on loopback, run

```sh
node --check index.js
FIRESTORE_EMULATOR_HOST=127.0.0.1:18183 node --test ascent.test.cjs
node --test skin-purchase.test.cjs
node ascent-sim.cjs
FIRESTORE_EMULATOR_HOST=127.0.0.1:18183 node ascent-unity.cjs > /tmp/ascent-trace.json
export ASCENT_UNITY_TRACE=/tmp/ascent-trace.json
```

Launch Unity Test Runner from the same environment for the two PlayMode transcript tests. They skip when the path is absent. The generator uses an isolated demo project, simulated allocation records and 5,000 wins over 500 active days, retrying every hundredth event. It reconciles the ledger before writing the snapshot sequence. The recorded responses cover 122 milestones, three opening losses on a second account, 613 capsules, 33 ordinary purchases, 12 choices, 83 equips and an unequip. A separate manual wallet starts with 50,000 trophies and no claims. The replay taps Open and checks the swipe prompt on all 113 capsules, with failures simulated before and after a transaction. Hosted authentication and real charges are outside this transcript.

### 113-capsule balance simulation

The [simulator](../functions/ascent-sim.cjs) uses the real award logic, seed 71428 and ten eligible duels per day. It assumes immediate Road claims and excludes the optional shop daily. Each row shows results for 10,000 simulated accounts per pass. Days measure saving from zero for each target independently. A skin drop can make saving for Sun Ducker unnecessary.

| Wins | Turtle, 2,250 | Sun Ducker, 7,500 | Solmolt, 22,500 | Both milestone skins early, 24,750 | Day 30 Shards, middle 90% |
| --- | ---: | ---: | ---: | ---: | ---: |
| 30% | 17 days | 59 days | 181 days | 199 days | 3,725–4,532 |
| 50% | 16 days | 55 days | 167 days | 184 days | 3,997–4,829 |
| 70% | 14 days | 51 days | 155 days | 171 days | 4,283–5,159 |

Even ten straight Find Match losses at the lowest rolls fund a 150-Shard icon if the player opens both available Road capsules and the third-duel reward. Those duels provide 50 base Shards, 30 daily Shards, at least 10 from the duel capsule and at least 60 from the Road. The Signal icon at 20 trophies stays free. Nova and Ember each cost 1,000 Shards. Together they cost 250 fewer Shards than Turtle.

At 50% wins and ten eligible Find Match duels daily, Trophy Road progress averages 65 trophies per day. Both early prices are much faster than waiting for the Road. Turtle serves as an early accessible character. These estimates use the 113-capsule schedule and the six Shard-priced characters in the earlier catalog. This simulation measures progression. It does not demonstrate conversion, revenue or retention.

### Earlier shop verification before the 50-capsule revision

The final graphical Unity runs passed 46 EditMode cases and 9 PlayMode cases with zero skips. The PlayMode console counter found zero errors, exceptions or assertions. Editor logs still contained the earlier missing-listener messages around scene transitions. Unity built 67 iOS player script assemblies with ASCENT_STORE and BOUNDARY_ALIEN_METROPOLIS enabled in a disposable copy. This was a script compilation check. The live sales switches stayed off. The 5,000-win emulator replay generated 577 client steps and reported 42 of 42 Shard items owned or granted, 50,270 unspent Shards and 12 choices used.

A separate simulation at 50% wins used 1,000 accounts per daily activity level. For players saving from zero, the 14 shop icons and banners together cost 2,600 Shards. The median time to afford them was 22, 11 or 6 active days at 3, 10 or 20 eligible duels per day. All 39 standard cosmetics cost 35,300 and took 401, 232 or 144 days respectively. A player who held Shards until all remaining Shard items were affordable reached that point in 595, 335 or 211 days respectively. These figures assume different opponents when the daily pair cap would otherwise apply. The three Apple-only skins never enter that spending target.

- **Client files** include AscentPanel.cs, AscentPanel.Shop.cs, SkinPurchaseManager.cs and Assets/Game/Resources/Ascent.json.
- **Backend and tools** include functions/ascent.js, ascent.json, ascent-audit.cjs, ascent-sim.cjs and ascent.test.cjs.
- **Unity tests** include AscentTests.cs, AscentPlayTests.cs and AscentGalleryTests.cs. In EditMode filter AscentTests, CharacterSkinTests, SkinPurchase and StripesSkinTests. In PlayMode filter AscentPlayTests, AscentGalleryTests and SkinsButtonOpensAscentGalleryWithAudio. Use the emulator transcript described above.
- **Manual checks** start at Boot → Menu → Skins → Get Shards. Confirm both earning and purchase columns, switch accounts at confirmation, change a quote, cancel, then try twice on the same control. Verify the free route from Turtle and Solmolt, the Road shortcut back to Shop and Shard pricing for all six nonstarter characters. Verify account linking, localized prices, cancel, approval, purchase and restore on a signed physical iOS sandbox device before rollout. Verify duplicate notifications and refunds against the staging ledger. The local fixtures cannot verify those services.

To check a mixed team match, set `ASCENT_LOOKS` to `pose-2,emote-1,,` and use the Mac loopback runner with `--humans 2 --rendered`. Repeat with `--humans 4` and `pose-2,emote-1,epic-2,trail-3`. Supply a matching comma-separated `BOUNDARY_SKINS` fixture if checking original skin access. Only the server receives these fixtures and the launcher strips settlement credentials. Confirm the human characters get their own appearances and that CPU seats stay empty. In local practice, check a previously equipped appearance, switch accounts and verify it disappears until the new owner's inventory is available.

## Earlier cosmetic validation before the 50,000-trophy update

Unity 6000.3.6f1 passed 107 EditMode and 3 PlayMode tests with graphics. The Mac development build finished with 49 warnings and no Ascent compiler or shader warnings. Both rendered clients and the local server agreed on Dyson 2–0 and Rift 11–10. The Dyson screenshots confirmed that the Solar Epic model appeared on both clients and the raised stage kept the objective out of the shot. The local roster supplied test cosmetics through ASCENT_LOOKS. These matches did not contact hosted settlement. The Firestore transcript and Unity menu replay were tested separately.

To repeat with a local Mac development build, set ASCENT_LOOKS to `epic-2,emote-1` and run the repository team loopback script with `--size 2 --rendered`. Repeat with `pose-2,road-400` and add `--rift`. Leave ASCENT_KEY and ASCENT_SLOT unset for these local fixtures.

## Earlier gallery and star possession verification

The local gallery update changes AscentPanel, AscentPanel.Shop, AscentPanel.Capsules, AscentClient, SkinShopUI, SkinPurchaseManager, SkinPreview3D and SfxManager. The two new partial files have Unity-generated metadata. The carrier fix changes DysonObjectiveView, StarMatchState and StarBowView. MetroLoopbackSmoke checks the previous carrier after the first goal. Test coverage lives in AscentTests, AscentPlayTests, StarMatchTests, ColiseumOverthrowScenarios and ColiseumPlayModeTests. Menu and Boot references were inspected. No scenes or prefabs changed.

- In an isolated Unity 6000.3.6f1 copy, the seven EditMode fixtures listed above passed 107 cases. The combined graphical PlayMode run passed all 12 cases with no skips. These included the four AscentPlayTests, SkinsButtonOpensAscentGalleryWithAudio and the seven cases listed in the [solar blaster check](QA/SolarBlaster/verification.md). The menu test checks the actual raycast target and observes AudioSource playback and mute. It does not judge speaker quality.
- The 24 Node checks passed against a local Firestore emulator and mocked Apple transactions. The 2,300-win replay bought all 39 Shard items, unlocked the 12 choices and exercised 80 equips, with 1,250 Shards remaining. The earlier simulation used the original road. The client and server catalogs matched. The seven originals are additional shop entries and do not change the 35,300 Shard total.
- A Mac development build for the carrier fix succeeded with 59 warnings. Two rendered clients and the local server passed a 2–0 Dyson match with the same result. The Unity editor log also contains transient missing-listener messages and two native cached-animator assertions during scene changes. The PlayMode console counter recorded zero errors, exceptions and assertions. These editor messages remain for investigation.
- For this presentation update, validate a new client build. No Linux rebuild, container, Edgegap update or Firebase deployment is required. The previously documented rollout of the full Ascent service remains separate. Production Firebase initialization was disabled in the isolated editor copy. Device audio, touch, live ownership recovery, real money transactions and reconnects remain unverified.

That earlier build included a separate capsule gallery and local sound toggle. Both controls were removed from the new flow. For current acceptance, use the steps below.

## Manual acceptance and rollout

1. In Unity open Boot, enter Menu and choose The Ascent. Browse the last node, jump to Next Reward, inspect Shop, Goals and Locker, then reopen. Confirm that the selected goal survives a restart and that switching accounts hides the previous selection. Compare menu and shop clicks at full volume, half volume and mute. Check touch, mouse, different aspect ratios, safe areas, no overlap with Play and no changes to loadouts or existing shop restoration.
2. On an approved staging backend and server use two different accounts. Test both modes in a code lobby and matchmaking. Both must move after start. Verify unchanged trophies for host and guest after a private win, loss and rematch. Switch to Find Match with fresh accounts. A first win gives 10 trophies and 29 Shards. Collect the first Nova capsule at 5 trophies for at least 50 more. The separate duel capsule arrives on the third eligible game. The shop capsule can be claimed before any game. Verify the separate 1% skin roll against a deterministic emulator fixture. A first loss gives 3 and 25. Three losses give 9 and at least 105 after collecting the first Road capsule. Rematch immediately, exit during reveal, reconnect and retry. Verify one receipt per player per allocation, no remote HUD or camera, unchanged collision and ability behavior, and no credits for practice, team play, inactivity, forfeits or disconnects. Reverse roles and switch codes for rounds 10 and 11. Test midnight UTC, late join, same-UID linking, cross-version fallback and offline purchases.
3. For a free pilot, audit consistent sanitized snapshots with `node ascent-audit.cjs < export.ndjson`. Each line contains snapshot and ledger, with eventId added from each receipt document ID. Exclude identities, account tokens and secrets. Group by activity and win rate. Count return flags only for cohorts old enough for day 1 and 7. Compare the observed median time to 3,750 and 7,500 Shards with the reference simulations of 24–27 and 50–57 days at ten rounds daily before shop daily claims. Compare first affordable and first earned purchase. Separately measure rematch delays, abandonment, repeated opponents, overlapping sessions and rapid reciprocal losses using approved operational data. Verify every paid lot against Apple records. Stop sales on any paid discrepancy or if 10% of active potential buyers already cover remaining stock.
4. After owner approval follow DEPLOYMENT.md. Stage the additive functions first, including teamMatch, provisionTeamMatch, ascentResult, ascentAccount, ascentRefund, verifyAppleSkinPurchase and deletePlayerAccount. Keep the current rules and verify default deny. Rebuild the Linux dedicated server, publish a new image, verify the active Edgegap application and version, update the approved version, then validate the client. Keep the old image. Enable ASCENT_REWARDS=1 only in the approved environment. Match the client and server function URLs to staging before testing.
5. The iOS build includes the consumable catalog and checkout. Keep ASCENT_SALES off until the storefront and server are ready. In an isolated sandbox bind APPLE_APP_ID, set ASCENT_APPLE_ENV to Sandbox, configure all four consumables and refund notifications, and test the matching iOS build. Verify cancellation, pending approval, reinstall, wrong account, delayed delivery, refund before delivery, partially spent refund and duplicate notifications. Production requires separate approval.
6. To roll back, stop sales and new rewarded allocations, drain outstanding callbacks before disabling settlement, preserve ledgers and purchase verification, restore the prior approved image and reconcile outstanding results. Never clear a balance or replay a legacy lobby result.

