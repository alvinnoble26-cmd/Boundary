# Production deployment and recovery

This document records the known-good multiplayer deployment and the checks
required before changing production.

For the reusable, fully automated release procedure and a copy/paste prompt,
see [Docs/FULL_RELEASE_RUNBOOK.md](Docs/FULL_RELEASE_RUNBOOK.md) and
[Docs/FULL_RELEASE_PROMPT.md](Docs/FULL_RELEASE_PROMPT.md).

## Known-good baseline

- Unity build scenes, in order: `Boot`, `Menu`, `Game`
- PurrNet tick rate: 80 Hz
- Dedicated server internal transport: UDP `7777`
- Firebase project: `entropy-7c113`
- Cloud Functions region: `us-central1`
- Edgegap application: `entropy`
- Edgegap version referenced by `functions/index.js`: `v21`
- Maximum deployment lifetime: 10 minutes
- Lobby size: two players
- Privacy page: <https://entropy-7c113.web.app/privacy>
- Support page: <https://entropy-7c113.web.app/support>

The authoritative source snapshot is the Git tag `multiplayer-working-v1`.

## Required release record

Record these values in every release/tag description:

- Git commit and tag
- Unity editor version
- iOS version and build number
- Edgegap immutable container/image version
- Firebase Functions revision
- Firestore rules revision
- Network protocol compatibility notes

## Multiplayer release checklist

- [ ] Create a branch; do not edit production directly on `main`.
- [ ] Confirm no secrets or signing credentials are staged.
- [ ] Build the Unity client successfully.
- [ ] Build the Unity dedicated server successfully.
- [ ] Host creates a four-digit lobby.
- [ ] Edgegap reaches `ready` and publishes the external UDP port.
- [ ] A second physical client joins using the code.
- [ ] Both clients enter `Game` and spawn exactly one owned player.
- [ ] The round stays paused until both players are present.
- [ ] Movement, jump, camera, and every equipped ability replicate correctly.
- [ ] Network projectiles appear once and behave consistently for both players.
- [ ] Skin selection appears correctly to both players.
- [ ] A loss produces exactly one loss and one win in Firebase.
- [ ] Both players return to the menu cleanly.
- [ ] Both players can accept and complete a rematch.
- [ ] The Edgegap deployment terminates after the rematch/expiry window.
- [ ] The currently released App Store client remains compatible.
- [ ] Tag the verified release before deploying production.

## Firebase deployment commands

Run from the repository root and deploy the smallest possible target:

```sh
firebase deploy --only hosting --project entropy-7c113
firebase deploy --only firestore:rules --project entropy-7c113
firebase deploy --only functions --project entropy-7c113
```

Do not deploy all targets when only one changed.

## Updating the Edgegap image

Only run these commands after the Unity dedicated-server build, container image
build/publish, release checks, and explicit owner approval are complete.

The repository helper updates the configured Edgegap application version to use
an already-published image tag. It does not build or publish the image:

```sh
node tools/update-edgegap-image.mjs --firebase-secret entropy v21 <image-tag>
```

The helper reads the `EDGEGAP_API_TOKEN` Firebase secret and uses the local
Docker credential helper when available. Do not print, commit, or paste the
token. Record the image tag and successful Edgegap response in the release
record. If the image has not already been published to the configured registry,
stop before running this command.

For a tag-only update on the organization's Edgegap registry, keep the
existing pull credentials by passing the digest printed by the push.

```sh
node tools/update-edgegap-image.mjs --firebase-secret --registry-digest <sha256:digest> entropy v23 <image-tag>
```

This mode verifies the registry, project, tag and exact artifact digest before
sending only the tag. It stops if the tag is absent from the first 100 results.
Do not substitute a temporary push login for the version's durable pull access.
Confirm the version by reading it back, start a native test deployment, verify
UDP 7777 and signed-seat client movement, then stop the test deployment.
If the new image fails to start, restore the recorded prior tag and digest.

## Rollback

