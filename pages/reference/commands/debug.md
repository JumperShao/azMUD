---
summary: "Shows or hides the script debugger, switches debugging on or off, or writes a message to the debugger."
syntax:
  - "#DEBUG"
  - "#DEBUG 1|0"
  - "#DEBUG message"
categories: [Debugger]
related: ["#DEBUGFILE", "#WATCH", "#UNWATCH", "#SHOW"]
---

The script debugger window follows what your triggers, aliases and scripts do. `#DEBUG` opens it and lets scripts write to it.

## Parameters

| Parameter | Description |
|---|---|
| (none) | Shows or hides the debugger window. |
| `1` or `0` | Turns debugging on or off. Debugging is on by default. |
| `-` | Adds a separator bar to the debugger. |
| any other text | Writes the text to the debugger as a message, while debugging is on. |

## Examples

```
#DEBUG
```
Opens the debugger window.

```
#DEBUG "This is a test message"
```
Writes a line to the debugger.

```
#DEBUG "-"
```
Adds a separator.

## Differences from cMUD

- In cMUD before version 2.11 `#DEBUG` was the command now called [[#DEBUGFILE]].
