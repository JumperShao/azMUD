---
summary: "Renames the current session window."
syntax:
  - "#NAME newname"
categories: [Session, Windows]
related: ["#EXECWIN", "#ALL", "#SESSION"]
---

`#NAME` changes the name of the session window. Afterwards `newname:command` and [[#EXECWIN]] reach the window by its new
name.

## Parameters

| Parameter | Description |
|---|---|
| `newname` | The new name. An empty name changes nothing. |

## Examples

```
#NAME tank
```
Calls this window `tank`, so another session can send it commands with `tank:rescue healer`.
