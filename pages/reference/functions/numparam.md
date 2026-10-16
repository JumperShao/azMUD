---
summary: Returns how many parameters were passed to the alias or function that is running.
syntax:
  - "%numparam()"
categories: [Variables, Control]
related: ["%param", "%params", "#ALIAS", "#FUNCTION"]
---

Inside an alias or a function, `%numparam` is the number of parameters it was called with. Use it with [[%param]] to loop
over every parameter.

## Details

- Returns the number of parameters, 0 when there are none.
- Words separated by spaces are separate parameters. A quoted phrase or a group in braces is one parameter.

## Examples

```
#ALIAS testParam {#SAY %numparam()}
testParam 123 "456 789" {abc def}
```
Says `3`: the quoted phrase and the braced group each count once.

```
#ALIAS each {#LOOP %numparam {#SAY %param(%i)}}
```
An alias that says each of its parameters on its own line.
