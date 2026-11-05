# Control flow

Control flow decides which commands run and how many times. zScript has conditions ([[#IF]], [[#SWITCH]], [[#CASE]]) and
loops ([[#LOOP]], [[#FORALL]], [[#LOOPDB]], [[#WHILE]], [[#UNTIL]], [[#REPEAT]]), and commands to leave them early.

All of them take their commands in braces, and the commands in braces are an ordinary script: they can hold several
statements, other conditions, and other loops.

## #IF

`#IF (condition) {commands}` runs the commands when the condition is true. An optional second block runs when it is false.

```
#IF (@hp < 50) {cast heal}
#IF (@gold < 100000) {emote is poor} {emote is RICH}
```

The first line casts heal when `@hp` is under 50. The second sends one of two emotes.

The condition is an [expression](expressions.md) in parentheses. It is true when the result is anything other than 0,
the text `0` or empty text. So `#IF (@autosplit)` is true when the variable holds a non-zero value.

### Several statements and several lines

Blocks can run over many lines. Put the `{` on the line of the command, and the `}` where the block ends:

```
#IF (@hp < 30) {
  #ECHO Low health
  quaff heal
  flee
} {
  kill @target
}
```

When hit points are under 30 this shows a message, drinks a potion and flees. Otherwise it attacks the target.

### #ELSEIF and #ELSE

To choose between more than two outcomes, follow the `#IF` with `#ELSEIF` and `#ELSE` as the next statements:

```
#IF (@x = 1) {#ECHO one}
#ELSEIF (@x = 2) {#ECHO two}
#ELSE {#ECHO other}
```

The first test that is true runs and the rest are skipped. `#ELSEIF` and `#ELSE` must come straight after an `#IF` or another
`#ELSEIF`, and the `#IF` must not have a second block of its own. Anywhere else they are errors.

!!! note "cMUD has no #ELSE"
    In cMUD you write `#IF (a) {x} {y}`, or nest another `#IF` in the false block. Both still work in azMUD. A script that
    uses `#ELSEIF` or `#ELSE` will not run in cMUD.

### Matching and captures

An `=~` test saves the parts that matched. They are `%pat(1)`, `%pat(2)` and so on inside the commands:

```
#IF (%line =~ "You receive (%d) coins") {split %pat(1)}
```

In a trigger this sends `split` followed by the number from the line.

### Choosing a value

[[%if]] is the function form. Use it where a whole command does not fit:

```
#ALIAS ccc {cast %if(%1 = darker, sanct, fireball) %1}
```

This casts `sanct` when the first word is `darker`, otherwise `fireball`. Do not put `%1` in quotes here: `"%1"` is the
text `%1` itself. Only the chosen value is worked out.

## #SWITCH

`#SWITCH` is a tidy way to write a chain of `#IF` and `#ELSEIF`. It takes pairs of a condition in parentheses and a block.
The first true condition runs. A last block with no condition is the default.

```
#SWITCH (@hp < 20) {flee}
  (@hp < 50) {quaff heal}
  {kill rat}
```

This flees under 20, drinks a potion under 50 and attacks otherwise. The first pair must be on the line of `#SWITCH`. Put
the other pairs on lines of their own, indented.

There is a shorter form for comparing one value with several cases. Give the value in parentheses, then each case in
parentheses:

```
#SWITCH (@food) ("bread") {eat bread} ("apple") {eat apple} {#ECHO nothing to eat}
```

`("bread") {...}` means `(@food = "bread") {...}`, so the cases compare as `=` does (text ignoring case, numbers as
numbers). The default block works the same way. [[%switch]] is the function form.

## #CASE

[[#CASE]] picks a block by number. 1 runs the first block, 2 the second:

```
#CASE 2 {first} {second} {third}
```

This sends `second`. A number past the end wraps around, so with four blocks, 5 runs the first and 0 the last. It makes `%random` work as
a choice:

```
#CASE %random {Hello} {Hi there} {Hiya} {Hi}
```

This greets with one of four phrases.

## Loops

### #LOOP: counting

`#LOOP count {commands}` runs the commands once for each number from 1 to `count`. The current number is `%i`.

```
#LOOP 3 {north}
#LOOP 1,4 {get coins %{i}.corpse}
#LOOP 5,1 {#ECHO %i}
```

The first sends `north` three times. The second sends `get coins 1.corpse` up to `get coins 4.corpse`. The third counts
down from 5 to 1. A range `first,last` counts down when `first` is bigger. A negative count such as `-3` goes -1, -2, -3,
and 0 runs nothing. The numbers can be variables: `#LOOP @num {eat bread}`.

When letters or digits follow `%i` directly, write `%{i}` so the name is not read as a longer one: `%{i}th` shows `1th`,
while `%ith` is not `%i` at all.

In a loop inside another loop, `%i` is the outer counter and `%j` the one inside it, as in cMUD:

```
#LOOP 2 {#LOOP 3 {#ECHO %i.%j}}
```

This shows `1.1`, `1.2`, `1.3`, `2.1`, `2.2` and `2.3`.

### #FORALL: every item of a list

`#FORALL list {commands}` runs the commands for each item. The item is `%i`.

```
list = {sword|ring|shield}
#FORALL @list {repair %i}
```

This sends `repair sword`, `repair ring` and `repair shield`. A block that is only `%i` sends each item to the MUD as
text, even an item such as `#ECHO hi`. To run each item as a script, write `{#EXEC %i}`:

```
#FORALL {#ECHO one|#ECHO two} {#EXEC %i}
```

This shows `one` and `two`.

When the list is made of database records (from [[%find]] or `%query`), each record becomes the current record in turn, and
you read its fields with `&Field`.

### #LOOPDB: every pair of a record

`#LOOPDB record {commands}` goes through the keys and values of a record variable. `%key` is the key and `%val` the value.

```
#ADDKEY db Name Zugg
#ADDKEY db Race Dwarf
#LOOPDB @db {#ECHO %key: %val}
```

This shows `Name: Zugg` and `Race: Dwarf`. Pass `@db`, the value, not the bare name.

### #WHILE and #UNTIL: repeating on a condition

[[#WHILE]] tests before each round, so its commands may never run. [[#UNTIL]] tests after, so its commands always run once.

```
#VAR a 3
#WHILE (@a <> 0) {#ECHO @a;#ADD a -1}
```

This counts 3, 2, 1.

```
#VAR a 3
#UNTIL (@a = 0) {#ECHO @a;#ADD a -1}
```

The same count, written with `#UNTIL`, which stops when the condition becomes true.

A loop with a wait in it runs as a thread, so the rest of azMUD carries on between rounds:

```
#WHILE (@hp < 50) {drink potion;#WAIT 2000}
```

This drinks a potion every two seconds until hit points reach 50. See [Threads and timing](threads.md).

### #REPEAT: a number of times

`#REPEAT count {commands}` is the plain repeat. `%i` counts from 1.

```
#REPEAT 3 {#ECHO round %i}
#5 get coins
```

The first shows `round 1` to `round 3`. The second is the short form for a fixed number: `#5 get coins` is
`#REPEAT 5 {get coins}`. The count can be an expression: `#REPEAT (@n * 2) {...}`.

### Safety limits

A loop that would run more than a million times is stopped with an error (a `#LOOP` with a range that large does not start
at all). A condition that never changes, such as `#WHILE (1) {...}`, therefore ends instead of freezing azMUD. A script that runs for a long time without waiting also gives
way to the rest of azMUD every 50 milliseconds, so the window stays usable and **Esc** stops it.

If you want a loop that runs for ever, give it a [[#WAIT]] and it becomes a thread you can stop with [[#STOP]].

## Leaving a loop or a script

| Command | What it does |
|---|---|
| [[#BREAK]] | Leaves the innermost loop and carries on after it. |
| [[#CONTINUE]] | Skips the rest of this round and starts the next one. |
| [[#ABORT]] | Ends the current block of commands: the block of an `#IF`, or the whole loop when it is in a loop's commands (use `#CONTINUE` to end only this round). |
| `#ABORT all` | Stops this script and the scripts that called it. Other threads keep running. |
| [[#EXIT]] | Ends the whole script it is in, whatever blocks and loops it is inside. The script that called it carries on. |
| [[#RETURN]] | Ends a function and gives it a value. See [Functions](functions.md). |

```
#LOOP 10 {#IF (%i = 5) {#BREAK};#ECHO %i};#ECHO after
```

This shows 1, 2, 3, 4 and `after`.

```
#LOOP 10 {#IF (%i = 5) {#CONTINUE};#ECHO %i};#ECHO after
```

This shows 1 to 4, 6 to 10, and `after`. Five is skipped.

```
#ALIAS example {#LOOP 10 {#IF (%i = 5) {#EXIT};#ECHO %i}}
example;#ECHO after
```

This shows 1 to 4 and then `after`. `#EXIT` ended only the alias. Typed straight on the command line, `#EXIT` would end the
whole line, because a command line is one script.

`#ABORT` only ends the block it is in:

```
#IF (@Name = "Zugg") {Command 1;#ABORT;Command 2};Command 3
```

If the name matches, `Command 1` is sent, `Command 2` is skipped, and `Command 3` is sent. `#ABORT all` would skip `Command 3`
as well. For new scripts, prefer `#EXIT`, and `#BREAK` to leave a loop.

## Doing nothing

[[#NOOP]] ignores its arguments. It is useful as a placeholder block, or to put a comment where a command is needed.

## Quick reference

| To do this | Write |
|---|---|
| One test | `#IF (@a = 1) {...}` |
| Two ways | `#IF (@a = 1) {...} {...}` |
| Several tests | `#IF`, `#ELSEIF`, `#ELSE`, or `#SWITCH` |
| Choose by number | `#CASE n {a} {b} {c}` |
| Count | `#LOOP 10 {...}` or `#LOOP 1,10 {...}` |
| Every list item | `#FORALL @list {...}` |
| Every key of a record | `#LOOPDB @rec {...}` |
| While true | `#WHILE (cond) {...}` |
| Until true | `#UNTIL (cond) {...}` |
| N times | `#REPEAT n {...}` or `#n command` |
| Stop looping | `#BREAK` |
| Next round | `#CONTINUE` |
| End the script | `#EXIT` |
