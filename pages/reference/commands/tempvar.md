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

- The variable is gone when aMUD is closed or the session is reloaded.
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
