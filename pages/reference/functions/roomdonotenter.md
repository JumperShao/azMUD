---
summary: Returns or sets whether a room is Do Not Enter, so that paths avoid it.
syntax:
  - "%roomdonotenter([room [, flag]])"
categories: [Rooms, Automapper, Speedwalking]
related: ["%roomforceentry", "%roompause", "%roomcost", "%roomkind", "%roomtype", "#WALK"]
---

A Do Not Enter room is one that walks and paths keep out of, such as a room with a dangerous creature. `%roomdonotenter`
tells you whether a room is marked, and marks or clears it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `flag` | Optional. 1 marks the room Do Not Enter, 0 clears the mark. Without it, the mark is only read. |

## Details

- Returns 1 when the room is Do Not Enter and 0 when it is not, after any change you made. Returns an empty string
  when there is no such room.
- Paths avoid the room unless it is where they are going.
- The mark is the room's cost: a Do Not Enter room costs 2147483647, as it does in cMUD. Clearing the mark sets the cost
  back to 0, and setting another cost with [[%roomcost]] clears the mark.
- Changing the mark changes the map, so Edit map has to be on.

## Examples

```
#IF (%roomdonotenter(:Party)) {#SAY The party room is closed.}
```
Tests the room at the location `Party`.

```
#CALL %roomdonotenter(, 1)
```
Marks the current room Do Not Enter.

## Differences from cMUD

- cMUD keeps this mark as 128 added to the number [[%roomkind]] returns. `%roomdonotenter` is azMUD's way to read and
  set it on its own.
