---
summary: Not available in aMUD (native window handles).
syntax:
  - "%handle(window)"
categories: [Windows]
related: []
---

In cMUD, `%handle` returned the operating system's window handle of a named window, for use by plugins.

aMUD does not support it. Window handles exist only on Windows, and aMUD has no plugin interface that would use them.
