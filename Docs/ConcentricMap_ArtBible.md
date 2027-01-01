# Concentric city art bible and mobility blueprint

## Reference on disk

The supplied final attachment and the repository copy show the same composition. The file used for pixel sampling and direct comparison is [ConcentricMap_Ref.jpeg](Reference/ConcentricMap_Ref.jpeg), a 1376 × 768 image. The SHA-256 of the version inspected is `f3fe3b4c0096b80896a0c383b956728a73f9f8b4c8104df6c1806f0497a64a6b`.

The cyan aperture sits high in a crown-tipped tower on the left. The luminous orange span cuts diagonally across a darker transit line with windowed cars. The right-hand skyline contains a large magenta sphere with tracks entering its side. Near the bottom of the frame, a bright accretion band crosses in front of the dark vortex, framed by chipped, tilted masonry. These intersections and overlapping silhouettes give the view depth. Use this arrangement as the main vista. The full orbital track and the three descending traversal tiers extend the playable space outside that view. The 3D scale and distances below come from the movement design.

The review camera sits at (−37, 58, −264), looks toward (−37, 20, −104) and uses a 48° vertical field of view at 1376 × 768. Before occlusion, the world-space vortex axis projects to approximately (797, 638). Keep the near promenade open enough to see the dark core and the luminous foreground band. Preserve two distinct diagonals where the orange span and transit guideway cross. The circular-window tower and segmented spherical terminal should be identifiable in a 344-pixel-wide thumbnail.

## Sampled palette

Coordinates are pixels from the upper left. Values are per-channel medians of 5 × 5 patches, expressed in display sRGB. Use them as color targets in a captured frame after lighting and tone mapping.

| Surface or light | sRGB | Sample |
| --- | --- | --- |
| Dark outline | `#050A1A` | 78, 709 |
| Obsidian facade | `#101429` | 303, 245 |
| Blue slate | `#161B3C` | 669, 251 |
| Cyan facade strip | `#2CB2D7` | 45, 702 |
| Bright cyan aperture | `#7DFCFF` | 345, 155 |
| Bridge deck | `#FC8D4F` | 611, 319 |
| Vortex rim | `#FCDFC8` | 744, 573 |
| Hot accretion band | `#FCECE5` | 742, 662 |
| Deep violet sky | `#1C0E30` | 55, 46 |
| Right-hand sphere highlight visible in the reference | `#F540F0` | 1093, 81 |

Keep window strips narrow enough to leave most of each tower face dark. At mobile resolution, a tower should still be recognizable by its crown, angle and outer contour when its windows occupy only a few pixels. The vortex needs a dark center, a near-side band that crosses its face, and an upper lensed arc. Reserve the palest highlights for that band. The bridge has a dark underside and crisp joints along its orange deck.

## Gameplay dimensions

The original stadium uses a 106-unit outer boundary radius. The city keeps the fivefold horizontal arena area by multiplying that radius by √5, giving 237.02 units and a 474.05-unit match diameter. The outer walkable promenade ends at radius 216, inside that boundary.

The origin is the vortex axis. Y is height, radial distances are Unity units, and angles increase clockwise from +Z toward +X. All dimensions in this table are engineering choices. They cannot be measured from a single perspective image without a scale reference.

| Destination | Built position | What a player can do there |
| --- | --- | --- |
| Outer promenade and glass atriums | Radius 182–216, deck Y 12 | Circle the rim on foot. Run through a two-exit atrium and see an approaching player before choosing an exit. |
| Upper middle terrace | Radius 136–152, deck Y 5 | Take the longer protected curve or commit to an exposed radial crossing. |
| Lower middle terrace | Radius 92–110, deck Y −3 | Board from an accessible dock, or reach an inner slab on foot. |
| Orbital Hover-Bus | Orbit radius 119.8, deck Y −7 | Move around the bowl beneath radial crossings. Eight stops midway between radials give riders time to choose their exit. |
| Inner slabs | Main landings near radius 55, Y −10. Smaller inward landings at radii 43 and 33, Y −12 and −14 | Trade space for a shorter escape route or a direct launch back toward the terraces. |
| Abyss | Existing city kill plane Y −64 | Read a fall from any tier. The bright disk is scenery below the lethal plane. |

Between the eight inner junctions, 24 walkable slabs use four broken-floor silhouettes. Their split prongs, clipped wings and stepped ledges add usable floor outside the original jump path. Each visible extension uses the same support triangles on the client and the server.

