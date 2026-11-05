---
summary: "Runs a Microsoft Script (VBScript, JScript). Not available in azMUD."
syntax:
  - "#SS [language script]"
categories: [Other languages]
related: ["#LUA", "#SCRIPT", "#CALL"]
---

`#SS` was cMUD's internal command for triggers and aliases written in a Windows scripting language. It needs Microsoft's
Script Control, a Windows-only component, so it cannot exist in azMUD.

## Details

- The command is accepted, but running it only prints that it is not supported on this platform, once, and does nothing.
- Write such scripts in [[#LUA]] or in zScript.

## Differences from cMUD

- Not available. Triggers and aliases that were set to a Windows script language are imported, but do nothing when they
  fire.
