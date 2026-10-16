---
summary: Returns a string with another string put in at a position.
syntax:
  - "%insert(item, string, start)"
categories: [String]
related: ["%delete", "%copy", "%replace", "%remove"]
---

`%insert` puts `item` into `string` so that it starts at position `start`.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The text to put in. |
| `string` | The text to put it into. |
| `start` | The position the new text starts at, counting from 1. A position past the end adds it at the end; below 1 adds it at the start. |

## Details

- Returns the new string. The original is not changed.

## Examples

```
#SHOW %insert(",", 1234, 2)
```
Shows `1,234`.
