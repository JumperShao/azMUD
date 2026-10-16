---
summary: Returns the number of zones in the map.
syntax:
  - "%numzones()"
categories: [Automapper, Rooms]
related: ["%numrooms", "%zonename", "%zonenum", "%zonevnum"]
---

`%numzones` counts the zones of the map. Use it with [[%zonevnum]] to go through every zone.

## Details

- Returns the number of zones, or 0 when there is no map.

## Examples

```
#LOOP %numzones() {#SAY %zonename(%zonevnum(%i))}
```
Says the name of every zone.
