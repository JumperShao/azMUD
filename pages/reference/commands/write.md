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

- The file must be inside azMUD's data directory, and must have been attached with [[#FILE]].

## Examples

```
#FILE 1 log.txt;#WRITE 1 {logged onto Dark Castle}
```
Appends a line to `log.txt`.

```
#FILE 6 rec.fil;#WRITE 6 {this is record 3} 3
```
Replaces line 3 of `rec.fil`.

## Differences from cMUD

- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
