---
summary: Returns the current date and time, formatted as you choose.
syntax:
  - "%time([format])"
categories: [Time, Misc]
related: ["%date", "%secs", "%alarm", "#ALARM"]
---

`%time` gives the date and time of your computer's clock, in a long readable form by default or in any layout you
describe with a format string.

## Parameters

| Parameter | Description |
|---|---|
| `format` | Optional. A string of format codes and other characters, described below. Without it, `%time()` gives the long form `Sat October 17, 2026 6:26:13 pm`. A format that is given but empty, such as `%time("")`, gives an empty string. |

## Details

**Format codes.** Each code stands for a part of the date or time. Repeating a code changes its width or form.

| Code | Result |
|---|---|
| `d` / `dd` | Day of the month, `5` or `05`. |
| `ddd` / `dddd` | Day of the week, short (`Sat`) or long (`Saturday`). `aaa` and `aaaa` do the same. |
| `ddddd` / `dddddd` | The date in your system's short or long form, for example `17/10/2026`. |
| `m` / `mm` | Month number, `7` or `07`. |
| `mmm` / `mmmm` | Month name, short (`Oct`) or long (`October`). |
| `yy` / `yyyy` | Year, `26` or `2026`. `y` gives two digits like `yy`, and `yyy` four like `yyyy`. `e` is the same as `y`. |
| `h` / `hh` | Hour, `6` or `06` (`18` on the 24-hour clock). |
| `n` / `nn` | Minute, `5` or `05`. |
| `s` / `ss` | Second, `5` or `05`. |
| `z` / `zzz` | Millisecond, `7` or `007`. `zz` is the same as `z`. |
| `t` / `tt` | The time in your system's short or long form. |
| `c` | The short date and the long time together. |
| `am/pm`, `a/p` | `am` or `pm` (`a` or `p`). Typed with a capital first letter (`AM/PM`, `A/P`), they give `AM`, `PM`, `A`, `P`. |
| `ampm` | Your system's own morning and afternoon designators, such as `AM` and `PM`. |

- The hour is on the 24-hour clock unless the format contains `am/pm`, `a/p` or `ampm` anywhere, which switches it to
  12 hours.
- `m` or `mm` means minutes, not the month, when it follows an hour code directly or after a `:` or a space (`h:mm`,
  `hh mm`). Use `n` for minutes anywhere else.
- Codes are not case sensitive: `HH:NN` is the same as `hh:nn`.
- Text inside quotes is literal: `"at" h:nn`. An `am/pm` inside quotes does not switch to the 12-hour clock. Characters that are not codes, such as `#`, `:` and `-`, pass
  through.
- The names of days and months, and the date and time forms, follow your computer's language settings.
- `%time()` with no format is the same as `%time("ddd mmmm d, yyyy h:nn:ss am/pm")`.

## Examples

```
#SHOW %time()
```
Shows the long form, such as `Sat October 17, 2026 6:26:13 pm`.

```
#SHOW %time("hh#nn#ss")
```
Shows the time with `#` between the parts, such as `18#26#13`.

```
#SHOW %time("yyyy-mm-dd hh:nn")
```
Shows a date and time such as `2026-10-17 18:26`.

```
#SHOW %time("h:nn am/pm")
```
Shows a time such as `6:26 pm`.

```
#FORALL {a|d|m|y|e|c|t|h|n|s|z} {#SHOW %i: %time(%i) | %time(%i%i) | %time(%i%i%i) | %time(%i%i%i%i)}
```
Shows a table of what each code gives at each length.

## Differences from cMUD

- `%time` follows cMUD's codes (they are Delphi's date formats). Unusual combinations, such as a code repeated more
  times than the table shows, may give a different result.
- azMUD also has [[%date]], which formats the same way and defaults to the short date.
