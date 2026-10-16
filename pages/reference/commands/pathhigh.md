---
summary: "Highlights a path on the map, from a room or from where you are."
syntax:
  - "#PATHHIGH path [room]"
categories: [Automapper, Paths]
related: ["#PATH", "#WALK", "#RETRACE"]
---

`#PATHHIGH` shows on the map where a path would take you, without walking it. It is useful to check a stored path, or to
see where a speedwalk such as `3ne` ends.

## Parameters

| Parameter | Description |
|---|---|
| `path` | A speedwalk (`3ne`) or the name of a stored path. |
| `room` | Optional. The room to start from, by number, short name or name. Without it the path starts in the current room. |

## Details

- The highlight follows the map's links one step at a time. A step with no link on the map ends the highlight there.
- If the start room cannot be found, nothing is highlighted.

## Examples

```
#PATHHIGH 3ne
```
Highlights the route three steps north then one east from the current room.

```
#PATHHIGH shop 2
```
Highlights the stored path `shop` as if you stood in room 2.

## Differences from cMUD

None.
