# Phase 2 spatial audio manifest

The mix uses world-positioned cues for actions with spatial gameplay meaning. The timing column identifies the existing or intended trigger. Leave the duration cell empty to let ElevenLabs choose the duration.

The current city mix uses short mono WAVs in `Assets/Game/Resources/Boundary`.
`DashRush` plays on dash. `SliceCut` plays on a tap and `SliceWave` on crescent
release. `StoneChip`, `StoneCrush` and `StoneThud` cover masonry sounds.
`GlassBreak` plays on fracture and `GlassTick` on glass contact. Piece spawns
are silent. The original bank entries below remain available for legacy uses.

`DeathImpact` is a mono ElevenLabs elimination effect with a low armor hit and a
descending rumble. The local player hears it once on death. The arrival cue
remains separate. The four-second arena warning uses the existing horizon cue.

| Path | Timing | Integration | Duration (seconds) | Prompt |
|---|---|---|---|---|
| Assets/SFX/sfx_tile_fracture_impact.mp3 | Confirmed tile fracture | CityFractureEffects.cs, structureShatter | 1.2 | A heavy paving tile snaps with a sharp concrete crack and a low structural thump. |
| Assets/SFX/sfx_medium_chunk_scatter.mp3 | Debris dispersal | CityFractureEffects.cs, debrisScatter | 1.7 | Several medium concrete chunks skitter and clatter across hard stone, quickly settling. |
| Assets/SFX/sfx_hero_slab_land.mp3 | Solid slab landing | CityFractureEffects.cs, debrisImpact | 1.2 | One massive concrete slab slams flat onto pavement, a weighty low hit with a tiny grit tail. |
| Assets/SFX/sfx_echo_activate.mp3 | Echo activation | ColiseumAudio.cs, echoActivate, with existing Echo clip as fallback | 0.8 | A short sci-fi temporal marker appears with a bright two-tone outward pulse. |
| Assets/SFX/sfx_echo_recall.mp3 | Echo recall | ColiseumAudio.cs, echoRecall, with existing Echo clip as fallback | 1.0 | A quick reversed temporal rush snaps inward into a solid sci-fi arrival click. |
| Assets/SFX/sfx_echo_expire.mp3 | Echo expiry | ColiseumAudio.cs, echoExpire, with existing Echo clip as fallback | 0.8 | A holographic temporal marker fizzles away in a soft descending electronic chirp. |
| Assets/SFX/sfx_wormhole_arrival.mp3 | Confirmed teleport arrival | ColiseumAudio.cs, wormholeArrival, with existing teleport cue as fallback | 1.1 | A compact wormhole arrival, a compressed spatial pop followed by a short bass pulse. |
| Assets/SFX/sfx_magnetar_pole.mp3 | Pole attachment | ColiseumAudio.cs, polePlant | 0.8 | A compact magnet clamps onto hard metal with a click and short electrical crackle. |
| Assets/SFX/sfx_magnetar_surge.mp3 | Arc release | ColiseumAudio.cs, poleSurge | 1.1 | A single high-voltage magnetic arc lashes between two poles with a sharp electric snap. |
| Assets/SFX/sfx_ability_slice.mp3 | Confirmed Slice swing | ColiseumAudio.cs, sliceSwing, with existing serialized swing cue as fallback | 0.6 | One fast clean energy blade swing, a thin bright cutting whoosh with a sharp attack. |
| Assets/SFX/sfx_gravity_well_release.mp3 | Replicated held debris launch | ColiseumAudio.cs, gravityWellRelease, through the pooled scatter emitter | 1.3 | A compressed gravity pulse releases a burst of held rubble in a rapid outward rush. |
| Assets/SFX/sfx_spatial_platform_bank.mp3 | Confirmed Star Ball ricochet | BoundaryMatchController.Overthrow.cs, objective contact | 0.7 | A dense energy ball ricochets off a metal platform with a bright metallic ping and tight rubbery thock. |
| Assets/SFX/sfx_white_dwarf_collapse.mp3 | Collapse | ColiseumAudio.cs, dwarfCollapse | 1.8 | A compact stellar object implodes, a short inward sweep ending in a deep pressure hit. |
| Assets/SFX/sfx_accretion_jet_charge.mp3 | Warning | ColiseumAudio.cs, jetCharge | 6.0 | A continuous six-second orbital energy jet warning. An electronic whine starts immediately, rises through the entire charge, and cuts cleanly before firing. |
| Assets/SFX/sfx_accretion_jet_impact.mp3 | Strike | ColiseumAudio.cs, jetImpact | 1.4 | A concentrated orbital energy jet strikes with an immediate bass impact and sharp plasma crack. |
| Assets/SFX/sfx_dyson_score.mp3 | Once per replicated ignition | DysonObjectiveView.cs, ignition timestamp guard | 1.6 | A sci-fi reactor ignites once with a decisive low pulse and a bright rising metallic resonance. |

Each prompt receives the same final direction. Dry, isolated game sound effect. No music, speech, or room reverb.
