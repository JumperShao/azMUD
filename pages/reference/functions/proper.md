---
summary: Returns a string in lower case with its first letter capitalised.
syntax:
  - "%proper(string)"
categories: [String]
related: ["%upper", "%lower"]
---

`%proper` makes the whole string lower case and then capitalises the first letter of the string.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to convert. |

## Details

- Only the first character of the whole string is capitalised, not the first letter of each word.

## Examples

```
#SHOW %proper("this IS a test.")
```
Shows `This is a test.`

```
#SAY Hello, %proper(%1)!
```
Greets the name in the first parameter, whatever case it was typed in.
