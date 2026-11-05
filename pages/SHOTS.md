# Screenshots and recordings

Every image under `pages/docs/images/shots/` and every video under `pages/docs/media/` is rendered by the
`DocShots` tests (`tests/AzMud.App.Tests/DocShots/`) from the real windows, headless, against the built-in loopback
MUD and a demo map (no real MUD's data). Regenerate them all with `pages/tools/shots.sh` (see pages/README.md).

Reference them from a page as

```markdown
![The main window](../images/shots/main-window.png){ .shot }
<video class="shot" src="../media/walk.mp4" poster="../media/walk.png" controls muted loop playsinline></video>
```

(paths relative to the page; the `shot` class adds the frame).

## Screenshots

| File | What it shows |
|---|---|
| `main-window.png` | The main window: a session connected, coloured output, the command line, the map docked on the right |
| `main-window-light.png` | The same in the light theme |
| `sessions.png` | Open Session: the session list with a session selected |
| `session-settings.png` | A session's connection settings (host, port, character, auto-login) |
| `command-line.png` | The command line with a multi-command entry and the history |
| `find.png` | Find in the scrollback |
| `scrollback-split.png` | Scrolled back while output arrives: the live pane below |
| `package-editor.png` | The package editor: the tree of classes and settings, a trigger selected |
| `editor-alias.png` | An alias in the package editor |
| `editor-trigger.png` | A trigger: pattern, script, options |
| `editor-trigger-tester.png` | The trigger's Test tab matching sample lines |
| `editor-variable.png` | A variable (a string list) |
| `editor-event.png` | An event (onRoomEnter) with its parameters |
| `editor-button.png` | A button and the button bar |
| `editor-macro.png` | A macro (key binding) |
| `editor-path.png` | A path (speedwalk) |
| `preferences.png` | Preferences: a page with the search box |
| `preferences-scripting.png` | Preferences › Scripting, special characters |
| `button-bar.png` | Buttons on the session's button bar |
| `status-gauges.png` | A status bar and gauges driven by #STATUS / #GAUGE |
| `named-windows.png` | Named windows (#WIN) capturing chat, docked beside the output |
| `script-prompt.png` | A #PROMPT dialog |
| `debugger.png` | The script debugger with a trace |
| `help.png` | The built-in help window |
| `map.png` | The map: room types coloured, the current room, exits, up/down markers |
| `map-edit.png` | The map in Edit map mode: the Draw toolbar, a room selected |
| `map-walk.png` | A walk in progress: the path highlighted, the direction queue |
| `map-maze.png` | A walk stopped at a maze |
| `map-pause.png` | A walk paused in a Pause room, the Resume button |
| `room-properties.png` | Room Properties (description page) |
| `room-properties-other.png` | Room Properties › Other: cost, Do Not Enter, No Portal, No Recall, Maze, Pause, Force Entry |
| `room-types.png` | Edit › Room Types |
| `link-kinds.png` | Edit › Link Kinds |
| `portals.png` | Edit › Portals |
| `map-preferences.png` | Map Preferences › Speedwalking (walk mode, run command, maze stop) |
| `mapper-wizard.png` | The mapper configuration wizard, marking the room name |
| `claude.png` | The Claude assistant pane with a proposed trigger |
| `import.png` | Importing a cMUD session |

## Recordings

| File | What it shows |
|---|---|
| `walk.mp4` (+ `walk.png` poster) | Double-clicking a room: the walk on the map, step by step |
| `trigger.mp4` | A trigger firing on MUD output and highlighting it |
| `alias.mp4` | Typing an alias and the commands it sends |


## Tutorial screenshots

Taken in Loopback Town (the default `--loopback` world, `LoopbackMud.DefaultWorld`), which the tutorials follow.

| File | What it shows |
|---|---|
| `tut-first-alias-temple.png` | Main window just after typing `tt`: the Temple of the Dawn's room text in the output, the map marker in the Temple, the command line empty |
| `tut-first-alias-editor.png` | Package editor on Aliases: alias `tt` selected, Script Text `n;n`, aliases `back` and `greet` in the list |
| `tut-first-trigger-red.png` | Output after `#SHOW {Gandalf tells you, 'Have you seen my hat?'}` with a colour trigger: the line bold red |
| `tut-first-trigger-editor.png` | Package editor on the trigger `^(%w) tells you, '(*)'`: Pattern, Script Text `#COLOR bold,red;reply Thanks, %1`, the options |
| `tut-first-trigger-tester.png` | The same trigger's Test Pattern tab: `Mira tells you, 'Hello'` matched, `%1: Mira`, `%2: Hello` |
| `tut-chat-window-docked.png` | Main window with a Chat window docked below the output, holding a tell and a gossip line |
| `tut-buttons-bar.png` | The button bar: Look, N, S, E, W and an Auto-heal toggle that is on ("Auto-heal: on") |
| `tut-buttons-editor.png` | Package editor on the `autoheal` toggle button: Toggle, captions for off and on, variable `autoheal`, both scripts |
| `tut-status-gauges.png` | The status strip: full HP and Mana gauges (plain captions) and "Moves: 120" |
| `tut-status-low.png` | The same after `#SHOWPROMPT {<18hp 40m 90mv>}`: HP nearly empty, Mana 40/80, "Moves: 90" |
| `tut-auto-heal-trigger.png` | Package editor on the trigger `^<(%d)hp (%d)m (%d)mv>`: the script over several lines, Trigger on prompt on, Trigger on newline off |
| `tut-auto-heal-output.png` | Output after `#SHOWPROMPT {<35hp 80m 120mv>}`: the low prompt, the `Huh?` that answers the (unechoed) `quaff red`, the normal prompt |
| `tut-speedwalk-record.png` | The Docks room in the output, the status bar "Recording path: .3es", the Actions menu open on Record Path |
| `tut-map-first-room.png` | The map after Tools › Map › New Map…, Map mode, Edit map on, the Draw toolbar, one room (Town Square) with the marker |
| `tut-map-edit-fix.png` | Edit map on, the Temple of the Dawn selected, its room menu open |
| `tut-wizard-text.png` | The mapper configuration wizard, step 1 (Room text): Room data from Text, move `north`, the North Road text captured |
| `tut-wizard-mark.png` | Step 2 (Mark the room): North Road's lines marked as name, description, exits and prompt |
| `tut-room-types-dialog.png` | Edit › Room Types… with `city` selected (Room color `#5B8DB8`) |
| `tut-room-types-map.png` | The map after walking with the terrain trigger: visited rooms in the city colour |
| `tut-portals-dialog.png` | Edit › Portals… with one row: `recall`, Cost 1, Type Recall, Enabled, to Town Square |
| `tut-packages-class.png` | Package editor: a Healing class with three variables and one trigger |
| `tut-packages-export.png` | The Healing class selected, the Packages ▾ menu open (Load Package…, New Package…, Library, Unload, Export…) |
| `tut-packages-loaded.png` | A second session's package editor: Package: healing in the drop-down, the shared-package banner, the class expanded and its trigger selected |
| `tut-lua-trigger.png` | Package editor on a Lua trigger `^<(%d)hp (%d)m (%d)mv>`: Language Lua, the Lua script, Trigger on prompt |
| `tut-claude-proposal.png` | The Claude pane after asking for a Tells window: the explanation and a proposal card (New trigger, script, class, Add to package / Discard) |
| `tut-claude-draft.png` | The package editor after Add to package: the new trigger selected and marked Modified, the Claude pane beside it |
