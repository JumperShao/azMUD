---
summary: "Moves the map position to the map's start (recall) room. The MUD is not told."
syntax:
  - "#RECALL"
categories: [Automapper]
related: ["#TELEPORT", "#WALK", "#PORTAL", "#QUEUE"]
---

`#RECALL` puts the mapper's idea of where you are on the map's start location, the room set with Set start location.
It only changes the map. Nothing is sent to the MUD, so use it in a script that also sends the MUD's real recall
command, or when you know the game has just moved you there.

## Details

- If the map has no start location, a warning says so and the position is unchanged.
- To make the map follow a real teleport to any room, use [[#TELEPORT]].

## Examples

```
#ALIAS rc {recall;#RECALL}
```
Sends the MUD's `recall` command, and moves the map position to the start room.

## Differences from cMUD

None.
