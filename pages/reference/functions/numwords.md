---
summary: Returns the number of words in a string.
syntax:
  - "%numwords(string [, delimiter [, compress]])"
categories: [String, Extraction]
related: ["%word", "%numitems", "%item"]
---

`%numwords` counts the words of a string. Words are separated by spaces unless you give another delimiter.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to count. |
| `delimiter` | Optional. The text that separates words. It can be more than one character and is matched as a whole. Without it, words are separated by spaces. |
| `compress` | Optional. When it is not 0, repeated delimiters count as one and empty words are not counted. |

## Details

- Returns the number of words. An empty string has 0 words.
- With the default delimiter, runs of spaces (and tabs) count once.
- With a delimiter of your own, two delimiters in a row make an empty word, which counts unless `compress` is set.

## Examples

```
#SHOW %numwords("This is a test.")
```
Shows `4`.

```
#SHOW %numwords("Emergency +++ Enemies +++ Fire+Water elementals", "+++")
```
Shows `3`.

## Differences from cMUD

- With the default delimiter a run of spaces is one separator: `%numwords("a b  c")` is 3. cMUD 3.34 counts every single space, so the empty word between two spaces counts (4). azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **String functions' edge cases** (`CmudStringQuirks`) on, and in a package that runs as cMUD.
