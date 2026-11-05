# Walking

The mapper can take you to any room it can find a path to. It works out the cheapest path from where you are, including doors, portals and exits with their own commands, and sends the steps.

![A walk in progress: the path highlighted on the map and the direction queue in the status bar](../images/shots/map-walk.png){ .shot }
*A walk in progress. The path is highlighted, and the status bar shows the queue.*

<video controls preload="none" poster="../media/walk.png" width="100%">
  <source src="../media/walk.mp4" type="video/mp4">
</video>

*Double-clicking a room: the walk on the map, step by step.*

## Starting a walk

* **Double-click** a room, outside edit mode. This is on by default. **Speedwalk when double-click on room** (Map Preferences › Speedwalking) turns it off, and then a double-click only selects.
* Right-click a room › **Speedwalk to room**.
* Double-click a room in the **Nearby** list, or press **Walk** in a room search result.
* Double-click a favourite, or right-click it › **Walk To Room**.
* From a script: [[#WALK]] `room [zone]`, or [[#RUN]] for a MUD with a run command. A room may be its key, its vnum, its short name, its name, or a location such as `:Party`.

**Highlight path** in the room menu highlights the path without walking it. [[#PATHHIGH]] does it from a script.

A walk you start from the map that is longer than a limit asks first, if **Warn about long speedwalks** is on. The limit is **A long speedwalk has more than** steps. [[#WALK]] in a script never asks.

The path stays highlighted until you arrive, teleport or leave it, when **Highlight speedwalk path** is on. With **Update map on each step** off, the view does not scroll during a Safe or Slow walk. It jumps to your marker when the walk ends.

## Walk modes

The mode is chosen with the **Fast**, **Safe** and **Slow** buttons on the toolbar, **Actions › Speedwalk Mode**, or **Map Preferences › Speedwalking › Speedwalking Mode**. [[%walkmode]] reads and sets it from a script. Safe is the default.

| Mode | What happens |
|---|---|
| **Fast** | Every step is sent at once and the marker jumps to the destination. The MUD's output is ignored, so a locked door, a monster in the way or a lag spike leaves the map out of step. |
| **Safe** | Steps are sent in bursts. The next burst goes out once the MUD has confirmed the last room of the previous one, and the marker moves as each room is confirmed. A blocked step stops the walk. |
| **Slow** | One step at a time. The next step goes out only when the MUD has confirmed the room you reached. |

Fast mode is about more than walks. With it set, every move you type in Follow mode moves the marker along the map's link as the command is sent, and nothing is queued. Room output does not confirm, correct or relocate it. Map mode still follows the room output. This suits old maps that have no MUD room numbers.

Fast and Safe send their steps (in bursts, for Safe) through your normal command input, as one speedwalk string such as `.3en`, so your aliases and speedwalk settings apply.

### Safe bursts

A Safe walk sends **Maximum steps in Safe mode** steps, then waits for the MUD to confirm them. 0 sends every step at once. If the box is empty, the map's own setting (`MaxSteps` in the map's `.ini`) is used.

### What confirms a step

In Follow mode, a step of a Safe or Slow walk is confirmed by **Automatic step confirmation** (Map Preferences › Speedwalking):

* **Match Room Name** (the default): the room's name, and its number when **Use vNum to match rooms** is on.
* **Match first line of room Description**: the first line of the description, or the name when the room has none.
* **Disable automatic confirmation**: only [[#OK]] confirms a step, from your own trigger, or a Slow walk's timeout.

If the name does not match, the walker still takes the step as made, since it trusts the map.

### Prompts

Some MUDs run better when the next step goes out on the prompt. **Wait for prompt in SAFE speedwalking** sends the next burst when the prompt follows the last room. **Wait for prompt in SLOW speedwalking** does the same for each Slow step. If no prompt comes within the slow-walk timeout, the walk goes on. **Allow blank line to trigger speedwalking as prompt** counts a blank line as the prompt, for MUDs without one. These are on **Configuration › MUD Prompt**.

### Failures, pauses and the queue

* A failure message (see [Failed moves](following.md#failed-moves)) ends a Safe walk, and the map stops updating. It pauses a Slow walk.
* A paused Slow walk sends its step again when you press **resume** (▶) in the status bar, or run [[#STEP]]. A step that gets no answer within the timeout does the same: **Timeout value** is how long to wait, and **Timeout aborts walk** (both on Speedwalking, and in Preferences › Scripting › Slow walking) chooses between pausing, or confirming the step and going on.
* The status bar shows the walk: the target, the mode, the progress and the reason for a pause. The ✕ button clears the queue and stops the walk.
* [[#STOP]] stops a walk from a script, and ++esc++ ends a map walk. [[#PAUSE]] pauses a slow walk.
* A teleport ([[#TELEPORT]], **Set Current Position**) or clearing the queue stops a walk too.

## The MUD's run command

Some MUDs have their own speedwalk command that takes a whole path, such as Aardwolf's `run 3en`. [[#RUN]] uses it, so a long walk is one command instead of a line per step.

Set it in **Map Preferences › Speedwalking › Speedwalk run command**, in the last step of the configuration wizard (**MUD run command (optional)**), or in Preferences › Scripting › Speedwalk run command. For Aardwolf it is `run`.

* [[#RUN]] `temple` or `#RUN 2n3s6e` sends `run 3en` and the like. Runs of two or more directions go as one command. Doors, portals and other commands are sent between runs, as themselves.
* `%1` in the run command marks where the path goes. `#%1` sends `#3en`. Without it, the path follows a space.
* The mapper follows every step, as with [[#WALK]].
* With no run command, `#RUN` works like `#WALK`.
* [[#WALK]] and plain speedwalks such as `.2n3e` never use the run command.
* In Slow mode, `#RUN` walks as a Safe walk when a run command is set, since the MUD walks the whole run at once.

## Costs and Do Not Enter

The path finder looks for the cheapest path, not the shortest.

* Entering a room costs its **Cost** (Room Properties › Other). 0 counts as 1.
* A link's distance adds to its cost.
* **Do Not Enter** costs about two billion, so a path uses such a room only when nothing else works, or when it is the destination. Rooms with Do Not Enter show a red cross when **Draw X in Do Not Enter rooms** is on.
* Disabled rooms are never entered. One-way links go forward only. Stubs are never followed.
* Of equal-cost paths, the one with fewer steps wins, so a portal beats a walk of the same cost.
* A portal's cost is `max(1, cost)` plus the entry cost of where it leads. See [Portals](links-doors-portals.md#portals).

Give a room a high cost to steer paths round it (a dangerous area, a slow swamp), and Do Not Enter for one that must stay off the path.

## Mazes

In a maze, the exits cannot be trusted, so a walk through it cannot be either. Mark each room of the maze with **Maze** (Room Properties › Other, or the room menu's **Edit › Maze**).

![A walk stopped at a maze: the marker in the first room of the maze](../images/shots/map-maze.png){ .shot }
*The walk has stopped in the maze's first room. You find the way through by hand.*

* Paths avoid maze rooms when there is another way. If a maze is the only way, they go through it rather than through a Do Not Enter room.
* A walk whose path crosses a maze is cut short. By default, it goes into the maze's first room and **stops there**, before the first step out of a Maze room. azMUD says so (in the status bar for a walk started on the map, in the output for [[#WALK]] and [[#RUN]]), and raises `onWalkMaze` with the destination, in place of `onWalkEnd`.
* You find your way through. When you are in a room that is not a Maze room after being in one, the walk goes on to its destination from where you are, in the same mode, and raises `onWalkResume`.
* When the destination is itself inside the maze, the walk stops at the maze in the same way, and does not go on by itself.
* A new walk, [[#STOP]] or the status bar's ✕ button makes the mapper forget the waiting walk. [[#STEP]] goes on at once, from wherever the mapper has you.

Choose where the walk stops with **Walks stop at a maze** (Map Preferences › Speedwalking):

| Choice | The walk stops |
|---|---|
| **In its first room** | In the first room of the maze, before its first step out of a Maze room |
| **Before entering it** | In the room before the maze. Use it for a maze you enter by a one-way exit. |

This applies to the map's walks, [[#WALK]] and [[#RUN]]. Maps that mark mazes the older way, with an Other `maze` command that your own alias and triggers run, work as they did.

## Pause rooms

A room can make every walk that reaches it stop for a moment. Mark it with **Pause when speedwalking** (Room Properties › Other), or from a script with [[%roompause]]. Use it for a room where you want to check something, or to talk to a guard before you go on.

![A walk paused in a Pause room: the Resume button in the status bar](../images/shots/map-pause.png){ .shot }
*The walk is paused in a Pause room. Resume goes on.*

* A walk that reaches a Pause room, and does not end there, pauses in it. `onWalkPause` is raised with the room and the destination, [[%walkactive]] is 0, and the queue shows the walk as paused.
* **Resume** (▶) in the status bar, [[#STEP]], or `%walkactive(1)` go on to the destination, and raise `onWalkResume`.
* The destination itself never pauses.
* When a path crosses both a maze and a Pause room, the walk stops at whichever comes first.

## Walking from scripts

```
#WALK temple
#WALK 1234
#WALK :Party
#RUN temple
#SHOW %walk(temple)
```

[[%walk]] gives the speedwalk string for a path without walking it, for example `.3n2e(enter portal)w`. See [Scripting the mapper](scripting.md).
