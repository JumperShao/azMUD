# AMud.App — desktop UI

Avalonia 12 / .NET 10 front-end for aMUD. MVVM with CommunityToolkit.Mvvm, compiled bindings everywhere
(`AvaloniaUseCompiledBindingsByDefault`), code-behind limited to view glue (key routing, focus, clipboard).

```
dotnet run --project src/AMud.App              # shows the sessions list on startup
dotnet run --project src/AMud.App -- --demo    # connects straight to the built-in fake MUD
dotnet run --project src/AMud.App -- --connect "Profile name"
dotnet run --project src/AMud.App -- --loopback   # real client session + mapper against an in-process GMCP test MUD
AMUD_SCREENSHOT_DIR=/tmp/shots dotnet run --project src/AMud.App -- --demo   # renders each screen to PNG and exits
dotnet test tests/AMud.App.Tests                  # headless (Avalonia.Headless.XUnit, xunit v3)
```

The app references AMud.Core, AMud.Client, AMud.Import, AMud.Mapper, AMud.Mapper.UI, AMud.ZScript and AMud.Lua. Every
client session gets both script engines (see *Scripting* below).

## Layout

| Folder | Contents |
| --- | --- |
| `Session/` | `IMudSession` (UI-facing session adapter), `ISessionFactory`, `ClientMudSession` + `ClientSessionFactory` (real AMud.Client sessions), `AvaloniaScriptDispatcher` (UI thread = script thread), `LoopbackMud` (in-process scripted GMCP MUD + matching map, for `--loopback`, tests and the tour), `DemoSession` (fake MUD) + `DemoAnsi` |
| `Scripting/` | `SessionScripting` (a session's zScript + Lua engines, per-profile folders), `ZScriptBridge` (Lua's `IZScriptBridge` over `ZScriptEngine`) |
| `Mapping/` | `SessionMapper`: one session ↔ its map (open/create/save, GMCP/MXP room data, movement, mapper events, walking) |
| `Output/` | `OutputBuffer` — ring-buffer scrollback addressed by absolute line index, plus the prompt/partial line |
| `Input/` | `KeyNames` (Avalonia key → zMUD notation), `IKeyMacroHandler` + `ProfileKeyMacroHandler` (macro Send/Append/Daisy chain), `CommandHistory`, `WordCompletionIndex`, `ICommandLineController` / `ICommandLineEditor` / `ICommandLineText` |
| `Controls/` | `MudTextView` (virtualized output renderer), `MudOutputView` (scroll bar, split-screen scrollback, "more below" indicator, NAWS size), `CommandTextBox`, `ScriptEditor` (AvaloniaEdit wrapper), `KeyCaptureBox` (the map control is `AMud.Mapper.UI.MapView`) |
| `ViewModels/` | `MainWindowViewModel`, `CommandInputViewModel`, `SessionsViewModel`/`ProfileItemViewModel`, `SettingsEditorViewModel` + `SettingNodes.cs` (one node VM per `SettingKind`), `MapperViewModel` (wraps Mapper.UI's `MapViewModel`), `RoomPropertiesViewModel`, `PreferencesViewModel`, `ButtonBarItemViewModel` (+ `ButtonMenuItemViewModel`), `SessionUi` (the `IClientUi`), `NamedWindowViewModel`, `StatusStripViewModel` (+ `GaugeViewModel`, `StatusItemViewModel`) |
| `Views/` | Windows (`MainWindow`, `SessionsWindow`, `SettingsEditorWindow`, `MapperWindow`, `RoomPropertiesWindow`, `PreferencesWindow`), `MapPanel` (mapper toolbar + map + status; docked and detached), `MainMenu` (NativeMenu builder), `WindowService` (implements `IWindowService` and `IScriptDialogService`), `ScriptDialogs` (the #PROMPT/#PICK/#YESNO windows), converters, `DevScreenshotTour` |
| `Services/` | `IProfileStore` + `NativeProfileStore` (AMud.Import native JSON), `ProfileLibrary` (the single in-memory set of profiles), `AppPreferences` + `JsonPreferencesStore`, `IWindowService`, `IScriptDialogService`, `IImportService` + `CmudImportService`, `AppPaths`/`PlatformInfo`, `SampleProfiles` |
| `Styles/` | `Theme.axaml` — **every** colour/brush, per theme variant (Light/Dark); `Controls.axaml` — control styles referencing those resources |
| `Assets/Highlighting/` | `ZScript.xshd`, `Lua.xshd` for the script editor |

`App.axaml.cs` is the composition root.

## The session adapter: `IMudSession`

```csharp
public interface IMudSession : IDisposable
{
    Profile Profile { get; }
    bool IsConnected { get; }

    event EventHandler<StyledLine>? LineAdded;       // completed line, after triggers (gagged lines: not raised)
    event EventHandler<StyledLine?>? PromptUpdated;  // current partial/prompt line; null clears it
    event EventHandler? OutputCleared;               // #CLR
    event EventHandler? Connected;
    event EventHandler<string?>? Disconnected;       // optional reason
    event EventHandler<bool>? EchoModeChanged;       // true = server echo on (password): mask input, skip history
    event EventHandler<string>? StatusChanged;       // status bar text

    void Connect(string host, int port);
    void Disconnect();
    void SubmitInput(string text);                   // command line text (may contain '\n' from Shift+Enter)
    void RunScript(string code, ScriptLanguage language);   // macros, buttons
    void SetWindowSize(int columns, int rows);       // NAWS, debounced by the UI
    void NotifySettingsChanged(SettingItem? item = null);   // from the settings editor
    void AbortScripts() { }                          // ESC
}

public interface ISessionFactory { IMudSession Create(Profile profile); }
```

Contract details:

* **Threading** — events may be raised on any thread (real sessions raise them on the UI thread, see below).
  `MainWindowViewModel` queues them and applies them on the UI thread in order, batching consecutive `LineAdded` into
  one buffer append (so floods are cheap). Methods are called on the UI thread and must not block.
* **Prompt model** — `PromptUpdated` sets the line shown after the last completed line (replaced in place on each
  update). `LineAdded` implicitly clears it; if the prompt should stay in the scrollback (typical MUD behaviour),
  the session raises `LineAdded` with it before the next output. Don't mutate a `StyledLine` after raising it —
  the UI caches a layout per line instance (clone instead).
* **Local echo** of typed commands is the session's job (it knows aliases/#commands/password mode).
* **Links** — runs whose `TextStyle.Link` is set are underlined and clickable. `http(s)`/`mailto` links open in
  the browser; anything else is sent through `SubmitInput` (MXP `<send>` semantics).

### Real sessions and threading

`App.SessionFactory` is a `ClientSessionFactory`: every non-demo profile gets an AMud.Client `ClientSession` wrapped in
`ClientMudSession`, plus a `SessionMapper`. `Configure` hooks run for each new `ClientSession`; the factory's own hook
attaches the script engines (`new ClientSessionFactory(scripting: false)` leaves them out). Profiles whose host is `loopback.amud.invalid` connect to the in-process `LoopbackMud`.

**The UI thread is the script thread** (cMUD's model): sessions are created with `AvaloniaScriptDispatcher`, so the
telnet/ANSI/MXP pipeline, triggers, scripts, the mapper and the UI share one thread and the single-threaded map model
is rendered without locking. Network I/O stays on background tasks, and `ClientSession` posts each network event to the
dispatcher in order. The dispatcher posts at `DispatcherPriority.Background` (below input and rendering), and
`MainWindowViewModel.Flush` works in 8 ms slices and re-posts itself, so a flood cannot starve the UI. Measured with
`tests/AMud.App.Tests` (`Flood_ThroughClientSession_…`: 40 000 lines through `ReceiveData`) and the screenshot tour
(50 000 lines through the loopback transport): about 55–70 k lines/s, lines complete and in order, appended in batches
of about 2 000, and input-priority work waits ~2 ms on average. The longest stalls (up to ~120 ms) are GC pauses:
our own jobs stay at about 10–25 ms.

## Scripting

`ClientSessionFactory` attaches a `SessionScripting` to every client session (a `Configure` hook):

* A `ZScriptEngine` is registered first, so it becomes the session's `ICommandProcessor` (typed input: aliases,
  `#commands`, speedwalks) and `IPatternCompiler` (zMUD trigger patterns). A `LuaScriptEngine` is registered next.
  `#LUA`, Lua-language settings (triggers, aliases, events, macros, buttons) and Lua `#FUNCTION` bodies called from
  zScript (`@f()`) reach the Lua engine through `IClientHost.RunScript`/`GetEngine(Lua).Run`; zScript functions called
  from Lua (`zs.execfunc`) go back through the bridge.
* `ZScriptBridge` implements Lua's `IZScriptBridge` over zScript's public API: `zs.cmd.*` (`ExecuteCommandAsync`;
  names and abbreviations resolved through `Parse`; setting commands return the created/changed setting),
  `zs.func.*` (`CallFunction`), `zs.sys.*` (`GetPredefined`), `zs.execfunc` (`CallUserFunction`) and
  `zs.eval`/`amud.eval` (`EvaluateExpression`). Lists and records cross as .NET lists and dictionaries.
* Per-profile folders: `<ApplicationData>/aMUD/sessions/<profile>/` is zScript's `DataDirectory` (`#FILE`, `#READ`),
  `scripts/` in it is Lua's `ScriptsDirectory` (`require`, `dofile`), and `logs/` holds logs (`ClientSessionFactory.DataDirectory`
  changes the root; the tests use a temp folder).
* Events: `onLoad` is raised once before the first connect, `onConnect`/`onDisconnect` by the client session and
  `onExit` when the session closes; handlers in either language run. Settings-editor edits call
  `NotifySettingsChanged`, which drops the engines' caches (`IScriptEngine.SettingsChanged`).
* Disposal: `ClientMudSession.Dispose` aborts running scripts, disposes the Lua engine (removing its callback
  settings), saves the map and clears `ClientSession.Ui`.
* Movement: zScript reports every sent command to `IMapService.NotifyMove`, so `SessionMapper`'s typed-line fallback
  switches itself off (no double moves; see *Mapper*).

### The UI for scripts (`SessionUi : IClientUi`)

`MainWindowViewModel.ConnectTo` sets `ClientSession.Ui` to a `SessionUi` for the session. It covers every `IClientUi`
member:

| Member | What the app does |
|---|---|
| `WindowText` (#WIN/#WINDOW, #CAPTURE, MXP `<DEST>`) | `NamedWindows`: created on first text, shown as tabs (a `MudOutputView` each) in a resizable pane below the output; the tab's × closes it. `OpenWindow`/`CloseWindow`/`ClearWindow`/`WindowNames` too. |
| `ShowMessage` (#MESSAGE) | a popup over the output, hidden after the duration or on ×. |
| `SetCommandLine` (#INPUT) | `CommandInputViewModel.SetText` (the command line follows through `ICommandLineEditor`). |
| `OpenUrl` (#URL) | the browser (`http://` is added when there is no scheme). |
| `ExecuteCommand` (#CMD) | cMUD internal command names (Reconnect, Disconnect, Log, NewLog, CloseLog, Clear, Aliases/Triggers/… → settings editor, Pref… → preferences, AutoMapper, SaveSession, About, Help, Exit…); unknown names return false. |
| `PromptAsync`, `PickAsync`, `YesNoAsync` | real modal dialogs (`ScriptDialogs`, shown by `WindowService` as `IScriptDialogService`); the zScript interpreter awaits them without blocking the UI thread. |
| `SetStatusItem`, `UpdateGauge` (#STATUS, #STWIN, #GAUGE, MXP gauges) | the status strip above the command line: a bar per `Gauge` (value/max evaluated with zScript, low colour at or below the low value) and a text per `StatusBarItem` (expanded like #STATUS). It refreshes when the session reports a settings change (variables included; coalesced to one refresh per UI cycle) and every second. A failing expression is reported once and skipped until it changes. |
| `IsLogging`, `StartLog`, `StopLog`, `WriteLog` (#LOG, #WRITELOG) | `ClientSession.StartLog`/`Log`; relative names go to the profile's `logs/`; `.html` → HTML, `.ans` → ANSI, else text. File › Log… (⇧⌘L) asks for a file, or stops the log. |
| `SaveSettings` (#SAVE) | saves the profile through the `ProfileLibrary`. |

## Mapper

`SessionMapper` (`Mapping/`) connects a session to its map:

* **Opening.** When a session starts and `Profile.MapFile` exists, the map is loaded on a worker thread
  (`MapService.Open`, which also reads the map's `.ini`) and attached on the UI thread: `ClientSession.Map` is set and
  `MapService.ApplyProfile(Profile)` merges the profile's enabled direction settings (`Profile.Active<DirectionSetting>()`)
  over the map's DirTbl and loads the enabled location markers (`LocationSetting`s); the speedwalk character comes from
  `Profile.Syntax`. The position is restored from the last known room (`amud.mapper.room`), or from the room of the
  first location marker (cMUD keeps the character's marker on the current room), or from the session's cached GMCP
  `Room.Info` when the map finishes loading after the MUD has already sent it. A missing file is reported, and the panel offers Open Map… / New Map….
* **Room data.** GMCP `Room.Info` → `MapService.OnGmcp` path (tracker). MXP room tags (`<RName>`/`<RDesc>`/`<RExits>`/
  `<RNum>`, and elements with `FLAG="RoomName"`…) are accumulated with `RoomTagAccumulator` and completed on the prompt
  (or when the next room name starts). Once a connection has sent GMCP room data, MXP tags are ignored.
* **Movement.** zScript (the command processor of every client session) reports each command it sends with
  `NotifyMove`. Only without one (`ClientSessionFactory(scripting: false)`), every typed line is reported with `NotifyMove`
  (`ClientMudSession.SubmitInput` → `SessionMapper.OnInputSubmitted`), which returns true when the line was a movement. When the engine registers as command
  processor, this stops automatically, because the engine reports moves itself. `AutoNotifyMoves = false` switches it
  off entirely.
* **Events.** `onRoomEnter` (after the legacy room entry script, when a zScript engine is registered), `onRoomCreate`,
  `onRoomWalk` (walking through a room on the path) and `onWalkEnd`. `%1` is the room (key or vnum per room mode).
  cMUD passes no arguments, so this is an addition.
* **Map mode** creates rooms through the tracker. In an empty map, the first observed room is created at 0,0.
* **Saving.** The map is saved on disconnect, when the session closes, and every minute when it has changes
  (`AutoSaveInterval`). File › Save Map saves it on demand.
* **Walking** (double-click, or "Walk Here"): computes the path (door commands included per AutoDoor). With a command
  processor, the speedwalk string (`.3en`) goes through the session input, so aliases and speedwalk processing apply.
  Without one, each command is reported to the tracker and sent in turn. The path is highlighted until you arrive,
  teleport or leave the path.

`MapperViewModel` wraps Mapper.UI's `MapViewModel`. `MapPanel` hosts the Mapper.UI `MapView` with:

* a toolbar: zone picker, level ▲/▼, zoom −/+/Fit, centre on me, Follow toggle, mapper mode (Follow / Map / Off);
* a status line: room name · vnum · zone · queued moves;
* a right-click menu: Walk Here, Set as Current Room (teleport), Room Properties…, Delete Room, Undo/Redo (MapEditor),
  Centre, Zoom to Fit.

`RoomPropertiesWindow` edits the name, short name, vnum, colour, cost, notes and Do Not Enter as one undo step.
Colours come from the map's `.ini` (`MapRenderSettings.FromPreferences`). The view state (zone, level, zoom, scroll,
follow) is stored per profile in `Profile.Options["amud.mapper.view"]`, and the mapper mode in `amud.mapper.mode`.

The panel is docked at the right of the output (View › Mapper Panel, ⇧⌘M, the Map toggle in the title bar; resizable
with a GridSplitter, width and visibility kept in the preferences) and/or shown in the detached `MapperWindow`
(View › Mapper Window). Both show the same view model. File menu: Open Map…, New Map…, Save Map, and Import Map…, which
attaches the map to the profile and opens it right away for the running session. With no session, a map opens
standalone (viewing and editing only).

## Features

**Output (`MudTextView`)** — renders `StyledLine` runs with fg/bg, bold, italic, underline, strikethrough, reverse,
faint (blink is static); default fg/bg come from the theme. Only visible lines are laid out (bottom-up from an
anchor line); one `TextLayout` is cached per line for the current wrap width and pruned when stale. Word wrap at
the control width or a fixed column. Scrollback capacity is configurable (default 20 000 lines). Auto-scroll at
the bottom; scrolling up locks the view (row-accurate), shows a "▼ N new lines below" button and, zMUD-style, a
split pane with the live output at the bottom (resizable, toggle in View menu). Mouse selection (drag, Shift+click
extend, double-click word, triple-click line), Copy via ⌘C/Ctrl+C or context menu, clickable links (hand cursor).
PageUp/PageDown scroll, ⌘/Ctrl+Home/End jump. Columns×rows are reported for NAWS on resize.

**Command line (`CommandTextBox` + `CommandInputViewModel`)** — Enter sends, Shift+Enter inserts a newline (grows up
to 8 lines), Up/Down history (deduplicated, configurable size, draft restored), ⌘/Ctrl+Up/Down prefix search,
Tab/Shift+Tab completion from words seen in recent MUD output (cycles), Esc clears (and aborts running scripts, see
below), password masking + no history while the server has echo off, optional zMUD "keep text selected after send".
Typing anywhere in the window focuses it. The view model tracks the text (`Text`) and can replace it (`SetText`, #INPUT).

**Key macros** — `MainWindow` tunnels every KeyDown through `KeyNames` (`F1`, `CTRL-A`, `ALT-F2`, `SHIFT-F5`,
`KEY_PAD8`, `KEY_PAD+`, `PGUP`, `META-X`, …) to `IKeyMacroHandler` *before* the command line sees it.
`ProfileKeyMacroHandler` runs matching enabled `Macro` settings with cMUD's options: **Send** executes the script,
**Append** appends the script text to the command line, **Daisy chain** appends it and sends the whole line when the
command line ends with a space (F5 = `go `, chained KEY_PAD8 = `north` sends `go north`), otherwise the Send/Append
options apply. Then it falls back to keypad navigation (`north`, `south`…), submitted like typed input so it goes through
the command processor (aliases, the mapper). **ESC** calls `IMudSession.AbortScripts` (every engine's `Abort`: loops,
`#WAIT`, dialogs) and ends a map walk; the key still clears the command line. A script loop without waits runs on the
UI thread, so the key cannot interrupt it (zScript's iteration guard does); `AbortScripts` itself is safe from any thread.

**Main window** — output (with the named-window tabs below it), the script status strip, button bar (from `Button`
settings: push, toggle and multi-state buttons, separators, and menu buttons listing the class's `MenuItem`s with
sub-menus; gauge buttons are drawn in the status strip), command line, status bar
(connection, status text, password-mode badge, NAWS size), unified title/tool bar (`ExtendClientAreaToDecorationsHint`
on macOS). Native menu (macOS global menu bar; rendered in-window via `NativeMenuBar` elsewhere): app menu
(About, Preferences… ⌘,), File (New Session, Connect…, Reconnect, Disconnect, Import cMUD/zMUD Settings…, Import Map…,
Open Map…, New Map…, Save Map, Log…, Quit on Windows/Linux — on macOS Quit is in the app menu), Edit, View (Mapper Panel,
Mapper Window, Settings Editor, split scrollback, text size), Settings, Window, Help.

**Sessions dialog** — profile list with name/address, New/Duplicate/Delete, editable name/host/port/encoding/
character/map file, Connect (double-click works too). Persisted via `IProfileStore` → `NativeProfileStore`
(`<ApplicationData>/aMUD/profiles/<id>.json`: `~/Library/Application Support/aMUD` on macOS). A "Demo World" profile
is created on first run.

**Settings editor** — tree of `Profile.Root` (classes as folders, kind badges, enable checkboxes, detail preview; classes
with the cMUD `hidden` option are left out unless **Show hidden** is ticked),
New (any kind) / Delete / Move up / Move down, and a panel per kind (`ViewModels/SettingNodes.cs` has one node view
model per kind, `Views/SettingsEditorWindow.axaml` one `DataTemplate` per node type; badge brushes are
`Kind{Kind}Brush` in `Styles/Theme.axaml`, mapped by `KindBrushConverter`):

* **Class** — name, type (Class / Window / Module / Map object; the panel header shows it), options (enable/disable on
  connect, remove, hidden, sub-menu class, set default class) and the OnEnable/OnDisable scripts with their language.
* **Alias** — name, parameters (comma-separated: `$target, $n`), regex name, Parse arguments, Auto append.
* **Trigger** — pattern, pattern type, ID, state-0 type (`TriggerConditionType`: Pattern, Expression, CommandInput,
  Mxp, Gmcp, Telnet, loops; choosing CommandInput also ticks On input) with its parameter, line colour, the flags
  (incl. Verbatim and cMUD's "Trigger on trigger", which is the inverse of `NoTriggerOnTrigger`) and the multi-state
  condition list (each state has its own type, parameter, pattern, line colour and script).
* **Variable** — name, type (every `VariableType`, incl. ExpandedString, Array, ComObject), Sorted, value,
  #VARFUNC parameters, default value.
* **Alarm** — time pattern, name, temporary. **Path** — speedwalk. **Status bar item** — expression. **Macro** — key
  capture and the Send / Append / Daisy chain options.
* **Button** — caption, type (`ButtonType`; the "caption when on" and off script apply to Toggle), state variable,
  tooltip (the button bar shows it instead of the script when set). **Event** — event name, optional handler ID (the
  tree shows `event (id)`), parameters. **Gauge** — caption, value, maximum, low value, colour.
* **Function** (#FUNCTION) — name, parameters, script. **Menu item** (#MENU) — caption (`-` = separator), ID,
  sub-menu class, script. **Tab word** (#TAB) — word, value. **Direction** (#DIR) — character, reverse character, map
  direction (a `Direction` or "none"), commands (`|`-separated, the first is sent when speedwalking). **Location
  marker** — name, room id (empty = unknown), colour (`#rrggbb`; other text is ignored), map GUID.
* Every panel ends with Enabled, **Not saved** (`SettingItem.Transient`), Priority and Comment.

Scripts use `ScriptEditor` (AvaloniaEdit 12 with zScript/Lua highlighting) — the seam for richer editing. List fields
are edited as delimited text and trimmed; empty optional text fields store null. Edits write through to the live model
and call `IMudSession.NotifySettingsChanged`; Save (⌘S) persists, and the editor autosaves on close.

**Mapper** — see *Mapper* above.

**Theming** — `RequestedThemeVariant="Default"` follows the OS. All colours are resources in `Styles/Theme.axaml`
under `ThemeDictionaries`; a macOS-look or classic-zMUD theme is a new dictionary, no code changes.

## Tests

`tests/AMud.App.Tests` (xunit v3 + Avalonia.Headless.XUnit, which runs the real `App` styles headless with Skia):

* the dispatcher;
* output batching and ordering, from worker threads and from the UI thread;
* the flood measurement;
* `SessionMapper` with a real `ClientSession`: GMCP through `LoopbackMud`, MXP tags through `ReceiveData`, Map mode,
  saving, directions and locations;
* walking: double-click on the `MapView`, the context menu, speedwalk with a command processor;
* Room Properties;
* the import merge;
* `NativeProfileStore`;
* `CommandHistory`, `WordCompletionIndex` and `KeyNames`;
* the settings editor: every node view model's fields write through and report the edit, labels, the New command for
  the new kinds, and a headless render of `SettingsEditorWindow` with a panel for every kind and no binding errors;
* smoke tests of `MainWindow` with the docked mapper, `MapperWindow` and `RoomPropertiesWindow`;
* scripting (`ScriptingTests`, real engines on a real `ClientSession` against `LoopbackMud`): aliases, #commands,
  speedwalks, zScript triggers (gag, #SUB, #ECHO, captures), Lua triggers, the zs bridge (`zs.cmd`/`func`/`sys`/
  `execfunc`/`eval`, Lua `#FUNCTION`s called from zScript), onLoad/onConnect handlers in both languages, editor edits
  reaching the engines, #WIN and MXP `<DEST>` windows, #PROMPT/%pick/%yesno with a fake dialog service, #GAUGE/#STATUS in
  the strip (variable-triggered and timer refresh), #MESSAGE/#INPUT/#URL/#CMD, #LOG/#WRITELOG and File › Log…, macro
  Send/Append/Daisy chain, keypad walking, one `NotifyMove` per sent command, ESC aborting a `#WHILE` loop (with waits,
  and a busy loop from another thread), engine disposal, and `references/Packages/Mapper.pkg` and
  `references/aardwolf/aardwolf.pkg` imported, connected and exercised without script errors (skipped when absent);
* `ScriptingUiTests`: the named-window tabs and status strip rendered in `MainWindow`, ESC through the window, the real
  dialogs of `WindowService`, hidden classes in the editor tree, and the button bar's separator/menu/multi-state buttons.

Set `AMUD_TEST_SHOTS=/dir` to keep the headless renders. The AardMap integration test skips when
`references/AardMap.dbm` is absent. The screenshot tour also connects to the loopback MUD. It writes
`06-main-docked-mapper.png` (the docked map during a walk), `07-mapper-window.png`, `08-room-properties.png`,
`11-named-windows-gauges.png` (#WIN tabs and the gauge/status strip, fed by zScript and Lua) and `12-script-prompt.png`
(a #PROMPT dialog), and appends the flood measurements to `flood-timing.txt`.

## Known gaps / next steps

* Scripting UI: named windows are tabs only (no floating/docked windows, and #MAKEWINDOW options are ignored); one
  session per window, so `ExecuteInWindow`/`ExecuteInAllSessions`/`OpenSession` and the other `IClientUi` members added
  for zScript (#AFK lock uses the default prompt loop, #EDITOR, #FREEZE, #WRAP, #IMAGE, %clip, %pref, #HELP, #STYLE,
  #PSUB line replacement, #LOAD/#UNLOAD, the debugger window) keep their defaults. Multi-state buttons run their script
  like push buttons (no state list); gauge captions and menu captions are not expanded. No Lua command line (Ctrl-`).
* A busy script loop (no `#WAIT`) blocks the UI thread until zScript's iteration guard stops it, so ESC cannot interrupt
  it; the interpreter would need to yield periodically.

* Settings editor: no drag & drop between classes, no search/filter, no undo; deleting has no confirmation.
* Output: no find-in-scrollback, no timestamps column; logs are plain/ANSI/HTML with no format or timestamp options; selection highlight covers text runs only
  (not the trailing end-of-line area); blink is not animated. Scroll bar is in logical-line units (wrapped lines
  count as one).
* Only one session per window; multi-session tabs/windows and window layout persistence later.
* Mapper:
  * no plain-text room capture (`ParagraphRoomCapture`) wiring yet: it needs cMUD's configuration wizard settings;
  * no walk modes (Slow/Safe, `#PAUSE`/`#STOP`): walks behave like Safe mode;
  * no direction-queue display;
  * no room dragging (`MapView.AllowRoomDrag` is not enabled), linking, zone or label editing in the UI;
  * the map background follows cMUD's colours (white by default), not the app theme.
* Network backpressure: a server that sends faster than the UI thread can parse builds up a queue (memory, output
  latency). The UI stays responsive, but the queue is unbounded.
* Preferences are app-wide; per-profile display options (`Profile.Options`) are not surfaced yet.
* JSON preferences use reflection-based System.Text.Json (switch to a source-generated context for trimming/AOT).
