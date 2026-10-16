---
summary: Returns the number of rooms in the mapper's current map filter.
syntax:
  - "%numrooms()"
categories: [Automapper, Rooms]
related: ["%numzones", "%mapfilter", "%mapvnum", "%roomvnum"]
---

`%numrooms` counts the rooms the map currently shows and searches, as set by [[%mapfilter]]. With no filter, that is
every room of the map.

## Details

- Returns the number of rooms, or 0 when there is no map.
- [[%roomvnum]] and [[%mapvnum]] go through the same rooms by position.

## Examples

```
#SHOW The map has %numrooms() rooms.
```
Shows the room count.
