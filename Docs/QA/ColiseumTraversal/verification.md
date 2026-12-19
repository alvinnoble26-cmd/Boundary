# Coliseum traversal and ability checks

The December 11 recordings show a fighter catching below a roof, falling through the station perimeter, yellow triangles appearing on the approach, and a grapple pulling toward the void. None of the recordings has an audio track.

## Arena and controls

- The station's former square floor and cross-shaped extensions left gaps between the arms of the cross. The new continuous deck fits the spherical hull and extends through all four portals. Both station connectors join the sides of the approach walkways. Their final spans previously overlapped the walking surface. Unity captures show the [west junction](station-west.jpg), [south junction](station-south.jpg) and [glass from below](glass-from-below.jpg).
- Wall contact previously erased upward velocity on each physics tick. The player now carries upward speed into wall contact. Pressing toward a low roof lip checks shin-height clearance and assists the climb through normal rigidbody movement. Solid overhead cover still blocks the capsule.
- The grapple now stores segmented deck hits in the same coordinate frame it uses to resolve them. Empty space between the flagship suspension strands used to register as a hit against their convex collision hull. Both the local target check and server validation exclude that hull.
- A normal human blaster press adds 8 units/s along the aim direction to the carrier's world velocity. The owner plays the discharge and moves the displayed sun immediately. The server handles possession, collisions, scoring and the 54.4-unit range cap.
- The Well button deploys the orb. The fire stage sends the captured material and a visible plasma core toward the crosshair, with a discharge, debris scatter and impact sound. Orbiting debris does not intercept the aiming ray. One accepted hit per volley applies 12–36 damage and a 5–12 units/s push according to charge.
- Dyson generation checks from above the skyline, requires scoring-sphere clearance, then checks for adjacent standable ground, headroom and a clear shot from the approach.

## Manual verification

1. Approach each station doorway and walk along the inside perimeter. Look up through a blue floor from below. Strafe across the west and south walkway junctions and look back toward the station.
2. Jump toward a roof with its lip around waist height and continue pressing forward. Grapple a flat deck from below and verify the cable stays at its hit point.
3. Fire the sun from a standstill, then while strafing and jumping. Check the discharge on the owner's screen and one shot on the guest's screen. Grab it again within reach.
4. Deploy Well, aim past the debris at a wall or opponent, and fire. Check the moving core, the impact sound and one hit per target. Restart the round and inspect the roof approach to the next Dyson.

## Implementation and rollout

Arena changes live in ColiseumLandmarks.cs, ColiseumGeometry.cs, ColiseumSurface.shader and the rebuilt ColiseumStructureFaces.bytes. PlayerMovement.cs and PlayerMovementColiseum.cs handle wall contact and ledge clearance. ColiseumCosmicAbility.cs, PlayerAbilities.cs and VoidFlagshipController.cs handle grapple anchor frames and the suspension hull. BoundaryMatchController.Overthrow.cs, StarBowView.cs, StarMatchState.cs and DysonObjectiveView.cs cover spawn validation and the owner/server shot handoff. PlayerAbilities.CosmicFields.cs, CityFractureWorld.cs, CosmicFieldVisual.cs and AbilityFeedback.cs implement Well aiming, hit response, sound and visuals.

The change uses existing RPC signatures and replicated fields. Online rollout requires a matching client, Linux dedicated-server rebuild, new container image and Edgegap version update. Firebase requires no deployment. Physical phones, headphones, adverse network latency and production servers were outside this verification.

## Results in Unity 6000.3.6f1

- EditMode passed 46 StarMatchTests and CityFractureTests cases, four connector and segmented-anchor checks, and the separate EditorSolidColliderAudit bake.
- Graphical PlayMode passed all nine in the final run. FourStationEntrances checked 3,120 floor points and all four approaches. PlayerClimbsOntoLowRoofLip exercised real player motion. TouchFiresBlasterOnPress and KeyboardGrabsAndThrowsStarBall covered input. FallingGrappleKeepsConfirmedAnchor, FallingGrappleRejectsRearAnchor and GrappleAcrossTerraces covered grapple targeting and movement. GravityWellBendsAnAirborneStarBall checked the redirected volley and one damage event. DysonSpawnsOnDistantRoofsAtDifferentHeights checked eight successive spawns.
- The macOS Development Player built successfully. The rendered host and guest test with reconnect passed in round epoch 528. Both peers agreed on possession, two scores and the final result.
