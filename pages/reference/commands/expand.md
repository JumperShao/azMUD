---
summary: "Shows its arguments after variables and functions have been expanded, without running them."
syntax:
  - "#EXPAND text"
categories: [Control, Display]
related: ["#EXECUTE", "#SHOW", "#ECHO", "#EVALUATE"]
---

`#EXPAND` writes its text to the output window after expanding variables and functions in it. Nothing in the text is
run. It is a way to see what a command or trigger body will turn into.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to expand. Several arguments are joined with spaces. |

## Examples

```
#VAR hp 120
#EXPAND my hp is @hp
```
Shows `my hp is 120`.

## Differences from cMUD

- cMUD has no help article for `#EXPAND` and gives no abbreviation for it. In azMUD you type the full name.
