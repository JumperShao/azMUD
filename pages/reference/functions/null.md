---
summary: Tests whether a string is empty, or returns an empty string.
syntax:
  - "%null(string)"
  - "%null()"
categories: [Comparison, String]
related: ["%len", "%isnumber", "#VARIABLE", "#UNVAR"]
---

`%null` returns 1 when the string is empty and 0 when it is not. An undefined variable counts as empty. Without an
argument it returns an empty string, which is a way to write one in a script.

## Parameters

| Parameter | Description |
|---|---|
| `string` | Optional. The text to test. Without it the function returns an empty string. |

## Details

- A single space is not empty: `%null(" ")` is 0.
- An undefined variable is empty.

## Examples

```
#VAR a {}
#VAR b { }
#UNVAR c
#SHOW %null(@a) %null(@b) %null(@c)
```
Shows `1 0 1`: an empty variable is null, a variable holding a space is not, and an undefined variable is null.

```
#IF (%null(@target)) {#SAY Set a target first.}
```
Warns when the `target` variable has no value.
