---
summary: Returns a string with every occurrence of some text replaced by other text.
syntax:
  - "%replace(string, old [, new])"
categories: [String]
related: ["%remove", "%subregex", "%subchar", "%delete", "%insert"]
---

`%replace` swaps every occurrence of `old` in a string for `new`. Use it to clean up text, or to change the separator of
a list.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to change. |
| `old` | The text to look for. It is plain text, not a pattern. |
| `new` | Optional. The text to put in its place. Without it, `old` is removed. |

## Details

- Returns the changed string. When `old` is not found, or is empty, the string is returned unchanged.
- The match is exact: the case of letters matters.
- Every occurrence is replaced, from left to right. The replaced text is not searched again:
  `%replace("aaa", "aa", "b")` is `ba`.
- For patterns, or to use the matched text in the replacement, use [[%subregex]].
- To remove only the first occurrence, use [[%remove]].

## Examples

```
#SHOW %replace(abcdabcd, bc, AAA)
```
Shows `aAAAdaAAAd`.

```
#SHOW %replace(abcdabcd, bc)
```
Shows `adad`: with no `new`, the text is removed.

```
#SHOW %max(%replace(@priceList, "|", ","))
```
With `priceList` set to `3|17|5`, turns the list into the arguments of [[%max]] and shows `17`.
