---
summary: Returns 1 when a named setting is enabled, 0 when it is disabled and -1 when it does not exist.
syntax:
  - "%trigger(name [, type])"
categories: [Triggers, Settings]
related: ["%class", "%state", "%defined", "#TRIGGER", "#T+", "#T-"]
---

`%trigger` tests whether a setting is turned on. Despite its name it works for any kind of setting, not only
triggers: classes, aliases, triggers, buttons and so on. It does the same as [[%class]]. (The name is left from zMUD,
when classes held only triggers.)

## Parameters

| Parameter | Description |
|---|---|
| `name` | The setting's name (its ID), or a class name or path. A trigger is also found by its pattern, a macro by its key and an event handler by its event name. |
| `type` | Optional. The kind of setting to look for: `class` (or `module`), `alias`, `trigger`, `macro` (or `key`), `button`, `variable` (or `var`), `alarm`, `event`, `function` (or `func`), `menu`, `path`, `status`, `gauge`, `tab`, `direction` (or `dir`) or `location` (or `loc`). Case does not matter. Without it all kinds are searched, classes first, then triggers, aliases and the rest in that order. |

## Details

- Returns `1` when the setting is enabled, `0` when it is disabled, and `-1` when no such setting exists.
- A setting counts as disabled when it is turned off itself or when its class is turned off.
- Do not confuse the function `%trigger(name)` with the variable `%trigger` (no parentheses), which holds the line that
  fired the last trigger.

## Examples

```
#SHOW %trigger(t1)
```
Shows `1` when the setting `t1` is on.

```
#IF (%trigger(Combat) = 1) {#SHOW Combat triggers are on}
```
Tests a class by name.

```
#IF (%trigger(Healer) = -1) {#SHOW There is no setting called Healer}
```
Reports a name that does not exist.
