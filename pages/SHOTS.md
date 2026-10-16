# Screenshots and recordings

Every image under `pages/docs/images/shots/` and every video under `pages/docs/media/` is rendered by the
`DocShots` tests (`tests/AMud.App.Tests/DocShots/`) from the real windows, headless, against the built-in loopback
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
