---
summary: Turns HTML entities in a string back into characters.
syntax:
  - "%htmldecode(text)"
categories: [String, Conversion]
related: ["%htmlencode"]
---

`%htmldecode` is the reverse of [[%htmlencode]]: `&lt;`, `&gt;`, `&amp;`, `&quot;`, numeric entities and the other
standard HTML entities become the characters they stand for.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to decode. |

## Details

- Returns the decoded text.

## Examples

```
#SHOW %htmldecode("Tom &amp; Jerry")
```
Shows `Tom & Jerry`.
