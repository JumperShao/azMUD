# Paths and speedwalking

A path is a route stored under a name. It is written as a **speedwalk**: `.3n2e` means three steps north, then two east.
Store it as `forest`, and typing `.forest` walks it. This guide is about paths you record or type yourself. To walk to a
room on the map, see the [mapper guide](../mapper/index.md) and [[#WALK]].

## Speedwalks

A speedwalk is a string of directions, each with an optional count in front. Start it with the speedwalk character, `.` by
default, and type it on the command line:

```
.3n2e
.2s3w
```

Directions follow your direction settings, so `u` and `d` work, and so do the directions you add with [[#DIRECTION]].
You can put any command in parentheses and it is sent where it stands:

```
.3n2w(unlock door;open door)s
```

`3n2w(unlock door;open door)s` sends `n` three times, `w` twice, the two door commands, then `s`. A speedwalk goes through
the command line like anything you type, so aliases still apply and the [mapper](../mapper/index.md) follows each move.

## Record a path

1. Run [[#MARK]] to start recording (or choose **Actions › Record Path**; the status bar shows "Recording path: .3n2e").
2. Walk the route. Repeated moves merge: `n` three times is `3n`.
3. Run `#PATH name` (or choose **Actions › Record Path** again, which asks for the name).

```
#MARK
n
n
e
#PATH forest
```

Now `.forest` walks it. [[#BACKUP]] takes the last step off the recording and walks back one step, and [[#RETRACE]] walks
the recorded path backwards. `..forest` (two speedwalk characters) walks a stored path in reverse.

!!! note
    Walking a path backwards only works where every step has an opposite. Through portals and one-way exits, walk by room
    with [[#WALK]] instead.

You can also store a path you typed yourself:

```
#PATH forest .3n2e
#PATH goshop {.3n2ws}
```

With no arguments, `#PATH` shows the path being recorded. [[#UNPATH]] removes a path.

## The path editor

In the [package editor](package-editor.md), choose **New ▾ › Path**. Type the **Name** and the **Speedwalk**. Beside the
box are the buttons:

![A path in the package editor](../images/shots/editor-path.png){ .shot }

*A path with the direction buttons.*

| Button | What it does |
|---|---|
| **N**, **NE**, **E** ... **U**, **D** | Add that direction at the caret. |
| Delete (the bin) | Removes one step before the caret: `3n` becomes `2n`. |
| **Reverse** | Reverses the whole path: `2nh` becomes `l2s`. |
| **Expand** | `3n` becomes `nnn`. |
| **Collapse** | `nnn` becomes `3n`. |
| **Enable keypad** | The numeric keypad's directions go in at the caret. Off by default, so keypad digits type counts. |

Each of these is an undo step. The panel reminds you: *Run it with .name (or ..name to walk it backwards).*

## Slow walking

A plain speedwalk sends every step at once. Some MUDs drop steps or punish fast movement, and sometimes a step fails
(a closed door, a monster in the way). A **slow walk** sends one step and waits for you to say it worked.

```
#SLOW .n2es
```

`#SLOW` sends the first step and waits. Confirm each step with [[#OK]], usually from a trigger that recognises the MUD's
reply to a good move:

```
#TRIGGER {^Exits:} {#OK}
```

| Command | Effect |
|---|---|
| [[#OK]] | Confirms the step so the next is sent. `#OK 1` sends it immediately and resumes a stopped walk. |
| [[#STEP]] | Sends the next step, or resumes a paused walk. With a path, starts that path step by step. |
| [[#PAUSE]] | Confirms the last step, then pauses. Resume with `#STEP`. |
| [[#STOP]] | Stops the walk. The unconfirmed step is not counted, and `#STEP` sends it again. |

A trigger can deal with a failed step:

```
#TRIGGER {^The door is closed} {#STOP;open door;#STEP}
```

If no `#OK` arrives, **Preferences › Scripting › Slow walking** says what happens: a timeout, and whether the timeout
aborts the walk or confirms the step.

## Walk to a room: #WALK and #RUN

With a map, [[#WALK]] finds the way to a room and sends the moves in the map's **walk mode**: Fast (all at once), Safe
(following the MUD's room output) or Slow (one step at a time, with the commands above). The mode is set in the map panel's
**Actions › Speedwalk Mode** menu or in **Map Preferences › Speedwalking**, and `%walkmode` reads it. See the [mapper guide](../mapper/index.md).

Many MUDs have their own command for several steps, such as `run 3en`. [[#RUN]] uses it:

```
#RUN temple
#RUN 2n3s6e
```

Set the run command in **Map Preferences › Speedwalking**, in the mapper configuration wizard, or in **Preferences ›
Scripting › General Scripting** ("Speedwalk run command"). With `run` set, `#RUN temple` sends `run 3en`. Without `%1` the path follows the command after a space; put `%1` in
the run command to say where the path goes (`#%1` sends `#3en`). Without a run command, `#RUN` is the same as `#WALK`. Doors, portals and other commands on the route are sent
between the runs as themselves.

[[#WALK]] and speedwalks such as `.2n3e` never use the run command.

## Examples

A route you use every day, as an alias that also does something at the end:

```
#PATH shop .3n2e
#ALIAS gs {.shop;buy bread}
```

A walk that stops when a monster shows up:

```
#TRIGGER {A gang member is here} {#PAUSE;kill gang}
```

Afterwards `#STEP` carries on.

Go home by the recorded path:

```
#MARK
... walk around ...
#RETRACE
```

## Events

A mapper walk raises `onRoomWalk` for each room it reaches and `onWalkEnd` when it arrives, and `onWalkMaze`,
`onWalkPause` and `onWalkResume` when it stops and goes on. See [events](events.md).
