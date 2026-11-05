---
summary: "Creates a global variable that is not saved with your settings."
syntax:
  - "#TEMPVAR name value [class]"
categories: [Variables]
related: ["#VARIABLE", "#UNVAR", "#NOSAVE"]
---

A temporary variable behaves like any global variable but lives only in memory. It is never written to your settings, which
makes it the right place for a password you do not want saved, or for scratch values.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The variable name, without `@`. |
| `value` | The value, worked out like the value of [[#VARIABLE]]: a number or an expression is calculated, a word or quoted text stays text. |
| `class` | Optional. The class to create it in. |

## Details

- The variable is gone when azMUD is closed or the session is reloaded.
- [[#NOSAVE]] makes an existing setting unsaved in the same way.

## Examples

```
#TEMPVAR passwd "test"
```
Creates `@passwd` for this session only.

```
#TEMPVAR kills 0
```
A counter that starts at 0 each session.

## Differences from cMUD

- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
- A value that is a function call is stored as the function returned it: `#VAR zr %upper("@zv")` stores `@ZV`. cMUD 3.34 expands the result again and trims its end, so it stores `@zv`'s value, and `%upper("%1")` stores nothing. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Stored function results are expanded again** (`CmudReexpandResults`) on, and in a package that runs as cMUD. The same applies to `name = %func(...)`.
