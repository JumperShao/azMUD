---
summary: Returns or sets whether the map is locked against changes.
syntax:
  - "%maplocked([state])"
categories: [Automapper, Settings]
related: ["%mapfilter", "%roomtype"]
---

While the map is locked, nothing can change it. In a session the map is locked while Edit map is off: in Follow mode
it stays locked until you turn Edit map on, and Map mode unlocks it. A locked map can still be read, and scripts can
still switch portals on and off ([[%portalenable]], [[#PORTAL]], [[#UNPORTAL]]); every other change, a script's
included, is refused.

## Parameters

| Parameter | Description |
|---|---|
| `state` | Optional. 1 locks the map, 0 unlocks it. Without it, the state is only read. |

## Details

- Returns 1 while the map is locked, 0 while it is not, and an empty value when no map is open.
- The lock follows Edit map (and Map mode), so changing it in a script is the same as using that switch.

## Examples

```
#IF (%maplocked) {#SHOW turn on Edit map first}
```
Warns when the map cannot be edited.

```
#CALL %maplocked(0)
```
Unlocks the map.
