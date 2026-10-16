---
summary: Puts the quote character in front of every special character of a string.
syntax:
  - "%quote(string [, extra [, notquoted]])"
categories: [String]
related: ["%quoteregex", "%stripq", "%literal", "%char"]
---

`%quote` makes a string safe to use inside a command, trigger or alias, where characters such as `;`, `%` and `@` would
otherwise mean something. It puts the quote character `~` in front of each of them.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to quote. |
| `extra` | Optional. More characters to quote. |
| `notquoted` | Optional. Characters that are not to be quoted even though they normally are. |

## Details

- Quotes these characters: `~ # ; @ % $ & { } ( ) [ ] * ? ^ |`.
- Returns the string with `~` placed before each one. The quote character in use is always `~` here.
- For a regular expression, use [[%quoteregex]].

## Examples

```
#SHOW %quote("50% off; buy @shop")
```
Shows `50~% off~; buy ~@shop`.

```
#SHOW %quote("a-b*c", "-")
```
Shows `a~-b~*c`.
