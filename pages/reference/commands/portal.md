---
summary: "Adds a portal to the map, or changes where an existing portal leads."
syntax:
  - "#PORTAL command [room]"
categories: [Automapper]
related: ["#UNPORTAL", "#RECALL", "#WALK", "%portal", "%portalenable", "%portalenabled"]
---

A portal is a command that takes you to a room from anywhere: a recall scroll, a `cast 'word of recall'` spell, a gate.
Once the map knows the portal, [[#WALK]] can use it when it is the cheapest way to a room.

## Parameters

| Parameter | Description |
|---|---|
| `command` | The exact command that teleports you, for example `cast recall`. It is also the name of the portal. |
| `room` | Optional. The room the portal leads to: its number, short name or name. Without it, the map's current room is used. |

## Details

- If the map already has a portal with that command, its destination is changed instead of adding a second one.
- If the room cannot be found, or the map has no current room and none is given, a warning is shown and nothing
  changes.
- Portals are the one change to the map that scripts may make while Edit map is off, so aliases that add or change
  portals keep working when the mapper is only following you. Every other map change still needs Edit map.

## Examples

```
#PORTAL "cast recall"
```
Records that `cast recall` leads to the room you are in now.

```
#PORTAL "enter gate" 1432
```
Records that `enter gate` leads to room 1432.

## Differences from cMUD

- Portals can be set with Edit map off.
