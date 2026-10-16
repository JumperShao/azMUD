---
summary: Tests whether a string ends with another string.
syntax:
  - "%ends(string, suffix)"
categories: [String, Comparison]
related: ["%begins", "%pos", "%right", "%rightback"]
---

`%ends` is true when `string` finishes with `suffix`.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to test. |
| `suffix` | The text it should end with. |

## Details

- Returns 1 when it does and 0 when it does not.
- The comparison ignores case.
- An empty `suffix` always matches.

## Examples

```
#TRIGGER {^(*)$} {#IF (%ends(%1, ".")) {#SHOW a sentence}}
```
Shows a note for each line that ends with a full stop.
