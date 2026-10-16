---
summary: Removes the first item of a list variable and returns it.
syntax:
  - "%pop(listname)"
categories: [Lists, Variables]
related: ["%push", "%additem", "%delitem", "%item", "%numitems"]
---

`%pop` takes the first item off a list that is kept in a variable. It returns the item and leaves the rest in the
variable, so it is how a script works through a queue.

## Parameters

| Parameter | Description |
|---|---|
| `listname` | The name of the variable that holds the list, without the `@` (`List`, not `@List`). A local variable is written with its `$`. |

## Details

- Returns the first item and changes the variable to the list without it.
- Returns an empty string when the list is empty, and the variable is left as it was.
- [[%push]] puts an item on the front of a list, but returns the new list and does not change the variable.

## Examples

```
#VAR List {a|b|c}
#SHOW %pop(List)
#SHOW @List
```
Shows `a`, then `b|c`.

```
#WHILE (%numitems(@todo) > 0) {#SEND %pop(todo)}
```
Sends each command of the list `todo` in turn, emptying it.
