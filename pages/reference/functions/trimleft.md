---
summary: Returns a string without the spaces at its start.
syntax:
  - "%trimleft(text)"
categories: [String]
related: ["%trim", "%trimright", "%replace"]
---

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to trim. |

## Details

- Returns the text with spaces and tabs removed from the start. The end is left as it is.

## Examples

```
#SHOW |%trimleft("  hello  ")|
```
Shows `|hello  |`.

## Differences from cMUD

- None.
