---
summary: "Moves the map's location to a room without moving your character."
syntax:
  - "#TELEPORT room [zone] [noclear]"
categories: [Automapper]
related: ["#WALK", "#LOCATION", "#TRACK", "#WITHLOC", "#RECALL"]
---

`#TELEPORT` is for when the map and the game disagree: you used a teleport spell, were summoned, or want the map to start
somewhere else. It changes where the mapper thinks you are, and sends nothing to the MUD.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room: its number, short name or name, or a `:location`. |
| `zone` | Optional. The zone to look in, by name or number. The current zone is used by default. |
| `noclear` | Optional. Keeps the mapper's queue of moves that were sent but not confirmed yet. Without it the queue is cleared. |

## Details

- Inside [[#WITHLOC]] it moves that location instead of the one that follows your character.
- If the room cannot be found, a warning says so and the location stays as it was.

## Examples

```
#TELEPORT temple Midgaard
```
Puts the map at the room `temple` of the zone Midgaard.

```
#TELEPORT 100 noclear
```
Moves to room 100 and keeps the queued moves.
