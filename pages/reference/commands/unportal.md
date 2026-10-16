---
summary: "Deletes a mapper portal."
syntax:
  - "#UNPORTAL command"
categories: [Automapper, Removing settings]
related: ["#PORTAL", "%portal", "%portalenable"]
---

A portal is a command that takes you from anywhere on the map to a room, such as a recall spell. `#UNPORTAL` removes it.

## Parameters

| Parameter | Description |
|---|---|
| `command` | The portal's command, as it was given to [[#PORTAL]]. Case does not matter. |

## Details

- Unlike most changes to the map, this works when Edit map is off, so an alias that adds or removes portals works in
  Follow mode.
- A warning says so when there is no such portal.

## Examples

```
#UNPORTAL "cast recall"
```
Removes the portal `cast recall`.

## Differences from cMUD

- It works with Edit map off.
