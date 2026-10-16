---
summary: "Runs commands so that only one thread at a time can run a section of that name."
syntax:
  - "#SECTION name {commands}"
categories: [Threads]
related: ["#THREAD", "#WAIT", "#SIGNAL", "#WAITSIGNAL", "%section"]
---

When two threads change the same variables, they can step on each other, especially after a [[#WAIT]]. A section is a
named lock: while one thread runs the commands of section `name`, any other thread that reaches a section of the same
name waits until it is free.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the section. All blocks with the same name share one lock. |
| `commands` | The commands to run while holding the lock. |

## Details

- A thread that already holds the section may enter it again.
- Waiting threads go in first come, first served order. There is no timeout. Stopping a waiting thread, or aborting
  with [[#ABORT]], lets it out.
- `%section(name)` tells how many threads are running or waiting in a section.
- Keep sections short. Do not use [[#WAIT]], [[#PROMPT]] or [[#PICK]] inside one, because every other thread then waits too.
- Sections with different names that contain each other can deadlock: thread A holds `one` and wants `two`, while
  thread B holds `two` and wants `one`.
- Triggers normally run one after the other, so sections only matter once a script has used a command that lets
  other scripts run, such as [[#WAIT]].

## Examples

```
#SECTION VarSection {#IF (@varname = 1) {#SHOW "Value is:" @varname}}
```
Reads the variable while holding the lock.

```
#SECTION VarSection {varname = 2}
```
Another thread's change to the same variable cannot happen in the middle of the first one.

## Differences from cMUD

None.
