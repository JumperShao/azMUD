---
summary: "Sends commands to every open session."
syntax:
  - "#ALL {commands}"
categories: [Session, Control]
related: ["#EXECWIN", "#SESSION", "#NAME"]
---

`#ALL` runs the commands in every session you have open, as if you had typed them in each window. It replaces zMUD's
`:`-to-all-windows syntax.

## Parameters

| Parameter | Description |
|---|---|
| `commands` | The commands to run in each session. |

## Details

- The commands are passed to each session as written, without expanding them first: `%1`, `$locals` and `@variables`
  are read in each session, with that session's values. So an alias like `#ALIAS go {#ALL {%-1}}` sends an empty
  command: the other sessions have no `%-1`. Use fixed commands in `#ALL`, or a variable every session has.
- If azMUD cannot reach the other sessions (for example when a script runs without a window), the commands run in the
  current session only.

## Examples

```
#ALL {quit}
```
Sends `quit` in every session.
