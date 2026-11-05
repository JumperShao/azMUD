---
summary: Chooses whether the room functions use room keys or vNums, and returns the previous choice.
syntax:
  - "%roommode([mode])"
categories: [Rooms, Automapper]
related: ["%roomkey", "%roomnum", "%roomvnum", "%roomlink", "%walkroom"]
---

A room on the map has two numbers: its key, which is unique on the map, and its vNum, the number the MUD may use for
it and which can repeat in different zones. The room functions take a room number and give room numbers back.
`%roommode` decides which of the two numbers they use.

## Parameters

| Parameter | Description |
|---|---|
| `mode` | Optional. `0` makes the functions use vNums, `1` makes them use room keys. Without it the function only reads. |

## Details

- Returns the mode that was in effect **before** the call. `%roommode()` reads the current mode, and `%roommode(1)`
  switches to keys and returns the mode you just left.
- The mode affects every function that takes or returns a room number: [[%roomname]], [[%roomlink]], [[%walkroom]],
  [[%roomvnum]], [[%destroom]] and the rest. It also decides how `#WALK 1234` reads its number.
- [[%roomkey]] and [[%roomnum]] ignore the mode: they always work from a vNum to a key and from a room to its vNum.
- A room can also be named by its short name or name, which works in either mode.
- The mode applies to the whole map, so it is shared by all your scripts. Restore the old mode when a script changes
  it for a moment.

## Examples

```
#SHOW %roommode()
```
Shows the current mode.

```
$old = %roommode(0)
#SHOW %roomname(1234)
#CALL %roommode($old)
```
Reads the name of the room with vNum 1234, then puts the mode back.

## Differences from cMUD

- azMUD starts a map in mode 1, room keys. Set `%roommode(0)` in a script that expects vNums.
