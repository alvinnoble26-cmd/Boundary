# Stripes skin — implementation and release checklist

## Product and assets

- Display name: **Stripes** (owner-confirmed).
- Intended US price: **$19.99**, configured in App Store Connect. The client uses
  Apple's localized price when available; `$19.99` is the pre-catalog fallback.
- Non-consumable product ID: `com.alvin.entropy.skin.stripes`.
- Persistent skin ID: `stripes`.
- Appearance: the standard capsule and visor, with `GM-Grid-05.png` applied to
  the capsule. No new mesh, package, gameplay collider or third-party asset.
- `Assets/Game/Resources/StripesBody.mat` uses URP/Lit with the requested texture.
  `SkinAssetCatalog` references it for the shop, player and first-person arms.
- Shop: fourth carousel card. In the Unity Editor, clicking an unowned Stripes
  card enables a temporary preview/equip, without buying or writing ownership.

## Ownership and compatibility

This is an additive extension of existing skin contracts, authorized by the
request to add a purchasable skin. No existing IDs, RPC signatures, serialized
fields, entitlement paths or endpoints are removed/renamed.

- Backend `verifyAppleSkinPurchase` accepts the new product in both Apple JWS
  and legacy receipt paths, using existing Apple signature/receipt validation.
- Ownership remains a server-written document at `players/{uid}/skins/stripes`;
  clients cannot create paid entitlements. Firestore rules permit selecting the
  skin only when that document has `owned: true`.
- Verification writes the ownership and transaction records atomically before
  reporting success. Repeated delivery uses the same original Apple transaction.
- The client confirms a pending Apple order only after secure verification and
  a cloud ownership refresh succeed. A failed save/refresh stays pending.
- Pending orders are explicitly retried when purchases are fetched, including
  Recover Owned Skins in the same session. Duplicate concurrent verification for
  the same product is suppressed. Tapping a skin with a pending order retries
  verification instead of initiating another purchase.
- Confirmed non-consumables are also reverified on recovery. A fresh anonymous
  Firebase profile can restore through the purchasing Apple account.
- Existing clients can continue buying/restoring Turtle and Sun Ducker. They
  do not know `stripes` and fall back to the default appearance. Updating both
  players is required to display Stripes consistently. Ownership records persist.
- Prices are controlled by Apple, not the C# fallback text or the Firebase API.

## Required before selling — not performed automatically

1. Deploy only the affected Firebase function `verifyAppleSkinPurchase` and
   Firestore rules, after the normal production approval/review. Deploy these
   **before enabling the product for sale**.
2. Later, create the non-consumable in App Store Connect with the exact product
   ID above, US $19.99 pricing, localization, availability and review screenshot.
   Complete any required agreements/tax/banking and Apple review steps.
3. Export/build and submit an updated iOS client containing the texture/material,
   catalog entry and purchase code.
4. Rebuild the Linux dedicated server because its selected-skin normalization
   must accept `stripes`; publish a new immutable container and update the Edgegap
   application version's image only with explicit release approval. The existing
   RPC shape is unchanged.
5. Complete sandbox/TestFlight purchase and restoration checks before release.
   Local/mock tests cannot prove an actual charge, Apple approval, live Firebase
   configuration or restoration on a device.

No store product, production deployment, real purchase, commit or push is part
of this implementation run.

## Focused checks and manual verification

- Unity Test Runner EditMode: `StripesSkinTests` (asset, shop preview, product
  mapping, normalization, unowned equip rejection and default-material restoration).
- Offline backend: `node --test functions/skin-purchase.test.cjs`; Apple/auth/DB
  are mocked. Covers JWS and legacy receipts, replacement-profile restoration,
  duplicate delivery, invalid app/product/signature, revocation, unauthenticated
  requests and a database write failure. `node --check functions/index.js`.
- Firestore rules emulator tests have not been run in this task.

Manual device checks, still required:

1. Buy Stripes with a sandbox account, verify the displayed localized price,
   check OWNED, equip and restart. Confirm the selection and ownership return.
2. Interrupt connectivity after Apple approval. Confirm the UI reports recovery
   needed, then recover without another charge; restart and repeat recovery.
3. Reinstall/use another test device with the same purchasing Apple account and
   Recover Owned Skins (Information menu). Confirm restoration to the new profile.
4. Confirm cancelled/deferred purchases do not grant ownership and can be retried.
5. With two updated clients, equip Stripes on each side, join/rematch and switch
   to/from all other skins. Confirm one correct capsule/visor, no duplicated
   cosmetics, matching opponent appearance and textured local arms.
6. Exercise both touch carousel/rotation controls and desktop/editor controls.

Reconnect, device restoration, late join, rematch and scene transitions require
live device/two-client validation; the EditMode checks do not cover them.

## Implementation-run results (October 21, 2026)

- Unity 6000.3.6f1 Test Runner: **9 EditMode tests passed**. The shop test built
  all four cards, checked the Stripes price and rendered its actual preview.
- Offline mocked backend: **10 tests passed**; JavaScript syntax check passed.
- `git diff --check` passed.
- No iOS build, Linux build, Firestore emulator run, sandbox charge, reinstall
  recovery or two-client match was performed. No production deployment occurred.

Changed source: `SkinAssetCatalog`, `SkinPreview3D`, `SkinShopUI`,
`SkinPurchaseManager`, `FirebaseManager`, `PlayerAbilities`,
`FirstPersonArmPresentation`, the runtime catalog/material, `functions/index.js`
and `firestore.rules`. Added focused Unity/backend tests and this checklist.

## Carousel follow-up (October 21, 2026)

The EZ styling layer still discovered only BEARD/TURTLE/SUN DUCKER labels and
therefore excluded the new Stripes card from its positioning and input routing.
`EZLayouts.cs` now registers all four names and sizes discovery loops from the
registered name count. The existing carousel creates four dots, centers Stripes,
and removes its click catcher when focused so the price/equip button works.

Unity Test Runner: **10 StripesSkinTests passed**, including the actual styled
carousel registration, center position, four dots, button input availability,
Editor preview/equip click and previous-arrow navigation. This corrects the
previous 9-test run, which had built the shop without attaching the styling layer.

Manual check: open Skins, navigate to the fourth dot with arrows/swipe or tap the
Stripes neighbor card; verify it centers. Click its price button in the Editor:
it should show EQUIPPED. Real charges require an iOS build with the Apple product
configured and the backend/rules deployment described above. Touch/device payment
and two-client testing remain pending.

This follow-up changes client UI only: no additional Linux server/container,
Edgegap or Firebase deployment is needed beyond the original skin release work.
