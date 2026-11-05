---
summary: "Records the commands you send and saves them as an alias."
syntax:
  - "#RECORD"
  - "#RECORD aliasname"
  - "#RECORD off"
categories: [Settings, Miscellaneous]
related: ["#ALIAS", "#MARK", "#PATH"]
---

`#RECORD` is a quick way to make an alias: do the commands once, and azMUD writes them down.

## Parameters

| Parameter | Description |
|---|---|
| `aliasname` | Optional. Saves the recording as an alias of this name and stops recording. |
| `off` | Stops recording without saving anything. |

## Details

- The first `#RECORD` starts recording every command sent to the MUD.
- `#RECORD` with no name while recording shows what has been recorded so far (`Current alias: n;w;open door`).
- The alias holds the commands separated by `;`. An existing alias of that name is replaced.

## Examples

```
#RECORD
n
w
open door
#RECORD temple
```
Creates the alias `temple` that sends `n;w;open door`.

## Differences from cMUD

None.
