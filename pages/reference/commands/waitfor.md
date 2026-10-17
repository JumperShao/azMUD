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
| `pattern` | The text to wait for, in the trigger pattern syntax (see [[#TRIGGER]]). It is tested against complete lines and against prompts (text with no end of line yet, such as `Password:`). |
| `timeout` | Optional. How long to wait, in milliseconds. Without it the script waits for ever. |
| `match-commands` | Optional. Commands to run when the line arrives. The script then goes on with its next command, with or without them. |
| `timeout-commands` | Optional. Commands to run if the time runs out; the script then goes on with its next command. Without them, **the rest of the script is cancelled** when the timeout comes. To give `timeout-commands` without `match-commands`, use `{}` for the match commands. |

## Details

- While waiting, the script is a thread: other triggers, aliases and the MUD's text carry on as usual. (In a trigger
  with the `notrig` option, the other triggers stay off until the script ends; see [[#WAIT]].)
- After the match, `%pat(1)`, `%pat(2)` and so on give the parts of the pattern in parentheses, named groups become local variables, and `%line` is the line that matched.
- For anything more complex, a trigger is usually the better tool.

## Examples

```
buy bread;#WAITFOR {^You buy} 3000;eat bread
```
Buys bread and eats it once the shop confirms the sale. If no confirmation comes within three seconds, the rest of the
script is cancelled and nothing is eaten.

```
recall;#WAITFOR {The Temple Square} 3000 {#RECALL} {#SAY Recall failed}
```
Waits up to three seconds for the room name. If it comes, [[#RECALL]] moves the map to the recall room; if not, says so.

```
#WAITFOR {^Username:};#CHAR;#WAITFOR {^Password:} 1000;#PW
```
Logs in: waits for each login prompt, then sends the character name ([[#CHAR]]) and the password ([[#PW]]).

```
#WAITFOR {You have (%d) gold} 1000 {#SAY got %pat(1) gold}
```
Uses a part of the matched line in the match commands.
