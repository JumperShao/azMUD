---
summary: "Puts moves at the front of the mapper's move queue and works the rest of the queue out again."
syntax:
  - "#QUEUE [path]"
categories: [Automapper]
related: ["#TELEPORT", "#MOVE", "#MAP", "#NODIR", "%nextroom"]
---

The mapper keeps a queue of the moves you have sent and not yet seen succeed, and follows them from room to room.
`#QUEUE` changes that queue. It is mostly used in room scripts, for example after [[#TELEPORT]] has moved the map
position, so the moves still waiting are re-aimed at the new place.

## Parameters

| Parameter | Description |
|---|---|
| `path` | Optional. A speedwalk or a stored path. Its moves go to the front of the queue. |

## Details

- Every queued move is then worked out again from the current room: where it starts, which exit it takes and
  which room it should reach. A queued command that is no longer a movement is dropped.
- Without `path`, only the recalculation is done.
- Does nothing without a map.

## Examples

```
#TELEPORT 100 noclear
#QUEUE
```
Moves the map position to room 100 without emptying the queue, then re-aims the queued moves from there.

```
#QUEUE 2n
```
Puts two steps north in front of the queue.

## Differences from cMUD

None.
