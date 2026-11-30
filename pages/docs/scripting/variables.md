# Variables

A variable holds a value that your scripts use again later: your hit points, a target, a list of friends. This page covers the
language side of variables. The [Variables guide](../guides/variables.md) shows how to see and change them in the
package editor, and [Predefined variables](../reference/variables.md) lists the read-only ones such as `%char` and `%line`.

## Setting and reading

Set a variable by assigning to it, or with [[#VARIABLE]] (shortest form `#VAR`):

```
gold = 1000
#VAR gold 1000
```

Both set `gold` to 1000. Read it by putting `@` in front of the name:

```
#ECHO I have @gold coins
kill @target
#IF (@gold > 500) {#ECHO rich}
```

Assignment is a statement of its own and has no `@` on the left. Write `gold = 5`, not `@gold = 5`. azMUD still accepts the
second form for old zMUD scripts, and the syntax check warns about it.

Names are not case sensitive, and variables are created the first time you assign to them. Reading a variable that does not
exist gives empty text.

To see a variable, use `#VAR name`, or `#VAR` on its own to list them all.

### A name held in a variable

Put `@` in front of the *name* to use the value of another variable as the name:

```
#VAR slot gold
#VAR @slot 250
```

The second line sets the variable called `gold`, because `@slot` is `gold`. `@{...}` builds a name from parts: if `n` holds 2, `@{item@n}` reads the variable `item2`.

### Keys and positions

A dot continues into a list or record: `@char.name` is the `name` key of `char`, and `@list.2` is the second item of a list.
You can assign the same way: `char.name = Zugg`, `list.2 = ring`. `@a.@b` does not work. To use a variable as the key, use
[[%db]] or [[%item]].

### Classes

Settings live in classes. A variable can name its class in the path: `@combat/hp` is `hp` in the class `combat`, `@/hp` is the
top level, and `@./hp` the current class. `@//Package/Class/name` starts at a package, module or window, and in azMUD also at an ordinary top-level class (in cMUD 3.34
`@//Combat/hp` is empty when `Combat` is an ordinary class; the
[cMUD compatibility switch](expressions.md#cmud-compatibility-switches) `CmudPackagePaths` and packages that run as
cMUD do the same). A plain `@hp` looks in the running
setting's class, then its parents, then everywhere that is enabled. A variable in a disabled class is hidden unless you give
the full path.

When you assign to a variable that already exists, azMUD changes the existing one wherever it is. To create a separate one in
the current class, use `#VAR ./name value` or [[#NEWVAR]].

## Local variables

A name that starts with `$` is a **local variable**. It exists only inside the script that made it, and it is gone when the
script ends. It cannot clash with a global of the same name and it is faster to use.

```
#ALIAS total {
  #LOCAL $n
  $n = 0
  #LOOP 5 {$n = $n + %i}
  #ECHO $n
}
```

Typing `total` shows `15`. [[#LOCAL]] declares locals, and assigning to a new `$name` creates one.

The rules:

- A local is visible in the block where it was made and in the blocks inside it. A local made inside a `{...}` block of an
  `#IF` is not visible after it.
- Reading a local after the block that made it has ended is an error, and so is an unknown `$name` in an expression. In
  text, a `$word` that the script never declares is left as it is.
- On the command line, a local lasts for that one line.
- Named parameters are locals: `#ALIAS kk($target) {kill $target}`, and so are named captures in a pattern such as
  `($who:%w)`. See [Trigger patterns](patterns.md).
- Locals are not saved. Use a global when the value must still be there the next time the script runs.

A local is read when a setting is created from a script, so this creates an alias called `heal` that casts heal:

```
$spell = heal
#ALIAS $spell {cast $spell}
```

Use that to build settings in a loop. It replaces zMUD's `<...>` syntax.

## Saved and unsaved variables

Variables made with `#VAR` or an assignment are settings: they are saved with your session and survive restarts. Two commands
make variables that are not saved:

- [[#TEMPVAR]] makes a variable that is gone when you close the session.
- [[#NOSAVE]] does the same for a variable that exists already.

Use them for passwords and for scratch values that you do not want written to disk. [[#UNVAR]] removes a variable.

A variable can have a default value. `#VAR hp 10 50` sets `hp` to 10 with the default 50, and [[#RESET]] puts every variable
back to its default.

For values shared by all your sessions, see [[%setglobal]] and [[%getglobal]].

## Types

A variable has a type, and azMUD chooses it from the value. You can read and change it with [[%vartype]].

| Code | Type | Holds |
|---|---|---|
| 0 | Auto | whatever you give it: a number stays a number (see below) |
| 1 | Integer | a whole number |
| 2 | String (expanded) | text with variables replaced when it is read; what `#VAR x {...}` gives. It is never worked out as a calculation (`{5-3}` stays `5-3`; use [[%eval]]) |
| 3 | String (literal) | text, exactly as typed |
| 4 | String list | items separated by `\|` |
| 5 | Database record | `key=value` pairs |
| 6 | Array | numbered values, counting from 0 |
| 7 | Float | a number with a fraction |
| 8 | Object | an object such as a SQL query or a URL; it is not saved |

```
#VAR a 1
#CALL %vartype(a,7)
#EVALUATE (@a / 2)
```

This makes `a` a Float, so the division shows `0.5`. An integer variable would give `0`.

**How an Auto variable is read.** cMUD looks at an Auto value each time it is read, and azMUD does the same:

- A number, or plain text, is used as it is.
- A value that starts with `@`, `%`, `(`, `-`, `{` or `&` is worked out as an expression (a record's `key=value` text
  is not).
- A number followed by an operator (`+ - * / & < > ! ~`) is worked out: `5-3` reads as 2, `100/@temp` as 20 when
  `@temp` is 5.
- Other text with `@` or `%` in it is expanded: `hi @who` reads as `hi Zugg`.

So text from the MUD such as `10/20`, stored in an Auto variable, reads as `0` (whole-number division). Store such
text in quotes (`#VAR hp "10/20"`) or give the variable the String type to keep it as text.

!!! note "How a value is stored"
    `#VAR b @a+1` stores the result (3 when `a` is 2). `#VAR b {@a+1}` stores the text `2+1`. `#VAR b "@a+1"` stores the
    literal `@a+1`. The table is in [Expressions](expressions.md#how-a-value-is-read-in-a-command).

## String lists

A string list is a value with items separated by `|`. Write one in braces and azMUD makes it a list:

```
friends = {Zugg|Darker|Fang}
#ECHO @friends
```

This shows `Zugg|Darker|Fang`. Items are numbered from 1.

```
#ECHO %item(@friends,2)
#ECHO @friends.2
#ECHO %numitems(@friends)
#IF (%ismember(Fang,@friends)) {#ECHO Fang is a friend}
```

These show `Darker`, `Darker`, `3` and the message. [[%ismember]] returns the position of the item, which is 0 (false) when
it is not there.

Change a list in place with commands:

```
#ADDITEM friends Chiara
#ADDITEM friends Zugg
#DELITEM friends Darker
#SORT friends
#ECHO @friends
```

This shows `Chiara|Fang|Zugg`. [[#ADDITEM]] leaves the list alone when it already holds the item, so the second `Zugg` was
not added twice. That check is case sensitive (`zugg` would be added), while [[#DELITEM]] and [[%ismember]] ignore case. [[#SORT]] keeps a list sorted from then on, so later `#ADDITEM`s go in order.

The `%function` forms return a new list and leave the variable alone, so assign the result back:

```
friends = %additem("Bob",@friends)
friends = %delitem("Fang",@friends)
```

See [[%additem]], [[%delitem]], [[%delnitem]], [[%replaceitem]], [[%sort]] and [[%numitems]].

Go through a list with [[#FORALL]]:

```
#FORALL @friends {tell %i Hello}
```

This sends `tell Chiara Hello` and so on. See [Control flow](control-flow.md).

An item that holds a `|` is put in double quotes in the list: `"Personal|Clan"`.

!!! note "Text is not a list until it is converted"
    A value built with `%concat` or read from text such as `"a|b|c"` is a string with bars in it. List functions still work on
    it, splitting it at each `|` every time, which is slow for long lists. [[%list]] converts text to a real list.

## Records

A record is a set of named values, like a row in a table. It is also called a database variable. Its text form is
`key=value|key=value`.

```
#ADDKEY char Name Zugg
#ADDKEY char Level 20
#ECHO @char.Name is level @char.Level
```

This shows `Zugg is level 20`. [[#ADDKEY]] adds or changes a key, and the variable is created when it does not exist. You can
also write a record in braces, or assign to a key directly:

```
char = {Name=Zugg|Level=20}
char.Level = 21
```

Read a key with `@char.Level` or [[%db]]`(@char,Level)`. Use `%db` when the key's name is in a variable:

```
#VAR field Level
#ECHO %db(@char,@field)
```

Remove a key with [[#DELKEY]] and show a record with [[#SHOWDB]]. Go through all its keys with [[#LOOPDB]]:

```
#LOOPDB @char {#ECHO %key: %val}
```

This shows `Name: Zugg` and `Level: 21`. Pass the value of the variable (`@char`), not its name.

Records can hold lists and other records, to any depth:

```
friends = {Zugg|Darker}
#ADDKEY char friends @friends
#ECHO @char.friends.2
```

This shows `Darker`. [[%json]] turns a list or record into JSON text and back:

```
#ECHO %json(@char)
```

!!! warning "Do not build a record with %concat"
    Join keys with [[#ADDKEY]] or a braced literal instead of building the `key=value|key=value` text by hand. Text built by
    hand is slower and does not keep nested lists and records.

## Arrays

An array is a numbered list of values, counting from **0**, where a string list counts from 1. Make one with
[[%array]], read it with [[%arrget]] and change it with [[%arrset]]. They take the *name* of the variable, without the `@`.

```
#VAR a %array(1,"hello",3)
#ECHO %arrget(a,1)
#CALL %arrset(a,5,"new")
#SHOWARR a
```

This shows `hello`, and then the array after it grew to six elements. [[%arrhigh]] gives the number of the last element, and
an element that does not exist reads as empty text. Use [[#CALL]] to run `%arrset` when you do not need the value it returns.

## Databases

For larger collections, azMUD has record databases: files of records with named fields, kept in the session's data folder.
You open one with [[#DBLOAD]] and move around with [[#DBFIRST]], [[#DBNEXT]] and [[#DBGET]]. The current record is `%rec`, and its
fields are `&Name`.

```
#DBLOAD equip
#DBFIRST
#WHILE (!%null(%rec)) {#SHOW &Name;#DBNEXT}
```

This shows the `Name` of every record in the current view. [[#DBPUT]] changes a record, [[#DBSAVE]] writes the database to disk,
and [[%find]] searches it. Records are named by number and the first two letters of the database: `20eq` is record 20 of
`equip.db`.

## References

[[%ref]] returns a reference: a variable that holds it is another name for the variable it points at, so reading and
assigning go through to the original. This is how a function can change a variable it is given.

## Quick reference

| To do this | Write |
|---|---|
| Set a variable | `x = 5` or `#VAR x 5` |
| Read it | `@x` |
| Add to a number | `#ADD x 1` |
| Calculate and store | `#MATH x (@a * 2)` |
| Local variable | `$x = 5` |
| Unsaved variable | `#TEMPVAR x 5` |
| Add to a list | `#ADDITEM list item` |
| Item number n | `%item(@list,n)` or `@list.n` |
| Set a key | `#ADDKEY rec key value` or `rec.key = value` |
| Read a key | `@rec.key` or `%db(@rec,key)` |
| Delete a variable | `#UNVAR x` |
| Check if it exists | `%defined(x)` |
