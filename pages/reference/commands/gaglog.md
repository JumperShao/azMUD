---
summary: "Keeps the triggering line out of the log file. The line is still shown."
syntax:
  - "#GAGLOG"
categories: [Display, Session]
related: ["#GAG", "#LOG", "#WRITELOG"]
---

`#GAGLOG` marks the line that triggered the script so that it is not written to the log. It is still displayed. It has no
effect outside a trigger.

## Examples

```
#TRIGGER {^Status} {#GAGLOG}
```
Keeps lines that start with `Status` out of the log.
