---
summary: Matches a string against a regular expression, returning the position and storing the captured parts in variables.
syntax:
  - "%regex(string, pattern [, var1, var2, ...])"
categories: [String, Extraction]
related: ["%match", "%subregex", "%pat", "%quoteregex", "#REGEX"]
---

`%regex` looks for a regular expression in a string. It returns where the match starts, and can put the parts that the
parentheses of the expression caught into variables. It is [[%match]] with a regular expression in place of a
zScript pattern.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to search. |
| `pattern` | A Perl-style regular expression. |
| `var1, var2, ...` | Optional. The names of variables (without `@`) that receive the captured parts, in order: the first for the first pair of parentheses, and so on. A name starting with `$` is a local variable and is created for you. |

## Details

- Returns the position of the match, counting from 1, or 0 when the pattern does not match. Nothing is stored when
  there is no match.
- The variables are filled in order with the captured parts. The variable after the last captured part receives the
  length of the whole match. Any variables after that are set to empty.
- Matching does not care about the case of letters. Start the pattern with `(?-i)` to make it count.
- The captured parts are also available as [[%pat]] numbers after a match.
- The `($localvar:wildcard)` form of zScript patterns does not work in `%regex`.
- To search for text that holds special characters, quote it with [[%quoteregex]].

## Examples

```
#SHOW %regex("Zugg says Hi", "(\w+) says (.+)", Name, Message, X)
```
Shows `1`, and sets `Name` to `Zugg`, `Message` to `Hi` and `X` to `12`, the length of the match.

```
#IF (%regex(%1, "^(\d+)/(\d+)hp", $cur, $max)) {#SAY $cur of $max}
```
Reads a `current/maximum` hit point reading from the first parameter into two local variables.

```
#IF (%regex(@line, "(?-i)^Orc")) {#SAY A capital Orc}
```
A case-sensitive test.

## Differences from cMUD

- The `(?-i)` option to make a match case-sensitive is the regular expression's own, as in cMUD.
