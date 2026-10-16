---
summary: "Adds a direction to the path being recorded and moves the mapper one room that way, without sending anything."
syntax:
  - "#MAP direction [noclear]"
categories: [Automapper, Paths]
related: ["#MOVE", "#MARK", "#BACKUP", "#RETRACE", "#NODIR", "#MAKEROOM"]
---

`#MAP` is for scripts that track movement the mapper cannot see. It records the direction in the path started with
[[#MARK]] (a repeated direction is merged, so `2n` and `n` give `3n`), and moves the mapper's current room one step in that
direction.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | The direction to move: `n`, `north`, `up` or the command of a non-standard exit. |
| `noclear` | Optional. The word `noclear` keeps the mapper's queue of moves. Otherwise the queue is cleared. |

## Details

- Nothing is sent to the MUD. Use [[#MOVE]] to move on the map without recording the step.
- If there is no exit that way on the map, the position does not change.

## Examples

```
#MAP north
```
Records `north` and moves the map north.

```
#TRIGGER {%w leaves (%w)} {#MAP %1}
```
Follows another character as it leaves.
