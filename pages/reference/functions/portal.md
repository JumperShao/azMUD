---
summary: Returns the room a portal leads to, or points the portal at another room.
syntax:
  - "%portal(name [, room])"
categories: [Automapper, Rooms]
related: ["#PORTAL", "#UNPORTAL", "%portalenabled", "%portalenable", "%roomportal"]
---

A portal is a command that takes you to a room from anywhere on the map, such as `cast recall`. `%portal` returns the
room a portal leads to and can move it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The portal's command, as given to [[#PORTAL]]. The case does not matter. |
| `room` | Optional. The room the portal should lead to now: its number, short name or name. A portal that does not exist is created. Without it, the portal is only read. |

## Details

- Returns the room number the portal leads to, or -1 when there is no portal of that name.
- With `room`, returns the room the portal leads to afterwards. A room that cannot be found changes nothing.
- Creating or changing a portal changes the map, so Edit map has to be on. Reading works at any time.
- [[%portalenabled]] turns a portal on and off.

## Examples

```
#SHOW %portal("cast recall")
```
Shows the room number that `cast recall` leads to.

```
#CALL %portal(home, %roomkey())
```
Makes the portal `home` lead to the current room.
