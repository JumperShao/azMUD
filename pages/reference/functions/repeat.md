---
summary: Returns a string repeated a number of times.
syntax:
  - "%repeat(string, n)"
categories: [String]
related: ["%concat", "%insert", "%format"]
---

`%repeat` joins `n` copies of a string. Use it for rulers, padding and spacing.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to repeat. |
| `n` | How many copies. A number below 0 gives none, and the most is 100000. |

## Details

- Returns the copies joined together; an empty string when `n` is 0.

## Examples

```
#SHOW %repeat(".", 15)
```
Shows 15 dots.

```
#SHOW %repeat("-=", 20)
```
Shows a ruler of forty characters.
