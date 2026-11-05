---
summary: Not available in azMUD (Microsoft Script Control).
syntax:
  - "%mss(expression [, language])"
categories: [Misc]
related: ["#LUA"]
---

In cMUD, `%mss` ran an expression with the Microsoft Script Control, in VBScript or JScript.

azMUD does not support it, because that control exists only on Windows. Use [[#LUA]] or zScript instead.

## Differences from cMUD

- Dropped: azMUD has no Microsoft Script Control. Rewrite VBScript or JScript expressions in Lua ([[#LUA]]) or zScript.
