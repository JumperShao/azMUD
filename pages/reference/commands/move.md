---
summary: "Moves the mapper one room in a direction, without sending anything to the MUD."
syntax:
  - "#MOVE direction"
categories: [Automapper]
related: ["#MAP", "#WALK", "#LOCATION", "#NODIR"]
---

`#MOVE` changes which room the mapper thinks you are in, following the exit in that direction. It does not send the
direction and does not record it in a path. Use [[#MAP]] to record it as well.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | The direction to follow, such as `north`. |

## Examples

```
#MOVE north
```
Moves the map's position north.
