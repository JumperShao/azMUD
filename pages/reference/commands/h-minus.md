---
summary: "Puts the previous command from the command history on the command line."
syntax:
  - "#H-"
categories: [Session, User interface]
related: ["#H+", "#HISTORY", "#HISTSAVE", "#HISTLOAD", "#KEY"]
---

`#H-` moves back through the command history and puts that command on the command line. Each call goes one command
further back. [[#H+]] goes forward again.

## Examples

```
#KEY F5 {#H-}
```
Recalls the previous command when you press F5.
