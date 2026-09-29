# AMud.App — desktop UI

Avalonia 12 / .NET 10 front-end for aMUD. MVVM with CommunityToolkit.Mvvm, compiled bindings everywhere
(`AvaloniaUseCompiledBindingsByDefault`), code-behind limited to view glue (key routing, focus, clipboard).

```
dotnet run --project src/AMud.App              # shows the sessions list on startup
dotnet run --project src/AMud.App -- --demo    # connects straight to the built-in fake MUD
dotnet run --project src/AMud.App -- --connect "Profile name"
AMUD_SCREENSHOT_DIR=/tmp/shots dotnet run --project src/AMud.App -- --demo   # renders each screen to PNG and exits
```

The app currently references only `AMud.Core`. The references to AMud.Client / ZScript / Lua / Mapper / Import are
commented out in `AMud.App.csproj` while those projects are in flux; see *Wiring the real client* below.

## Layout

| Folder | Contents |
| --- | --- |
| `Session/` | `IMudSession` (UI-facing session adapter), `ISessionFactory`, `DemoSession` (fake MUD) + `DemoAnsi` (tiny SGR parser used only by the demo) |
| `Output/` | `OutputBuffer` — ring-buffer scrollback addressed by absolute line index, plus the prompt/partial line |
| `Input/` | `KeyNames` (Avalonia key → zMUD notation), `IKeyMacroHandler` + `ProfileKeyMacroHandler`, `CommandHistory`, `WordCompletionIndex`, `ICommandLineController` |
| `Controls/` | `MudTextView` (virtualized output renderer), `MudOutputView` (scroll bar, split-screen scrollback, "more below" indicator, NAWS size), `CommandTextBox`, `ScriptEditor` (AvaloniaEdit wrapper), `KeyCaptureBox`, `MapView` (placeholder) |
| `ViewModels/` | `MainWindowViewModel`, `CommandInputViewModel`, `SessionsViewModel`/`ProfileItemViewModel`, `SettingsEditorViewModel` + `SettingNodes.cs` (one node VM per `SettingKind`), `MapperViewModel`, `PreferencesViewModel`, `ButtonBarItemViewModel` |
| `Views/` | Windows (`MainWindow`, `SessionsWindow`, `SettingsEditorWindow`, `MapperWindow`, `PreferencesWindow`), `MainMenu` (NativeMenu builder), `WindowService` (implements `IWindowService`), converters, `DevScreenshotTour` |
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

* **Threading** — events may be raised on any thread. `MainWindowViewModel` queues them and applies them on the
  UI thread in order, batching consecutive `LineAdded` into one buffer append (so floods are cheap). Methods are
  called on the UI thread and must not block.
* **Prompt model** — `PromptUpdated` sets the line shown after the last completed line (replaced in place on each
  update). `LineAdded` implicitly clears it; if the prompt should stay in the scrollback (typical MUD behaviour),
  the session raises `LineAdded` with it before the next output. Don't mutate a `StyledLine` after raising it —
  the UI caches a layout per line instance (clone instead).
* **Local echo** of typed commands is the session's job (it knows aliases/#commands/password mode).
* **Links** — runs whose `TextStyle.Link` is set are underlined and clickable. `http(s)`/`mailto` links open in
  the browser; anything else is sent through `SubmitInput` (MXP `<send>` semantics).

### Wiring the real client

1. Re-enable the project references in `AMud.App.csproj`.
2. Write an adapter `ClientSessionAdapter : IMudSession` over `AMud.Client`'s session (forward its line/prompt/
   GMCP/echo events, route `SubmitInput` to `ICommandProcessor.ProcessInput`, `RunScript` to `IClientHost.RunScript`,
   `NotifySettingsChanged` to `IClientHost.NotifySettingsChanged`, `SetWindowSize` to NAWS).
3. Set `App.SessionFactory = new ClientSessionFactory(...)` (static seam in `App.axaml.cs`) — or replace the
   `DemoSessionFactory` there. Keep the demo reachable for hosts named `demo.amud.invalid` if useful
   (`SampleProfiles.IsDemo`).
4. Importers: implement `IImportService` over AMud.Import and set `App.ImportService`. File › Import cMUD/zMUD
   Settings… / Import Map… already call it with the picked file and the current profile.
5. Mapper: set `MapperViewModel.Map` to the session's `IMapService` and replace `MapView.Render`.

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
Quit on Windows/Linux — on macOS Quit is in the app menu), Edit, View (Mapper, Settings Editor, split scrollback,
text size), Settings, Window, Help.

**Sessions dialog** — profile list with name/address, New/Duplicate/Delete, editable name/host/port/encoding/
character/map file, Connect (double-click works too). Persisted via `IProfileStore` → `NativeProfileStore`
(`<ApplicationData>/aMUD/profiles/<id>.json`: `~/Library/Application Support/aMUD` on macOS). A "Demo World" profile
is created on first run.

**Settings editor** — tree of `Profile.Root` (classes as folders, kind badges, enable checkboxes, detail preview),
New (any kind) / Delete / Move up / Move down, per-kind editor panels (Class, Alias, Trigger incl. flags and a
multi-state condition list, Variable, Alarm, Macro with key capture, Button incl. toggle, Event, Path, Gauge,
Status bar item). Scripts use `ScriptEditor` (AvaloniaEdit 12 with zScript/Lua highlighting) — the seam for richer
editing. Edits write through to the live model and call `IMudSession.NotifySettingsChanged`; Save (⌘S) persists, and
the editor autosaves on close.

**Mapper** — `MapperWindow` + `MapView` placeholder (grid + "No map loaded"), zoom commands in the VM.

**Theming** — `RequestedThemeVariant="Default"` follows the OS. All colours are resources in `Styles/Theme.axaml`
under `ThemeDictionaries`; a macOS-look or classic-zMUD theme is a new dictionary, no code changes.

## Known gaps / next steps

* Settings editor: no drag & drop between classes, no search/filter, no undo; deleting has no confirmation.
* Output: no find-in-scrollback, no logging, no timestamps column; selection highlight covers text runs only
  (not the trailing end-of-line area); blink is not animated. Scroll bar is in logical-line units (wrapped lines
  count as one).
* Only one session per window; multi-session tabs/windows, window layout persistence and dockable mapper later.
* Preferences are app-wide; per-profile display options (`Profile.Options`) are not surfaced yet.
* JSON profile format is a placeholder (reflection-based System.Text.Json; switch to a source-generated context
  for trimming/AOT).
* No automated UI tests yet (Avalonia.Headless would fit; view models/`OutputBuffer`/`CommandHistory` are UI-free).
