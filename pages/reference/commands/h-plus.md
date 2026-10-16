---
summary: "Puts the next command from the command history on the command line."
syntax:
  - "#H+"
categories: [Session, User interface]
related: ["#H-", "#HISTORY", "#HISTSAVE", "#HISTLOAD", "#KEY"]
---

`#H+` moves forward through the command history, towards the newest command, and puts that command on the command line.
It only has an effect after [[#H-]] has moved back.

## Examples

```
#KEY F5 {#H-}
#KEY F6 {#H+}
```
Walks back and forward through the history with two function keys.
