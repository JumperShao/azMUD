---
summary: "Shows text in the output as if the MUD had sent it as MXP, with secure tags allowed."
syntax:
  - "#MXP [mode] text"
categories: [Protocols, Display]
related: ["#MXPTRIG", "#SHOW", "#ECHO", "#PUEBLO"]
---

`#MXP` writes text to the output like [[#SHOW]], but treats it as MXP. Tags such as `<color red>` and `<send>` in the text work,
including the ones that only the MUD may send ("secure" tags).

## Parameters

| Parameter | Description |
|---|---|
| `mode` | Optional. `1` or `0` before the text. See below. |
| `text` | The text, with MXP tags. Variables and functions in it are expanded. |

## Details

- If the text begins with a function call, write the mode first (`#MXP 1 %concat(...)`). Without it, the function's result
  can be taken as the mode.
- aMUD reads the mode and then shows the text the same way for both values.

## Examples

```
#MXP 1 %concat("<color ",%pref(ForeCol7)," >Hello folks </color>")
```
Shows `Hello folks` in the colour that the preference gives.

```
#MXP <send>look</send> around
```
Shows a clickable `look`.

## Differences from cMUD

- In cMUD the mode turns secure mode on (`1`, the default) or off (`0`). aMUD ignores the difference.
