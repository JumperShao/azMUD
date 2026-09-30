# AMud.App — desktop UI

Avalonia 12 / .NET 10 front-end for aMUD. MVVM with CommunityToolkit.Mvvm, compiled bindings everywhere
(`AvaloniaUseCompiledBindingsByDefault`), code-behind limited to view glue (key routing, focus, clipboard).

```
dotnet run --project src/AMud.App              # shows the sessions list on startup
dotnet run --project src/AMud.App -- --demo    # connects straight to the built-in fake MUD
dotnet run --project src/AMud.App -- --connect "Profile name"
dotnet run --project src/AMud.App -- --loopback   # real client session + mapper against an in-process GMCP test MUD
AMUD_SCREENSHOT_DIR=/tmp/shots dotnet run --project src/AMud.App -- --demo   # renders each screen to PNG and exits
AMUD_LOG=1 dotnet run --project src/AMud.App -- --loopback   # Avalonia warnings (binding errors) on stderr
AMUD_DEVCONTROL_DIR=/tmp/demo dotnet run --project src/AMud.App   # scripted, recorded demo (see DevControl below)
dotnet test tests/AMud.App.Tests                  # headless (Avalonia.Headless.XUnit, xunit v3)
```

The app references AMud.Core, AMud.Client, AMud.Import, AMud.Mapper, AMud.Mapper.UI, AMud.ZScript and AMud.Lua. Every
client session gets both script engines (see *Scripting* below).

## Layout

