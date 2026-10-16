---
summary: Switches a portal on or off, the same function as %portalenabled.
syntax:
  - "%portalenable(name [, value])"
categories: [Automapper, Rooms]
related: ["%portalenabled", "%portal", "#PORTAL", "#UNPORTAL"]
---

`%portalenable` is another name for [[%portalenabled]] and works exactly like it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The portal's command, as given to [[#PORTAL]]. |
| `value` | Optional. 1 enables the portal, 0 disables it. Without it, the state is only read. |

## Details

- Returns the state the portal had before the call (1 enabled, 0 disabled), or an empty string when there is no such
  portal.
- Works with Edit map off.

## Examples

```
#CALL %portalenable("cast recall", 0)
```
Turns the portal `cast recall` off.
