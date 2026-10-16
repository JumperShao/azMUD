---
summary: Returns the direction the mapper has queued next.
syntax:
  - "%lastdir()"
categories: [Automapper, Speedwalking]
related: ["%nextdir", "%inwalk", "#NODIR", "#DOOR"]
---

`%lastdir` returns the next move waiting in the mapper's queue of directions, that is, the move that was last sent
and has not been confirmed yet. Use it to react when the MUD refuses a move.

## Details

- Returns the direction, or an empty string when the queue is empty or no map is open.

## Examples

```
#TRIGGER {The door is closed} {#DOOR %lastdir;#NODIR}
```
Opens the door in the direction you just tried, and takes that move off the mapper's queue.
