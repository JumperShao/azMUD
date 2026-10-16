---
summary: "Puts a door on the map in a direction from the current room."
syntax:
  - "#DOOR direction [name]"
categories: [Automapper]
related: ["#MAKEROOM", "#DIRECTION", "%lastdir"]
---

`#DOOR` marks the exit in the given direction of the current room as having a door, and can give the door a name. The
mapper then opens the door when it walks through it.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | The exit to put a door on, for example `n` or `north`. |
| `name` | Optional. The door's name, as the MUD calls it (`gate`). |

## Details

- If the room has no exit that way yet, an unexplored exit is added for the door. A warning is shown if the direction is not understood.
- It changes the map, so it needs Edit map to be on, like any change to the map.

## Examples

```
#DOOR n gate
```
Puts a door called `gate` on the north exit.

```
#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}
```
When the MUD says a door is closed, records it on the exit you just tried.
