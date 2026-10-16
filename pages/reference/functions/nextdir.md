---
summary: Returns the next move a speedwalk will send.
syntax:
  - "%nextdir"
categories: [Paths, Speedwalking, Automapper]
related: ["%nextroom", "%lastdir", "#STEP", "#PAUSE", "#WALK", "%walkactive"]
---

`%nextdir` tells you which move the mapper will send next while a walk is under way. It is most useful with a slow walk
that you have stopped with [[#PAUSE]]: [[#STEP]] sends exactly the move that `%nextdir` shows.

## Details

- Returns the next move of the walk in progress (a direction such as `n`, or a command such as `open door`).
- Returns an empty string when no walk is under way and no moves are waiting in the mapper's queue.

## Examples

```
#SHOW Next move: %nextdir
```
Shows the move the walk will send next, for example `Next move: n`.

```
#PAUSE
#SHOW Paused. Next move: %nextdir
```
Pauses a slow walk and shows the move that [[#STEP]] would send.
