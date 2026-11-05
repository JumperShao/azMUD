---
summary: Tests a string against a pattern and can save the parts that matched in variables.
syntax:
  - "%match(string, pattern [, variable ...])"
categories: [String, Comparison]
related: ["%grep", "%regex", "%subregex", "#TRIGGER", "%pos"]
---

`%match` checks whether `string` fits a pattern written like a trigger pattern. The parts of the pattern in parentheses
can be stored in variables.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to test. |
| `pattern` | The pattern, in zScript pattern syntax (below). |
| `variable ...` | Optional. Names of variables (without `@`) that receive the parts in parentheses, one for each pair, in order. The name after the last part receives the length of the whole match, and any names after that are set to empty. A plain name sets a variable of the profile, created if needed; `$name` is a local variable of the script and is created for you. |

## Details

- Returns the position where the match starts, counting from 1, or 0 when there is no match. A match anywhere
  in the string counts, so anchor the pattern with `^` and `$` to test the whole string.
- The match ignores case.
- When there is no match the variables are left alone.
- `($name:pattern)` in the pattern puts that part into the local variable `$name`, as in a trigger.
- The parts are not saved for [[%pat]]; use `=~` for that.

## Pattern syntax

| Token | Matches |
|---|---|
| `*` | Any amount of text, or none. |
| `?` | One character. |
| `%d` | Digits. |
| `%n` | A number, with or without a `+` or `-` sign. |
| `%w` | Letters (a word). |
| `%a` | Letters and digits. |
| `%s` | Spaces and tabs. |
| `%x` | Characters other than white space. |
| `%y` | Like `%x`, but can also match nothing. |
| `%p` | Punctuation. |
| `%q` | Like `%p`, but can also match nothing. |
| `%t` | A direction command. |
| `%e` | The escape character (the start of an ANSI code). |
| `[range]` | One or more characters of the range: `[abc]`, `[a-c]`. |
| `^` and `$` | The start and the end of the line. |
| `(pattern)` | Saves the matched text. |
| `($name:pattern)` | Saves the matched text in the local variable `$name`. |
| `~` | Quotes the next character: `~*` is a star. |
| `{one\|two}` | Any of the strings. |
| `{^one\|two}` | Matches no text itself, and fails where one of the strings comes next. |
| `@variable` | Any of the items of a list, or keys of a record, held in the variable. |

## Examples

```
#SHOW %match("Zugg says Hi", "(%w) says (*)", Name, Message, X)
#SHOW @Name / @Message / @X
```
Shows `1`, then `Zugg / Hi / 12`; `X` is the length of the match.

```
#IF (%match(%1, "^%d$")) {#SHOW a number}
```
In an alias, tests that the first parameter is made of digits only.

```
#IF (%match(@line, "^($who:%w) says ($msg:*)")) {#SAY $who said $msg}
```
Puts the speaker and the message into local variables.

## Differences from cMUD

- cMUD ignores `($name:pattern)` in `%match`; azMUD fills the local variable `$name`.
