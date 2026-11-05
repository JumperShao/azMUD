---
summary: Returns or sets whether a room pauses a speedwalk that reaches it.
syntax:
  - "%roompause([room])"
  - "%roompause(room, 0|1)"
categories: [Rooms, Speedwalking, Automapper]
related: ["#WALK", "#STEP", "%walkactive", "%roomforceentry", "%roomdonotenter", "%roomkind"]
---

A room can be marked *Pause when speedwalking* (a check box in Room Properties). A mapper walk that reaches such a room
stops there until you carry on with [[#STEP]] or `%walkactive(1)`. Use it before a door you must open, a
shopkeeper you must pay or a place where you want to look around. `%roompause` reads and sets that mark.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `value` | Optional. `1` turns the mark on and `0` turns it off. Without it the function only reads. |

## Details

- Returns `1` when the room is marked and `0` when it is not. An empty string means there is no such room.
- Setting returns the new state.
- Setting changes the map, so Edit map must be on. Reading works at any time.
- While a walk waits in a Pause room [[%walkactive]] is `0`. `onWalkPause` is raised when the walk stops and `onWalkResume`
  when it goes on.

## Examples

```
#CALL %roompause(:Gate, 1)
```
Makes walks pause at the room the `Gate` marker points to.

```
#IF (%roompause()) {#SHOW Walks pause here}
```
Tests the current room.

## Differences from cMUD

- `%roompause` is azMUD's own. cMUD keeps the mark as bit 512 of the room's flags, which scripts cannot reach through
  `%roomkind`.
