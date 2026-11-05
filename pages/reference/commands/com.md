---
summary: "Calls a method of an object held in a variable."
syntax:
  - "#COM varname methodname [arguments]"
categories: [Other languages, Functions]
related: ["#CALL", "%comget", "%comset", "%sqldb", "%url"]
---

`#COM` calls a method on an object. The objects azMUD has are the SQL connection ([[%sqldb]]), the SQL query (`%sql`) and
the URL object ([[%url]]). `#CALL @var.Method` does the same and is easier to read.

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The variable holding the object, without the `@`. |
| `methodname` | The method to call. Names are not case sensitive. |
| `arguments` | Optional. Values passed to the method. |

## Details

- If the variable does not hold an object, an error is reported.
- The return value is discarded. To use it, call the method in an expression: `@obj.Method(args)`.

## Examples

```
#COM q Next
```
Calls `Next` on the object in the variable `q`.

```
#CALL @q.Next
```
The same call.

## Differences from cMUD

- cMUD's objects are Windows COM (OLE Automation) objects. They do not exist on azMUD, so `%comcreate` is not
  available, and no outside programs can be driven this way. `#COM` works on azMUD's own objects only.
