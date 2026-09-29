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

The app references AMud.Core, AMud.Client, AMud.Import, AMud.Mapper and AMud.Mapper.UI. The script engines
(AMud.ZScript, AMud.Lua) are not referenced yet: they attach through `ClientSessionFactory.Configure`.

## Layout

| Folder | Contents |
| --- | --- |
| `Session/` | `IMudSession` (UI-facing session adapter), `ISessionFactory`, `ClientMudSession` + `ClientSessionFactory` (real AMud.Client sessions), `AvaloniaScriptDispatcher` (UI thread = script thread), `LoopbackMud` (in-process scripted GMCP MUD + matching map, for `--loopback`, tests and the tour), `DemoSession` (fake MUD) + `DemoAnsi` |
| `Mapping/` | `SessionMapper`: one session ↔ its map (open/create/save, GMCP/MXP room data, movement, mapper events, walking) |
| `Output/` | `OutputBuffer` — ring-buffer scrollback addressed by absolute line index, plus the prompt/partial line |
| `Input/` | `KeyNames` (Avalonia key → zMUD notation), `IKeyMacroHandler` + `ProfileKeyMacroHandler`, `CommandHistory`, `WordCompletionIndex`, `ICommandLineController` |
| `Controls/` | `MudTextView` (virtualized output renderer), `MudOutputView` (scroll bar, split-screen scrollback, "more below" indicator, NAWS size), `CommandTextBox`, `ScriptEditor` (AvaloniaEdit wrapper), `KeyCaptureBox` (the map control is `AMud.Mapper.UI.MapView`) |
| `ViewModels/` | `MainWindowViewModel`, `CommandInputViewModel`, `SessionsViewModel`/`ProfileItemViewModel`, `SettingsEditorViewModel` + `SettingNodes.cs` (one node VM per `SettingKind`), `MapperViewModel` (wraps Mapper.UI's `MapViewModel`), `RoomPropertiesViewModel`, `PreferencesViewModel`, `ButtonBarItemViewModel` |
| `Views/` | Windows (`MainWindow`, `SessionsWindow`, `SettingsEditorWindow`, `MapperWindow`, `RoomPropertiesWindow`, `PreferencesWindow`), `MapPanel` (mapper toolbar + map + status; docked and detached), `MainMenu` (NativeMenu builder), `WindowService` (implements `IWindowService`), converters, `DevScreenshotTour` |
| `Services/` | `IProfileStore` + `NativeProfileStore` (AMud.Import native JSON), `ProfileLibrary` (the single in-memory set of profiles), `AppPreferences` + `JsonPreferencesStore`, `IWindowService`, `IImportService` + `CmudImportService`, `AppPaths`/`PlatformInfo`, `SampleProfiles` |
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
`ClientMudSession`, plus a `SessionMapper`. `Configure` hooks run for each new `ClientSession` (script engines register
there). Profiles whose host is `loopback.amud.invalid` connect to the in-process `LoopbackMud`.

**The UI thread is the script thread** (cMUD's model): sessions are created with `AvaloniaScriptDispatcher`, so the
telnet/ANSI/MXP pipeline, triggers, scripts, the mapper and the UI share one thread and the single-threaded map model
is rendered without locking. Network I/O stays on background tasks, and `ClientSession` posts each network event to the
dispatcher in order. The dispatcher posts at `DispatcherPriority.Background` (below input and rendering), and
`MainWindowViewModel.Flush` works in 8 ms slices and re-posts itself, so a flood cannot starve the UI. Measured with
`tests/AMud.App.Tests` (`Flood_ThroughClientSession_…`: 40 000 lines through `ReceiveData`) and the screenshot tour
(50 000 lines through the loopback transport): about 55–70 k lines/s, lines complete and in order, appended in batches
of about 2 000, and input-priority work waits ~2 ms on average. The longest stalls (up to ~120 ms) are GC pauses:
our own jobs stay at about 10–25 ms.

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
* **Movement.** Until the session has an `ICommandProcessor` (zScript), every typed line is reported with `NotifyMove`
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
Tab/Shift+Tab completion from words seen in recent MUD output (cycles), Esc clears, password masking + no history
while the server has echo off, optional zMUD "keep text selected after send". Typing anywhere in the window focuses it.

**Key macros** — `MainWindow` tunnels every KeyDown through `KeyNames` (`F1`, `CTRL-A`, `ALT-F2`, `SHIFT-F5`,
`KEY_PAD8`, `KEY_PAD+`, `PGUP`, `META-X`, …) to `IKeyMacroHandler` *before* the command line sees it.
`ProfileKeyMacroHandler` runs matching enabled `Macro` settings, then falls back to keypad navigation.

**Main window** — output, button bar (from `Button` settings, toggle buttons supported), command line, status bar
(connection, status text, password-mode badge, NAWS size), unified title/tool bar (`ExtendClientAreaToDecorationsHint`
on macOS). Native menu (macOS global menu bar; rendered in-window via `NativeMenuBar` elsewhere): app menu
(About, Preferences… ⌘,), File (New Session, Connect…, Reconnect, Disconnect, Import cMUD/zMUD Settings…, Import Map…,
Open Map…, New Map…, Save Map, Quit on Windows/Linux — on macOS Quit is in the app menu), Edit, View (Mapper Panel,
Mapper Window, Settings Editor, split scrollback, text size), Settings, Window, Help.

**Sessions dialog** — profile list with name/address, New/Duplicate/Delete, editable name/host/port/encoding/
character/map file, Connect (double-click works too). Persisted via `IProfileStore` → `NativeProfileStore`
(`<ApplicationData>/aMUD/profiles/<id>.json`: `~/Library/Application Support/aMUD` on macOS). A "Demo World" profile
is created on first run.

**Settings editor** — tree of `Profile.Root` (classes as folders, kind badges, enable checkboxes, detail preview),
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
* smoke tests of `MainWindow` with the docked mapper, `MapperWindow` and `RoomPropertiesWindow`.

Set `AMUD_TEST_SHOTS=/dir` to keep the headless renders. The AardMap integration test skips when
`references/AardMap.dbm` is absent. The screenshot tour also connects to the loopback MUD. It writes
`06-main-docked-mapper.png` (the docked map during a walk), `07-mapper-window.png` and `08-room-properties.png`, and
appends the flood measurements to `flood-timing.txt`.

## Known gaps / next steps

* Settings editor: no drag & drop between classes, no search/filter, no undo; deleting has no confirmation.
* Output: no find-in-scrollback, no logging, no timestamps column; selection highlight covers text runs only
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
