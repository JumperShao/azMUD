# Your first alias

An alias is a short word that stands for one or more commands. You type the word, azMUD sends the commands. In this tutorial you make three aliases, one of them with a parameter, then open them in the package editor and change one.

**You will build:** `tt` (walk to the temple), `back` (walk home), and `greet <name>` (say hello to someone).

## What you need

- azMUD open on a connected session. The steps use [Loopback Town](index.md#the-practice-world), but any MUD works: only the room names differ.
- About ten minutes.

## Steps

1. Click the command line at the bottom of the session window.

2. Type this and press Enter:

    ```
    #ALIAS tt {n;n}
    ```

    [[#ALIAS]] defines an alias. `tt` is its name, the braces hold what it does, and `;` separates commands. Nothing is sent to the MUD yet: azMUD has only stored the alias.

3. Type `tt` and press Enter. azMUD sends `n` twice, you walk north along the North Road and into the Temple of the Dawn, and the map marker follows you.

    ![The temple after typing tt](../images/shots/tut-first-alias-temple.png){ .shot }
    *The output after `tt`: the Temple of the Dawn, and the map showing you there.*

4. Make the way back. Type:

    ```
    #ALIAS back {s;s}
    ```

    Type `back` and you are in the Town Square again.

5. Make an alias that takes a parameter. Type:

    ```
    #ALIAS greet {say Hello, %1;wave %1}
    ```

    Everything you type after the alias name is split into words, and `%1` is the first word. Type `greet Mira`. azMUD sends `say Hello, Mira` and `wave Mira`. Loopback Town does not know either command, so it answers `Huh?` twice; a real MUD would show the greeting. `%2` is the second word, and `%-1` is everything you typed after the name.

6. List your aliases. Type [[#ALIAS]] with nothing after it. azMUD prints every alias with its commands, `tt`, `back` and `greet` among them.

## Change an alias in the editor

Typing `#ALIAS` is the quickest way to make an alias, and the package editor is the best place to look after them.

1. Choose **View › Aliases**. The package editor opens and lists only your aliases.

2. Click `tt`. The Name box says `tt` and the **Script Text** tab below holds `n;n`.

    ![The alias in the package editor](../images/shots/tut-first-alias-editor.png){ .shot }
    *View › Aliases with `tt` selected: the name, and the script `n;n` in the Script Text tab.*

3. Click at the end of the script text, press Enter to start a new line, and type `look`. Each line is one more command, the same as writing `;` between them.

4. Click **Save changes** in the editor's toolbar. Until you do, the editor shows a **● Modified** mark next to the alias and nothing has changed in the session.

5. Go back to the session window and type `tt`. This time you also get the room description at the end of the walk.

### A third way: Make Alias

Type some commands on the command line but do not press Enter, for example `e;e;e`. Then choose **Actions › Make Alias…**. The editor opens on a new alias whose script is what you typed. Type a name such as `harbour` in the Name box and click **Save changes**. Typing `harbour` now walks you east three times, to the Harbour Walk. Type `w;w;w` to come back to the Town Square.

## Check it works

- `tt` walks you to the Temple of the Dawn and `back` returns you to the Town Square.
- `greet Mira` sends two commands with `Mira` in them, and Loopback Town answers `Huh?` to each.
- **View › Aliases** lists `tt`, `back`, `greet` and, if you made it, `harbour`.

If an alias does nothing, check its name: an alias runs when its name is the first word of what you type, so `tt` works and `t t` does not. `#ALIAS tt` with nothing else shows what `tt` holds.

## The finished aliases

```
#ALIAS tt {n;n}
#ALIAS back {s;s}
#ALIAS greet {say Hello, %1;wave %1}
```

and `tt` after the edit:

```
n;n
look
```

## What next

- [Your first trigger](your-first-trigger.md): make azMUD react to what the MUD sends.
- [A button bar](buttons.md): put your aliases on buttons you can click.
- [Speedwalking](speedwalking.md): `.3n2e` and recorded paths, an alias for a whole route.
- Scripting: [aliases in depth](../scripting/index.md), and the [command reference](../reference/index.md).
