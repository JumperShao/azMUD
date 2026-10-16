---
summary: Returns the position of one string inside another.
syntax:
  - "%pos(find, string)"
categories: [String, Extraction]
related: ["%begins", "%ends", "%left", "%right", "%copy", "%match"]
---

`%pos` finds the first place where a piece of text occurs in a string. Note the order of the arguments: what you look
for comes first.

## Parameters

| Parameter | Description |
|---|---|
| `find` | The text to look for. It is plain text, not a pattern. |
| `string` | The text to search in. |

## Details

- Returns the position of the first match, counting from 1, or 0 when it is not found.
- The case of letters does not matter.
- An empty `find` gives 0.
- To test only the start or the end of a string, use [[%begins]] or [[%ends]].

## Examples

```
#SHOW %pos(ABC, 12AB56ABC10ABC)
```
Shows `7`.

```
#IF (%pos(orc, @line)) {#SAY An orc.}
```
Tests whether the variable `line` mentions an orc, in any case.
