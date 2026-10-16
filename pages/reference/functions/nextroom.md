---
summary: Returns the number of the next room on the walk in progress.
syntax:
  - "%nextroom"
categories: [Paths, Speedwalking, Automapper]
related: ["%nextdir", "%walkroom", "%destroom", "#WALK", "#STEP"]
---

`%nextroom` returns the room the next step of the current walk will enter. Use it to look ahead while a walk is paused
or running slowly.

## Details

- Returns the room's number, in the numbering `%roommode` selects (room keys or numbers).
- Returns -1 when no walk is under way, when the walk has no further room, or when there is no map.

## Examples

```
#SHOW Next room: %roomname(%nextroom)
```
Shows the name of the room the walk enters next.

```
#IF (%nextroom = -1) {#SAY No walk in progress.}
```
Tests whether a walk has a next room.
