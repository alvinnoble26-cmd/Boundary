# Entropy Zero account release

## Scope and compatibility

The new registration experience targets the iPhone and iPad player. Unity Editor, non-iOS and dedicated server startup retain their existing paths. The native view uses the same default Firebase app as Unity. Guest registration links a credential to the current UID. Logging into another account replaces the current session without merging it. A verified email or a provider sign-in precedes username assignment. Only the server owns gameAccounts and gameNames. Existing Firestore rules deny client access by default. Never grant client writes to those collections.

The new playerAccount HTTPS function accepts one Firebase bearer token per request. Actions are status, claim, players and report. The server binds the UID to the verified token. Public names are resolved once per match from the existing lobby or server seat. No new PurrNet payloads, gameplay authority changes or server image are planned. Existing guest clients can continue to use deletePlayerAccount. Registered users must authenticate within five minutes of deletion. Roll back the iOS release independently of the account functions. Keep name reservations and deletion available to already registered players.

## Limited publication on December 25, 2026

The owner waived outstanding multiplayer checks and the tag requirement only for Hosting and the two account functions. The working tree was based on 556d3ecb with uncommitted changes. No release tag, client upload, Firestore rules change, server image or Edgegap change was made. The signed test build used Unity 6000.3.6f1 and iOS 1.17 (29). The US store was still serving 1.16.

- Firebase Hosting version 94c4a46cad980be9 serves /privacy, /terms, /support and /styles.css. All four returned HTTP 200 with identical content to the staged files.
- Firebase functions in us-central1 are playeraccount-00001-siq and deleteplayeraccount-00002-cix. Staging included only the account handlers and their dependencies. The existing Firestore ruleset remained 4d468861-b0fb-4c03-8273-635dca2ba503.
- Four staged emulator tests passed. Initial live requests intermittently returned an upstream HTML 401. Two subsequent production runs passed with temporary email accounts and generated verification and reset links. They covered name uniqueness, recovery, deletion, invalidated sessions and name reuse. Guest upgrade using the iOS SDK’s sign-up flow preserved the UID. No test emails were sent. Recheck provider sign-in and real delivery on devices before release.
- Physical iPhone checks passed for welcome, age selection navigation, provider buttons, email fields and reset screen. The two-client checklist remains open. Marketing is off. Before adding re-engagement email, implement separate consent, withdrawal, age and geographic safeguards, suppression and unsubscribe handling. Review every data type used for targeting, including last activity, and update the privacy label when applicable.

## Before releasing the game

- Finish the applicable release checklist in DEPLOYMENT.md and record the selected version, build, commit, provider settings, rules and functions revisions. The checked-out branch contains other in-progress work. Review the actual deployment diff against production before deploying anything.
- On December 25, 2026 the Entropy Firebase project confirmed Anonymous, Email/Password, Google and Apple enabled, improved email privacy on and minimum password length 12 enforced. Verification, recovery and change templates use Entropy Zero as the sender name. The iOS plist was refreshed for com.alvin.entropy. Only the OAuth client ID and reversed scheme changed. Keep signing credentials outside source control.
- The Apple App ID has Sign in with Apple and Declared Age Range enabled. The Firebase Services ID is com.alvin.entropy.firebase. Apple accepted the Firebase handler and registered noreply@entropy-7c113.firebaseapp.com with an SPF check. Firebase has the Apple code flow key. Automatic development signing produced a profile with both capabilities. Verify distribution signing separately. Test Hide My Email, template links, delivery, password recovery and provider revocation on hardware.
- Live Firestore rules have no client matches for gameAccounts, gameNames or nameReports. Preserve that restriction.
- Review age-assurance obligations for all enabled storefronts and supported OS versions. Verify the significant-change notice and parental permission path, including denial, withdrawal, device sharing and older systems. Confirm whether server notifications and additional age handling are required. Test account and guest deletion for players who lose access. Review legal bases, processor agreements, transfer safeguards, retention and actual audience with counsel.
- Review Firestore TTL configuration for lobby and queue data. Verify older records and logs against the retention policy, including room membership, service backups and any remaining purchase links. Test retries after partial deletion. Monitor nameReports in Firebase and the support inbox, act promptly, and document appeals. A report hides names in both directions. It does not prevent pairing. Confirm the moderation process and blocking behavior meet App Review requirements before publication.

