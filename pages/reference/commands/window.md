---
summary: "Opens a named window, creating it if needed, and optionally writes text to it."
syntax:
  - "#WINDOW name [text]"
categories: [Windows, Display]
related: ["#CLOSE", "#CLR", "#CAPTURE", "#STWIN"]
---

Extra windows keep some of the MUD's output apart from the main one: tells, a map description, a status page. `#WINDOW`
opens one by name and writes to it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The window's name. It is created when it does not exist. The name can come from a variable. |
| `text` | Optional. Text to display in the window. Without it the window is just opened. |

## Details

- The text is displayed, not run as a command, and your keyboard focus stays where it was.
- The text may contain ANSI colour codes.
- [[#CLOSE]] closes a window by name.

## Examples

```
#WINDOW tell
```
Opens a window called `tell`.

```
#WINDOW Zugg "Hello Zugg"
```
Writes a line to the window `Zugg`.

```
#FORALL @eqlist {#WINDOW status %i}
```
Writes each item of the list `eqlist` to the window `status`.
