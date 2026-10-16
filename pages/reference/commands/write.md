---
summary: "Writes a line to a file opened with #FILE."
syntax:
  - "#WRITE filenum text [line]"
categories: [Files]
related: ["#FILE", "#READ", "#CLOSE", "#ERASE", "#TYPE"]
---

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The file slot, from 1 to 10. |
| `text` | The text to write. |
| `line` | Optional. For slots 6 to 10, the line (record) number to replace; the file is extended with blank lines if it is shorter. `0` or no value appends. Slots 1 to 5 always append. |

## Details

- The file must be inside aMUD's data directory, and must have been attached with [[#FILE]].

## Examples

```
#FILE 1 log.txt;#WRITE 1 {logged onto Dark Castle}
```
Appends a line to `log.txt`.

```
#FILE 6 rec.fil;#WRITE 6 {this is record 3} 3
```
Replaces line 3 of `rec.fil`.
