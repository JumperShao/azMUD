---
summary: Returns the number of the room the current speedwalk is heading for.
syntax:
  - "%destroom()"
categories: [Automapper, Speedwalking]
related: ["#WALK", "#RUN", "%inwalk", "%walkroom", "%nextroom", "%walkactive"]
---

While you speedwalk with [[#WALK]] or [[#RUN]], `%destroom` tells you where the walk is going.

## Details

- Returns the destination room's number while a walk is under way.
- Returns -1 when there is no walk, or when the destination has been reached.

## Examples

```
#IF (%destroom >= 0) {#SHOW Heading for room %destroom}
```
Shows the destination while a walk is going on.