1. Identify the last verified tag.
2. Compare the failing deployment with that tag before changing production.
3. Redeploy only the affected Firebase target from the verified source.
4. Point Edgegap automation back to the previous immutable server version.
5. Confirm that the live App Store client can create, join, play, finish, and
   rematch before declaring recovery complete.

Never delete the previous Edgegap image until the next release has been stable
in production.

## Work still required for stronger reliability

- Create separate staging Firebase and Edgegap environments.
- Add an explicit network protocol version to lobby and server handshakes.
- Add automated Unity client/server builds in CI.
- Add Firestore rules tests and backend tests.
- Add alerts for stuck deployments, connection failures, and cleanup failures.

These changes intentionally are not part of the known-good baseline because
they can affect working multiplayer and must be introduced and tested
separately.

## Owner release workflow — next client 1.13 (21)

Owner-confirmed public release: **1.12, build 20**. Planned next release:
**1.13, build 21**. Before the next iOS export, update both Unity Player Settings
and `Assets/Game/Editor/IosBuildPostprocessor.cs`. At the CPU implementation
checkpoint, the postprocessor still forces **1.12 (18)**; do not rely on manually
changing only the Xcode UI because the next Unity export overwrites it. The
version/build changes remain pending release preparation.

The owner's message **`deploymen`** requests a concrete, complete release plan:
review all changes since the actual public release, identify client/server/backend
requirements, specify Unity iOS and (if needed) Linux server builds, Docker
build/publish steps, Edgegap image selection, Xcode signing/archive/upload,
App Store Connect submission, compatibility checks, and rollback records.
Do not infer the live image or Functions revision from source constants alone.

The subsequent message **`deploy now`** authorizes the agreed deployment and Git
commit/push work. Complete the applicable release checks above first. For an
Edgegap replacement, use `tools/update-edgegap-image.mjs` only after the immutable
image is built and published, and record the actual application/version/tag and
result. Never publish an untested replacement merely because a build compiled.

The local CPU practice feature's implementation, validation limitations and
release impact are recorded in [Docs/CPU_PRACTICE.md](Docs/CPU_PRACTICE.md).
The CPU-only path does not run on Edgegap, but its current playtest follow-up
also changes shared player physics, Teleport validation, Charge speed and
BlackThrow force. The complete 1.13 candidate therefore requires a matching
Linux dedicated-server rebuild, immutable container publish and Edgegap image
update. No Firebase target is changed by this feature set. Reassess the complete
release diff when the owner requests deployment preparation.

## 1.17 (26) Coliseum isolation

The 1.16 binary keeps /lobbies, createEdgegapDeployment, its cleanup job and
entropy/v21. Do not repoint v21. The 1.17 release pair uses
BOUNDARY_ALIEN_METROPOLIS, /coliseumLobbies117, protocol coliseum-dyson-1,
clientVersion 1.17 and entropy/v22. Private join writes must identify this
version. Only backend code can publish endpoints. A four-digit code alone
does not grant read access. Find Match uses the same version check before
ticket creation. These fields enforce compatibility, not binary attestation.
Coliseum results remain server-authoritative and bypass legacy client result
writes. Do not migrate legacy lobbies or reuse their endpoints.

## Team play on the isolated v23 route

Keep 1.16/v21 and the existing 1.17/v22 route intact. The new client and server
must ship together. The candidate uses a distinct protocol `coliseum-teams-1`
and a separate Edgegap version `v23` for both sizes. It retains the
working tree's 1.17 client version until release preparation. Never point an
old queue or room at this build. New server-only Firestore documents under
`coliseumQueues/coliseum-teams-1` need no client grants. The authenticated
`teamMatch` function owns room membership, leases, queue selection and starts.
Only the room owner may start a full private room. Each server allocation has
two or four slots supplied via the hidden `BOUNDARY_SEATS` environment variable.
The Edgegap v2 deployment request uses `environment_variables` for the roster
and mode. A server may reach ready without them and reject every player.
Verify authenticated joins and replicated movement before opening the queue.
Every human has a distinct 48-character credential. Public 2v2 can reserve
trailing slots with the literal `cpu`, which cannot authenticate. The server
document's `players` contains only human UIDs in seat order. The length of
`seats` determines match size. Enable this allocator only with a CPU-aware
v23 build. Existing all-human reservations and client payloads are unchanged.
PurrNet verifies the credential before
spawning. Seat order alternates Cyan and Orange. Carriers use individual signed
seat numbers. Scoring uses the sign alone. Each side shares a first-to-two
Dyson score. Allies cannot damage each other. A leaver drops the ball, play
continues and a returning player with the original credential keeps the same
seat. Clients cannot publish results.

