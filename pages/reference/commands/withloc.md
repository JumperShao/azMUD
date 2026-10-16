---
summary: "Runs commands as if from another location marker on the map, or sets the current location."
syntax:
  - "#WITHLOC location {commands}"
  - "#WITHLOC location"
categories: [Automapper]
related: ["#LOCATION", "#TRACK", "#TELEPORT", "#UNLOC"]
---

Location markers let you keep track of several places at once, such as a second character. Map functions like
[[%roomname]] and commands like [[#TELEPORT]] work on the "current" location. `#WITHLOC` points them at a marker for the duration
of some commands.

## Parameters

| Parameter | Description |
|---|---|
| `location` | The name of the marker. A leading `:` is allowed. It must exist, or a warning says so and nothing runs. |
| `commands` | Optional. The commands to run. Without them, the marker becomes the current location until you change it, as with [[#LOCATION]]. |

## Details

- After the commands, the previous location is back.

## Examples

```
#WITHLOC Dog {#TELEPORT 123;#SHOW %roomname()}
```
Moves the marker `Dog` to room 123 and shows that room's name. Where you are is not changed.
