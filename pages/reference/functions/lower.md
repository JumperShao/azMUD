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

- Returns the converted text.

## Examples

```
#SHOW %lower("this IS a test.")
```
Shows `this is a test.`
