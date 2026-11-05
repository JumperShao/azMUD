---
summary: Returns a property of an object, or calls one of its methods.
syntax:
  - "%comget(object, name [, argument, ...])"
categories: [Misc]
related: ["%comset", "%url", "%sqldb", "%sql", "#COM", "#CALL"]
---

`%comget` reads a property of an object that a variable holds, or calls a method of it and returns the result. In
azMUD the objects are the ones made by [[%url]], [[%sqldb]] and [[%sql]]. It is the function form of the dot syntax:
`%comget(u,"Host")` is the same as `@u.Host`, and `%comget(u,"Get")` is `@u.Get`.

## Parameters

| Parameter | Description |
|---|---|
| `object` | The name of the variable that holds the object, without the `@`, or another `%comget` that returns an object. |
| `name` | The property or method. It is not case sensitive. |
| `argument` | Optional. Arguments for a method, or the index of an indexed property. |

## Details

- Returns the value of the property or method. When it is itself an object, store it with [[#VARIABLE|#VAR]] or give it to
  another `%comget` or [[%comset]].
- If the variable does not hold an object, or the object has no such property, the script stops with an error.

## Examples

```
#VAR u %url("http://example.com/index.html")
#SHOW %comget(u,"Host")
```
Shows `example.com`.

## Differences from cMUD

- Names are not case sensitive; cMUD's COM property names are.
- azMUD has no COM objects (see [[%comcreate]]); the objects are its own.
