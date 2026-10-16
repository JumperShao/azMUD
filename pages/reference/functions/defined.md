---
summary: Tells whether a variable or other setting exists.
syntax:
  - "%defined(name [, type])"
categories: [Settings, Variables]
related: ["%class", "%trigger", "%vartype", "#VARIABLE", "#UNVAR", "%null"]
---

`%defined` is true when something with a given name exists. By default it looks for a variable, then for any other
kind of setting with that name. A variable that is set to an empty value still exists.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name to look for. A name that starts with `$` is a local variable of the running script. |
| `type` | Optional. The kind to look for: `alias`, `trigger`, `macro`, `button`, `path`, `variable`, `status`, `class`, `menu`, `event` or `module`, as in [[#T+]]. |

## Details

- Returns 1 when it exists and 0 when it does not. An empty name gives 0.
- `%isdefined` is the same function.

## Examples

```
#VAR a {}
#VAR b { }
#UNVAR c
#SHOW a:%defined(a) b:%defined(b) c:%defined(c)
```
Shows `a:1 b:1 c:0`.

```
#IF (%defined(heal,alias)) {heal}
```
Runs `heal` only when you have an alias with that name.
