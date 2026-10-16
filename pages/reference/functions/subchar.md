---
summary: Replaces each character of one list with the character at the same place in another list.
syntax:
  - "%subchar(text, old-characters, new-characters)"
categories: [String]
related: ["%replace", "%subregex", "%remove", "%upper", "%lower"]
---

`%subchar` swaps single characters throughout a text. It is a quick way to translate characters, or to delete
a set of them.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to change. |
| `old-characters` | The characters to replace. |
| `new-characters` | The replacements. The character at position 1 replaces the first old character, and so on. |

## Details

- Returns the changed text. Each character of `text` that appears in `old-characters` is replaced by the character at
  the same position in `new-characters`.
- When `new-characters` is empty, the old characters are deleted.
- When `new-characters` is shorter than `old-characters`, the old characters beyond its end are deleted.
- The comparison is case-sensitive.

## Examples

```
#SHOW %subchar("hello world", "hl", "12")
```
Shows `1e22o wor2d`.

```
#SHOW %subchar("hello world", "hl", "")
```
Shows `eo word`.

```
#SHOW %subchar(@line, "[]", "()")
```
Turns square brackets in a line into round brackets.

## Differences from cMUD

- None.
