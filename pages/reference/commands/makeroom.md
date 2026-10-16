---
summary: "Creates a new room on the map in a direction from the current room, links it and moves you there."
syntax:
  - "#MAKEROOM [direction [name [description]]]"
categories: [Automapper]
related: ["#MOVE", "#MAP", "#MERGE", "#LOOK", "#TAG", "#DOOR"]
---

`#MAKEROOM` adds a room to the map by hand. It places the room next to the current one, links the two with exits both ways,
and makes the new room the current room. Use it when the mapper has not made a room on its own, for example because a
move failed to be recognised.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | Optional. The direction to build in: `n`, `e`, `up` and so on. For a non-standard exit, give three parts separated by `\|`: the command that enters the room, the map direction to place it in, and optionally the command that goes back. The return command is the same as the first if left out. |
| `name` | Optional. The room's name. |
| `description` | Optional. The room's description. |

## Details

- With no arguments, it uses the direction at the top of the mapper's queue and fills in the name, description and exits
  captured from the MUD. This forces a room to be made when the mapper is stuck.
- A warning is shown if the room cannot be made: no direction is queued, the direction is not understood, or there is no
  current room.
- Like every change to the map, it needs Edit map to be on.

## Examples

```
#MAKE n {Temple} {You are in the temple}
```
Makes a room north of here with that name and description.

```
#MAKE "enter|e|exit" {Closet} {You are in a dark closet}
```
Makes a room to the east that you reach with `enter`, and leave with `exit`.

```
#MAKEROOM
```
Makes the room for the move you just tried.
