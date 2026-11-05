---
summary: Returns the current date, formatted like %time.
syntax:
  - "%date([format])"
categories: [Time]
related: ["%time", "%secs"]
---

`%date` returns today's date. It takes the same format codes as [[%time]]; without a format it gives the short date for
your region.

## Parameters

| Parameter | Description |
|---|---|
| `format` | Optional. How to write the date, with the codes of [[%time]]: `d`, `dd`, `ddd`, `dddd` for the day, `m`, `mm`, `mmm`, `mmmm` for the month, `yy`, `yyyy` for the year, and `ddddd` for the short date. Quote any text you want left as it is. |

## Details

- Returns the text, from the computer's clock.
- Without `format` the format is `ddddd`, the short date in your region's style. An empty format, `%date("")`, gives
  an empty string.
- Codes for times of day work as well, as they do in `%time`.

## Examples

```
#SHOW %date
```
Shows the short date, for example `17/10/2026`.

```
#SHOW %date("yyyy-mm-dd")
```
Shows `2026-10-17`.

## Differences from cMUD

- `%date` is not in cMUD, which uses `%time`. azMUD has it for zMUD scripts that do.
