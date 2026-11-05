---
summary: "Runs its commands. Kept so old zMUD scripts still work."
syntax:
  - "#PRIORITY {commands}"
categories: [Control, Miscellaneous]
related: ["#IF", "#SECTION"]
---

In zMUD, `#PRIORITY` stopped incoming MUD text from being processed while its commands ran. cMUD no longer processes
MUD text while a script runs, so the command is not needed. azMUD behaves like cMUD: the priority effect is ignored and
the commands are simply run.

## Parameters

| Parameter | Description |
|---|---|
| `commands` | The commands to run. |

## Details

- Do not use it in new scripts. Write the commands directly.

## Examples

```
#PRIORITY {#SAY one;#SAY two}
```
Shows `one` and `two`.

## Differences from cMUD

None.
