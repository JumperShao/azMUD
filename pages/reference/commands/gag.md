---
summary: "Removes lines from the output: the current line, a number of lines, or every line that matches a pattern."
syntax:
  - "#GAG"
  - "#GAG number"
  - "#GAG pattern"
categories: [Display, Triggers and events]
related: ["#UNGAG", "#GAGON", "#GAGOFF", "#GAGBLOCK", "#GAGSPACE", "#GAGLOG", "#SUB", "#COLOR", "#NOINPUT"]
---

`#GAG` hides text from the MUD. Run from a trigger, it hides the line that triggered it. The text is still received and
other triggers still see it.

## Parameters

| Parameter | Description |
|---|---|
| `number` | Optional. How many lines to gag. `#GAG 2` gags the current line and the next line from the MUD. A negative number removes that many lines that are already on the screen (in a trigger, the lines before the one that fired it). |
| `pattern` | Optional. A trigger pattern. aMUD creates a trigger that gags every line that matches, the same as `#TRIGGER pattern {#GAG}`. |

An argument is a number when it is a whole number, or starts with `@`, `%` or `(`. Anything else is a pattern.

## Details

- With no argument, it gags the line that fired the trigger. Outside a trigger there is no such line, and `#GAG` does
  nothing.
- To undo a gag in a later trigger, use [[#UNGAG]].
- In an [[#ONINPUT]] trigger, `#GAG` only hides the echo of the command. The command is still sent. Use
  [[#NOINPUT]] to stop it being sent.

## Examples

```
#GAG Zugg
```
Creates a trigger that hides every line containing `Zugg`.

```
#TRIGGER {chat} {#GAG 2}
```
Hides a line containing `chat` and the line after it.

```
#TRIGGER {chat} {#GAG -1}
```
Removes the line before a line containing `chat`.
