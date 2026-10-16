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
| `format` | Optional. A string of format codes and other characters, described below. Without it, or empty, the long form `Sat October 17, 2026 6:26:13 pm` is used. |

## Details

**Format codes.** Each code stands for a part of the date or time. Repeating a code changes its width or form.

| Code | Result |
|---|---|
| `d` / `dd` | Day of the month, `5` or `05`. |
| `ddd` / `dddd` | Day of the week, short (`Sat`) or long (`Saturday`). `aaa` and `aaaa` do the same. |
| `ddddd` / `dddddd` | The date in your system's short or long form. |
| `m` / `mm` | Month number, `7` or `07`. |
| `mmm` / `mmmm` | Month name, short (`Oct`) or long (`October`). |
| `yy` / `yyyy` | Year, `26` or `2026`. `e`, `y` and `yyy` work the same way. |
| `h` / `hh` | Hour, `6` or `06`. |
| `n` / `nn` | Minute, `5` or `05`. |
| `s` / `ss` | Second, `5` or `05`. |
| `z` / `zzz` | Millisecond, `7` or `007`. |
| `t` / `tt` | The time in your system's short or long form. |
| `c` | The short date and the long time together. |
| `am/pm`, `a/p` | `am` or `pm` (`a` or `p`). The letters follow the case you type. |

- The hour is on the 24-hour clock unless the format contains `am/pm` or `a/p`, which switches it to 12 hours.
- `m` or `mm` means minutes, not the month, when it comes right after an hour code (`h:mm`). Use `n` for minutes
  anywhere else.
- Text inside quotes is kept as it is: `"at" h:nn`. Characters that are not codes, such as `#`, `:` and `-`, pass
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

- `%time` follows cMUD's codes (they are Delphi's date formats). Edge cases of unusual combinations may differ.
- aMUD also has [[%date]], which formats the same way and defaults to the short date.
