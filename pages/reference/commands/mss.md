---
summary: "Not available. It needs the Windows Script Host."
syntax:
  - "#MSS script [language]"
categories: [Other languages]
related: ["#LUA", "#EXECUTE"]
---

In cMUD, `#MSS` ran VBScript or JScript through Microsoft's script control. That is a Windows-only component, so azMUD
cannot offer it.

Running `#MSS` reports that it is not supported on this platform, once, and does nothing. A script that contains it still
loads.

## Details

- Use [[#LUA]] for scripts in another language, or write the logic in zScript.

## Differences from cMUD

- Dropped: azMUD has no Windows Script Host. Rewrite VBScript or JScript code in Lua ([[#LUA]]) or zScript.
