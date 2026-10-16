---
summary: "Loads an automapper configuration file, to switch between mapper setups such as Brief and Full."
syntax:
  - "#CONFIGURE filename"
categories: [Automapper]
related: ["#DESCRIBE", "#DIRECTION", "#DOOR"]
---

A mapper configuration file holds the mapper's settings. `#CONFIGURE` loads one, so a script can change between
setups, for example a brief and a full display of rooms.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The configuration to load. The file is looked for next to the map file. |

## Details

- If the file cannot be found, a warning says so and nothing changes.
- It needs the mapper to be available in the session.

## Examples

```
#CONFIGURE brief
```
Loads the configuration called `brief`.
