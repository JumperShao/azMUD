---
summary: Returns a string in upper case.
syntax:
  - "%upper(text)"
categories: [String]
related: ["%lower", "%proper", "%subchar"]
---

`%upper` changes every letter of a string to upper case.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to convert. |

## Details

- Returns the text with every letter in upper case. Other characters are unchanged. Accented letters are converted
  too.

## Examples

```
#SHOW %upper("you feel better")
```
Shows `YOU FEEL BETTER`.
