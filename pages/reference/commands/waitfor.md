---
summary: "Pauses the script until a line matching a pattern arrives from the MUD."
syntax:
  - "#WAITFOR {pattern} [timeout [{match-commands} [{timeout-commands}]]]"
categories: [Control, Threads]
related: ["#WAIT", "#WAITSIGNAL", "#WAITTHREAD", "#TEMP", "#TRIGGER", "#THREAD"]
---

`#WAITFOR` lets a script follow the conversation with the MUD: send a command, wait for the answer, send the next. It is simpler
than a chain of triggers for a short sequence.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | The text to wait for, in the trigger pattern syntax (see [[#TRIGGER]]). |
| `timeout` | Optional. How long to wait, in milliseconds. Without it the script waits for ever. |
| `match-commands` | Optional. Commands to run when the line arrives. Without them the script goes on with its next command. |
| `timeout-commands` | Optional. Commands to run if the time runs out. Without them, **the rest of the script is cancelled** when the timeout comes. |

## Details

- While waiting, the script is a thread: other triggers, aliases and the MUD's text carry on as usual.
- After the match, `%pat(1)`, `%pat(2)` and so on give the parts of the pattern in parentheses, named groups become local variables, and `%line` is the line that matched.
- For anything more complex, a trigger is usually the better tool.

## Examples

```
#WAITFOR {^Username:};#CHAR;#WAITFOR {^Password:} 1000;#PW
```
Waits for the user name prompt, sends the character name, waits up to a second for the password prompt, sends the password.

```
#WAITFOR {The Temple Square} 3000 {#RECALL} {#SAY Recall failed!}
```
Waits up to three seconds for the room name. If it comes, uses `#RECALL`; if not, says so.
