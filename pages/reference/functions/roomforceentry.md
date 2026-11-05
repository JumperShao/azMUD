---
summary: Returns or sets whether a room is Force Entry, so a move into it needs no room text to confirm.
syntax:
  - "%roomforceentry([room [, flag]])"
categories: [Rooms, Automapper, Speedwalking]
related: ["%roomdonotenter", "%roompause", "%roomkind", "%roomtype", "#WALK"]
---

Some rooms never show their text when you enter, so the mapper cannot tell that the move worked. A Force Entry room is
one where the mapper accepts the move at once without waiting for the room text. `%roomforceentry` tells you whether a
room is marked and marks or clears it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `flag` | Optional. 1 marks the room Force Entry, 0 clears the mark. Without it, the mark is only read. |

## Details

- Returns 1 when the room is Force Entry and 0 when it is not, after any change you made. Returns an empty string
  when there is no such room.
- Changing the mark changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomforceentry()
```
Shows 1 or 0 for the current room.

```
#CALL %roomforceentry(:Maze1, 1)
```
Marks the room at the location `Maze1` Force Entry.

## Differences from cMUD

- cMUD keeps this mark as 64 added to the number [[%roomkind]] returns. `%roomforceentry` is azMUD's way to read and set
  it on its own.
