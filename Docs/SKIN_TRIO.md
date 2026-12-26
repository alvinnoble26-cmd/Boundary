# Burponaut, Flipshred and Solmolt

## Compatibility and authority

The additions use existing non-consumable products, receipt and JWS verification, and the existing server-written players/{uid}/skins/{skinId} entitlement with owned set to true. Existing account fields, purchase payloads, Apple identifiers, RPC signatures, PurrNet layouts and the three-slot loadout are unchanged. Legacy clients continue to recognize their own skins and fall back to Beard for unknown selections. They can still resolve the current Stripes price through StoreKit. A legacy build can briefly display its original fallback before the catalog loads.

| Skin ID | Apple product | Apple ID | US price |
| --- | --- | --- | --- |
| burponaut | com.alvin.entropy.skin.burponaut | 6851977719 | $10.00 |
| flipshred | com.alvin.entropy.skin.flipshred | 6851977720 | $15.00 |
| solmolt | com.alvin.entropy.skin.solmolt | 6851977735 | $20.00 |
| stripes | com.alvin.entropy.skin.stripes | 6825185060 | $5.00 |

Use the app's 172 storefronts for the new items and Apple's automatic prices outside the US. Stripes retains its existing availability. Existing Stripes owners keep the same purchase and need no migration.

Visuals use the existing selected-skin observer message. It conveys appearance only and never proves payment. Only the signed Apple purchase handler grants ownership. A client preview cannot mint entitlements. Solmolt uses observed possession and the server's team score. Its first observed catch lasts through respawns. A reconnect before scoring may miss a past catch because the snapshot contains current possession only. A scored goal restores the wings from the team score. Non-Star Ball modes and the shop use full wings. All effects preserve the gameplay capsule, ability timings, damage and match results.

## Release dependencies

Before enabling purchases in a release, validate a matching client and Linux server on the candidate route, publish an immutable image and update the corresponding Edgegap version with explicit approval. Keep earlier versions intact. Only deploy reviewed Firestore rules and verifyAppleSkinPurchase after reviewing unrelated local changes to both files. Test sandbox purchase, recovery and two-client appearance before App Review. Follow DEPLOYMENT.md.

## Included appearance and effects

| Skin | In play | Victory |
| --- | --- | --- |
| Burponaut | Puffer fins, bubbles, blinking visor, inflating cheeks, solar belly, bubble dash, pressure blaster and gauntlets | Swallows the sun and belches a black hole that pulls in the arena |
| Flipshred | Layered notebook paper, brush visor, moving scarf and scraps, three dash sketches, ink Slice, ribbon grapple and folding blaster | Turns the rival and city into a pencil drawing, tears the page and flies away on the folded city |
| Solmolt | A dark shell, first-catch illumination and antennae, team-goal eclipse wings, scale dash, moth teleport, orbiting blaster discs and gold-veined gauntlets | Ascends through an eclipse as the wings expand into luminous eyes |

The Blender lineup is an art render. The shop, first-person equipment and victory previews use the Unity models. The 18.8-second preview reel used a stand-in opponent. In matches, the Flipshred sequence copies the rival's presentation geometry. The gameplay capsule remains unchanged. Original short sound effects accompany the three sets.

## Code and assets

- The shop and purchase flow use `Assets/Game/Scripts/GameRegistry/{SkinAssetCatalog,SkinShopUI,SkinPreview3D,SkinPurchaseManager,FirebaseManager}.cs` and `Assets/Game/Scripts/UI/EZKit/{EZLayouts,EZRestyle}.cs`. The carousel shows the focused card and its neighbors and suspends distant previews. The app uses StoreKit prices when available.
- The new runtime art is in `Assets/Game/Resources/CharacterSkins`, `Assets/Game/Resources/Boundary` and its `SolarBlaster` subfolder. These contain three articulated FBX bodies, one pigment atlas, three pairs of blaster and arm meshes, six shaders including the updated blaster shader, 12 gameplay cues and three victory cues. Unity generated 36 new metadata files. No existing metadata was overwritten.
- The presentation code is in `Assets/Game/Scripts/GameRegistry/{CharacterSkinArt,CharacterVictoryScene,VictoryCinematic}.cs`, `AbilitiesRegistry/{PlayerAbilities,PlayerAbilities.CityKit}.cs`, `Abilities/{DashAbility,SliceAbility,GrappleAbility,TeleportAbility,SkinCombatEffects}.cs`, `Boundary/{StarMatchState,StarBowView}.cs` and `Player/FirstPersonArmPresentation.cs` under the same scripts directory.
- Asset source scripts are `tools/blender/{build_character_skins,character_pigments,character_lineup,build_skin_equipment}.py`, `tools/generate-skin-combat-sfx.py` and `tools/cinematics/skin_victory_foley.py`.
- Ownership changes are confined to the skin paths in `functions/index.js`, `firestore.rules` and `functions/skin-purchase.test.cjs`. Review other pending edits separately before deployment. Unity tests are in `Assets/Game/Tests/Editor/{CharacterSkinTests,SkinCombatPresentationTests,StarMatchTests,StripesSkinTests,VictoryCinematicTests}.cs` and `Assets/Game/Tests/PlayMode/ColiseumPlayModeTests.cs`.

