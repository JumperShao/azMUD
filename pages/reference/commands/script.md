---
summary: "Adds code to the Microsoft Script Control. Not available in azMUD."
syntax:
  - "#SCRIPT [script [language]]"
categories: [Other languages]
related: ["#LUA", "#SS", "#CALL"]
---

In cMUD, `#SCRIPT` added VBScript (or JScript) code to Microsoft's Script Control, which `#MSS` could then run. That
control is a Windows-only component, so it cannot exist in azMUD.

## Details

- The command is accepted, but running it only prints that it is not supported on this platform, once, and does nothing.
- Use [[#LUA]] for scripts in a real programming language, or write the logic in zScript itself.

## Differences from cMUD

- Not available. Scripts in VBScript or JScript have to be rewritten in Lua or zScript.
