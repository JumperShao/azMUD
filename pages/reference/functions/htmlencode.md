---
summary: Turns <, > and & in a string into HTML entities.
syntax:
  - "%htmlencode(text)"
categories: [String, Conversion]
related: ["%htmldecode"]
---

`%htmlencode` makes text safe to put in HTML or MXP by replacing `&`, `<` and `>` with `&amp;`, `&lt;` and `&gt;`.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to encode. |

## Details

- Returns the encoded text. Other characters, quotes included, are left as they are.
- If you display the result with `#SHOW`, the window may read the entities as markup and show `<` and `>` again.

## Examples

```
#VAR t %htmlencode("a < b & c")
```
Sets `t` to `a &lt; b &amp; c`.
