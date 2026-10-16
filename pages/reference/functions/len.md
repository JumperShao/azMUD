---
summary: Returns the length of a string.
syntax:
  - "%len(string)"
categories: [String]
related: ["%left", "%pos", "%numwords", "%numitems"]
---

`%len` counts the characters in a string.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |

## Details

- Returns the number of characters, spaces included. An empty string gives 0.

## Examples

```
#SHOW %len("ab de")
```
Shows `5`.
