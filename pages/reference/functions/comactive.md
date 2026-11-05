---
summary: Would link to a running COM object. Not available in azMUD.
syntax:
  - "%comactive(objectname)"
categories: [Misc]
related: ["%comcreate", "%comget", "%comset", "#COM"]
---

`%comactive` is cMUD's way to get a link to a program that is already running through Windows OLE Automation (COM),
for example `#VAR MSWord %comactive("Word.Application")`.

azMUD runs on Windows, macOS and Linux, and COM exists only on Windows, so the function is not supported on any of them.
Calling it shows a warning once, says it is not supported on this platform, and returns an empty value.

azMUD has its own objects that you use with the same syntax: [[%url]], [[%sqldb]] and [[%sql]]. Read and change their
properties and call their methods with [[%comget]], [[%comset]], `@obj.Property` and [[#COM]].

## Differences from cMUD

- Dropped: azMUD cannot control other programs through COM. Its own objects ([[%url]], [[%sqldb]], [[%sql]]) use the same syntax.
