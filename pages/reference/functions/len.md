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

- Returns the number of characters, spaces included. An empty string, or a variable that does not exist, gives 0.
- A list counts the characters of its text form, separators included: `%len("a|b")` is 3. To count items, use
  [[%numitems]].

## Examples

```
#SHOW %len("ab de")
```
Shows `5`.
