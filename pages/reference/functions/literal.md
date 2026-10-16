---
summary: Returns its argument exactly as written, without expanding it.
syntax:
  - "%literal(text)"
categories: [String, Control]
related: ["%expand", "%eval", "%stripq"]
---

`%literal` stops variables and functions in its argument from being expanded or evaluated. It is useful in a function
body to see exactly what was passed in.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to return as it is. |

## Details

- Returns the argument's text untouched. With several arguments they are joined with commas.
- Without an argument it returns an empty string.

## Examples

```
#FUNC test {%literal(%1)}
```
A function that returns whatever text it was given, unexpanded.
