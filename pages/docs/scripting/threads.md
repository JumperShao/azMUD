# Threads and timing

Most scripts run from start to end in a moment. Some need to pause: send a command, wait two seconds, send the next. A script
that waits becomes a **thread**, and azMUD carries on with everything else while it waits.

## #WAIT

[[#WAIT]] pauses the rest of the script for a number of milliseconds (1000 is one second):

```
#WAIT 2000;kill citizen
```

This waits two seconds, then attacks.

```
#LOOP 10 {kill %{i}.bear;#WAIT 5000}
```

This attacks ten bears, five seconds apart.

The wait does not freeze azMUD. The MUD's text keeps arriving, triggers keep firing, and you can type commands. The rest of
the script runs when the time is up.

An alias with waits in it is the easiest way to space out a sequence of commands:

```
#ALIAS leave {open door;#WAIT 500;n;#WAIT 500;close door}
```

`#WAIT` with no number gives way for an instant. It moves the rest of the script into a new thread without delay.

!!! warning "Other scripts run while you wait"
    Because everything else keeps going, the state of the game can change during a wait. Check the things you rely on after
    the wait, not before it. If two scripts wait and then change the same variable, they can finish in either order. Use
    [[#SECTION]] (below), or an [alarm](#alarms-for-timing), when order matters.

## #WAITFOR

[[#WAITFOR]] pauses the script until a line from the MUD, or a prompt with no end of line yet, matches a pattern. It lets you follow a conversation with the MUD
in a straight line instead of a chain of triggers:

```
buy bread;#WAITFOR {^You buy} 3000;eat bread
```

This buys bread and eats it once the shop confirms the sale. If no confirmation comes within three seconds, the rest of
the script is cancelled and nothing is eaten.

The full form is `#WAITFOR {pattern} [timeout [{on-match} [{on-timeout}]]]`:

```
recall;#WAITFOR {The Temple Square} 3000 {#ECHO Back at the temple} {#ECHO Recall failed}
```

This waits up to three seconds for the room name and says whether it came. Either way the script then goes on with its
next command. To give only the timeout block, write `{}` for the match block.

Things to know:

- The pattern uses the same [wildcards as triggers](patterns.md). It is tested against complete lines only, so a prompt
  that has no end of line (such as a `Password:` prompt) matches only once its line ends.
- After the match, the parts caught by parentheses are `%pat(1)`, `%pat(2)`... (not `%1`: the `%1`... of the running alias keep
  their values). Named groups are locals, and `%line` is the line that matched.
- **A timeout with no `{on-timeout}` block cancels the rest of the script.** Give a timeout block when the script
  should go on.
- For anything longer than a short sequence, a trigger is usually clearer.

## Threads by name

Any script that waits is a thread. [[#THREAD]] starts one on purpose, with a name you can use later:

```
#THREAD counter {#WHILE (1) {#WAIT 1000;#ADD n 1}}
```

This starts a thread called `counter` that adds one to `n` every second, for ever. The thread starts right after the
current command line finishes.

| Command | What it does |
|---|---|
| `#THREAD` | Lists the running threads as `number: name`. |
| `#THREAD name` | Names the thread the script is running in. |
| `#THREAD name {commands}` | Starts a new thread running the commands. |
| [[#STOP]] `name` | Ends a thread. It runs no more of its script. (`#STOP` alone stops a slow walk.) |
| [[#SUSPEND]] `name` | Pauses a thread at its next wait. |
| [[#RESUME]] `name` | Lets a suspended thread go on. |
| [[#WAITTHREAD]] `name` | Waits until a thread has ended, or with `suspend` until it is suspended or waiting. |

```
#THREAD walker {#WALK temple}
#WAITTHREAD walker
cast 'bless'
```

This starts a thread, waits until it has ended, then goes on. If the thread does not exist or has ended, the script does not
wait.

[[%threadid]] and [[%threadname]] give the number and name of the running thread. The Esc key stops every running thread and
wait.

## Signals

A signal is a flag one thread sets and another waits for.

```
#THREAD healer {#WAITSIGNAL hurt;cast heal}
#SIGNAL hurt
```

The thread waits until `#SIGNAL hurt` runs, then casts a heal. [[#WAITSIGNAL]] takes a timeout and two blocks, as `#WAITFOR`
does: `#WAITSIGNAL hurt 5000 {cast heal} {#ECHO nobody was hurt}`.

A signal stays set once it has been raised. A later `#WAITSIGNAL` for the same name does not wait at all. To use the same
signal again, reset it first:

```
#SIGNAL hurt 0
```

`#SIGNAL` with no arguments lists the signals. All threads waiting for a signal are released when it is set.

## #SECTION

Threads that change the same variables can trip over each other. [[#SECTION]] lets one thread at a time into a named block
of commands. The others wait their turn:

```
#SECTION gold {gold = @gold + 100}
```

Use the same name wherever the same data is touched. [[%section]] tells you how many threads are inside or waiting.

!!! warning "Keep sections short"
    Do not use `#WAIT`, `#PROMPT` or other waits inside a section: every other thread that wants the section waits for you.
    Sections with different names that contain each other can deadlock.

## Alarms for timing

A thread with a wait is one way to run something later. An [[#ALARM]] is the other, and it has no ordering problems because
every run starts fresh.

```
#ALARM {+5} {save}
#ALARM autosave {-30:00} {save}
#ALARM {*10} {#ECHO ten seconds}
```

The first runs once, five seconds from now. The second runs every 30 minutes of connected time. The third runs when the
seconds on the clock are a multiple of 10. Alarms are settings: you can find them in the package editor, turn them off with
[[#SUSPEND]], and read or change their time with [[%alarm]].

| Use | When |
|---|---|
| `#WAIT` | the commands that follow belong to the same sequence: attack, wait, attack |
| `#ALARM` | something happens on a timer, whatever else is going on: save every half hour, a one-off reminder |
| `#WAITFOR` | the next step depends on what the MUD says |
| a [trigger](patterns.md) | the same reaction every time a line arrives |

## What blocks and what does not

| This... | ...does not block azMUD | Notes |
|---|---|---|
| [[#WAIT]], [[#WAITFOR]], [[#WAITSIGNAL]], [[#WAITTHREAD]] | yes, it is a wait | the rest of the script runs later |
| [[#PROMPT]], [[#PICK]], [[#YESNO]] and their functions | yes, it waits for the dialog | cancelling leaves the variable unchanged |
| a long loop with no wait | it gives way every 50 ms | see below |
| a function body or [[%exec]] | no wait is possible | it runs straight through |

### Long scripts

A script that runs for more than about 50 milliseconds without waiting gives way to the rest of azMUD, so the window stays
usable and **Esc** can stop it. While it has given way, the MUD's incoming text is held until the script ends or reaches a
real wait. This keeps a long loop from seeing the game change in the middle of its work. Timers, alarms and commands you
type still run in the meantime.

If a long calculation should let the MUD's text through, put a `#WAIT 1` in the loop.

### Threads are cooperative

Threads in azMUD take turns on one script thread. They switch at a wait, and when a long script gives way. Two threads never run
at the same instant, so a short script that does not wait cannot be interrupted. Races can only happen across waits. This is
more predictable than cMUD, where the same scripts could race at any time.

### Runaway scripts

A loop of more than a million rounds, and a script that calls itself more than 200 levels deep, are stopped with an
error. Esc stops everything: threads, waits, open dialogs and loops. Scripts you start afterwards run normally.

## Quick reference

| To do this | Write |
|---|---|
| Wait 2 seconds | `#WAIT 2000` |
| Wait for a line | `#WAITFOR {pattern} 5000 {found} {timed out}` |
| Run in the background | `#THREAD name {commands}` |
| Stop it | `#STOP name` |
| Tell another thread | `#SIGNAL name` and `#WAITSIGNAL name` |
| Take turns | `#SECTION name {commands}` |
| Do something later | `#ALARM {+10} {commands}` |
