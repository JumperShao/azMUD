---
summary: "Shows a short message in a small popup that goes away by itself."
syntax:
  - "#MESSAGE [seconds] text"
categories: [Display, User interface]
related: ["#SHOW", "#ECHO", "#BEEP"]
---

`#MESSAGE` pops up a small message so that you notice it even when you are not looking at the output, such as a warning that
a spell has run out.

## Parameters

| Parameter | Description |
|---|---|
| `seconds` | Optional. How long the message stays. The default is 10 seconds. It counts as the time when it is a whole number followed by the message. |
| `text` | The message. Put it in quotes if it has several words. |

## Examples

```
#MESS "Sanctuary is out!"
```
Shows the message for 10 seconds.

```
#MESS 1 "Quick message"
```
Shows it for 1 second.