## App Store Connect

The existing published label lists User ID, Gameplay Content, Coarse Location, Purchase History and Other Diagnostic Data. App Store Connect offers Publish as the last action for Email Address, without a separate draft save. At release choose App Functionality, linked to the user, no email tracking. The public screen name falls under User ID. Review App Privacy against the final archive and provider practices. Audit provider profile names and images, reports, usage and diagnostics for any additional data actually collected. Check whether logs can be linked through a UID. Keep existing valid gameplay, location and purchase disclosures. Select no tracking only after confirming the SDK audit. Update App Information for user-generated content and age assurance as applicable. Align metadata, published policy and availability of the feature. Do not publish a label describing an unreleased build as though it were already live.

Provide a dedicated verified reviewer account through the private App Review fields. Provide a second test account for multiplayer. Keep credentials out of this file. Suggested review notes after verification follow.

> Registration is optional. Choose Create account or Log in, then select Apple, Google or email. Email registration uses an email verification link. Continue as guest allows play without providing an email. Registered players choose a unique username. In a multiplayer match, tap the flag in the top right to report and hide an inappropriate name. Manage sign-in and permanent deletion in Settings → Other Information → Manage Account. Eligible purchases can be restored through Recover Owned Skins.

## Simulator results, December 25, 2026

Two separate iOS 26.4 simulators ran the 1.17 (29) development build sequentially. Each showed Welcome and reached the game menu after email login, age selection, terms acceptance and username creation. The accounts were created and verified through Firebase test scripts, so this did not test email delivery or the registration link in Mail. The first simulator restored the session on cold launch. Firebase rejected a case variant of the first name submitted by the second account. Both profiles matched their own names. Backend deletion removed both Auth users, profiles, game accounts and name reservations, and the status endpoint rejected their old tokens.

Google reached the iOS authorization prompt. Apple requested an Apple Account in Settings. Neither provider completed a sign-in. The subsequent provider error-message changes passed Swift type-checking and need a rebuilt client for the UI checks below. Both simulators logged a Unity overlay sample-count mismatch on the menu. Recheck rendering on the release build. Memory and disk pressure prevented a simultaneous match. No multiplayer, provider revocation or physical-client release checks are cleared by this run.

## Focused acceptance checks

On the login page, cancel the Google authorization sheet. Expect “Sign-in canceled.” and enabled provider buttons. Repeat with Apple while signed in to iCloud. On a simulator without an Apple Account, dismiss the Settings prompt and confirm the app offers Apple Account guidance. After each dismissal, verify email login is still available and no profile was created.

1. Start Boot in Unity and check existing guest, practice, menu and dedicated server behavior. The native flow runs only in an iOS player. In a signed device build test first launch, age decisions, denial, cancellation, interrupted registration and offline retries.
2. Record guest UID, stats and purchases. Register each way from a separate guest. Confirm UID and progress remain intact. Attempt two case variants of one name concurrently. One player must choose another name. Relaunch and sign in on another device. Confirm the same profile and inventory.
3. Verify recovery, changing email, sign-out and switching profiles without stale skins. Check that canceling a provider prompt preserves the guest. Confirm private and public matches display only permitted names. Test block, report, disconnect, rematch, scene change and an older guest client.
4. Reauthenticate and delete each account type. Inspect auth, profile, names, gameplay, moderation, matchmaking and transaction data. Check that a deleted session fails, a new guest is created only on request, and Apple restoration works. Repeat after a simulated interrupted request.

## Private room deletion compatibility

The local teamMatch implementation maintains a server-only memberUids array on private rooms so account deletion can locate a guest in someone else's room. This adds no client fields or RPCs. Ship that writer with the team queue release only. Existing room records without this index must expire or be backfilled before relying on the lookup. Check that Firestore TTL actually removes expired documents. A deadline alone only ends play. If reverting the writer, keep deletion available and review any unindexed rooms before enabling accounts again.
