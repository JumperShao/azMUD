---
summary: Returns a string without the spaces at its start and end.
syntax:
  - "%trim(text)"
categories: [String]
related: ["%trimleft", "%trimright", "%replace", "%remove"]
---

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to trim. |

## Details

- Returns the text with spaces and tabs removed from both ends. Spaces inside the text are kept.
- To trim one end only use [[%trimleft]] or [[%trimright]].

## Examples

```
#SHOW |%trim(@row)|
```
Shows the row between bars with no space before or after it, such as `|1. actone ..... 12345|`.

```
#SHOW |%trim("  hello  ")|
```
Shows `|hello|`.

## Differences from cMUD

- None.
