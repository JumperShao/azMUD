---
summary: "Writes a line of text to the current log file."
syntax:
  - "#WRITELOG [text]"
categories: [Files, Session]
related: ["#LOG"]
---

Adds your own text to the session log that [[#LOG]] is writing, so you can leave notes in it.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to write. |

## Examples

```
#LOG mysession.log
#WRITELOG "This is a test"
```
Starts a log and adds a line to it.

## Differences from cMUD

- `#WRITELOG` is not in zMUD; it is a cMUD addition.
