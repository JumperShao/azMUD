---
summary: Returns the name of a zone, or renames it.
syntax:
  - "%zonename([zone])"
  - "%zonename(zone, name)"
categories: [Automapper, Rooms]
related: ["%zonenum", "%zonevnum", "%numzones", "%roomzone"]
---

Rooms on the map are grouped into zones. `%zonename` turns a zone number into the zone's name, and renames a zone.

## Parameters

| Parameter | Description |
|---|---|
| `zone` | Optional. The zone's number, or its name. Empty or `-1` means the current zone, the zone of the current room. |
| `name` | Optional. The new name. Without it the function only reads. |

## Details

- Reading returns the zone's name, or an empty string when there is no such zone.
- Renaming returns the new name.
- Renaming changes the map, so Edit map must be on. Reading works at any time.

## Examples

```
#SHOW %zonename()
```
Shows the name of the current zone.

```
#LOOP %numzones {#SHOW %zonename(%zonevnum(%i))}
```
Shows the name of every zone.

```
#CALL %zonename(1, "City")
```
Renames zone 1 to `City`.

## Differences from cMUD

- None.
