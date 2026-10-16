---
summary: "Runs commands for each room along a speedwalk path, without moving you."
syntax:
  - "#LMAP path {commands}"
categories: [Automapper, Loops]
related: ["#WALK", "#LOOP", "%roomname", "#LOCATION"]
---

`#LMAP` follows a speedwalk path on the map from the current room, and runs the commands once for each room it reaches.
Nothing is sent to the MUD and you do not move. Use it to look at the rooms on a route before you walk it.

## Parameters

| Parameter | Description |
|---|---|
| `path` | A speedwalk path, such as `3sn` or `2n3e`. |
| `commands` | The commands to run for each room. `%i` is that room's key, which the room functions accept. |

## Details

- The current room is the first one: the path `2n` gives three rooms.
- The path stops at the first step that has no exit on the map.
- Without a map, or when the mapper does not know where you are, nothing runs.

## Examples

```
#LMAP "2n" {#SHOW %roomname(%i)}
```
Shows the name of the current room and of the two rooms north of it.