The isolated v23 route requires a matched Rift Rings client and
server. Its director adds a server-owned ring snapshot and dropped-ring list.
Never mix earlier development binaries with this candidate. The released
v21 and v22 protocols, RPCs, saves and routes are unchanged. Team tickets,
rooms and allocations carry a mode of `dyson` (default) or `rift`. A code
join inherits the host's mode. Only the allocator sets `BOUNDARY_MODE=rift`
on dedicated servers. Clients never send pickup, inventory or victory claims.

The queue and private rooms use 15-second membership leases. A public match
starts when all slots fill. Dyson and Rift Rings match separately at either size.
In public 2v2, after 90 seconds for the oldest live ticket, the allocator keeps the waiting
humans and fills open seats with server-controlled CPUs. It never replaces
departures during play. Build 31 opts into a hosted CPU after 90 seconds in public 1v1 when ASCENT_REWARDS is enabled and a server slot is available. Only the allocator sets the CPU name index and difficulty from a private trophy snapshot. Update the v23 Linux image and provisioner before enabling these reservations. BOUNDARY_CPU_NAME and BOUNDARY_CPU_TROPHIES must accompany a two-seat roster ending in cpu. Never pass the settlement key to a client. Older clients and searches that cannot reserve a server keep their unranked local CPU fallback at two minutes.
A private room stays open for up to ten minutes. Start requires the
owner and a full, live roster in the same transaction. A reserved server wins
a simultaneous cancellation. The pool is limited to four active servers.
After provisioning, duplicate reservations are blocked for 30 seconds to
allow connection. Play Again returns to mode selection for a new allocation.

On 2026-12-25 the owner approved the isolated rollout with separate Mac clients
and a local build record. `entropy/v23` runs the Linux AMD64 image tagged
`teams-v23-1.17-b29-20261225-065810`. Only `teamMatch`, `provisionTeamMatch`
and `cleanupTeamMatches` were deployed. The released routes, Firestore rules
and App Store build were unchanged. Physical-device validation remains a
release check. When stopping test deployments early, allow the scheduled
cleanup to release their reservations after the ten-minute allocation window.

Local validation uses Firebase Auth and Firestore emulators on loopback ports
19099 and 18080 with project `demo-boundary-dyson`. Set `GCLOUD_PROJECT`,
`FIREBASE_AUTH_EMULATOR_HOST` and `FIRESTORE_EMULATOR_HOST` accordingly and run
`node --test functions/team-match.test.cjs`. The provider is simulated.
Run `python3 tools/test-team-loopback.py /path/to/Boundary.app` on a macOS
development build for server, two-client, four-client, CPU fill, departure and
reconnect checks. Add `--humans 2 --rendered` to check both the winning and
losing views of a split-screen 2v2 finish. Credentials are generated for each local run.
Use `--rift --rendered` for four clients, `--rift --size 2` for a duel and
`--rift --humans 2` for a mixed team test. With `--rift --rejoin-only`, the
second Cyan player disconnects carrying seven rings and rejoins in the same
seat. Check that the inventory is empty and all seven rings are on the deck.
See [Rift Rings](Docs/RIFT_RINGS.md) for the scoring and manual checks.

Validate both modes, duplicate joins, leaving and concurrent starts on staging
before publishing a Linux server image, creating the new version, or deploying
`teamMatch`, `provisionTeamMatch` and `cleanupTeamMatches`. Test four separate
devices, including a mid-round disconnect and rejoin. Roll back by disabling
new allocations, draining the new pool and returning to the previous client
and its unchanged endpoints. No old documents or images need migration.
