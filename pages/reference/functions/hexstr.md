---
summary: Converts a number to a hexadecimal string.
syntax:
  - "%hexstr(number [, digits])"
categories: [Conversion, Math]
related: ["%hexnum", "%hexcolor"]
---

`%hexstr` writes a number in hexadecimal.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number. |
| `digits` | Optional. The least number of digits to return; shorter results are padded with zeros on the left. |

## Details

- Returns capital hex digits, without a prefix.

## Examples

```
#SHOW %hexstr(255)
```
Shows `FF`.

```
#SHOW %hexstr(10, 4)
```
Shows `000A`.
