---
summary: Returns a string without the spaces at its start and end.
syntax:
  - "%trim(text)"
categories: [String]
related: ["%trimleft", "%trimright", "%replace", "%remove"]
---

`%trim` removes the spaces and tabs at both ends of a string, for example from text captured by a trigger.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to trim. |

## Details

- Returns the text with spaces and tabs removed from both ends. Spaces inside the text are kept. Text that is all
  spaces gives an empty string.
- To trim one end only use [[%trimleft]] or [[%trimright]].

## Examples

```
#SHOW |%trim(@row)|
```
Shows the value of the variable `row` between bars, without the spaces at its ends.

```
#SHOW |%trim("  hello  ")|
```
Shows `|hello|`.
