# Functions

A function takes values and gives a value back. azMUD has hundreds of built-in functions, written `%name(arguments)`, and you
can write your own, called `@name(arguments)`.

## Calling a built-in function

A built-in function starts with `%`, then its name, then its arguments in parentheses, separated by commas:

```
#ECHO %upper(hello)
#ECHO %left(@name,3)
#IF (%len(@word) > 5) {#ECHO long}
```

The first shows `HELLO`, the second the first three letters of `@name`, and the third tests the length of a word.

A function can be used anywhere a value can: in an expression, inside a command's argument, or in text that goes to the MUD.
Its result is put in place with nothing added around it:

```
say %upper(@target) is here
```

If `@target` is `orc`, this sends `say ORC is here`.

Some rules:

- **Arguments are separated by commas.** A comma inside quotes, braces or a nested call does not split. To pass text with a
  comma, quote it: `%if(@a, "blue,bold", green)`.
- **Functions nest.** `%upper(%left(@name,1))` takes the first letter and makes it a capital.
- **Without arguments the parentheses are optional.** `%random` and `%random()` are the same.
- **Names are not case sensitive.** `%UPPER` works as well as `%upper`.
- **A name that is also a predefined variable is the variable without a `(`.** `%line` is the current line, `%line(1)` is a
  function that reads a line from the output.
- **An unknown function** is a warning in the editor and an error when the script runs (it gives empty text). The hint line shows each function's
  syntax. See [Debugging](debugging.md).

The functions are grouped by what they work on. The [function reference](../reference/index.md) has a page for every one.
Some of the commonly used ones:

| Group | Examples |
|---|---|
| Text | [[%left]], [[%right]], [[%copy]], [[%upper]], [[%lower]], [[%len]], [[%pos]], [[%replace]], [[%trim]], [[%concat]] |
| Numbers | [[%abs]], [[%round]], [[%random]], [[%mod]], [[%min]], [[%max]], [[%sqrt]] |
| Lists | [[%item]], [[%numitems]], [[%ismember]], [[%additem]], [[%delitem]], [[%sort]] |
| Records | [[%db]], [[%dbkeys]], [[%iskey]], [[%addkey]] |
| Matching | [[%match]], [[%regex]], [[%pat]], [[%grep]], [[%subregex]] |
| Choosing | [[%if]], [[%case]], [[%switch]] |
| Time | [[%time]], [[%date]] |
| Windows and dialogs | [[%prompt]], [[%pick]], [[%yesno]] |
| Map | [[%roomname]], [[%roomnum]], [[%pathfrom]] — see the [Mapper](../mapper/index.md) |

!!! tip "Calling a function for what it does"
    A few functions change something and also return a value, such as [[%arrset]] and [[%pop]]. If you do not want the
    value, call them with [[#CALL]]: `#CALL %pop(list)`. [[#NOOP]] would not run the function at all.

## Writing your own function

[[#FUNCTION]] defines a function made of a script:

```
#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}
#ECHO @MySum(1,3)
```

This shows `4`. The parts:

- `MySum` is the name. The names in parentheses (`$a`, `$b`) name the arguments. There must be no space between the name and
  the `(`. Each argument name starts with `$`, because each one is a [local variable](variables.md#local-variables).
- The script is in braces. It can hold any commands.
- [[#RETURN]] gives the function its value and stops it.

You call it with `@` in front of the name. That is how azMUD tells your functions from the built-in `%` ones. The `@` form
works in expressions and in text:

```
#IF (@MySum(2,3) = 5) {#ECHO correct}
say the total is @MySum(10,20)
```

### Parameters

Arguments arrive in three ways, and you can use whichever you like:

| Form | Meaning |
|---|---|
| `$a`, `$b` | the named parameters, when the function declares them |
| `%1`, `%2`... | the first, second... argument |
| `%numparam`, `%param(n)` | how many there are, and the nth one |

A function with no named parameters can take any number of arguments:

```
#FUNCTION Sum {
  $total = 0
  #LOOP %numparam {$total = $total + %param(%i)}
  #RETURN $total
}
#ECHO @Sum(1,2,3,4)
```

This shows `10`. `%numparam` is the number of arguments, and `%param(%i)` reads each in turn.

### #RETURN and #RESULT

[[#RETURN]] sets the value and leaves the function at once. [[#RESULT]] sets the value and goes on running, so you can set
the answer early and then clean up, or change the answer later.

```
#FUNCTION Check($a,$b) {
  #IF (!$a || !$b) {#RETURN 0}
  #RETURN 1
}
```

This returns 0 when either argument is empty or zero, and 1 otherwise. Without a `#RETURN` or `#RESULT`, the function gives
back nothing.

```
#FUNCTION Example {#RESULT "a value";#ECHO "cleaning up"}
```

This returns `a value`, and the `#ECHO` still runs.

### Local variables and side effects

Variables you make with `$` in a function are local to it. Globals are shared, so a function can read and change them:

```
#FUNCTION Hurt($amount) {
  #MATH hp (@hp - $amount)
  #RETURN @hp
}
```

A function can send commands to the MUD and use any other command. Keep functions short. They run to the end before the
script that called them continues, and a function body does not wait. Use a [thread](threads.md) for something that needs
[[#WAIT]].

### Where functions live

A function is a setting, like an alias. Define it in a class to keep it with the rest of a package:

```
#FUNCTION MySum($a,$b) {#RETURN ($a+$b)} Math
```

This puts the function in the class `Math`. Defining a function with the name of an existing one replaces it. `#FUNCTION` on
its own lists your functions, and `#FUNCTION name` shows one.

Functions can call functions. A function that calls itself works, and stops with a "nesting too deep" error after about 200 levels
rather than hanging.

## Inline functions

[[#VARFUNC]] defines a function whose body is an expression in a variable. It is the cMUD name for zMUD's `#FUNC`:

```
#VARFUNC MySum($a,$b) {$a+$b}
#EVALUATE @MySum(2,3)
```

This shows `5`. Imported zMUD functions arrive as these. Their arguments are put into the expression as text and not
calculated first, so use [[%eval]] for arithmetic on an argument:

```
#VARFUNC fact {%if(%1<=1,1,%1*@fact(%eval(%1-1)))}
#EVALUATE @fact(5)
```

This shows `120`. For anything that needs more than one expression, a `#FUNCTION` is easier to read.

## Functions in Lua

The body of a function can be Lua. Choose Lua in the setting's **Language** box and the body is a Lua chunk: its arguments are
`...` and `zs.param(n)`, and `return` gives the value. From a script, create one with `azmud.func`:

```lua
azmud.func("double", function(x) return x * 2 end)
```

Now `@double(21)` works in zScript and gives 42. A function made this way is not saved with your session, because the Lua
function it holds cannot be saved. See [Lua scripting](lua.md).

## Alias, function or variable?

| You want | Use |
|---|---|
| a name that **does** something when you type it | an [[#ALIAS]] |
| a name that gives a **value** you can use in an expression | a [[#FUNCTION]] |
| a short calculation shared by a few scripts | a [[#VARFUNC]] |
| a value that you set and read | a [[#VARIABLE|variable]] |
