---
summary: Returns the room that the current walk has most recently reached.
syntax:
  - "%walkroom"
categories: [Speedwalking, Automapper]
related: ["#WALK", "%destroom", "%nextroom", "%inwalk", "%roommode"]
---

During a mapper walk `%walkroom` tells you which room on the path you are in. It is mostly useful in the `onRoomWalk`
event, which is raised for each room the walk reaches.

## Details

- Takes no arguments. Write it as `%walkroom`.
- Returns the room's number, as [[%roommode]] sets it (a key or a vNum), or `-1` when the walk has not reached a room yet.
- It is reset to `-1` when a new walk starts. After the walk ends it keeps the last room, which is the destination.
- It follows [[#WALK]] and the other mapper walks. Moves you send by hand do not change it.

## Examples

```
#SHOW %walkroom
```
Shows the room the walk has reached.

```
#EVENT onRoomWalk {#SHOW Reached %roomname(%walkroom)}
```
Names each room as the walk reaches it.

## Differences from cMUD

- cMUD's help describes it as the room that is running its walk script. azMUD gives the room the walk has reached.
