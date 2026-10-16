---
summary: Returns the exits of a room as a list of directions, or sets which exits it has.
syntax:
  - "%roomexit([room [, exits]])"
categories: [Rooms, Exits, Automapper]
related: ["%roomlink", "%roomportal", "%reversedir", "%doorname", "%expandlist"]
---

`%roomexit` lists the directions you can leave a room by, as the map knows them. With a list, it changes which exits
the room has.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `exits` | Optional. The exits the room should have, as direction letters separated by `|` (`n|e|s`). Without it, the exits are only read. |

## Details

- Without `exits`, returns the room's exits as a list separated by `|`, each as its direction letter (`n`, `e`, `u`
  and so on, as your direction settings define). An exit that is a command and not a direction, such as `enter portal`,
  is listed as its command. Hidden exits are left out and each exit is listed once. Returns an empty string when there
  is no such room.
- With `exits`, the room gets an exit stub in each direction listed that it lacks, and loses the stubs of
  directions not listed. Exits that already lead to another room are kept. Returns the text you gave.
- A direction can be given as its letter or its name (`north`).
- Setting exits changes the map, so Edit map has to be on.

## Examples

```
#SHOW %expandlist(%roomexit(), ", ")
```
Shows the current room's exits, for example `n, e`.

```
#ST {Room: %roomname()  Exits: %expandlist(%roomexit(), ", ")}
```
Shows the room name and exits in the status bar.

```
#CALL %roomexit(, "n|e|s")
```
Gives the current room exits to the north, east and south.
