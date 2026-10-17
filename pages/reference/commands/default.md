---
summary: "Resets the special characters to their defaults, or sets them, keeping the old ones to restore later."
syntax:
  - "#DEFAULT [characters]"
categories: [Special characters]
related: ["#NODEF", "#VERBATIM"]
---

The command, separator, variable and other special characters (`#`, `;`, `@`, `%` and so on) can differ between
imported settings. `#DEFAULT` saves the present ones on a stack and sets the standard ones. [[#NODEF]] brings the saved
ones back.

## Parameters

| Parameter | Description |
|---|---|
| `characters` | Optional. A string of up to 11 characters, one for each position below. An `x` leaves that position at its default. |

| Position | Character | Default |
|---|---|---|
| 1 | Command | `#` |
| 2 | Separator | `;` |
| 3 | Variable | `@` |
| 4 | History | `!` |
| 5 | Parameter | `%` |
| 6 | Speedwalk (movement) | `.` |
| 7 | Focus | `:` |
| 8 | Quote (escape) | `~` |
| 9 | Map direction | `>` |
| 10 | Class | `/` |
| 11 | Line escape | `` ` `` |

## Details

- Without a string, all positions go to their defaults.
- Position 10 sets the command line's class character (`@Class/name`). Stored scripts always use `/`. It is also `%pref(iClassChar)`.
- The string can be in quotes or braces.

## Examples

```
#DEFAULT
```
Sets every special character to its default.

```
#DEFAULT {xx$}
```
Sets the variable character to `$`; the first two stay at the defaults.

## Differences from cMUD

None.
