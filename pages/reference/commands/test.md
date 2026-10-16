---
summary: "An undocumented internal command of cMUD that does nothing in aMUD."
syntax:
  - "#TEST"
categories: [Miscellaneous]
related: []
---

`#TEST` is a developer command inside cMUD. It has no help article and no documented behaviour, so aMUD does not implement it.
Running it prints a message that the command is not supported on this platform, once, and does nothing else.

An imported script that contains `#TEST` still loads; the line has no effect.
