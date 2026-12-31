# Rift Rings

Choose Rift Rings in Multiplayer, then find or host a 1v1 or 2v2 match.
Joining a room by code adopts its mode. In Practice, select Dyson or Rift Rings directly, then choose 1v1 or 2v2 vs CPU.
Playground and the Star Ball tutorial keep their existing rules.

## How to win

Collect at least ten rings and hold a clear lead for twenty seconds.
Teammates pool their scores, but each player carries their own rings.
Gaining more rings while ahead keeps the clock running. A tie or a drop below
ten cancels the clock. The next qualifying lead starts a fresh twenty seconds.

Throughout that twenty-second hold, every player can see the other active
fighters through walls. Cyan and orange outlines pulse together and stay
bright at long range. Turning off screen flashes or motion keeps them
steady. A tie, a lost qualifying lead or the end of the countdown restores
normal visibility. Respawning fighters stay hidden until they return.

At 10 seconds the dial springs forward with a rising chime. At 5 seconds
the dial and chevrons pulse twice with a sharper double alarm.
At 3, 2 and 1 seconds, the clock grows and plays a louder two-hit warning
that rises in pitch each second. The leader's color frames HOLD THE LEAD or
STOP THE HOLD. Losing the lead stops the warning immediately. The enlarged
number and callout remain visible with motion and screen flashes disabled.

The server randomly assigns two of every five regular spawns to intact district
roofs (40%). The other three use the shuffled pool of twenty permanent jade
landings. Each placement has a five-second violet preview. When the ring turns
gold, standing within the pickup circle collects it.

Destroying the roof under a preview or live ring moves it to another intact
roof and restarts the preview. This replacement keeps the same spawn slot and
leaves the hold clock and scores alone. If no suitable roof remains, the ring
uses a permanent landing. Those landings survive damage to nearby walkways.
The tutorial keeps its fixed locations.

The server checks the player's horizontal center against the landing radius
(3.6 meters, or 2.3 meters on the second tutorial pad) and still checks
height and cover. Dropped rings keep their contact pickup. A platform pickup starts the next
preview, including after ten rings. A marker stays visible through buildings
and changes to a directional arrow off screen.

Combat deaths scatter the carrier's rings. Anyone can recover them on contact
after the landing animation. Void falls give the carrier's rings to the other
side. Two opponents split them evenly, with any extra going to the player
holding fewer. A sole opponent receives all of them. A disconnect leaves
the rings on the deck and the player can reclaim their seat with empty hands.

## Multiplayer checks

1. Open Boot on two local clients using a matched test server and allocator.
   Host a Rift Rings duel and join by code from the Dyson card. Check the mode,
   roster and start control. In a separate search, verify different modes never pair.
2. Watch a preview from behind a building. Stand on it before it opens. Confirm
   both views show one pickup at activation, a new preview and a ring orbiting
   the carrier. Verify pickup, beacon, drop and countdown audio.
   Stand on opposite sides of a building and start a hold. Check that both
   clients see the other fighter through cover for the full countdown and
   lose the reveal on a tie. Restart the hold with screen flashes off on
   one client and check that only that client sees a steady outline.
3. Repeat in 2v2 with four clients. Split ten rings 3 and 7. Eliminate the
   seven-ring carrier. Verify the other three stay with the teammate, the hold
   stops and either team can collect each drop only once. Repeat with a void
   fall and check the 4 and 3 transfer against the previous opponent counts.
4. Reach 10–9. Check for the chime at 10, double pulse at 5 and alarms at 3, 2
   and 1, with opposite instructions and the same clock. Tie at 10–10 during
   the final second and confirm the warning stops and the dial resets.
   Reach 11–10 and hold the lead. Check both winners dance, each side sees
   the correct result and the next round starts with empty inventories.

The server resolves contact, loss, countdown and victory. Clients display the
signed seat counts, absolute deadlines and loose ring records. Pickup and loss
events only drive local feedback. The standalone test scripts player positions
and the combat hit while physics, replication and deadlines run in real time.
