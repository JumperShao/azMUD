---
summary: "Sends an empty line to the MUD."
syntax:
  - "#CR"
categories: [Display, Session]
related: ["#SEND", "#CHARACTER"]
---

`#CR` sends a bare line break, as if you pressed Enter on an empty command line. Use it to answer a "press return to
continue" prompt.

## Examples

```
#TRIGGER {Press return} {#CR}
```
Presses Enter whenever the MUD asks.
