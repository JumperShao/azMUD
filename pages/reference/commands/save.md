---
summary: "Saves your settings now."
syntax:
  - "#SAVE"
categories: [Files, Settings]
related: ["#LOAD", "#UNLOAD", "#NOSAVE", "#BACKUP"]
---

azMUD saves your aliases, triggers, variables and layout in the background as you change them. `#SAVE` does it right
away, which is useful in a script that is about to do something risky, or before you close the program from a script.

## Details

- It takes no arguments. cMUD's help documents none, though older zMUD help showed an optional file name; a file name
  is ignored.
- It also writes the [[%setglobal]] values to the globals file.
- Settings marked with [[#NOSAVE]] are still not saved.

## Examples

```
#SAVE
```
Writes all settings to disk now.

## Differences from cMUD

None.
