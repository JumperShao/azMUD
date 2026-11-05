---
summary: Returns a string with its characters in reverse order.
syntax:
  - "%reverse(string)"
categories: [String]
related: ["%reversedir", "%pathreverse", "%upper", "%lower"]
---

`%reverse` writes a string backwards.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to reverse. |

## Details

- Returns the string with the last character first.
- To reverse a speedwalk path, use [[%pathreverse]]; to reverse a direction, [[%reversedir]].

## Examples

```
#SHOW %reverse("stressed")
```
Shows `desserts`.

## Differences from cMUD

- `%reverse` is an azMUD function. cMUD does not have it.
