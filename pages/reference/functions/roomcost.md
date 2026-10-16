---
summary: Returns or sets the cost of entering a room, which paths use to choose the shortest route.
syntax:
  - "%roomcost([room [, cost]])"
categories: [Rooms, Automapper, Speedwalking]
related: ["%roomdonotenter", "%roomforceentry", "#WALK", "%walk", "%pathfrom"]
---

Each room has a cost for entering it. `#WALK` and `%walk` add up the costs to find the cheapest path, so a high cost
steers walks around a room and a low one draws them through it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `cost` | Optional. The new cost. Without it, the cost is only read. |

## Details

- Without `cost`, returns the cost as a number (0 or 1 is the normal cost). Returns an empty string when there is no
  such room.
- With `cost`, sets it and returns the value you gave.
- A room marked Do Not Enter has the cost 2147483647. Setting any other cost clears that mark. See
  [[%roomdonotenter]].
- Setting the cost changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomcost()
```
Shows the cost of the current room.

```
#CALL %roomcost(, 20)
```
Makes walks avoid the current room unless it is the only way.
