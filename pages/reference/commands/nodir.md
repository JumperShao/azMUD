---
summary: "Removes the last move from the mapper's queue, for use when a move fails."
syntax:
  - "#NODIR [flag]"
categories: [Automapper]
related: ["#MOVE", "#MAP", "#OK", "#DOOR"]
---

The mapper queues each move you send and moves on the map when the MUD confirms it. When the MUD says the move did not
work, `#NODIR` takes it out of the queue so that the map does not move.

## Parameters

| Parameter | Description |
|---|---|
| `flag` | Optional. `1` clears the whole queue instead of just the last move. |

## Examples

```
#TRIGGER {^You can't go that direction} {#NODIR}
```
Cancels the move when the MUD refuses it.

```
#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}
```
Records a door in that direction, and cancels the move.
