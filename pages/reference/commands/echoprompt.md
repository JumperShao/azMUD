---
summary: "Displays text without ending the line, so it stays as a prompt."
syntax:
  - "#ECHOPROMPT text"
categories: [Display]
related: ["#ECHO", "#SAYPROMPT", "#SHOWPROMPT"]
---

`#ECHOPROMPT` is [[#ECHO]] without the line break at the end. The text stays on the last line, like a MUD prompt, and
the next text from the MUD continues after it.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. Variables and functions are expanded. |

## Examples

```
#ECHOPROMPT HP: @hp >
```
Shows a prompt-style line with your hit points.