Eight radial crossings, 45° apart, join the three tiers. Outside the south court, framed glass at each inward approach beside the solid center lane lets a runner look through the outer tread and the middle fascia to time a passing coach. Dark shoulder strips and cyan markers identify the supported glass edge. Keep their walking surfaces continuous. A roof rider passing beneath a crossing needs the full standing capsule and camera clearance. The collision envelope of an atrium should follow its floors, pillars and walls, leaving both doorway volumes open.

The upper orange skybridge runs between (−89, 43.2, −59.6) and (8.3, 31.4, −212). The inner lift and station galleries reach the high span. The outer end overlooks the south court, where a single layer of breakable patterned alloy replaces the glass promenade from 168.75° to 208.125°. Keep the middle approach clear of towers. A separate inclined transit spur links the outer promenade to the west entrance of the spherical station. Three lower orbital buses stop eight times per 54.4-second lap, with 2.5 seconds to board at each berth. Three station express buses take 5⅓ seconds between terminals and dwell for 2.8 seconds at each end before returning via the skyline. Each line staggers its buses by one third of a cycle. Gold, magenta and violet marker lights distinguish them. Seven pedestrian ramps join the station to the terraces. Two more connect to the high bridge. Each has one straight incline 5.9 m wide. Choose a branch on the flat landing at the north, south or east door. The southern pair lands west of the hanging facade to keep both slopes clear. The access ramps use blue-black obsidian decks, 2.25 m deep cladding, cyan edge lights and uphill chevrons, and recessed trusses beneath the longer spans. Short aprons match the high bridge edge. The terrace landings sit 0.12 m above the receiving deck. The client and server reconstruct coach positions from the same transit epoch. Release both together when changing line timings or walkway collision so both peers see the same boarding surfaces. The transit epoch and grapple RPC payloads are unchanged.

## Towers around the void

The four jump-pad approaches inside the void add 12 buildings and 16 separate recovery platforms. At each pad a low catch leads up to an inner roof, then splits into two paths over the flanking roofs and outer platforms. One path joins an existing cantilever and the other uses a new exit step at radius 48. Keep the center open inside radius 10.

Each recovery tower has its own footprint, rotation and length below the roof. Twin prongs, stepped keels and narrow waists distinguish the silhouettes. The level roofs stay centered on the original jumps. These towers and the surrounding inner buildings share a near-black alloy with a subtle violet tint. Reserve cyan for small windows and landing guides. The northeast and southwest towers lean in opposite directions under level breakable caps. Keep the landing centers free of raised trim.

The other infill districts have 64 additional buildings. Eighteen inner buildings lean 14° to 70° toward the void, with foundations at different elevations between −23 and +1 units. Twenty-one upright buildings fill gaps in the middle band and eleven extend the outer skyline. Five staggered towers flank the south court in place of the atrium and outer lift. Nine more form rooftop shortcuts to the station. Keep each station roof within a normal jump of an approach. Setbacks, forked spires, overhangs, stepped crowns and lantern roofs use obsidian, slate, dark edging and metal for walls and crowns. Keep saturated colors on window lights and thin accents. Vary window spacing, illuminated strips, braces and rooftop masts. The sites are fixed so every client and server uses the same collision geometry. Keep the walking ring, pad trajectories and sightlines open when tuning them.

Window banks, neon trim and hull panels break together. The server checks support from the foundation of each tower or the ceiling of a hanging stack. A severed section drops as irregular slabs. Broad pieces can support a fighter, and a slab falls again if its support breaks. Star Flare uses a 5 m structural radius to spare adjacent floors and pushes loose debris outward once per cast. Its fighter and Star Ball ranges are unchanged. The 32 physical slots prioritize direct hits and reserve space for falling sections. Extra chips are visual only. Each solid piece varies its sound with its material, size, speed and fracture seed.

The new buildings and cladding change panel numbering. Use matching client and dedicated server builds in a separate matchmaking version. Keep the previous version available to released clients. No RPC or saved loadout format changed.

## Player scale and route choices

The 10% speed increase raises the movement cap from 22.5 to 24.75 units/s. Jump impulses are unchanged. The normal jump impulse is 22.95, and the upward and sideways wall jump settings are both 22.5. Player gravity is 35 units/s² downward, and the project gravity remains 30. The player mass is 1.3 and the character scale is 1.3. Physics runs in 0.02-second steps. Use the actual capsule for route checks because drag, speed caps, ceilings and pad endpoints affect the landing. The rail speed multiplier remains 1.5.

