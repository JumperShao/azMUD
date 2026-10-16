---
summary: "Makes the map follow a named location marker."
syntax:
  - "#TRACK location"
categories: [Automapper]
related: ["#LOCATION", "#UNLOC", "#WITHLOC", "#TELEPORT"]
---

A location marker is a named place on the map, such as `Home` or a second character. `#TRACK` chooses which marker the
map window follows and which one speedwalking starts from. It also makes that marker the location that room functions
and mapper commands use.

## Parameters

| Parameter | Description |
|---|---|
| `location` | The name of the marker. If there is none of that name, one is created in the room the mapper has you in now. A leading `:` is allowed. |

## Details

- The mapper's current room moves to the marker's room, and the map window follows it.
- The marker that was tracked before keeps the room it was in.
- [[#WITHLOC]] runs commands for another marker without changing which one is tracked.

## Examples

```
#TRACK Dog
```
Follows the marker `Dog`, creating it where you are if it does not exist.
