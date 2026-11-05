---
summary: "Sends text to the MUD without a new line, and without echo or processing."
syntax:
  - "#SENDPROMPT text"
categories: [Session]
related: ["#SENDRAW", "#SEND", "#CR"]
---

`#SENDPROMPT` sends exactly the text you give and no more: no new line is added, nothing is echoed, and no alias or
trigger sees it. It is useful for MUD prompts that wait for a single key.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to send. |

## Details

- `#SENDPROMPT` and [[#SENDRAW]] are the same command in azMUD.
- To end the text with a new line, add `%crlf`, or use [[#SEND]] or [[#CR]].

## Examples

```
#SENDPROMPT c
```
Sends the single letter `c`.

## Differences from cMUD

None.
