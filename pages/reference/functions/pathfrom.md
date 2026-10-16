---
summary: Returns the speedwalk path from one room to another.
syntax:
  - "%pathfrom([from,] to)"
categories: [Paths, Speedwalking, Automapper]
related: ["%walk", "%pathexpand", "%pathcompress", "%pathreverse", "#WALK"]
---

`%pathfrom` returns the cheapest path between two rooms of the map as a speedwalk string, without walking it. With one
argument it starts from the room the mapper has you in, which makes it the same as [[%walk]].

## Parameters

| Parameter | Description |
|---|---|
| `from` | Optional. The room to start from: its number, short name or name. Without it, the current room. |
| `to` | The room to go to, in the same forms. When you give only one argument, this is it. |

## Details

- Returns the path, such as `3n2e`, ready for [[#PATH]] or for the speedwalk character.
- Returns an empty string when either room cannot be found, when the mapper does not know where you are (for the
  one-argument form), or when there is no way between the rooms.
- Nothing is sent to the MUD.

## Examples

```
#SHOW %pathfrom(temple)
```
Shows the path from the current room to the room with the short name `temple`.

```
#SHOW %pathfrom(1234, 5678)
```
Shows the path from room 1234 to room 5678.
