---
summary: Replaces every match of a regular expression in a string, with substitution text that can use captures, counters and conditions.
syntax:
  - "%subregex(text, pattern, replacement)"
categories: [String]
related: ["#SUB", "%regex", "%match", "%replace", "%subchar", "%pat", "%eval"]
---

`%subregex` looks for a regular expression in a text and replaces each match with the replacement text. The replacement
can refer to the parts of the match that were captured by the pattern's parentheses, which makes it the tool for
reshaping text: reordering fields, adding units, wrapping numbers in colour codes. The text you pass is not
changed. The function returns the new text.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to change. |
| `pattern` | The regular expression to look for. Case does not matter. As in cMUD's `#REGEX` help, `\a` is a letter (a-zA-Z), `\h` a hex digit (0-9A-F) and `\p` the `\|` character; `\p{...}` is still a Unicode property. |
| `replacement` | What each match becomes. See below for the codes it may contain. |

## Details

- Every match in the text is replaced, from left to right, including matches that are empty (`^` matches at the start).
- Text with no match is returned unchanged.
- Function calls and variables in the replacement are expanded once for each match when the replacement is in quotes. This lets the
  replacement calculate with the match: `"%eval(\1+10)"`.
- Do not use [[%pat]] in the replacement. Use `\1`, `\2` and so on.

**Referring to a capture.**

| In the replacement | Meaning |
|---|---|
| `\1`, `\2` ... | The first, second, ... captured group. |
| `\name` | A named group, from `(?<name>...)`. |
| `\'1'`, `\{1}`, `\<1>` | The same capture with delimiters, so text can follow straight away: `\'1'0` turns `100` into `1000`. |
| `\g{1}`, `\k'name'`, `(?P=name)` | The other forms of back reference. |
| `\042`, `\x41` | A character by octal code (3 digits) or hex code (2 digits). `\042` is `"`. |

- A backslash is read as a capture symbol only when what follows is valid. `\z` is not a capture, so it needs no
  escape and stays `\z`. To write a real capture symbol such as `\1` as plain text, double the backslash.

**Counters and lists (advanced substitutions).** These are case-sensitive.

| Code | Result |
|---|---|
| `(?INSTANCE)` | The number of the match, 1 for the first. |
| `(?MEMBER:ref)` | For a pattern like `(a\|b\|d)`, which alternative matched, as its position. `%subregex("abcdef","(a\|b\|d\|e)","(?MEMBER:1)")` gives `12c34f`. |
| `(?LIST:ref)` | A `\|` separated list of every match of that reference so far. |
| `(?ERROR)` | When the pattern is not valid, returns the text unchanged with a description of the error at its start, instead of stopping the script. |
| `(?DEBUG)` | Puts details of every match at the start of the result, as XML. |

Any reference can name a different match by adding `:instance`: an absolute number (`\'1:7'` is capture 1 of the 7th match), a
relative one (`(?MEMBER:3:-1)` is the previous match, `(?LIST:x:+1)` the next) or `$` for the last match (`(?LIST:7:$)`).

**Conditions.** `(?(ref)true|false)` inserts `true` when the reference was captured in this match, otherwise `false`.
The match counter can be tested too: `(?(>7)true)` or `(?(!=4)true|false)`. `(?($)text)` places `text` once at the end of the
result and `(?(^)text)` once at the start. A list in `(?(^)...)` is empty at that point because nothing has matched yet, so use
`(?(^)(?LIST:4:$))`.

## Examples

```
#SHOW %subregex("100 gold, 200 silver", "(\d+)", "%eval(\1+10)")
```
Shows `110 gold, 210 silver`.

```
#SHOW %subregex("100", "(\d+)", "\'1'0")
```
Shows `1000`.

```
#SHOW %subregex("Hello", "^", "\042\x41")
```
Shows `"AHello`: a quote and an `A` added at the start.

```
#SHOW %subregex("a b c gold", "\b\w\b(?= )", "[(?INSTANCE)]")
```
Shows `[1] [2] [3] gold`, numbering the single letters.

```
#SHOW %subregex("a,b,c", "(\w)", "\1(?($)=(?LIST:1:$))")
```
Shows `a,b,c=a|b|c`: after the last match, a list of everything captured.

## Differences from cMUD

- None known. The captures and the advanced substitutions follow cMUD's help.
