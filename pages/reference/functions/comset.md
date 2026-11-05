---
summary: Sets a property of an object.
syntax:
  - "%comset(object, name, value [, argument, ...])"
categories: [Misc]
related: ["%comget", "%url", "%sqldb", "%sql", "#COM", "#CALL"]
---

`%comset` changes a property of an object that a variable holds. In azMUD the objects are the ones made by [[%url]],
[[%sqldb]] and [[%sql]]. Use it with [[#CALL]]. It is the function form of `#VAR obj.Property value`.

## Parameters

| Parameter | Description |
|---|---|
| `object` | The name of the variable that holds the object, without the `@`. |
| `name` | The property to set. It is not case sensitive. |
| `value` | The new value. |
| `argument` | Optional. Index arguments, for properties that need one, such as `Params`. |

## Details

- Returns nothing (an empty value).
- If the variable does not hold an object, or the property cannot be set, the script stops with an error.

## Examples

```
#VAR u %url("http://example.com/")
#CALL %comset(u,"Host","example.org")
```
Changes the host of the URL object. `#VAR u.Host example.org` does the same.

## Differences from cMUD

- Names are not case sensitive; cMUD's COM property names are.
- azMUD has no COM objects (see [[%comcreate]]); the objects are its own.
