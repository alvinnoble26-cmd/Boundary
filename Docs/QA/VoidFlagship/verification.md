# Central Void Alien Flagship verification

The Coliseum installs one flagship at **(0, 29, 0)** in its runtime arena builder. The 104 m hull spans the central void. Its permanent keel, flight deck, bridge and tether support traversal on the standard Ground layer with the Wall tag. The Dyson keeps its terrace scoring locations. During absorption its visual endpoint is at **(0, 16.5, 0)** between the two horizontal rings.

## Asset and gameplay checks

| Check | Result |
|---|---|
| Blender 5.3 background export | 212 named meshes, four 2048 × 2048 maps, 25,676 maximum concurrently active flagship mesh triangles |
| Unity 6000.3.6f1 PlayMode | All four flagship tests passed in the working project and in an isolated snapshot of the branch change |
| Runtime placement | Repeated map installation produced one ship. A grapple-range ray from the landing reached the ship. The absorption focus cleared a Dyson-sized sphere |
| Fracture | Eight wing plates, two prow sections, two spires and twelve arcs. Repeated hits on the core preserved its collider. Slice, Charge, Hollow, Void and Star Ball checks exercised the server paths. The travelling crescent uses the Slice contact path |
| Pool | Two simultaneous breaks activated ten of thirty preallocated shard slots. The measured 120-step movement and recycle loop allocated zero managed bytes on the test thread |
| Separate-process PurrNet UDP | A standalone macOS server and client tracked both damaged modules through tiers 1, 2 and 3. A second client joined at tier 3, disconnected and rejoined. Both clients restored intact collision on server reset. Client attempts to apply damage were rejected |
| Rendering | Both arena views were captured with the Unity camera. The foreground model, rings and scoring clearance were inspected |

![Deck above the central void](coliseum-deck.jpg)

![Containment rings from below](coliseum-rings.jpg)

## Reproduction

From the project root with Blender and the project editor on the path, run the following commands. The FBX importer assembles the prefab after a changed export. **Boundary → Art → Rebuild Void Flagship** also rebuilds it explicitly.

```sh
blender --background --python-exit-code 1 --python tools/build_void_flagship.py
Unity -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode \
  -testFilter VoidFlagshipVerificationTests -testResults /tmp/flagship-results.xml \
  -logFile /tmp/flagship-playmode.log
```

For a hands-on pass, start two matching Coliseum clients. Grapple from an inner landing onto the bow, climb the deck edge and attach to a ring. Have the other fighter break that segment and confirm the grapple releases on both screens. Score into the terrace Dyson and watch absorption between the lower rings. Rematch and confirm collision returns. On a target phone, profile the frame against the 16.67 ms budget while both players break modules. The paired iPhone was unavailable during verification.

## Runtime and release

The existing server-owned CityPanels dictionary carries eight two-bit module tiers per reserved negative key. A separate reserved key carries the latest core deflection. The city ignores these keys when resolving ordinary panels. Initial state restores colliders without replaying shatters. Reset follows the arena fracture reset. Shard trajectories, particles and audio are local presentation. Existing RPC signatures, packed structs, Firebase models and scoring rules are preserved.

URP, Shader Graph, ProBuilder, WarFX and existing particle textures were present in the project. The flagship uses one opaque URP hull material, a shared particle material with the existing SparkParticle texture, and the ColiseumAudio impact and shatter clips. The render budget above covers the flagship geometry. Device frame timing, touch wall climbing and the released App Store binary still need hands-on validation.

A release enabling this Coliseum needs matching clients, a Linux dedicated-server rebuild, a new container image and an Edgegap version/image update. Firebase deployment is unnecessary. The standalone loopback used macOS. This editor installation contained only macOS playback support. No production services were modified.
