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
| `level` | Optional. 0 or left out: expand again and again until nothing changes. A positive number N: allow N variable lookups; the last one gives the variable's stored text instead of its value. `-1` and `-3`: zMUD's `<...>` and `[...]` sections, which cMUD 3.34 no longer has (see below). `-2`: expand once, the way a trigger pattern is expanded. |

## Details

- Returns the expanded text.
- Full expansion stops after 32 passes, so a variable that refers to itself does not hang the script.
- The level counts variables, not passes over the text. With `a=1`, `#VARFUNC b @a` and `#VARFUNC c @b`,
  `%expand(@c,1)` is `@b` (c's stored text), `%expand(@c,2)` is `@a`, and `%expand(@c)` is 1.
- With level -1 or -3 the `<...>` and `[...]` stay as written: in an expression the references are expanded once
  (`%expand("v <@a> [@a+1]",-1)` is `v <5> [5+1]` when `@a` is 5), and in text nothing changes.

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

## Differences from cMUD

None known. The level's meaning follows the cMUD source (a budget of variable lookups).
