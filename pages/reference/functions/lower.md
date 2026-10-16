---
summary: Returns a string in lower case.
syntax:
  - "%lower(string)"
categories: [String]
related: ["%upper", "%proper"]
---

`%lower` changes every letter of a string to lower case.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |

## Details

- Returns the text with every letter in lower case. Other characters are unchanged.
- You seldom need it for comparisons: `=`, [[%pos]], [[%begins]] and [[%match]] already ignore case.

## Examples

```
#SHOW %lower("this IS a test.")
```
Shows `this is a test.`
