---
summary: Would create a new COM object. Not available in azMUD.
syntax:
  - "%comcreate(objectname)"
categories: [Misc]
related: ["%comactive", "%comget", "%comset", "#COM"]
---

`%comcreate` is cMUD's way to start a program through Windows OLE Automation (COM) and get a link to it, for example
`#VAR Outlook %comcreate("Outlook.Application")`.

COM exists only on Windows, and azMUD runs on Windows, macOS and Linux, so the function is not supported on any of them.
Calling it shows a warning once, says it is not supported on this platform, and returns an empty value.

azMUD has its own objects that you use with the same syntax: [[%url]], [[%sqldb]] and [[%sql]]. Read and change their
properties and call their methods with [[%comget]], [[%comset]], `@obj.Property` and [[#COM]].

## Differences from cMUD

- Dropped: azMUD cannot control other programs through COM. Its own objects ([[%url]], [[%sqldb]], [[%sql]]) use the same syntax.
