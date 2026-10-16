---
summary: "Shows text on your screen without adding a new line at the end."
syntax:
  - "#SAYPROMPT text"
categories: [Display]
related: ["#SAY", "#SHOWPROMPT", "#SAYADD", "#ECHO"]
---

`#SAYPROMPT` shows text like [[#SAY]] but leaves the cursor at the end of it, so the next text continues on the same line,
like a prompt.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. ANSI codes and MXP tags are understood. |

## Details

- Several `#SAYPROMPT` commands in a row build up a single line.
- The text is local. Nothing is sent to the MUD and triggers do not see it. To have the text treated as a prompt from the
  MUD, so prompt triggers fire, use [[#SHOWPROMPT]].

## Examples

```
#SAYPROMPT test
#SAYPROMPT hello
```
Shows `testhello` on one line.

## Differences from cMUD

None.
