---
summary: Puts a backslash in front of the special characters of a regular expression.
syntax:
  - "%quoteregex(string [, extra [, notquoted]])"
categories: [String]
related: ["%regex", "%subregex", "%quote"]
---

`%quoteregex` makes text safe to use inside a regular expression, so that characters such as `.` and `*` match
themselves.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to quote. |
| `extra` | Optional. More characters to quote. |
| `notquoted` | Optional. Characters that are not to be quoted even though they normally are. |

## Details

- Quotes these characters with a backslash: `\ . ^ $ * + ? ( ) [ ] { }`.
- The `|` character is not quoted unless you list it in `extra`.
- Returns the quoted string.

## Examples

```
#SHOW %quoteregex("1.5 (approx)")
```
Shows `1\.5 \(approx\)`.

```
#IF (%regex(@line, %quoteregex(@name))) {#SAY found it}
```
Looks for the text of `name` in a line, as plain text.
