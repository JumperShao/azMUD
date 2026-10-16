---
summary: "Runs commands in another window or session, by name."
syntax:
  - "#EXECWIN window {commands}"
categories: [Windows, Session]
related: ["#ALL", "#NAME", "#WINDOW", "#MAKEWINDOW", "#SESSION"]
---

`#EXECWIN` runs a script in a different window. It does the same as `windowname:command`, but accepts a script of several
commands and a window name held in a variable.

## Parameters

| Parameter | Description |
|---|---|
| `window` | The name of the window. This can be another session (see [[#NAME]]) or one of this session's named windows. |
| `commands` | The commands to run. |

## Details

- If another session has that name, it runs the commands as though you had typed them there.
- If `window` is a named window of this session, the commands run here, and [[#ECHO]], [[#SAY]], [[#SHOW]] and [[#CLR]]
  act on that window while they run.
- If `window` is empty or is this session's own name, the commands simply run here.
- It addresses one window. Use [[#ALL]] to run commands in every session.

## Examples

```
#EXECWIN tank {rescue healer}
```
Sends `rescue healer` to the session named `tank`.

```
#EXECWIN Tells {#SHOW Hello}
```
Shows `Hello` in this session's `Tells` window.