| Folder | Contents |
| --- | --- |
| `Session/` | `IMudSession` (UI-facing session adapter), `ISessionFactory`, `ClientMudSession` + `ClientSessionFactory` (real AMud.Client sessions), `AutoLog` + `AutoLogDetector` (cMUD's AutoLog class and login detection), `AvaloniaScriptDispatcher` (UI thread = script thread), `LoopbackMud` (in-process scripted GMCP MUD + matching map, for `--loopback`, tests and the tour), `DemoSession` (fake MUD) + `DemoAnsi` |
| `Sound/` | `ISoundPlayer` / `ISoundPlayback` with `MacSoundPlayer` (`afplay`, `NSBeep`), `WindowsSoundPlayer` (winmm MCI, `MessageBeep`), `LinuxSoundPlayer` (`ffplay`/`paplay`/`pw-play`/`aplay`) and `NullSoundPlayer`; `SoundManager` (MSP/MXP rules, #PLAY, #BEEP, #MEDIA, downloads) |
| `Scripting/` | `SessionScripting` (a session's zScript + Lua engines, per-profile folders), `ZScriptBridge` (Lua's `IZScriptBridge` over `ZScriptEngine`) |
| `Mapping/` | `SessionMapper`: one session ↔ its map (open/create/save, GMCP/MXP/text room data, failure messages, movement, mapper events, Fast/Safe/Slow walking, per-profile `MapperSettings`) |
| `Output/` | `OutputBuffer` — ring-buffer scrollback addressed by absolute line index, plus the prompt/partial line (lines already shown can be replaced and removed); `OutputFormatter` (text, ANSI and HTML for copying and saving) |
| `Input/` | `KeyNames` (Avalonia key → zMUD notation), `IKeyMacroHandler` + `ProfileKeyMacroHandler` (macro Send/Append/Daisy chain), `CommandHistory`, `WordCompletionIndex`, `ICommandLineController` / `ICommandLineEditor` / `ICommandLineText` |
| `Controls/` | `MudTextView` (virtualized output renderer), `MudOutputView` (scroll bar, split-screen scrollback, "more below" indicator, NAWS size), `CommandTextBox`, `ScriptEditor` (AvaloniaEdit wrapper), `KeyCaptureBox` (the map control is `AMud.Mapper.UI.MapView`) |
| `ViewModels/` | `MainWindowViewModel` (the window: session tabs, menu commands), `SessionViewModel` (+ `SessionViewModel.Features.cs`, `SessionViewModel.AutoLog.cs`: one tab), `DisplaySettings`, `FindViewModel`, `DebuggerViewModel`, `HelpViewModel`, `CommandInputViewModel`, `SessionsViewModel`/`ProfileItemViewModel`, `AutoLogWizardViewModel` (+ `IAutoLogDialogs`), `SettingsEditorViewModel` + `SettingNodes.cs` (one node VM per `SettingKind`), `MapperViewModel` (wraps Mapper.UI's `MapViewModel`), `MapperDialogs.cs` (`IMapperDialogs`, `ZonePropertiesViewModel`, `MoveRoomsViewModel`, `MapperPreferencesViewModel`, search/zone-list/colour items), `RoomPropertiesViewModel`, `PreferencesViewModel`, `ButtonBarItemViewModel` (+ `ButtonMenuItemViewModel`), `SessionUi` (the `IClientUi`), `NamedWindowViewModel`, `StatusStripViewModel` (+ `GaugeViewModel`, `StatusItemViewModel`) |
| `Views/` | `SessionView` (one tab's content), windows (`MainWindow`, `SessionsWindow`, `AutoLogWindow`, `DebuggerWindow`, `HelpWindow`, `SettingsEditorWindow`, `MapperWindow`, `RoomPropertiesWindow`, `ZonePropertiesWindow`, `MoveRoomsWindow`, `MapperPreferencesWindow`, `PreferencesWindow`), `MapPanel` (mapper toolbar, breadcrumb, zone list, search results, map, status and direction queue; docked and detached), `MainMenu` (NativeMenu builder), `WindowService` (implements `IWindowService`, `IScriptDialogService` and, in `WindowService.Mapper.cs` and `WindowService.AutoLog.cs`, `IMapperDialogs` and `IAutoLogDialogs`), `ScriptDialogs` (the #PROMPT/#PICK/#YESNO windows), converters, `DevScreenshotTour` |
| `Services/` | `IProfileStore` + `NativeProfileStore` (AMud.Import native JSON), `CredentialProfileStore` + `ICredentialStore` (`KeychainCredentialStore`, `WindowsCredentialStore`, `SecretToolCredentialStore`), `ProfileLibrary` (the single in-memory set of profiles), `PackageLoader` (#LOAD, the profile's packages), `CmudSessionList` (cMUD's `sessions.db`), `HelpLibrary` (the embedded `docs/reference`), `ImageLoader`, `ProgramLauncher` (#LAUNCH), `IClipboardService`, `AppPreferences` + `JsonPreferencesStore`, `IWindowService`, `IScriptDialogService`, `IImportService` + `CmudImportService`, `AppPaths`/`PlatformInfo`, `AppInfo` (version for the About box, from the assembly's informational version), `SampleProfiles`, `CrashReporter` (crash and error logs, the abnormal-exit notice), `BackgroundActivity` (no App Nap while connected) |
| `Styles/` | `Theme.axaml` — **every** colour/brush, per theme variant (Light/Dark); `Controls.axaml` — control styles referencing those resources |
| `Assets/` | `Highlighting/ZScript.xshd`, `Highlighting/Lua.xshd` for the script editor; `aMUD.png` (a copy of `build/icon/png/aMUD-256.png`), the window icon |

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
  `SessionViewModel` queues them and applies them on the UI thread in order, batching consecutive `LineAdded` into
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
`SessionViewModel.Flush` works in 8 ms slices and re-posts itself, so a flood cannot starve the UI. Measured with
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

`SessionViewModel.ConnectTo` sets `ClientSession.Ui` to a `SessionUi` for the session. It implements every `IClientUi`
member; only `LockAsync` (#AFK) keeps the interface's default, a password prompt repeated until the password matches,
which is already a real dialog here.

| Member | What the app does |
|---|---|
| `WindowText`, `OpenWindow`, `CloseWindow`, `ClearWindow` (#WIN/#WINDOW, #CAPTURE, #MAKEWINDOW, #CLOSE, MXP `<DEST>`) | `NamedWindows`: created on first text, shown as tabs (a `MudOutputView` each) in a resizable pane below the output; the tab's × closes it. #MAKEWINDOW's size and position options are not used. |
| `RedirectOutput` (#MAKEWINDOW name redirect) | MUD lines go to that named window until `_top`/`_previous`. |
| `WindowNames` | this session's window name, the other sessions' and this session's named windows. |
| `ExecuteInWindow` (#EXECWIN, `name:cmd`, `:name:cmd`) | the session whose window name (or profile name) matches runs the commands as though typed; with the focus its tab becomes the active one. Other names are named windows of this session (the engine handles them). |
| `ExecuteInAllSessions` (#ALL) | every open session runs the commands (this one too); false with one session. |
| `OpenSession` (#SESSION) | a saved session by name or character, or a new session to host and port, in a new tab. |
| `RenameWindow` (#NAME), `FocusWindow` (`::cmd`), `ActiveWindow` (%curwin), `SessionNumber` (%sessionnum, %windowid) | the tab's window name (the tab shows `name (profile)`), activating tabs, the active tab's name (null for this one), the tab's number. |
| `AutoHide` (%autohide) | a named window's tab (0 hides it, -1 shows it for 3 s) or the mapper panel (`mapper`/`map`); null for other windows. |
| `ShowMessage` (#MESSAGE), `SetCommandLine` (#INPUT), `OpenUrl` (#URL) | a popup over the output; `CommandInputViewModel.SetText`; the browser (`http://` is added when there is no scheme). |
| `ExecuteCommand` (#CMD) | cMUD internal command names (Reconnect, Disconnect, CloseWindow, Log, NewLog, CloseLog, Clear, Find, Freeze, Debugger, Aliases/Triggers/… → settings editor, Pref… → preferences, AutoMapper, SaveSession, About, Help, Exit…); unknown names return false. |
| `PromptAsync`, `PickAsync`, `YesNoAsync` | real modal dialogs (`ScriptDialogs`, shown by `WindowService` as `IScriptDialogService`); the zScript interpreter awaits them without blocking the UI thread. |
| `SetStatusItem`, `UpdateGauge` (#STATUS, #STWIN, #GAUGE, MXP gauges) | the status strip above the command line: a bar per `Gauge` (value/max evaluated with zScript, low colour at or below the low value; the caption expanded, `@who HP`) and a text per `StatusBarItem`. It refreshes when the session reports a settings change and every second. A failing expression is reported once and skipped until it changes. |
| `IsLogging`, `StartLog`, `StopLog`, `WriteLog` (#LOG, #WRITELOG) | `ClientSession.StartLog`/`Log`; relative names go to the profile's `logs/`; `.html` → HTML, `.ans` → ANSI, else text. |
| `SaveSettings` (#SAVE) | saves the profile through the `ProfileLibrary`. |
| `ReplaceLine`, `RemoveLines` (#PSUB/#PCOL with YStart/YEnd, #GAG -n) | the line of `RecentLines` takes the edit in place (so a second edit and %line see it) and the output redraws it; #GAG -n removes the lines from the output. Both are queued behind the session's pending output, so they find lines shown a moment ago. |
| `SetFrozen` (#FREEZE, View › Freeze Output) | the output stops scrolling (the split pane shows the live text, the indicator says "❄ Frozen", the status bar FROZEN); sending a command does not unfreeze it, scrolling to the end does. |
| `SetWordWrap` (#WRAP [col]) | word wrap off (lines are cut at the right edge) or at a column, per session. |
| `ShowImage` (#IMAGE, MXP `<IMAGE>`) | an image pane at the top right of the output (× closes it). `ImageLoader` loads local files and http(s) URLs in the background, at most 16 MB and 8192 px a side; MXP `FName` is looked up in the profile's `images/` or folder, `URL` + `FName` downloaded. |
| `SetIconState` (%iconstate) | a coloured dot on the tab and a badge on the window icon (2 green, 3 red, 4 yellow; macOS shows the Dock icon from the bundle, so there only the tab shows it). |
| `ClipboardText` (%clip) | the Avalonia clipboard; reading waits (a nested dispatcher frame, at most 1 s) because the clipboard API is asynchronous. |
| `LaunchProgram` (#LAUNCH) | never runs a program: the command line is searched for a URL, a folder or a document (absolute or relative to the profile folder) that is not an executable type and has no execute bit, which the system's default handler opens (`#LAUNCH "notepad.exe notes.txt"` opens notes.txt). Otherwise false. |
| `EditSetting` (#EDITOR) | the settings editor with the item selected (hidden classes are shown when it is in one). |
| `ShowHelp` (#HELP) | the command reference window (see *Help*). |
| `Preference` (%pref) | `OutputFontName`, `OutputFontSize`, `ScrollBack`, `SplitScroll`, `KeepSelected`, `KeypadNav`, `HistorySize`, `ScrollOnInput` (app-wide, saved); null for other ids (the engine keeps those in the profile). |
| `SetSystemStyle` (#STYLE 0-4) | 0: the output's colours, font and size (this session); 1: aMUD's information messages; 2: the command echo (`LocalEchoStyle`); 3: kept for timestamps; 4: link colour. |
| `SelectedText`, `ClickedLine`, `ClickedWord`, `ClickedColumn`, `MenuCaption` (%selected, %selline, %selword, %selpos, %caption) | the command line's or output's selection; the last right-click in the output (`MudTextView.LastClick`); the caption of the button-menu item or link whose command runs. |
| `LoadPackage`, `UnloadPackage`, `GetPackages`, `SetPackages` (#LOAD, #UNLOAD, %packages) | see *Packages*. |
| `ShowDebugger`, `DebugMessage` (#DEBUG, #WATCH) | see *Script debugger*. |

## Mapper

`SessionMapper` (`Mapping/`) connects a session to its map:

* **Opening.** When a session starts and `Profile.MapFile` exists, the map is loaded on a worker thread
  (`MapService.Open`, which also reads the map's `.ini`) and attached on the UI thread: `ClientSession.Map` is set and
  `MapService.ApplyProfile(Profile)` merges the profile's enabled direction settings (`Profile.Active<DirectionSetting>()`)
  over the map's DirTbl and loads the enabled location markers (`LocationSetting`s); the speedwalk character comes from
  `Profile.Syntax`. The position is restored from the last known room (`amud.mapper.room`), or from the room of the
  first location marker (cMUD keeps the character's marker on the current room), or from the session's cached GMCP
  `Room.Info` when the map finishes loading after the MUD has already sent it. A missing file is reported, and the panel offers Open Map… / New Map….
* **Room data.** Where rooms come from is the profile's capture method (Mapper Preferences, `MapperSettings`): **Auto**
  (the default) uses GMCP `Room.Info` when the MUD sends it, else MXP room tags, else the plain-text capture; **Gmcp**,
  **Mxp**, **Text** and **Scripts** (`#TAG` only) force one. GMCP `Room.Info` → `MapService.OnGmcp` path (tracker). MXP
  room tags (`<RName>`/`<RDesc>`/`<RExits>`/`<RNum>`, and elements with `FLAG="RoomName"`…) are accumulated with
  `RoomTagAccumulator` and completed on the prompt (or when the next room name starts). Once a connection has sent GMCP
  room data, MXP tags and text are ignored; once it has sent MXP room tags, text is. The **text capture**
  (`ParagraphRoomCapture`, attached to the tracker so `#NOMAP` lines reach it) reads every displayed line with its colours
  and the prompts, configured as cMUD's mapper is: room-name colour (`bold yellow`, `#RRGGBB`, a zMUD colour number,
  resolved with the session's ANSI palette), line in the paragraph or pattern, match after a prompt, Parse vNUM,
  description on/off, exit-line pattern, exits first, prompt pattern/char/auto-detect, blank lines. It reports rooms
  without a queued move too, so `look` and the first room after connecting locate the player (the tracker only
  relocates on a unique name and description). `#TAG` (`IMapService.TagRoom`) rooms are completed on the prompt
  (`MapService.CompleteTaggedRoom`).
* **Failed moves.** Every line from the MUD is checked against the profile's failure patterns ("Alas, you cannot go that
  way", "You can't go that direction", "There is no exit in that direction", "The door is closed" by default): a match
  while moves are queued cancels the last one, like a `#NODIR` trigger, so Map mode does not create a room and tracking
  stays in sync.
* **Events.** `onRoomEnter` (after the legacy room entry script, when a zScript engine is registered), `onRoomCreate`,
  `onRoomWalk` (walking through a room on the path) and `onWalkEnd`. `%1` is the room (key or vnum per room mode).
  cMUD passes no arguments, so this is an addition.
* **Map mode** creates rooms through the tracker. In an empty map, the first observed room is created at 0,0.
* **Saving.** The map is saved on disconnect, when the session closes, and every minute when it has changes
  (`AutoSaveInterval`). File › Save Map saves it on demand.
* **Walking** (double-click, "Walk Here", the search results): computes the path (door commands included per
  AutoDoor) and walks it with a `MapWalker` in the walk mode (toolbar or Mapper Preferences; stored per profile and
  mirrored to `%walkmode`, else the map's `MapSpeed`, Safe by default). **Fast** and **Safe** send every step at once: with a
  command processor as one speedwalk string (`.3en`) through the session input, so aliases and speedwalk processing
  apply; without one each command is reported to the tracker and sent. Fast then jumps the marker to the destination;
  Safe lets the MUD's room data move it. **Slow** sends one step and waits for the room to be confirmed (room data or
  `#OK`) before the next; a failure message pauses the walk (▶ resends the step, cMUD `#STEP`), as does a step not
  confirmed within the slow-walk timeout (or the step is confirmed, per the preferences). The path is highlighted until
  you arrive, teleport or leave it; `#PATHHIGH` highlights are shown when no walk is running.

`MapperViewModel` wraps Mapper.UI's `MapViewModel`. `MapPanel` hosts the Mapper.UI `MapView` with:

* a toolbar: zone picker, level ▲/▼, zoom −/+/Fit/**Zone** (zone overview: the whole zone, every level, fits the view),
  centre on me, Follow toggle, mapper mode (Follow / Map / Off), walk mode (Fast / Safe / Slow), **Edit** (with the
  Select / Room / Text tools, undo, redo and delete while it is on), the **search box**, **Zones** (the zone list) and ⚙
  (Mapper Preferences);
* a **breadcrumb** under the toolbar: the zone's parents and the zone (click to show one), level and room count, and
  Properties… in edit mode;
* the **zone list** (by name, with room counts; selecting one shows it);
* **search results** over the map: rooms by name, vnum, key or short name, each with Show (switch zone and level,
  centre, select) and Walk; Enter shows the first, Escape closes;
* a status line: room name · vnum · zone, and the **direction queue**: the moves waiting for the MUD (and the steps of a
  Slow walk not sent yet, in parentheses), the walk (target, mode, progress, pause reason), pause/resume and a clear
  button (clears the queue and stops the walk);
* a right-click menu: Walk Here, Set as Current Room (teleport), Room Properties…, Delete Room, Undo/Redo (MapEditor),
  Centre, Zoom to Fit, Zone Overview, Edit Mode. In edit mode it depends on what is under the pointer: for a room (or the
  selection) Colour ▸, Kind ▸, Link from *the selected room*, Unlink ▸, Move to Zone ▸ (existing zones or New Zone…),
  Move… (the Move dialog) and Delete; for a link One Way (either direction), Two Way, Door ▸ (No Door / Door / Locked
  Door), Door Name…, Add Bend Here (Remove Bend on a bend handle), Straighten Link and Delete Link; for a label Edit
  Text… and Delete Label; for empty space Add Room Here, Add Label Here… and Zone Properties….

**Edit mode** is cMUD's unlocked map: it is `!%maplocked`, so switching the mapper to Map mode unlocks it and Follow mode
locks it, as in cMUD, and the Edit toggle (or View › Map Edit Mode) sets it. Drag rooms (snapped to the zone grid; the
whole selection moves), drag from a room's edge to another room to link them, drag labels, drag on empty space to
select, use the Room and Text tools, double-click a room or label to edit it, Delete to delete. A selected link shows
handles: double-click a link (or Add Bend Here) to add a bend, drag a bend to move it (snapped to half the grid), click
a bend and press Delete (or Remove Bend) to remove it, Straighten Link to remove them all. Bends are stored as cMUD
stores them, one `MetaTbl` row shared by both halves of the link (see the Mapper README). Drag the square at an end of a
selected link onto another room to move that end there: the link keeps its direction at the other end, its kind and
door, and the reverse half of a two-way link moves with it; it attaches on the edge it is dropped on, or keeps its side
when dropped inside the room. Dropped on empty space (or on the room at its other end) nothing changes: cMUD's docs do
not describe turning it into a stub, so aMUD does not. **Move…** in a room's menu opens the Move dialog for the room or
the selection (with its selected labels): the level to move to (the zone's levels are listed) and an optional shift
east/south in map units; the view then shows that level. Links to rooms left behind become cross-level stubs. Every
edit goes through the map's `MapEditor` as one undo step (a whole drag, a whole move), so scripts and the UI share one
undo stack; Cmd+Z / Shift+Cmd+Z in the map view (and the toolbar and menu) undo and redo.

**GMCP room request.** Aardwolf does not resend `room.info` when a link-dead character reconnects, so the map showed
"Location unknown" until the first move. The session now sends GMCP `request room` on the first prompt after logging in
(`GmcpLoginRequests` in AMud.Client) when the server has sent no room data yet; Mapper Preferences › Room capture ›
"GMCP room request" sets it per profile (`amud.gmcp.roomRequest`): empty = automatic (Aardwolf hosts only), `off` =
never, anything else is the GMCP message to send.

**Mapper Preferences** (⚙, Settings › Mapper Preferences…; per profile, in `Profile.Options` as `amud.mapper.*`): the
room capture method and cMUD's text-capture configuration, the failure messages (one pattern per line), the walk mode
and slow-walk timeout, and **use cMUD colours**. **Zone Properties** edit the name, parent zone (the breadcrumb and
cMUD's zone tree), background colour and grid spacing/colour as one undo step. `RoomPropertiesWindow` edits the name,
short name, vnum, kind, colour (with cMUD's standard swatches), cost, notes and Do Not Enter as one undo step.
`MoveRoomsWindow` (Move…) takes the level and the shift and moves the rooms as one undo step.

**Colours.** The map follows the app theme (light or dark): `MapPanel` reads the `Map*Brush` resources of
`Styles/Theme.axaml` into a `MapTheme` when the theme changes. cMUD's own colours are used instead when the profile's
"use cMUD colours" is on, when the map's `.ini` sets a background colour (the user's whole cMUD scheme), for other
`.ini` colours changed from cMUD's defaults, and for zones with their own background (see the Mapper README). The view
state (zone, level, zoom, scroll, follow) is stored per profile in `Profile.Options["amud.mapper.view"]`, and the mapper
mode in `amud.mapper.mode`.

The panel is docked at the right of the output (View › Mapper Panel, ⇧⌘M, the Map toggle in the title bar; resizable
with a GridSplitter, width and visibility kept in the preferences) and/or shown in the detached `MapperWindow`
(View › Mapper Window). Both show the same view model. File menu: Open Map…, New Map…, Save Map, and Import Map…, which
attaches the map to the profile and opens it right away for the running session. With no session, a map opens
standalone (viewing and editing only).

## Features

**Sessions and tabs** — every session opens in a tab of the main window with its own output, command line (and
history), named windows, status strip, button bar, mapper, find bar and debugger. The tab strip under the title bar
shows each session's connection dot, %iconstate and window name; × closes the tab, which disconnects the session
(the last tab leaves an empty one). File › Connect… opens the sessions list and connects in a new tab (the welcome
tab is reused for the first session); connecting from the list closes it. When no session is left open after a tab is
closed, the list opens again, as at startup (Preferences › "Show the sessions list on startup and when the last session is
closed"; `MainWindowViewModel.ShowSessionsAsync` never opens it twice). A session the MUD disconnected keeps its tab, so
the output can still be read and the session reconnected: that does not open the list, and while such a tab is open
closing the others does not either. File › Close Session (⌘W); Window › Next/Previous Session and Ctrl+Tab /
Ctrl+Shift+Tab switch tabs. Menu commands act on the active tab. Each tab keeps its own view (scroll position, command
line text); only the active one is shown. `MainWindowViewModel` forwards the active tab's members (`Output`, `Input`,
`Mapper`...) and raises their change notifications when the tab changes. The display settings (fonts, split scrollback,
the docked mapper panel) are shared (`DisplaySettings`).

**Output (`MudTextView`)** — renders `StyledLine` runs with fg/bg, bold, italic, underline, strikethrough, reverse,
faint (blink is static); default fg/bg come from the theme. Only visible lines are laid out (bottom-up from an
anchor line); one `TextLayout` is cached per line for the current wrap width and pruned when stale. Word wrap at
the control width or a fixed column. Scrollback capacity is configurable (default 20 000 lines). Auto-scroll at
the bottom; scrolling up locks the view (row-accurate), shows a "▼ N new lines below" button and, zMUD-style, a
split pane with the live output at the bottom (resizable, toggle in View menu). Mouse selection (drag, Shift+click
extend, double-click word, triple-click line), Copy via ⌘C/Ctrl+C or context menu, clickable links (hand cursor).
PageUp/PageDown scroll, ⌘/Ctrl+Home/End jump. Columns×rows are reported for NAWS on resize.
**Find** (Edit › Find…, ⌘F, the title bar's Find, the output's context menu): a bar above the output searches the
scrollback as you type, highlights every visible match and the current one, Enter / ⌘G goes to the next (newer) match
and Shift+Enter / ⇧⌘G to the previous one (wrapping), with Aa (match case) and .* (regular expression) toggles and a
"3 of 17" count; Esc closes it. **Copy** as plain text (⌘C), as HTML (⇧⌘C: the platform's HTML clipboard format plus
the plain text) or with ANSI colour codes. **File › Save Scrollback…** (⇧⌘S) writes the scrollback as text, HTML or
ANSI by extension; **Clear Output** (⌘K). The context menu has all of these.

**Lua command line** — Ctrl+` (View › Lua Command Line) switches the command line to Lua, as cMUD's Ctrl-` does: a
blue "Lua" badge, a blue border and LUA in the status bar show it; Enter runs the line through
`LuaScriptEngine.ExecuteCommandLine` (an expression prints its value) after echoing `lua> text`. Ctrl+` again returns
to zScript.

**Command line (`CommandTextBox` + `CommandInputViewModel`)** — Enter sends, Shift+Enter inserts a newline (grows up
to 8 lines), Up/Down history (deduplicated, configurable size, draft restored), ⌘/Ctrl+Up/Down prefix search,
Tab/Shift+Tab completion from words seen in recent MUD output (cycles), Esc clears (and aborts running scripts, see
below), password masking + no history while the server has echo off, optional zMUD "keep text selected after send".
Typed text expands `@variables` as in cMUD, also inside words: `someone@example.com` sends `amud.com` when there is no
`@example` (the cMUD help's `%expand` example does the same to `zugg@zuggsoft`), and `~@` sends a literal `@`. The
preference "Warn when typed text expands an undefined @variable" (off by default) shows a one-line hint with the
escaped line (`ZScriptEngine.WarnUndefinedVariables`; aliases and scripts are not checked, only the typed line).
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

**Main window** — the session tabs; per tab the output (with the named-window tabs below it), the script status strip,
button bar (from `Button` settings: push and toggle buttons, multi-state buttons whose states are the "on caption" and
"off command" string lists — a click moves to the next state and runs its command, the state number goes to the
button's variable and a script changing the variable changes the state; separators; menu buttons listing the class's
`MenuItem`s with sub-menus; captions, tooltips and menu captions expanded with zScript; gauge buttons are drawn in the
status strip), command line, status bar (FROZEN and LUA badges too)
(connection, status text, password-mode badge, NAWS size), unified title/tool bar (`ExtendClientAreaToDecorationsHint`
on macOS). Native menu (macOS global menu bar; rendered in-window via `NativeMenuBar` elsewhere): app menu
(About, Preferences… ⌘,), File (New Session, Connect…, Close Session, Reconnect, Disconnect, Import cMUD/zMUD Settings…,
Import Map…, Open Map…, New Map…, Save Map, Log…, Save Scrollback…, Quit on Windows/Linux — on macOS Quit is in the app
menu), Edit (Copy, Copy as HTML, Copy with ANSI Colours, Find…, Find Next/Previous, Clear Output), View (Mapper Panel,
Mapper Window, Map Edit Mode, Settings Editor, split scrollback, Freeze Output, Lua Command Line, Sounds, text size),
Settings (Settings Editor, Mapper Preferences, Set Up Auto-Login…), Window (Next/Previous Session, Script Debugger), Help (Command Reference). The window icon is
`Assets/aMUD.png` (Windows and Linux; macOS uses the bundle's icon).

**Sessions dialog** — profile list with name/address, New/Duplicate/Delete, editable name/host/port/encoding/
character/password/map file, "Save the password in the macOS Keychain" (or the platform's store), "Log in
automatically" (with what AutoLog will do for the session and, while the character and password are blank, Detect My
Next Login, which also undoes "Never"; see *AutoLog*), the session's packages (Add Package…, ×), Connect (double-click works
too). The details are a **draft** (`ProfileItemViewModel`): nothing changes until **Save** (⌘S / Ctrl+S; enabled once
something differs from the saved values, so changing a field back leaves nothing to save; the list marks the session
"● unsaved"), and **Revert** throws the edits away. Selecting another session, Close (or the window's close button) and
Connect with unsaved edits ask Save / Discard / Cancel in an in-app dialog (`ScriptDialogs.CreateYesNo`, owned by the
sessions window); Cancel keeps the edited session selected. New and Duplicate create a draft that joins the list of
saved sessions only when saved (Revert or Discard drops it; connecting to it asks to save it first); Delete asks for
confirmation (a never-saved draft is just dropped). Only the fields that were edited are written on Save, so changes a
running session made meanwhile (AutoLog filling in the character) are kept. **Import cMUD
Sessions…** reads cMUD's global session list (`sessions.db`, `CmudSessionList`): the schema is undocumented, so as in
AMud.Import's session-folder importer every table with a host column is read, with the name, port, character,
password and folder from the columns whose names suggest them; sessions whose name is already in the list are
skipped, passwords go to the credential store. Persisted via `IProfileStore` → `NativeProfileStore`
(`<ApplicationData>/aMUD/profiles/<id>.json`: `~/Library/Application Support/aMUD` on macOS). A "Demo World" profile
is created on first run.

**Passwords** — `Profile.Password` never reaches a profile file. `CredentialProfileStore` wraps the profile store:
with "save password" on, the password goes to the platform's `ICredentialStore` under a stable id
(`Profile.Options["amud.credentialId"]`) and comes back when profiles load; turning it off deletes it. The stores are
the macOS login keychain (Security.framework's generic-password API, service `aMUD`; the password is never on a
command line), the Windows Credential Manager (`advapi32` Cred*), and on Linux `secret-tool` (the secret goes through
stdin); without one, passwords are kept only while aMUD runs. A password found in an older profile file is moved to
the store and the file rewritten without it.

**AutoLog** (`Session/AutoLog`, `Session/AutoLogDetector`) — cMUD's auto-login: triggers in a class folder called
`AutoLog` (any folder, any case: cMUD packages have `autolog`), typically a name prompt pattern running `#CH` and a
password prompt pattern running `#PW`. #CH sends `Profile.Character`, #PW sends `Profile.Password` raw (not echoed,
not logged). The character and password are kept with the session (the password in the credential store, see
*Passwords*), never in the settings, packages or profile file.

* **Running.** On connect the class is enabled when the session's "Log in automatically" is on
  (`Profile.Options["amud.autoLogin"]`: `"0"` off, `"1"` or missing on, as in cMUD, so an imported package with an
  AutoLog class logs in without further setup), and disabled once five command lines have been typed, so the password
  is never sent into the game; the next connect enables it again. Turning the option off disables the class at once;
  turning it on enables it at the next connect. While the character and password are both blank, a class whose triggers
  use them stays off (they would send empty lines).
* **Detection** (cMUD's first-run wizard). While the character and password are blank, `AutoLogDetector` watches the
  prompts and the typed commands. A line typed at a prompt-like line (a GA/EOR or timed-out prompt, or a line ending
  with `:` or `?`) is a name candidate; the line typed next at a password prompt (the server turned echo off with
  IAC WILL ECHO, or the prompt says "pass") is the password. The login counts as done after five more lines from the MUD
  or at a prompt that is not a question (the game prompt, a MOTD "[ Press Return to continue ]"); a "Reconnect?" question
  or Enter at the MOTD in between is fine, and another password prompt first (retyped or wrong password) replaces the
  password. Detection offers the result from the **second** connection on (the first is usually character creation;
  `amud.autolog.connections` counts them). On the first one the output says "aMUD saw you log in as Zugg… or *set it up
  now*": the link, Settings › Set Up Auto-Login… and the sessions dialog's Detect My Next Login detect on the first
  connection too.
* **The wizard** (`AutoLogWizardViewModel`, `AutoLogWindow`): the name prompt pattern, character, password prompt pattern
  and password (masked, with Show), each editable, and Create / Not now / Never for this session. The patterns are the
  prompt text as a zMUD pattern, anchored and escaped (`What be thy name, adventurer? ` → `^What be thy name,
  adventurer~?`, `Password: ` → `^Password:`), firing on prompts and lines. **Create** fills in the character and password
  (saved in the credential store), creates (or updates) the AutoLog class with the two triggers, disabled until the next
  connect since this login is done, and saves the profile. **Not now** asks again at the next login; **Never** stores
  `amud.autolog.never`.
* **Migration.** A profile with a character and password but no AutoLog class (the old heuristic auto-login's
  profiles, credentials typed into the dialog, sessions imported from cMUD's `sessions.db`) gets a default class on
  connect: regex triggers for the usual name prompts ("By what name…", "What be thy name…", "Login:", "Name:"…) and
  password prompts. MXP `<USER>`/`<PASSWORD>` are still answered by the Client.

**Sounds** (`Sound/`) — `SoundManager` plays a session's MSP `!!SOUND`/`!!MUSIC`, MXP `<SOUND>`/`<MUSIC>`, #PLAY,
#BEEP, #MEDIA and the telnet bell through an `ISoundPlayer` (per OS, see *Layout*; process-based players are started
with an argument list, never a shell; pause/resume use SIGSTOP/SIGCONT). MSP rules: one sound channel (a request plays
when nothing plays or its priority P is higher, otherwise it is ignored), one music channel (the same file with C=1
keeps playing), L repeats (-1 loops until Off), V volume, T sub-folder, `*`/`?` pick a random file, a name without an
extension gets `.wav`/`.mid`. Files are looked up in the profile's `sounds/` folder; a missing file is downloaded from
U (or the default URL set by `Off U=`) + T + name into that folder, so it is cached (http/https, 20 MB at most, never
outside the folder). #PLAY files play alongside; `#PLAY off` stops them. View › Sounds mutes a session (kept in the
profile, `amud.sounds`). The desktop app uses `SoundPlayers.CreateDefault()`; tests and headless use a null player.

**Packages** (`PackageLoader`) — a profile can list extra `.pkg` (or XML/text export) files
(`Profile.Options["amud.packages"]`, the sessions dialog's Packages): each is read with AMud.Import when the session
opens and added as a module class named after the file, marked not-saved (so it never goes into the profile file,
and edits to it are not written back to the package). #LOAD loads one and adds it to the list, #UNLOAD removes it,
%packages lists the enabled package modules and %packages(window, list) enables exactly the listed ones.

**Script debugger** (`DebuggerViewModel`, `DebuggerWindow`; #DEBUG, Window › Script Debugger ⌥⌘D) — per session:
#DEBUG messages, #WATCH value changes and the script errors of both engines are always recorded; while Enabled (on
while the window is open) it also traces the triggers that fire, with their `%1..` captures (from the Client's
additive `TriggerProcessor.Fired` event), and optionally the session text. Show toggles, Add Separator (also added for
each command line), Clear, Save…; 5000 entries.

**Help** (`HelpLibrary`, `HelpWindow`; #HELP [topic], Help › Command Reference, F1 / ⇧⌘?) — `docs/reference`
(commands, functions, language, mapper) is embedded and split into topics at its headings. #HELP finds a topic as
cMUD finds commands (`#al` and `alias` both find #ALIAS; `len` finds %len), else searches the text. The window has a
search box, the topic list and the topic rendered from its Markdown (headings, lists, tables, code, bold, italics);
"Search the online cMUD help" opens zuggsoft's knowledge base (`https://www.zuggsoft.com/kb/cmud?search=…`), which is
also used when the reference is missing.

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

## Crash reports and abnormal exits

`CrashReporter` (`Services/`) is installed first thing in `Program.Main`, before Avalonia starts. It writes to
`<ApplicationData>/aMUD/crashes/` (`~/Library/Application Support/aMUD/crashes` on macOS; the 20 newest logs are kept):

* **Unhandled exceptions** (`AppDomain.UnhandledException`) write `crash-<time>.log`: the exception with its stack, the
  version, OS, runtime, thread and memory use.
* **Exceptions nothing handled on the UI thread** (`Dispatcher.UIThread.UnhandledException`) would end the app. They
  are appended to this run's `errors-<time>.log` and marked handled, so aMUD keeps running. The active tab shows a red
  line with the log's path. `TaskScheduler.UnobservedTaskException` goes to the same log without the line. The log is
  capped at 200 entries per run, and `CrashReporter.Report` is there for `async void` handlers, which must catch
  everything: an exception escaping one would end the app.
* **Exits that leave no exception behind**: a stack overflow, a native crash, the process being killed (`kill -9`, out
  of memory, a tool that launched it timing out). Each run keeps `running-<pid>.txt` with its start time. Every 30 s a
  heartbeat records the last time it was seen running and its memory use, and a received SIGTERM, SIGHUP, SIGINT or
  SIGQUIT is noted (the signal still ends the process). A normal quit deletes the file. At the next launch a file left
  by a process that no longer runs is reported in the active tab, and as a popup, as "aMUD did not shut down normally
  the last time it ran…". The notice gives what is known: the crash log's path, the signal, or when the run was last
  seen and how much memory it used. Another aMUD that is still running is left alone.

The session engine protects itself as well (see the Client README): scripts that keep starting themselves stop with
"Script nesting too deep", zScript checks the remaining stack before recursing, and network event handlers can never
fault the connection loops.

## App Nap (macOS)

macOS throttles a background app ("App Nap"): its timers and dispatcher work are delayed by seconds, so triggers,
alarms, `#WAIT`, prompt timeouts and the mapper fall behind while aMUD is not in front. `BackgroundActivity` holds an
`NSProcessInfo` activity (`NSActivityUserInitiatedAllowingIdleSystemSleep`, through `objc_msgSend`) while at least one
session is connected. `SessionViewModel.IsConnected` reports to `MainWindowViewModel.Activity`, and closing a tab
releases its share. `pmset -g assertions` lists it as "aMUD: a MUD session is connected". The bundle's `Info.plist`
also sets `NSAppSleepDisabled`. Other platforms have nothing to hold.

## DevControl (recorded demos)

`AMUD_DEVCONTROL_DIR=/dir` makes the app scriptable from outside, for recorded demos and manual checks
(`Views/DevControl.cs`). It creates:

| Path | What |
| --- | --- |
| `inbox/*.cmd` | command files, executed one at a time in name order and then moved to `done/` (write a `.tmp` and rename it, so a half-written file is never read) |
| `transcript.log` | one line per event: `HH:mm:ss.fff kind text`. `C` is a DevControl command (`> text` for typed text), `L` a line from the MUD, `P` a prompt, `D` a disconnect, `E` an error in a command file or password mode, `X` an exception or process event |
| `frames/<unix-ms>.png` | the window recording (`@record on`) |
| `shots/<name>.png` | `@shot` screenshots at the screen's scale |

Each line of a command file is one of these:

| Line | Effect |
| --- | --- |
| any text | typed into the command line a character at a time (so the recording shows it), then sent |
| `@enter` | a bare Enter (an empty line is ignored, so "press return" prompts need this) |
| `@@text` | types `@text`, a line that starts with `@` (a variable) |
| `@password` | types dots and sends `AMUD_DEV_PASSWORD` (never logged) |
| `@connect name host port [mapfile]` | opens a session |
| `@mapper on\|off` | the docked mapper panel |
| `@record on [fps]\|off` | window recording, 4 frames per second by default |
| `@shot name` | a screenshot |
| `@wait ms`, `@size w h`, `@log text` | a pause, the window size, a note in the transcript |
| `@quit` | finishes writing the frames and quits |
| `// comment` | ignored |

A line that fails (an unknown directive, a missing argument) is logged as `E` and the rest of the file still runs. The
loop itself never ends silently. DevControl holds the App Nap activity while it runs, so a window that is not in front
keeps its pace.

**Recording.** The window renders itself (`RenderTargetBitmap`), so no screen-recording permission is needed. A frame
identical to the previous one is not saved, so an idle window costs nothing. The carets of the text boxes do not blink
while recording, so an idle window really is identical from frame to frame. Frames are encoded to PNG on a worker
thread. If the encoder falls behind, frames are dropped rather than slowing the UI. Frame names are the capture time in
Unix milliseconds, so each frame lasts until the next one. To make a video with ffmpeg's concat demuxer:

```sh
cd /dir/frames
python3 -c 'import glob; f=sorted(glob.glob("*.png"))
for a, b in zip(f, f[1:]): print(f"file {a!r}\nduration {(int(b[:-4]) - int(a[:-4])) / 1000}")
print(f"file {f[-1]!r}")' > frames.txt
ffmpeg -f concat -safe 0 -i frames.txt -fps_mode vfr -pix_fmt yuv420p -vf "pad=ceil(iw/2)*2:ceil(ih/2)*2" demo.mp4
```

A driver script only has to write a file and wait for it to reach `done/`:

```sh
send() { f=$(date +%s%N); printf '%s\n' "$@" > "$DIR/inbox/$f.tmp"; mv "$DIR/inbox/$f.tmp" "$DIR/inbox/$f.cmd"
         while [ -e "$DIR/inbox/$f.cmd" ]; do sleep 0.2; done; }
send '@size 1280 800' '@mapper on' '@record on' '@connect Demo loopback.amud.invalid 4000'
send 'look' '@wait 2000' '@enter' '@record off' '@quit'
```

Use the in-process loopback MUD (`loopback.amud.invalid`) or a local test server for anything automated. The
transcript is how you check what happened.

## Tests

`tests/AMud.App.Tests` (xunit v3 + Avalonia.Headless.XUnit, which runs the real `App` styles headless with Skia):

* the dispatcher;
* output batching and ordering, from worker threads and from the UI thread;
* the flood measurement;
* `SessionMapper` with a real `ClientSession`: GMCP through `LoopbackMud`, MXP tags through `ReceiveData`, Map mode,
  saving, directions and locations;
* walking: double-click on the `MapView`, the context menu, speedwalk with a command processor;
* Room Properties;
* the mapper UI (`MapperEditingTests`, `MapperCaptureWalkTests`, `MapperRenderTests`): edit mode in the mapper window
  (drag a room and a multi-selection, Cmd+Z/Shift+Cmd+Z, link by dragging from a room edge, the link menu's one way / two
  way / locked door / door name / delete, the room menu's colour and kind pickers, delete and undo), link bends (Add
  Bend Here, dragging a bend, Straighten Link, Remove Bend, the bend saved to the `.dbm`), dragging a link's end to
  another room and dropping it on empty space, the Move dialog (one room, the selection, cancel, invalid input), the
  Room and Text tools, label drag and edit, zone properties, Move to New Zone, the breadcrumb, zone list and zone overview, the
  Mapper Preferences dialog (applied, stored per profile, validated); the plain-text capture on the loopback MUD without
  GMCP (name colour, `look`, "Alas, you cannot go that way." cancelling a move in Map mode, a `#NOMAP` trigger), Slow walks
  (one step in flight, queue indicator, pause on a failed step, resume, clear), Safe and Fast walks, the search (by name
  and vnum, Show, Walk) and the theme / cMUD colour selection; headless renders of the mapper in the light and dark
  themes, with cMUD colours, in edit mode, with search results, the zone list and a slow walk, and the mapper dialogs
  (the Move dialog without binding errors);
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
* `SessionsPaneTests`: the sessions list at startup (not with `--demo` or the preference off), closed by connecting,
  opened when the last session tab is closed (⌘W, ×) but not while others remain, not on a remote disconnect (the tab
  stays), the real `SessionsWindow` through `WindowService` (closes on Connect, reopens after the tab's ×, not twice), the
  real `AutoLogWindow` (fields, masked password and Show, Create, closing = Not now) and the dialog's AutoLog section,
  without binding errors;
* `SessionsDialogTests`: the draft (nothing saved until Save, Save enabled only with changes, changing back, Revert),
  Save / Discard / Cancel when switching sessions, closing and connecting, New and Duplicate as drafts until saved,
  Delete's confirmation, and the real window (Save enabled by an edit, the list keeping the edited session on Cancel, the
  close button's question, Discard);
* `AutoLogTests` (real sessions against `Support/LoginMud`, an Aardwolf-style login: "What be thy name, adventurer? " and
  IAC WILL ECHO + "Password: " as GA prompts, MOTD, game prompt): nothing offered on the first connection (only the
  "set it up now" link), the wizard on the second with the detected patterns, Create filling in the credentials and the
  class, the third connection logged in by the triggers, the class off after five commands, Not now / Never, detect now
  (the link, the menu), a wrong password, the password never in the output, history, log, debugger or profile JSON, the
  old option's migration, "Log in automatically" off, an imported cMUD package with an `autolog` class, the real
  `aardwolf.pkg`'s class (skipped when absent), blank credentials, `ToPattern` against the zMUD pattern compiler, the
  default patterns and the detector's state machine;
* `MultiSessionTests`: tabs (the welcome tab reused, closing disconnects, the last tab), #ALL, `name:cmd`/`:name:cmd`/`::cmd`,
  #EXECWIN, #NAME, %sessionnum/%curwin/%window, #SESSION, and the tab strip and per-tab views in `MainWindow` (Ctrl+Tab);
  `TransportHarness` runs real sessions on `InMemoryTransport`s;
* `OutputFeatureTests`: `OutputBuffer.Replace`/`Remove`, #PSUB on a displayed line and #GAG -1 through a trigger, #FREEZE
  and #WRAP in the window, find (incremental, next/previous, wrap, case, regex, invalid patterns) and its highlight and
  reveal in the window, text/ANSI/HTML formatting and CF_HTML, Save Scrollback, styled selection, `ImageLoader` (local
  file, limits, URLs with a fake handler) and #IMAGE;
* `SoundTests`: `SoundManager` with a fake player (volume, type folders, default extensions, wildcards, priorities,
  repeats and loops, Off, music continue, downloads and the cache, path escapes, #PLAY, #MEDIA, mute), MSP/#PLAY/#BEEP
  through a session, and the real macOS player on `/System/Library/Sounds/Ping.aiff` (skipped elsewhere);
* `CredentialTests`: `CredentialProfileStore` (no password in the file, load, delete, legacy migration, no store), a real
  Keychain round trip on macOS that deletes its item (skipped elsewhere), the sessions dialog fields, and `sessions.db` import from a
  synthetic SQLite file;
* `ScriptUiFeatureTests`: the Lua command line (Ctrl+`), the debugger (#DEBUG, #WATCH, errors, trigger trace, window),
  #HELP and the help window, %clip, #LAUNCH (documents yes, programs no), %selline/%selword/%selpos/%selected/%caption,
  the right-click in `MudTextView`, #STYLE, %iconstate, %autohide, %pref, #EDITOR, #LOAD/#UNLOAD/%packages with a
  package written by `CmudPackageWriter`, multi-state/toggle buttons and caption expansion, gauge captions, and the main
  window (two tabs, find, named windows, the mapper), the sessions dialog, debugger and help windows with no binding errors;
* `ScriptingUiTests`: the named-window tabs and status strip rendered in `MainWindow`, ESC through the window, the real
  dialogs of `WindowService`, hidden classes in the editor tree, and the button bar's separator/menu/multi-state buttons;
* `SoakTests`: ten minutes of an Aardwolf-like session in about 15 s. It runs the real `MainWindow` with the docked
  mapper and both engines against `LoopbackMud` with Aardwolf prompts (GA, GMCP `char.vitals`), channel, info and
  Global Quest lines, moves with `room.info`, and `look` through an alias. It sets up the recorded session's prompt
  trigger and three `#GAUGE`s defined before their variables exist, plus a `#CAPTURE` trigger. Frames are rendered
  through DevControl's recorder while the window resizes. It asserts no dispatcher, unobserved or script errors, the
  variables and gauges (with the low colour), the captured window and the mapper following, and that managed memory
  stays flat once the 2 000-line scrollback is full;
* `RobustnessTests`:
  * `CrashReporter`: an abnormal exit with its last heartbeat, a signal, a crash log named at the next launch, another
    running instance left alone, the bounded error log, and UI-thread exceptions logged while the app keeps running;
  * the App Nap activity with a fake host (one for all sessions, released by the last disconnect, a remote close, a
    reconnect, closing the tab), and the real macOS call;
  * DevControl's `@enter`, `@@`, bad directives and `@quit`, and the recorder (identical frames skipped, a steady caret
    that is restored);
  * the GMCP room request locating the player after a reconnect without room data, and nothing sent elsewhere;
  * "GMCP room request" in Mapper Preferences;
  * real TCP sessions against a local `TcpListener`: quitting with three tabs connected, then disconnecting, the server
    closing and reconnecting, all with no exceptions.

Set `AMUD_TEST_SHOTS=/dir` to choose where the headless renders go (the mapper renders default to
`<temp>/amud-mapper-shots`). The AardMap integration test skips when
`references/AardMap.dbm` is absent. The screenshot tour also connects to the loopback MUD. It writes
`06-main-docked-mapper.png` (the docked map during a walk), `07-mapper-window.png`, `08-room-properties.png`,
`11-named-windows-gauges.png` (#WIN tabs and the gauge/status strip, fed by zScript and Lua), `12-script-prompt.png`
(a #PROMPT dialog), `13-multi-session-tabs.png` (the demo and loopback sessions in tabs, #ALL, #NAME), `14-find.png`
(find in scrollback), `15-debugger.png` (#DEBUG, #WATCH, an error and a trigger trace) and `16-help.png` (#HELP alias),
and appends the flood measurements to `flood-timing.txt`.

## Known gaps / next steps

* Scripting UI: named windows are tabs only (no floating/docked windows; #MAKEWINDOW's size and position options are
  ignored). #IMAGE shows one image at a time in a pane, not inline in the text. #STYLE 3 is stored but the output has no
  timestamps column. %iconstate cannot change the macOS Dock icon (the tab shows it). #AFK uses the default password
  prompt loop. Package modules are read-only copies (edits are not saved to the `.pkg`). MSP pause/resume is not
  available with Windows MIDI.
* A busy script loop (no `#WAIT`) blocks the UI thread until zScript's iteration guard stops it, so ESC cannot interrupt
  it; the interpreter would need to yield periodically.
* Settings editor: no drag & drop between classes, no search/filter, no undo; deleting has no confirmation.
* Output: no timestamps column; logs are plain/ANSI/HTML with no format or timestamp options; selection highlight covers
  text runs only (not the trailing end-of-line area); blink is not animated. Scroll bar is in logical-line units
  (wrapped lines count as one). With word wrap off, long lines are cut (no horizontal scrolling).
* Sessions are tabs of one window; they cannot be torn off into their own windows, and the open tabs are not restored
  at the next start. `sessions.db` is read heuristically (its schema is not documented); the Windows and Linux sound
  players and credential stores are written against the platform APIs but only the macOS ones were run.
* Mapper:
  * edit mode has no keyboard creation and no favourites; bends do not move with rooms that are dragged; the zone list
    is flat (no drag-and-drop zone tree);
  * the text capture has no cMUD configuration wizard (set the name colour with "Use last room's colour" after a
    room was captured) and no multi-line exits, exits in the prompt or exits in the name line;
  * slow walks send the next step on the room confirmation, not on the following prompt (`PromptStepSlow`).
* Network backpressure: a server that sends faster than the UI thread can parse builds up a queue (memory, output
  latency). The UI stays responsive, but the queue is unbounded.
* Preferences are app-wide; per-profile display options (`Profile.Options`) are not surfaced yet.
