---
summary: Returns whether a portal is enabled, and can switch it on or off.
syntax:
  - "%portalenabled(name [, value])"
categories: [Automapper, Rooms]
related: ["%portalenable", "%portal", "#PORTAL", "#UNPORTAL"]
---

A disabled portal is not used when the mapper looks for paths. `%portalenabled` tells you whether a portal is enabled
and can change it, so a script can switch portals as the game allows or forbids them.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The portal's command, as given to [[#PORTAL]]. The case does not matter. |
| `value` | Optional. 1 enables the portal, 0 disables it. Without it, the state is only read. |

## Details

- Returns the state the portal had before the call: 1 when it was enabled, 0 when it was disabled. When you set a
  value, the result is therefore the old state; call the function again without `value` to read the new one.
- [[%portalenable]] is the same function under another name.
- Returns an empty string when there is no portal of that name.
- Switching a portal works with Edit map off, so aliases that turn portals on and off work while you follow the map.
  Every other change to the map still needs Edit map.

## Examples

```
#SHOW %portalenabled("cast recall")
```
Shows 1 or 0.

```
#ALIAS noport {#CALL %portalenabled("cast recall", 0)}
#ALIAS allport {#CALL %portalenabled("cast recall", 1)}
```
Aliases that turn a portal off in no-teleport rooms and back on.

## Differences from cMUD

- Switching portals with Edit map off is azMUD's.
