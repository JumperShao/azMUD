---
summary: "Loads or unloads a plugin. Not available in azMUD (nor was it in cMUD 3.34)."
syntax:
  - "#PLUGIN [name value]"
categories: [Miscellaneous]
related: ["#LOAD", "#UNLOAD", "#MODULE"]
---

`#PLUGIN` belonged to zMUD, where a plugin was a Windows COM component. cMUD 3.34's own help says it is "not currently
implemented", and azMUD does not have it either.

## Details

- The command is accepted, but running it only prints that it is not supported on this platform, once, and does nothing.
- To share scripts, use packages ([[#LOAD]] and [[#UNLOAD]]) or modules ([[#MODULE]]). To extend azMUD with real code,
  use [[#LUA]].

## Differences from cMUD

- Same as cMUD 3.34: the command does nothing.
