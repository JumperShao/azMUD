# Speedwalking

Speedwalking sends a whole route as one command. azMUD gives you three ways: type the route yourself (`.3n2e`), record a route once and name it, and let the map find the route to any room it knows. In this tutorial you do all three.

**You will build:** a typed speedwalk, a recorded path called `docks` that you can walk forwards and backwards, and a walk to a room chosen on the map.

## What you need

- azMUD open on a connected session, with the map docked beside the output. The steps use [Loopback Town](index.md#the-practice-world), which has both. Start in the Town Square.
- The [alias tutorial](your-first-alias.md) is a good warm-up.

## Steps

### Type a speedwalk

1. Click the command line and type:

    ```
    .2n
    ```

    The dot at the start says "this is a speedwalk". `2n` means two steps north, and azMUD sends `n` twice. You end in the Temple of the Dawn.

2. Come back with `.2s`. A speedwalk can mix directions and counts: `.3e` is three steps east, and `.3en` would continue north. The letters are your MUD's directions as azMUD knows them (`n`, `s`, `e`, `w`, `u` and `d`, and `h`, `j`, `k` and `l` for the diagonals).

3. Put an ordinary command in the middle by putting it in parentheses. Type:

    ```
    .3e(look)s
    ```

    azMUD walks east three times, sends `look`, and walks south: you end at the Docks, having looked at the Harbour Walk on the way. Type `.n3w` to go back to the Town Square.

### Record a path

4. Start recording. Type [[#MARK]], or choose **Actions › Record Path**. azMUD now writes down every direction you send.

5. Walk the route yourself, one command at a time: `e`, `e`, `e`, `s`. You are at the Docks.

6. Look at what was recorded. Type [[#PATH]] with nothing after it. The answer reads `Current path: .3es`. Counts are added up for you.

7. Save it under a name:

    ```
    #PATH docks
    ```

    (If you chose Actions › Record Path in step 4, choose it again here: azMUD asks for the name.) The path is now a setting called `docks`.

    ![Recording a path](../images/shots/tut-speedwalk-record.png){ .shot }
    *The status line reading Recording path: .3es while the player stands at the Docks, with the Record Path item of the Actions menu in view.*

8. Walk it backwards to go home. Type `..docks`: two dots mean "this path, reversed". You are in the Town Square.

9. Walk it forwards. Type `.docks`: one dot and the name. You are at the Docks again.

10. See the path in the editor: **View › Paths**, then `docks`. The editor shows the speedwalk `3es`, direction buttons to add steps, and **Reverse**, **Expand** and **Collapse**. Try **Reverse**: `3es` becomes `n3w`. Click **Revert** to throw the change away, or **Save changes** to keep it.

### Walk to a room on the map

The map knows every route between the rooms it has, and finds the shortest one.

11. Go back to the Town Square (`.n3w` from the Docks). In the map, double-click the Temple of the Dawn. A line lights up along the route, the direction queue (**Dir:**) at the bottom of the map shows the steps being sent, and your marker walks to the temple.

    <video class="shot" src="../media/walk.mp4" controls muted loop playsinline></video>

12. Do the same from the command line. Type [[#WALK]] with a room number:

    ```
    #WALK 1007
    ```

    The route to the Docks lights up on the map and you walk it. A room can be named by its number (its key on the map, or the MUD's room number, as here), by its short name or by its name.

13. Ask the map for a route without walking it. Type:

    ```
    #SHOW %walk(1003)
    ```

    The answer is the speedwalk the map would use, from where you stand to the temple. [[%walk]] is how you build the map into your own aliases: `#ALIAS temple {#WALK 1003}` is a one-line version.

### The three walk modes

Choose **Options › Map Preferences…**, then the Speedwalking page, or use the **Fast**, **Safe** and **Slow** buttons on the map's toolbar.

| Mode | What it does |
|---|---|
| Fast | Sends every step at once and moves your marker to the end. Quickest, but the map cannot tell when something goes wrong. |
| Safe | Sends the steps in bursts and waits for the MUD to confirm each burst. The default. |
| Slow | Sends one step, waits for the room to be confirmed, then the next. A failed step pauses the walk. |

![A walk in progress](../images/shots/map-walk.png){ .shot }
*A walk in progress: the route highlighted on the map and the direction queue below it.*

## Check it works

- `.2n` and `.2s` take you to the temple and back.
- `#PATH` shows `Current path: .3es` after you have walked it, and `.docks` repeats it.
- `..docks` takes you home from the Docks.
- Double-clicking a room on the map walks there, and `#WALK 1007` does the same.

If a walk stops halfway, the usual cause is a locked door or a room where the MUD does not agree with the map. A failed step ends a Safe walk and pauses a Slow one, and the ✕ button in the map's direction queue clears the queue and stops the walk. Speedwalks with `.` never use the map: they send exactly what you typed.

## The finished commands

```
.2n
.3e(look)s
#MARK
#PATH docks
.docks
..docks
#WALK 1007
```

## What next

- [Mapping a new area](mapping-a-new-area.md): make a map of your own.
- [Portals and mazes](portals-and-mazes.md): teach the path finder about recall, and watch a walk stop at a maze.
- [[#RUN]] sends a walk as your MUD's own run command, and [[#BACKUP]] walks back along the path you just recorded. The [mapper](../mapper/index.md) section describes walking in full.
