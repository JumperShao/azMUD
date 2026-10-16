---
summary: "Deletes a variable."
syntax:
  - "#UNVAR name [class]"
categories: [Removing settings, Variables]
related: ["#VARIABLE", "#TEMPVAR", "#UNALIAS", "#UNTRIGGER"]
---

`#UNVAR` removes a variable and its value.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The variable's name, usually written without the `@`. The name is expanded once, so `@b` means "the variable whose name is in `@b`". |
| `class` | Optional. Only the variable in this class is removed. |

## Details

- A warning says so when there is no such variable.

## Examples

```
#UNVAR tank
```
Deletes `@tank`.

```
#VAR a 123;#VAR b a;#UNVAR @b
```
`@b` holds the text `a`, so this deletes the variable `a`.
