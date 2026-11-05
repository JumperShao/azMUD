---
summary: Converts a value to a string.
syntax:
  - "%string(value)"
categories: [Conversion, String]
related: ["%int", "%float", "%number", "%quote"]
---

`%string` turns a number, list or record into the text it displays as. Use it when a script needs the text of a
value, for example before comparing it with another string.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to convert. |

## Details

- Returns the value's text, without quotes: `%string(12)` is `12`.
- A list becomes its items joined with `|`.

## Examples

```
#SHOW %len(%string(12345))
```
Shows `5`, the number of characters in the text of the number.

## Differences from cMUD

- cMUD's help says quotes are added around the value. azMUD returns a plain string, and the result still counts as
  a string, so no quotes show.
