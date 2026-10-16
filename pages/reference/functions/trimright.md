---
summary: Returns a string without the spaces at its end.
syntax:
  - "%trimright(text)"
categories: [String]
related: ["%trim", "%trimleft", "%replace"]
---

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to trim. |

## Details

- Returns the text with spaces and tabs removed from the end. The start is left as it is.

## Examples

```
#SHOW |%trimright("  hello  ")|
```
Shows `|  hello|`.

## Differences from cMUD

- None.