## Store verification on December 25, 2026

App Store Connect returned READY_TO_SUBMIT for each new non-consumable. All three have English metadata, review notes and an accepted 2622 × 1206 screenshot. Apple reported COMPLETE with no screenshot warnings or errors. The returned checksums matched the actual Unity shop captures. Availability matches Entropy Zero's 172 current storefronts with new territories enabled. China mainland, France and Vietnam were outside the app's current set. Apple returned APPROVED for Stripes with its original 175 storefronts. Its only store change was the US base price. All four products have automatic pricing across their other available territories.

The price change for Stripes is applied. The three new products have not been submitted for review. Store verification is independent of purchase testing. The screenshots use the game's US fallback prices verified against the actual US schedules. No Apple credentials belong in the project.

## Validation

- Unity 6000.3.6f1 on Metal in isolated project copies. All 115 EditMode cases passed, with none skipped. The fixtures were CharacterSkinTests, SkinCombatPresentationTests, StripesSkinTests, VictoryCinematicTests, PlayerOutlinePresentationTests, PlayerPresentationBalanceTests, StarMatchTests, MenuResultTests and BoundaryPlayerStateTests.
- All four graphical PlayMode scenarios passed. BurponautWinsInArena, FlipshredWinsInArena and SolmoltWinsInArena exercised Boot, Menu, Game, real PurrNet CPU Practice, pickup, fumble, two scores, win presentation and sound. EquippedSkinColorsTheBlockArmsAndBow checked the legacy equipment. Firebase and store initialization were disabled only in the practice test copy. The runner counted zero application errors, exceptions and assertions. Unity's native log also printed audio-listener warnings around transitions and two cached animator assertions during the legacy equipment scenario. Their source is unconfirmed.
- The isolated shop PlayMode capture and a separate repeat run both passed. The isolated victory playback test also passed, including paused playback, duplicate starts, teardown, input and visibility restoration. The captured review images were inspected manually.
- The macOS development player built successfully with 23 warnings in the final build. A test-only addition in the isolated copy selected the skins through the existing owner request and checked the observer body. The rendered host and guest runs of `tools/test-metro-loopback.py --overthrow --rendered` passed with and without `--rejoin`. The peers verified Burponaut versus Solmolt and Solmolt versus Flipshred, a common carrier, two scores, the same Solmolt victory, and complementary result screens. No test-only network hooks are in the game project.
- Unity's player script compiler produced 67 assemblies for iOS and 67 for the Linux dedicated-server target with the release builder's BOUNDARY_ALIEN_METROPOLIS define. This did not produce an Xcode archive, signed device build, or deployable Linux server binary.
- `node --check functions/index.js` succeeded, and `node --test functions/skin-purchase.test.cjs` passed 13 of 13 offline tests, including purchases, recovery and idempotency. The local Firestore emulator passed four product cases. Each covered absent, false and true ownership, denial of client entitlement writes, owner-only inventory reads, and unknown skin rejection.
- The 36 new Unity metadata files were checked against the existing asset GUIDs. The affected tracked files passed `git diff --check`. No scenes, player prefabs, network signatures, gameplay values or release settings were edited for the skins.

## Before releasing

1. In Unity, start Boot, open Skins and rotate each model. Select a skin in the Editor, enter Practice, test its movement, arms and blaster and win a game. Check the return to the menu. The Editor preview grants no purchase.
2. After approval, deploy the reviewed purchase handler and rules and prepare a matching iOS client, Linux server, container image and Edgegap candidate version. A server using the previous skin allowlist can normalize the new selections to Beard. Retain the existing release and rollback routes.
3. Use a physical iPhone and Apple sandbox or TestFlight. Verify local pricing in a US and a non-US storefront, cancellation, purchase, relaunch, equip, and Recover Owned Skins on a second device. Verify no extra charge and no access on an unrelated account. Check frame rate, thermal load, input, clipping, audio and small-screen legibility.
4. Join two devices, confirm each opponent and local gauntlets, catch, drop, score, die and reconnect before and after a goal. Confirm Solmolt's team stages, one effect per cast, exactly one victory on both devices and a clean rematch. The local two-process test covers connection recovery, not preservation of a historical first catch or a physical-device rematch.
5. Submit the products with a compatible app version only after release approval. No review submission, production backend deployment, container change or Edgegap update was performed.
