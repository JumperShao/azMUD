---
summary: Returns or sets where a room's exit in a direction leads.
syntax:
  - "%roomlink(room, direction)"
  - "%roomlink(room, direction, destination [, reverse-direction])"
categories: [Rooms, Exits, Automapper]
related: ["%roomportal", "%roomexit", "%roommode", "%doorname"]
---

`%roomlink` reads or changes the link that leaves a room in one direction. It is how a script builds or repairs part
of the map, or follows the map from room to room.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room the exit leaves from: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Leave it empty for the current room. |
| `direction` | The exit's direction: a direction character (`n`, `se`, `u`) or the name of a non-standard exit. |
| `destination` | Optional. Where the link goes: a room number, short name or name. `-1` deletes the link, `-2` makes an unexplored (unknown) exit, `-3` links the room back to itself. Without it the function only reads. |
| `reverse-direction` | Optional. The direction of the link coming back from the destination. It defaults to the opposite of `direction`. |

## Details

- Reading returns the number of the room the exit leads to (per [[%roommode]]), `-2` for an unexplored exit, and `-1`
  when the room has no exit that way.
- Setting to a room makes a two-way link: the exit from `room` in `direction`, and the exit back from the destination in the
  reverse direction. An existing link in that direction is replaced. A destination that does not exist changes nothing.
- A direction aMUD does not know changes nothing.
- The function returns what the link reads as afterwards, so `%roomlink(3, n, 4)` returns `4`.
- Setting changes the map, so Edit map must be on. Reading works at any time.
- For exits with a command of their own (`enter portal`), see [[%roomportal]].

## Examples

```
#SHOW %roomlink(, n)
```
Shows the room north of the current room, or `-1` when there is no exit that way.

```
#CALL %roomlink(3, n, 4)
```
Links room 3 north to room 4, and room 4 south to room 3.

```
#CALL %roomlink(3, d, -2)
```
Marks the down exit of room 3 as unexplored.

```
#CALL %roomlink(3, d, -1)
```
Deletes it.

## Differences from cMUD

- None. With room mode 1 aMUD, like cMUD, returns room keys instead of vNums.
