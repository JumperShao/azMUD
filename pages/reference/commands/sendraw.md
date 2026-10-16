---
summary: "Sends text to the MUD as it is: no new line, no echo, no processing."
syntax:
  - "#SENDRAW text"
categories: [Session]
related: ["#SEND", "#SENDPROMPT", "#SENDSB", "#CR"]
---

`#SENDRAW` sends exactly the text you give. Nothing is added to it, it is not echoed on your screen, it is not checked by
[[#ONINPUT]] triggers, and it does not count as a command (so the mapper and path recording do not see it). Use it for
control characters and for protocols that need exact bytes.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to send. |

## Details

- No new line is sent. Add `%crlf` where one is wanted, or use [[#SEND]] instead.
- [[#SENDPROMPT]] is the same command.
- Nothing is sent when you are not connected.

## Examples

```
#SENDRAW %char(3)
```
Sends a Ctrl-C character.

```
#SENDRAW look%crlf
```
Sends `look` and a new line, without echo.

## Differences from cMUD

- None. zMUD's `#SEND` behaved like this command. cMUD added `#SENDRAW` for it, and `#SEND` now echoes.
