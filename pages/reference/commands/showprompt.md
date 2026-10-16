---
summary: "Shows text as if the MUD had sent it as a prompt."
syntax:
  - "#SHOWPROMPT text"
categories: [Display]
related: ["#SHOW", "#SAYPROMPT", "#SETPROMPT"]
---

`#SHOWPROMPT` is [[#SHOW]] without the new line at the end: the text is handled like a prompt from the MUD, so prompt
triggers (and [[#SETPROMPT]]) fire on it, and the line stays open at the end.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. If it has several lines, the earlier ones are processed as ordinary lines and the last one as the prompt. |

## Examples

```
#SHOWPROMPT <100/150hp 50/60ma>
```
Behaves as if the MUD had sent that prompt, which is useful to test a prompt trigger.

## Differences from cMUD

None.
