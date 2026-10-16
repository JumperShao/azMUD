---
summary: "Turns command-line parsing on or off, so what you type is sent exactly as typed."
syntax:
  - "#VERBATIM [on|off]"
categories: [Settings, Special characters]
related: ["#ALIAS", "#CMD"]
---

When parsing is on (the default), the command line understands your command character, `;` separators, aliases and
speedwalks. With parsing off, everything you type goes to the MUD as it is. This is the same setting as Options › Parse.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. `1` turns parsing on, `0` turns it off. Without it, parsing is toggled. |

## Examples

```
#VERBATIM 0
```
Sends whatever you type to the MUD unchanged.

```
#VERBATIM
```
Switches between the two settings.
