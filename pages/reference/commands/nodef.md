---
summary: "Restores the special characters that the last #DEFAULT saved."
syntax:
  - "#NODEF"
categories: [Special characters]
related: ["#DEFAULT", "#VERBATIM"]
---

[[#DEFAULT]] saves your special characters (the command character, the separator and so on) and switches to the standard set.
`#NODEF` puts the saved ones back. It is for scripts that must run with the standard characters whatever you have set.

If there is nothing saved, it does nothing.

## Examples

```
#DEFAULT
#ALIAS test {#SHOW works}
#NODEF
```
Runs the middle line with the standard special characters, then restores yours.
