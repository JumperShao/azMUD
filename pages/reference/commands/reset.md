---
summary: "Resets variables and classes to their defaults, or rewinds a file."
syntax:
  - "#RESET"
  - "#RESET classname"
  - "#RESET filenum"
categories: [Settings, Files]
related: ["#VARIABLE", "#CLASS", "#FILE", "#READ", "#STATE"]
---

Without arguments, `#RESET` puts your session back to its starting state. With a class name it does that for one
class. With a file number it rewinds a file.

## Parameters

| Parameter | Description |
|---|---|
| `classname` | Optional. Only the settings in this class (and its subclasses) are reset. A class cannot have a number for a name, because a number means a file. |
| `filenum` | Optional. A file number from 1 to 10. The file opened with [[#FILE]] is rewound to its beginning, so the next [[#READ]] starts there. |

## Details

- Variables that have a default value (set with `#VARIABLE ... defaultval`) are set back to it. Variables without
  one are left alone.
- Classes that are set to be enabled or disabled on connect go back to that state.
- Multi-state triggers go back to their first state.
- An unknown class name shows a warning.

## Examples

```
#RESET
```
Resets all variables with defaults, classes and triggers.

```
#RESET Combat
```
Resets only the class `Combat`.

```
#RESET 1
```
Rewinds file 1.

## Differences from cMUD

None.
