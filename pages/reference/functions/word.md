---
summary: Returns the nth word of a string, with words separated by spaces or by a delimiter you choose.
syntax:
  - "%word(text [, n [, delimiter]])"
categories: [Extraction, String]
related: ["%numwords", "%item", "%left", "%right", "%copy"]
---

`%word` picks one word out of a text. Use it to pull a name, a number or a field out of a line.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to take the word from. |
| `n` | Optional. Which word to return, counting from 1. The default is 1. |
| `delimiter` | Optional. The text that separates words. Without it, words are separated by spaces (and tabs). |

## Details

- Returns the word, or an empty string when there is no word `n`, or `n` is 0 or negative.
- With the default delimiter, runs of spaces count as one separator, so `a   b` has two words and leading or trailing
  spaces are ignored.
- With a delimiter, the text is split at every occurrence of it, and the delimiter can be several characters long.
  Empty words between two delimiters count as words, and the words keep any spaces around them.
- The match for a delimiter is case-sensitive.

## Examples

```
#SHOW %word("abc defg hijk lm", 3)
```
Shows `hijk`.

```
#SHOW %word("This, is a, test.", 2, ", ")
```
Shows `is a`.

```
#SHOW %word(%line(0), 1)
```
Shows the first word of the current line.

## Differences from cMUD

- With the default delimiter a run of spaces is one separator: `%word("a  b",2)` is `b`. cMUD 3.34 counts every single space, so word 2 is the empty word between the two spaces. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **String functions' edge cases** (`CmudStringQuirks`) on, and in a package that runs as cMUD.
