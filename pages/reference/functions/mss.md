---
summary: Not available in aMUD (Microsoft Script Control).
syntax:
  - "%mss(expression [, language])"
categories: [Misc]
related: ["#LUA"]
---

In cMUD, `%mss` ran an expression with the Microsoft Script Control, in VBScript or JScript.

aMUD does not support it, because that control exists only on Windows. Use [[#LUA]] or zScript instead.

## Differences from cMUD

- Dropped: aMUD has no Microsoft Script Control. Rewrite VBScript or JScript expressions in Lua ([[#LUA]]) or zScript.
