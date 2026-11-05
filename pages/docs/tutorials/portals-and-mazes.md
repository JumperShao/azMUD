# Portals and mazes

The map's path finder can use shortcuts and knows places it should not trust. A **portal** is a command that takes you to a room from anywhere, such as `recall`. Some rooms forbid portals or recall, and some rooms are part of a maze whose exits change. In this tutorial you give the map a recall portal, mark a room where it does not work, then mark a maze and a pause room and watch a walk stop and go on.

**You will build:** a `recall` portal to the Town Square, a No Recall room, a maze, and a walk that stops twice and finishes.

## What you need

- azMUD open on a connected session with its map open. The steps use [Loopback Town](index.md#the-practice-world), where you start in the Town Square. Loopback Town does not know `recall`, so the tutorial asks the map for routes and never sends the command.
- The map in **Edit map** mode when you change it. Click the toolbar's **Edit map** button. If the mapper configuration wizard opens (once per session, the first time), click **Cancel**.
- [Speedwalking](speedwalking.md) first: this tutorial builds on `#WALK` and `%walk`.

## Steps

### A recall portal

1. Walk to the Docks so there is somewhere far from the square to go from. Type `.3es`.

2. Click the Town Square on the map to select it. Choose **Edit › Portals…** in the map's menu. At the bottom the dialog says it will add a portal to the Town Square.

3. In the box, type `recall` and click **Add Portal**. A row appears: the command, a **Cost**, a **Type**, **Enabled** and where it **Leads to**. The Type is Recall, because a portal called `recall` or `home` starts as one. A new portal's Cost starts at 1, the cheapest a portal can be. Click **OK**.

    ![The Portals dialog with a recall portal](../images/shots/tut-portals-dialog.png){ .shot }
    *Edit › Portals… with one row: the command recall, Cost 1, Type Recall, Enabled ticked, Leads to the Town Square.*

    The same thing from the command line is `#PORTAL recall 1001` (see [[#PORTAL]]): the portal's name is the exact command, and the number is its destination room. Use the dialog for the cost and the type.

4. Ask the map for the way to the Town Square without walking it. From the Docks, type:

    ```
    #SHOW %walk(1001)
    ```

    The answer is a speedwalk made of the portal command in parentheses, `.(recall)`: using the portal costs 1 (plus 1 for entering the Town Square), and walking back takes four steps. [[%walk]] returns the route the map would use. On a real MUD, give `recall` a high cost (30 to 50), because recall usually costs you something and the map should use it only for long trips.

### A room where recall does not work

5. Right-click the Docks on the map and choose **Edit › No Recall**. The same flag is on the **Other** page of **Edit › Room Properties…**, as the check box **No Recall**. A flag you tick is stored in the room's flags (`%roomflags`) as the word `NoRecall`.

    ![Room Properties, Other page](../images/shots/room-properties-other.png){ .shot }
    *Room Properties › Other: cost, Do Not Enter, No Portal, No Recall, Maze, Pause when speedwalking and Force entry.*

6. Ask again:

    ```
    #SHOW %walk(1001)
    ```

    The answer is now `.n(recall)`. From a No Recall room the path finder never uses a Recall portal, so it walks one step north to the Harbour Walk, where recall is allowed, and recalls from there: that costs 3, still less than the four steps of the walk. A path may walk to a room that allows a portal first, when that is the cheapest way. **No Portal** does the same for portal items such as `port <key>`. A portal's **Type** in the dialog decides which of the two flags applies to it.

7. Untick **No Recall** again, and ask once more: `.(recall)` is back.

8. Switch the portal off before you go on: choose **Edit › Portals…**, untick **Enabled** on the `recall` row, and click **OK**. Every walk the map makes, a double-click on a room included, uses an enabled portal when it is cheapest, and Loopback Town would answer `Huh?` to `recall`. (Tick **Enabled** again whenever you want the map to use it.)

### A maze

The exits of a maze room cannot be trusted: they change, or lead where they please. A walk through a maze would go wrong, so the map stops at its edge and lets you find your own way.

9. Right-click the Spice Market on the map and choose **Edit › Maze**, or select it and tick **Maze** on the Other page of **Edit › Room Properties…**.

10. Walk to the Town Square with the speedwalk `.n3w`: a typed speedwalk never looks at the map. Then ask the map to walk to the Docks:

    ```
    #WALK 1007
    ```

    The walk starts, goes east to Market Street and into the Spice Market, and stops there. A line in the output says the walk stops at a maze, and that it goes on to the Docks once you are out.

    ![A walk stopped at a maze](../images/shots/map-maze.png){ .shot }
    *A walk stopped at a maze: the route highlighted as far as the maze room, the rest dimmed.*

11. Find your own way out. In Loopback Town, type `e`. You are in the Harbour Walk, outside the maze, and the walk goes on by itself: one step south, to the Docks.

    By default a walk goes into the maze's first room and stops before the first step out of a maze room. If you would rather stop before entering it, choose **Options › Map Preferences…**, the Speedwalking page, and **Walks stop at a maze: Before entering it**. A walk whose destination is inside the maze stops at the maze and does not go on by itself.

12. Untick **Maze** on the Spice Market, and walk home with `#WALK 1001`. With the maze flag gone, and the portal off, it is a plain walk.

### A pause room

Sometimes you want a walk to pause, for example before a dangerous door.

13. Select Market Street, open **Edit › Room Properties…**, and tick **Pause when speedwalking** on the Other page.

14. Type `#WALK 1007`. The walk pauses in Market Street. A line in the output says so, and the map's direction queue shows the walk paused, with a **Resume** button (▶).

    ![A walk paused in a Pause room](../images/shots/map-pause.png){ .shot }
    *A walk paused in Market Street: the queue shows the pause and the Resume button.*

15. Type [[#STEP]], or click **Resume**. The walk goes on and ends at the Docks.

### Clean up

Untick **Pause when speedwalking** on Market Street, and walk home with `#WALK 1001`.

## Check it works

- With the portal and no flags, `#SHOW %walk(1001)` from the Docks shows `.(recall)`.
- With **No Recall** on the Docks it shows `.n(recall)`.
- With the Spice Market marked as a maze (and the portal off), `#WALK 1007` stops there, and typing `e` lets it finish.
- With Market Street paused, `#WALK 1007` stops there until `#STEP` or Resume.

If a flag has no effect, check that **Edit map** was on when you ticked it, and that the room is the one the path passes through.

## What you end with

```
#PORTAL recall 1001
#SHOW %walk(1001)
#WALK 1007
#STEP
```

and the flags set in the map itself: No Recall, Maze, and Pause when speedwalking.

## What next

- [Room types from GMCP](room-types-from-gmcp.md): another way rooms differ.
- [[#WALK]] raises the events `onWalkMaze`, `onWalkPause` and `onWalkResume`, which your own scripts can answer.
- The [mapper](../mapper/index.md) section describes portals, zones and walking in full.
