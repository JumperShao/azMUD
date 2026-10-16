---
summary: Tests a string against a pattern and can save the parts that matched in variables.
syntax:
  - "%match(string, pattern [, variable ...])"
categories: [String, Comparison]
related: ["%grep", "%regex", "%subregex", "#TRIGGER", "%pos"]
---

`%match` checks whether `string` fits a pattern written like a trigger pattern. Parts of the pattern in brackets can
be stored in variables.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to test. |
| `pattern` | The pattern, in zScript pattern syntax (below). |
| `variable ...` | Optional. Names of variables that receive the bracketed parts, one for each pair of brackets, in order. One more name receives the length of the whole match. Use `$name` for a local variable; a plain name is also made local if it does not exist. |

## Details

- Returns the position where the match starts, counting from 1, or 0 when there is no match. A match anywhere
  in the string counts, so anchor the pattern with `^` and `$` to test the whole string.
- The match ignores case.
- Without matches the variables are left alone.
- The `($name:pattern)` form of a trigger does not work here; give the names as arguments.

## Pattern syntax

| Token | Matches |
|---|---|
| `*` | Any amount of text, or none. |
| `?` | One character. |
| `%d` | Digits. |
| `%n` | A number with a `+` or `-` sign. |
| `%w` | Letters (a word). |
| `%a` | Letters and digits. |
| `%s` | Spaces and tabs. |
| `%x` | Anything but white space. |
| `%y` | Like `%x`, and also matches at the start and end of the line. |
| `%p` | Punctuation. |
| `%q` | Like `%p`, and also matches at the start and end of the line. |
| `%t` | A direction command. |
| `[range]` | Any characters of the range: `[abc]`, `[a-c]`. |
| `^` and `$` | The start and the end of the line. |
| `(pattern)` | Saves the matched text. |
| `~` | Quotes the next character: `~*` is a star. |
| `{one\|two}` | Any of the strings. |
| `{^text}` | Anything except the string. |
| `@variable` | Any of the items of a list or keys of a record. |

## Examples

```
#SHOW %match("Zugg says Hi", "(%w) says (*)", Name, Message, X)
#SHOW @Name / @Message / @X
```
Shows `1`, then `Zugg / Hi / 12`; `X` is the length of the match.

```
#IF (%match(%1, "^[0-9]$")) {#SHOW one digit}
```
Tests that the text is a single digit.
