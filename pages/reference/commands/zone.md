---
summary: "Switches to a named map zone, creating it if it does not exist."
syntax:
  - "#ZONE name"
categories: [Automapper]
related: ["#TELEPORT", "#WALK", "%zonename"]
---

Use `#ZONE` to start a new zone while you map: name it, and new rooms go there.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The zone's name. A zone of that name is created when there is none. |

## Details

- With Edit map on, the room you are in is moved into the zone.
- An empty name is refused with a warning.

## Examples

```
#ZONE "New Thalos"
```
Creates the zone `New Thalos` if needed and makes it the one you are mapping in.
