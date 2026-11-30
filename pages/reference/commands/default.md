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
| `characters` | Optional. A string of up to 12 characters, one for each position below. An `x` (or a missing position) leaves that position at its default. |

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
| 10 | Database | `&` |
| 11 | Class | `/` |
| 12 | Line escape | `` ` `` |

## Details

- Without a string, all positions go to their defaults.
- Position 11 sets the command line's class character (`@Class/name`). Stored scripts always use `/`. It is also `%pref(iClassChar)`.
- Position 10 sets the database character that [[%char]]`("&")` and `%def` report (also `%pref(iDBChar)`); `&field`
  references are always written with `&`.
- `%def` returns the twelve characters in this order.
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

- The order follows the cMUD source, which has the database character at position 10. cMUD's help lists 11 positions
  without it (Class at 10, Line escape at 11).
- The database character position does not change how `&field` is parsed.
