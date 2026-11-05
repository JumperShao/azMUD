---
summary: Not available in azMUD (native window handles).
syntax:
  - "%handle(window)"
categories: [Windows]
related: []
---

In cMUD, `%handle` returned the operating system's window handle of a named window, for use by plugins.

azMUD does not support it. Window handles exist only on Windows, and azMUD has no plugin interface that would use them.

## Differences from cMUD

- Reduced: always returns 0. azMUD has no native window handles to give out and no plugin interface to use them.