| Route or device | Purpose | Acceptance observation |
| --- | --- | --- |
| Orange radial bridge | Fastest direct route, with long sightlines | Walk the full route in each direction without jumping over a seam. Vault onto transit only at an open, marked edge. |
| Orbital Hover-Bus | Predictable interception with a lower approach | Board from a dock, remain on the floor or roof through 360°, pass beneath all bridge crossings, then exit under ordinary movement. |
| Station express | Intercept another player by riding to the sphere or running along the adjacent guideway | Board at both ends. Confirm the incline, open sides, walkable roof and collision-free transfer into the terminal. |
| Temporary speed rail | Commit to a timed burst along the ring | A visible charge builds before the rail opens. A real fighter gains speed only through eligible contact and returns to ordinary movement after leaving the boost. |
| Calibrated jump pad | Cross the central void between opposite inner bridgeheads | Land on the marked platform with the real player body. Measure the endpoint and camera headroom for every pad. |

Four inward-facing jump pads on the inner bridgeheads cross the central void in opposite pairs. These are the only launch pads. The outward drift lanes and corkscrew lifts have been removed. The spokes lead to the timed rails. A second route takes the orange span → safe boarding point → bus → atrium shortcut. Compare arrival times between an interception and a full bus ride with matched starting positions.

## Capture and verification

Use a wide rim-to-core overview, player-height views at each tier, the inside of an atrium looking out, and the bus roof passing under a bridge. Compare unedited Game frames to the original JPEG. The ten review criteria are composition, depth between tiers, tower silhouettes, dark outlines, facade and glass readability, bridge appearance, floating slab shapes, vortex structure, lighting and palette, and route readability at phone size. Record the camera pose and physical evidence for every score. The reference cannot establish a numeric target for unseen geometry.

Record PlayMode results independently of art scores. For mobile performance, report the physical device, resolution, build, median and 95th-percentile frame times, and errors over a complete lap. Editor timings and a phone-shaped Game view are separate measurements. Use the accompanying verification report for the results of actual runs.

## Tuning during a Practice run

Use **Boundary → Concentric City → Select lighting settings** to open the persistent [city lighting preset](../Assets/Game/Resources/Boundary/ColiseumLightingSettings.asset). The Inspector updates a running map and saves the settings for the next session. It controls exposure (+0.8 EV), Bloom intensity (0.22), threshold (1.08) and scatter (0.48), cool silhouette fill (0.38), starlight (0.65) and nebula strength (0.8). For the underlying sky colors, inspect the generated **Coliseum atmosphere → Violet firmament** renderer. Its shader defines the horizon, zenith and dust colors.

On the vortex material, tune **Disk radiance**, **Orbital flow rate** and **Accretion scale**. The high span material exposes **Travel speed** and **Edge radiance**. The vista material exposes **Crown radiance** and **Iris radiance**. Changing these visual properties leaves the platforms and transit paths in place.

Transit timing is authored in `ColiseumHoverBus.cs`. Each orbital leg takes 2.15 seconds with a 2.5-second stop. Three cars share the 37.2-second lap. Five buses serve the outer express. All eight buses have a 20.45 × 7.1 m deck, a 10.8 × 6.1 m roof and a 4.96 m gap between side windows. The orbital line sits 1.2 m closer to the center for clearance. The express runs above the outer promenade on a continuous segmented guide with a separate walking lane.

At the west entrance of the magenta sphere, the dark induction plates and magenta coils charge for the last 1.65 seconds of the 2.8-second stop. The bus jumps up 31 m, braking into the skyline rails. The server carries the riders. Clients reconstruct the charge, pulse and jump from the same transit clock, including after a pause. The plate only launches buses.

The eight rails each have a staggered 5-second boost window in an 8-second cycle. Boost rails carry fighters at 1.5 times their normal movement speed cap, including active speed modifiers when entering the rail. Each void crossing takes 2.8 seconds. The pad endpoints and rail timings live together in `ColiseumMobility.cs`. A jump releases a player from a boost rail. Each jump pad guides the capsule to the opposite inner bridgehead. Rerun the transit, device and clearance suites after changing these dimensions.

### Cinematic pauses

Void holds gameplay for its two-second opening. Dyson holds it until absorption ends (2.75 seconds) or the winning result begins (3.4 seconds, except the immediate Stripes finish). Skipping the camera only affects the local view. Keep the movement vector, active abilities and remaining escape time through the hold.

The server publishes the network thaw deadline and cumulative transit hold through the existing private clock fields. Paired Coliseum builds count held milliseconds to cover variable durations. Legacy Soul modes retain their original fixed break count. The raw PurrNet clock drives the shot and the adjusted match clock drives gameplay. Ship the Coliseum client and server together. No RPC layouts, ability identifiers or released legacy routes change.
