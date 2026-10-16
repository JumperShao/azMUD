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

- If aMUD cannot reach the other sessions (for example when a script runs without a window), the commands run in the
  current session only.

## Examples

```
#ALL {quit}
```
Sends `quit` in every session.
