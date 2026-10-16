---
summary: Expands the variables and functions in a string, to a depth you choose.
syntax:
  - "%expand(text [, level])"
categories: [String, Control]
related: ["%eval", "%literal", "%exec"]
---

`%expand` returns `text` with its `@variables`, `%functions` and `%1`-style parameters replaced by their values. The
argument reaches `%expand` unexpanded, so you decide how much expansion happens.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to expand. |
| `level` | Optional. 0 or left out: expand again and again until nothing changes. A positive number N: expand exactly N times. `-1`: expand only the `<...>` sections and evaluate the `[...]` sections, leaving the rest alone. `-2`: expand once, the way a trigger pattern is expanded (the same as 1). `-3`: expand only the `<...>` sections. |

## Details

- Returns the expanded text.
- Full expansion stops after 32 passes, so a variable that refers to itself does not hang the script.
- With `hp` at 5, `%expand("hp is <@hp> and [@hp+2]", -1)` is `hp is 5 and 7`, and with `-3` it is
  `hp is 5 and [@hp+2]`.

## Examples

```
#VAR zuggsoft "Zugg's virtual home."
#VAR email "zugg@zuggsoft"
#SHOW %expand(@email, 1)
```
Expands once and shows `zugg@zuggsoft`; the `@zuggsoft` inside the value is left alone.

```
#SHOW %expand(@email)
```
Expands fully: the `@zuggsoft` inside the value is expanded as well, and it shows `zuggZugg's virtual home.`.
