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
| `type` | Optional. The kind to look for: `alias`, `trigger`, `variable` (`var`), `alarm`, `macro` (`key`), `button`, `event`, `function` (`func`), `menu`, `tab`, `direction` (`dir`), `location` (`loc`), `path`, `status`, `gauge`, `class` or `module`. Without it, any kind counts. |

## Details

- Returns 1 when it exists and 0 when it does not. An empty name, or a type that is not in the list, gives 0.
- A trigger is found by its name or by its pattern; an event handler by its name or its event; a macro by its key.
- A `$name` local is looked up in the running script only, whatever the type.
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
