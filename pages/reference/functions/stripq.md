---
summary: Returns a string with its double quotes removed.
syntax:
  - "%stripq(text)"
categories: [String]
related: ["%quote", "%replace", "%stripansi"]
---

Older versions of cMUD removed quotes inside the arguments of functions automatically. Now only the quotes around
the whole argument are removed. `%stripq` gives scripts written for the old behaviour a way to strip the rest.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to clean. |

## Details

- Returns the text with every double quote (`"`) removed, wherever it is. Single quotes are kept.

## Examples

```
#SHOW %stripq("a""b")
```
Shows `ab`: the quote inside the text is removed.

## Differences from cMUD

- None.
